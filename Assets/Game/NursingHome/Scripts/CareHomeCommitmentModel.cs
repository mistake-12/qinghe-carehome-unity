using System;
using System.Collections.Generic;

namespace CareHome
{
    public enum CareCommitmentState { Promised, InProgress, DelayRequested, HandingOver, HandedOver, AwaitingFeedback, Unresolved, CancelRequested, Completed, Cancelled }
    public enum CareHandoverState { Preparing, Offered, Reading, AwaitingDecision, Accepted, Declined, Obsolete }
    [Serializable] public sealed class CareCommitmentEvent
    {public string kind,actorId,text;public float at;}
    [Serializable] public sealed class CareCommitmentReceipt
    {
        public string observerId,sourceId,kind,text;
        public bool understood;
        public float at,earliest=-1,latest=-1;
    }
    [Serializable] public sealed class CareCommitment
    {
        public string id,conversationId,residentId,responsibleId,createdById,kind,outcome="",lastContactId="";
        public int taskId;
        public CareCommitmentState state;
        public float created,earliest,latest,proposedEarliest=-1,proposedLatest=-1,overdueAt=-1,closedAt=-1,lastContactAttempt=-1000;
        public bool noticePending,cancelRequested;
        public string noticeKind="promise";
        public List<CareCommitmentEvent> events=new List<CareCommitmentEvent>();
        public List<CareCommitmentReceipt> receipts=new List<CareCommitmentReceipt>();
    }
    [Serializable] public sealed class CareHandover
    {
        public string id,commitmentId,fromId,toId,packet,outcome="";
        public CareHandoverState state;
        public float created,remaining,readAt=-1,acceptedAt=-1;
    }
    [Serializable] public sealed class CareConcurrentTalk
    {
        public string id,residentId,staffId,state="发言中";
        public int taskId,attempt;
        public float created,activeMinutes,spokenAt=-1,ended=-1;
        public CareConversation transcript;
    }
    [Serializable] public sealed class CareCommitmentArchive
    {
        public int schemaVersion=1,commitmentSequence,handoverSequence,briefTalkSequence;
        public string modelVersion;
        public List<CareCommitment> commitments;
        public List<CareHandover> handovers;
        public List<CareConcurrentTalk> briefTalks;
    }
}
