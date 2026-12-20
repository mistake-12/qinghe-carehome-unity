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
        const float ConversationTurnMinutes=1,ConversationInviteTimeout=120,ConversationIdleTimeout=30,ConversationResumeDelay=30,ConversationQuietMinutes=5,
            ConversationNoiseLimit=55,ConversationComplexUnderstanding=70;
        const int ConversationRepairLimit=3,ConversationSessionTurnLimit=12,ConversationTranscriptLimit=64,ConversationClosedLimit=256;
        public readonly List<CareConversation> conversations=new List<CareConversation>();
        int conversationSequence;
        readonly Dictionary<string,CareConversation> conversationActorIndex=new Dictionary<string,CareConversation>(StringComparer.Ordinal);
        readonly HashSet<string> conversationReservedIds=new HashSet<string>(StringComparer.Ordinal);
        bool conversationIndexDirty=true;
        static bool ConversationOpen(CareConversation c)=>c.state!=CareConversationState.Closed&&c.state!=CareConversationState.Paused;
        static bool ConversationPhysical(CareConversation c)=>ConversationOpen(c)&&c.state!=CareConversationState.Invited;
        static bool InConversation(CareConversation c,CareAgent a)=>a!=null&&(c.initiatorId==a.id||c.partnerId==a.id);
        void EnsureConversationIndex()
        {
            if(!conversationIndexDirty)return;conversationActorIndex.Clear();conversationReservedIds.Clear();
            foreach(var c in conversations.Where(ConversationPhysical))foreach(string id in new[]{c.initiatorId,c.partnerId}){conversationActorIndex[id]=c;conversationReservedIds.Add(id);}
            foreach(var c in conversations.Where(c=>c.state==CareConversationState.Invited))foreach(string id in new[]{c.initiatorId,c.partnerId})if(!conversationActorIndex.ContainsKey(id))conversationActorIndex[id]=c;
            conversationIndexDirty=false;
        }
        CareConversation ActorConversation(CareAgent a)
        {if(!CommunicationModelEnabled||a==null)return null;EnsureConversationIndex();return conversationActorIndex.TryGetValue(a.id,out var c)?c:null;}
        bool ConversationReserved(CareAgent a)
        {if(!CommunicationModelEnabled||a==null)return false;EnsureConversationIndex();return conversationReservedIds.Contains(a.id);}
        bool ConversationDecision(CareAgent a)=>ActorConversation(a)!=null;
        CareAgent ConversationOther(CareConversation c,CareAgent a)=>Person(c.initiatorId==a.id?c.partnerId:c.initiatorId);
        bool FreeForConversation(CareAgent a,bool allowWaiting=false)=>a!=null&&agents.Contains(a)&&a.role!=CareRole.Device&&a.role!=CareRole.Manager&&!a.sleeping&&(a.taskId<0||allowWaiting&&Task(a.taskId)?.state==CareTaskState.Waiting)&&a.meetingId<0&&
            !LifecycleReserved(a)&&!BaseV2Reserved(a)&&!HandoverReserved(a)&&string.IsNullOrEmpty(a.v2SessionId)&&a.route.Count==0&&a.actionUntil<=minute&&!ConversationReserved(a)&&
            !contacts.Any(x=>x.state=="进行中"&&(x.residentId==a.id||x.familyId==a.id))&&(!IsCareStaff(a)||StaffOnDuty(a));
        public static string ConversationStateName(CareConversationState s)=>s==CareConversationState.Invited?"等待回应":s==CareConversationState.Approaching?"正在接近":s==CareConversationState.Speaking?"等待表达":
            s==CareConversationState.Replying?"等待回应/追问":s==CareConversationState.Checking?"等待核对":s==CareConversationState.Negotiating?"商量怎样处理":s==CareConversationState.QuietTogether?"安静陪伴":s==CareConversationState.Paused?"已中断，事项保留":"已结束";
        public static string NeedConversationLabel(string kind)=>kind=="Meal"?"用餐帮助":kind=="Hygiene"?"清洁帮助":kind=="Social"?"陪伴交谈":kind=="Reassure"?"解释和安心":kind=="Comfort"?"改善舒适":"具体帮助";
        void ResetConversations(){conversations.Clear();conversationSequence=0;conversationIndexDirty=true;conversationActorIndex.Clear();conversationReservedIds.Clear();showConversationWindow=false;}
        public CareConversation BeginCareConversation(string residentId,string kind,string preferredPartnerId="")
        {
            var resident=residents.FirstOrDefault(x=>x.id==residentId);
            if(!CommunicationModelEnabled||resident==null||!TrackedNeeds.Contains(kind)||!FreeForConversation(resident)||ActorConversation(resident)!=null||
                tasks.Any(t=>t.residentId==resident.id&&t.state==CareTaskState.AwaitingFeedback))return null;
            var existing=conversations.LastOrDefault(c=>c.initiatorId==resident.id&&c.purpose==CareConversationPurpose.Request&&c.privateKind==kind&&c.state==CareConversationState.Paused);
            if(existing!=null&&minute<existing.resumeAt)return null;
            if(existing!=null&&Person(existing.partnerId)!=null&&StaffOnDuty(Person(existing.partnerId))&&(string.IsNullOrEmpty(preferredPartnerId)||existing.partnerId==preferredPartnerId))return ResumeCareConversation(existing.id,resident.id)?existing:null;
            var staff=CareStaff().Where(x=>StaffOnDuty(x)&&!LifecycleReserved(x)&&(string.IsNullOrEmpty(preferredPartnerId)||x.id==preferredPartnerId)).OrderBy(x=>x.id==preferredPartnerId?0:1)
                .ThenBy(x=>ActorConversation(x)!=null?1:0).ThenBy(x=>navigation.Distance(x.position,resident.position)).FirstOrDefault();
            if(existing!=null&&staff!=null)CloseConversation(existing,"原联系人不可用，另行发起联系；原交流未认定为护理完成",true);
            return staff==null?null:CreateConversation(resident,staff,CareConversationPurpose.Request,kind,false,-1,false,CareNeedViewState.Unmet);
        }
        CareConversation CreateConversation(CareAgent initiator,CareAgent partner,CareConversationPurpose purpose,string kind,bool supported,int sourceTask,bool together,CareNeedViewState declared)
        {
            if(!CommunicationModelEnabled||!FreeForConversation(initiator,purpose==CareConversationPurpose.CommitmentUpdate)||ActorConversation(initiator)!=null||partner==null||initiator==partner||
                purpose==CareConversationPurpose.Request&&!IsCareStaff(partner)||together&&(!FreeForConversation(partner)||ActorConversation(partner)!=null||!ActualContact(initiator,partner)))return null;
            var c=new CareConversation{id="C"+(++conversationSequence).ToString("D6"),initiatorId=initiator.id,partnerId=partner.id,purpose=purpose,privateKind=kind??"",privateDeclaredState=declared,
                sourceTaskId=sourceTask,supported=supported,created=minute,lastProgressAt=minute,location=initiator.position,roomId=map.rooms.FirstOrDefault(x=>x.bounds.Contains(initiator.position))?.id??"corridor",
                state=together?CareConversationState.Speaking:CareConversationState.Invited,channel=CareCommunicationChannel.FaceToFace,nextSpeakerId=together?initiator.id:partner.id,nextTurnAt=minute+ConversationTurnMinutes};
            if(purpose==CareConversationPurpose.SharePreference)c.sharedFactId=initiator.personalFacts.FirstOrDefault(x=>x.key=="activity")?.id??"";
            if(together){c.started=minute;PrepareConversationActors(c);RecordNeedContact(initiator,partner);}
            conversations.Add(c);conversationIndexDirty=true;WakeConversationActors(c);Event(initiator,"发起交流",c.id+" 请求与"+partner.name+"交流；还没有替对方宣告理解或处理");return c;
        }
        public CareConversation BeginSocialConversation(string residentId,string partnerId,CareConversationPurpose purpose)
        {
            var a=residents.FirstOrDefault(x=>x.id==residentId);var b=Person(partnerId);
            if(purpose==CareConversationPurpose.Request||purpose==CareConversationPurpose.CommitmentUpdate||a==null||b==null||!ActualContact(a,b))return null;
            return CreateConversation(a,b,purpose,"",false,-1,true,CareNeedViewState.Unknown);
        }
        void BeginContactConversation(CareAgent resident,CareAgent visitor,CareTask contact,bool supported)
        {
            if(!ActualContact(resident,visitor)||resident.sleeping||resident.taskId>=0||ActorConversation(resident)!=null||ActorConversation(visitor)!=null||
                tasks.Any(t=>t.residentId==resident.id&&t.state==CareTaskState.AwaitingFeedback))return;
            RecordUncertainContact(resident,visitor,"T"+contact.id);
            var statement=MakeResidentExpression(resident,visitor,supported);
            float familiar=resident.communicationProfile.familiarPartnerPreferred&&caregivers.Contains(visitor)&&resident.trust[caregivers.IndexOf(visitor)]>=60?InformationFamiliarMultiplier:1;
            int chance=Mathf.RoundToInt(Mathf.Clamp((25+resident.Personality.expression*38)*(.7f+resident.communicationInitiative/333f)*familiar,0,90)*resident.abilities.speechClarity/100f);
            if(!supported&&(statement.declaredState!=CareNeedViewState.Unmet||Seeded(contact.id,301,100)>=chance))return;
            CreateConversation(resident,visitor,CareConversationPurpose.Request,statement.intendedKind,supported,contact.id,true,statement.declaredState);
        }
        void PrepareConversationActors(CareConversation c)
        {
            foreach(var actor in new[]{Person(c.initiatorId),Person(c.partnerId)}.Where(x=>x!=null))
            {actor.actionUntil=0;actor.arrivalAction="";actor.activity="交流中 · "+c.id;InvalidateDecision(actor);}
        }
        void WakeConversationActors(CareConversation c)
        {
            foreach(var a in new[]{Person(c.initiatorId),Person(c.partnerId)}.Where(x=>x!=null))
            {
                InvalidateDecision(a);
                a.nextDecision=c.nextSpeakerId==a.id?Mathf.Max(minute+ConversationTurnMinutes,c.nextTurnAt):c.state==CareConversationState.Invited?minute+10:c.nextTurnAt+ConversationIdleTimeout;
                a.decisionTrigger="交流进展";
            }
        }
        void SetConversationTurn(CareConversation c,CareConversationState state,string actor)
        {
            c.state=state;c.nextSpeakerId=actor;c.lastProgressAt=minute;
            var speaker=Person(actor);c.nextTurnAt=minute+ConversationTurnMinutes+(speaker?.role==CareRole.Resident&&speaker.communicationProfile.extraResponseTime?InformationExtraResponseMinutes:0);
            WakeConversationActors(c);
        }
        void ReleaseConversationActors(CareConversation c,bool ownedReservation)
        {
            foreach(var a in new[]{Person(c.initiatorId),Person(c.partnerId)}.Where(x=>x!=null))
            {
                if(ConversationReserved(a)||a.taskId>=0||BaseV2Reserved(a)||LifecycleReserved(a)||!string.IsNullOrEmpty(a.v2SessionId))continue;
                if(!ownedReservation&&a.id==c.partnerId){if(a.route.Count==0&&a.actionUntil<=minute)a.nextDecision=Mathf.Min(a.nextDecision,minute+2);continue;}
                if(a.arrivalAction=="前往交流"){a.route.Clear();a.arrivalAction="";a.actionUntil=0;}
                if(a.taskId<0&&!BaseV2Reserved(a)&&!LifecycleReserved(a)){a.activity="交流暂告一段落";a.actionUntil=0;}
                InvalidateDecision(a);a.nextDecision=minute+2;
            }
        }
        void PauseConversation(CareConversation c,string reason)
        {
            bool ownedReservation=ConversationPhysical(c);
            c.state=CareConversationState.Paused;c.pauseReason=reason;c.nextSpeakerId="";c.resumeAt=minute+ConversationResumeDelay;c.lastProgressAt=minute;
            conversationIndexDirty=true;ReleaseConversationActors(c,ownedReservation);var owner=Person(c.initiatorId);if(owner!=null)Event(owner,"交流中断",c.id+" 接触中断，原事项保留；没有当作服务完成");
        }
        void CloseConversation(CareConversation c,string outcome,bool unresolved)
        {
            if(FoundationEnabled&&c.state!=CareConversationState.Closed&&c.utterances.Count>0&&ActualContact(Person(c.initiatorId),Person(c.partnerId)))
                foreach(var actor in new[]{Person(c.initiatorId),Person(c.partnerId)}){var other=ConversationOther(c,actor);SocialExperience(actor,other,c.id,"实际交流",c.views.LastOrDefault(v=>v.recipientId==actor.id)?.understood==true,"与"+other.name+"实际交流；"+outcome);}
            bool ownedReservation=ConversationPhysical(c);
            c.state=CareConversationState.Closed;c.ended=minute;c.nextSpeakerId="";c.outcome=outcome;c.unresolved=unresolved;conversationIndexDirty=true;ReleaseConversationActors(c,ownedReservation);
            var owner=Person(c.initiatorId);if(owner!=null)Event(owner,"交流结束",c.id+" "+outcome);
        }
        public bool ResumeCareConversation(string id,string actorId)
        {
            var c=conversations.FirstOrDefault(x=>x.id==id);var actor=Person(actorId);
            if(!CommunicationModelEnabled||c==null||c.state!=CareConversationState.Paused||c.initiatorId!=actorId||minute<c.resumeAt||!FreeForConversation(actor)||ActorConversation(actor)!=null)return false;
            var other=Person(c.partnerId);if(other==null||!agents.Contains(other)||IsCareStaff(other)&&!StaffOnDuty(other))return false;
            c.confirmedKind="";c.proposal="";c.repairAttempts=0;c.sessionTurns=0;c.state=CareConversationState.Invited;c.nextSpeakerId=c.partnerId;c.nextTurnAt=minute+ConversationTurnMinutes;c.lastProgressAt=minute;
            if(c.purpose==CareConversationPurpose.Request)c.privateDeclaredState=RemainingNeed(actor,c.privateKind)<SelfFeelingThreshold?CareNeedViewState.NoCurrentNeed:RemainingNeed(actor,c.privateKind)<NoticeableFeelingThreshold?CareNeedViewState.Unknown:CareNeedViewState.Unmet;
            conversationIndexDirty=true;WakeConversationActors(c);return true;
        }
        void AdvanceConversations(float delta)
        {
            if(!CommunicationModelEnabled)return;
            foreach(var c in conversations.Where(x=>x.state==CareConversationState.Paused&&(!agents.Any(a=>a.id==x.initiatorId)||!agents.Any(a=>a.id==x.partnerId))).ToArray())CloseConversation(c,"人物离院；未解决事项以观察截止保留",true);
            foreach(var c in conversations.Where(ConversationOpen).ToArray())
            {
                var owner=Person(c.initiatorId);var other=Person(c.partnerId);
                if(owner==null||other==null||!agents.Contains(owner)||!agents.Contains(other))
                {CloseConversation(c,"人物已离院；交流观察截止，未证明需要已满足",true);continue;}
                if(c.state==CareConversationState.Invited)
                {if(minute-c.lastProgressAt>=ConversationInviteTimeout)PauseConversation(c,"等待回应超时");continue;}
                if(owner.sleeping||other.sleeping||LifecycleReserved(owner)||LifecycleReserved(other)||owner.taskId>=0&&!(c.purpose==CareConversationPurpose.CommitmentUpdate&&Task(owner.taskId)?.state==CareTaskState.Waiting)||other.taskId>=0||BaseV2Reserved(owner)||BaseV2Reserved(other)||
                    !string.IsNullOrEmpty(owner.v2SessionId)||!string.IsNullOrEmpty(other.v2SessionId)||IsCareStaff(other)&&!StaffOnDuty(other))
                {PauseConversation(c,"休息、换班或其他实际工作中断接触");continue;}
                if(c.state==CareConversationState.Approaching)
                {
                    if(other.route.Count==0)
                    {if(!ActualContact(owner,other)){PauseConversation(c,"到达时未见本人");continue;}c.started=minute;PrepareConversationActors(c);RecordNeedContact(owner,other);SetConversationTurn(c,c.purpose==CareConversationPurpose.CommitmentUpdate?CareConversationState.Replying:CareConversationState.Speaking,c.purpose==CareConversationPurpose.CommitmentUpdate?other.id:owner.id);}
                    else if(minute-c.lastProgressAt>=ConversationInviteTimeout)PauseConversation(c,"接近时间过长");
                    continue;
                }
                if(!ActualContact(owner,other)){PauseConversation(c,"双方不再处于可接触位置");continue;}
                if(c.state==CareConversationState.QuietTogether)
                {c.quietMinutes+=delta;if(c.quietMinutes>=ConversationQuietMinutes)CloseConversation(c,"实际完成安静陪伴；没有额外心愿奖励或自动护理结案",false);continue;}
                if(c.sessionTurns>=ConversationSessionTurnLimit||minute-c.lastProgressAt>=ConversationIdleTimeout)PauseConversation(c,"本次交流尚未解决，暂留待续");
            }
            var old=conversations.Where(x=>x.state==CareConversationState.Closed).OrderByDescending(x=>x.ended).Skip(ConversationClosedLimit).ToArray();
            foreach(var c in old)conversations.Remove(c);
        }
        float ConversationNoise(CareConversation c)
        {var a=Person(c.initiatorId);var room=a==null?null:map.rooms.FirstOrDefault(x=>x.bounds.Contains(a.position));return roomEnvironment.FirstOrDefault(x=>x.roomId==room?.id)?.noiseDb??30;}
        CareRecipientView EmitConversation(CareConversation c,CareAgent speaker,CareSpeechIntent intent,string text,string kind="",string fact="",int complexity=1)
        {
            var listener=ConversationOther(c,speaker);if(listener==null||!ActualContact(speaker,listener))return null;
            var owner=Person(c.initiatorId);
            bool supported=c.supported||c.channel!=CareCommunicationChannel.FaceToFace;
            var listenerProfile=listener.role==CareRole.Resident?listener.communicationProfile:null;
            var helper=IsCareStaff(speaker)?speaker:listener;
            bool received=c.channel==CareCommunicationChannel.Written?
                listener.abilities.vision>=InformationAbilityThreshold||listenerProfile?.largePrint==true&&listener.abilities.vision>=InformationReadingMinimum||listenerProfile?.glassesAvailable==true&&listener.abilities.vision>=InformationCorrectedVisionMinimum:
                c.channel==CareCommunicationChannel.Gesture?supported&&owner.communicationProfile.yesNoSupport&&listener.abilities.vision>=InformationReadingMinimum&&helper.communicationSkill>=InformationGestureSkill:
                ConversationNoise(c)<=ConversationNoiseLimit&&speaker.abilities.speechClarity>=InformationAbilityThreshold&&(listener.abilities.hearing>=InformationAbilityThreshold||supported&&listenerProfile?.hearingAidAvailable==true);
            bool understood=received&&(listener.abilities.understanding>=InformationAbilityThreshold||supported&&owner.communicationProfile.shortSentences&&helper.communicationSkill>=InformationStaffSupportSkill)&&
                (complexity==1||listener.abilities.understanding>=ConversationComplexUnderstanding||supported&&owner.communicationProfile.shortSentences);
            if(listener.role==CareRole.Resident&&listener.abilities.memory<InformationMemoryThreshold&&!listener.communicationProfile.extraResponseTime)understood=false;
            var u=new CareUtterance{id=c.id+":U"+(++c.sequence),speakerId=speaker.id,recipientId=listener.id,intent=intent,text=text,intendedKind=kind,factId=fact,channel=c.channel,complexity=complexity,at=minute,declaredState=c.privateDeclaredState};
            var v=new CareRecipientView{utteranceId=u.id,speakerId=speaker.id,recipientId=listener.id,received=received,understood=understood,perceivedText=understood?text:received?"收到表达，但意思还不清楚":"没听清或无法接收这次表达",
                perceivedKind=understood?kind:"",perceivedIntent=understood?intent:CareSpeechIntent.Unclear,perceivedNeedState=understood?u.declaredState:CareNeedViewState.Unknown,at=minute};
            c.utterances.Add(u);c.views.Add(v);c.sessionTurns++;c.lastProgressAt=minute;
            speaker.speech=text;listener.Remember(Clock+" "+speaker.name+"："+v.perceivedText);
            if(intent==CareSpeechIntent.Request&&speaker==owner&&u.declaredState==CareNeedViewState.Unmet&&TrackedNeeds.Contains(kind))
            {var episode=OpenNeed(owner,kind,"本人提出请求");if(episode!=null&&episode.firstReported<0)episode.firstReported=minute;}
            if(v.understood&&speaker==owner&&c.purpose==CareConversationPurpose.Request&&TrackedNeeds.Contains(v.perceivedKind))
                SetKnownNeed(listener,owner,v.perceivedKind,u.declaredState,"conversation_statement",u.id,v.perceivedText);
            if(v.understood&&intent==CareSpeechIntent.SharePreference&&speaker==owner&&SharePersonalFact(owner,listener,fact))
            {var learned=listener.personalFactReceipts.LastOrDefault(x=>x.residentId==owner.id&&x.factId==fact);if(learned!=null){learned.sourceId=u.id;learned.sourceKind="conversation_statement";}}
            if(writeFiles)
            {
                try{File.AppendAllText(Path.Combine(outputDirectory,"conversation-events.jsonl"),JsonUtility.ToJson(new CareConversationJournalEntry{runId=runId,modelVersion=ModelVersion,conversationId=c.id,utterance=u,recipientView=v})+"\n",new UTF8Encoding(false));}
                catch(Exception e){storageStatus="交流记录保存失败："+e.GetType().Name;}
            }
            while(c.utterances.Count>ConversationTranscriptLimit){string oldest=c.utterances[0].id;c.utterances.RemoveAt(0);c.views.RemoveAll(x=>x.utteranceId==oldest);}
            return v;
        }
        CareRecipientView LastReceived(CareConversation c,CareAgent a)=>c.views.LastOrDefault(x=>x.recipientId==a.id);
        bool CanOfferSelfCare(CareConversation c)
        {var r=Person(c.initiatorId);return r!=null&&!IsNight&&r.mobilitySupport<=CareSupport.Prompt&&((c.confirmedKind=="Meal"&&r.mealSupport==CareSupport.Independent&&FacilityAvailable("自主用餐",24))||(c.confirmedKind=="Hygiene"&&r.hygieneSupport==CareSupport.Independent&&FacilityAvailable("自主清洁",2)));}
        bool ConversationOptions(CareAgent actor,List<CareOption> options)
        {
            var c=ActorConversation(actor);if(c==null)return false;
            if(c.purpose==CareConversationPurpose.CommitmentUpdate&&c.state!=CareConversationState.Invited&&c.state!=CareConversationState.Approaching)return CommitmentConversationOptions(actor,c,options);
            if(c.state==CareConversationState.Invited&&actor.id==c.partnerId&&!FreeForConversation(actor))return false;
            void Add(string action,string text,float score)=>options.Add(new CareOption("CV_"+c.id+"_"+action,text,score));
            if(c.state==CareConversationState.Invited&&actor.id==c.initiatorId)
            {Add("WAITINVITE","继续等待对方回应",35);Add("WITHDRAW","撤回本次邀请，先安排自己的生活",minute-c.created>actor.Personality.patience?80:5);return true;}
            if(minute<c.nextTurnAt||c.nextSpeakerId!=actor.id)return true;
            if(c.state==CareConversationState.Invited)
            {
                if(actor.id==c.partnerId)
                {
                    bool urgent=tasks.Any(t=>t.state==CareTaskState.Waiting&&MayServe(actor,t)&&(minute-t.created>45||t.kind=="Check"||t.kind=="VerifySignal"));
                    Add("JOIN","前往回应交流邀请，具体事项尚未知",urgent?40:95);Add("DEFER","现在无法交流，保留待续事项",actor.fatigue>80||urgent?100:15);Add("DECLINE","拒绝这次交流邀请",5);
                    if(IsCareStaff(actor))options.AddRange(StaffOptions(actor));
                }return true;
            }
            if(c.state==CareConversationState.Speaking){Add("SAY","简明表达我自己的请求或交流意向",90);if(c.purpose==CareConversationPurpose.Request)Add("DETAIL","较详细地说明我的请求，需要对方理解较长表达",actor.Personality.expectation>80?95:45);Add("CANCEL","暂不表达，结束此次接触",c.purpose==CareConversationPurpose.Request&&c.privateDeclaredState==CareNeedViewState.Unmet&&RemainingNeed(actor,c.privateKind)<SelfFeelingThreshold?100:4);return true;}
            var view=LastReceived(c,actor);
            if(c.state==CareConversationState.Checking&&actor.id==c.initiatorId)
            {
                if(c.proposal=="selfcare")
                {
                    if(view?.understood==true&&view.perceivedIntent==CareSpeechIntent.OfferSelfCare)
                    {if(CanOfferSelfCare(c))Add("ALTYES","同意尝试对方提出的自主安排",70);Add("ALTNO","不接受这个替代安排，继续商量",30);}
                    else Add("RESTATE","没弄清对方刚才的话，重新说明我自己的意思",85);
                }
                else if(view?.understood==true&&view.perceivedIntent==CareSpeechIntent.CheckMeaning)
                {if(view.perceivedKind==c.privateKind)Add("YES","确认对方复述符合我的意思",95);else Add("CORRECT","纠正对方的复述，重新表达我自己的意思",95);}
                else Add("RESTATE","没弄清对方刚才的话，重新说明我自己的意思",85);
                Add("DEFER","暂时中断，事项保留",5);return true;
            }
            if(c.state==CareConversationState.Replying)
            {
                if(view?.understood==true)
                {
                    if(c.purpose==CareConversationPurpose.Request&&view.perceivedIntent==CareSpeechIntent.Request)
                    {if(view.perceivedNeedState==CareNeedViewState.Unmet)Add("ACCEPT","把已听清的明确请求提交服务队列",90);else Add("ACK","回应本人说明，此次不建服务单",90);Add("CHECK","复述我听到的具体事项，请本人核对",55);
                    if(CommitmentModelEnabled&&c.purpose==CareConversationPurpose.Request&&view.perceivedNeedState==CareNeedViewState.Unmet&&PromiseWindow(actor,Person(c.initiatorId),true,out _,out _))Add("PROMISE","明确负责跟进并提出稍后返回的时间窗",tasks.Any(t=>t.state==CareTaskState.Waiting&&t.residentId!=c.initiatorId )?100:65);}
                    else if(c.purpose==CareConversationPurpose.QuietCompany)Add("QUIET","同意一起安静待一会儿",85);
                    else Add("ACK","回应问候或分享，结束这次简短交流",85);
                }
                if(view?.understood!=true&&c.repairAttempts<ConversationRepairLimit)
                {
                    var profile=Person(c.initiatorId).communicationProfile;
                    Add("REPEAT","请对方重新说一遍；不猜具体需要",45);
                    Add("WRITTEN","改用文字/大字继续核对",profile.preferredChannel==CareCommunicationChannel.Written||ConversationNoise(c)>ConversationNoiseLimit||Person(c.initiatorId).abilities.hearing<55?90:35);
                    if(profile.yesNoSupport)Add("GESTURE","用已配置的是非/手势支持继续交流",88);
                }
                Add("DEFER","目前还不能解决，保留原事项供以后继续",view?.understood==true?8:30);Add("DECLINE","明确拒绝这次请求或交流",4);return true;
            }
            if(c.state==CareConversationState.Negotiating)
            {Add("ACCEPT","将双方已确认的具体请求提交服务队列",90);if(CanOfferSelfCare(c))Add("ALTERNATIVE","提出自主用餐/清洁的替代安排，由本人决定",55);Add("DEFER","说明当前不能继续处理，保留未解决事项",10);Add("DECLINE","说明这次无法接受该请求",4);}
            return true;
        }
        void AddConversationOpportunities(CareAgent actor,List<CareOption> options)
        {
            if(!CommunicationModelEnabled||actor.role!=CareRole.Resident)return;
            foreach(var c in conversations.Where(x=>x.initiatorId==actor.id&&x.state==CareConversationState.Paused&&x.purpose==CareConversationPurpose.Request).Take(5))
            {
                bool available=Person(c.partnerId)!=null&&StaffOnDuty(Person(c.partnerId));
                if(available||minute<c.resumeAt)options.RemoveAll(x=>x.id=="REQUEST_"+c.privateKind);
                if(minute>=c.resumeAt&&available)options.Add(new CareOption("CV_"+c.id+"_RESUME","重新联系并继续我先前未解决的交流",RemainingNeed(actor,c.privateKind)));
                options.Add(new CareOption("CV_"+c.id+"_CANCELPAUSED","不再继续这次交流；不替代服务反馈",RemainingNeed(actor,c.privateKind)<SelfFeelingThreshold?70:2));
            }
            if(!FreeForConversation(actor)||IsNight)return;
            var other=residents.FirstOrDefault(x=>x!=actor&&FreeForConversation(x)&&ActorConversation(x)==null&&ActualContact(actor,x));
            if(other!=null)
            {options.Add(new CareOption("CVSOC_Greeting_"+other.id,"向身边的人问候，对方可以不回应",18));options.Add(new CareOption("CVSOC_SharePreference_"+other.id,"分享自己的活动偏好",16));options.Add(new CareOption("CVSOC_QuietCompany_"+other.id,"邀请对方安静陪伴，不预设对方同意",17));}
        }
        bool ApplyConversationChoice(CareAgent actor,string id)
        {
            if(id.StartsWith("CVSOC_",StringComparison.Ordinal))
            {var parts=id.Split('_');return parts.Length==3&&Enum.TryParse(parts[1],out CareConversationPurpose purpose)&&BeginSocialConversation(actor.id,parts[2],purpose)!=null;}
            var bits=id.Split(new[]{'_'},3);if(bits.Length!=3)return false;var c=conversations.FirstOrDefault(x=>x.id==bits[1]);if(c==null||!InConversation(c,actor))return false;
            string action=bits[2];if(action=="RESUME")return ResumeCareConversation(c.id,actor.id);
            if(action=="CANCELPAUSED"&&c.state==CareConversationState.Paused&&actor.id==c.initiatorId){CloseConversation(c,"本人决定不再继续本次交流，没有代替护理效果反馈",false);return true;}
            if(c.state==CareConversationState.Invited&&actor.id==c.initiatorId)
            {if(action=="WITHDRAW"){CloseConversation(c,"本人撤回交流邀请；未认定需要已满足",true);return true;}if(action=="WAITINVITE"){actor.nextDecision=minute+10;return true;}}
            if(!ConversationOpen(c)||c.nextSpeakerId!=actor.id||minute<c.nextTurnAt)return false;
            var owner=Person(c.initiatorId);var other=ConversationOther(c,actor);
            if(action=="JOIN")
            {if(!FreeForConversation(actor)||!FreeForConversation(owner,c.purpose==CareConversationPurpose.CommitmentUpdate)||!Walk(actor,owner.position,"前往交流",0))return false;c.state=CareConversationState.Approaching;conversationIndexDirty=true;c.nextSpeakerId="";c.lastProgressAt=minute;owner.activity="等候实际交流";InvalidateDecision(owner);return true;}
            if(c.state==CareConversationState.Invited)
            {if(action=="DEFER"||action=="DECLINE"){PauseConversation(c,"对方本次未接受交流邀请");return true;}return false;}
            if(!ActualContact(actor,other)){PauseConversation(c,"接触位置已改变");return false;}
            if(c.purpose==CareConversationPurpose.CommitmentUpdate)return ApplyCommitmentConversation(actor,c,action);
            if(action=="CANCEL"){EmitConversation(c,actor,CareSpeechIntent.Cancel,"我现在先不说了。");CloseConversation(c,"本人结束本次接触，未声称需要已满足",true);return true;}
            if(action=="DEFER"||action=="DECLINE")
            {EmitConversation(c,actor,action=="DEFER"?CareSpeechIntent.Postpone:CareSpeechIntent.Decline,action=="DEFER"?"现在还不能继续处理，这件事没有解决，需要以后重新联系。":"这次我不能接受这个请求。");PauseConversation(c,action=="DEFER"?"本次暂缓，未作未来履约承诺":"本次拒绝，事项仍未解决");return true;}
            if(action=="SAY"||action=="DETAIL"||action=="RESTATE"||action=="CORRECT")
            {
                if(actor!=owner)return false;c.proposal="";CareRecipientView view;
                if(c.purpose==CareConversationPurpose.Request)
                {view=EmitConversation(c,actor,CareSpeechIntent.Request,(c.privateDeclaredState==CareNeedViewState.Unmet?"我想请人帮我安排"+NeedConversationLabel(c.privateKind)+"。":c.privateDeclaredState==CareNeedViewState.NoCurrentNeed?"我现在没有"+NeedConversationLabel(c.privateKind)+"的需要。":"关于"+NeedConversationLabel(c.privateKind)+"，我还没想清楚要怎样帮助。")+(action=="DETAIL"?"我还想听清接下来怎样安排，再说说自己的意见。":""),c.privateKind,"",action=="DETAIL"?2:1);}
                else if(c.purpose==CareConversationPurpose.SharePreference)
                {var fact=owner.personalFacts.FirstOrDefault(x=>x.id==c.sharedFactId);view=EmitConversation(c,actor,CareSpeechIntent.SharePreference,"我比较喜欢的活动是："+(fact?.value??"还没确定")+"。","",fact?.id??"");}
                else view=EmitConversation(c,actor,c.purpose==CareConversationPurpose.QuietCompany?CareSpeechIntent.QuietInvite:CareSpeechIntent.Greeting,c.purpose==CareConversationPurpose.QuietCompany?"愿意一起安静待一会儿吗？":"你好，今天见到你很高兴。");
                if(view==null)return false;
                c.confirmedKind=view.understood&&c.purpose==CareConversationPurpose.Request&&view.perceivedNeedState==CareNeedViewState.Unmet?view.perceivedKind:"";
                view.confirmed=!string.IsNullOrEmpty(c.confirmedKind);SetConversationTurn(c,CareConversationState.Replying,other.id);return true;
            }
            if(action=="REPEAT"||action=="WRITTEN"||action=="GESTURE")
            {
                c.repairAttempts++;c.supported=true;
                if(action=="WRITTEN")c.channel=CareCommunicationChannel.Written;if(action=="GESTURE")c.channel=CareCommunicationChannel.Gesture;
                EmitConversation(c,actor,CareSpeechIntent.AskRepeat,"我还没有弄清您的意思，请用现在的方式再说明一次。");c.confirmedKind="";SetConversationTurn(c,CareConversationState.Speaking,owner.id);return true;
            }
            if(action=="CHECK")
            {
                var view=LastReceived(c,actor);if(view?.understood!=true||!TrackedNeeds.Contains(view.perceivedKind))return false;
                EmitConversation(c,actor,CareSpeechIntent.CheckMeaning,"您刚才说的是"+NeedConversationLabel(view.perceivedKind)+"这个事项，对吗？",view.perceivedKind);c.confirmedKind="";SetConversationTurn(c,CareConversationState.Checking,owner.id);return true;
            }
            if(action=="YES")
            {
                var question=LastReceived(c,actor);if(actor!=owner||question?.understood!=true||question.perceivedKind!=c.privateKind)return false;
                var yes=EmitConversation(c,actor,CareSpeechIntent.Confirm,"是的，这符合我的意思。",c.privateKind);c.confirmedKind=yes?.understood==true&&yes.perceivedNeedState==CareNeedViewState.Unmet?yes.perceivedKind:"";
                if(yes!=null)yes.confirmed=yes.understood;SetConversationTurn(c,string.IsNullOrEmpty(c.confirmedKind)?CareConversationState.Replying:CareConversationState.Negotiating,other.id);return true;
            }
            if(action=="ACCEPT"||action=="PROMISE")
            {
                if(actor==owner||!IsCareStaff(actor)||!TrackedNeeds.Contains(c.confirmedKind))return false;
                if(owner.taskId>=0||tasks.Any(t=>t.residentId==owner.id&&t.state==CareTaskState.AwaitingFeedback)){PauseConversation(c,"已有处理或待反馈事项，没有重复建单");return true;}
                if(CommitmentModelEnabled)return AcceptWithCommitment(c,actor,action=="PROMISE");
                EmitConversation(c,actor,CareSpeechIntent.Accept,"我把您明确提出的"+NeedConversationLabel(c.confirmedKind)+"加入服务队列，由合适的人员处理。",c.confirmedKind);
                string kind=c.confirmedKind;CloseConversation(c,"明确请求已进入服务队列；护理尚未完成",false);var task=CreateTask(owner,kind);
                if(task==null){c.state=CareConversationState.Paused;c.unresolved=true;c.resumeAt=minute+ConversationResumeDelay;c.outcome="建单条件变化；事项仍未解决";return false;}
                task.source="conversation:"+c.id;task.conversationId=c.id;c.taskId=task.id;return true;
            }
            if(action=="ACK")
            {EmitConversation(c,actor,CareSpeechIntent.Greeting,"谢谢您告诉我，我听到了。");CloseConversation(c,"完成简短交流，没有创建护理服务或额外奖励",false);return true;}
            if(action=="QUIET")
            {var reply=EmitConversation(c,actor,CareSpeechIntent.QuietAccept,"好，我们可以安静待一会儿。");if(reply?.understood!=true){PauseConversation(c,"同意尚未被对方理解");return true;}c.state=CareConversationState.QuietTogether;c.nextSpeakerId="";c.lastProgressAt=minute;return true;}
            if(action=="ALTERNATIVE")
            {if(!CanOfferSelfCare(c))return false;EmitConversation(c,actor,CareSpeechIntent.OfferSelfCare,"按照您的支持计划，也可以尝试自己前往相应设施；您愿意吗？",c.confirmedKind);c.proposal="selfcare";SetConversationTurn(c,CareConversationState.Checking,owner.id);return true;}
            if(action=="ALTNO")
            {var reply=EmitConversation(c,actor,CareSpeechIntent.DeclineAlternative,"我不接受这个安排，想继续商量。");c.proposal="";SetConversationTurn(c,reply?.understood==true?CareConversationState.Negotiating:CareConversationState.Replying,other.id);return true;}
            if(action=="ALTYES")
            {
                var proposal=LastReceived(c,actor);if(actor!=owner||c.proposal!="selfcare"||proposal?.understood!=true||proposal.perceivedIntent!=CareSpeechIntent.OfferSelfCare||!CanOfferSelfCare(c))return false;
                var yes=EmitConversation(c,actor,CareSpeechIntent.AcceptAlternative,"我愿意尝试这个自主安排。");if(yes?.understood!=true){PauseConversation(c,"替代安排的同意尚未被理解");return true;}
                string kind=c.confirmedKind;CloseConversation(c,"本人同意尝试自主安排；实际效果由后续动作记录",false);
                if(!Walk(owner,FacilityPoint(kind=="Meal"?"Dining":"Bath",owner),kind=="Meal"?"自主用餐":"自主清洁",25)){c.unresolved=true;c.outcome="替代路线不可达，没有完成自主照护";}return true;
            }
            return false;
        }
    }
}
