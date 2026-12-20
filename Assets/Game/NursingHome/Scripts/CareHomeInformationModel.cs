using System;
using System.Collections.Generic;

namespace CareHome
{
    public enum CareCommunicationChannel { FaceToFace, Written, Gesture, Phone }
    public enum CareNeedViewState { Unknown, NoCurrentNeed, Unmet, Met }

    [Serializable] public sealed class CareCommunicationProfile
    {
        public int schemaVersion=1;
        public CareCommunicationChannel preferredChannel;
        public bool hearingAidAvailable,glassesAvailable,largePrint,shortSentences=true,yesNoSupport,extraResponseTime=true,familiarPartnerPreferred;
        public float assessedAt=-1;
        public string sourceKind="unknown",sourceId="",note="尚无个人沟通支持评估";
    }
    [Serializable] public sealed class CarePersonalFact
    {
        public string id,key,value,sourceKind,sourceId;
        public float obtainedAt=-1;
        public List<string> knownByIds=new List<string>();
    }
    [Serializable] public sealed class CareNeedAssessment
    {
        public string residentId,kind,sourceKind,sourceId,cue;
        public CareNeedViewState state;
        public float observedAt;
        public int taskId=-1;
    }
    [Serializable] public sealed class CarePersonalFactReceipt
    {
        public string residentId,factId,key,value,sourceKind,sourceId,originalSourceKind;
        public float obtainedAt;
    }
    [Serializable] public sealed class CareSelfPerception
    {
        public string kind,feeling;
        public float updatedAt;
    }
    // Sender's intended content stays private. The recipient gets a separate receipt.
    [Serializable] public sealed class CarePrivateExpression
    {
        public string id,recipientId,intendedKind,intendedText;
        public CareCommunicationChannel channel;
        public CareNeedViewState declaredState;
        public float expressedAt;
    }
    [Serializable] public sealed class CareInformationReceipt
    {
        public string expressionId,residentId,perceivedKind,text,sourceKind;
        public bool understood;
        public CareNeedViewState perceivedState;
        public CareCommunicationChannel channel;
        public float receivedAt;
    }
}
