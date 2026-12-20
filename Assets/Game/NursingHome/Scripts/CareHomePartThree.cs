using System;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    // Observations, resident feedback and human configuration share the main 24-person engine.
    public sealed partial class CareHomeSimulation
    {
        public float roundScale=1;
        public int interventions;
        public int loungeCapacity=6,bathCapacity=2;

        public static string ZoneName(int zone)=>zone==1?"北区":zone==2?"南区":"全区";
        public static string FocusName(int focus)=>focus==1?"巡视":focus==2?"日常":focus==3?"陪伴":focus==4?"核实":"均衡";

        float RemainingNeed(CareAgent resident,string kind)
        {
            switch(kind)
            {
                case "Meal":return resident.hunger;
                case "Hygiene":return resident.hygiene;
                case "Social":return resident.loneliness;
                case "Reassure":case "Check":return resident.worry;
                case "Comfort":return resident.discomfort;
                default:return 0;
            }
        }

        void ObserveRound(CareAgent resident,CareAgent visitor,CareTask round)
        {
            if(CommunicationModelEnabled){BeginContactConversation(resident,visitor,round,false);return;}
            if(PersonalInformationEnabled){ObservePersonalContact(resident,visitor,round,false);return;}
            if(resident.taskId>=0)
            {Event(visitor,"巡视接触","T"+round.id+"到场；"+resident.name+"已有公开服务请求，未重复建单",round.id);return;}
            if(tasks.Any(x=>x.resident==residents.IndexOf(resident)&&x.state==CareTaskState.AwaitingFeedback))
            {Event(visitor,"巡视接触","T"+round.id+"到场；老人正在反馈上一项服务，未另建需求",round.id);return;}
            if(resident.sleeping)
            {Event(visitor,"巡视接触","T"+round.id+"到场；老人正在休息，未得到新的口头表达",round.id);return;}
            string[] kinds={"Meal","Hygiene","Social","Reassure","Comfort"};
            float[] needs={resident.hunger,resident.hygiene,resident.loneliness,resident.worry,resident.discomfort};
            int strongest=0;for(int i=1;i<needs.Length;i++)if(needs[i]>needs[strongest])strongest=i;
            bool communicationBarrier=resident.abilities.hearing<55||resident.abilities.understanding<55||resident.abilities.speechClarity<55;
            if(needs[strongest]>=58&&communicationBarrier&&(resident.abilities.hearing<40||Seeded(round.id,302,100)<70))
            {
                if(!tasks.Any(x=>x.resident==residents.IndexOf(resident)&&x.kind=="ClarifyNeed"&&x.state<=CareTaskState.Serving))
                {
                    var clarification=AddScheduledTask(resident,"ClarifyNeed","当面澄清含糊表达",2,4);
                    clarification.source="round_ambiguous:T"+round.id;
                    Event(visitor,"巡视发现沟通障碍","T"+round.id+"接触时听到含糊表达；请护士进一步澄清，尚未替老人猜测需求",clarification.id);
                }
                return;
            }
            // The private need is used only to decide whether the resident speaks at direct contact.
            // Staff records never contain the unexpressed need or this hidden ranking.
            int chance=Mathf.RoundToInt(Mathf.Clamp(25+resident.Personality.expression*38,0,90)*resident.abilities.speechClarity/100f);
            if(needs[strongest]<58||Seeded(round.id,301,100)>=chance)
            {Event(visitor,"巡视接触","T"+round.id+"到场；未收到具体请求，继续按照护计划巡视",round.id);return;}
            var followup=CreateTask(resident,kinds[strongest]);
            if(followup==null)return;
            followup.source="round_contact:T"+round.id;
            Event(visitor,"巡视听到表达","T"+round.id+"实际接触后，"+resident.name+"提出"+followup.title+"；生成T"+followup.id,followup.id);
        }

        void CompleteClarification(CareAgent resident,CareAgent nurse,CareTask clarification)
        {
            if(CommunicationModelEnabled){BeginContactConversation(resident,nurse,clarification,true);return;}
            if(PersonalInformationEnabled){ObservePersonalContact(resident,nurse,clarification,true);return;}
            if(resident.taskId>=0||tasks.Any(x=>x.resident==residents.IndexOf(resident)&&x.state==CareTaskState.AwaitingFeedback))
            {Event(nurse,"沟通澄清","实际到场，但已有服务或待反馈事项；未重复建单",clarification.id);return;}
            string[] kinds={"Meal","Hygiene","Social","Reassure","Comfort"};
            float[] needs={resident.hunger,resident.hygiene,resident.loneliness,resident.worry,resident.discomfort};
            int strongest=0;for(int i=1;i<needs.Length;i++)if(needs[i]>needs[strongest])strongest=i;
            if(needs[strongest]<58)
            {Event(nurse,"沟通澄清","与"+resident.name+"再次交流，当前未确认具体服务请求",clarification.id);return;}
            var followup=CreateTask(resident,kinds[strongest]);
            if(followup==null)return;
            followup.source="clarified_contact:T"+clarification.id;
            Event(nurse,"沟通澄清","与"+resident.name+"当面复述并确认"+followup.title+"；生成T"+followup.id,followup.id);
        }

        string SignalFinding(CareSignal signal,CareAgent visitor)
        {
            var resident=ResidentOf(signal);
            if(signal.kind=="night_exit")return !Home(resident).bounds.Contains(resident.position)?"到场时仍不在房间，需继续询问":"到场时已在房间；原始离房线索不等于疾病";
            if(signal.kind=="temperature_deviation")return "已到场查看房间环境；温度线索需与现场状态一起判断";
            if(signal.kind=="resident_call")return ActualContact(resident,visitor)?
                "当面核对呼叫来源，具体服务另由工单记录":"到场未见本人；只核对设备，呼叫需求尚未当面确认";
            return "到场未见可确认的对应事件；记录可能误报或线索过期";
        }

        void ResolveFeedback(CareTask task,string response,bool wantsRecheck)
        {
            if(task==null||task.state!=CareTaskState.AwaitingFeedback)return;
            var resident=ResidentOf(task);task.feedback=response;task.feedbackAt=minute;
            RecordNeedFeedback(task,response,wantsRecheck);
            if(response!="未回应")
            {
                float perceived=wantsRecheck?Mathf.Min(task.score,45):task.score;
                resident.satisfaction=Mathf.Clamp(resident.satisfaction*.65f+perceived*.35f,0,100);
                task.score=perceived;
                if(task.caregiver>=0)
                {
                    float previous=resident.trust[task.caregiver];
                    ChangeTrust(resident,Executor(task),wantsRecheck?-5:perceived>=65?4:-3);
                    SocialExperience(resident,Executor(task),"feedback:"+task.id+":"+task.attempts,"照护反馈",true,wantsRecheck?"服务后仍需帮助":"本人确认本次服务");
                    Event(resident,"关系变化",Executor(task).name+"的服务反馈让信任从"+previous.ToString("F0")+"变为"+resident.trust[task.caregiver].ToString("F0"),task.id);
                }
            }
            if(wantsRecheck&&task.attempts<2)
            {
                if(resident.taskId>=0)
                {
                    task.state=CareTaskState.Completed;
                    task.outcome="老人要求复查，但已有T"+resident.taskId+"在处理；本次需求仍未满足";
                    Event(resident,"服务复查延期","T"+task.id+"保留未解决结果，未覆盖现有工单T"+resident.taskId,task.id);
                    return;
                }
                task.outcome="老人反馈仍需帮助；保留原工单再次分配";
                task.state=CareTaskState.Waiting;task.created=minute;task.claimed=task.arrived=task.completed=-1;
                task.caregiver=-1;task.executorId=task.partnerId="";task.alerted=false;task.score=0;task.feedback="";task.feedbackAt=-1;
                resident.taskId=task.id;resident.activity="等待复查 · "+task.title;resident.nextDecision=minute+30;
                WakeAvailableStaff(task);
                Event(resident,"服务复查","T"+task.id+"老人仍有需要，重新进入公开任务队列",task.id);
                return;
            }
            task.state=CareTaskState.Completed;
            task.outcome=response=="未回应"?"未得到老人反馈，效果未知":wantsRecheck?"再次服务后仍未满足，保留未解决记录":"老人确认本次服务";
            resident.activity=response=="未回应"?"未反馈服务结果":"已反馈服务结果";
            resident.nextDecision=Mathf.Min(resident.nextDecision,minute+3);
            Event(resident,"服务反馈","T"+task.id+"："+task.outcome,task.id);
            var executor=Executor(task);
            if(executor!=null)executor.Remember(Clock+" "+resident.name+"对T"+task.id+"反馈："+response);
        }

        void Intervention(string action,string result,int taskId=-1)
        {
            interventions++;
            Record(new CareDecisionRecord{runId=runId,time=Clock,minute=minute,agentId="PLAYER",name="玩家／研究者",role="Intervention",
                trigger="人工配置",source="玩家干预",action=action,context="公开管理面板",reason="由玩家调整配置",result=result,taskId=taskId});
            lastEvent=Clock+" 玩家干预："+result;
        }

        public void SetRoundScale(float value)
        {
            float next=Mathf.Clamp(value,.75f,1.25f);
            if(Mathf.Approximately(roundScale,next))return;
            roundScale=next;
            foreach(var resident in residents)
                resident.nextRound=Mathf.Min(resident.nextRound,minute+RoundInterval(resident,IsNight));
            Intervention("巡视间隔","基础巡视间隔设为"+Mathf.RoundToInt(roundScale*100)+"%，现有任务不取消；新间隔从下一次巡视起生效");
        }

        public void SetCaregiverZone(int index,int zone)
        {
            if(index<0||index>=caregivers.Count)return;
            var carer=caregivers[index];zone=Mathf.Clamp(zone,0,2);if(carer.workZone==zone)return;
            carer.workZone=zone;InvalidateDecision(carer);if(carer.taskId<0)carer.nextDecision=Mathf.Min(carer.nextDecision,minute+1);
            Intervention("责任区",carer.name+"优先关注"+ZoneName(zone)+"；跨区紧急支援仍允许");
        }

        public void SetCaregiverFocus(int index,int focus)
        {
            if(index<0||index>=caregivers.Count)return;
            var carer=caregivers[index];focus=Mathf.Clamp(focus,0,4);if(carer.workFocus==focus)return;
            carer.workFocus=focus;InvalidateDecision(carer);if(carer.taskId<0)carer.nextDecision=Mathf.Min(carer.nextDecision,minute+1);
            Intervention("工作倾向",carer.name+"倾向"+FocusName(focus)+"；岗位权限与紧急优先级不变");
        }

        public void SetFacilityCapacity(string facility,int capacity)
        {
            if(facility=="Lounge")
            {
                int next=Mathf.Clamp(capacity,2,6);if(next==loungeCapacity)return;
                loungeCapacity=next;Intervention("设施开放量","娱乐室开放位置设为"+next+"；已在场活动继续，新预约按开放量判断");
            }
            else if(facility=="Bath")
            {
                int next=Mathf.Clamp(capacity,1,2);if(next==bathCapacity)return;
                bathCapacity=next;Intervention("设施开放量","浴室开放位置设为"+next+"；已在场洗漱继续，新进入按开放量判断");
            }
            else return;
            foreach(var resident in residents.Where(x=>x.taskId<0&&x.route.Count==0&&x.actionUntil<=minute
                &&(facility=="Lounge"?x.loneliness>45:x.hygiene>50)))
            {InvalidateDecision(resident);resident.nextDecision=Mathf.Min(resident.nextDecision,minute+2);resident.decisionTrigger="设施开放量变化";}
        }

        public void ScheduleCaregiverShift(int index,bool night)
        {
            if(index<0||index>=caregivers.Count)return;
            var carer=caregivers[index];if(carer.nightShift==night&&carer.pendingShift<0)return;
            float day=Mathf.Floor(minute/1440)*1440;
            float next=minute<day+1320?day+1320:minute<day+1800?day+1800:day+2760;
            carer.pendingShift=night?1:0;carer.pendingShiftAt=next;
            Intervention("排班",carer.name+"拟调整为"+(night?"夜班":"日班")+"；最早"+ClockAt(next)+"交接时生效，当前任务照常完成");
        }

        void ApplyPendingShifts()
        {
            foreach(var carer in caregivers.Where(x=>x.pendingShift>=0&&minute>=x.pendingShiftAt&&x.taskId<0&&!V2Reserved(x)))
            {
                carer.nightShift=carer.pendingShift==1;carer.pendingShift=-1;carer.pendingShiftAt=-1;
                // The legacy day/night intervention now changes the published weekly pattern as well.
                weekShifts.RemoveAll(x=>x.staffId==carer.id);
                for(int day=0;day<7;day++)AddShift(carer,day,carer.nightShift?1320:360,carer.nightShift?1800:840);
                InvalidateDecision(carer);carer.actionUntil=0;carer.route.Clear();carer.arrivalAction="";
                carer.nextDecision=minute+1;
                Event(careLead,"排班生效",carer.name+"改为"+(carer.nightShift?"夜班":"日班")+"；已完成原有任务后交接");
            }
        }

        public void SuggestSignalVerification(int signalId)
        {
            var signal=signals.FirstOrDefault(x=>x.id==signalId&&x.state!="verified");if(signal==null)return;
            var task=Task(signal.taskId);
            if(task!=null&&task.state!=CareTaskState.Completed&&task.state!=CareTaskState.Cancelled)
            {Intervention("核实建议","S"+signal.id+"已有T"+task.id+"负责，已提醒在岗人员",task.id);WakeAvailableStaff(task);return;}
            task=AddScheduledTask(ResidentOf(signal),"VerifySignal","人工建议核实线索",1,5);
            task.source="player_suggestion:S"+signal.id;task.signalId=signal.id;signal.taskId=task.id;
            Intervention("核实建议","S"+signal.id+"转成T"+task.id+"；仍需人员到场，未替代核实",task.id);
        }

        bool FamilyHelp(CareAgent family,int taskId)
        {
            if(family==null||family.role!=CareRole.Family||!family.visiting||family.route.Count>0||family.visitUntil<0||family.taskId>=0)return false;
            var task=Task(taskId);
            if(task==null||task.state!=CareTaskState.Waiting||task.kind!="Social"||task.resident!=family.linkedResident)return false;
            var resident=ResidentOf(task);
            if(!Home(resident).bounds.Contains(family.position)||!ActualContact(resident,family))return false;
            task.state=CareTaskState.Serving;task.claimed=task.arrived=minute;task.executorId=family.id;task.source="family_visit";
            task.remaining=12;family.taskId=task.id;family.activity="探访陪伴 · "+resident.name;
            RecordNeedContact(resident,family);
            family.nextDecision=family.visitUntil+1;
            Event(family,"家属实际帮助","已在房间开始陪伴T"+task.id+"，需实际相处12分钟才结算",task.id);
            return true;
        }
    }
}
