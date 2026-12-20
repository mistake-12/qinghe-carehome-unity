using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        CareConversation StartCommitmentContact(CareCommitment p,string action)
        {
            var resident=Person(p.residentId);var owner=Person(p.responsibleId);
            if(!CommitmentModelEnabled||!CommitmentOpen(p)||resident==null||owner==null||!StaffOnDuty(owner)||!CanCommitmentAdmin(owner)||!FreeForConversation(resident,true)||ActorConversation(resident)!=null||ActorConversation(owner)!=null)return null;
            var c=CreateConversation(resident,owner,CareConversationPurpose.CommitmentUpdate,p.kind,true,-1,false,CareNeedViewState.Unknown);
            if(c==null)return null;owner.actionUntil=0;owner.arrivalAction="";c.commitmentId=p.id;c.commitmentAction=p.cancelRequested?"cancel":p.proposedEarliest>=0?"delay":action;
            p.lastContactId=c.id;p.lastContactAttempt=minute;return c;
        }
        bool CommitmentConversationOptions(CareAgent actor,CareConversation c,List<CareOption> options)
        {
            if(c.purpose!=CareConversationPurpose.CommitmentUpdate)return false;
            if(minute<c.nextTurnAt||c.nextSpeakerId!=actor.id)return true;var p=Commitment(c.commitmentId);
            if(p==null||!CommitmentOpen(p))return true;
            void Add(string action,string text,float score)=>options.Add(new CareOption("CV_"+c.id+"_"+action,text,score));
            if(actor.id==c.partnerId)
            {
                Add("NOTICE","实际说明进度、责任或待确认的安排",90);
                Add("NOTICE_WRITTEN","用文字/大字说明安排",Person(p.residentId).abilities.hearing<55||c.repairAttempts>0?100:45);
            }
            else
            {
                var received=LastReceived(c,actor);
                if(received?.understood!=true)Add("NOTICE_REPEAT","说明尚未听清，请用合适方式再说一次",95);
                else if(c.commitmentAction=="delay")
                {Add("NOTICE_YES","同意刚刚听清的新时间窗",70);Add("NOTICE_NO","不接受这个延期，保留原安排并继续处理",35);}
                else if(c.commitmentAction=="cancel")Add("NOTICE_CANCEL","确认取消后续安排，不抹除已经发生的服务",90);
                else if(c.commitmentAction=="feedback")
                {float need=RemainingNeed(actor,p.kind);Add("NOTICE_MET","说明本次服务已经满足我的需要",need<55?95:20);Add("NOTICE_RECHECK","说明仍需帮助，要求继续复查",need>=55?100:15);}
                else Add("NOTICE_ACK","确认听到了进度说明，继续等待实际处理",85);
            }
            Add("NOTICE_STOP","中断说明，未确认部分保留待续",5);return true;
        }
        bool ApplyCommitmentConversation(CareAgent actor,CareConversation c,string action)
        {
            var p=Commitment(c.commitmentId);if(p==null||!CommitmentOpen(p)||!ActualContact(Person(c.initiatorId),Person(c.partnerId)))return false;
            var resident=Person(p.residentId);var task=Task(p.taskId);
            if(action=="NOTICE_STOP"){PauseConversation(c,"说明中断，原责任与未确认事项保留");return true;}
            if(actor.id==c.partnerId&&(action=="NOTICE"||action=="NOTICE_WRITTEN"))
            {
                if(action=="NOTICE_WRITTEN"){c.channel=CareCommunicationChannel.Written;c.supported=true;}
                string text=c.commitmentAction=="delay"?"我提出把这件事改到"+ClockAt(p.proposedEarliest)+"至"+ClockAt(p.proposedLatest)+"，您是否同意？原时间窗在您确认前仍保留。":
                    c.commitmentAction=="cancel"?"您要求取消后续安排，请确认；已发生的服务不会被抹除。":
                    c.commitmentAction=="feedback"?"记录尚未确认服务效果，您现在是否仍需要这方面的帮助？":
                    "我现在负责跟进您的"+NeedConversationLabel(p.kind)+"；目前工单"+TaskStateName(task.state)+"，原时间窗为"+ClockAt(p.earliest)+"至"+ClockAt(p.latest)+"。";
                var view=EmitConversation(c,actor,c.commitmentAction=="delay"?CareSpeechIntent.DelayProposal:CareSpeechIntent.CommitmentUpdate,text,p.kind);
                if(view==null)return false;CommitmentReceipt(p,resident,c.commitmentAction,view.utteranceId,view.perceivedText,view.understood,c.commitmentAction=="delay"?p.proposedEarliest:p.earliest,c.commitmentAction=="delay"?p.proposedLatest:p.latest);
                if(view.understood&&c.commitmentAction!="delay"&&c.commitmentAction!="cancel")p.noticePending=false;
                SetConversationTurn(c,CareConversationState.Checking,resident.id);return true;
            }
            if(actor!=resident)return false;
            if(action=="NOTICE_REPEAT")
            {EmitConversation(c,actor,CareSpeechIntent.AskRepeat,"我还没弄清刚才的说明，请换一种合适的方式再说。 ");c.repairAttempts++;SetConversationTurn(c,CareConversationState.Replying,p.responsibleId);return true;}
            var last=LastReceived(c,actor);if(last?.understood!=true)return false;
            var reply=EmitConversation(c,actor,CareSpeechIntent.Confirm,action=="NOTICE_NO"?"我不同意这次延期，请保留原来的安排。":action=="NOTICE_RECHECK"?"我仍需要帮助，请继续复查。":action=="NOTICE_CANCEL"?"我确认取消后续安排。":action=="NOTICE_MET"?"这次服务已经满足了我的需要。":"我听清并同意刚才的说明。",p.kind);
            if(reply?.understood!=true){PauseConversation(c,"本人回应尚未被理解，未完成改期或取消");return true;}
            if(action=="NOTICE_YES"&&c.commitmentAction=="delay")
            {if(p.proposedLatest<minute){p.proposedEarliest=p.proposedLatest=-1;PauseConversation(c,"提议时间窗已过，需重新商议，原时间窗未被覆盖");return true;}string oldWindow=ClockAt(p.earliest)+"—"+ClockAt(p.latest);p.earliest=Mathf.Max(p.proposedEarliest,minute);p.latest=p.proposedLatest;p.proposedEarliest=p.proposedLatest=-1;p.noticePending=false;p.noticeKind="status";p.state=CareCommitmentState.Promised;CommitmentEvent(p,"delay_accepted",actor.id,"新时间窗已实际说明并由双方接收："+oldWindow+" → "+ClockAt(p.earliest)+"—"+ClockAt(p.latest));}
            if(action=="NOTICE_NO")
            {p.proposedEarliest=p.proposedLatest=-1;p.noticePending=false;p.noticeKind="status";CommitmentEvent(p,"delay_declined",actor.id,"原时间窗保留，延期未生效");}
            if(action=="NOTICE_CANCEL")
            {
                if(task.state==CareTaskState.Waiting)CancelTask(resident);
                else if(task.state==CareTaskState.AwaitingFeedback)ResolveFeedback(task,"未回应",false);
                else if(task.state==CareTaskState.Travelling||task.state==CareTaskState.Serving){PauseConversation(c,"当前处理中，取消保留待安全处理");return true;}
                p.state=CareCommitmentState.Cancelled;p.closedAt=minute;p.outcome="双方实际确认停止后续安排；不是服务效果确认";CommitmentEvent(p,"cancelled",actor.id,p.outcome);
            }
            if(action=="NOTICE_MET"||action=="NOTICE_RECHECK")
            {
                if(task.state==CareTaskState.Completed&&task.feedback=="未回应")task.state=CareTaskState.AwaitingFeedback;
                ResolveFeedback(task,action=="NOTICE_RECHECK"?"仍需帮助":"认可",action=="NOTICE_RECHECK");p.noticePending=false;
            }
            CloseConversation(c,"已实际交换安排说明；服务结果另由工单记录",false);return true;
        }
        bool AcceptWithCommitment(CareConversation c,CareAgent staff,bool later)
        {
            var resident=Person(c.initiatorId);if(!PromiseWindow(staff,resident,later,out float from,out float to))return false;
            var view=EmitConversation(c,staff,CareSpeechIntent.Promise,"我负责跟进您的"+NeedConversationLabel(c.confirmedKind)+"，预计在"+ClockAt(from)+"至"+ClockAt(to)+"之间返回或安排合适人员；还没有完成服务。",c.confirmedKind);
            string kind=c.confirmedKind;CloseConversation(c,"已答应跟进，等待实际履行",false);var task=CreateTask(resident,kind);
            if(task==null){c.unresolved=true;c.outcome="建单条件变化，原事项仍需核对";return false;}
            task.source="conversation:"+c.id;task.conversationId=c.id;c.taskId=task.id;RegisterCommitment(c,staff,task,later,view);return true;
        }
    }
}
