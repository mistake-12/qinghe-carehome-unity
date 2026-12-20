using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        float managerHoldUntil;
        public void InvalidateDecision(CareAgent a)
        {a.revision++;a.pendingDecision=false;a.pendingIdle=false;}
        public void InvalidateAllDecisions()
        {
            if(!this)return;
            foreach(var a in agents){InvalidateDecision(a);a.nextDecision=Mathf.Min(a.nextDecision,minute+2);}
        }
        public void SetDevices(bool enabled)
        {
            devicesEnabled=enabled;InvalidateDecision(device);device.nextDecision=minute+1;
            RefreshDeviceVisuals();
            device.activity=enabled?"设备已启用":"设备辅助关闭";
            Event(manager,"配置变更","设备辅助"+(enabled?"开启":"关闭"));
            Intervention("设备配置","设备辅助"+(enabled?"开启":"关闭")+"；基础巡视继续执行");
        }
        public void SetPolicy(int value)
        {
            policy=Mathf.Clamp(value,0,2);InvalidateDecision(manager);
            managerHoldUntil=(Mathf.Floor(minute/240)+1)*240;manager.nextDecision=managerHoldUntil;
            manager.activity="人工设置："+PolicyName;
            foreach(var c in caregivers)if(IsOnDuty(c)&&c.taskId<0)
            {InvalidateDecision(c);WakeCaregiver(c);c.nextDecision=Mathf.Min(c.nextDecision,minute+2);}
            Event(manager,"玩家策略","采用"+PolicyName+"，保持至下一规划轮次");
            Intervention("调度策略","采用"+PolicyName+"，保持至下一四小时规划边界");
        }
        public void SetAIEnabled(bool enabled)
        {ai.CancelPending();ai.config.enabled=enabled;Event(manager,"配置变更",enabled?"真实AI已开启":"真实AI已关闭，保留已接受计划并依事实执行");Intervention("AI配置",enabled?"启用真实模型决策":"关闭真实模型决策");}
        void WakeCaregiver(CareAgent a)
        {
            if(V2Reserved(a))return;
            bool waiting=a.arrivalAction=="护士站待命"||a.activity=="护士站待命";
            bool rested=a.activity=="护工休息"&&a.fatigue<45;
            if(!waiting&&!rested&&!a.pendingIdle)return;
            InvalidateDecision(a);a.route.Clear();a.actionUntil=0;a.arrivalAction="";
            a.activity="收到新任务，准备选择";a.nextDecision=minute;
        }
        string DecisionSignature(CareAgent a,List<CareOption> options)
        {
            var conversation=ActorConversation(a);if(conversation!=null)return "conversation|"+conversation.id+"|"+conversation.state+"|"+conversation.sequence+"|"+string.Join(",",options.Select(x=>x.id));
            string signature=(IsNight?"夜":"日")+"|"+a.lifeRevision+"|";
            if(a.role==CareRole.Resident)
                return signature+string.Join(",",new[]{a.hunger,a.tiredness,a.hygiene,a.loneliness,a.worry,a.discomfort}.Select(x=>(int)(x/25)))+"|"+(a.taskId>=0?"服务等待":"自由");
            if(a.role==CareRole.Caregiver)
                return signature+policy+"|"+a.workZone+"|"+a.workFocus+"|"+(int)(a.fatigue/25)+"|"+string.Join(",",options.Where(x=>x.task>=0).Select(x=>Task(x.task)?.kind).Distinct());
            return signature+string.Join(",",options.Select(x=>x.id));
        }
        CareChoice PlanChoice(CareAgent a,List<CareOption> options)
        {
            var best=options.OrderByDescending(x=>x.score).First();
            var planned=options.FirstOrDefault(x=>x.id==a.aiAction);
            if(a.role==CareRole.Caregiver&&!string.IsNullOrEmpty(a.aiTaskKind))
                planned=options.Where(x=>x.task>=0&&Task(x.task)?.kind==a.aiTaskKind).OrderByDescending(x=>x.score).FirstOrDefault();
            bool follows=planned!=null&&planned.score>=best.score-25;
            return new CareChoice{optionId=follows?planned.id:best.id,
                reason=(follows?"沿用本轮AI偏好：":"事实变化，按本轮规则调整：")+a.aiReason,speech=""};
        }
        public bool AcceptDecision(CareAgent a,int revision,float started,CareChoice choice,string source,string context="",string trigger="异步结果",string signature="")
        {
            if(!agents.Contains(a)||a.revision!=revision){staleDecisions++;return false;}
            a.pendingDecision=false;a.pendingIdle=false;
            if(minute-started>240)
            {InvalidateDecision(a);staleDecisions++;a.nextDecision=minute+2;Event(a,"决策过期","未执行四小时前的建议，重新观察事实");return false;}
            bool applied=choice!=null&&TryApplyChoice(a,choice.optionId);
            if(applied)SelectWish(a,choice,source);
            if(!applied)a.nextDecision=minute+3;
            if(choice==null)return false;
            a.lastDecision=minute;a.lastSource=source;a.lastReason=choice.reason;
            a.speech=CommunicationModelEnabled&&((choice.optionId??"").StartsWith("FD_",StringComparison.Ordinal)||(choice.optionId??"").StartsWith("PC_",StringComparison.Ordinal)||(choice.optionId??"").StartsWith("HO_",StringComparison.Ordinal)||(choice.optionId??"").StartsWith("BR_",StringComparison.Ordinal)||(choice.optionId??"").StartsWith("CV",StringComparison.Ordinal)||(choice.optionId??"").StartsWith("REQUEST_",StringComparison.Ordinal)||(choice.optionId??"").StartsWith("FAMILIAR_",StringComparison.Ordinal))?(applied?LastConversationSpeech(a):""):string.IsNullOrWhiteSpace(choice.speech)?LocalSpeech(a,choice.optionId??""):choice.speech;
            if(source.StartsWith("LLM",StringComparison.Ordinal))
            {
                llmDecisions++;
                if(applied){a.lastAI=minute;a.aiAction=choice.optionId;a.aiReason=choice.reason;a.aiSignature=signature;a.aiTaskKind=Task(a.taskId)?.kind??"";}
            }
            else if(source.StartsWith("AI计划执行",StringComparison.Ordinal))planDecisions++;
            else localDecisions++;
            var record=new CareDecisionRecord{runId=runId,time=Clock,minute=minute,agentId=a.id,name=a.name,role=a.role.ToString(),trigger=trigger,source=source,
                action=choice.optionId,context=context,reason=choice.reason,speech=a.speech,taskId=a.taskId,candidates=a.decisionCandidates,
                result=applied?"行动已接受："+a.activity:"条件已改变，未执行；稍后重新决策"};
            Record(record);a.Remember(Clock+" "+record.result);return applied;
        }
    }
}
