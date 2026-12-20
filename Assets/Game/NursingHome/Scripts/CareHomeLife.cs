using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public List<CareMeeting> meetings=new List<CareMeeting>();
        public List<CareLifeEvent> lifeEvents=new List<CareLifeEvent>();
        public int wishesCompleted,meetingsCompleted;
        public bool lifeEventsEnabled=true;
        int meetingSequence,lifeSequence;
        float nextLifeEvent,lastReading=-1000;
        void InitializeLife()
        {
            meetings.Clear();lifeEvents.Clear();meetingSequence=lifeSequence=wishesCompleted=meetingsCompleted=0;
            nextLifeEvent=minute+45;lastReading=-1000;lifeEventsEnabled=true;
            for(int i=0;i<residents.Count;i++)
            {
                var r=residents[i];
                for(int j=0;j<residents.Count;j++)r.friendship[j]=i==j?0:38+(i+j)%9;
                r.friendship[i^1]=64;r.trust[i%caregivers.Count]=68;
            }
        }
        public static string WishTitle(string kind)
        {
            switch(kind)
            {
                case "READ":return "去娱乐室读一会儿书报";
                case "FRIEND":return "和一位伙伴坐下来聊聊天";
                case "CALL":return "和家属通一次电话";
                case "INDEPENDENT":return "自己完成一次洗漱";
                case "MEMORIES":return "和护工聊聊往事";
                case "QUIET":return "安静地休息一会儿";
                default:return "";
            }
        }
        public bool NeedsWish(CareAgent a)=>LegacyWishesEnabled&&a.role==CareRole.Resident&&(a.wish==null||minute>=a.wish.expires);
        public List<CareOption> WishOptions(CareAgent a)
        {
            var choices=new List<CareOption>();if(a.role!=CareRole.Resident)return choices;
            if(IsNight){choices.Add(new CareOption("QUIET",WishTitle("QUIET"),90));return choices;}
            choices.Add(new CareOption("READ",WishTitle("READ"),a.history.Contains("教师")?85:a.personality==1?80:30));
            choices.Add(new CareOption("FRIEND",WishTitle("FRIEND"),a.Personality.social*40+(a.personality==9?25:0)));
            if(families.Any(x=>x.linkedResident==residents.IndexOf(a)))choices.Add(new CareOption("CALL",WishTitle("CALL"),a.personality==10?95:30+a.loneliness*.25f));
            if(a.hygieneSupport==CareSupport.Independent)choices.Add(new CareOption("INDEPENDENT",WishTitle("INDEPENDENT"),a.Personality.independence*70+(a.personality==3?25:0)));
            choices.Add(new CareOption("MEMORIES",WishTitle("MEMORIES"),a.personality==4||a.personality==8?85:40));
            choices.Add(new CareOption("QUIET",WishTitle("QUIET"),a.personality==1||a.personality==2?85:a.tiredness*.5f));
            return choices;
        }
        void SelectWish(CareAgent a,CareChoice choice,string source)
        {
            if(!NeedsWish(a))return;
            if(a.wish!=null&&a.wish.state=="进行中")
            {a.wish.state="本轮未完成";a.wish.outcome="规划轮次结束，依据当前事实重新选择";Event(a,"愿望顺延",a.wish.title+"：本轮没有完成");}
            var choices=WishOptions(a);var chosen=choices.FirstOrDefault(x=>x.id==choice.wishId);
            bool model=source.StartsWith("LLM",StringComparison.Ordinal)&&chosen!=null;
            if(!model)chosen=choices.OrderByDescending(x=>x.score).First();
            a.wish=new CareWish{kind=chosen.id,title=chosen.description,source=model?source:"规则愿望 · 性格与时段",reason=model?choice.reason:"根据性格、经历和当前时段安排",created=minute,expires=(Mathf.Floor(minute/240)+1)*240};
            a.lifeRevision++;
            Record(new CareDecisionRecord{runId=runId,time=Clock,minute=minute,agentId=a.id,name=a.name,role=a.role.ToString(),trigger="四小时小愿望",source=a.wish.source,
                action="WISH_"+chosen.id,reason=a.wish.reason,result="想做："+chosen.description+"；尚未完成"});
            a.Remember(Clock+" 我想"+chosen.description);
        }
        bool Wants(CareAgent a,string kind)=>LegacyWishesEnabled&&a.wish!=null&&a.wish.state=="进行中"&&a.wish.kind==kind;
        void FulfilWish(CareAgent a,string kind,string fact)
        {
            if(!Wants(a,kind))return;
            a.wish.state="已完成";a.wish.outcome=fact;a.wish.completed=minute;wishesCompleted++;a.lifeRevision++;
            a.satisfaction=Mathf.Min(100,a.satisfaction+4);Event(a,"愿望实现",a.wish.title+"："+fact);
        }
        void LifeNotice(CareAgent a)
        {
            a.lifeRevision++;InvalidateDecision(a);
            if(!a.sleeping)a.nextDecision=Mathf.Min(a.nextDecision,minute+2);
        }
        public bool PrefersOnly(CareTask t)=>t.state==CareTaskState.Waiting&&t.preferredCaregiver>=0&&!t.preferenceReleased&&minute<t.preferenceUntil&&IsOnDuty(caregivers[t.preferredCaregiver]);
        public bool CanServePreference(CareTask t,CareAgent c)=>!PrefersOnly(t)||caregivers[t.preferredCaregiver]==c;
        int FamiliarCarer(CareAgent a,string kind)
        {
            int required=kind=="Meal"||kind=="Social"?1:kind=="Reassure"&&a.worry>80?3:2;
            return Enumerable.Range(0,caregivers.Count).Where(i=>IsOnDuty(caregivers[i])&&caregivers[i].level>=required&&a.trust[i]>=60)
                .OrderByDescending(i=>a.trust[i]).DefaultIfEmpty(-1).First();
        }
        void AddFamiliarChoices(CareAgent a,List<CareOption> options)
        {
            foreach(var option in options.Where(x=>x.id.StartsWith("REQUEST_")).ToArray())
            {
                string kind=option.id.Substring(8);int index=FamiliarCarer(a,kind);if(index<0)continue;
                var c=caregivers[index];
                options.Add(new CareOption("FAMILIAR_"+kind,"希望由熟悉的"+c.name+"处理"+option.description+"；愿意等至多"+Mathf.Min(60,a.Personality.patience)+"分钟，可随时改为接受其他护工",option.score+(a.personality==4?18:3)));
            }
        }
        void ReleasePreference(CareTask task,string reason)
        {
            if(task.preferredCaregiver<0||task.preferenceReleased||task.state!=CareTaskState.Waiting)return;
            task.preferenceReleased=true;var r=ResidentOf(task);LifeNotice(r);
            foreach(var c in caregivers)if(IsOnDuty(c)&&c.taskId<0&&c.level>=task.difficulty){WakeCaregiver(c);c.nextDecision=Mathf.Min(c.nextDecision,minute+2);}
            Event(r,"调整照护人选",reason+"，T"+task.id+"接受其他合适护工",task.id);
        }
        bool HasMeeting(CareAgent a)=>meetings.Any(x=>x.Active&&(MeetingFrom(x)==a||MeetingTo(x)==a));
        public int LoungeReservations()
        {
            var ids=new HashSet<int>(residents.Select((a,i)=>new{a,i}).Where(x=>x.a.arrivalAction=="娱乐活动"||x.a.arrivalAction=="阅读书报").Select(x=>x.i));
            foreach(var m in meetings.Where(x=>x.Active)){ids.Add(m.from);ids.Add(m.to);}
            return ids.Count;
        }
        bool CanInvite(CareAgent a,CareAgent target)=>a!=target&&!IsNight&&a.mobilitySupport<=CareSupport.Prompt&&target.mobilitySupport<=CareSupport.Prompt&&minute>=a.nextInvitation&&!HasMeeting(a)&&!HasMeeting(target)&&!target.sleeping&&target.taskId<0&&LoungeReservations()+2<=loungeCapacity;
        void AddResidentLifeOptions(CareAgent a,List<CareOption> options)
        {
            int index=residents.IndexOf(a);
            foreach(var m in meetings.Where(x=>x.state=="等待答复"&&x.to==index))
            {
                var friend=MeetingFrom(m);
                options.Add(new CareOption("ACCEPT_INVITE_"+m.id,"接受"+friend.name+"的聊天邀请，去娱乐室会面",a.friendship[m.from]*.6f+a.Personality.social*15+(Wants(a,"FRIEND")?25:0)));
                options.Add(new CareOption("DECLINE_INVITE_"+m.id,"婉拒"+friend.name+"的邀请，先处理自己的安排",Mathf.Max(a.hunger,a.tiredness)-25));
            }
            if(!IsNight&&a.mobilitySupport<=CareSupport.Prompt&&LoungeReservations()<loungeCapacity)
                options.Add(new CareOption("READ","到娱乐室安静读书报",25+(a.history.Contains("教师")?12:0)+(Wants(a,"READ")?38:0)+(ActiveLife("READING")!=null?20:0)));
            var target=residents.Where(x=>CanInvite(a,x)).OrderByDescending(x=>a.friendship[residents.IndexOf(x)]).FirstOrDefault();
            if(target!=null)options.Add(new CareOption("INVITE_"+target.id,"邀请"+target.name+"去娱乐室聊天，对方可以拒绝；到场交流后才增进关系",a.loneliness*.6f+a.Personality.social*12+(Wants(a,"FRIEND")?28:0)));
            if(Wants(a,"CALL")&&minute>=a.nextFamilyCall&&families.Any(x=>x.linkedResident==residents.IndexOf(a))&&!options.Any(x=>x.id=="FAMILY"))options.Add(new CareOption("FAMILY","联系家属，希望通一次电话",65));
            if(Wants(a,"INDEPENDENT")&&a.hygieneSupport==CareSupport.Independent&&!IsNight&&FacilityAvailable("自主清洁",2)&&!options.Any(x=>x.id=="WASH"))options.Add(new CareOption("WASH","自己完成洗漱，实践独立生活的小愿望",66));
            if(Wants(a,"MEMORIES")&&!options.Any(x=>x.id=="REQUEST_Social"))options.Add(new CareOption("REQUEST_Social","请护工陪自己聊聊往事",65));
            foreach(var o in options)
            {
                if(Wants(a,"QUIET")&&o.id=="REST")o.score+=38;
                if(Wants(a,"INDEPENDENT")&&o.id=="WASH")o.score+=16;
                if(Wants(a,"MEMORIES")&&o.id=="REQUEST_Social")o.score+=18;
                if(ActiveLife("NOISE")!=null&&(a.personality==1||a.personality==2))
                {if(o.id=="LEISURE"||o.id=="READ"||o.id.StartsWith("INVITE_"))o.score-=35;if(o.id=="REST")o.score+=25;}
            }
            AddFamiliarChoices(a,options);
        }
        public bool Invite(CareAgent from,CareAgent to)
        {
            if(from==null||to==null||!residents.Contains(from)||!residents.Contains(to)||from.taskId>=0||from.route.Count>0||from.actionUntil>minute||!CanInvite(from,to))return false;
            if(!Walk(from,FacilityPoint("Lounge",from),"等候聊天伙伴",0))return false;
            var m=new CareMeeting{id=++meetingSequence,from=residents.IndexOf(from),to=residents.IndexOf(to),created=minute,expires=minute+90};meetings.Add(m);
            from.meetingId=m.id;from.nextInvitation=minute+240;from.nextDecision=minute+25;LifeNotice(to);
            Event(from,"发出邀请","邀请"+to.name+"在娱乐室聊天，等待对方决定");Event(to,"收到邀请",from.name+"邀请聊天，可以接受或婉拒");return true;
        }
        public bool AnswerInvitation(CareAgent a,int id,bool accept)
        {
            var m=meetings.FirstOrDefault(x=>x.id==id&&x.state=="等待答复"&&MeetingTo(x)==a&&minute<x.expires);
            if(m==null||IsNight||a.taskId>=0||a.route.Count>0||a.actionUntil>minute)return false;
            if(!accept){EndMeeting(m,"已婉拒",a.name+"选择先处理自己的安排");a.nextDecision=minute+2;return true;}
            if(!Walk(a,FacilityPoint("Lounge",a),"前往伙伴身边",0))return false;
            m.state="赴约中";m.expires=minute+120;a.meetingId=m.id;a.nextInvitation=minute+240;a.nextDecision=minute+30;
            LifeNotice(MeetingFrom(m));Event(a,"接受邀请","答应与"+MeetingFrom(m).name+"见面，正在前往");return true;
        }
        void EndMeeting(CareMeeting m,string state,string outcome)
        {
            if(!m.Active)return;m.state=state;m.outcome=outcome;
            foreach(int index in new[]{m.from,m.to})
            {
                var a=residents[index];
                if(a.meetingId==m.id){a.meetingId=-1;a.route.Clear();a.arrivalAction="";a.actionUntil=0;a.activity=state;a.nextDecision=minute+3;}
                LifeNotice(a);Event(a,"伙伴会面",outcome);
            }
        }
        void LeaveMeeting(CareAgent a,string reason)
        {foreach(var m in meetings.Where(x=>x.Active&&(MeetingFrom(x)==a||MeetingTo(x)==a)).ToArray())EndMeeting(m,"已结束",a.name+reason);}
        bool ApplyLifeAction(CareAgent a,string id,out bool handled)
        {
            handled=true;
            if(id.StartsWith("FAMILIAR_"))
            {
                string kind=id.Substring(9);int index=FamiliarCarer(a,kind);if(index<0)return false;
                if(CommunicationModelEnabled)return BeginCareConversation(a.id,kind,caregivers[index].id)!=null;
                var t=CreateTask(a,kind);if(t==null)return false;t.preferredCaregiver=index;t.preferenceUntil=minute+Mathf.Min(60,a.Personality.patience);
                Event(a,"熟人照护选择","希望"+caregivers[index].name+"来帮忙；其他护工暂缓认领，最多等"+(t.preferenceUntil-minute)+"分钟",t.id);return true;
            }
            if(id=="ACCEPT_ANY")
            {var t=Task(a.taskId);if(t==null||!PrefersOnly(t))return false;ReleasePreference(t,"自主决定调整人选");a.nextDecision=minute+15;return true;}
            if(id=="READ")return Walk(a,FacilityPoint("Lounge",a),"阅读书报",30);
            if(id.StartsWith("INVITE_"))return Invite(a,residents.FirstOrDefault(x=>x.id==id.Substring(7)));
            if(id.StartsWith("ACCEPT_INVITE_")&&int.TryParse(id.Substring(14),out var accepted))return AnswerInvitation(a,accepted,true);
            if(id.StartsWith("DECLINE_INVITE_")&&int.TryParse(id.Substring(15),out var declined))return AnswerInvitation(a,declined,false);
            if(id=="WAIT_FRIEND"){a.nextDecision=minute+20;return true;}
            if(id=="LEAVE_MEETING"){LeaveMeeting(a,"决定先照顾自己的需要");return true;}
            if(id.StartsWith("COORDINATE_")&&int.TryParse(id.Substring(11),out var taskId))
            {
                var t=Task(taskId);if(t==null||t.state!=CareTaskState.Waiting||!PrefersOnly(t))return false;
                t.alternativeOffered=true;t.coordinationRequested=false;LifeNotice(ResidentOf(t));a.nextDecision=minute+60;
                Event(a,"协调照护","已向"+ResidentOf(t).name+"提出替代护工方案，仍由老人决定是否接受",t.id);return true;
            }
            handled=false;return false;
        }
        public CareLifeEvent ActiveLife(string kind)=>lifeEvents.LastOrDefault(x=>x.kind==kind&&x.state=="进行中"&&minute<x.expires);
        public bool CanReceiveCall(CareAgent a)=>!a.sleeping&&Task(a.taskId)?.state!=CareTaskState.Serving;
        public bool StartLifeEvent(string kind,int resident=-1,bool manual=false)
        {
            if(ActiveLife(kind)!=null||new[]{"READING","PHONE","NOISE","INSOMNIA"}.All(x=>x!=kind))return false;
            if((kind=="INSOMNIA")!=IsNight)return false;
            if(kind=="READING"&&minute-lastReading<180)return false;
            if(residents.Count==0||resident>=residents.Count||resident< -1)return false;
            if(resident<0)resident=Seeded(lifeSequence+1,9,residents.Count);
            if(kind=="PHONE")
            {
                var linked=families.Select(x=>x.linkedResident).Where(x=>x>=0&&x<residents.Count).Distinct().ToArray();
                if(linked.Length==0)return false;
                if(!linked.Contains(resident))resident=linked[Seeded(lifeSequence+1,19,linked.Length)];
            }
            var r=residents[resident];var e=new CareLifeEvent{id=++lifeSequence,kind=kind,resident=kind=="PHONE"||kind=="INSOMNIA"?resident:-1,created=minute,expires=minute+(kind=="PHONE"?120:90)};
            if(kind=="READING")
            {e.title="娱乐室读报时段";e.description="娱乐室开放安静读报，愿意参加的人可以自主前往";lastReading=minute;}
            else if(kind=="PHONE")
            {e.title=r.name+"的家属有空来电";e.description="家属临时有空，想了解近况；双方合适时才能通话";LifeNotice(families.First(x=>x.linkedResident==resident));}
            else if(kind=="NOISE")
            {
                e.title="娱乐室有些热闹";e.description="交谈声变大，喜欢安静的人可能调整活动地点";
                foreach(var a in residents.Where(x=>(x.personality==1||x.personality==2)&&Facility("Lounge").bounds.Contains(x.position)))
                {a.worry=Mathf.Min(100,a.worry+4);Event(a,"环境感受","身处娱乐室，交谈声让我有些分心");}
            }
            else
            {
                if(r.taskId>=0||r.meetingId>=0)return false;
                e.title=r.name+"夜里醒来";e.description="夜里暂时没有睡意，可以继续休息或请求安抚";
                r.sleeping=false;r.route.Clear();r.arrivalAction="";r.actionUntil=0;r.activity="夜间醒来";r.worry=Mathf.Max(45,r.worry);LifeNotice(r);
            }
            lifeEvents.Add(e);Event(manager,manual?"院长安排":"生活事件",e.title+"："+e.description);
            if(manual)Intervention("生活机会",e.title+"已安排；是否参加仍由各角色自主决定");
            if(e.resident>=0)Event(r,"生活事件",e.description);
            if(kind=="READING"||kind=="NOISE")foreach(var a in residents.Where(x=>!x.sleeping&&x.taskId<0&&x.route.Count==0&&x.actionUntil<=minute))LifeNotice(a);
            return true;
        }
        void ResolveLife(CareLifeEvent e,string outcome)
        {if(e==null||e.state!="进行中")return;e.state="已回应";e.outcome=outcome;Event(e.resident>=0?ResidentOf(e):manager,"生活事件结果",e.title+"："+outcome);}
        void CompleteLifeActivity(CareAgent a,string activity)
        {
            if(activity=="自主清洁")FulfilWish(a,"INDEPENDENT","已自行到浴室完成洗漱");
            if(activity=="安静休息"||activity=="睡眠")FulfilWish(a,"QUIET","已在房间完成一段休息");
            if(activity=="阅读书报")
            {
                a.loneliness=Mathf.Max(0,a.loneliness-18);a.worry=Mathf.Max(0,a.worry-5);FulfilWish(a,"READ","已在娱乐室完成30分钟阅读");
                var e=ActiveLife("READING");if(e!=null&&!e.participants.Contains(residents.IndexOf(a)))
                {e.participants.Add(residents.IndexOf(a));e.outcome=e.participants.Count+"位老人实际完成阅读";}
            }
            if(activity=="安静休息")foreach(var e in lifeEvents.Where(x=>x.kind=="INSOMNIA"&&x.resident==residents.IndexOf(a)&&x.state=="进行中").ToArray())ResolveLife(e,"自主选择安静休息并已完成");
        }
        void CompleteLifeService(CareAgent r,CareAgent c,CareTask task)
        {
            if(task.kind=="Social")FulfilWish(r,"MEMORIES",c.name+"已完成陪伴交流");
            if(task.kind=="Reassure")foreach(var e in lifeEvents.Where(x=>x.kind=="INSOMNIA"&&x.resident==task.resident&&x.state=="进行中").ToArray())ResolveLife(e,c.name+"完成了安抚服务");
        }
        void CompleteLifeCall(CareAgent r,CareAgent family)
        {
            RecordFamilyInformation(r,family,true);
            FulfilWish(r,"CALL",family.name+"已来电并完成问候");
            foreach(var e in lifeEvents.Where(x=>x.kind=="PHONE"&&x.resident==family.linkedResident&&x.state=="进行中").ToArray())ResolveLife(e,"家属与老人实际完成通话");
        }
        void AdvanceLife()
        {
            foreach(var t in tasks.Where(x=>x.state==CareTaskState.Waiting&&x.preferredCaregiver>=0&&!x.preferenceReleased).ToArray())
                if(minute>=t.preferenceUntil||!IsOnDuty(caregivers[t.preferredCaregiver]))ReleasePreference(t,"约定等待时间结束或熟悉的护工已下班");
            foreach(var m in meetings.Where(x=>x.Active).ToArray())
            {
                var from=MeetingFrom(m);var to=MeetingTo(m);
                if(IsNight||minute>=m.expires||from.taskId>=0||to.taskId>=0)
                {EndMeeting(m,"已结束",IsNight?"夜间休息时段，会面结束":minute>=m.expires?"未在约定时间内完成会面，没有增加关系分":"一方需要照护，先结束会面");continue;}
                if(m.state=="赴约中"&&from.route.Count==0&&to.route.Count==0&&Facility("Lounge").bounds.Contains(from.position)&&Facility("Lounge").bounds.Contains(to.position))
                {
                    m.state="交谈中";m.togetherSince=minute;from.activity="与"+to.name+"聊天";to.activity="与"+from.name+"聊天";
                    Event(from,"伙伴到场",to.name+"已到场，开始交流");Event(to,"伙伴到场",from.name+"已到场，开始交流");
                }
                if(m.state=="交谈中"&&minute-m.togetherSince>=20)
                {
                    if(FoundationEnabled)SharedExperience(from,to,"meeting:"+m.id,"伙伴会面");else {ChangeFriend(from,to,7);ChangeFriend(to,from,7);}
                    from.loneliness=Mathf.Max(0,from.loneliness-(FoundationEnabled?(UnderstandsContact(from,to)?8:0):32));to.loneliness=Mathf.Max(0,to.loneliness-(FoundationEnabled?(UnderstandsContact(to,from)?8:0):32));meetingsCompleted++;
                    FulfilWish(from,"FRIEND","和"+to.name+"实际交流20分钟");FulfilWish(to,"FRIEND","和"+from.name+"实际交流20分钟");
                    EndMeeting(m,"已完成",from.name+"与"+to.name+"共同交流20分钟，彼此熟悉度提高7点");
                }
            }
            foreach(var e in lifeEvents.Where(x=>x.state=="进行中").ToArray())
            {
                if(e.kind=="INSOMNIA")
                {
                    var r=ResidentOf(e);if(r.sleeping&&minute-(r.actionUntil-r.actionMinutes)>=20)ResolveLife(e,"自主回到床边，已经连续休息20分钟");
                }
                if(e.state!="进行中"||minute<e.expires)continue;
                if(e.kind=="READING"&&e.participants.Count>0)ResolveLife(e,e.participants.Count+"位老人实际完成阅读");
                else if(e.kind=="NOISE")ResolveLife(e,"热闹时段结束，娱乐室恢复安静");
                else{e.state="已结束";e.outcome="时段结束，没有记录到完成回应";Event(e.resident>=0?ResidentOf(e):manager,"生活事件结束",e.title+"："+e.outcome);}
            }
            if(lifeEventsEnabled&&minute>=nextLifeEvent)
            {
                nextLifeEvent=minute+240;
                if(IsNight)
                {int index=residents.FindIndex(x=>x.taskId<0&&x.meetingId<0&&x.sleeping);if(index>=0)StartLifeEvent("INSOMNIA",index);}
                else StartLifeEvent(new[]{"READING","PHONE","NOISE"}[lifeSequence%3]);
            }
        }
        void AppendLifeContext(CareAgent a,StringBuilder text)
        {
            if(a.role==CareRole.Resident)
            {
                if(!LegacyWishesEnabled)text.AppendLine("本局停用四小时小愿望与奖励；依据当前需要、个人偏好和实际机会选择行动。");
                else if(NeedsWish(a))text.AppendLine("本轮还需选择一个小愿望。请在JSON中同时给出wishId，候选："+string.Join("；",WishOptions(a).Select(x=>x.id+"="+x.description))+"。这是意愿，不能宣称已完成。");
                else if(a.wish!=null)text.AppendLine("本轮小愿望："+a.wish.title+"，状态："+a.wish.state+"；来源："+a.wish.source);
                int familiar=Array.IndexOf(a.trust,a.trust.Max());text.AppendLine("最信任的护工："+caregivers[familiar].name+"，信任"+(int)a.trust[familiar]+"；"+(IsOnDuty(caregivers[familiar])?"在岗":"不在岗"));
                var friend=residents.Where(x=>x!=a).OrderByDescending(x=>a.friendship[residents.IndexOf(x)]).FirstOrDefault();if(friend!=null)text.AppendLine("熟悉的伙伴："+friend.name+"，熟悉度"+(int)a.friendship[residents.IndexOf(friend)]);
                var t=Task(a.taskId);if(t!=null&&PrefersOnly(t))text.AppendLine("已有服务希望由"+caregivers[t.preferredCaregiver].name+"处理，还可等"+Mathf.CeilToInt(t.preferenceUntil-minute)+"分钟；是否接受别人由你决定。");
            }
            foreach(var e in lifeEvents.Where(x=>x.state=="进行中"&&a.role!=CareRole.Family&&(x.resident<0||!PersonalInformationEnabled&&a.role==CareRole.Manager||a.role==CareRole.Resident&&ResidentOf(x)==a||PersonalInformationEnabled&&x.participantIds.Contains(a.id))).Take(2))
                if(a.role!=CareRole.Device)text.AppendLine("已发生的生活事件："+e.title+"；"+e.description+"；"+e.outcome);
        }
    }
}
