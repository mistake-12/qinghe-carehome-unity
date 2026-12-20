using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        const float SelfFeelingThreshold=40,NoticeableFeelingThreshold=58;
        const float InformationAbilityThreshold=55,InformationReadingMinimum=35,InformationCorrectedVisionMinimum=40,InformationStaffSupportSkill=60,
            InformationGestureSkill=55,InformationMemoryThreshold=40,InformationRecipientSenseMinimum=40,InformationPreferenceBonus=12,InformationFamiliarMultiplier=1.15f,InformationExtraResponseMinutes=2;
        public bool PersonalInformationEnabled=>runControls!=null&&runControls.personalInformationEnabled;
        public bool ConfigurePersonalInformation(bool enabled,out string message)
        {
            if(!enabled&&(conversations.Any(ConversationOpen)||commitments.Any(CommitmentOpen))){message="本局已经开始交流或已有责任事项；请另开新局切换个人信息机制";return false;}
            if(RunInputsFrozen){message="本局初始输入已冻结；个人信息机制请在新局设置";return false;}
            runControls.personalInformationEnabled=enabled;if(!enabled){runControls.communicationModelEnabled=false;runControls.commitmentsEnabled=false;}message=enabled?"个人资料与独立信息视角已启用":"使用第0步兼容信息模式";return true;
        }
        void InitializePersonalInformation()
        {foreach(var resident in residents)InitializeResidentInformation(resident,false);}
        void InitializeResidentInformation(CareAgent resident,bool migrated)
        {
            resident.communicationProfile=new CareCommunicationProfile{assessedAt=migrated?-1:minute,sourceKind=migrated?"legacy_unknown":"synthetic_preset",sourceId=resident.id,
                note=migrated?"旧档补齐；辅助工具及偏好渠道未经确认":"合成个人档案；未假定已配备助听器或眼镜，能力仍读取原有字段"};
            resident.personalFacts=new List<CarePersonalFact>();resident.selfPerceptions=new List<CareSelfPerception>();
            resident.privateExpressions=new List<CarePrivateExpression>();
            if(!migrated)
            {
                int number=0;foreach(char c in resident.id)number=unchecked(number*31+c);
                resident.personalFacts.Add(new CarePersonalFact{id=resident.id+":activity",key="activity",value=new[]{"Cinema","Quiet","Music","Social"}[Seeded(number,281,4)],
                    sourceKind="synthetic_preset",sourceId=resident.id,obtainedAt=minute,knownByIds=new List<string>{resident.id}});
                resident.personalFacts.Add(new CarePersonalFact{id=resident.id+":background",key="background",value=resident.history??"",sourceKind="synthetic_background",sourceId=resident.id,
                    obtainedAt=minute,knownByIds=new List<string>{resident.id}});
            }
            RefreshSelfPerceptions(resident);
        }
        void MigrateLegacyPersonalInformation()
        {
            foreach(var person in agents.Concat(departedAgents))
            {
                person.needAssessments=new List<CareNeedAssessment>();person.informationReceipts=new List<CareInformationReceipt>();person.personalFactReceipts=new List<CarePersonalFactReceipt>();person.informationSequence=0;
                if(person.role==CareRole.Resident)InitializeResidentInformation(person,true);
                else {person.personalFacts=new List<CarePersonalFact>();person.selfPerceptions=new List<CareSelfPerception>();person.privateExpressions=new List<CarePrivateExpression>();}
            }
        }
        void RefreshSelfPerceptions(CareAgent resident)
        {
            foreach(string kind in TrackedNeeds)
            {
                float value=RemainingNeed(resident,kind);
                var feeling=resident.selfPerceptions.FirstOrDefault(x=>x.kind==kind);
                if(feeling==null){feeling=new CareSelfPerception{kind=kind};resident.selfPerceptions.Add(feeling);}
                feeling.feeling=value>=NoticeableFeelingThreshold?"明显感到不适或需要帮助":value>=SelfFeelingThreshold?"有些感觉，是否求助仍由本人决定":"目前没有明显不适感";
                feeling.updatedAt=minute;
            }
        }
        public static string NeedViewStateName(CareNeedViewState state)=>state==CareNeedViewState.NoCurrentNeed?"记录为当前无此需要":state==CareNeedViewState.Unmet?"记录为仍需帮助":state==CareNeedViewState.Met?"记录为已满足":"不清楚";
        public static string CommunicationChannelName(CareCommunicationChannel channel)=>channel==CareCommunicationChannel.Written?"文字/大字":channel==CareCommunicationChannel.Gesture?"手势/是非确认":channel==CareCommunicationChannel.Phone?"电话":"面对面";
        public CareNeedAssessment KnownNeed(CareAgent observer,CareAgent resident,string kind)
        {
            var known=observer?.needAssessments?.LastOrDefault(x=>x.residentId==resident?.id&&x.kind==kind);
            return known==null?new CareNeedAssessment{residentId=resident?.id,kind=kind,state=CareNeedViewState.Unknown,sourceKind="no_information",sourceId="",cue="尚未获得相关表达或反馈",observedAt=-1}:JsonUtility.FromJson<CareNeedAssessment>(JsonUtility.ToJson(known));
        }
        void SetKnownNeed(CareAgent observer,CareAgent resident,string kind,CareNeedViewState state,string source,string sourceId,string cue,int task=-1)
        {
            if(!PersonalInformationEnabled||observer==null||resident==null||!TrackedNeeds.Contains(kind))return;
            var previous=observer.needAssessments.FirstOrDefault(x=>x.residentId==resident.id&&x.kind==kind);
            if(previous!=null)observer.needAssessments.Remove(previous);
            observer.needAssessments.Add(new CareNeedAssessment{residentId=resident.id,kind=kind,state=state,sourceKind=source,sourceId=sourceId,cue=cue,taskId=task,observedAt=minute});
        }
        void RecordUncertainContact(CareAgent resident,CareAgent observer,string sourceId)
        {
            foreach(string kind in TrackedNeeds)
                if(!observer.needAssessments.Any(x=>x.residentId==resident.id&&x.kind==kind))
                    SetKnownNeed(observer,resident,kind,CareNeedViewState.Unknown,"direct_contact",sourceId,"已接触，未收到对此项的明确说明；沉默不代表没有需要");
        }
        public List<CarePersonalFact> VisiblePersonalFacts(CareAgent observer,CareAgent resident)
        {
            if(resident==null||observer==null)return new List<CarePersonalFact>();
            if(observer==resident)return resident.personalFacts.Select(x=>JsonUtility.FromJson<CarePersonalFact>(JsonUtility.ToJson(x))).ToList();
            return observer.personalFactReceipts.Where(x=>x.residentId==resident.id).Select(x=>new CarePersonalFact{id=x.factId,key=x.key,value=x.value,sourceKind=x.sourceKind+" (original: "+x.originalSourceKind+")",sourceId=x.sourceId,obtainedAt=x.obtainedAt,knownByIds=new List<string>{observer.id}}).ToList();
        }
        bool SharePersonalFact(CareAgent resident,CareAgent recipient,string factId)
        {
            if(!PersonalInformationEnabled||!ActualContact(resident,recipient))return false;
            var fact=resident.personalFacts.FirstOrDefault(x=>x.id==factId);if(fact==null)return false;
            if(!fact.knownByIds.Contains(recipient.id))fact.knownByIds.Add(recipient.id);
            recipient.personalFactReceipts.RemoveAll(x=>x.residentId==resident.id&&x.factId==fact.id);
            recipient.personalFactReceipts.Add(new CarePersonalFactReceipt{residentId=resident.id,factId=fact.id,key=fact.key,value=fact.value,sourceKind="simulated_resident_statement",originalSourceKind=fact.sourceKind,
                sourceId=recipient.informationReceipts.LastOrDefault(x=>x.residentId==resident.id)?.expressionId??"direct_contact",obtainedAt=minute});return true;
        }
        float PersonalActivityPreference(CareAgent resident,string kind)
        {return PersonalInformationEnabled&&resident.personalFacts.Any(x=>x.key=="activity"&&x.value==kind)?InformationPreferenceBonus:0;}
        float PersonalChannelPreference(CareAgent resident,CareCommunicationChannel channel)
        {return PersonalInformationEnabled&&resident.communicationProfile.preferredChannel==channel?InformationPreferenceBonus:0;}
        public bool UpdatePersonalActivityPreference(string residentId,string activityKind,out string message)
        {
            var resident=residents.FirstOrDefault(x=>x.id==residentId);
            if(resident==null||!new[]{"Cinema","Quiet","Music","Social"}.Contains(activityKind)){message="个人活动偏好无效";return false;}
            string id=resident.id+":activity";resident.personalFacts.RemoveAll(x=>x.id==id);
            resident.personalFacts.Add(new CarePersonalFact{id=id,key="activity",value=activityKind,sourceKind="player_configuration",sourceId="PLAYER",obtainedAt=minute,knownByIds=new List<string>{resident.id}});
            Intervention("个人偏好资料",resident.name+"的活动偏好设为"+activityKind+"；他人原有接收记录不会自动更新");InvalidateAllDecisions();message="已记录偏好及来源";return true;
        }
        string PersonalProfilesHash()
        {
            return ProvenanceHash(string.Join("\n",agents.Where(x=>x.role==CareRole.Resident).OrderBy(x=>x.id,StringComparer.Ordinal).Select(x=>x.id+"|"+JsonUtility.ToJson(x.communicationProfile)+"|"+
                string.Join(";",x.personalFacts.Select(f=>f.id+"="+f.key+":"+f.value+":"+f.sourceKind+":"+f.sourceId)))));
        }
        void PrepareApplicationInformation(HousingApplication application,int index)
        {
            if(!PersonalInformationEnabled)return;
            application.personalInformationVersion=1;
            application.abilities=new CareAbilities{selfCare=50+Seeded(index,211,41),mobility=Mathf.RoundToInt(application.stamina),understanding=55+Seeded(index,212,41),
                memory=45+Seeded(index,213,45),hearing=45+Seeded(index,214,50),vision=45+Seeded(index,215,50),speechClarity=45+Seeded(index,216,50)};
            var draft=new CareAgent{id=application.residentId,history="入住资料中的个人生活背景待本人补充"};InitializeResidentInformation(draft,false);
            application.communicationProfile=draft.communicationProfile;application.personalFacts=draft.personalFacts;
        }
        static bool ValidInformationProfile(CareCommunicationProfile value)
        {return value!=null&&value.schemaVersion==1&&Enum.IsDefined(typeof(CareCommunicationChannel),value.preferredChannel)&&Finite(value.assessedAt)&&value.assessedAt>=-1&&!string.IsNullOrEmpty(value.sourceKind);}
        static bool ValidInformationAbilities(CareAbilities value)
        {return value!=null&&new[]{value.selfCare,value.mobility,value.understanding,value.memory,value.hearing,value.vision,value.speechClarity}.All(x=>x>=0&&x<=100);}
        static bool ValidInformationFacts(List<CarePersonalFact> values,HashSet<string> known)
        {return values!=null&&values.All(x=>x!=null&&!string.IsNullOrEmpty(x.id)&&!string.IsNullOrEmpty(x.key)&&x.value!=null&&!string.IsNullOrEmpty(x.sourceKind)&&Finite(x.obtainedAt)&&x.obtainedAt>=-1&&x.knownByIds!=null&&x.knownByIds.Distinct().Count()==x.knownByIds.Count&&x.knownByIds.All(known.Contains))&&values.Select(x=>x.id).Distinct().Count()==values.Count;}
        static bool ValidPersonalInformation(CareSaveGame save)
        {
            var people=save.snapshot.agents.Concat(save.departed).ToList();var known=new HashSet<string>(people.Select(x=>x.id).Concat(save.snapshot.housingApplications.Select(x=>x.residentId)));
            foreach(var person in people)
            {
                if(person.role==CareRole.Resident&&(!ValidInformationProfile(person.communicationProfile)||!ValidInformationAbilities(person.abilities)))return false;
                if(!ValidInformationFacts(person.personalFacts,known)||person.personalFactReceipts==null||person.needAssessments==null||person.informationReceipts==null||person.privateExpressions==null||person.selfPerceptions==null||person.informationSequence<0)return false;
                if(person.personalFactReceipts.Any(x=>x==null||!known.Contains(x.residentId)||string.IsNullOrEmpty(x.factId)||string.IsNullOrEmpty(x.key)||x.value==null||string.IsNullOrEmpty(x.sourceKind)||!Finite(x.obtainedAt)||x.obtainedAt<0)||person.personalFactReceipts.Select(x=>x.residentId+":"+x.factId).Distinct().Count()!=person.personalFactReceipts.Count)return false;
                if(person.needAssessments.Any(x=>x==null||!known.Contains(x.residentId)||!TrackedNeeds.Contains(x.kind)||!Enum.IsDefined(typeof(CareNeedViewState),x.state)||!Finite(x.observedAt)||x.observedAt<0||string.IsNullOrEmpty(x.sourceKind)||string.IsNullOrEmpty(x.sourceId)||x.cue==null))return false;
                if(person.needAssessments.Select(x=>x.residentId+":"+x.kind).Distinct().Count()!=person.needAssessments.Count)return false;
                if(person.informationReceipts.Any(x=>x==null||!known.Contains(x.residentId)||x.perceivedKind==null||x.understood&&!TrackedNeeds.Contains(x.perceivedKind)||!x.understood&&(x.perceivedKind!=""||x.perceivedState!=CareNeedViewState.Unknown)||!Enum.IsDefined(typeof(CareNeedViewState),x.perceivedState)||x.text==null||string.IsNullOrEmpty(x.sourceKind)||string.IsNullOrEmpty(x.expressionId)||!Finite(x.receivedAt)||x.receivedAt<0||!Enum.IsDefined(typeof(CareCommunicationChannel),x.channel)))return false;
                if(person.privateExpressions.Any(x=>x==null||!known.Contains(x.recipientId)||!TrackedNeeds.Contains(x.intendedKind)||x.intendedText==null||!Finite(x.expressedAt)||string.IsNullOrEmpty(x.id)||!Enum.IsDefined(typeof(CareCommunicationChannel),x.channel)||!Enum.IsDefined(typeof(CareNeedViewState),x.declaredState)))return false;
                if(person.privateExpressions.Select(x=>x.id).Distinct().Count()!=person.privateExpressions.Count||person.privateExpressions.Any(x=>!x.id.StartsWith(person.id+":I",StringComparison.Ordinal)||!int.TryParse(x.id.Substring((person.id+":I").Length),out int number)||number<1||number>person.informationSequence))return false;
                if(person.selfPerceptions.Any(x=>x==null||!TrackedNeeds.Contains(x.kind)||x.feeling==null||!Finite(x.updatedAt))||person.selfPerceptions.Select(x=>x.kind).Distinct().Count()!=person.selfPerceptions.Count)return false;
            }
            foreach(var app in save.snapshot.housingApplications)
                if(app.personalInformationVersion<0||app.personalInformationVersion>1||app.personalInformationVersion==1&&(!ValidInformationProfile(app.communicationProfile)||!ValidInformationAbilities(app.abilities)||!ValidInformationFacts(app.personalFacts,known)))return false;
            return true;
        }
        public bool UpdateCommunicationProfile(string residentId,CareCommunicationProfile value,out string message)
        {
            var resident=residents.FirstOrDefault(x=>x.id==residentId);
            if(resident==null||value==null||value.schemaVersion!=1||!Enum.IsDefined(typeof(CareCommunicationChannel),value.preferredChannel))
            {message="个人档案无效";return false;}
            var copy=JsonUtility.FromJson<CareCommunicationProfile>(JsonUtility.ToJson(value));copy.assessedAt=minute;copy.sourceKind="player_configuration";copy.sourceId="PLAYER";
            resident.communicationProfile=copy;Intervention("沟通支持档案",resident.name+"的支持配置已修改；没有改变护理等级、移动支持或原有能力值");
            InvalidateAllDecisions();message="已记录配置来源与时间；不是临床评估";return true;
        }
        public bool RecordObserverInterpretation(string observerId,string residentId,string kind,CareNeedViewState state,string cue,out string message)
        {
            var observer=agents.FirstOrDefault(x=>x.id==observerId);var resident=residents.FirstOrDefault(x=>x.id==residentId);
            if(!PersonalInformationEnabled||observer==null||resident==null||observer==resident||observer.role==CareRole.Device||!ActualContact(resident,observer)||!TrackedNeeds.Contains(kind)||!Enum.IsDefined(typeof(CareNeedViewState),state)||string.IsNullOrWhiteSpace(cue))
            {message="需要实际接触、具体线索和合法观察者，未写入判断";return false;}
            SetKnownNeed(observer,resident,kind,state,"observer_interpretation","PLAYER",cue);
            Intervention("录入观察者判断",observer.name+"对"+resident.name+"的"+kind+"记录为"+NeedViewStateName(state)+"；观察判断不改变本人真实状态");
            message="已记录观察者判断及来源，允许与内部状态不同";return true;
        }
        bool CanReceivePersonalExpression(CareAgent resident,CareAgent recipient,CareCommunicationChannel channel,bool supported)
        {
            var ability=resident.abilities;var profile=resident.communicationProfile;
            bool understanding=ability.understanding>=InformationAbilityThreshold||supported&&profile.shortSentences&&recipient.communicationSkill>=InformationStaffSupportSkill;
            if(supported&&ability.memory<InformationMemoryThreshold&&!profile.extraResponseTime)understanding=false;
            bool hearing=ability.hearing>=InformationAbilityThreshold||supported&&profile.hearingAidAvailable;
            bool speech=ability.speechClarity>=InformationAbilityThreshold;
            if(channel==CareCommunicationChannel.Written)return understanding&&(ability.vision>=InformationAbilityThreshold||profile.largePrint&&ability.vision>=InformationReadingMinimum||profile.glassesAvailable&&ability.vision>=InformationCorrectedVisionMinimum)&&recipient.abilities.vision>=InformationRecipientSenseMinimum;
            if(channel==CareCommunicationChannel.Gesture)return understanding&&supported&&profile.yesNoSupport&&recipient.communicationSkill>=InformationGestureSkill&&ability.vision>=InformationReadingMinimum;
            return understanding&&hearing&&speech&&recipient.abilities.hearing>=InformationRecipientSenseMinimum;
        }
        // Only this sender-side method reads the private need ranking. Receiver code consumes receipts.
        CarePrivateExpression MakeResidentExpression(CareAgent resident,CareAgent recipient,bool supported)
        {
            RefreshSelfPerceptions(resident);
            string kind=TrackedNeeds.OrderByDescending(x=>RemainingNeed(resident,x)).First();
            float level=RemainingNeed(resident,kind);
            var channel=supported?resident.communicationProfile.preferredChannel:CareCommunicationChannel.FaceToFace;
            if(channel==CareCommunicationChannel.Phone)channel=CareCommunicationChannel.FaceToFace; // A bedside check does not pretend to be a phone call.
            if(supported&&channel==CareCommunicationChannel.FaceToFace&&resident.abilities.speechClarity<InformationAbilityThreshold&&resident.communicationProfile.yesNoSupport)channel=CareCommunicationChannel.Gesture;
            return new CarePrivateExpression{id=resident.id+":I"+(++resident.informationSequence),recipientId=recipient.id,intendedKind=kind,
                declaredState=level<SelfFeelingThreshold?CareNeedViewState.NoCurrentNeed:level<NoticeableFeelingThreshold?CareNeedViewState.Unknown:CareNeedViewState.Unmet,
                intendedText=level<SelfFeelingThreshold?"我目前没有这方面的帮助需要："+kind:level<NoticeableFeelingThreshold?"这方面有些感觉，但还没确定要怎样帮助："+kind:"我想请人帮助："+kind,
                channel=channel,expressedAt=minute};
        }
        CareInformationReceipt ReceiveResidentExpression(CareAgent resident,CareAgent recipient,CarePrivateExpression expression,bool supported,string sourceOverride=null)
        {
            bool understood=CanReceivePersonalExpression(resident,recipient,expression.channel,supported);
            resident.privateExpressions.Add(expression);if(resident.privateExpressions.Count>64)resident.privateExpressions.RemoveAt(0);
            var receipt=new CareInformationReceipt{expressionId=expression.id,residentId=resident.id,channel=expression.channel,understood=understood,
                perceivedKind=understood?expression.intendedKind:"",perceivedState=understood?expression.declaredState:CareNeedViewState.Unknown,text=understood?expression.intendedText:"收到表达，但具体事项尚未理解",sourceKind=sourceOverride??(supported?"supported_contact":"direct_contact"),receivedAt=minute};
            recipient.informationReceipts.Add(receipt);if(recipient.informationReceipts.Count>128)recipient.informationReceipts.RemoveAt(0);
            if(understood)
            {
                SetKnownNeed(recipient,resident,receipt.perceivedKind,receipt.perceivedState,receipt.sourceKind,receipt.expressionId,receipt.text);
                var fact=resident.personalFacts.FirstOrDefault(x=>x.key=="activity");if(fact!=null)SharePersonalFact(resident,recipient,fact.id);
            }
            return receipt;
        }
        void ObservePersonalContact(CareAgent resident,CareAgent visitor,CareTask contact,bool supported)
        {
            if(!ActualContact(resident,visitor)){Event(visitor,"信息接触","尚未与本人实际接触，未获得新表达",contact.id);return;}
            RecordUncertainContact(resident,visitor,"T"+contact.id);
            if(resident.sleeping||resident.taskId>=0||tasks.Any(x=>x.residentId==resident.id&&x.state==CareTaskState.AwaitingFeedback))
            {Event(visitor,"信息接触","本人休息或已有公开处理事项，未推断新的需要",contact.id);return;}
            var expression=MakeResidentExpression(resident,visitor,supported);
            float familiarity=resident.communicationProfile.familiarPartnerPreferred&&caregivers.Contains(visitor)&&resident.trust[caregivers.IndexOf(visitor)]>=60?InformationFamiliarMultiplier:1;
            int chance=Mathf.RoundToInt(Mathf.Clamp((25+resident.Personality.expression*38)*(.7f+resident.communicationInitiative/333f)*familiarity,0,90)*resident.abilities.speechClarity/100f);
            if(!supported&&(Seeded(contact.id,301,100)>=chance||expression.declaredState!=CareNeedViewState.Unmet))
            {Event(visitor,"信息接触","未收到明确请求；各项未获知状态保持不清楚",contact.id);return;}
            var received=ReceiveResidentExpression(resident,visitor,expression,supported);
            if(!received.understood)
            {
                if(!supported&&!tasks.Any(x=>x.residentId==resident.id&&x.kind=="ClarifyNeed"&&x.state<=CareTaskState.Serving))
                {var clarification=AddScheduledTask(resident,"ClarifyNeed","提供沟通支持，核对含糊表达",2,4+(resident.communicationProfile.extraResponseTime?InformationExtraResponseMinutes:0));clarification.source="information_receipt:"+received.expressionId;}
                Event(visitor,"表达尚未理解",received.text+"；不根据隐藏需要建服务单",contact.id);return;
            }
            if(KnownNeed(visitor,resident,received.perceivedKind).state!=CareNeedViewState.Unmet)
            {Event(visitor,"收到本人说明",received.text+"；没有明确服务请求，未建单",contact.id);return;}
            var task=CreateTask(resident,received.perceivedKind);if(task==null)return;
            task.source=(supported?"supported_contact:":"round_contact:")+received.expressionId;
            Event(visitor,"收到明确请求",received.text+"；公开工单T"+task.id,task.id);
        }
        void PublishTaskInformation(CareAgent resident,CareTask task)
        {
            if(!PersonalInformationEnabled||!TrackedNeeds.Contains(task.kind))return;
            foreach(var observer in CareStaff().Concat(new[]{manager}).Where(x=>x!=null))
                SetKnownNeed(observer,resident,task.kind,CareNeedViewState.Unmet,"public_request","T"+task.id,"公开请求："+task.title,task.id);
        }
        void RecordPersonalFeedback(CareTask task,string response,bool recheck)
        {
            if(!PersonalInformationEnabled||!TrackedNeeds.Contains(task.kind))return;
            var resident=ResidentOf(task);
            foreach(var observer in new[]{Executor(task),Partner(task)}.Where(x=>x!=null).Distinct())
                SetKnownNeed(observer,resident,task.kind,response=="未回应"?CareNeedViewState.Unknown:recheck?CareNeedViewState.Unmet:CareNeedViewState.Met,
                    "resident_feedback","T"+task.id,response,task.id);
        }
        void RecordFamilyInformation(CareAgent resident,CareAgent family,bool remote)
        {
            if(!PersonalInformationEnabled||resident==null||family==null)return;
            if(remote)
            {if(family.lastCall!=minute&&!contacts.Any(x=>x.residentId==resident.id&&x.familyId==family.id&&x.state=="已完成"&&x.end<=minute&&minute-x.end<=1))return;}
            else if(!ActualContact(resident,family))return;
            RecordUncertainContact(resident,family,remote?"completed_call":"family_visit");
            var expression=MakeResidentExpression(resident,family,true);if(remote)expression.channel=CareCommunicationChannel.Phone;
            var receipt=ReceiveResidentExpression(resident,family,expression,true,remote?"completed_family_call":"family_visit");
            Event(family,"亲自接收的信息",receipt.text+"；其余事项不自动得知");
        }
        string PersonalInformationContext(CareAgent observer)
        {
            var text=new StringBuilder();text.AppendLine("信息视角：只使用本人感受、已获知资料、本人接收记录与公开工单；不清楚不等于没有需要。");
            if(observer.role==CareRole.Resident)
            {
                RefreshSelfPerceptions(observer);text.AppendLine("我的当前感受（主观描述，非临床量表）："+string.Join("；",observer.selfPerceptions.Select(x=>x.kind+"："+x.feeling)));
                text.AppendLine("我的沟通偏好："+CommunicationChannelName(observer.communicationProfile.preferredChannel)+"；资料来源："+observer.communicationProfile.sourceKind);
            }
            var relevant=new HashSet<string>(observer.needAssessments.OrderByDescending(x=>x.observedAt).Select(x=>x.residentId).Distinct().Take(3));
            var ownTask=Task(observer.taskId);if(ownTask!=null)relevant.Add(ownTask.residentId);
            foreach(var resident in residents.Where(x=>x==observer||relevant.Contains(x.id)).Take(4))
            {
                foreach(var fact in VisiblePersonalFacts(observer,resident).Take(2))text.AppendLine(resident.name+"的已获知资料："+fact.key+"="+fact.value+"；来源"+fact.sourceKind+"/"+fact.sourceId+"；取得时间"+fact.obtainedAt);
                foreach(var view in observer.needAssessments.Where(x=>x.residentId==resident.id).Take(5))text.AppendLine(resident.name+" "+view.kind+"："+NeedViewStateName(view.state)+"；依据"+view.cue+"；来源"+view.sourceKind+"/"+view.sourceId+"；观察时间"+view.observedAt);
            }
            foreach(var receipt in observer.informationReceipts.Skip(Math.Max(0,observer.informationReceipts.Count-3)))text.AppendLine("我收到："+receipt.residentId+" "+receipt.text+"；来源"+receipt.expressionId);
            return text.ToString();
        }
    }
}
