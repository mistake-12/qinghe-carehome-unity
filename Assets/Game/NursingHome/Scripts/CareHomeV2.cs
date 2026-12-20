using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public readonly List<CareRoomPlacement> roomPlacements=new List<CareRoomPlacement>();
        public readonly List<CareShift> weekShifts=new List<CareShift>();
        public readonly List<CareWeekActivity> weekActivities=new List<CareWeekActivity>();
        public readonly List<CareSocialGroup> socialGroups=new List<CareSocialGroup>();
        public readonly List<CarePhone> phones=new List<CarePhone>();
        public readonly List<CareMessage> messages=new List<CareMessage>();
        public readonly List<CareContact> contacts=new List<CareContact>();
        public readonly List<CareEscort> escorts=new List<CareEscort>();
        public readonly List<CareComplaint> complaints=new List<CareComplaint>();
        public float reputation=80;
        float lastV2Minute;
        int complaintSerial,messageSerial;
        static readonly string[] Weekdays={"一","二","三","四","五","六","日"};

        void AssignV2Beds()
        {
            roomPlacements.Clear();
            var beds=map.personSlots.Where(x=>x.role=="Resident"&&map.rooms.Any(r=>r.id==x.roomId&&r.kind=="Resident")).ToList();
            if(beds.Count<residents.Count||beds.Select(x=>x.bedId).Distinct().Count()!=beds.Count)
                throw new InvalidOperationException("Residential beds must have 24 unique IDs.");
            var nurse=Facility("Nurse").servicePoint;var dining=Facility("Dining").servicePoint;
            var cinema=Facility("Cinema").servicePoint;var stage=Facility("Stage").servicePoint;var quiet=Facility("Quiet").servicePoint;
            var distances=new Dictionary<string,float[]>();
            foreach(var bed in beds)distances[bed.bedId]=new[]{navigation.Distance(bed.position,nurse),navigation.Distance(bed.position,dining),
                navigation.Distance(bed.position,cinema),navigation.Distance(bed.position,stage),navigation.Distance(bed.position,quiet)};
            var initialOptions=housingOperations?residents.ToDictionary(x=>x.id,x=>EvaluateHousingOptions(
                HousingProfile(x),beds,new List<CareAgent>(),new List<HousingApplication>())):null;
            var initialPlan=housingOperations?(housingPairAware?PairAwarePlan(initialOptions):CareHousingMatching.Solve(initialOptions,housingPolicyVersion)):null;
            lastHousingPlan=initialPlan;
            if(housingOperations&&initialPlan.choices.Count!=residents.Count)
                throw new InvalidOperationException("Initial residents cannot all be placed with consent and necessary routes.");
            var occupied=new Dictionary<string,CareAgent>();
            foreach(var resident in residents.OrderByDescending(x=>x.careTier).ThenByDescending(x=>x.mobilitySupport).ThenBy(x=>x.id))
            {
                HomePersonSlot chosen=null;float best=float.PositiveInfinity;
                foreach(var bed in beds)
                {
                    var d=distances[bed.bedId];var room=map.rooms.First(x=>x.id==bed.roomId);
                    float score=(resident.careTier==CareTier.C?2.0f:resident.careTier==CareTier.B?1.2f:.6f)*d[0]
                        +(resident.Personality.social>1.2f?1.0f:.55f)*(d[1]+d[2]+d[3])/3f;
                    if(housingOperations)
                    {
                        if(initialPlan.choices.First(x=>x.applicationId==resident.id).bedId==bed.bedId){chosen=bed;break;}
                        continue;
                    }
                    if(resident.personality==1||resident.personality==6)score+=Mathf.Max(0,28-d[3])*.7f;
                    if(room.capacity==2)
                    {
                        score+=resident.Personality.independence> .8f?9:3;
                        if(occupied.TryGetValue(room.id,out var roommate))
                            score+=Mathf.Abs(resident.Personality.social-roommate.Personality.social)*7+
                                (resident.personality==1&&roommate.personality==0||roommate.personality==1&&resident.personality==0?8:0);
                    }
                    if(score<best){best=score;chosen=bed;}
                }
                if(chosen==null)throw new InvalidOperationException("A resident has no available bed.");
                beds.Remove(chosen);
                resident.roomId=chosen.roomId;resident.bedId=chosen.bedId;resident.position=chosen.position;
                if(resident.body)resident.body.position=resident.position;
                occupied[resident.roomId]=resident;
                var metrics=distances[chosen.bedId];
                var placement=new CareRoomPlacement{residentId=resident.id,roomId=resident.roomId,bedId=resident.bedId,
                    nurse=metrics[0],dining=metrics[1],cinema=metrics[2],stage=metrics[3],quiet=metrics[4],
                    reason=resident.careTier==CareTier.C?"重视到护理点的路线，并核对活动到场代价":resident.Personality.social>1.2f?"重视到公共活动的路线":"兼顾照护、安静与居住偏好"};
                if(housingOperations)placement.reason="政策 v"+housingPolicyVersion+" · 开局整体分配；"+
                    string.Join("，",initialPlan.choices.First(x=>x.applicationId==resident.id).costs.Select(x=>x.ruleId+"="+x.cost.ToString("F2")));
                foreach(var facility in map.rooms.Where(x=>x.kind!="Resident"&&x.kind!="NightStaff"&&x.kind!="Arrival"))
                    placement.facilities.Add(new CareFacilityDistance{roomId=facility.id,title=facility.title,
                        distance=navigation.Distance(chosen.position,facility.servicePoint)});
                roomPlacements.Add(placement);
            }
            foreach(var view in FindObjectsOfType<CareDeviceVisual>())
            {
                if(view.deviceId==null||view.deviceId.Length<3||!int.TryParse(view.deviceId.Substring(2),out int number)||number<1||number>residents.Count)continue;
                var resident=residents[number-1];var room=Home(resident);bool second=resident.bedId.EndsWith("B2",StringComparison.Ordinal);
                if(view.deviceId.StartsWith("BE",StringComparison.Ordinal))view.transform.position=BedPoint(resident)+new Vector2(second?1.25f:-1.25f,1.25f);
                else if(view.deviceId.StartsWith("EE",StringComparison.Ordinal))view.transform.position=new Vector2(room.bounds.xMax-.7f,room.bounds.yMax-.65f);
                else if(view.deviceId.StartsWith("SE",StringComparison.Ordinal))view.transform.position=BedPoint(resident)+new Vector2(second?1.1f:-1.1f,-1.1f);
            }
        }

        void InitializeV2()
        {
            weekShifts.Clear();weekActivities.Clear();socialGroups.Clear();phones.Clear();messages.Clear();contacts.Clear();escorts.Clear();complaints.Clear();
            reputation=80;complaintSerial=messageSerial=0;lastV2Minute=minute;
            int[][] early={new[]{0,1},new[]{0},new[]{2},new[]{1},new[]{0},new[]{2},new[]{1}};
            int[] late={2,1,0,2,1,0,2};
            int[][] night={new[]{6,7},new[]{7,8},new[]{6,8},new[]{6,7},new[]{7,8},new[]{6,8},new[]{6,7,8}};
            for(int day=0;day<7;day++)
            {
                foreach(int i in early[day])AddShift(caregivers[i],day,360,840);
                AddShift(caregivers[late[day]],day,840,1320);
                foreach(int i in night[day])AddShift(caregivers[i],day,1320,1800);
                if(day<4)AddShift(nurses[0],day,480,1200);
                if(day==0||day==2||day==4||day==6)AddShift(nurses[1],day,1200,1920);
                if(day<5)AddShift(careLead,day,480,960);
            }
            socialGroups.Add(new CareSocialGroup{id="G-READ",title="读报小组",interest="阅读"});
            socialGroups.Add(new CareSocialGroup{id="G-FILM",title="电影小组",interest="电影"});
            socialGroups.Add(new CareSocialGroup{id="G-CHESS",title="棋友会",interest="棋类"});
            socialGroups.Add(new CareSocialGroup{id="G-MUSIC",title="合唱小组",interest="音乐"});
            foreach(var resident in residents.Select((r,i)=>new{r,i}))
                phones.Add(new CarePhone{residentId=resident.r.id,owned=resident.i%4!=3,skill=32+Seeded(resident.i,91,58),
                    battery=55+Seeded(resident.i,92,46),nextUse=minute+70+resident.i*4});
            GenerateWeek(0);
        }
        void AddShift(CareAgent staff,int day,int start,int end)
        {weekShifts.Add(new CareShift{staffId=staff.id,day=day,start=start,end=end,zone=staff.role==CareRole.Caregiver?ZoneName(staff.workZone):"全院"});}
        bool ScheduledNow(CareAgent staff)
        {
            if(staff==null||!staff.recruited)return false;
            return ScheduledAt(staff,Mathf.FloorToInt(minute/1440)%7,Mathf.FloorToInt(minute)%1440);
        }
        public string ShiftLabel(CareAgent staff,int day)
        {
            var s=weekShifts.FirstOrDefault(x=>x.staffId==staff.id&&x.day==day&&x.published);
            return s==null?"休":(s.start/60).ToString("00")+"–"+(s.end/60%24).ToString("00");
        }
        public void CycleShift(CareAgent staff,int day)
        {
            if(staff==null||!staff.recruited)return;
            var current=weekShifts.FirstOrDefault(x=>x.staffId==staff.id&&x.day==day);
            int next=current==null?0:current.start==360?1:current.start==840?2:current.start==1320?3:0;
            if(current!=null)weekShifts.Remove(current);
            if(next<3)AddShift(staff,day,new[]{360,840,1320}[next],new[]{840,1320,1800}[next]);
            Event(manager,"调整周班表",staff.name+" 周"+Weekdays[day]+"改为"+ShiftLabel(staff,day));
            Intervention("周班表",staff.name+" 周"+Weekdays[day]+"班次已修改");SaveSnapshot("周班表调整");
        }
        public int UncoveredShiftCount()
        {
            int missing=0;
            foreach(int day in Enumerable.Range(0,7))foreach(int start in new[]{360,840,1320})
                if(PlannedCoverage(day,start,start+480)[0]<2)missing++;
            return missing;
        }
        void GenerateWeek(int week)
        {
            string[] titles={"本周介绍与读报","手工与书画","老电影场","手机使用互助","家属探访时段","电影欣赏","合唱排练","小舞台分享","安静阅读","棋友会","电影欣赏","朋友讨论电影","老人故事分享","舞台开放麦","歌曲欣赏","家属共同活动","家属节目","自由联系","自选兴趣","本周回顾","安静休息"};
            string[] kinds={"Reading","Workshop","Cinema","Phone","Visiting","Cinema","Music","Stage","Quiet","Chess","Cinema","Cinema","Story","Stage","Music","Visiting","Stage","Phone","Workshop","Story","Quiet"};
            for(int day=0;day<7;day++)for(int slot=0;slot<3;slot++)
            {
                int i=day*3+slot;string kind=kinds[i];
                string room=kind=="Cinema"?"R03":kind=="Stage"?"R10":kind=="Visiting"?"R15":kind=="Music"?"R17":
                    kind=="Workshop"?"R20":kind=="Quiet"?"R24":kind=="Phone"?"R15":"P02";
                string group=kind=="Cinema"?"G-FILM":kind=="Music"?"G-MUSIC":kind=="Chess"?"G-CHESS":kind=="Reading"?"G-READ":"";
                weekActivities.Add(new CareWeekActivity{id="W"+week+"-D"+day+"-S"+slot,week=week,day=day,start=new[]{570,900,1140}[slot],
                    duration=kind=="Cinema"?75:kind=="Stage"?60:45,title=titles[i],kind=kind,roomId=room,capacity=kind=="Cinema"?8:6,groupId=group});
            }
        }
        public void CycleActivity(CareWeekActivity session)
        {
            if(session==null||session.state!="已发布"||session.booked.Count>0||ActivityAt(session)<=minute+60)return;
            string[] kinds={"Cinema","Stage","Workshop","Music","Quiet","Reading"};
            int next=(Array.IndexOf(kinds,session.kind)+1+kinds.Length)%kinds.Length;
            session.kind=kinds[next];session.title=new[]{"电影欣赏","平层舞台表演","手工创作","合唱时段","安静阅读","读报交流"}[next];
            session.roomId=new[]{"R03","R10","R20","R17","R24","P02"}[next];
            session.groupId=session.kind=="Cinema"?"G-FILM":session.kind=="Music"?"G-MUSIC":session.kind=="Reading"?"G-READ":"";
            session.capacity=session.kind=="Cinema"?8:6;session.duration=session.kind=="Cinema"?75:session.kind=="Stage"?60:45;
            Event(manager,"修改活动周历",session.id+"改为"+session.title);Intervention("活动周历",session.id+"已修改");SaveSnapshot("活动周历调整");
        }
        float ActivityAt(CareWeekActivity session)=>session.week*10080+session.day*1440+session.start;
        bool BaseV2Reserved(CareAgent staff)=>staff!=null&&(!string.IsNullOrEmpty(staff.v2EscortSessionId)||
            weekActivities.Any(x=>x.hostId==staff.id&&(x.state=="已发布"||x.state=="进行中")&&minute<ActivityAt(x)+x.duration));
        bool V2Reserved(CareAgent staff)=>BaseV2Reserved(staff)||ConversationReserved(staff)||HandoverReserved(staff);
        void AddV2Options(CareAgent a,List<CareOption> options)
        {
            if(a.role==CareRole.Resident)
            {
                var next=weekActivities.Where(x=>x.state=="已发布"&&ActivityAt(x)>=minute+12&&ActivityAt(x)<=minute+125&&
                    !x.booked.Contains(a.id)&&x.booked.Count<x.capacity).OrderBy(x=>ActivityAt(x)).FirstOrDefault();
                if(next!=null)
                {
                    float interest=next.kind=="Cinema"||next.kind=="Music"?a.Personality.social*16:next.kind=="Quiet"?(2-a.Personality.social)*20:12;
                    if(housingOperations)interest+=next.kind=="Cinema"?(a.movieInterest-50)*.35f:
                        next.kind=="Quiet"?(a.privacyNeed-50)*.30f:(a.communicationInitiative-50)*.12f;
                    interest+=PersonalActivityPreference(a,next.kind);
                    options.Add(new CareOption("V2_BOOK_"+next.id,"报名"+next.title+"；到场与陪护另行确认",35+interest+(a.loneliness>55?14:0)));
                }
                var phone=Phone(a);
                if(phone!=null&&phone.owned&&phone.online&&phone.battery>=12&&minute>=phone.nextUse&&!IsNight)
                {
                    var family=families.FirstOrDefault(x=>x.linkedResident==residents.IndexOf(a));
                    if(family!=null&&CanReceiveCall(a)&&!contacts.Any(x=>x.state=="进行中"&&x.residentId==a.id))
                        options.Add(new CareOption("V2_PHONE","用手机联系家属；双方接通并交谈后才改善联系",a.loneliness*.7f+phone.skill*.18f+PersonalChannelPreference(a,CareCommunicationChannel.Phone)));
                    var friend=residents.Where(x=>x!=a&&Phone(x)?.owned==true).OrderByDescending(x=>a.friendship[residents.IndexOf(x)]).FirstOrDefault();
                    if(friend!=null)options.Add(new CareOption("V2_MESSAGE_"+friend.id,"给"+friend.name+"发送消息，等对方阅读并回应",a.loneliness*.65f+35+
                        (housingOperations?(a.communicationInitiative-50)*.25f:0)));
                }
                AddV2ReplyOptions(a,options);
            }
            else if(a.role==CareRole.Family)
            {
                bool open=complaints.Any(x=>x.familyId==a.id&&x.state!="已结案");
                if(a.visitObserved&&a.observedRating<65&&!open)
                    options.Add(new CareOption("V2_COMPLAIN","依据本次直接接触登记正式投诉，等待调查与整改",(a.observedRating<45?95:68)+
                        (housingOperations?(a.familyAdvocacy-50)*.25f:0)));
                foreach(var c in complaints.Where(x=>x.familyId==a.id&&x.state=="待回访"&&a.v2LastContact>=x.remediated))
                    options.Add(new CareOption("V2_REVIEW_"+c.id,"回访投诉"+c.id+"，核对实际整改和本人新的接触印象",75));
                foreach(var c in complaints.Where(x=>x.familyId==a.id&&!x.publicReview&&x.state=="仍不满意"))
                    options.Add(new CareOption("V2_PUBLIC_"+c.id,"将仍未解决的投诉写入公开评价",75));
            }
            else if(a.role==CareRole.Manager)
            {
                foreach(var c in complaints.Where(x=>x.state=="待受理").Take(2))
                    options.Add(new CareOption("V2_INVESTIGATE_"+c.id,"受理投诉"+c.id+"并核对服务事实，调查占用时间",98));
                foreach(var c in complaints.Where(x=>x.state=="待整改").Take(2))
                    options.Add(new CareOption("V2_REMEDIATE_"+c.id,"针对投诉"+c.id+"安排整改，并核验关联任务",95));
                foreach(var c in complaints.Where(x=>x.state=="仍不满意").Take(2))
                    options.Add(new CareOption("V2_REOPEN_"+c.id,"家属仍不满意，重新调查并安排整改"+c.id,94));
            }
        }
        void AddV2ReplyOptions(CareAgent a,List<CareOption> options)
        {
            if(a.taskId>=0||a.meetingId>=0||!string.IsNullOrEmpty(a.v2SessionId)||a.sleeping||a.actionUntil>minute)return;
            foreach(var message in messages.Where(x=>x.toId==a.id&&x.state=="已送达").Take(2))
                options.Add(new CareOption("V2_REPLY_"+message.id,"回复"+Person(message.fromId).name+"的消息",30+a.Personality.social*12));
        }
        bool TryV2Choice(CareAgent a,string id)
        {
            if(a.role==CareRole.Resident)
            {
                if(id.StartsWith("V2_BOOK_",StringComparison.Ordinal))
                {
                    var s=weekActivities.FirstOrDefault(x=>x.id==id.Substring(8)&&x.state=="已发布"&&x.booked.Count<x.capacity&&ActivityAt(x)>minute+10);
                    if(s==null||s.booked.Contains(a.id))return false;
                    s.booked.Add(a.id);a.nextDecision=minute+30;Event(a,"活动报名",s.title+"已报名；到场与陪护尚待执行");return true;
                }
                if(id=="V2_PHONE")return StartV2Contact(a,true);
                if(id.StartsWith("V2_MESSAGE_",StringComparison.Ordinal))return SendV2Message(a,id.Substring(11));
                if(id.StartsWith("V2_REPLY_",StringComparison.Ordinal))return ReplyV2Message(a,id.Substring(9));
            }
            if(a.role==CareRole.Family)
            {
                if(id=="V2_COMPLAIN")return FileComplaint(a)!=null;
                if(id.StartsWith("V2_REVIEW_",StringComparison.Ordinal))return ReviewComplaint(a,id.Substring(10));
                if(id.StartsWith("V2_PUBLIC_",StringComparison.Ordinal))return PublishComplaint(a,id.Substring(10));
            }
            if(a.role==CareRole.Manager)
            {
                if(id.StartsWith("V2_INVESTIGATE_",StringComparison.Ordinal))
                {
                    var c=complaints.FirstOrDefault(x=>x.id==id.Substring(15)&&x.state=="待受理");if(c==null)return false;
                    c.state="调查中";c.responded=minute;c.workUntil=minute+25;a.activity="调查投诉 "+c.id;a.actionUntil=minute+25;a.nextDecision=minute+27;
                    Event(a,"受理投诉",c.id+" 已受理，正在核对已知记录与当事人反馈");return true;
                }
                if(id.StartsWith("V2_REMEDIATE_",StringComparison.Ordinal))
                {
                    var c=complaints.FirstOrDefault(x=>x.id==id.Substring(13)&&x.state=="待整改");if(c==null)return false;
                    c.state="整改中";c.workUntil=minute+45;a.activity="整改投诉 "+c.id;a.actionUntil=minute+45;a.nextDecision=minute+48;
                    var t=Task(c.taskId);if(t!=null&&t.state==CareTaskState.Waiting)WakeAvailableStaff(t);
                    Event(a,"安排整改",c.id+" 已安排检查及后续服务；实际完成后才能回访");return true;
                }
                if(id.StartsWith("V2_REOPEN_",StringComparison.Ordinal))
                {
                    var c=complaints.FirstOrDefault(x=>x.id==id.Substring(10)&&x.state=="仍不满意");if(c==null)return false;
                    c.state="待整改";c.outcome="再次安排整改";a.nextDecision=minute+2;
                    Event(a,"投诉复核",c.id+" 家属仍不满意，重新进入整改流程");return true;
                }
            }
            return false;
        }
        void AdvanceV2()
        {
            if(minute-lastV2Minute<1)return;lastV2Minute=minute;
            int week=Mathf.FloorToInt(minute/10080);
            if(!weekActivities.Any(x=>x.week==week))GenerateWeek(week);
            foreach(var phone in phones)
            {
                var r=Person(phone.residentId);
                phone.battery=Mathf.Clamp(phone.battery+(Home(r).bounds.Contains(r.position)? .045f:-.003f),0,100);
            }
            foreach(var session in weekActivities.Where(x=>x.week==week&&(x.state=="已发布"||x.state=="进行中")).ToArray())AdvanceWeekActivity(session);
            foreach(var escort in escorts.ToArray())AdvanceEscort(escort);
            foreach(var contact in contacts.Where(x=>x.state=="进行中"&&minute>=x.end).ToArray())CompleteV2Contact(contact);
            foreach(var message in messages.Where(x=>x.state=="已发送"&&minute>=x.sent+4).ToArray())DeliverV2Message(message);
            foreach(var message in messages.Where(x=>x.state=="正在回复"&&minute>=x.replied).ToArray())FinishV2Reply(message);
            foreach(var complaint in complaints.Where(x=>x.state=="调查中"&&minute>=x.workUntil).ToArray())
            {complaint.state="待整改";Event(manager,"调查完成",complaint.id+" 调查完成；已记录事实，下一步需实际整改");manager.nextDecision=Mathf.Min(manager.nextDecision,minute+2);}
            foreach(var complaint in complaints.Where(x=>x.state=="整改中"&&minute>=x.workUntil).ToArray())
            {
                var task=Task(complaint.taskId);
                if(task==null||task.state==CareTaskState.Completed)
                {complaint.state="待回访";complaint.remediated=minute;Event(manager,"整改待回访",complaint.id+" 已完成可核对事项，等待家属再次确认");}
                else{complaint.workUntil=minute+30;WakeAvailableStaff(task);}
            }
            foreach(var family in families.Where(x=>x.visiting&&x.visitUntil>0&&x.route.Count==0))
            {
                var resident=LinkedResident(family);
                if(ActualContact(resident,family))
                {
                    family.v2VisitTogether+=1;RecordNeedContact(resident,family);
                    if(FoundationEnabled){if(family.v2VisitTogether>=10&&!family.followupSentForContact)FamilyFoundationContact(family,resident,"visit:"+family.id+":"+family.visitUntil);continue;}
                    if(!ConversationReserved(resident)&&family.v2VisitTogether>=10&&!family.informationReceipts.Any(x=>x.receivedAt>=family.visitUntil-tuning.familyVisitMinutes&&x.sourceKind=="family_visit"))RecordFamilyInformation(resident,family,false);
                }
            }
        }
        void AdvanceWeekActivity(CareWeekActivity s)
        {
            float start=ActivityAt(s),end=start+s.duration;
            if(s.booked.Count==0&&minute>=start)
            {s.state="无人报名";Event(manager,"活动未举行",s.title+"无人报名，没有占用主持人员");return;}
            var room=map.rooms.First(x=>x.id==s.roomId);
            if(s.booked.Count>0&&minute>=start-25&&minute<start+10&&string.IsNullOrEmpty(s.hostId)&&s.state=="已发布")
            {
                var host=CareStaff().Where(x=>StaffOnDuty(x)&&x.taskId<0&&!V2Reserved(x)&&x.route.Count==0&&x.actionUntil<=minute)
                    .OrderBy(x=>x.role==CareRole.Caregiver?0:1).ThenBy(x=>navigation.Distance(x.position,room.servicePoint)).FirstOrDefault();
                if(host!=null&&Walk(host,room.servicePoint,"主持 · "+s.title,Mathf.Max(10,end-minute)))
                {s.hostId=host.id;InvalidateDecision(host);host.nextDecision=end+2;Event(host,"活动准备",s.title+"：前往场地，主持时段已占用");}
            }
            var assigned=agents.FirstOrDefault(x=>x.id==s.hostId);
            bool hostReady=assigned!=null&&StaffOnDuty(assigned)&&assigned.taskId<0&&assigned.route.Count==0&&room.bounds.Contains(assigned.position);
            if((s.state=="进行中"&&!hostReady)||(minute>=start+10&&s.state=="已发布"&&!hostReady))
            {CancelWeekActivity(s,"无实际到场的在岗主持人员");return;}
            if(!string.IsNullOrEmpty(s.hostId)&&minute>=start-20&&minute<end-15)
                foreach(string id in s.booked.ToArray())
                {
                    var resident=residents.FirstOrDefault(x=>x.id==id);if(resident!=null)TryDepartActivity(resident,s);
                }
            foreach(string id in s.booked.Where(x=>!s.attended.Contains(x)).ToArray())
            {
                var r=Person(id);
                if(r.route.Count==0&&room.bounds.Contains(r.position)&&r.v2SessionId==s.id&&minute>=start-10)
                {s.attended.Add(id);s.arrivals.Add(new CareArrival{residentId=id,minute=minute});Event(r,"活动到场",s.title+"：已到达现场，等待实际参与完成");}
            }
            if(minute>=start&&s.state=="已发布"&&hostReady)
            {s.state="进行中";s.actualStart=minute;Event(manager,"活动开始",s.title+"开始；已报名"+s.booked.Count+"人，现场"+s.attended.Count+"人");}
            if(minute>=end&&s.state=="进行中")
            {
                foreach(string id in s.attended.ToArray())
                {
                    var resident=Person(id);
                    var arrival=s.arrivals.First(x=>x.residentId==id);
                    if(room.bounds.Contains(resident.position)&&resident.taskId<0&&minute-arrival.minute>=20)
                    {MarkV2Participation(resident,s);resident.actionUntil=minute;}
                }
                s.state="已结束";
                foreach(string id in s.booked.Where(x=>!s.completed.Contains(x)))s.missed.Add(id+":未完成到场参与");
                Event(manager,"活动结束",s.title+"：完成"+s.completed.Count+"人，未完成"+s.missed.Count+"人");
            }
        }
        void CancelWeekActivity(CareWeekActivity s,string reason)
        {
            s.state="已取消";
            foreach(string id in s.booked)
            {
                if(!s.completed.Contains(id))s.missed.Add(id+":"+reason);
                var resident=residents.FirstOrDefault(x=>x.id==id);
                if(resident==null||resident.v2SessionId!=s.id)continue;
                resident.v2SessionId="";
                if(resident.arrivalAction=="参加周活动 · "+s.title)
                {resident.route.Clear();resident.arrivalAction="";resident.actionUntil=0;resident.activity="活动取消";resident.nextDecision=minute+2;}
            }
            var host=agents.FirstOrDefault(x=>x.id==s.hostId);
            if(host!=null&&host.taskId<0&&host.arrivalAction=="主持 · "+s.title)
            {host.route.Clear();host.arrivalAction="";host.actionUntil=0;host.activity="活动取消";host.nextDecision=minute+2;}
            Event(manager,"活动取消",s.title+"："+reason);
        }
        void TryDepartActivity(CareAgent r,CareWeekActivity s)
        {
            if(FoundationEnabled&&r.mobilitySupport<=CareSupport.Prompt&&r.abilities.understanding<70&&!KnowsPlace(r,s.roomId))return;
            if(ConversationReserved(r)||s.attended.Contains(r.id)||r.taskId>=0||r.meetingId>=0||r.route.Count>0||r.actionUntil>minute)return;
            if(!string.IsNullOrEmpty(r.v2SessionId)&&r.v2SessionId!=s.id)return;
            var target=map.rooms.First(x=>x.id==s.roomId).servicePoint;
            if(r.mobilitySupport<=CareSupport.Prompt)
            {
                if(Walk(r,target,"参加周活动 · "+s.title,Mathf.Max(20,ActivityAt(s)+s.duration-minute)))
                {r.v2SessionId=s.id;r.nextDecision=ActivityAt(s)+s.duration+2;}
                return;
            }
            if(escorts.Any(x=>x.residentId==r.id))return;
            int needed=r.mobilitySupport==CareSupport.AssistTwo?2:1;
            var helpers=CareStaff().Where(x=>StaffOnDuty(x)&&x.taskId<0&&!V2Reserved(x)&&x.route.Count==0&&x.actionUntil<=minute&&x.level>=2)
                .OrderBy(x=>x.role==CareRole.Caregiver?0:1).ThenBy(x=>navigation.Distance(x.position,r.position)).Take(needed).ToArray();
            if(helpers.Length<needed)return;
            if(helpers.Any(x=>!navigation.Find(x.position,r.position,new Queue<Vector2>())))return;
            var escort=new CareEscort{sessionId=s.id,residentId=r.id,started=minute};
            foreach(var helper in helpers)
            {
                if(!Walk(helper,r.position,"接送 · "+r.name,0))
                {ReleaseEscort(escort,r,helpers);return;}
                helper.v2EscortSessionId=s.id;InvalidateDecision(helper);helper.nextDecision=ActivityAt(s)+s.duration+2;escort.staffIds.Add(helper.id);
            }
            escorts.Add(escort);r.v2SessionId=s.id;Event(r,"活动接送预约",s.title+"需要"+needed+"名在岗人员，已安排到房间接人");
        }
        void AdvanceEscort(CareEscort escort)
        {
            var r=Person(escort.residentId);var s=weekActivities.FirstOrDefault(x=>x.id==escort.sessionId);
            var helpers=escort.staffIds.Select(id=>agents.First(x=>x.id==id)).ToArray();
            if(r.taskId>=0){ReleaseEscort(escort,r,helpers);return;}
            if(escort.state=="返房接人中"||escort.state=="返房同行中")
            {AdvanceHomeEscort(escort,r,helpers);return;}
            if(s==null){ReleaseEscort(escort,r,helpers);return;}
            if(s.state=="已取消"||s.state=="已结束"||minute>ActivityAt(s)+s.duration-12&&!s.attended.Contains(r.id))
            {BeginHomeEscort(escort,r,helpers);return;}
            if(escort.state=="接人中"&&helpers.All(h=>h.route.Count==0&&Vector2.Distance(h.position,r.position)<1.6f))
            {
                Vector2 target=map.rooms.First(x=>x.id==s.roomId).servicePoint;
                float duration=Mathf.Max(20,ActivityAt(s)+s.duration-minute);
                if(!navigation.Find(r.position,target,new Queue<Vector2>())||
                    helpers.Any(h=>!navigation.Find(h.position,target,new Queue<Vector2>())))
                {ReleaseEscort(escort,r,helpers);r.nextDecision=minute+2;return;}
                bool travelling=Walk(r,target,"参加周活动 · "+s.title,duration);
                foreach(var h in helpers)travelling=Walk(h,target,"陪护活动 · "+s.title,duration)&&travelling;
                if(!travelling)
                {r.route.Clear();r.arrivalAction="";r.actionUntil=0;ReleaseEscort(escort,r,helpers);r.nextDecision=minute+2;return;}
                escort.state="同行中";r.nextDecision=ActivityAt(s)+s.duration+2;
                Event(r,"活动接送",helpers.Length+"名人员到场，开始前往"+s.title);
            }
            if(escort.state=="同行中"&&r.route.Count==0&&helpers.All(h=>h.route.Count==0))
            {escort.state="现场陪护";Event(r,"接送完成",s.title+"已到场，陪护人员保留至活动结束");}
        }
        void ReleaseEscort(CareEscort escort,CareAgent r,CareAgent[] helpers)
        {
            foreach(var h in helpers)
            {
                h.v2EscortSessionId="";
                if(h.taskId>=0)continue;
                h.route.Clear();h.arrivalAction="";h.actionUntil=0;h.activity="接送结束";h.nextDecision=minute+2;
            }
            if(r.v2SessionId==escort.sessionId)r.v2SessionId="";
            escorts.Remove(escort);
        }
        void BeginHomeEscort(CareEscort escort,CareAgent r,CareAgent[] helpers)
        {
            if(Home(r).bounds.Contains(r.position)&&r.route.Count==0)
            {ReleaseEscort(escort,r,helpers);return;}
            escort.state="返房接人中";
            escort.returnAction=IsNight?"睡眠":"安静休息";
            escort.returnDuration=IsNight?Mathf.Min(240,NextMorning()-minute):40;
            r.v2SessionId="";r.route.Clear();r.arrivalAction="";r.actionUntil=0;
            r.activity="等待返房接送";r.nextDecision=minute+60;
            if(helpers.Any(h=>!navigation.Find(h.position,r.position,new Queue<Vector2>())))
            {ReleaseEscort(escort,r,helpers);r.nextDecision=minute+2;return;}
            bool returning=true;
            foreach(var h in helpers)returning=Walk(h,r.position,"返房接人 · "+r.name,0)&&returning;
            if(!returning){ReleaseEscort(escort,r,helpers);r.nextDecision=minute+2;return;}
            Event(r,"活动返房",helpers.Length+"名人员继续陪同返房，不将活动室当作居住房");
        }
        void AdvanceHomeEscort(CareEscort escort,CareAgent r,CareAgent[] helpers)
        {
            if(escort.state=="返房接人中"&&helpers.All(h=>h.route.Count==0&&Vector2.Distance(h.position,r.position)<1.6f))
            {
                Vector2 target=BedPoint(r);
                if(!navigation.Find(r.position,target,new Queue<Vector2>())||
                    helpers.Any(h=>!navigation.Find(h.position,target,new Queue<Vector2>()))||
                    !Walk(r,target,escort.returnAction,escort.returnDuration))
                {ReleaseEscort(escort,r,helpers);r.nextDecision=minute+2;return;}
                bool travelling=true;
                foreach(var h in helpers)travelling=Walk(h,target,"陪同返房 · "+r.name,0)&&travelling;
                if(!travelling)
                {r.route.Clear();r.arrivalAction="";r.actionUntil=0;ReleaseEscort(escort,r,helpers);r.nextDecision=minute+2;return;}
                escort.state="返房同行中";r.nextDecision=minute+escort.returnDuration+60;
            }
            if(escort.state=="返房同行中"&&r.route.Count==0&&helpers.All(h=>h.route.Count==0)&&Home(r).bounds.Contains(r.position))
            {ReleaseEscort(escort,r,helpers);Event(r,"返房完成","陪同人员已将其送回自己的房间");}
        }
        bool TryEscortHome(CareAgent r,string action,float duration)
        {
            if(r.mobilitySupport<=CareSupport.Prompt||Home(r).bounds.Contains(r.position))
                return Walk(r,action=="睡眠"?BedPoint(r):Home(r).servicePoint,action,duration);
            if(escorts.Any(x=>x.residentId==r.id))
            {r.activity="等待返房接送";r.nextDecision=minute+10;return true;}
            int needed=r.mobilitySupport==CareSupport.AssistTwo?2:1;
            var helpers=CareStaff().Where(x=>StaffOnDuty(x)&&x.taskId<0&&!V2Reserved(x)&&x.route.Count==0&&x.actionUntil<=minute&&x.level>=2)
                .OrderBy(x=>x.role==CareRole.Caregiver?0:1).ThenBy(x=>navigation.Distance(x.position,r.position)).Take(needed).ToArray();
            if(helpers.Length<needed)
            {r.activity="等待返房协助";r.nextDecision=minute+10;return true;}
            if(helpers.Any(x=>!navigation.Find(x.position,r.position,new Queue<Vector2>())))
            {r.activity="等待返房协助";r.nextDecision=minute+10;return true;}
            var escort=new CareEscort{sessionId="HOME-"+r.id,residentId=r.id,state="返房接人中",started=minute,returnAction=action,returnDuration=duration};
            foreach(var h in helpers)
            {
                if(!Walk(h,r.position,"返房接人 · "+r.name,0))
                {ReleaseEscort(escort,r,helpers);return false;}
                h.v2EscortSessionId=escort.sessionId;InvalidateDecision(h);h.nextDecision=minute+duration+60;escort.staffIds.Add(h.id);
            }
            escorts.Add(escort);r.activity="等待返房接送";r.nextDecision=minute+duration+60;
            Event(r,"返房接送预约",needed+"名在岗人员前来接其回房");return true;
        }
        void CompleteV2Activity(CareAgent r,string activity)
        {
            if(r.role!=CareRole.Resident||string.IsNullOrEmpty(r.v2SessionId))return;
            var s=weekActivities.FirstOrDefault(x=>x.id==r.v2SessionId);
            r.v2SessionId="";
            if(s==null||(s.state!="进行中"&&s.state!="已结束")||!s.attended.Contains(r.id)||
                !map.rooms.First(x=>x.id==s.roomId).bounds.Contains(r.position))return;
            var arrival=s.arrivals.FirstOrDefault(x=>x.residentId==r.id);
            if(arrival!=null&&minute-arrival.minute>=20)MarkV2Participation(r,s);
        }
        void MarkV2Participation(CareAgent r,CareWeekActivity s)
        {
            if(s.completed.Contains(r.id)||(s.state!="进行中"&&s.state!="已结束"))return;
            if(FoundationEnabled){FoundationParticipation(r,s);var participation=foundation.participation.FirstOrDefault(p=>p.residentId==r.id&&p.sessionId==s.id);if(participation!=null&&participation.mode=="参与"&&participation.activeMinutes>=20&&!s.completed.Contains(r.id))s.completed.Add(r.id);return;}
            if(!s.completed.Contains(r.id))s.completed.Add(r.id);
            r.loneliness=Mathf.Max(0,r.loneliness-12);r.satisfaction=Mathf.Min(100,r.satisfaction+2);
            foreach(string otherId in s.completed.Where(x=>x!=r.id))
            {
                var other=Person(otherId);int i=residents.IndexOf(other),j=residents.IndexOf(r);
                if(i<0||j<0)continue;
                ChangeFriend(r,other,3);ChangeFriend(other,r,3);
            }
            var group=socialGroups.FirstOrDefault(x=>x.id==s.groupId);
            if(group!=null&&!group.members.Contains(r.id)&&group.members.Count<group.limit)group.members.Add(r.id);
            Event(r,"周活动完成",s.title+"实际参加至少20分钟"+(group!=null?"；与"+group.title+"建立联系":""));
        }
        CarePhone Phone(CareAgent r)=>phones.FirstOrDefault(x=>x.residentId==r.id);
        bool StartV2Contact(CareAgent actor,bool mobile)
        {
            CareAgent resident=actor.role==CareRole.Resident?actor:actor.role==CareRole.Family?LinkedResident(actor):null;
            var pending=resident==null?null:Task(resident.taskId);
            if(resident==null||ConversationReserved(resident)||ConversationReserved(actor)||resident.sleeping||(pending!=null&&pending.state!=CareTaskState.Waiting)||resident.route.Count>0||resident.actionUntil>minute||IsNight)return false;
            var family=families.FirstOrDefault(x=>x.linkedResident==residents.IndexOf(resident));if(family==null||family.visiting)return false;
            if(contacts.Any(x=>x.residentId==resident.id&&x.state=="进行中"))return false;
            if(mobile)
            {var phone=Phone(resident);if(phone==null||!phone.owned||!phone.online||phone.battery<12||phone.skill<25)return false;
                phone.battery-=9;phone.calls++;phone.nextUse=minute+360;}
            var contact=new CareContact{id="CALL-"+(contacts.Count+1),residentId=resident.id,familyId=family.id,kind=mobile?"手机":"电话",start=minute,end=minute+12};
            contacts.Add(contact);resident.activity=mobile?"手机通话中":"电话通话中";resident.actionUntil=contact.end;resident.nextDecision=contact.end+2;
            family.activity="与"+resident.name+"通话中";family.nextDecision=contact.end+2;
            Event(resident,"通话开始",family.name+"接通"+contact.kind+"，交谈需要12分钟");return true;
        }
        void CompleteV2Contact(CareContact contact)
        {
            var resident=Person(contact.residentId);var family=Person(contact.familyId);
            bool completed=(resident.activity=="手机通话中"||resident.activity=="电话通话中")&&Task(resident.taskId)?.state!=CareTaskState.Serving;
            contact.state=completed?"已完成":"中断";contact.observed=completed;
            if(!completed){Event(family,"通话中断",contact.id+"未完成交流，未结算陪伴效果");return;}
            if(FoundationEnabled)
            {FamilyFoundationContact(family,resident,contact.id);contact.observed=family.visitObserved;if(contact.observed){resident.loneliness=Mathf.Max(0,resident.loneliness-6);resident.worry=Mathf.Max(0,resident.worry-2);}family.lastCall=minute;family.nextCallOpportunity=minute+tuning.callCooldownMinutes;return;}
            resident.loneliness=Mathf.Max(0,resident.loneliness-14);resident.worry=Mathf.Max(0,resident.worry-8);
            family.lastCall=minute;family.v2LastContact=minute;family.nextCallOpportunity=minute+tuning.callCooldownMinutes;
            family.visitObserved=true;family.followupSentForContact=false;
            var waiting=Task(resident.taskId);
            float waitingPenalty=waiting!=null&&waiting.state==CareTaskState.Waiting&&minute-waiting.created>30?Mathf.Min(24,(minute-waiting.created-30)*.18f):0;
            family.familyConcernTaskId=waitingPenalty>0?waiting.id:-1;
            family.observedRating=Mathf.Clamp(85-resident.worry*.18f-resident.loneliness*.12f-(family.familyExpectation-70)*.2f-waitingPenalty,0,100);
            Event(resident,"通话完成",family.name+"与自己实际交谈12分钟，联系感得到改善");
            Event(family,"通话完成","依据与"+resident.name+"的直接交流更新接触印象");CompleteLifeCall(resident,family);
        }
        bool SendV2Message(CareAgent sender,string toId)
        {
            var recipient=residents.FirstOrDefault(x=>x.id==toId);var phone=Phone(sender);
            if(recipient==null||recipient==sender||phone==null||!phone.owned||!phone.online||phone.battery<8||minute<phone.nextUse)return false;
            var message=new CareMessage{id="MSG-"+(++messageSerial),fromId=sender.id,toId=toId,topic="邀约和近况",sent=minute};
            messages.Add(message);phone.battery-=5;phone.messages++;phone.nextUse=minute+180;
            sender.activity="发送手机消息";sender.actionUntil=minute+4;sender.nextDecision=minute+20;
            Event(sender,"发送消息","给"+recipient.name+"写消息；尚未确认送达");return true;
        }
        void DeliverV2Message(CareMessage message)
        {
            var target=Person(message.toId);var phone=Phone(target);
            if(phone==null||!phone.owned||!phone.online||phone.battery<2)
            {message.state="未送达";Event(Person(message.fromId),"消息未送达",target.name+"当前没有可接收的手机");return;}
            message.state="已送达";target.nextDecision=Mathf.Min(target.nextDecision,minute+2);target.decisionTrigger="收到朋友消息";
            Event(target,"收到手机消息",Person(message.fromId).name+"发来消息，可选择是否回应");
        }
        bool ReplyV2Message(CareAgent recipient,string id)
        {
            var message=messages.FirstOrDefault(x=>x.id==id&&x.toId==recipient.id&&x.state=="已送达");var phone=Phone(recipient);
            if(message==null||phone==null||!phone.owned||!phone.online||phone.battery<4||recipient.taskId>=0||
                recipient.meetingId>=0||!string.IsNullOrEmpty(recipient.v2SessionId)||recipient.sleeping||recipient.actionUntil>minute)return false;
            recipient.route.Clear();recipient.arrivalAction="";recipient.destination=recipient.position;
            message.state="正在回复";message.read=minute;message.replied=minute+4;
            phone.battery-=3;phone.messages++;recipient.activity="回复朋友消息";recipient.actionUntil=minute+4;recipient.nextDecision=minute+20;
            Event(recipient,"阅读消息","已读"+message.id+"，正在回复");return true;
        }
        void FinishV2Reply(CareMessage message)
        {
            if(message.state!="正在回复")return;
            message.state="已回复";var from=Person(message.fromId);var to=Person(message.toId);
            if(FoundationEnabled){if(from==null||to==null)return;SharedExperience(from,to,message.id,"手机消息",true);return;}
            int i=residents.IndexOf(from),j=residents.IndexOf(to);
            ChangeFriend(from,to,1);ChangeFriend(to,from,1);
            from.loneliness=Mathf.Max(0,from.loneliness-4);to.loneliness=Mathf.Max(0,to.loneliness-4);
            Event(from,"收到回复",to.name+"实际回复"+message.id+"，双方保持联系");
        }
        public CareComplaint FileComplaint(CareAgent family)
        {
            if(family==null||family.role!=CareRole.Family||!family.visitObserved||family.observedRating>=65||
                complaints.Any(x=>x.familyId==family.id&&x.state!="已结案"))return null;
            var r=LinkedResident(family);var t=Task(family.familyConcernTaskId);
            var complaint=new CareComplaint{id="CP-"+(++complaintSerial),familyId=family.id,residentId=r.id,opened=minute,
                taskId=t==null?-1:t.id,detail="依据与"+r.name+"的直接接触，体验评分"+Mathf.RoundToInt(family.observedRating)+"，请求调查并改善"};
            complaints.Add(complaint);family.familyConcernOpen=true;family.familyConcernAt=minute;family.nextDecision=minute+240;
            manager.nextDecision=Mathf.Min(manager.nextDecision,minute+1);manager.decisionTrigger="家属正式投诉";
            Event(family,"正式投诉",complaint.id+" 已登记；当前是私下投诉，尚未形成公开评价");return complaint;
        }
        bool ReviewComplaint(CareAgent family,string id)
        {
            var c=complaints.FirstOrDefault(x=>x.id==id&&x.familyId==family.id&&x.state=="待回访");
            if(c==null||family.v2LastContact<c.remediated||!family.visitObserved)return false;
            var task=Task(c.taskId);bool resolved=(task==null||task.state==CareTaskState.Completed)&&family.observedRating>=65;
            c.state=resolved?"已结案":"仍不满意";c.closed=resolved?minute:-1;
            c.outcome=resolved?"家属再次接触后认可改善":"再次接触后仍认为问题未解决";
            family.familyConcernOpen=!resolved;family.nextDecision=minute+120;
            if(resolved&&c.publicReview)reputation=Mathf.Min(100,reputation+2);
            Event(family,"投诉回访",c.id+"："+c.outcome);return true;
        }
        bool PublishComplaint(CareAgent family,string id)
        {
            var c=complaints.FirstOrDefault(x=>x.id==id&&x.familyId==family.id&&x.state=="仍不满意"&&!x.publicReview);
            if(c==null)return false;c.publicReview=true;reputation=Mathf.Max(0,reputation-8);family.nextDecision=minute+360;
            Event(family,"公开评价",c.id+" 仍未解决，家属发表评价；养老院风评降至"+Mathf.RoundToInt(reputation));return true;
        }
    }
}
