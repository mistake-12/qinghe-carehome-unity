using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        const float PromiseDelayMinutes=15,PromiseWindowMinutes=30,CommitmentContactCooldown=15,HandoverPrepareMinutes=2,HandoverReadMinutes=3,BriefTalkMinutes=1,BriefReplyTimeout=5;
        public readonly List<CareCommitment> commitments=new List<CareCommitment>();
        public readonly List<CareHandover> handovers=new List<CareHandover>();
        public readonly List<CareConcurrentTalk> briefTalks=new List<CareConcurrentTalk>();
        int commitmentSequence,handoverSequence,briefTalkSequence;
        public bool CommitmentModelEnabled=>CommunicationModelEnabled&&runControls.commitmentsEnabled;
        static bool CommitmentOpen(CareCommitment p)=>p.state!=CareCommitmentState.Completed&&p.state!=CareCommitmentState.Cancelled;
        static bool HandoverOpen(CareHandover h)=>h.state<=CareHandoverState.AwaitingDecision;
        CareCommitment Commitment(string id)=>commitments.FirstOrDefault(p=>p.id==id);
        CareCommitment TaskCommitment(CareTask task)=>task==null?null:Commitment(task.commitmentId);
        void ResetCommitments(){commitments.Clear();handovers.Clear();briefTalks.Clear();commitmentSequence=handoverSequence=briefTalkSequence=0;showCommitmentWindow=false;}
        public bool ConfigureCommitmentModel(bool enabled,out string message)
        {
            if(enabled&&!CommunicationModelEnabled){message="承诺与交接需要先启用多轮交流";return false;}
            if(RunInputsFrozen||commitments.Any(CommitmentOpen)||handovers.Any(HandoverOpen)){message="本局已推进或已有责任事项，请另开新局切换";return false;}
            runControls.commitmentsEnabled=enabled;message=enabled?"承诺、返回与交接已启用":"保留第2步交流机制";return true;
        }
        bool HandoverReserved(CareAgent a)=>CommitmentModelEnabled&&a!=null&&handovers.Any(h=>h.state==CareHandoverState.Preparing&&h.fromId==a.id||h.state==CareHandoverState.Reading&&h.toId==a.id);
        bool CanCommitmentAdmin(CareAgent a)=>a!=null&&IsCareStaff(a)&&a.recruited&&a.taskId<0&&!ConversationReserved(a)&&!BaseV2Reserved(a)&&!HandoverReserved(a)&&a.route.Count==0&&(a.actionUntil<=minute||a.activity.Contains("休息"));
        bool CommitmentDecision(CareAgent a)=>CommitmentModelEnabled&&CanCommitmentAdmin(a)&&(commitments.Any(p=>CommitmentOpen(p)&&p.responsibleId==a.id)||handovers.Any(h=>h.toId==a.id&&(h.state==CareHandoverState.Offered||h.state==CareHandoverState.AwaitingDecision)));
        void CommitmentEvent(CareCommitment p,string kind,string actor,string text)
        {p.events.Add(new CareCommitmentEvent{kind=kind,actorId=actor??"",text=text,at=minute});if(p.events.Count>64)p.events.RemoveAt(0);}
        void CommitmentReceipt(CareCommitment p,CareAgent observer,string kind,string source,string text,bool understood,float earliest=-1,float latest=-1)
        {
            if(observer==null)return;p.receipts.Add(new CareCommitmentReceipt{observerId=observer.id,kind=kind,sourceId=source,text=understood?text:"收到交流但尚未理解具体说明",understood=understood,at=minute,earliest=understood?earliest:-1,latest=understood?latest:-1});
            if(p.receipts.Count>128)p.receipts.RemoveAt(0);observer.Remember(Clock+" "+p.receipts.Last().text);
        }
        bool PromiseWindow(CareAgent staff,CareAgent resident,bool later,out float earliest,out float latest)
        {
            float occupied=Task(staff.taskId)?.remaining??0;
            float travel=navigation.Distance(staff.position,resident.position)/Mathf.Max(.01f,MovementPace(staff));
            earliest=minute+(later?Mathf.Max(PromiseDelayMinutes,occupied+travel):0);latest=earliest+PromiseWindowMinutes;
            if(!Finite(earliest)||!ScheduledAt(staff,Mathf.FloorToInt(earliest/1440)%7,Mathf.FloorToInt(earliest)%1440))return false;
            for(float t=earliest+1;t<=latest;t++)if(!ScheduledAt(staff,Mathf.FloorToInt(t/1440)%7,Mathf.FloorToInt(t)%1440)){latest=t-1;break;}
            return latest>=earliest;
        }
        CareCommitment RegisterCommitment(CareConversation c,CareAgent responsible,CareTask task,bool later,CareRecipientView view)
        {
            var existing=TaskCommitment(task);if(existing!=null)return existing;
            var resident=ResidentOf(task);PromiseWindow(responsible,resident,later,out float from,out float to);
            var p=new CareCommitment{id="P"+(++commitmentSequence).ToString("D6"),conversationId=c.id,residentId=resident.id,responsibleId=responsible.id,createdById=responsible.id,
                kind=task.kind,taskId=task.id,created=minute,earliest=from,latest=to,noticePending=view?.understood!=true};
            commitments.Add(p);task.commitmentId=p.id;c.commitmentId=p.id;
            CommitmentEvent(p,"promised",responsible.id,"负责跟进明确请求；服务尚未完成");
            CommitmentReceipt(p,resident,"promise",view?.utteranceId??c.id,view?.perceivedText??"尚未收到说明",view?.understood==true,from,to);
            responsible.nextDecision=Mathf.Min(responsible.nextDecision,minute+1);return p;
        }
        void AdvanceCommitments(float delta)
        {
            if(!CommitmentModelEnabled)return;
            AdvanceHandovers(delta);
            foreach(var p in commitments.Where(CommitmentOpen).ToArray())
            {
                var resident=agents.FirstOrDefault(a=>a.id==p.residentId);var task=Task(p.taskId);
                if(resident==null){p.state=CareCommitmentState.Cancelled;p.closedAt=minute;p.outcome="本人离院，责任观察截止，不代表需要已满足";CommitmentEvent(p,"observation_ended","SYSTEM",p.outcome);continue;}
                if(task==null){p.state=CareCommitmentState.Unresolved;p.outcome="关联工单缺失，需复核";continue;}
                if(task.state==CareTaskState.Cancelled){p.state=CareCommitmentState.Cancelled;p.closedAt=minute;p.outcome="工单已取消，未认定护理完成";continue;}
                if(task.state==CareTaskState.AwaitingFeedback){p.state=CareCommitmentState.AwaitingFeedback;WakeCommitmentOwner(p);continue;}
                if(task.state==CareTaskState.Completed)
                {
                    if(task.feedback!="未回应"&&task.feedbackAt>=0&&task.feedback!="仍需帮助")
                    {p.state=CareCommitmentState.Completed;p.closedAt=minute;p.outcome="实际服务后，本人确认本次结果";CommitmentEvent(p,"completed",p.residentId,p.outcome);}
                    else {p.state=CareCommitmentState.Unresolved;p.noticePending=true;p.noticeKind="feedback";}
                    if(CommitmentOpen(p))WakeCommitmentOwner(p);continue;
                }
                if(p.overdueAt<0&&minute>p.latest){p.overdueAt=minute;CommitmentEvent(p,"overdue","SYSTEM","原时间窗已过，责任仍保留");}
                if(p.cancelRequested)p.state=CareCommitmentState.CancelRequested;
                else if(p.proposedEarliest>=0)p.state=CareCommitmentState.DelayRequested;
                else if(handovers.Any(h=>h.commitmentId==p.id&&HandoverOpen(h)))p.state=CareCommitmentState.HandingOver;
                else if(task.state==CareTaskState.Travelling||task.state==CareTaskState.Serving)p.state=CareCommitmentState.InProgress;
                else if(p.state!=CareCommitmentState.HandedOver)p.state=CareCommitmentState.Promised;
                WakeCommitmentOwner(p);
            }
        }
        void WakeCommitmentOwner(CareCommitment p)
        {var owner=Person(p.responsibleId);if(owner!=null&&CanCommitmentAdmin(owner)&&(minute>=p.earliest||p.noticePending||!StaffOnDuty(owner))){owner.nextDecision=Mathf.Min(owner.nextDecision,minute+1);owner.decisionTrigger="承诺与责任待办";}}
        void AddCommitmentOptions(CareAgent a,List<CareOption> options)
        {
            if(!CommitmentModelEnabled)return;
            if(a.role==CareRole.Resident)
            {
                foreach(var p in commitments.Where(p=>p.residentId==a.id&&CommitmentOpen(p)).Take(3))
                {
                    if(ActorConversation(a)==null){options.Add(new CareOption("PC_ASK_"+p.id,"询问已提出请求的进度或再次联系",minute-(Task(p.taskId)?.created??p.created)>a.Personality.patience?95:20));
                        options.Add(new CareOption("PC_CANCEL_"+p.id,"请求取消尚未完成的安排，等待实际确认",5));}
                }
                options.RemoveAll(o=>o.id=="CANCEL"&&TaskCommitment(Task(a.taskId))!=null);return;
            }
            if(!CanCommitmentAdmin(a))return;
            foreach(var h in handovers.Where(h=>h.toId==a.id&&(h.state==CareHandoverState.Offered||h.state==CareHandoverState.AwaitingDecision)).Take(2))
            {
                if(!StaffOnDuty(a))continue;
                if(h.state==CareHandoverState.Offered)options.Add(new CareOption("HO_READ_"+h.id,"读取交班资料；读取后才能决定是否接下",85));
                else {options.Add(new CareOption("HO_ACCEPT_"+h.id,"明确接下已读取的责任事项",90));options.Add(new CareOption("HO_DECLINE_"+h.id,"拒绝接班并保留原责任人",15));}
            }
            foreach(var p in commitments.Where(p=>p.responsibleId==a.id&&CommitmentOpen(p)).Take(4))
            {
                var task=Task(p.taskId);if(task==null)continue;
                if(StaffOnDuty(a)&&minute>=p.earliest&&task.state==CareTaskState.Waiting&&MayServe(a,task))options.Add(new CareOption("PC_RETURN_"+p.id,"按承诺实际返回并处理已明确请求",100+Mathf.Min(30,Mathf.Max(0,minute-p.latest))));
                if(StaffOnDuty(a)&&minute-p.lastContactAttempt>=CommitmentContactCooldown&&(p.noticePending||p.overdueAt>=0||p.cancelRequested||p.state==CareCommitmentState.Unresolved||p.state==CareCommitmentState.AwaitingFeedback))
                    options.Add(new CareOption("PC_CONTACT_"+p.id,"实际联系本人，说明处理进度或核对剩余事项",p.noticePending||p.cancelRequested?105:72));
                if(StaffOnDuty(a)&&task.state==CareTaskState.Waiting&&p.proposedEarliest<0&&PromiseWindow(a,ResidentOf(task),true,out _,out _))options.Add(new CareOption("PC_DELAY_"+p.id,"提出新的时间窗，须向本人传达并获回应",minute>p.latest?80:12));
                if(!handovers.Any(h=>h.commitmentId==p.id&&HandoverOpen(h))&&SelectHandoverRecipient(p,a)!=null)options.Add(new CareOption("PC_OFFER_"+p.id,"准备交班资料；对方接下前仍由我负责",!StaffOnDuty(a)?115:minute>p.latest?85:10));
            }
        }
        CareAgent SelectHandoverRecipient(CareCommitment p,CareAgent from)
        {var task=Task(p.taskId);return CareStaff().Where(a=>a!=from&&StaffOnDuty(a)&&a.level>=(task?.difficulty??1)).OrderBy(a=>a.taskId>=0?1:0).ThenBy(a=>a.id,StringComparer.Ordinal).FirstOrDefault();}
        public CareHandover OfferHandover(string commitmentId,string fromId,string toId="")
        {
            var p=Commitment(commitmentId);var from=Person(fromId);var to=string.IsNullOrEmpty(toId)?p==null?null:SelectHandoverRecipient(p,from):Person(toId);var task=p==null?null:Task(p.taskId);
            if(!CommitmentModelEnabled||FoundationEnabled&&!foundation.handoversEnabled||p==null||!CommitmentOpen(p)||p.responsibleId!=fromId||!CanCommitmentAdmin(from)||to==null||to==from||!IsCareStaff(to)||!StaffOnDuty(to)||to.level<(task?.difficulty??1)||handovers.Any(h=>h.commitmentId==p.id&&HandoverOpen(h)))return null;
            var h=new CareHandover{id="H"+(++handoverSequence).ToString("D6"),commitmentId=p.id,fromId=fromId,toId=to.id,created=minute,state=CareHandoverState.Preparing,remaining=HandoverPrepareMinutes,
                packet="请求人"+p.residentId+"；已公开请求"+NeedConversationLabel(p.kind)+"；责任窗"+ClockAt(p.earliest)+"—"+ClockAt(p.latest)+"；工单"+p.taskId+"状态"+task.state+"；阶段"+task.workflowPhase+"；剩余模拟时间"+task.remaining.ToString("F1")+"；尚未确认："+(task.feedbackAt<0?"本人服务结果反馈":task.feedback)};
            handovers.Add(h);p.state=CareCommitmentState.HandingOver;from.actionUntil=0;from.arrivalAction="";from.activity="准备责任交班";InvalidateDecision(from);
            CommitmentEvent(p,"handover_preparing",fromId,"准备资料，责任尚未转移");return h;
        }
        void AdvanceHandovers(float delta)
        {
            foreach(var h in handovers.Where(HandoverOpen).ToArray())
            {
                var p=Commitment(h.commitmentId);
                if(p==null||!CommitmentOpen(p)||p.responsibleId!=h.fromId){h.state=CareHandoverState.Obsolete;h.outcome="原责任已结束或变化，未转移";continue;}
                var actor=Person(h.state==CareHandoverState.Preparing?h.fromId:h.toId);
                if(h.state!=CareHandoverState.Preparing&&h.state!=CareHandoverState.Reading)continue;
                if(actor==null||actor.taskId>=0||ConversationReserved(actor)||BaseV2Reserved(actor))
                {h.state=h.state==CareHandoverState.Preparing?CareHandoverState.Obsolete:CareHandoverState.Offered;h.outcome="交班工作中断，原责任保留";continue;}
                h.remaining=Mathf.Max(0,h.remaining-delta);if(h.remaining>0)continue;
                if(h.state==CareHandoverState.Preparing){h.state=CareHandoverState.Offered;var receiver=Person(h.toId);if(receiver!=null)receiver.nextDecision=Mathf.Min(receiver.nextDecision,minute+1);}
                else {h.state=CareHandoverState.AwaitingDecision;h.readAt=minute;actor.Remember(Clock+" 已读取交班资料："+h.packet);}
                actor.activity="交班待确认";actor.nextDecision=minute+1;
            }
        }
        bool ApplyCommitmentChoice(CareAgent a,string id)
        {
            var parts=id.Split('_');if(parts.Length!=3)return false;
            if(parts[0]=="HO")
            {
                var h=handovers.FirstOrDefault(x=>x.id==parts[2]);if(h==null||h.toId!=a.id||!StaffOnDuty(a)||!CanCommitmentAdmin(a))return false;
                var p=Commitment(h.commitmentId);if(p==null||!CommitmentOpen(p)||p.responsibleId!=h.fromId)return false;
                if(parts[1]=="READ"&&h.state==CareHandoverState.Offered){h.state=CareHandoverState.Reading;h.remaining=HandoverReadMinutes;a.actionUntil=0;a.activity="读取责任交班";return true;}
                if(h.state!=CareHandoverState.AwaitingDecision||h.readAt<0)return false;
                if(parts[1]=="ACCEPT")
                {h.state=CareHandoverState.Accepted;h.acceptedAt=minute;h.outcome="对方已明确接下";p.responsibleId=a.id;p.state=CareCommitmentState.HandedOver;p.noticePending=true;p.noticeKind="handover";
                    CommitmentEvent(p,"handover_accepted",a.id,h.outcome);CommitmentReceipt(p,Person(h.fromId),"handover_ack",h.id,"对方已在交班板确认接下责任",true);a.nextDecision=minute+1;return true;}
                if(parts[1]=="DECLINE"){h.state=CareHandoverState.Declined;h.outcome="对方拒绝，原责任保留";CommitmentEvent(p,"handover_declined",a.id,h.outcome);return true;}return false;
            }
            var promise=Commitment(parts[2]);if(promise==null||!CommitmentOpen(promise))return false;
            if(parts[1]=="ASK"&&promise.residentId==a.id)return StartCommitmentContact(promise,"status")!=null;
            if(parts[1]=="CANCEL"&&promise.residentId==a.id){promise.cancelRequested=true;promise.state=CareCommitmentState.CancelRequested;promise.noticePending=true;promise.noticeKind="cancel";CommitmentEvent(promise,"cancel_requested",a.id,"本人要求取消，尚待实际确认");return true;}
            if(promise.responsibleId!=a.id||!CanCommitmentAdmin(a))return false;
            var task=Task(promise.taskId);
            if(parts[1]=="RETURN")return minute>=promise.earliest&&task!=null&&Claim(a,task);
            if(parts[1]=="OFFER")return OfferHandover(promise.id,a.id)!=null;
            if(parts[1]=="DELAY")
            {if(!StaffOnDuty(a)||!PromiseWindow(a,Person(promise.residentId),true,out float from,out float to))return false;promise.proposedEarliest=from;promise.proposedLatest=to;promise.state=CareCommitmentState.DelayRequested;promise.noticePending=true;promise.noticeKind="delay";StartCommitmentContact(promise,"delay");return true;}
            if(parts[1]=="CONTACT")return StartCommitmentContact(promise,promise.cancelRequested?"cancel":promise.proposedEarliest>=0?"delay":promise.state==CareCommitmentState.Unresolved?"feedback":promise.noticeKind)!=null;
            return false;
        }
        string CommitmentContext(CareAgent a)
        {
            if(!CommitmentModelEnabled)return "";var text=new StringBuilder();
            foreach(var p in commitments.Where(p=>CommitmentOpen(p)&&p.responsibleId==a.id).Take(3))text.AppendLine("我负责的承诺"+p.id+"："+NeedConversationLabel(p.kind)+"；原时间窗"+ClockAt(p.earliest)+"—"+ClockAt(p.latest)+"；状态"+p.state+"；公开工单"+Task(p.taskId)?.state+"。到期不等于完成，对方接下交接前仍由我负责。");
            foreach(var p in commitments.Where(p=>p.residentId==a.id).Take(4))foreach(var receipt in p.receipts.Where(r=>r.observerId==a.id).Reverse().Take(2))text.AppendLine("我实际接收的安排："+receipt.text+"；来源"+receipt.sourceId+"；"+ClockAt(receipt.at));
            foreach(var h in handovers.Where(h=>h.toId==a.id&&HandoverOpen(h)).Take(2))text.AppendLine(h.state==CareHandoverState.AwaitingDecision?"已读取交班"+h.id+"："+h.packet:"交班邀请"+h.id+"：尚未完成读取，不知道详细内容。");
            return text.ToString();
        }
        void ExportCommitments()
        {WriteProvenanceJson(Path.Combine(outputDirectory,"commitments.json"),JsonUtility.ToJson(new CareCommitmentArchive{modelVersion=ModelVersion,commitmentSequence=commitmentSequence,handoverSequence=handoverSequence,briefTalkSequence=briefTalkSequence,commitments=commitments,handovers=handovers,briefTalks=briefTalks},true));}
    }
}
