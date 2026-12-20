using System;
using System.Collections.Generic;
using UnityEngine;

namespace CareHome
{
    public enum CareConversationPurpose { Request, Greeting, SharePreference, QuietCompany, CommitmentUpdate }
    public enum CareConversationState { Invited, Approaching, Speaking, Replying, Checking, Negotiating, QuietTogether, Paused, Closed }
    public enum CareSpeechIntent { Unclear, Request, Greeting, SharePreference, AskRepeat, CheckMeaning, Confirm, Correct, Accept, Decline, Postpone, OfferSelfCare, AcceptAlternative, DeclineAlternative, QuietInvite, QuietAccept, Cancel, Promise, CommitmentUpdate, DelayProposal }
    [Serializable] public sealed class CareUtterance
    {
        public string id,speakerId,recipientId,text,intendedKind="",factId="";
        public CareSpeechIntent intent;
        public CareNeedViewState declaredState;
        public CareCommunicationChannel channel;
        public int complexity=1;
        public float at;
    }
    [Serializable] public sealed class CareRecipientView
    {
        public string utteranceId,speakerId,recipientId,perceivedText,perceivedKind="";
        public CareSpeechIntent perceivedIntent;
        public CareNeedViewState perceivedNeedState;
        public bool received,understood,confirmed;
        public float at;
    }
    [Serializable] public sealed class CareConversation
    {
        public string commitmentId="",commitmentAction="";
        public string id,initiatorId,partnerId,roomId,privateKind="",sharedFactId="",nextSpeakerId="",confirmedKind="",proposal="",outcome="",pauseReason="";
        public CareConversationPurpose purpose;
        public CareConversationState state;
        public CareNeedViewState privateDeclaredState=CareNeedViewState.Unmet;
        public CareCommunicationChannel channel;
        public bool supported,unresolved=true;
        public int sequence,sessionTurns,repairAttempts,taskId=-1,sourceTaskId=-1;
        public float created,started=-1,ended=-1,nextTurnAt,lastProgressAt,resumeAt,quietMinutes;
        public Vector2 location;
        public List<CareUtterance> utterances=new List<CareUtterance>();
        public List<CareRecipientView> views=new List<CareRecipientView>();
    }
    [Serializable] public sealed class CareConversationJournalEntry
    {
        public string runId,modelVersion,conversationId;
        public CareUtterance utterance;
        public CareRecipientView recipientView;
    }
    [Serializable] public sealed class CareConversationArchive
    {
        public int schemaVersion=1,sequence;
        public string modelVersion;
        public List<CareConversation> conversations;
    }
}
