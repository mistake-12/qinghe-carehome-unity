using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public bool RunFoundationChecks(string output,List<string> report)
        {
            bool passed=true;Action<string,bool> check=(name,ok)=>{report.Add((ok?"PASS: ":"FAIL: ")+name);passed&=ok;};ai.forceLocal=true;outputRootOverride=Path.Combine(output,"runs");
            void NewCase(){writeFiles=false;seed=260930;studyPopulation=18;StartScenario(0,false,true);ConfigurePersonalInformation(true,out _);ConfigureExperimentControls(false,true,out _);ConfigureCommitmentModel(true,out _);ConfigureFoundation(true,out _);foreach(var a in agents){a.nextDecision=1000000;a.actionUntil=0;}nextMetric=nextAssessment=nextHandover=nextLifeEvent=nextEnvironmentMinute=1000000;}
            void Together(CareAgent a,CareAgent b){a.position=Home(a).servicePoint;b.position=a.position;if(a.body)a.body.position=a.position;if(b.body)b.body.position=b.position;a.abilities=new CareAbilities();b.abilities=new CareAbilities();a.actionUntil=b.actionUntil=0;a.route.Clear();b.route.Clear();}
            NewCase();var a=residents[0];var b=residents[1];Together(a,b);b.abilities.hearing=10;float af=a.friendship[1],bf=b.friendship[0];
            SharedExperience(a,b,"TEST-1","真实会面");
            check("Foundation mode suppresses compulsory wishes without retroactive penalties",FoundationEnabled&&!LegacyWishesEnabled&&wishesCompleted==0);
            check("Actual interaction allows asymmetric understanding and relationship change",foundation.experiences.Count==2&&foundation.experiences.First(e=>e.observerId==a.id).understood&&!foundation.experiences.First(e=>e.observerId==b.id).understood&&a.friendship[1]>af&&b.friendship[0]==bf);
            float after=a.friendship[1];SharedExperience(a,b,"TEST-1","真实会面");
            check("Replaying an experience cannot give repeated relation gains",foundation.experiences.Count==2&&a.friendship[1]==after);
            a.friendship[1]=0;CaptureStableReferences();RebuildIdentityProjections();
            check("Stable relation records override stale compatibility arrays",a.friendship[1]==after);
            CaptureStableReferences();residents.Reverse();RebuildIdentityProjections();
            check("Reordering residents preserves directed identity and values",a.friendship[residents.IndexOf(b)]==after&&Relation(b,a.id,"company",40)==40);
            check("An outsider receives no private social experience",!FoundationContext(residents.First(x=>x!=a&&x!=b)).Contains("TEST-1"));
            b.abilities.hearing=90;for(int i=2;i<=5;i++)SharedExperience(a,b,"TEST-"+i,"真实会面");SetRelation(a,b,"company",60);SetRelation(b,a,"company",60);
            check("An earned invitation is a legal option",CanInviteCircle(a,b)&&Options(a).Any(o=>o.id=="FD_INVITE_"+b.id));
            bool invited=TryApplyChoice(a,"FD_INVITE_"+b.id);var invitation=foundation.invitations.Last();var circle=foundation.circles.Last();
            check("An invitation does not automatically add the other resident",invited&&circle.members.Count==1&&!circle.members.Contains(b.id));
            check("Explicit consent forms the private circle",TryApplyChoice(b,"FD_ACCEPT_"+invitation.id)&&circle.members.Contains(b.id)&&circle.members.Count==2);
            check("A resident can leave without deleting past experience",TryApplyChoice(b,"FD_EXIT_"+circle.id)&&!circle.members.Contains(b.id)&&foundation.experiences.Count>=6);

            NewCase();a=residents[0];b=residents[1];Together(a,b);var phone=Phone(a);phone.owned=true;phone.online=true;phone.battery=100;phone.skill=20;phone.nextUse=0;
            check("Low device skill exposes actual assistance rather than an instant skill bonus",Options(a).Any(o=>o.id=="FD_DEVICE_"+a.id)&&TryApplyChoice(a,"FD_DEVICE_"+a.id)&&phone.skill==20);
            var task=Task(a.taskId);var staff=caregivers.First(s=>MayServe(s,task));Together(a,staff);Claim(staff,task);
            for(int i=0;i<80&&task.state!=CareTaskState.Completed;i++){foreach(var actor in agents)actor.nextDecision=1000000;Advance(1);}
            check("Device help takes real staff travel and service before improving skill",task.state==CareTaskState.Completed&&task.arrived>=0&&phone.skill==30&&a.taskId<0);
            CompleteTask(task);check("Replaying device service cannot duplicate learning",phone.skill==30);

            NewCase();a=residents[0];staff=caregivers[0];Together(a,staff);var room=Facility("Cinema");a.abilities.understanding=60;a.mobilitySupport=CareSupport.Prompt;
            var session=weekActivities.First();session.roomId=room.id;session.booked.Add(a.id);session.state="已发布";
            check("Being physically able to travel does not imply familiarity with a destination",!KnowsPlace(a,room.id)&&Options(a).Any(o=>o.id=="FD_ORIENT_"+room.id));
            TryApplyChoice(a,"FD_ORIENT_"+room.id);task=Task(a.taskId);staff=caregivers.First(s=>MayServe(s,task));Together(a,staff);a.abilities.understanding=60;Claim(staff,task);
            for(int i=0;i<80&&task.state!=CareTaskState.Completed;i++){foreach(var actor in agents)actor.nextDecision=1000000;Advance(1);}
            check("A route explanation becomes known only after real understood help",KnowsPlace(a,room.id)&&foundation.places.Any(p=>p.sourceId=="T"+task.id));
            check("The spatial dossier covers every public facility with route and assistance information",SpatialFoundationDossier(a.id).Contains(room.title)&&SpatialFoundationDossier(a.id).Contains("路径"));

            NewCase();a=residents[0];b=residents[1];Together(a,b);session=weekActivities.First();session.state="进行中";session.attended.Add(a.id);a.v2SessionId=session.id;
            var participation=new CareParticipation{residentId=a.id,sessionId=session.id,mode="旁观",activeMinutes=25,joined=minute};foundation.participation.Add(participation);float lonely=a.loneliness;
            FoundationParticipation(a,session);
            check("Presence alone is not active participation or an automatic mood reward",participation.settled&&participation.outcome.Contains("旁观")&&a.loneliness==lonely);
            participation.settled=false;participation.mode="参与";FoundationParticipation(a,session);
            check("Chosen participation can produce a separate personal experience",participation.settled&&participation.outcome.Contains("实际参与")&&a.loneliness<lonely);
            lonely=a.loneliness;FoundationParticipation(a,session);check("Participation settlement is idempotent",a.loneliness==lonely);

            NewCase();a=residents[0];var family=families.First(f=>LinkedResident(f)==a);Together(a,family);a.abilities.hearing=10;FamilyFoundationContact(family,a,"CALL-TEST-1");
            check("A connected but ununderstood family exchange cannot authorize a rating",!family.visitObserved&&family.observedRating<0);
            check("Family contact records each actual hearing outcome rather than treating phone contact as text",foundation.experiences.Any(e=>e.observerId==a.id&&e.sourceId=="CALL-TEST-1"&&!e.understood));
            a.abilities.hearing=90;FamilyFoundationContact(family,a,"CALL-TEST-2");
            check("Understood family contact produces a sourced local impression",family.visitObserved&&foundation.experiences.Any(e=>e.observerId==family.id&&e.sourceId=="CALL-TEST-2"));
            check("Adjustment has independent orientation connection and agency dimensions",foundation.adjustment.Any(x=>x.residentId==a.id&&x.connection>=0&&x.orientation>=0&&x.agency>=0));

            var application=HousingProfile(a);var rule=new HousingRule{id="KNOWN-TEST",attribute="Communication",threshold=0,target="KnownPeer",weight=3};housingRules.Add(rule);
            var options=HousingOptions(application).Where(o=>o.eligible).ToArray();
            check("Known-peer housing rules do not invent acquaintances or hidden future locations",options.Length>0&&options.All(o=>o.costs.Any(c=>c.ruleId==rule.id&&c.cost==0&&c.label.Contains("无本人已知"))));
            check("Communication support is distinct from care tier in the housing rule editor",HousingRuleAttributes.Contains("CommunicationSupport")&&HousingRuleTargets.Contains("KnownPeer"));

            var data=new CareSurveyDataset{source="SYNTHETIC-CHECK",population="synthetic only",synthetic=true,events=new List<CareSurveyEvent>{new CareSurveyEvent{id="E1",anonymousId="A1",modelId=a.id,group="support",kind="reply",source="synthetic fixture",started=1,ended=5,split="train"},new CareSurveyEvent{id="E2",anonymousId="A1",modelId=a.id,group="support",kind="reply",source="synthetic fixture",started=2,ended=-1,censored=true,split="holdout"}}};
            string datasetPath=Path.Combine(output,"synthetic-survey.json");File.WriteAllText(datasetPath,JsonUtility.ToJson(data,true));
            check("Survey import retains provenance, units and censored holdout events",ImportSurveyDataset(datasetPath,out var status)&&foundation.datasets.Single().events[1].censored&&SurveySummary().Contains("holdout"));
            check("Importing the same source twice cannot double its weight",!ImportSurveyDataset(datasetPath,out status)&&foundation.datasets.Count==1);
            data.source="INVALID";data.events[0].ended=-1;File.WriteAllText(datasetPath,JsonUtility.ToJson(data));check("An unmarked negative duration is rejected before mutation",!ImportSurveyDataset(datasetPath,out status)&&foundation.datasets.Count==1);

            writeFiles=true;outputDirectory=Path.Combine(output,"foundation-save");SaveSnapshot("Foundation pending records");writeFiles=false;string savePath=Path.Combine(outputDirectory,"savegame.json"),aid=a.id;int count=foundation.experiences.Count;
            bool loaded=LoadPlayableSave(savePath,out status);writeFiles=false;
            report.Add("Restore detail: "+status);check("A version 7 restart retains social experiences place knowledge and survey provenance",loaded&&FoundationEnabled&&foundation.experiences.Count==count&&foundation.datasets.Count==1&&Person(aid)!=null);
            string good=File.ReadAllText(savePath),bad=Path.Combine(output,"invalid-foundation.json"),current=runId;
            bool Reject(Action<CareSaveGame> mutate){var s=JsonUtility.FromJson<CareSaveGame>(good);mutate(s);File.WriteAllText(bad,JsonUtility.ToJson(s));return !LoadPlayableSave(bad,out status)&&runId==current;}
            check("An unknown social identity is rejected before replacing the current run",Reject(s=>s.snapshot.foundation.experiences[0].otherId="MISSING"));
            check("Invalid relationship sensitivity is rejected before replacing the current run",Reject(s=>s.snapshot.foundation.relationshipRate=-1));
            check("A disabled dependency cannot orphan the foundation mechanism",Reject(s=>s.controls.commitmentsEnabled=false));
            check("Invalid place references are rejected before replacing the current run",Reject(s=>s.snapshot.foundation.places[0].roomId="MISSING"));
            check("Unknown foundation schemas are rejected before replacing the current run",Reject(s=>s.foundationSchemaVersion=99));
            check("Survey provenance is validated again during restore",Reject(s=>s.snapshot.foundation.datasets[0].events[0].ended=-100));
            check("Duplicate directed relation keys are rejected during restore",Reject(s=>{var r=s.snapshot.agents.First(x=>x.role==CareRole.Resident&&x.relations.Count>0);r.relations.Add(r.relations[0]);}));
            var args=Environment.GetCommandLineArgs();int idx=Array.IndexOf(args,"--carehome-step3-save");string legacy=idx>=0&&idx+1<args.Length?args[idx+1]:"";
            loaded=File.Exists(legacy)&&LoadPlayableSave(legacy,out status);writeFiles=false;
            check("A real v6 checkpoint keeps stage3 without fabricated social history",loaded&&CommitmentModelEnabled&&!FoundationEnabled&&foundation.experiences.Count==0);
            check("Foundation parameters are explicitly uncalibrated",ParameterEvidence().Count(p=>p.id.StartsWith("foundation.")&&p.calibrationStatus=="not_calibrated")==6);
            report.Add("API requests: "+ai.Requests);return passed&&ai.Requests==0;
        }
        public void PrepareFoundationUiReview(int page)
        {
            if(page==0)
            {writeFiles=false;studyPopulation=18;StartScenario(0,false,true);ConfigurePersonalInformation(true,out _);ConfigureExperimentControls(false,true,out _);ConfigureCommitmentModel(true,out _);ConfigureFoundation(true,out _);paused=true;var a=residents[0];var b=residents[1];a.position=Home(a).servicePoint;b.position=a.position;for(int i=0;i<4;i++)SharedExperience(a,b,"UI-DEMO-"+i,"观察演示");OpenFoundationWindow(a);}
            else if(page==1){showFoundationWindow=false;OpenCommitmentWindow(residents[0]);}
            else {showFoundationWindow=showCommitmentWindow=false;panel=6;}
        }

        public bool RunFoundationStudy(string output,List<string> report)
        {
            var rows=new List<string>{"seed,condition,minute,completed,waiting,meanWait,loneliness,unresolvedPromises,socialExperiences,privateCircles,staffMinutes,apiRequests"};
            foreach(int testSeed in new[]{260930,260931})foreach(string condition in new[]{"base","hearing_support","handover_off","relationship_half"})
            {
                writeFiles=false;seed=testSeed;studyPopulation=18;StartScenario(0,false,true);ConfigurePersonalInformation(true,out _);ConfigureExperimentControls(false,true,out _);ConfigureCommitmentModel(true,out _);ConfigureFoundation(true,out _);ai.forceLocal=true;
                foundation.handoversEnabled=condition!="handover_off";foundation.relationshipRate=condition=="relationship_half"?.5f:1;
                if(condition=="hearing_support")foreach(var r in residents){r.communicationProfile.hearingAidAvailable=true;r.communicationProfile.sourceKind="synthetic_intervention";}
                for(int i=0;i<1440;i++)Advance(1);
                var m=Metrics();rows.Add(string.Join(",",new[]{testSeed.ToString(),condition,minute.ToString("F0"),m.completed.ToString(),m.waiting.ToString(),m.meanWait.ToString("F2",System.Globalization.CultureInfo.InvariantCulture),m.meanLoneliness.ToString("F2",System.Globalization.CultureInfo.InvariantCulture),commitments.Count(CommitmentOpen).ToString(),foundation.experiences.Count.ToString(),foundation.circles.Count(c=>c.members.Count>=2).ToString(),staffMinuteLedger.Sum(s=>s.minutes).ToString("F0"),ai.Requests.ToString()}));
                outputDirectory=Path.Combine(output,testSeed+"-"+condition);writeFiles=true;SaveSnapshot("one day synthetic mechanism comparison");writeFiles=false;report.Add("PASS: "+testSeed+" / "+condition+" completed one day; no external API");
            }
            File.WriteAllLines(Path.Combine(output,"foundation-comparison.csv"),rows);report.Add("Scope: 8 synthetic one-day runs; internal comparisons only; no real-world calibration or efficacy inference.");return ai.Requests==0;
        }
    }
}
