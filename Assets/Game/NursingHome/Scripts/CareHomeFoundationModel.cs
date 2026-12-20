using System;
using System.Collections.Generic;

namespace CareHome
{
    [Serializable] public sealed class CareSocialExperience
    {public string key,observerId,otherId,sourceId,kind,interpretation,roomId;public bool understood;public float at;}
    [Serializable] public sealed class CarePrivateCircle
    {public string id,title,state="形成中";public List<string> members=new List<string>();}
    [Serializable] public sealed class CareCircleInvitation
    {public string id,circleId,fromId,toId,state="待回应";public float at;}
    [Serializable] public sealed class CarePlaceKnowledge
    {public string residentId,roomId,sourceId,source;public float at;}
    [Serializable] public sealed class CareParticipation
    {public string residentId,sessionId,mode="旁观",outcome="尚未结束";public float joined,activeMinutes;public bool settled;}
    [Serializable] public sealed class CareAdjustment
    {public string residentId;public float orientation,connection,agency;public string lastSource="尚无实际经历";}
    [Serializable] public sealed class CareSurveyEvent
    {public string id,anonymousId,modelId,group,kind,source,split="train";public float started,ended=-1;public bool understood,censored;}
    [Serializable] public sealed class CareSurveyDataset
    {public int schemaVersion=1;public string source,population,unit="simulated_minute",note;public bool synthetic;public List<CareSurveyEvent> events=new List<CareSurveyEvent>();}
    [Serializable] public sealed class CareFoundationState
    {
        public int schemaVersion=1,circleSequence,invitationSequence;
        public bool handoversEnabled=true,continuityEnabled=true;
        public float relationshipRate=1;
        public List<CareSocialExperience> experiences=new List<CareSocialExperience>();
        public List<CarePrivateCircle> circles=new List<CarePrivateCircle>();
        public List<CareCircleInvitation> invitations=new List<CareCircleInvitation>();
        public List<CarePlaceKnowledge> places=new List<CarePlaceKnowledge>();
        public List<CareParticipation> participation=new List<CareParticipation>();
        public List<CareAdjustment> adjustment=new List<CareAdjustment>();
        public List<CareSurveyDataset> datasets=new List<CareSurveyDataset>();
    }
}
