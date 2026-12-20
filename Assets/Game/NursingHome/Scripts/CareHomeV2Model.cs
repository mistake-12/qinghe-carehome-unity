using System;
using System.Collections.Generic;

namespace CareHome
{
    [Serializable] public sealed class CareShift
    {
        public string staffId,zone;
        public int day,start,end;
        public bool published=true;
    }
    [Serializable] public sealed class CareRoomPlacement
    {
        public string residentId,roomId,bedId,reason;
        public float nurse,dining,cinema,stage,quiet;
        public List<CareFacilityDistance> facilities=new List<CareFacilityDistance>();
    }
    [Serializable] public sealed class HousingRule
    {
        public string id,attribute="Stamina",target="Cinema";
        public int threshold=70,weight=3;
        public bool atLeast=true,near=true,enabled=true;
    }
    [Serializable] public sealed class HousingApplication
    {
        public int personalInformationVersion;
        public CareAbilities abilities;
        public CareCommunicationProfile communicationProfile;
        public List<CarePersonalFact> personalFacts=new List<CarePersonalFact>();
        public bool usesWheelchair;
        public float bedtime=22,wakeHour=6,noiseTolerance=60,phoneVolume=45;
        public string id,residentId,name,familyName,state="待分房",bedId="",reason="";
        public int age,personality;
        public CareTier careTier;
        public CareSupport mobilitySupport,mealSupport,hygieneSupport;
        public float stamina=70,mood=65,movieInterest=50,privacyNeed=50,communicationInitiative=50;
        public bool singleRoomRequired,acceptsShared=true;
        public float created,arrivalAt=-1;
        public int assignmentPolicyVersion;
        public bool manualAssignment;
        public string assignmentReason="";
        public float assignmentScore;
        public List<HousingCostItem> assignmentCosts=new List<HousingCostItem>();
        public List<string> staffIds=new List<string>();
    }
    [Serializable] public sealed class CareOccupancyRecord
    {
        public string residentId,roomId,bedId,source,reason;
        public int policyVersion;
        public float from,to=-1;
    }
    [Serializable] public sealed class CareWorkInterval
    {
        public int taskId;
        public string staffId,residentId,phase,source;
        public float from,to=-1,routeDistance;
    }
    [Serializable] public sealed class CareNeedEpisode
    {
        public float censoredAt=-1;
        public int id;
        public string residentId,kind,origin,firstContactWith="",reliefSource="",feedback="";
        public float emerged,exitThreshold=45,firstContact=-1,firstReported=-1,firstService=-1,lastService=-1,relieved=-1,confirmed=-1;
        public int serviceAttempts;
        public bool awaitingResolution;
        public List<int> taskIds=new List<int>();
    }
    [Serializable] public sealed class HousingBedOption
    {
        public string bedId,roomId,reason;
        public float score,nurse,dining,cinema,stage,quiet;
        public bool eligible;
        public List<HousingCostItem> costs=new List<HousingCostItem>();
        public string warning="";
        public List<CareFacilityDistance> facilities=new List<CareFacilityDistance>();
    }
    [Serializable] public sealed class HousingCostItem
    {
        public string ruleId,label;
        public float cost,distance;
        public bool reachable=true;
    }
    [Serializable] public sealed class HousingBatchChoice
    {
        public string applicationId,bedId;
        public float cost;
        public List<HousingCostItem> costs=new List<HousingCostItem>();
    }
    [Serializable] public sealed class HousingBatchPlan
    {
        public float estimatedTravelPersonMinutes,worstProjectedContactGap,opportunityCeiling;
        public bool opportunityConstrained;
        public int searchedNodes;public bool pairAware,searchComplete=true;
        public int policyVersion,waiting;
        public string signature;
        public float totalCost;
        public List<HousingBatchChoice> choices=new List<HousingBatchChoice>();
    }
    [Serializable] public sealed class CareFacilityDistance
    {
        public string roomId,title;
        public float distance;
    }
    [Serializable] public sealed class CareWeekActivity
    {
        public string id,title,kind,roomId,state="已发布",hostId="",groupId="";
        public int week,day,start,duration,capacity=8,requiredStaff=1;
        public float actualStart=-1;
        public List<string> booked=new List<string>(),attended=new List<string>(),completed=new List<string>(),missed=new List<string>();
        public List<CareArrival> arrivals=new List<CareArrival>();
    }
    [Serializable] public sealed class CareArrival
    {
        public string residentId;
        public float minute;
    }
    [Serializable] public sealed class CareSocialGroup
    {
        public string id,title,interest;
        public int limit=5;
        public List<string> members=new List<string>();
    }
    [Serializable] public sealed class CarePhone
    {
        public string residentId;
        public bool owned,online=true;
        public float battery=100,skill=50,nextUse;
        public int calls,messages;
    }
    [Serializable] public sealed class CareMessage
    {
        public string id,fromId,toId,state="已发送",topic;
        public float sent,read=-1,replied=-1;
    }
    [Serializable] public sealed class CareContact
    {
        public string id,residentId,familyId,kind,state="进行中";
        public float start,end;
        public bool observed;
    }
    [Serializable] public sealed class CareEscort
    {
        public string sessionId,residentId,state="接人中";
        public List<string> staffIds=new List<string>();
        public float started;
        public string returnAction="安静休息";
        public float returnDuration=40;
    }
    [Serializable] public sealed class CareComplaint
    {
        public string id,familyId,residentId,state="待受理",source="直接接触",detail="",outcome="";
        public int taskId=-1;
        public float opened,responded=-1,workUntil=-1,remediated=-1,closed=-1;
        public bool publicReview;
    }
}
