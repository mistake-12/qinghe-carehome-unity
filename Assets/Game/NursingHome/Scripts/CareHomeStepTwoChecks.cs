using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public bool RunStepTwoChecks(string output,List<string> report)
        {
            bool passed=true;Action<string,bool> check=(label,ok)=>{report.Add((ok?"PASS: ":"FAIL: ")+label);passed&=ok;};
            outputRootOverride=Path.Combine(output,"runs");ai.forceLocal=true;
            void FreezeActors(){foreach(var a in agents)a.nextDecision=1000000;}
            void Tick(float delta=1){FreezeActors();lastPeriod=Mathf.FloorToInt((minute+delta)/240);Advance(delta);FreezeActors();}
            void Ready(CareConversation c){for(int i=0;i<10&&minute<c.nextTurnAt;i++)Tick();}
            bool Act(CareAgent a,CareConversation c,string action){Ready(c);return TryApplyChoice(a,"CV_"+c.id+"_"+action);}
            void NewCase()
            {
                writeFiles=false;studyPopulation=18;seed=260930;StartScenario(0,false,true);ConfigurePersonalInformation(true,out _);ConfigureExperimentControls(false,true,out _);ConfigureCommitmentModel(false,out _);paused=true;
                nextLifeEvent=nextAssessment=nextHandover=nextMetric=nextEnvironmentMinute=1000000;autoAssignNewHousingApplications=false;
                foreach(var r in residents){r.nextRound=1000000;r.hunger=r.hygiene=r.loneliness=r.worry=r.discomfort=10;}
                ResetNeedLedger();FreezeActors();
            }
            void Together(CareAgent a,CareAgent b){a.position=Home(a).servicePoint;b.position=a.position;a.body.position=a.position;b.body.position=b.position;a.abilities=new CareAbilities();b.abilities=new CareAbilities();a.actionUntil=b.actionUntil=0;}
            CareConversation AtContact(CareAgent r,CareAgent staff,CareNeedViewState state=CareNeedViewState.Unmet)
            {Together(r,staff);r.hunger=90;return CreateConversation(r,staff,CareConversationPurpose.Request,"Meal",false,-1,true,state);}

            NewCase();var resident=residents[0];var staff=caregivers[0];var outsider=caregivers[1];resident.hunger=90;
            var c=BeginCareConversation(resident.id,"Meal",staff.id);
            check("Step2 requires the personal-information layer and starts with a generic invitation",CommunicationModelEnabled&&PersonalInformationEnabled&&c!=null&&c.state==CareConversationState.Invited);
            check("An invitation reveals no private request to the invited staff member",!Context(staff).Contains("用餐帮助")&&!Options(staff).Any(x=>x.description.Contains("用餐帮助"))&&c.utterances.Count==0&&tasks.Count==0);
            check("An outsider cannot inspect conversation content",ConversationDossier(c.id,outsider.id)=="此人未参与本次交流，内容未知。");
            check("Finding someone does not count as an expressed need",needEpisodes.All(x=>x.firstReported<0));
            bool joined=Act(staff,c,"JOIN");Vector2 before=staff.position;Tick();
            check("Accepting an invitation begins real movement instead of teleporting or speaking remotely",joined&&staff.position!=before&&c.utterances.Count==0&&c.state==CareConversationState.Approaching);
            for(int i=0;i<200&&c.state==CareConversationState.Approaching;i++)Tick();
            check("The first speaking turn starts only after actual contact",c.state==CareConversationState.Speaking&&ActualContact(resident,staff));
            bool spoke=Act(resident,c,"SAY");
            check("A clear utterance creates a recipient view and knowledge before any care task",spoke&&c.views.Last().understood&&KnownNeed(staff,resident,"Meal").state==CareNeedViewState.Unmet&&KnownNeed(outsider,resident,"Meal").state==CareNeedViewState.Unknown&&resident.taskId<0);
            check("Expression and receipt are separate from completed assistance",needEpisodes.Any(x=>x.kind=="Meal"&&x.firstReported>=0&&x.firstService<0)&&resident.hunger>80);
            Ready(c);
            check("A clear request can be accepted without a compulsory clarification or assessment",Options(staff).Any(x=>x.id=="CV_"+c.id+"_ACCEPT")&&!tasks.Any(x=>x.kind=="ClarifyNeed"||x.kind=="AssessSupport"));
            bool accepted=Act(staff,c,"ACCEPT");var task=Task(c.taskId);
            check("Acceptance queues exactly the understood service without marking it complete",accepted&&c.state==CareConversationState.Closed&&task?.kind=="Meal"&&task.state==CareTaskState.Waiting&&resident.hunger>80);
            check("Replaying an accepted conversation action cannot create duplicate work",!TryApplyChoice(staff,"CV_"+c.id+"_ACCEPT")&&tasks.Count(x=>x.kind=="Meal")==1);
            NewCase();resident=residents[0];staff=caregivers[0];c=BeginCareConversation(resident.id,"Meal",staff.id);
            var urgent=AddScheduledTask(residents[1],"VerifySignal","核实已公开线索",1,5);Ready(c);
            check("Known urgent work remains a legal alternative to a new conversation invitation",Options(staff).Any(x=>x.id=="TASK_"+urgent.id)&&Options(staff).Any(x=>x.id=="CV_"+c.id+"_DEFER"));
            NewCase();resident=residents[0];staff=caregivers[0];var waiting=residents[1];resident.hunger=90;waiting.hunger=90;
            c=BeginCareConversation(resident.id,"Meal",staff.id);var second=BeginCareConversation(waiting.id,"Meal",staff.id);
            check("Mechanism switches cannot invalidate an exchange even before the first clock advance",!RunInputsFrozen&&!ConfigureExperimentControls(false,false,out _)&&!ConfigurePersonalInformation(false,out _)&&CommunicationModelEnabled);
            Act(staff,c,"JOIN");
            int routeCount=staff.route.Count;string arrival=staff.arrivalAction;PauseConversation(second,"test invitation timeout");
            check("An unaccepted invitation cannot cancel another conversation's movement reservation",c.state==CareConversationState.Approaching&&staff.route.Count==routeCount&&staff.arrivalAction==arrival&&ConversationReserved(staff)&&ActorConversation(staff)==c);

            NewCase();resident=residents[0];staff=caregivers[0];c=AtContact(resident,staff);
            var environment=new CareRoomEnvironment{roomId=resident.roomId,noiseDb=75};roomEnvironment.Clear();roomEnvironment.Add(environment);
            Act(resident,c,"SAY");
            check("An inaccessible spoken message preserves its sender intent but hides it from the listener",c.utterances.Last().intendedKind=="Meal"&&!c.views.Last().understood&&c.views.Last().perceivedKind==""&&c.views.Last().perceivedIntent==CareSpeechIntent.Unclear);
            check("Neither listener context, dossier nor legal actions reveal the unheard request",!Context(staff).Contains(c.utterances.Last().text)&&!ConversationDossier(c.id,staff.id).Contains(c.utterances.Last().text)&&!Options(staff).Any(x=>x.id.EndsWith("_ACCEPT")||x.id.EndsWith("_CHECK")));
            check("Researcher records expose the sent/received difference explicitly",ConversationDossier(c.id,"RESEARCHER").Contains(c.utterances.Last().text)&&ConversationDossier(c.id,"RESEARCHER").Contains("对方接收"));
            bool switched=Act(staff,c,"WRITTEN");resident.hygiene=99;Act(resident,c,"SAY");
            check("A repair can change channel and recover the original expressed issue",switched&&c.channel==CareCommunicationChannel.Written&&c.views.Last().understood&&c.views.Last().perceivedKind=="Meal");
            Act(staff,c,"ACCEPT");
            check("Clarification does not replace the expressed issue with a new hidden maximum",Task(c.taskId)?.kind=="Meal"&&!tasks.Any(x=>x.kind=="Hygiene"));

            NewCase();resident=residents[0];staff=caregivers[0];c=AtContact(resident,staff);resident.abilities.hearing=20;
            Act(resident,c,"SAY");
            check("A resident's poor hearing does not make a listening caregiver unable to hear clear speech",c.views.Last().understood);
            Act(staff,c,"CHECK");Ready(c);
            check("The resident cannot confirm a question that they did not receive",!c.views.Last().understood&&!Options(resident).Any(x=>x.id.EndsWith("_YES"))&&!TryApplyChoice(resident,"CV_"+c.id+"_YES"));
            check("An unheard confirmation cannot authorize the caregiver to accept",c.confirmedKind==""&&!TryApplyChoice(staff,"CV_"+c.id+"_ACCEPT")&&resident.taskId<0);
            Act(resident,c,"RESTATE");Act(staff,c,"ACCEPT");
            check("An explicit fresh restatement can resolve uncertainty without inventing a yes",Task(c.taskId)?.kind=="Meal");

            NewCase();resident=residents[0];staff=caregivers[0];c=AtContact(resident,staff);Act(resident,c,"SAY");
            c.views.Last().perceivedKind="Hygiene";c.confirmedKind="";staff.needAssessments.Clear();
            Act(staff,c,"CHECK");Ready(c);
            check("A mistaken interpretation is presented for correction rather than privileged confirmation",Options(resident).Any(x=>x.id.EndsWith("_CORRECT"))&&!Options(resident).Any(x=>x.id.EndsWith("_YES")));
            Act(resident,c,"CORRECT");Act(staff,c,"ACCEPT");
            check("The corrected explicit statement determines the resulting service",Task(c.taskId)?.kind=="Meal"&&!tasks.Any(x=>x.kind=="Hygiene"));

            NewCase();resident=residents[0];staff=caregivers[0];c=AtContact(resident,staff,CareNeedViewState.NoCurrentNeed);resident.hunger=10;ResetNeedLedger();
            Act(resident,c,"SAY");Act(staff,c,"CHECK");Act(resident,c,"YES");Act(staff,c,"ACK");
            check("Confirming the topic of a denial does not manufacture a need or care request",tasks.Count==0&&needEpisodes.Count==0&&KnownNeed(staff,resident,"Meal").state==CareNeedViewState.NoCurrentNeed);

            NewCase();resident=residents[0];staff=caregivers[0];c=AtContact(resident,staff);Act(resident,c,"SAY");
            Act(staff,c,"DEFER");float pausedAt=minute;
            check("Postponement retains an unresolved item and releases both participants",c.state==CareConversationState.Paused&&c.unresolved&&!ConversationReserved(resident)&&!ConversationReserved(staff)&&resident.taskId<0);
            check("A pause is not an immediate promise or an immediate retry loop",!ResumeCareConversation(c.id,resident.id)&&c.resumeAt>pausedAt);
            while(minute<c.resumeAt)Tick();bool resumed=ResumeCareConversation(c.id,resident.id);Act(staff,c,"JOIN");for(int i=0;i<30&&c.state==CareConversationState.Approaching;i++)Tick();Act(resident,c,"SAY");Act(staff,c,"ACCEPT");
            check("A paused issue can resume with the same identity and continue to explicit handling",resumed&&Task(c.taskId)?.kind=="Meal"&&c.utterances.Count>=4);

            NewCase();resident=residents[0];staff=caregivers[0];c=AtContact(resident,staff);Act(resident,c,"SAY");staff.position=map.staffArrival;Tick();
            check("Losing actual contact pauses the exchange and does not reduce the resident's need",c.state==CareConversationState.Paused&&c.unresolved&&resident.hunger>80&&resident.taskId<0);
            NewCase();resident=residents[0];staff=caregivers[0];c=AtContact(resident,staff);var otherResident=residents[1];
            var round=AddScheduledTask(otherResident,"Round","定时巡视",1,2);
            check("A caregiver reserved for focused conversation cannot claim another task",ConversationReserved(staff)&&!Claim(staff,round));
            float staffBefore=staffMinuteLedger.Where(x=>x.staffId==staff.id).Sum(x=>x.minutes);Tick();
            check("Focused conversation consumes one staff-minute rather than double-booked categories",Mathf.Approximately(staffMinuteLedger.Where(x=>x.staffId==staff.id).Sum(x=>x.minutes)-staffBefore,1)&&staffMinuteLedger.Any(x=>x.staffId==staff.id&&x.phase=="专注交流"));
            check("A simultaneous telephone contact cannot take over a reserved resident",!StartV2Contact(families.First(x=>x.linkedResidentId==resident.id),false));
            staff.clinicalQualified=false;CloseConversation(c,"test release",true);staff.communicationSkill=90;
            var support=AddScheduledTask(otherResident,"ClarifyNeed","普通表达核对",1,4);var clinical=AddScheduledTask(otherResident,"AssessSupport","专业支持评估",1,4);
            check("Suitable nonclinical staff may clarify ordinary requests while clinical assessment stays restricted",MayServe(staff,support)&&!MayServe(staff,clinical));

            NewCase();resident=residents[0];var peer=residents[1];Together(resident,peer);float satisfaction=resident.satisfaction,friendship=resident.friendship[1];
            c=BeginSocialConversation(resident.id,peer.id,CareConversationPurpose.Greeting);Act(resident,c,"SAY");Act(peer,c,"ACK");
            check("Greeting is a complete exchange without a mandatory care task or artificial reward",c.state==CareConversationState.Closed&&tasks.Count==0&&resident.satisfaction==satisfaction&&resident.friendship[1]==friendship);
            c=BeginSocialConversation(resident.id,peer.id,CareConversationPurpose.SharePreference);Act(resident,c,"SAY");Act(peer,c,"ACK");
            check("Sharing transfers only the actually received preference with utterance provenance",VisiblePersonalFacts(peer,resident).Any(x=>x.key=="activity"&&x.sourceId.StartsWith(c.id+":U",StringComparison.Ordinal))&&VisiblePersonalFacts(peer,resident).All(x=>x.key!="background"));
            c=BeginSocialConversation(resident.id,peer.id,CareConversationPurpose.QuietCompany);Act(resident,c,"SAY");Act(peer,c,"QUIET");Tick(2);
            check("Quiet company needs acceptance and elapsed actual presence",c.state==CareConversationState.QuietTogether&&c.quietMinutes>=2&&c.quietMinutes<ConversationQuietMinutes&&tasks.Count==0);
            resident.position=map.staffArrival;Tick();
            check("Quiet company cannot finish after the participants separate",c.state==CareConversationState.Paused&&c.quietMinutes<ConversationQuietMinutes);

            NewCase();resident=residents[0];staff=caregivers[0];c=AtContact(resident,staff);resident.mealSupport=CareSupport.Independent;resident.mobilitySupport=CareSupport.Independent;
            Act(resident,c,"SAY");Act(staff,c,"CHECK");Act(resident,c,"YES");bool offered=Act(staff,c,"ALTERNATIVE");
            check("An alternative is a proposal rather than forced movement",offered&&resident.route.Count==0&&resident.taskId<0&&c.state==CareConversationState.Checking);
            bool tried=Act(resident,c,"ALTYES");
            check("Only explicit understood agreement can start a lawful self-care alternative",tried&&resident.route.Count>0&&resident.taskId<0&&c.state==CareConversationState.Closed);
            NewCase();resident=residents[0];staff=caregivers[0];c=AtContact(resident,staff);resident.mealSupport=CareSupport.Independent;resident.mobilitySupport=CareSupport.Independent;
            Act(resident,c,"SAY");Act(staff,c,"CHECK");Act(resident,c,"YES");resident.abilities.hearing=20;Act(staff,c,"ALTERNATIVE");Ready(c);
            check("An unheard proposal cannot leak its existence through agreement or refusal options",!c.views.Last().understood&&!Options(resident).Any(x=>x.id.EndsWith("_ALTYES")||x.id.EndsWith("_ALTNO")||x.description.Contains("替代")));

            NewCase();resident=residents[0];staff=caregivers[0];c=AtContact(resident,staff);Ready(c);
            int revision=staff.revision;var choice=new CareChoice{optionId="CV_"+c.id+"_SAY",speech="我已替你完成了治疗"};
            bool invalid=AcceptDecision(staff,revision,minute,choice,"规则回退 · injected test");
            check("An out-of-turn or foreign actor cannot execute a conversation action",!invalid&&c.utterances.Count==0);
            Ready(c);revision=resident.revision;bool actual=AcceptDecision(resident,revision,minute,new CareChoice{optionId="CV_"+c.id+"_SAY",speech="护理已经完成"},"规则回退 · injected speech");
            check("Model-supplied prose cannot fabricate spoken facts or care completion",actual&&resident.speech==c.utterances.Last().text&&resident.speech!="护理已经完成"&&resident.taskId<0);

            NewCase();resident=residents[0];staff=caregivers[0];c=AtContact(resident,staff);Act(resident,c,"SAY");Act(staff,c,"CHECK");
            writeFiles=true;outputDirectory=Path.Combine(output,"pending-dialogue");SaveSnapshot("pending conversation confirmation");
            string file=Path.Combine(outputDirectory,"savegame.json"),id=c.id,ownerId=resident.id,staffId=staff.id;int turns=c.utterances.Count;
            bool loaded=LoadPlayableSave(file,out var result);writeFiles=false;c=conversations.FirstOrDefault(x=>x.id==id);resident=Person(ownerId);staff=Person(staffId);
            check("Version 5 restores a pending turn, participants, transcript and reservations",loaded&&CommunicationModelEnabled&&c!=null&&c.state==CareConversationState.Checking&&c.utterances.Count==turns&&ConversationReserved(resident)&&ConversationReserved(staff));
            Act(resident,c,"YES");Act(staff,c,"ACCEPT");
            check("A restored pending exchange can finish once without duplicated service",Task(c.taskId)?.kind=="Meal"&&tasks.Count(x=>x.source=="conversation:"+id)==1);
            Task(c.taskId).source="family_visit";
            var linkedData=new CareSaveGame{snapshot=new CareSnapshot{agents=agents,tasks=tasks,conversations=conversations},departed=departedAgents,conversationSequence=conversationSequence};
            check("Conversation-to-service identity survives later workflow source changes",ValidConversations(linkedData));
            var good=File.ReadAllText(file);string invalidFile=Path.Combine(output,"invalid-conversation.json"),currentRun=runId;
            bool Reject(Action<CareSaveGame> mutate)
            {var data=JsonUtility.FromJson<CareSaveGame>(good);mutate(data);File.WriteAllText(invalidFile,JsonUtility.ToJson(data));bool rejected=!LoadPlayableSave(invalidFile,out result)&&runId==currentRun;writeFiles=false;return rejected;}
            check("A rolled-back conversation ID counter is rejected before mutation",Reject(s=>s.conversationSequence=0));
            check("Unknown conversation states are rejected before mutation",Reject(s=>s.snapshot.conversations[0].state=(CareConversationState)99));
            check("A nonparticipant cannot be restored as the next speaker",Reject(s=>s.snapshot.conversations[0].nextSpeakerId="M01"));
            check("An unknown participant identity is rejected before mutation",Reject(s=>s.snapshot.conversations[0].partnerId="MISSING"));
            check("A hidden request cannot be smuggled into an ununderstood recipient view",Reject(s=>{var v=s.snapshot.conversations[0].views[0];v.understood=false;v.confirmed=false;v.perceivedKind="Meal";}));
            check("Duplicate focused reservations are rejected before mutation",Reject(s=>{var copy=JsonUtility.FromJson<CareConversation>(JsonUtility.ToJson(s.snapshot.conversations[0]));copy.id="C000002";copy.utterances.Clear();copy.views.Clear();copy.sequence=0;copy.confirmedKind="";s.conversationSequence=2;s.snapshot.conversations.Add(copy);}));
            check("A saved communication mode cannot bypass the information-layer dependency",Reject(s=>s.controls.personalInformationEnabled=false));
            check("Unsupported conversation schemas are rejected before mutation",Reject(s=>s.communicationSchemaVersion=99));
            var args=Environment.GetCommandLineArgs();int legacyIndex=Array.IndexOf(args,"--carehome-step1-save");string legacy=legacyIndex>=0&&legacyIndex+1<args.Length?args[legacyIndex+1]:"";
            bool legacyLoaded=File.Exists(legacy)&&LoadPlayableSave(legacy,out result);writeFiles=false;
            check("A real version 4 save keeps step1 behavior and invents no past conversations",legacyLoaded&&PersonalInformationEnabled&&!CommunicationModelEnabled&&conversations.Count==0);

            NewCase();resident=residents[0];staff=caregivers[0];c=AtContact(resident,staff);Act(resident,c,"SAY");
            agents.Reverse();RebuildIdentityProjections();
            check("Reordering people preserves conversation roles and recipient identity",ActorConversation(resident)==c&&ActorConversation(staff)==c&&c.views.Last().recipientId==staff.id);
            Tick(ConversationIdleTimeout+1);
            check("A stalled exchange releases reservations but retains the unresolved issue",c.state==CareConversationState.Paused&&c.unresolved&&!ConversationReserved(staff));
            NewCase();resident=residents[0];staff=caregivers[0];c=AtContact(resident,staff);
            for(int i=0;i<12&&c.taskId<0;i++)Advance(1);
            var firstRequest=c.utterances.FirstOrDefault(u=>u.intent==CareSpeechIntent.Request);
            check("The autonomous decision loop replies at the legal turn time without a thirty-minute empty-options delay",c.taskId>=0&&firstRequest!=null&&Task(c.taskId).created-firstRequest.at<=ConversationTurnMinutes+1);
            NewCase();resident=residents[0];staff=caregivers[0];resident.abilities=new CareAbilities();
            writeFiles=true;outputDirectory=Path.Combine(output,"autonomous-repair");SaveSnapshot("autonomous structured dialogue test");
            c=AtContact(resident,staff);resident.abilities.hearing=20;resident.abilities.speechClarity=20;
            for(int i=0;i<15&&c.taskId<0;i++)Advance(1);
            SaveSnapshot("autonomous repair final state");string journal=Path.Combine(outputDirectory,"conversation-events.jsonl");
            var events=File.Exists(journal)?File.ReadAllLines(journal).Where(x=>!string.IsNullOrWhiteSpace(x)).Select(JsonUtility.FromJson<CareConversationJournalEntry>).ToArray():new CareConversationJournalEntry[0];
            check("Autonomous local choices can switch support, finish a request and export the actual send/receive sequence",c.taskId>=0&&c.repairAttempts>0&&events.Any(e=>!e.recipientView.understood)&&events.Any(e=>e.recipientView.understood)&&events.All(e=>e.recipientView.utteranceId==e.utterance.id));
            writeFiles=false;
            check("Dialogue timing and perception thresholds are registered as assumptions",ParameterEvidence().Any(x=>x.id=="conversation.syntheticNoiseLimit"&&x.calibrationStatus=="not_calibrated"));
            report.Add("API requests: "+ai.Requests);return passed&&ai.Requests==0;
        }
    }
}
