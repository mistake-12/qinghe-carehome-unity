using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public bool RunStepOneChecks(string output,List<string> report)
        {
            bool passed=true;Action<string,bool> check=(label,ok)=>{report.Add((ok?"PASS: ":"FAIL: ")+label);passed&=ok;};
            outputRootOverride=Path.Combine(output,"runs");ai.forceLocal=true;
            void NewCase()
            {writeFiles=false;seed=260930;studyPopulation=18;StartScenario(0,false,true);paused=true;ConfigurePersonalInformation(true,out _);ConfigureExperimentControls(false,false,out _);}
            void LowNeeds(CareAgent r){r.hunger=r.hygiene=r.loneliness=r.worry=r.discomfort=10;r.taskId=-1;r.sleeping=false;}
            void Together(CareAgent r,CareAgent o){r.position=Home(r).servicePoint;o.position=r.position;}
            NewCase();var resident=residents[0];var staff=caregivers[0];var other=caregivers[1];var family=LinkedFamilyForCheck(resident);
            check("The step1 comparison profile uses personal information with multi-turn communication off",PersonalInformationEnabled&&!CommunicationModelEnabled);
            check("Synthetic profiles disclose provenance and do not invent owned assistive equipment",residents.All(x=>x.communicationProfile.sourceKind=="synthetic_preset"&&!x.communicationProfile.hearingAidAvailable&&!x.communicationProfile.glassesAvailable));
            resident.personalFacts[0].value="Quiet";residents[1].personality=resident.personality;residents[1].personalFacts[0].value="Cinema";
            check("Two people with the same personality can have different sourced preferences",resident.personality==residents[1].personality&&PersonalActivityPreference(resident,"Quiet")==12&&PersonalActivityPreference(residents[1],"Quiet")==0);
            resident.hunger=99;resident.personalFacts[1].value="PRIVATE_BACKGROUND_7139";
            check("A high hidden need creates no knowledge in uncontacted staff or family",KnownNeed(staff,resident,"Meal").state==CareNeedViewState.Unknown&&KnownNeed(family,resident,"Meal").state==CareNeedViewState.Unknown&&!Context(staff).Contains("PRIVATE_BACKGROUND_7139"));
            check("Researcher and observer dossiers expose different information",PersonalInformationDossier(resident.id,"RESEARCHER").Contains("PRIVATE_BACKGROUND_7139")&&!PersonalInformationDossier(resident.id,staff.id).Contains("PRIVATE_BACKGROUND_7139")&&!PersonalInformationDossier(resident.id,staff.id).Contains("研究者内部数值"));
            Together(resident,staff);RecordUncertainContact(resident,staff,"test-contact");
            check("Contact without a statement remains unknown rather than no-need",TrackedNeeds.All(k=>KnownNeed(staff,resident,k).state==CareNeedViewState.Unknown));
            bool interpreted=RecordObserverInterpretation(staff.id,resident.id,"Meal",CareNeedViewState.NoCurrentNeed,"观察者暂以为没有用餐需要",out _);
            check("An observer can be mistaken without mutating the resident or another observer",interpreted&&resident.hunger==99&&KnownNeed(staff,resident,"Meal").state==CareNeedViewState.NoCurrentNeed&&KnownNeed(other,resident,"Meal").state==CareNeedViewState.Unknown);
            var publicTask=CreateTask(resident,"Meal");
            check("An explicit request enters service immediately and updates subscribed staff only",publicTask!=null&&KnownNeed(staff,resident,"Meal").state==CareNeedViewState.Unmet&&KnownNeed(other,resident,"Meal").state==CareNeedViewState.Unmet&&KnownNeed(family,resident,"Meal").state==CareNeedViewState.Unknown&&!tasks.Any(t=>t.kind=="AssessSupport"||t.kind=="ClarifyNeed"));
            check("One public request does not reveal other private needs",KnownNeed(other,resident,"Hygiene").state==CareNeedViewState.Unknown);
            publicTask.executorId=staff.id;publicTask.caregiver=0;RecordPersonalFeedback(publicTask,"本人确认已满足",false);
            check("Feedback changes the recipient view and does not globally broadcast private confirmation",KnownNeed(staff,resident,"Meal").state==CareNeedViewState.Met&&KnownNeed(other,resident,"Meal").state==CareNeedViewState.Unmet&&resident.hunger==99);
            var copy=KnownNeed(staff,resident,"Meal");copy.cue="tampered";
            check("Returned knowledge is a copy rather than a mutable alias",KnownNeed(staff,resident,"Meal").cue!="tampered");
            RecordPersonalFeedback(publicTask,"未回应",false);
            check("No feedback records uncertainty instead of successful relief",KnownNeed(staff,resident,"Meal").state==CareNeedViewState.Unknown);

            NewCase();resident=residents[0];staff=caregivers[0];other=caregivers[1];LowNeeds(resident);resident.hunger=95;Together(resident,staff);
            resident.abilities.hearing=20;resident.abilities.speechClarity=20;resident.abilities.vision=85;resident.abilities.understanding=85;
            var intended=MakeResidentExpression(resident,staff,false);var ambiguous=ReceiveResidentExpression(resident,staff,intended,false);
            check("An expressed need can exist without its recipient knowing the intended kind",resident.privateExpressions.Last().intendedKind=="Meal"&&!ambiguous.understood&&ambiguous.perceivedKind==""&&ambiguous.perceivedState==CareNeedViewState.Unknown&&!ambiguous.text.Contains("Meal"));
            check("Staff context cannot read sender-only expression or unshared background",!Context(staff).Contains(intended.intendedText)&&!Context(staff).Contains(resident.history));
            resident.communicationProfile.preferredChannel=CareCommunicationChannel.Written;
            var supported=ReceiveResidentExpression(resident,staff,MakeResidentExpression(resident,staff,true),true);
            check("Readable written support can convey a need despite hearing and speech barriers",supported.understood&&supported.perceivedKind=="Meal"&&KnownNeed(staff,resident,"Meal").state==CareNeedViewState.Unmet);
            check("Sharing a preference requires contact and remains recipient-specific",VisiblePersonalFacts(staff,resident).Any(x=>x.key=="activity")&&VisiblePersonalFacts(other,resident).Count==0);
            var factCopy=VisiblePersonalFacts(staff,resident);factCopy[0].value="tampered";
            check("Visible fact copies cannot overwrite the subject's record",resident.personalFacts.All(x=>x.value!="tampered"));
            string previouslyHeard=VisiblePersonalFacts(staff,resident).First(x=>x.key=="activity").value;
            minute+=1;UpdatePersonalActivityPreference(resident.id,previouslyHeard=="Cinema"?"Quiet":"Cinema",out _);
            check("A later preference change does not silently rewrite another person's earlier knowledge",VisiblePersonalFacts(staff,resident).First(x=>x.key=="activity").value==previouslyHeard&&resident.personalFacts.First(x=>x.key=="activity").value!=previouslyHeard);
            SharePersonalFact(resident,staff,resident.id+":activity");
            var newlyHeard=VisiblePersonalFacts(staff,resident).First(x=>x.key=="activity");
            check("Re-sharing records the recipient's new acquisition time and the original source",newlyHeard.obtainedAt==minute&&newlyHeard.sourceKind.Contains("player_configuration")&&newlyHeard.value!=previouslyHeard);
            resident.abilities.vision=10;resident.communicationProfile.largePrint=false;
            check("Written support does not automatically succeed when the text is inaccessible",!ReceiveResidentExpression(resident,staff,MakeResidentExpression(resident,staff,true),true).understood);
            resident.abilities.vision=80;resident.abilities.understanding=90;resident.abilities.memory=20;resident.communicationProfile.extraResponseTime=false;
            check("A recorded need for more response time can affect supported understanding",!ReceiveResidentExpression(resident,staff,MakeResidentExpression(resident,staff,true),true).understood);
            resident.communicationProfile.extraResponseTime=true;
            check("Providing additional response time permits the supported reply",ReceiveResidentExpression(resident,staff,MakeResidentExpression(resident,staff,true),true).understood);
            var abilitiesBefore=JsonUtility.ToJson(resident.abilities);var tier=resident.careTier;var movement=resident.mobilitySupport;resident.usesWheelchair=true;
            var profile=JsonUtility.FromJson<CareCommunicationProfile>(JsonUtility.ToJson(resident.communicationProfile));profile.largePrint=true;
            string profileHash=PersonalProfilesHash();bool updated=UpdateCommunicationProfile(resident.id,profile,out _);profile.largePrint=false;
            check("Profile edits preserve abilities, wheelchair use, care tier and movement support",updated&&resident.usesWheelchair&&resident.careTier==tier&&resident.mobilitySupport==movement&&JsonUtility.ToJson(resident.abilities)==abilitiesBefore);
            check("Profile edits are copied, sourced, timestamped and included in configuration fingerprints",resident.communicationProfile.largePrint&&resident.communicationProfile.sourceKind=="player_configuration"&&resident.communicationProfile.assessedAt==minute&&PersonalProfilesHash()!=profileHash);
            string changedHash=PersonalProfilesHash();RecordUncertainContact(resident,other,"test-no-config-change");
            check("New observations are state changes rather than false configuration revisions",PersonalProfilesHash()==changedHash);

            NewCase();resident=residents[0];staff=caregivers[0];LowNeeds(resident);Together(resident,staff);resident.abilities=new CareAbilities();
            var clarification=AddScheduledTask(resident,"ClarifyNeed","询问当前帮助意向",2,4);CompleteClarification(resident,staff,clarification);
            check("A clear denial records one specific no-current-need view without erasing other unknowns",KnownNeed(staff,resident,"Meal").state==CareNeedViewState.NoCurrentNeed&&KnownNeed(staff,resident,"Hygiene").state==CareNeedViewState.Unknown&&resident.taskId<0);
            LowNeeds(resident);resident.hunger=50;CompleteClarification(resident,staff,clarification);
            check("An uncertain self-report does not become an automatic service request",KnownNeed(staff,resident,"Meal").state==CareNeedViewState.Unknown&&resident.taskId<0);
            resident.hunger=95;staff.position=map.staffArrival;int receiptsBefore=staff.informationReceipts.Count;CompleteClarification(resident,staff,clarification);
            check("Remote staff cannot receive a bedside reply or complete clarification by hidden ranking",staff.informationReceipts.Count==receiptsBefore&&resident.taskId<0);
            Together(resident,staff);resident.abilities.speechClarity=20;resident.communicationProfile.preferredChannel=CareCommunicationChannel.FaceToFace;CompleteClarification(resident,staff,clarification);
            check("Unresolved supported communication stays unresolved rather than claiming confirmation",resident.taskId<0&&!staff.informationReceipts.Last().understood);
            resident.communicationProfile.preferredChannel=CareCommunicationChannel.Written;CompleteClarification(resident,staff,clarification);
            check("An actually understood specific reply can create its matching public task",Task(resident.taskId)?.kind=="Meal");

            writeFiles=true;outputDirectory=Path.Combine(output,"information-save");SaveSnapshot("step1 sourced state");
            string file=Path.Combine(outputDirectory,"savegame.json"),savedId=resident.id,observerId=staff.id;
            string oldFacts=JsonUtility.ToJson(resident.personalFacts[0]);int sequence=resident.informationSequence;string savedRun=runId;
            bool restored=LoadPlayableSave(file,out var result);writeFiles=false;resident=residents.First(x=>x.id==savedId);staff=agents.First(x=>x.id==observerId);
            check("Playable saves restore independent knowledge, expression IDs, preferences and the feature switch",restored&&PersonalInformationEnabled&&resident.informationSequence==sequence&&JsonUtility.ToJson(resident.personalFacts[0])==oldFacts&&staff.informationReceipts.Count>0&&KnownNeed(staff,resident,"Meal").state==CareNeedViewState.Unmet);
            var bad=JsonUtility.FromJson<CareSaveGame>(File.ReadAllText(file));bad.snapshot.agents.First(x=>x.id==observerId).needAssessments[0].state=(CareNeedViewState)99;
            string invalidFile=Path.Combine(output,"invalid-view.json");File.WriteAllText(invalidFile,JsonUtility.ToJson(bad));string currentRun=runId;
            check("Invalid observation enums are rejected before the live run changes",!LoadPlayableSave(invalidFile,out result)&&runId==currentRun);
            bad=JsonUtility.FromJson<CareSaveGame>(File.ReadAllText(file));bad.snapshot.agents.First(x=>x.id==savedId).personalFacts[0].knownByIds.Add("MISSING_PERSON");File.WriteAllText(invalidFile,JsonUtility.ToJson(bad));
            check("Dangling personal-information identities are rejected before mutation",!LoadPlayableSave(invalidFile,out result)&&runId==currentRun);
            bad=JsonUtility.FromJson<CareSaveGame>(File.ReadAllText(file));bad.snapshot.agents.First(x=>x.id==savedId).informationSequence=0;File.WriteAllText(invalidFile,JsonUtility.ToJson(bad));
            check("Rolled-back expression identity counters cannot reuse recorded IDs",!LoadPlayableSave(invalidFile,out result)&&runId==currentRun);
            var args=Environment.GetCommandLineArgs();int legacyIndex=Array.IndexOf(args,"--carehome-step0-save");string legacyFile=legacyIndex>=0&&legacyIndex+1<args.Length?args[legacyIndex+1]:"";
            bool legacyLoaded=File.Exists(legacyFile)&&LoadPlayableSave(legacyFile,out result);writeFiles=false;
            check("A real step0 v3 save migrates unknown provenance without fabricating observations",legacyLoaded&&!PersonalInformationEnabled&&residents.All(x=>x.communicationProfile.sourceKind=="legacy_unknown"&&x.personalFacts.Count==0)&&agents.All(x=>x.needAssessments.Count==0));

            NewCase();var app=CreateHousingApplication();
            check("New applicants carry sourced support profiles and existing ability fields before entry",app!=null&&app.personalInformationVersion==1&&ValidInformationAbilities(app.abilities)&&app.communicationProfile.sourceKind=="synthetic_preset"&&app.personalFacts.Any(x=>x.key=="activity"));
            writeFiles=true;outputDirectory=Path.Combine(output,"applicant-save");SaveSnapshot("pending applicant information");bool appSave=LoadPlayableSave(Path.Combine(outputDirectory,"savegame.json"),out result);writeFiles=false;
            check("Waiting applicant information survives save and resume",appSave&&housingApplications.Any(x=>x.id==app.id&&x.personalInformationVersion==1&&x.personalFacts.Count==app.personalFacts.Count));
            app=housingApplications.First(x=>x.id==app.id);var bed=HousingOptions(app).FirstOrDefault(x=>x.eligible);
            bool reserved=bed!=null&&ReserveHousingBed(app,bed.bedId);if(reserved){app.arrivalAt=minute;StartHousingArrival(app);}
            var newcomer=agents.FirstOrDefault(x=>x.id==app.residentId);
            check("Actual arrival copies the assessed applicant information without mutable aliases",reserved&&newcomer!=null&&JsonUtility.ToJson(newcomer.abilities)==JsonUtility.ToJson(app.abilities)&&!ReferenceEquals(newcomer.communicationProfile,app.communicationProfile)&&!ReferenceEquals(newcomer.personalFacts[0],app.personalFacts[0]));
            foreach(var actor in agents)actor.nextDecision=100000;Advance(1);
            check("The information mechanism cannot change after the initial inputs freeze",!ConfigurePersonalInformation(false,out _)&&PersonalInformationEnabled);
            NewCase();resident=residents[0];staff=caregivers[0];family=LinkedFamilyForCheck(resident);LowNeeds(resident);resident.hunger=95;Together(resident,staff);
            resident.abilities=new CareAbilities();ReceiveResidentExpression(resident,staff,MakeResidentExpression(resident,staff,true),true);
            agents.Reverse();RebuildIdentityProjections();
            check("Reordering people preserves observer knowledge and personal fact identity",KnownNeed(staff,resident,"Meal").state==CareNeedViewState.Unmet&&VisiblePersonalFacts(staff,resident).Count>0&&KnownNeed(family,resident,"Meal").state==CareNeedViewState.Unknown);
            family.position=map.staffArrival;RecordFamilyInformation(resident,family,false);RecordFamilyInformation(resident,family,true);
            check("A booked visit or absent call cannot grant a family member remote private information",family.informationReceipts.Count==0&&family.personalFactReceipts.Count==0);
            Together(resident,family);RecordFamilyInformation(resident,family,false);
            check("Actual family contact grants only the statement and specifically shared facts",family.informationReceipts.Count==1&&KnownNeed(family,resident,"Meal").state==CareNeedViewState.Unmet&&KnownNeed(family,resident,"Hygiene").state==CareNeedViewState.Unknown&&VisiblePersonalFacts(family,resident).All(x=>x.key!="background"));
            check("Step1 registers its new numerical assumptions without claiming calibration",ParameterEvidence().Any(x=>x.id=="information.selfFeelingThreshold"&&x.calibrationStatus=="not_calibrated"));
            report.Add("API requests: "+ai.Requests);return passed&&ai.Requests==0;
        }
        CareAgent LinkedFamilyForCheck(CareAgent resident)=>families.First(x=>x.linkedResidentId==resident.id||x.linkedResident==residents.IndexOf(resident));
    }
}
