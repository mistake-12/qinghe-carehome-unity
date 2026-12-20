using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public List<CareOption> Options(CareAgent a)
        {
            var options=new List<CareOption>();
            if(a==null||!agents.Contains(a)||LifecycleReserved(a))return options;
            if(CommunicationModelEnabled&&ConversationOptions(a,options))return options;
            if(ConcurrentTalkOptions(a,options))return options;
            if(FoundationDecision(a)){AddFoundationOptions(a,options);return options;}
            if(a.role==CareRole.Resident)
            {
                var feedback=tasks.Where(x=>x.resident==residents.IndexOf(a)&&x.state==CareTaskState.AwaitingFeedback).OrderBy(x=>x.completed).FirstOrDefault();
                if(feedback!=null)
                {
                    float need=RemainingNeed(a,feedback.kind);
                    options.Add(new CareOption("CONFIRM_"+feedback.id,"确认T"+feedback.id+"的实际服务体验并结案",need<55?82:35,feedback.id));
                    options.Add(new CareOption("RECHECK_"+feedback.id,"T"+feedback.id+"仍未解决，请求复查或再次照护",need>=55?92:feedback.score<60?68:18,feedback.id));
                    AddCommitmentOptions(a,options);return options;
                }
                var pending=Task(a.taskId);
                if(pending==null&&(a.route.Count>0||a.actionUntil>minute))
                {
                    if(a.route.Count>0&&a.actionUntil<=minute&&a.taskId<0)AddV2ReplyOptions(a,options);
                    return options;
                }
                var meeting=meetings.FirstOrDefault(x=>x.id==a.meetingId&&x.Active);
                if(meeting!=null)
                {
                    options.Add(new CareOption("WAIT_FRIEND","继续等候或与伙伴交流",60));
                    options.Add(new CareOption("LEAVE_MEETING","结束会面安排，先照顾自己的需要",Mathf.Max(a.hunger,a.tiredness)-35+(minute-meeting.created)*.3f));
                    return options;
                }
                if(pending!=null&&pending.state!=CareTaskState.Completed&&pending.state!=CareTaskState.Cancelled)
                {
                    options.Add(new CareOption("WAIT","继续等待已提出的需求，不重复建单",60));
                    if(minute>=a.nextFamilyCall&&families.Any(x=>x.linkedResident==residents.IndexOf(a)))options.Add(new CareOption("FAMILY","联系家属说明目前感受",a.worry*.7f));
                    if(pending.state==CareTaskState.Waiting&&minute-pending.created>a.Personality.patience*1.5f)
                        options.Add(new CareOption("CANCEL","取消尚未被认领的需求，稍后重新安排",a.Personality.independence*40));
                    if(pending.state==CareTaskState.Waiting&&PrefersOnly(pending))
                        options.Add(new CareOption("ACCEPT_ANY",(pending.alternativeOffered?"管理者提出了替代方案；":"")+"接受其他合适的护工，不再专门等熟人",25+(minute-pending.created)*1.1f+(pending.alternativeOffered?30:0)));
                    AddCommitmentOptions(a,options);return options;
                }
                if(a.mobilitySupport>CareSupport.Prompt&&!Home(a).bounds.Contains(a.position))
                {
                    if(!escorts.Any(x=>x.residentId==a.id))
                        options.Add(new CareOption("RETURN_HOME","请当班人员陪同回房，不独自穿越走廊",100));
                    return options;
                }
                float expression=a.Personality.expression,independent=a.Personality.independence;
                if(a.hunger>45)
                {
                    options.Add(new CareOption("REQUEST_Meal","请求护工送餐或提供用餐协助",a.hunger*expression*(housingOperations?.7f+a.communicationInitiative/333f:1)));
                    if(a.mealSupport==CareSupport.Independent&&a.mobilitySupport<=CareSupport.Prompt&&!IsNight&&FacilityAvailable("自主用餐",24))options.Add(new CareOption("EAT","自己去餐厅用餐",a.hunger+independent*30-15-Mathf.Max(0,60-a.abilities.mobility)*.7f));
                }
                if(a.hygiene>50)
                {
                    options.Add(new CareOption("REQUEST_Hygiene","请求清洁协助",a.hygiene*expression*(housingOperations?.7f+a.communicationInitiative/333f:1)));
                    if(a.hygieneSupport==CareSupport.Independent&&a.mobilitySupport<=CareSupport.Prompt&&!IsNight&&FacilityAvailable("自主清洁",2))options.Add(new CareOption("WASH","自己去浴室清洁，使用一个空闲位置",a.hygiene+independent*25-15-Mathf.Max(0,60-a.abilities.mobility)*.9f));
                }
                if(a.loneliness>45)
                {
                    options.Add(new CareOption("REQUEST_Social","请求有人陪伴聊天",a.loneliness*expression*(housingOperations?.7f+a.communicationInitiative/333f:1)));
                    if(a.mobilitySupport<=CareSupport.Prompt&&!IsNight&&FacilityAvailable("娱乐活动",6))options.Add(new CareOption("LEISURE","自己去娱乐室参加活动",a.loneliness+independent*20-10));
                }
                if(a.worry>45)options.Add(new CareOption("REQUEST_Reassure","请求护工解释情况、帮助安心",a.worry*expression*(housingOperations?.7f+a.communicationInitiative/333f:1)));
                if(a.discomfort>50)options.Add(new CareOption("REQUEST_Comfort","请求整理房间，改善舒适感",a.discomfort*expression));
                if(minute>=a.nextFamilyCall&&a.loneliness>60&&families.Any(x=>x.linkedResident==residents.IndexOf(a)))options.Add(new CareOption("FAMILY","打电话联系家属",a.loneliness*.8f));
                if(PrefersSleep(a)||a.tiredness>55)options.Add(new CareOption("SLEEP","回自己房间睡眠，普通事件不打扰",a.tiredness+(PrefersSleep(a)?70:10)));
                options.Add(new CareOption("REST","回房间安静休息一会儿",Mathf.Max(15,a.tiredness*.7f)+
                    (housingOperations?Mathf.Max(0,45-a.mood)*.4f:0)));
                AddResidentLifeOptions(a,options);AddV2Options(a,options);
            }
            else if(IsCareStaff(a))
            {
                options.AddRange(StaffOptions(a));
            }
            else if(a.role==CareRole.Manager)
            {
                if(minute>=managerHoldUntil)
                {
                    float oldest=tasks.Where(x=>x.state==CareTaskState.Waiting).Select(x=>minute-x.created).DefaultIfEmpty(0).Max();
                    options.Add(new CareOption("POLICY_BALANCE","均衡调度：综合紧迫性、距离与等待",oldest>60?40:70));
                    options.Add(new CareOption("POLICY_WAIT","优先缓解长时间等待，降低远距离惩罚",oldest>60?90:35));
                    options.Add(new CareOption("POLICY_SKILL","优先匹配处理能力与任务难度",tasks.Count(x=>x.state==CareTaskState.Waiting&&x.difficulty>=3)>0?85:30));
                }
                foreach(var t in tasks.Where(x=>x.state==CareTaskState.Waiting&&x.coordinationRequested&&PrefersOnly(x)).Take(2))
                    options.Add(new CareOption("COORDINATE_"+t.id,"家属请求协调"+ResidentOf(t).name+"的等待；提出替代照护方案，老人仍可拒绝",95,t.id));
                foreach(var family in families.Where(x=>x.familyConcernOpen).OrderBy(x=>x.familyConcernAt).Take(2))
                    options.Add(new CareOption("REPLY_FAMILY_"+families.IndexOf(family),"回应"+family.name+"亲自接触后提出的跟进请求，核对公开待办",96));
                foreach(var t in tasks.Where(x=>x.state==CareTaskState.Waiting&&!x.managerReviewRequested&&x.kind!="Round"&&(x.requiredStaff==2||minute-x.created>45)).OrderBy(x=>x.created).Take(2))
                    options.Add(new CareOption("REVIEW_BACKLOG_"+t.id,"请护理主管协调"+ResidentOf(t).name+"的T"+t.id+"；已等"+Mathf.RoundToInt(minute-t.created)+"分钟，需"+t.requiredStaff+"人；管理者不代替接单",88,t.id));
                AddV2Options(a,options);
            }
            else if(a.role==CareRole.Device)
            {
                if(!devicesEnabled)return options;
                foreach(var offline in careDevices.Where(x=>x.state=="offline"&&!x.offlineReported).Take(2))
                    options.Add(new CareOption("REPORT_OFFLINE_"+offline.id,"报告"+offline.id+"离线；这段时间的观察结果未知",92));
                foreach(var signal in signals.Where(x=>x.state=="observed").OrderBy(x=>x.detected).Take(3))
                    options.Add(new CareOption("ACK_SIGNAL_"+signal.id,"S"+signal.id+" "+signal.kind+" / "+signal.deviceId+"：请求到场核实；观测尚未证实",signal.kind=="night_exit"?95:signal.kind=="resident_call"?78:65));
                foreach(var t in tasks.Where(x=>x.state==CareTaskState.Waiting&&!x.alerted&&minute-x.created>=30).OrderBy(x=>x.created).Take(4))
                    options.Add(new CareOption("ALERT_"+t.id,"对呼叫 T"+t.id+" 升级提醒，当前等待"+Mathf.RoundToInt(minute-t.created)+"分钟；不创建重复任务",60+minute-t.created,t.id));
                options.Add(new CareOption("MONITOR","继续观察，暂不追加提醒",15));
            }
            else
            {
                if(a.visiting)
                {
                    var elder=LinkedResident(a);
                    var waiting=Task(elder.taskId);
                    if(waiting!=null&&waiting.state==CareTaskState.Waiting&&waiting.kind=="Social"&&a.visitUntil>minute+12)
                        options.Add(new CareOption("HELP_"+waiting.id,"到场陪伴"+elder.name+"，用实际停留时间处理T"+waiting.id,a.familyStyle==FamilyStyle.Helper?110:76,waiting.id));
                    options.Add(new CareOption("CONTINUE_VISIT","继续探访并与老人相处",35));
                    return options;
                }
                if(IsNight)return options;
                var r=LinkedResident(a);
                if(minute>=a.nextVisit&&families.Count(x=>x.visiting)<2)
                {
                    options.Add(new CareOption("VISIT","到院探访"+r.name+"，实际到场后才能形成观察",(a.familyStyle==FamilyStyle.Visitor?91:a.familyStyle==FamilyStyle.Helper?85:44)+(housingOperations?(a.familyAvailability-50)*.25f:0)));
                    options.Add(new CareOption("DEFER_VISIT","本次暂不探访，重新安排探访机会；电话仍可联系",a.familyStyle==FamilyStyle.Reserved?92:a.familyStyle==FamilyStyle.Caller?86:15));
                }
                if(minute>=a.nextCallOpportunity&&minute-a.lastCall>=tuning.callCooldownMinutes)
                {
                    if(CanReceiveCall(r))options.Add(new CareOption("CALL","给"+r.name+"打电话，了解近况",lifeEvents.Any(x=>x.kind=="PHONE"&&x.resident==a.linkedResident&&x.state=="进行中")?90:a.familyStyle==FamilyStyle.Caller?82:a.familyStyle==FamilyStyle.Reserved?32:55));
                    else options.Add(new CareOption("CALL_LATER",r.name+"正在休息或接受服务，稍后再联系",55));
                }
                if(a.visitObserved&&minute-a.lastRating>=1440)options.Add(new CareOption("RATE","根据本次电话或探访中的直接观察评分",a.observedRating>=75?65:45));
                if(a.visitObserved)options.Add(new CareOption("NO_RATE","这次接触信息不足，暂不评分",a.familyStyle==FamilyStyle.Reserved?72:18));
                if(a.visitObserved&&a.observedRating<65&&!a.familyConcernOpen&&!a.followupSentForContact)options.Add(new CareOption("FOLLOWUP","根据亲身观察请求管理者跟进",85));
                AddV2Options(a,options);
            }
            AddConversationOpportunities(a,options);AddCommitmentOptions(a,options);AddFoundationOptions(a,options);return options;
        }
        float TaskPriority(CareTask task,CareAgent carer)
        {
            float wait=minute-task.created,distance=housingOperations?
                navigation.Distance(carer.position,task.target):Vector2.Distance(carer.position,task.target);
            float urgency=task.kind=="VerifySignal"||task.kind=="Check"?100:task.kind=="AssessSupport"?90:
                task.kind=="ClarifyNeed"?75:task.kind=="Round"?60:task.requiredStaff==2?75:25;
            float target=urgency>=100?5:task.kind=="AssessSupport"?45:task.kind=="Round"?60:20;
            float continuity=0;int c=caregivers.IndexOf(carer);
            var r=ResidentOf(task);if(c>=0)continuity=PersonalInformationEnabled?(task.preferredCaregiverId==carer.id?60:0):(r.trust[c]>=60?60:0);
            if(FoundationEnabled&&foundation.continuityEnabled)continuity+=Mathf.Max(0,Relation(r,carer.id,"trust",45)-45)*.2f;
            float score=urgency*.5f+Mathf.Min(100,100*wait/target)*.25f+(task.kind=="Round"?Mathf.Min(100,100*wait/RoundInterval(r,IsNight))*.15f:0)+continuity*.1f-distance*.15f;
            if(task.kind!="Round")score+=Mathf.Min(35,Mathf.Max(0,wait-30)*.2f);
            if(task.alerted)score+=20;
            if(policy==1)score+=Mathf.Min(60,Mathf.Max(0,wait)*.4f)+distance*.10f;
            if(policy==2)score+=20-Mathf.Abs(carer.level-task.difficulty)*5;
            if(task.kind=="Social"&&carer.history.Contains("沟通"))score+=12;
            if(housingOperations)score+=(task.kind=="Social"||task.kind=="Reassure"?
                carer.communicationSkill:carer.careSkill)*.10f;
            if(task.kind=="Check"&&carer.history.Contains("设备"))score+=12;
            if(carer.role==CareRole.Caregiver)
            {
                bool north=Home(r).servicePoint.y>=0;
                if(carer.workZone!=0)score+=carer.workZone==(north?1:2)?12:-4;
                if(carer.workFocus==1&&task.kind=="Round")score+=15;
                if(carer.workFocus==2&&(task.kind=="Meal"||task.kind=="Hygiene"||task.kind=="Comfort"))score+=15;
                if(carer.workFocus==3&&task.kind=="Social")score+=15;
                if(carer.workFocus==4&&(task.kind=="VerifySignal"||task.kind=="Check"))score+=15;
            }
            return score;
        }
        bool FacilityAvailable(string action,int capacity)=>action=="娱乐活动"?LoungeReservations()<Mathf.Min(capacity,loungeCapacity):
            residents.Count(x=>x.arrivalAction==action)<(action=="自主清洁"?Mathf.Min(capacity,bathCapacity):capacity);
        public void RequestDecision(CareAgent a,string trigger)
        {
            if(a.pendingDecision)return;
            var options=Options(a);if(options.Count==0)
            {var conversation=ActorConversation(a);a.nextDecision=conversation!=null&&ConversationPhysical(conversation)&&conversation.nextSpeakerId==a.id?Mathf.Max(minute+CareModelConstants.SimulationStep,conversation.nextTurnAt):minute+30;return;}
            a.decisionCandidates=string.Join(" | ",options.Select(x=>x.id+":"+x.description).ToArray());
            a.pendingDecision=true;int revision=++a.revision,run=generation;float started=minute;
            a.decisionStarted=minute;a.decisionStartedReal=Time.realtimeSinceStartup;
            a.pendingIdle=IsCareStaff(a)&&!options.Any(x=>x.task>=0);
            string context=Context(a),signature=DecisionSignature(a,options);a.nextDecision=minute+60;
            if(!string.IsNullOrEmpty(a.aiAction)&&minute-a.lastAI<240&&(signature==a.aiSignature||minute-a.lastAIRequest<90))
            {AcceptDecision(a,revision,started,PlanChoice(a,options),"AI计划执行 · 事实校验",context,trigger,signature);return;}
            if(ai.Available&&minute-a.lastAIRequest<60)
            {AcceptDecision(a,revision,started,CareHomeAI.LocalChoice(options),"规则回退 · 请求冷却",context,trigger,signature);return;}
            bool eventRequest=trigger!="状态变化或计划到期";
            if(ai.Available&&requestsThisPeriod>=(eventRequest?tuning.modelRequestsPer4h:tuning.modelRequestsPer4h-tuning.eventRequestReserve))
            {AcceptDecision(a,revision,started,CareHomeAI.LocalChoice(options),"规则回退 · 四小时额度",context,trigger,signature);return;}
            if(ai.Available){a.lastAIRequest=minute;requestsThisPeriod++;}
            ai.Decide(context,options,(choice,source)=>
            {
                if(!this||run!=generation)return;
                AcceptDecision(a,revision,started,choice,source,context,trigger,signature);
            },()=>this&&run==generation&&a.revision==revision&&minute-started<=240,
                IsCareStaff(a)?3:a.role==CareRole.Device?2:a.role==CareRole.Manager&&families.Any(x=>x.familyConcernOpen)?2:
                a.role==CareRole.Resident&&tasks.Any(x=>x.resident==residents.IndexOf(a)&&x.state==CareTaskState.AwaitingFeedback)?2:1);
        }
        string Context(CareAgent a)
        {
            var text=new StringBuilder();text.AppendLine("时刻："+Clock+(IsNight?" 夜班":" 日班"));
            text.AppendLine("你是"+a.name+"（"+RoleName(a.role)+"）"+(a.role==CareRole.Device?"。":"，"+a.age+"岁，"+a.education+"。")+a.history);
            if(a.role!=CareRole.Device)text.AppendLine("性格："+a.Personality.name+"；"+a.Personality.preference);
            text.AppendLine("当前："+a.activity+"；先前计划："+a.plan);
            if(a.role==CareRole.Resident)
            {
                if(!PersonalInformationEnabled)text.AppendLine("需求强度0—100（高代表更需要）：饥饿"+(int)a.hunger+"，疲惫"+(int)a.tiredness+"，清洁"+(int)a.hygiene+"，孤独"+(int)a.loneliness+"，担忧"+(int)a.worry+"，不舒适"+(int)a.discomfort+"；满意度"+(int)a.satisfaction+"；照护档"+CareTierName(a.careTier)+"，用餐"+a.mealSupport+"，清洁"+a.hygieneSupport+"；听力"+a.abilities.hearing+"，表达清晰度"+a.abilities.speechClarity+"，行动能力"+a.abilities.mobility+"；实际所在"+(map.rooms.FirstOrDefault(x=>x.bounds.Contains(a.position))?.title??"公共走廊")+"；自己的房间"+a.roomId);
                else text.AppendLine("我的照护计划："+CareTierName(a.careTier)+"；用餐"+a.mealSupport+"；清洁"+a.hygieneSupport+"；行动"+a.mobilitySupport+"；自己房间"+a.roomId);
                var feedback=tasks.FirstOrDefault(x=>x.resident==residents.IndexOf(a)&&x.state==CareTaskState.AwaitingFeedback);
                if(feedback!=null)text.AppendLine("刚完成T"+feedback.id+" "+feedback.title+"，服务效果记录："+feedback.outcome+"；只有你能决定是否还需要复查。");
            }
            else if(IsCareStaff(a))
            {
                text.AppendLine("岗位"+RoleName(a.role)+"，等级"+a.level+"，疲劳"+(int)a.fatigue+"，管理者当前策略："+PolicyName+
                    (a.role==CareRole.Caregiver?"；责任区"+ZoneName(a.workZone)+"，工作倾向"+FocusName(a.workFocus):"")+"。只能按岗位权限与技能处理候选任务。");
                if(a.role==CareRole.Nurse)text.AppendLine(a.nightShift?"夜班护士：负责到场澄清、支持评估，并限时代理夜间协调。":"日班护士：负责到场澄清和支持评估；支持计划变更须交护理主管审核。");
                if(a.role==CareRole.CareLead)text.AppendLine("护理主管：审核护士到场建议，协调等待与协作；不能代替老人确认服务效果。");
            }
            else if(a.role==CareRole.Manager)
                text.AppendLine("待接任务"+tasks.Count(x=>x.state==CareTaskState.Waiting)+"，在岗"+caregivers.Count(IsOnDuty)+"，忙碌"+caregivers.Count(x=>x.taskId>=0)+"，家属待回应"+families.Count(x=>x.familyConcernOpen)+"。可调整排序或要求岗位协调，不能直接结案。");
            else if(a.role==CareRole.Device)text.AppendLine("已观测未接收线索"+signals.Count(x=>x.state=="observed")+"，离线设备"+careDevices.Count(x=>x.state=="offline")+"。只能根据记录提醒；未核实线索不是诊断，离线不是平安。");
            else
            {
                var r=LinkedResident(a);text.AppendLine("关联老人："+r.name+"；联系习惯"+FamilyStyleName(a.familyStyle)+"，服务期待"+(int)a.familyExpectation+"。未电话或到访时，不知道其隐私需求、服务评分或设备状态。");
                if(a.visiting&&a.route.Count==0&&a.visitUntil>0)
                {
                    text.AppendLine("你已实际到达其房间，探访还剩"+Mathf.Max(0,Mathf.RoundToInt(a.visitUntil-minute))+"分钟。");
                    var request=Task(r.taskId);
                    if(request!=null&&request.state==CareTaskState.Waiting&&request.kind=="Social")
                        text.AppendLine("你当面听到公开的陪伴请求T"+request.id+"；可以选择实际陪伴，而不能执行医疗或双人照护。");
                }
                if(a.visitObserved)text.AppendLine("最近一次直接接触印象："+(int)a.observedRating+"；可据此评价。其余情况未知。");
            }
            text.AppendLine("你记得："+string.Join("；",a.memories.Skip(Math.Max(0,a.memories.Count-5))));
            AppendLifeContext(a,text);
            if(PersonalInformationEnabled)text.Append(PersonalInformationContext(a));
            if(CommunicationModelEnabled)text.Append(ConversationContext(a));
            if(CommitmentModelEnabled)text.Append(CommitmentContext(a));
            if(FoundationEnabled)text.Append(FoundationContext(a));
            return text.ToString();
        }
        public string PolicyName=>policy==1?"等待优先":policy==2?"能力匹配":"综合均衡";
        public static string FamilyStyleName(FamilyStyle style)=>style==FamilyStyle.Visitor?"偏好探访":style==FamilyStyle.Caller?"偏好电话":style==FamilyStyle.Helper?"愿意协助":"谨慎联系";
        public static string CareTierName(CareTier tier)=>tier==CareTier.A?"自主支持":tier==CareTier.B?"部分协助":"持续协助";
        public static string RoleName(CareRole role)=>role==CareRole.Resident?"老人":role==CareRole.Caregiver?"护工":role==CareRole.Nurse?"护士":role==CareRole.CareLead?"高级护士／护理主管":role==CareRole.Manager?"管理者":role==CareRole.Device?"设备Agent":"家属";
        public static string TaskStateName(CareTaskState state)=>state==CareTaskState.Waiting?"待接单":state==CareTaskState.Travelling?"前往中":state==CareTaskState.Serving?"服务中":state==CareTaskState.AwaitingFeedback?"待老人反馈":state==CareTaskState.Completed?"已完成":"已取消";
        public bool TryApplyChoice(CareAgent a,string id)
        {
            if(string.IsNullOrEmpty(id))return false;
            var option=Options(a).FirstOrDefault(x=>x.id==id);if(option==null)return false;
            a.plan=option.description;
            if(id.StartsWith("FD_",StringComparison.Ordinal))return ApplyFoundationChoice(a,id);
            if(id.StartsWith("PC_",StringComparison.Ordinal)||id.StartsWith("HO_",StringComparison.Ordinal))return ApplyCommitmentChoice(a,id);
            if(id.StartsWith("BR_",StringComparison.Ordinal))return ApplyConcurrentTalk(a,id);
            if(id.StartsWith("CV_",StringComparison.Ordinal)||id.StartsWith("CVSOC_",StringComparison.Ordinal))return ApplyConversationChoice(a,id);
            if(id.StartsWith("V2_"))return TryV2Choice(a,id);
            if(id=="VISIT"||id=="DEFER_VISIT"||id=="HANDOVER"||id.StartsWith("ACK_SIGNAL_")||id.StartsWith("REVIEW_PLAN_")||id.StartsWith("COORDINATE_STAFF_"))return TryPartOneChoice(a,id);
            if(id.StartsWith("CONFIRM_")||id.StartsWith("RECHECK_"))
            {
                int feedbackId;if(!int.TryParse(id.Substring(id.IndexOf('_')+1),out feedbackId))return false;
                var feedback=Task(feedbackId);
                if(feedback==null||feedback.state!=CareTaskState.AwaitingFeedback||ResidentOf(feedback)!=a)return false;
                ResolveFeedback(feedback,id.StartsWith("CONFIRM_")?"认可":"仍需帮助",id.StartsWith("RECHECK_"));
                return true;
            }
            if(id.StartsWith("HELP_"))return FamilyHelp(a,option.task);
            bool lifeResult=ApplyLifeAction(a,id,out bool handled);if(handled)return lifeResult;
            if(id.StartsWith("TASK_"))return Claim(a,Task(option.task));
            if(id.StartsWith("REQUEST_"))return CommunicationModelEnabled?BeginCareConversation(a.id,id.Substring(8))!=null:CreateTask(a,id.Substring(8))!=null;
            if(id.StartsWith("POLICY_"))
            {
                policy=id=="POLICY_WAIT"?1:id=="POLICY_SKILL"?2:0;a.activity="调度："+PolicyName;a.nextDecision=minute+240;
                foreach(var c in caregivers)if(IsOnDuty(c)&&c.taskId<0)c.nextDecision=Mathf.Min(c.nextDecision,minute+2);
                return true;
            }
            if(id.StartsWith("REVIEW_BACKLOG_"))
            {
                var task=Task(option.task);if(a!=manager||task==null||task.state!=CareTaskState.Waiting||task.managerReviewRequested)return false;
                task.managerReviewRequested=true;a.activity="已请求岗位协调 T"+task.id;a.nextDecision=minute+60;
                var coordinator=StaffOnDuty(careLead)?careLead:nurses.FirstOrDefault(x=>x.nightShift&&StaffOnDuty(x));
                if(coordinator!=null){InvalidateDecision(coordinator);coordinator.nextDecision=Mathf.Min(coordinator.nextDecision,minute+1);coordinator.decisionTrigger="管理者协调请求";}
                Event(a,"等待协调","T"+task.id+"等待较久，已请求护理主管或当班代理协调岗位；任务尚未接单",task.id);return true;
            }
            if(id.StartsWith("REPLY_FAMILY_"))
            {
                int index;if(a!=manager||!int.TryParse(id.Substring(13),out index)||index<0||index>=families.Count)return false;
                var family=families[index];if(!family.familyConcernOpen)return false;
                family.familyConcernOpen=false;var task=Task(family.familyConcernTaskId);
                if(task!=null&&task.state==CareTaskState.Waiting)
                {
                    task.managerReviewRequested=true;
                    var coordinator=StaffOnDuty(careLead)?careLead:nurses.FirstOrDefault(x=>x.nightShift&&StaffOnDuty(x));
                    if(coordinator!=null){InvalidateDecision(coordinator);coordinator.nextDecision=Mathf.Min(coordinator.nextDecision,minute+1);coordinator.decisionTrigger="家属跟进待办";}
                }
                a.activity="已回应"+family.name+"的跟进请求";a.nextDecision=minute+30;
                Event(a,"回应家属",family.name+"反映的接触体验已核对；"+(task!=null&&task.state==CareTaskState.Waiting?"T"+task.id+"交护理主管协调":"当前无可确认的待接工单，安排后续观察"),task==null?-1:task.id);
                family.Remember(Clock+" 管理者已回应跟进请求");return true;
            }
            if(id.StartsWith("REPORT_OFFLINE_"))
            {
                if(a!=device)return false;
                var offline=careDevices.FirstOrDefault(x=>x.id==id.Substring(15)&&x.state=="offline"&&!x.offlineReported);
                if(offline==null)return false;
                offline.offlineReported=true;a.activity="已报告设备离线";a.nextDecision=minute+30;
                manager.Remember(Clock+" "+offline.id+"离线，期间观察未知");
                Event(a,"设备离线报告",offline.id+"已报告管理者；保留离线期间观察未知，不生成虚假正常记录");return true;
            }
            if(id.StartsWith("ALERT_"))
            {
                var task=Task(option.task);if(task==null||task.state!=CareTaskState.Waiting||task.alerted)return false;
                task.alerted=true;a.activity="已升级 T"+task.id+" 的提醒";manager.nextDecision=Mathf.Min(manager.nextDecision,minute+1);a.nextDecision=minute+45;
                Event(a,"设备提醒","T"+task.id+" 已升级，仍需护工实际处理",task.id);return true;
            }
            switch(id)
            {
                case "WAIT":a.activity="等待已有服务";a.nextDecision=minute+60;return true;
                case "CANCEL":CancelTask(a);return true;
                case "FAMILY":
                    var relative=families.FirstOrDefault(x=>x.linkedResident==residents.IndexOf(a));if(relative==null)return false;
                    a.nextFamilyCall=minute+240;relative.nextDecision=Mathf.Min(relative.nextDecision,minute+2);
                    a.nextDecision=minute+60;a.activity=a.taskId>=0?"等待服务与家属回电":"等待家属回电";return true;
                case "EAT":return Walk(a,FacilityPoint("Dining",a),"自主用餐",25);
                case "WASH":return Walk(a,FacilityPoint("Bath",a),"自主清洁",25);
                case "LEISURE":return Walk(a,FacilityPoint("Lounge",a),"娱乐活动",40);
                case "RETURN_HOME":return TryEscortHome(a,IsNight?"睡眠":"安静休息",IsNight?Mathf.Min(240,NextMorning()-minute):40);
                case "REST":return TryEscortHome(a,"安静休息",40);
                case "SLEEP":return TryEscortHome(a,"睡眠",PrefersSleep(a)?Mathf.Min(240,NextWake(a)-minute):80);
                case "STAFF_REST":a.activity="护工休息";a.actionUntil=minute+35;a.nextDecision=minute+35;return true;
                case "STATION":return Walk(a,FacilityPoint("Nurse",a),"护士站待命",25);
                case "MONITOR":a.activity="监测已有呼叫";a.nextDecision=minute+90;return true;
                case "CONTINUE_VISIT":a.activity="探访中 · 继续陪伴";a.nextDecision=Mathf.Max(minute+15,a.visitUntil+1);return true;
                case "CALL_LATER":a.activity="暂不打扰，稍后联系";a.nextDecision=minute+30;return true;
                case "CALL":case "RATE":case "FOLLOWUP":case "NO_RATE":return FamilyAction(a,id);
                default:return false;
            }
        }
        float NextMorning(){float day=Mathf.Floor(minute/1440)*1440;return minute%1440<360?day+360:day+1800;}
        Vector2 FacilityPoint(string kind,CareAgent a)
        {
            var center=Facility(kind).servicePoint;int index=agents.IndexOf(a);
            var offset=new Vector2((index%3-1)*.7f,(index/3%3-1)*.7f);
            return navigation.Walkable(center+offset)?center+offset:center;
        }
        bool FamilyAction(CareAgent a,string action)
        {
            var r=LinkedResident(a);
            if(action=="CALL")
            {
                if(!CanReceiveCall(r)||minute<a.nextCallOpportunity||minute-a.lastCall<tuning.callCooldownMinutes)return false;
                return StartV2Contact(a,false);
            }
            else if(action=="RATE")
            {
                if(!a.visitObserved||a.observedRating<0||minute-a.lastRating<1440)return false;
                float rating=a.observedRating;a.satisfaction=rating;a.lastRating=minute;a.visitObserved=false;
                a.activity="家属评价："+Mathf.RoundToInt(rating)+"分";a.nextDecision=minute+1440;
                Event(a,"家属评分","依据电话或到访的直接接触，评分"+Mathf.RoundToInt(rating)+"分；其他事项未知");
            }
            else if(action=="NO_RATE")
            {
                if(!a.visitObserved)return false;
                a.visitObserved=false;a.activity="此次接触暂不评分";a.nextDecision=minute+240;
                Event(a,"家属暂不评分","直接接触的信息尚不足以形成评价，保留未知结果");
            }
            else if(action=="FOLLOWUP")
            {
                if(!a.visitObserved||a.observedRating>=65||a.followupSentForContact)return false;
                InvalidateDecision(manager);manager.nextDecision=Mathf.Min(manager.nextDecision,minute+1);a.activity="已请求管理者跟进";a.nextDecision=minute+480;
                manager.Remember(Clock+" "+a.name+"请求跟进"+r.name+"的服务");
                var t=Task(r.taskId);
                a.familyConcernOpen=true;a.followupSentForContact=true;a.familyConcernAt=minute;a.familyConcernTaskId=t!=null&&t.state==CareTaskState.Waiting?t.id:-1;
                if(t!=null&&t.state==CareTaskState.Waiting&&PrefersOnly(t)){t.coordinationRequested=true;LifeNotice(manager);}
                Event(a,"家属跟进","已向管理者反馈"+r.name+"的真实服务等待或评价");
            }
            else return false;
            return true;
        }
        string LocalSpeech(CareAgent a,string action)
        {
            if(action.StartsWith("REQUEST_")){var task=Task(a.taskId);return "我想请人帮忙："+(task!=null?task.title:"照看一下")+"。";}
            if(action.StartsWith("TASK_"))return "我来处理这项任务。";
            return a.role==CareRole.Resident?"我打算"+a.plan+"。":a.plan;
        }
        void Event(CareAgent a,string trigger,string result,int taskId=-1)
        {
            lastEvent=Clock+" "+a.name+"："+result;a.Remember(Clock+" "+result);
            Record(new CareDecisionRecord{runId=runId,time=Clock,minute=minute,agentId=a.id,name=a.name,role=a.role.ToString(),trigger=trigger,source="事实记录",action=trigger,result=result,taskId=taskId});
        }
    }
}
