using System;
using System.Collections.Generic;
using UnityEngine;

namespace CareHome
{
    public enum CareRole { Resident, Caregiver, Manager, Device, Family, Nurse, CareLead }
    public enum CareTier { A, B, C }
    public enum CareSupport { Independent, Prompt, AssistOne, AssistTwo }
    public enum FamilyStyle { Visitor, Caller, Helper, Reserved }
    public enum CareTaskState { Waiting, Travelling, Serving, Completed, Cancelled, AwaitingFeedback }

    [Serializable]
    public sealed class CareHomeTuning
    {
        public string version="part-one-1";
        public int tierA=8,tierB=10;
        public float roundDayA=120,roundDayB=90,roundDayC=60,roundNightA=240,roundNightB=180,roundNightC=120;
        public float familyVisitMinutes=45,callCooldownMinutes=1440,staffFatigueStop=90;
        public int modelRequestsPer4h=40,eventRequestReserve=12;
        public float environmentDeviationC=2,environmentSustainMinutes=10;
    }

    [Serializable]
    public sealed class CarePersonality
    {
        public string name, preference;
        public float expression, patience, expectation, social, independence;
        public CarePersonality(string n, string p, float e, float wait, float quality, float s, float independent)
        { name=n; preference=p; expression=e; patience=wait; expectation=quality; social=s; independence=independent; }
        // Prototype parameters, not psychological or clinical classifications.
        public static readonly CarePersonality[] Presets = {
            new CarePersonality("外向健谈", "喜欢聊天与集体活动", 1.2f, 55, 62, 1.6f, .6f),
            new CarePersonality("内向安静", "喜欢阅读和安静的环境", .75f, 75, 65, .7f, .8f),
            new CarePersonality("敏感多虑", "需要明确解释和确认", 1.35f, 35, 78, 1.1f, .4f),
            new CarePersonality("独立自主", "先自己尝试，帮助前请先询问", .6f, 80, 72, .8f, 1f),
            new CarePersonality("依赖熟人", "偏好熟悉的护工", 1.25f, 40, 73, 1.3f, .3f),
            new CarePersonality("讲究整洁", "关注清洁和物品摆放", 1.1f, 55, 82, .8f, .7f),
            new CarePersonality("注重规律", "希望服务准时，作息稳定", 1.05f, 35, 77, .9f, .7f),
            new CarePersonality("随和宽容", "接受等待和替代安排", .9f, 100, 52, 1f, .7f),
            new CarePersonality("要求细致", "希望照顾到具体偏好", 1.15f, 45, 88, 1f, .6f),
            new CarePersonality("兴趣活跃", "希望活动多样，喜欢娱乐室", 1.2f, 60, 67, 1.4f, .9f),
            new CarePersonality("怀旧重情", "喜欢谈往事和联系家属", 1.05f, 65, 66, 1.5f, .6f),
            new CarePersonality("克制客气", "需要帮助时也可能暂不表达", .55f, 110, 63, 1f, .85f)
        };
    }

    [Serializable]
    public sealed class CareAgent
    {
        public string id, name, roomId, bedId, v2SessionId, v2EscortSessionId, education, history;
        public CareRole role;
        public int age, personality, level, revision, taskId=-1, linkedResident=-1;
        public string linkedResidentId="";
        public bool usesWheelchair;
        public float bedtime=22,wakeHour=6,sleepMinutes,nightAwakenings,nextNoiseWake;
        public float noiseTolerance=60,phoneVolume=45;
        public List<CareRelation> relations=new List<CareRelation>();
        public FamilyStyle familyStyle;
        public float familyExpectation=70;
        public float stamina=70, mood=65, movieInterest=50, privacyNeed=50, communicationInitiative=50;
        public float travelledDistance,movingMinutes;
        public float careSkill=55, communicationSkill=55, familyAvailability=50, familyAdvocacy=50;
        public bool singleRoomRequired, acceptsShared=true;
        public bool familyConcernOpen;
        public bool followupSentForContact;
        public float familyConcernAt=-1;
        public int familyConcernTaskId=-1;
        public int workZone,workFocus;
        public bool recruited, nightShift, pendingDecision, pendingIdle, sleeping;
        public int pendingShift=-1;
        public float pendingShiftAt=-1;
        public float hunger, tiredness, hygiene, loneliness, worry, discomfort, satisfaction=78, fatigue;
        public float nextDecision, nextFamilyCall, actionUntil, lastDecision=-1000;
        public float decisionStarted, decisionStartedReal, lastAI=-1000, lastAIRequest=-1000;
        public string aiAction="", aiReason="", aiSignature="", aiTaskKind="";
        public string activity="准备中", plan="观察当前状态", speech="", lastSource="尚未决策", lastReason="";
        public string decisionTrigger="状态变化或计划到期";
        public string decisionCandidates="";
        public List<string> memories=new List<string>();
        public float[] trust=new float[9];
        public float[] friendship=new float[24];
        public CareTier careTier;
        public CareAbilities abilities=new CareAbilities();
        public CareCommunicationProfile communicationProfile;
        public int informationSequence;
        public List<CarePersonalFact> personalFacts=new List<CarePersonalFact>();
        public List<CarePersonalFactReceipt> personalFactReceipts=new List<CarePersonalFactReceipt>();
        public List<CareNeedAssessment> needAssessments=new List<CareNeedAssessment>();
        public List<CareSelfPerception> selfPerceptions=new List<CareSelfPerception>();
        public List<CarePrivateExpression> privateExpressions=new List<CarePrivateExpression>();
        public List<CareInformationReceipt> informationReceipts=new List<CareInformationReceipt>();
        public CareSupport mealSupport, hygieneSupport, mobilitySupport;
        public bool hygieneAdvicePending;
        public CareSupport hygieneAdvice;
        public string hygieneAdviceBy="";
        public float hygieneAdviceAt=-1;
        public float nextRound, lastRound=-1000, nextVisit, nextVisitPrompt, visitUntil=-1, lastCall=-1000, lastRating=-1000, nextCallOpportunity;
        public float v2VisitTogether,v2LastContact=-1;
        public bool visiting, visitObserved;
        public int observedServiceId=-1;
        public float observedRating=-1;
        public bool clinicalQualified;
        public CareWish wish;
        public int meetingId=-1,lifeRevision;
        public float nextInvitation;
        public Vector2 position;
        [NonSerialized] public Transform body;
        [NonSerialized] public SpriteRenderer renderer;
        [NonSerialized] public BattleCity.CharacterLook look;
        [NonSerialized] public Sprite[] artFrames;
        [NonSerialized] public int facingRow;
        [NonSerialized] public Queue<Vector2> route=new Queue<Vector2>();
        [NonSerialized] public Vector2 destination;
        [NonSerialized] public string arrivalAction;
        [NonSerialized] public float actionMinutes;
        public CarePersonality Personality => CarePersonality.Presets[Mathf.Clamp(personality,0,11)];
        public void Remember(string text)
        { memories.Add(text); if(memories.Count>12)memories.RemoveAt(0); }
    }

    [Serializable]
    public sealed class CareAbilities
    {
        public int selfCare=75,mobility=75,understanding=80,memory=75,hearing=80,vision=80,speechClarity=80;
    }

    [Serializable]
    public sealed class CareDevice
    {
        public string residentId="",bedId="";
        public string id, kind, roomId, state="online", lastSignal="none";
        public int resident=-1, episode;
        public bool offlineReported;
        public float nextSample, offlineUntil=-1, lastEvent=-1000, absenceSince=-1, deviationSince=-1;
        public int lastOfflineDay=-1, lastFalseDay=-1;
        public bool episodeReported;
    }

    [Serializable]
    public sealed class CareSignal
    {
        public string residentId="";
        public int id,resident=-1,taskId=-1,reminders;
        public string deviceId,kind,state="observed";
        public string outcome="未核实",verifiedBy="";
        public float detected,acknowledged=-1,verified=-1,nextReminder;
    }

    [Serializable]
    public sealed class CareTask
    {
        public string conversationId="";
        public string commitmentId="";
        public bool resumeServicePhase;
        public string residentId="",preferredCaregiverId="";
        public int id, resident, difficulty, caregiver=-1;
        public string executorId="", partnerId="", source="resident";
        public int requiredStaff=1, signalId=-1;
        public string kind, title;
        public CareTaskState state;
        public float created, claimed=-1, arrived=-1, completed=-1, remaining, duration, score;
        public float firstCreated=-1;
        public int missedContacts;
        public string workflowPhase="";
        public float workflowPhaseRemaining,workflowDirectDuration,workflowClosingDuration;
        public bool alerted;
        public int preferredCaregiver=-1;
        public float preferenceUntil;
        public bool preferenceReleased,coordinationRequested,alternativeOffered;
        public bool managerReviewRequested,staffCoordinationCompleted;
        public string outcome="",feedback="";
        public float feedbackAt=-1;
        public int attempts;
        public Vector2 target;
    }

    [Serializable]
    public sealed class CareDecisionRecord
    {
        public string runId, time, agentId, name, role, trigger, source, action, context, reason, speech, result, candidates;
        public float minute;
        public int taskId=-1;
    }

    public sealed class CareOption
    {
        public string id, description;
        public float score;
        public int task=-1;
        public CareOption(string key,string text,float weight,int taskId=-1)
        { id=key;description=text;score=weight;task=taskId; }
    }

    [Serializable]
    public sealed class CareChoice
    {
        public string optionId, reason, speech, wishId;
    }

    [Serializable]
    public sealed class CareWish
    {
        public string kind,title,source,reason,outcome="尚未完成",state="进行中";
        public float created,expires,completed=-1;
    }
    [Serializable]
    public sealed class CareMeeting
    {
        public string fromId="",toId="";
        public int id,from,to;
        public string state="等待答复",outcome="";
        public float created,expires,togetherSince=-1;
        public bool Active=>state=="等待答复"||state=="赴约中"||state=="交谈中";
    }
    [Serializable]
    public sealed class CareLifeEvent
    {
        public string residentId="";
        public List<string> participantIds=new List<string>();
        public int id,resident=-1;
        public string kind,title,description,state="进行中",outcome="等待角色响应";
        public float created,expires;
        public List<int> participants=new List<int>();
    }

    [Serializable]
    public sealed class CareSnapshot
    {
        public int schemaVersion=3;
        public string runId, scenario, note;
        public int seed;
        public float minute;
        public List<CareAgent> agents;
        public List<CareTask> tasks;
        public List<CareMeeting> meetings;
        public List<CareLifeEvent> lifeEvents;
        public List<CareDevice> devices;
        public List<CareSignal> signals;
        public bool lifeEventsEnabled;
        public float roundScale;
        public int interventions;
        public int loungeCapacity,bathCapacity;
        public float reputation;
        public List<CareRoomPlacement> roomPlacements;
        public List<CareShift> weekShifts;
        public List<CareWeekActivity> weekActivities;
        public List<CareSocialGroup> socialGroups;
        public List<CarePhone> phones;
        public List<CareMessage> messages;
        public List<CareContact> contacts;
        public List<CareComplaint> complaints;
        public bool housingOperations;
        public bool autoAssignNewHousingApplications;
        public int housingPolicyVersion;
        public float nextHousingApplicationAt;
        public List<HousingRule> housingRules;
        public List<HousingApplication> housingApplications;
        public List<CareOccupancyRecord> occupancyRecords;
        public List<CareWorkInterval> workIntervals;
        public List<CareNeedEpisode> needEpisodes;
        public List<CareConversation> conversations;
        public List<CareCommitment> commitments;
        public List<CareHandover> handovers;
        public List<CareConcurrentTalk> briefTalks;
        public CareFoundationState foundation;
    }

    [Serializable]
    public sealed class CareMetrics
    {
        public string runId, scenario, time;
        public bool observationWindowComplete;
        public int seed, completed, waiting, overdue, llmDecisions, localDecisions, planDecisions, requests, tokens;
        public float meanWait, meanSatisfaction, busyRatio;
        public int wishesCompleted,meetingsCompleted,lifeEventsResolved;
        public int roundsCompleted,visitsCompleted,signalsObserved,signalsVerified;
        public int awaitingFeedback,unresolvedServices,interventions;
        public int handoverReviews,suspectedFalseSignals;
        public int loungeCapacity,bathCapacity;
        public float roundScale;
        public float meanHunger,meanHygiene,meanLoneliness;
        public float reputation;
        public int activitiesCompleted,complaintsOpen,complaintsClosed,publicReviews,phoneCalls,groupMembers;
        public int needsOpen,needsRelieved,needsUnreported,needsAwaitingRecheck;
        public float unmetNeedMinutes;
    }
}
