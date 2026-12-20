using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    // Opt-in automated check for the hidden standalone player. Normal play never creates this component.
    public sealed partial class CareHomeStandaloneCheck : MonoBehaviour
    {
        public static bool Enabled=>Array.IndexOf(Environment.GetCommandLineArgs(),"--carehome-check")>=0;
        readonly List<string> errors=new List<string>();
        void Log(string message,string stack,LogType kind){if(kind==LogType.Error||kind==LogType.Exception||kind==LogType.Assert)errors.Add(message);}
        IEnumerator Start()
        {
            var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"--carehome-output");
            if(index<0||index+1>=args.Length){Application.Quit(1);yield break;}
            string output=Path.GetFullPath(args[index+1]);Directory.CreateDirectory(output);
            Application.logMessageReceived+=Log;
            var sim=GetComponent<CareHomeSimulation>();sim.paused=true;sim.ai.forceLocal=true;
            sim.outputRootOverride=output;
            Screen.SetResolution(1600,900,false);
            if(Array.IndexOf(args,"--carehome-foundation-ui-review")>=0)
            {
                for(int page=0;page<3;page++){sim.PrepareFoundationUiReview(page);yield return null;yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,"foundation-ui-"+page+".png"));yield return new WaitForSeconds(.5f);}
                File.WriteAllLines(Path.Combine(output,"FoundationUiReview.txt"),new[]{"Rendered three Unity interface screenshots for visual inspection.","Scripted review scene; not an autonomous outcome.","Runtime errors: "+errors.Count});Application.Quit(errors.Count==0?0:1);yield break;
            }
            if(Array.IndexOf(args,"--carehome-foundation-check")>=0||Array.IndexOf(args,"--carehome-foundation-study")>=0)
            {
                var lines=new List<string>();bool ok=false;bool study=Array.IndexOf(args,"--carehome-foundation-study")>=0;
                try{ok=(study?sim.RunFoundationStudy(output,lines):sim.RunFoundationChecks(output,lines))&&errors.Count==0;}catch(Exception ex){lines.Add("FAIL: "+ex);}
                lines.Add("Runtime errors: "+errors.Count);lines.AddRange(errors);File.WriteAllLines(Path.Combine(output,study?"FoundationStudy.txt":"FoundationValidation.txt"),lines);Application.Quit(ok?0:1);yield break;
            }
            if(Array.IndexOf(args,"--carehome-step3-check")>=0)
            {
                var lines=new List<string>();bool ok=false;
                try{ok=sim.RunStepThreeChecks(output,lines)&&errors.Count==0;}catch(Exception ex){lines.Add("FAIL: "+ex);}
                lines.Add("Runtime errors: "+errors.Count);lines.AddRange(errors);File.WriteAllLines(Path.Combine(output,"StepThreeValidation.txt"),lines);
                Application.Quit(ok?0:1);yield break;
            }
            if(Array.IndexOf(args,"--carehome-step2-check")>=0)
            {
                var lines=new List<string>();bool ok=false;
                try{ok=sim.RunStepTwoChecks(output,lines)&&errors.Count==0;}catch(Exception ex){lines.Add("FAIL: "+ex);}
                lines.Add("Runtime errors: "+errors.Count);lines.AddRange(errors);File.WriteAllLines(Path.Combine(output,"StepTwoValidation.txt"),lines);
                Application.Quit(ok?0:1);yield break;
            }
            if(Array.IndexOf(args,"--carehome-step1-check")>=0)
            {
                var lines=new List<string>();bool ok=false;
                try{ok=sim.RunStepOneChecks(output,lines)&&errors.Count==0;}catch(Exception ex){lines.Add("FAIL: "+ex);}
                lines.Add("Runtime errors: "+errors.Count);lines.AddRange(errors);File.WriteAllLines(Path.Combine(output,"StepOneValidation.txt"),lines);
                Application.Quit(ok?0:1);yield break;
            }
            if(Array.IndexOf(args,"--carehome-step0-probe")>=0)
            {
                var probeLines=new List<string>();bool probeOk=false;
                try{probeOk=sim.RunBaselineProbe(output,probeLines)&&errors.Count==0;}catch(Exception ex){probeLines.Add("FAIL: "+ex);}
                probeLines.Add("Runtime errors: "+errors.Count);probeLines.AddRange(errors);
                File.WriteAllLines(Path.Combine(output,"BaselineProbe.txt"),probeLines);
                Application.Quit(probeOk?0:1);yield break;
            }
            if(Array.IndexOf(args,"--carehome-step0-check")>=0)
            {
                var stepLines=new List<string>();bool stepOk=false;
                try{stepOk=sim.RunStepZeroChecks(output,stepLines)&&errors.Count==0;}catch(Exception ex){stepLines.Add("FAIL: "+ex);}
                stepLines.Add("Runtime errors: "+errors.Count);stepLines.AddRange(errors);
                File.WriteAllLines(Path.Combine(output,"StepZeroValidation.txt"),stepLines);
                Application.Quit(stepOk?0:1);yield break;
            }
            if(Array.IndexOf(args,"--carehome-lifecycle-check")>=0)
            {
                var lines=new List<string>();bool ok=false;
                try{ok=sim.RunLifecycleChecks(output,lines)&&errors.Count==0;}catch(Exception ex){lines.Add("FAIL: "+ex);}
                lines.Add("Runtime errors: "+errors.Count);lines.AddRange(errors);File.WriteAllLines(Path.Combine(output,"LifecycleValidation.txt"),lines);
                Application.Quit(ok?0:1);yield break;
            }
            if(Array.IndexOf(args,"--carehome-severe-audit")>=0)
            {
                var audit=new List<string>();bool ok=sim.RunSevereAudit(audit)&&errors.Count==0;
                audit.Add("Runtime errors: "+errors.Count);audit.AddRange(errors);
                File.WriteAllLines(Path.Combine(output,"SevereAuditValidation.txt"),audit);
                Application.logMessageReceived-=Log;Application.Quit(ok?0:1);yield break;
            }
            if(Array.IndexOf(args,"--carehome-evidence-study")>=0)
            {
                yield return EvidenceStudy(sim,output);
                Application.logMessageReceived-=Log;Application.Quit(errors.Count==0?0:1);yield break;
            }
            if(Array.IndexOf(args,"--carehome-operations-check")>=0)
            {
                var evidence=new List<string>();bool evidencePassed=sim.RunHousingEvidenceChecks(evidence);
                File.WriteAllLines(Path.Combine(output,"HousingEvidenceValidation.txt"),evidence);
                sim.StartScenario(0,false,true);sim.paused=true;
                bool started=sim.housingOperations&&sim.residents.Count==18;
                var applicant=sim.CreateHousingApplication();
                var best=sim.HousingOptions(applicant).FirstOrDefault(x=>x.eligible);
                bool reserved=best!=null&&sim.ReserveHousingBed(applicant,best.bedId);
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                for(int i=0;i<240&&applicant.state!="在住";i++)sim.Advance(1);
                bool firstAdmission=applicant.state=="在住"&&sim.residents.Count==19&&
                    sim.families.Count==19&&sim.roomPlacements.Count==19;
                sim.StartScenario(0,false,true);sim.paused=true;
                var assisted=sim.CreateHousingApplication();
                assisted.careTier=CareTier.C;assisted.mobilitySupport=CareSupport.AssistOne;
                bool assistedReserved=sim.AutoReserveHousing(assisted);
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                bool sawEscort=false,reservedStaffIdle=true;float maxEscortGap=0;
                for(int i=0;i<260&&assisted.state!="在住";i++)
                {
                    sim.Advance(1);
                    if(assisted.state!="同行中")continue;
                    sawEscort=true;
                    var newcomer=sim.agents.FirstOrDefault(x=>x.id==assisted.residentId);
                    foreach(var staffId in assisted.staffIds)
                    {
                        var helper=sim.agents.First(x=>x.id==staffId);
                        maxEscortGap=Mathf.Max(maxEscortGap,Vector2.Distance(newcomer.position,helper.position));
                        reservedStaffIdle&=sim.Options(helper).Count==0&&helper.taskId<0;
                    }
                }
                bool assistedAdmission=assistedReserved&&assisted.state=="在住"&&sawEscort&&reservedStaffIdle&&maxEscortGap<3.5f&&
                    sim.occupancyRecords.Any(x=>x.residentId==assisted.residentId&&x.policyVersion==1);
                sim.StartScenario(0,false,true);sim.paused=true;
                var beds=new HashSet<string>();bool reservedSix=true;
                for(int i=0;i<6;i++)
                {
                    var candidate=sim.CreateHousingApplication();candidate.singleRoomRequired=false;candidate.acceptsShared=true;
                    reservedSix&=sim.AutoReserveHousing(candidate)&&beds.Add(candidate.bedId);
                }
                var overflow=sim.CreateHousingApplication();overflow.singleRoomRequired=false;overflow.acceptsShared=true;
                bool waitingList=reservedSix&&beds.Count==6&&!sim.AutoReserveHousing(overflow)&&overflow.state=="候补";
                sim.StartScenario(0,false,true);sim.paused=true;
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                for(int i=0;i<181;i++)sim.Advance(1);
                bool scheduled=sim.housingApplications.Any(x=>x.state=="已预留"||x.state=="接人中"||
                    x.state=="同行中"||x.state=="在住");
                sim.StartScenario(0,false,true);sim.paused=true;
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                var elder=sim.residents[0];elder.hunger=90;sim.Advance(1);
                var need=sim.needEpisodes.FirstOrDefault(x=>x.residentId==elder.id&&x.kind=="Meal"&&x.relieved<0);
                bool hiddenNeed=need!=null&&need.firstReported<0;
                var meal=sim.CreateTask(elder,"Meal");
                bool reportedNeed=need!=null&&need.firstReported>=0&&need.taskIds.Contains(meal.id);
                bool claimed=meal!=null&&sim.caregivers.Concat(sim.nurses).Concat(new[]{sim.careLead}).Any(x=>sim.Claim(x,meal));
                bool earlyEffect=false;
                for(int i=0;i<100&&meal!=null&&meal.state!=CareTaskState.AwaitingFeedback;i++)
                {
                    sim.Advance(1);
                    if(meal.state!=CareTaskState.AwaitingFeedback&&elder.hunger<89)earlyEffect=true;
                }
                var phases=sim.workIntervals.Where(x=>meal!=null&&x.taskId==meal.id).ToArray();
                bool confirmed=meal!=null&&meal.state==CareTaskState.AwaitingFeedback&&
                    sim.TryApplyChoice(elder,"CONFIRM_"+meal.id);
                bool needChain=hiddenNeed&&reportedNeed&&need.firstContact>=0&&need.firstService>=0&&
                    need.relieved>=need.firstService&&need.reliefSource=="员工到场服务"&&
                    confirmed&&need.confirmed>=need.firstService;
                bool workflow=claimed&&confirmed&&!earlyEffect&&needChain&&
                    new[]{"行走到场","准备","直接照护","收尾与记录"}.All(x=>phases.Any(p=>p.phase==x))&&
                    phases.All(x=>x.to>=x.from&&x.source.Contains("游戏流程假设"));
                sim.StartScenario(0,false,true);sim.paused=true;
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                var recheckResident=sim.residents[0];recheckResident.hunger=90;sim.Advance(1);
                var recheckNeed=sim.needEpisodes.First(x=>x.residentId==recheckResident.id&&x.kind=="Meal"&&x.relieved<0);
                float originalNeedTime=recheckNeed.emerged;
                var recheckTask=sim.CreateTask(recheckResident,"Meal");
                bool recheckClaimed=sim.caregivers.Concat(sim.nurses).Concat(new[]{sim.careLead}).Any(x=>sim.Claim(x,recheckTask));
                for(int i=0;i<100&&recheckTask.state!=CareTaskState.AwaitingFeedback;i++)sim.Advance(1);
                bool firstServiceReached=recheckClaimed&&recheckTask.state==CareTaskState.AwaitingFeedback&&recheckNeed.relieved>=0;
                bool recheckRequested=firstServiceReached&&sim.TryApplyChoice(recheckResident,"RECHECK_"+recheckTask.id);
                var recheckMetrics=sim.Metrics();
                bool recheckOpen=recheckRequested&&recheckTask.state==CareTaskState.Waiting&&
                    recheckNeed.awaitingResolution&&recheckNeed.relieved<0&&recheckNeed.confirmed<0&&
                    recheckNeed.emerged==originalNeedTime&&recheckMetrics.needsOpen>0&&
                    recheckMetrics.needsAwaitingRecheck>0;
                bool secondClaimed=recheckOpen&&sim.caregivers.Concat(sim.nurses).Concat(new[]{sim.careLead}).Any(x=>sim.Claim(x,recheckTask));
                for(int i=0;i<100&&recheckTask.state!=CareTaskState.AwaitingFeedback;i++)sim.Advance(1);
                bool recheckConfirmed=secondClaimed&&recheckTask.state==CareTaskState.AwaitingFeedback&&
                    sim.TryApplyChoice(recheckResident,"CONFIRM_"+recheckTask.id);
                bool recheckLedger=recheckOpen&&recheckConfirmed&&recheckNeed.serviceAttempts==2&&
                    recheckNeed.relieved>=recheckNeed.lastService&&recheckNeed.confirmed>=recheckNeed.lastService&&
                    !recheckNeed.awaitingResolution;
                sim.StartScenario(0,false,true);sim.paused=true;
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                var unresolvedResident=sim.residents[0];unresolvedResident.hunger=90;sim.Advance(1);
                var unresolvedNeed=sim.needEpisodes.First(x=>x.residentId==unresolvedResident.id&&x.kind=="Meal"&&x.relieved<0);
                var unresolvedTask=sim.CreateTask(unresolvedResident,"Meal");
                bool secondNegative=true;
                for(int attempt=0;attempt<2;attempt++)
                {
                    secondNegative&=unresolvedTask!=null&&sim.caregivers.Concat(sim.nurses).Concat(new[]{sim.careLead})
                        .Any(x=>sim.Claim(x,unresolvedTask));
                    for(int i=0;i<100&&unresolvedTask!=null&&unresolvedTask.state!=CareTaskState.AwaitingFeedback;i++)sim.Advance(1);
                    secondNegative&=unresolvedTask!=null&&unresolvedTask.state==CareTaskState.AwaitingFeedback&&
                        sim.TryApplyChoice(unresolvedResident,"RECHECK_"+unresolvedTask.id);
                }
                bool stillUnresolved=secondNegative&&unresolvedTask.state==CareTaskState.Completed&&
                    unresolvedNeed.awaitingResolution&&unresolvedNeed.relieved<0&&unresolvedNeed.confirmed<0;
                var followupTask=stillUnresolved?sim.CreateTask(unresolvedResident,"Meal"):null;
                bool followupClaimed=followupTask!=null&&sim.caregivers.Concat(sim.nurses).Concat(new[]{sim.careLead})
                    .Any(x=>sim.Claim(x,followupTask));
                for(int i=0;i<100&&followupTask!=null&&followupTask.state!=CareTaskState.AwaitingFeedback;i++)sim.Advance(1);
                bool unresolvedCanRecover=stillUnresolved&&followupClaimed&&followupTask.state==CareTaskState.AwaitingFeedback&&
                    sim.TryApplyChoice(unresolvedResident,"CONFIRM_"+followupTask.id)&&
                    unresolvedNeed.relieved>=unresolvedNeed.lastService&&unresolvedNeed.confirmed>=unresolvedNeed.lastService&&
                    unresolvedNeed.serviceAttempts==3;
                sim.StartScenario(0,false,true);sim.paused=true;
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                var recoveryResident=sim.residents[0];var recoveryTask=sim.CreateTask(recoveryResident,"Meal");
                bool recoveryClaimed=sim.caregivers.Concat(sim.nurses).Concat(new[]{sim.careLead}).Any(x=>sim.Claim(x,recoveryTask));
                for(int i=0;i<80&&recoveryTask.state!=CareTaskState.Serving;i++)sim.Advance(1);
                bool servingBeforeLoss=recoveryClaimed&&recoveryTask.state==CareTaskState.Serving;
                if(servingBeforeLoss){recoveryTask.executorId="missing-executor";recoveryTask.caregiver=-1;sim.Advance(1);}
                bool lostExecutorRecovered=servingBeforeLoss&&
                    (recoveryTask.state==CareTaskState.Waiting||recoveryTask.state==CareTaskState.Travelling)&&
                    recoveryTask.executorId!="missing-executor"&&recoveryResident.taskId==recoveryTask.id;
                sim.StartScenario(0,false,true);sim.paused=true;
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                var away=sim.residents[0];away.hunger=85;away.nextRound=sim.minute;
                away.position=sim.map.rooms.First(x=>x.kind=="Cinema").servicePoint;away.body.position=away.position;
                sim.Advance(1);
                var emptyRound=sim.tasks.FirstOrDefault(x=>x.kind=="Round"&&x.resident==0);
                bool roundClaimed=emptyRound!=null&&sim.caregivers.Concat(sim.nurses).Concat(new[]{sim.careLead})
                    .Any(x=>sim.Claim(x,emptyRound));
                for(int i=0;i<100&&emptyRound!=null&&emptyRound.state!=CareTaskState.Completed;i++)sim.Advance(1);
                bool emptyRoomNoContact=roundClaimed&&emptyRound.state==CareTaskState.Completed&&
                    !sim.tasks.Any(x=>x.source=="round_contact:T"+emptyRound.id||x.source=="round_ambiguous:T"+emptyRound.id)&&
                    !sim.needEpisodes.Any(x=>x.residentId==away.id&&x.firstContact>=0);
                sim.StartScenario(0,false,true);sim.paused=true;
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                var moved=sim.residents[0];moved.hunger=90;
                var remoteMeal=sim.CreateTask(moved,"Meal");
                bool remoteClaimed=sim.caregivers.Concat(sim.nurses).Concat(new[]{sim.careLead})
                    .Any(x=>sim.Claim(x,remoteMeal));
                moved.position=sim.map.rooms.First(x=>x.kind=="Cinema").servicePoint;moved.body.position=moved.position;
                for(int i=0;i<100&&remoteMeal.missedContacts==0;i++)sim.Advance(1);
                bool noRemoteService=remoteClaimed&&remoteMeal.missedContacts>0&&moved.hunger>=90&&
                    sim.needEpisodes.Where(x=>x.residentId==moved.id&&x.kind=="Meal")
                        .All(x=>x.firstService<0);
                sim.StartScenario(0,false,true);sim.paused=true;
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                var familyResident=sim.residents[0];var family=sim.families[0];
                familyResident.loneliness=80;
                var social=sim.CreateTask(familyResident,"Social");
                family.visiting=true;family.visitUntil=sim.minute+90;
                family.position=sim.map.rooms.First(x=>x.id==familyResident.roomId).servicePoint;
                familyResident.position=sim.map.rooms.First(x=>x.kind=="Cinema").servicePoint;
                bool remoteHelpRejected=!sim.TryApplyChoice(family,"HELP_"+social.id);
                familyResident.position=sim.map.personSlots.First(x=>x.bedId==familyResident.bedId).position;
                bool localHelpAccepted=sim.TryApplyChoice(family,"HELP_"+social.id);
                familyResident.position=sim.map.rooms.First(x=>x.kind=="Cinema").servicePoint;
                sim.Advance(1);
                bool interruptedHelp=remoteHelpRejected&&localHelpAccepted&&family.taskId<0&&
                    social.state!=CareTaskState.Completed&&social.state!=CareTaskState.AwaitingFeedback&&
                    social.source=="family_visit_interrupted"&&social.executorId!=family.id&&
                    familyResident.loneliness>=80;
                bool deep=Array.IndexOf(args,"--carehome-deep-check")>=0;
                sim.StartScenario(2,false,true);sim.paused=true;
                if(deep)
                {
                    sim.writeFiles=true;
                    sim.outputDirectory=Path.Combine(output,"archive-run",sim.runId);
                    Directory.CreateDirectory(sim.outputDirectory);
                }
                for(int i=0;i<(deep?20160:3000);i++)sim.Advance(1);
                bool boundedLedger=sim.workIntervals.Count<=1200&&
                    sim.workIntervals.Where(x=>x.to<0).GroupBy(x=>x.staffId).All(x=>x.Count()==1);
                int archivedBatches=deep?Directory.GetFiles(sim.outputDirectory,"work-intervals-*.jsonl").Length:0;
                bool longRun=sim.residents.Count<=24&&sim.residents.Count>=19&&
                    sim.residents.Select(x=>x.bedId).Distinct().Count()==sim.residents.Count&&
                    sim.families.Count==sim.residents.Count&&sim.phones.Count==sim.residents.Count&&
                    sim.careDevices.All(x=>x.resident>=0&&x.resident<sim.residents.Count)&&
                    sim.housingApplications.Any(x=>x.state=="在住")&&sim.AllPositionsWalkable()&&boundedLedger&&
                    (!deep||archivedBatches>0&&File.Exists(Path.Combine(sim.outputDirectory,"snapshot.json"))&&
                        File.Exists(Path.Combine(sim.outputDirectory,"needs.jsonl")))&&
                    sim.escorts.All(x=>x.staffIds.All(id=>sim.agents.Any(a=>a.id==id&&a.v2EscortSessionId==x.sessionId)));
                yield return new WaitForSecondsRealtime(2);
                bool passed=evidencePassed&&started&&reserved&&firstAdmission&&assistedAdmission&&waitingList&&scheduled&&workflow&&
                    recheckLedger&&unresolvedCanRecover&&lostExecutorRecovered&&
                    emptyRoomNoContact&&noRemoteService&&interruptedHelp&&longRun&&
                    sim.ai.Requests==0&&errors.Count==0;
                var lines=new List<string>{"STANDALONE DYNAMIC HOUSING "+DateTime.Now.ToString("s"),
                    "Started 18: "+started,"Reserved: "+reserved,"First admission: "+firstAdmission,
                    "Assisted admission: "+assisted.state,"Saw escort: "+sawEscort,"Reserved staff unavailable to other tasks: "+reservedStaffIdle,
                    "Max escort gap: "+maxEscortGap.ToString("F1"),
                    "Six unique reservations and overflow waitlist: "+waitingList,"Scheduled application auto-assigned: "+scheduled,
                    "Phased meal service and staff intervals: "+workflow,
                    "Need onset → report → contact → service → relief → feedback: "+needChain,
                    "Empty room does not create contact: "+emptyRoomNoContact,
                    "Care task cannot remotely reduce a moved resident's need: "+noRemoteService,
                    "Remote family help rejected; interrupted help requeued: "+interruptedHelp+
                    " (remote="+remoteHelpRejected+", local="+localHelpAccepted+", state="+social.state+
                    ", source="+social.source+", familyTask="+family.taskId+", loneliness="+familyResident.loneliness.ToString("F1")+")",
                    (deep?"Fourteen-day":"Two-day")+" live operating simulation: "+longRun,"Applications: "+sim.housingApplications.Count,
                    "Residents: "+sim.residents.Count,"Families: "+sim.families.Count,
                    "Placements: "+sim.roomPlacements.Count,"Recent work intervals: "+sim.workIntervals.Count,
                    "Bounded work ledger: "+boundedLedger,"Archived work batches: "+archivedBatches,
                    "Need episodes: "+sim.needEpisodes.Count,"Recheck ledger: "+recheckLedger,
                    "Repeated negative feedback remains open and can recover: "+unresolvedCanRecover,
                    "Lost executor recovery: "+lostExecutorRecovered+" (claimed="+recoveryClaimed+
                    ", serving="+servingBeforeLoss+", state="+recoveryTask.state+
                    ", executor="+recoveryTask.executorId+", remaining="+recoveryTask.remaining.ToString("F1")+
                    ", duration="+recoveryTask.duration.ToString("F1")+", residentTask="+recoveryResident.taskId+")",
                    "Errors: "+errors.Count,
                    passed?"PASS: New resident arrived at a manual bed with bound records.":"FAIL: Dynamic housing runtime check failed."};
                lines.AddRange(errors);
                File.WriteAllLines(Path.Combine(output,"HousingStandaloneValidation.txt"),lines);
                Application.logMessageReceived-=Log;Application.Quit(passed?0:1);yield break;
            }
            bool pilotCheck=Array.IndexOf(args,"--carehome-pilot-check")>=0;
            bool nightCheck=!pilotCheck&&Array.IndexOf(args,"--carehome-night-check")>=0;
            if(pilotCheck)sim.StartPilotScenario();else sim.StartScenario(2,false,false);
            sim.paused=true;
            for(int i=0;i<(pilotCheck?240:nightCheck?1030:455);i++)sim.Advance(1);
            yield return new WaitForSecondsRealtime(3);
            sim.map.FitMap();
            CaptureMap(sim,Path.Combine(output,"StandaloneMapPreview.png"));
            if(sim.RenderedGuiFrames>0)ScreenCapture.CaptureScreenshot(Path.Combine(output,"StandalonePreview.png"));
            yield return new WaitForSecondsRealtime(2);
            var report=new List<string>{"STANDALONE CHECK "+DateTime.Now.ToString("s"),"Mode: "+(pilotCheck?"pilot":nightCheck?"overnight":"day"),"Rendered GUI frames: "+sim.RenderedGuiFrames,"API requests: "+sim.ai.Requests,
                "Completed rounds: "+sim.roundsCompleted,"Completed visits: "+sim.visitsCompleted,"Observed signals: "+sim.signals.Count,"Verified signals: "+sim.signalsVerified,
                "Nurse assessments: "+sim.tasks.Count(x=>x.kind=="AssessSupport"&&x.state==CareTaskState.Completed),
                "Two-person services: "+sim.tasks.Count(x=>x.requiredStaff==2&&x.state==CareTaskState.Completed)+" / requested "+sim.tasks.Count(x=>x.requiredStaff==2)+" / active "+sim.tasks.Count(x=>x.requiredStaff==2&&x.state!=CareTaskState.Completed&&x.state!=CareTaskState.Cancelled),
                "Environment signals: "+sim.signals.Count(x=>x.kind=="temperature_deviation"),
                "Night rounds: "+sim.tasks.Count(x=>x.kind=="Round"&&x.state==CareTaskState.Completed&&x.completed>=1320),
                "Night nurse decisions: "+sim.records.Count(x=>x.agentId=="N02"&&x.minute>=1200),
                "Room mix: "+sim.map.rooms.Count(x=>x.kind=="Resident"&&x.capacity==1)+" single / "+sim.map.rooms.Count(x=>x.kind=="Resident"&&x.capacity==2)+" double",
                "Placed residents: "+sim.roomPlacements.Count+" / weekly activities: "+sim.weekActivities.Count,
                "Activity bookings / arrivals / completions: "+sim.weekActivities.Sum(x=>x.booked.Count)+" / "+
                    sim.weekActivities.Sum(x=>x.attended.Count)+" / "+sim.weekActivities.Sum(x=>x.completed.Count),
                "Under-covered weekly shifts: "+sim.UncoveredShiftCount(),
                "Event-triggered decisions: "+sim.records.Count(x=>x.trigger=="新任务"||x.trigger=="设备线索"||x.trigger=="交接窗口"||x.trigger=="探访预约"),
                "Pilot F02 call: "+(pilotCheck?sim.families[1].lastCall.ToString("F0"):"n/a")};
            report.AddRange(sim.tasks.Where(x=>x.requiredStaff==2).Select(x=>"TEAM T"+x.id+" "+x.kind+" "+x.state+" primary="+x.executorId+" partner="+x.partnerId));
            bool fullPass=sim.initialized&&sim.loadedPartOneParameters&&sim.agents.Count==62&&sim.nurses.Count==2&&sim.careLead!=null&&
                sim.residents.Count(x=>x.careTier==CareTier.A)==8&&sim.residents.Count(x=>x.careTier==CareTier.B)==10&&sim.residents.Count(x=>x.careTier==CareTier.C)==6&&
                sim.tasks.Any(x=>x.state==CareTaskState.Completed)&&sim.roundsCompleted>0&&sim.visitsCompleted>0&&
                sim.signals.Count>0&&sim.signalsVerified>0&&sim.tasks.Any(x=>x.kind=="AssessSupport"&&x.state==CareTaskState.Completed)&&
                (!nightCheck||sim.tasks.Any(x=>x.requiredStaff==2&&x.state==CareTaskState.Completed))&&
                sim.map.rooms.Count(x=>x.kind=="Resident"&&x.capacity==1)==12&&sim.map.rooms.Count(x=>x.kind=="Resident"&&x.capacity==2)==6&&
                sim.roomPlacements.Count==24&&sim.weekActivities.Count>=21&&sim.UncoveredShiftCount()>0&&
                (!nightCheck||sim.weekActivities.Sum(x=>x.completed.Count)>0)&&
                sim.signals.Any(x=>x.kind=="temperature_deviation")&&sim.records.Any(x=>x.trigger=="新任务"||x.trigger=="设备线索")&&(!nightCheck||
                    sim.tasks.Any(x=>x.kind=="Round"&&x.state==CareTaskState.Completed&&x.completed>=1320)&&sim.records.Any(x=>x.agentId=="N02"&&x.minute>=1200))&&
                sim.ai.Requests==0&&errors.Count==0&&File.Exists(Path.Combine(output,"StandaloneMapPreview.png"));
            bool pilotPass=sim.initialized&&sim.loadedPartOneParameters&&sim.pilotMode&&sim.agents.Count==14&&sim.residents.Count==6&&
                sim.caregivers.Count==2&&sim.nurses.Count==1&&sim.families.Count==2&&sim.careLead!=null&&
                sim.residents.Count(x=>x.careTier==CareTier.A)==2&&sim.residents.Count(x=>x.careTier==CareTier.B)==2&&sim.residents.Count(x=>x.careTier==CareTier.C)==2&&
                sim.visitsCompleted>0&&sim.families[1].lastCall>=900&&sim.roundsCompleted>0&&sim.ai.Requests==0&&errors.Count==0&&
                File.Exists(Path.Combine(output,"StandaloneMapPreview.png"));
            bool pass=pilotCheck?pilotPass:fullPass;
            report.Add(pass?"PASS: Standalone starts and completes autonomous tasks without API calls or runtime errors.":"FAIL: Standalone runtime verification failed.");
            report.Add(sim.RenderedGuiFrames>0?"PASS: UI received Repaint events.":"SKIP: Windows suppresses UI Repaint in a hidden window; final on-screen layout was not visually verified.");report.AddRange(errors);
            File.WriteAllLines(Path.Combine(output,"StandaloneValidation.txt"),report);
            Application.logMessageReceived-=Log;Application.Quit(pass?0:1);
        }
        static void CaptureMap(CareHomeSimulation sim,string path)
        {
            var camera=sim.map.mapCamera;var rect=camera.rect;var oldTarget=camera.targetTexture;var oldActive=RenderTexture.active;
            var target=new RenderTexture(1600,1000,24);var picture=new Texture2D(1600,1000,TextureFormat.RGB24,false);
            try
            {
                camera.rect=new Rect(0,0,1,1);camera.targetTexture=target;camera.Render();RenderTexture.active=target;
                picture.ReadPixels(new Rect(0,0,1600,1000),0,0);picture.Apply();File.WriteAllBytes(path,picture.EncodeToPNG());
            }
            finally{camera.rect=rect;camera.targetTexture=oldTarget;RenderTexture.active=oldActive;target.Release();Destroy(target);Destroy(picture);}
        }
    }
}
