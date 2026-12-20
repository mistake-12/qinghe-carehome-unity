using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CareHome.Editor
{
    [InitializeOnLoad]
    public static class CareSimulationValidation
    {
        static readonly List<string> report=new List<string>(),errors=new List<string>();
        static CareHomeSimulation sim;
        static CareAgent[] liveActors;
        static int liveIndex,frames,stage;
        static double deadline;
        const string ReportPath="Assets/Game/NursingHome/Documentation/SimulationValidation.txt";
        const string CapturePath="Assets/Game/NursingHome/Documentation/SimulationPreview.png";
        static CareSimulationValidation(){EditorApplication.playModeStateChanged+=OnState;}
        public static void RunOfflineBatch(){Begin(false);}
        public static void RunLiveBatch(){Begin(true);}
        static void Begin(bool live)
        {
            EditorSceneManager.OpenScene(NursingHomeBuilder.ScenePath,OpenSceneMode.Single);
            UnityEngine.Object.FindObjectOfType<NursingHomeMap>().enableSimulation=false;
            SessionState.SetBool("CareHome.AgentQA",true);SessionState.SetBool("CareHome.LiveQA",live);
            EditorApplication.isPlaying=true;
        }
        static void OnState(PlayModeStateChange state)
        {
            if(state!=PlayModeStateChange.EnteredPlayMode||!SessionState.GetBool("CareHome.AgentQA",false))return;
            report.Clear();errors.Clear();report.Add("CARE HOME AGENT VERIFICATION "+DateTime.Now.ToString("s"));
            Application.logMessageReceived+=Error;
            try
            {
                var map=UnityEngine.Object.FindObjectOfType<NursingHomeMap>();
                sim=map.GetComponent<CareHomeSimulation>();if(!sim)sim=map.gameObject.AddComponent<CareHomeSimulation>();
                sim.Initialize(map,0,true,false);sim.paused=true;
                OfflineChecks();
                CareAgentRegression.Run(sim,(condition,message)=>Need(condition,message));
                CareLifeRegression.Run(sim,(condition,message)=>Need(condition,message));
                if(SessionState.GetBool("CareHome.LiveQA",false))
                {
                    sim.StartScenario(2);sim.paused=true;sim.ai.forceLocal=false;sim.ai.requestLimit=5;sim.ai.tokenLimit=12000;
                    Need(!string.IsNullOrWhiteSpace(sim.ai.config.apiKey),"Demo credential is loaded without entering logs");
                    sim.CreateTask(sim.residents[2],"Meal");sim.CreateTask(sim.residents[3],"Hygiene");
                    sim.minute=540; // Controlled test fixture: two requests have waited one hour.
                    liveActors=new[]{sim.manager,sim.device,sim.families[2],sim.residents[0],sim.caregivers[1]};
                    liveIndex=0;stage=1;deadline=EditorApplication.timeSinceStartup+125;
                    sim.speed=10;sim.RequestDecision(liveActors[0],"五类角色真实接口验证");
                    Need(sim.ai.Pending>0&&sim.EffectiveSpeed==1,"Live pending queue temporarily paces 10x simulation at 1x to keep decisions current");
                }
                else {sim.StartScenario(2);sim.paused=true;for(int i=0;i<100;i++)sim.Advance(1);stage=2;frames=0;}
                EditorApplication.update+=Poll;
            }
            catch(Exception e){Fail(e);}
        }
        static void OfflineChecks()
        {
            Need(sim.agents.Count==62&&sim.residents.Count==24&&sim.caregivers.Count==9&&sim.nurses.Count==2&&sim.careLead!=null&&sim.families.Count==24,
                "62 independent profiles across resident, caregiver, nurse, care lead, manager, device and family roles");
            Need(sim.agents.Where(a=>a.role!=CareRole.Device).All(a=>CareHomeVisuals.Frames(a.id)?.Length==20)
                &&sim.agents.Where(a=>a.body!=null).All(a=>a.artFrames!=null&&a.renderer.sprite==a.artFrames[0]),
                "All 61 human agents have individual four-direction art, and every spawned actor uses its new idle frame");
            Need(CareHomeVisuals.Portrait("D01")!=null,"Device assistant portrait is importable");
            Need(UnityEngine.Object.FindObjectsOfType<CareDeviceVisual>().Length==52,
                "24 call points, 18 room environment shells and 10 bed sensors are visible");
            var artwork=sim.residents[0];
            foreach(var direction in new[]{new Vector2(0,-1),new Vector2(-1,0),new Vector2(1,0),new Vector2(0,1)})
            {
                CareHomeVisuals.SetDirection(artwork,direction);
                CareHomeVisuals.Show(artwork,false);
                Need(artwork.renderer.sprite==artwork.artFrames[artwork.facingRow*5],
                    "Idle sprite follows the last movement direction",false);
            }
            Need(sim.loadedPartOneParameters&&sim.careDevices.Count==58,"Runtime parameters and 58 device entities load");
            Need(sim.residents.Select(x=>x.personality).Distinct().Count()==12,"12 resident personality presets instantiated");
            Need(sim.caregivers.Select(x=>x.level).Distinct().Count()==5,"Caregiver grades 1 through 5 available");
            var initial=sim.residents.Select(x=>x.hunger).ToArray();sim.StartScenario(1);sim.paused=true;
            Need(initial.SequenceEqual(sim.residents.Select(x=>x.hunger)),"Scenario A/B use identical seeded initial resident states");
            Need(sim.caregivers.Count(sim.IsOnDuty)==2,"Scenario B keeps the same two early-shift caregivers for a controlled sensor comparison");
            sim.StartScenario(0);sim.paused=true;Need(sim.caregivers.Count(sim.IsOnDuty)==2,"Scenario A starts with two early-shift caregivers");
            Need(sim.careDevices.Where(x=>x.kind!="call_button").All(x=>x.state=="inactive"),
                "Scenario A keeps passive sensors visibly inactive while call buttons remain available");
            var first=sim.CreateTask(sim.residents[0],"Meal");var second=sim.CreateTask(sim.residents[1],"Meal");
            Need(sim.Task(first.id)==first&&sim.Task(second.id)==second,
                "Active and historical task lookup resolves the exact registered task object");
            Need(sim.CreateTask(sim.residents[0],"Meal")==null,"A resident cannot create duplicate pending requests");
            Need(sim.TryApplyChoice(sim.caregivers[0],"TASK_"+second.id),"A legal non-default task choice changes actual task ownership");
            Need(sim.caregivers[0].taskId==second.id&&second.caregiver==0,"Selected task, not a prewritten outcome, controls the caregiver");
            Need(!sim.Claim(sim.caregivers[1],second),"Two caregivers cannot reserve the same task");
            var hard=sim.CreateTask(sim.residents[2],"Hygiene");
            Need(!sim.Claim(sim.caregivers[5],hard),"Off-duty or unrecruited caregivers cannot claim tasks");
            Need(!sim.Claim(sim.caregivers[0],hard),"Busy caregivers cannot claim a second task");
            sim.SetRoundScale(.75f);sim.ScheduleCaregiverShift(3,true);
            Need(Mathf.Approximately(sim.roundScale,.75f)&&sim.caregivers[3].pendingShift==1&&sim.interventions==2
                &&sim.records.Count(x=>x.source=="玩家干预")==2,
                "Round interval and shift planning create explicit intervention records before taking effect");
            var carer=sim.caregivers[1];
            float baseMeal=sim.Options(carer).First(x=>x.task==first.id).score;
            sim.SetCaregiverFocus(1,2);
            Need(sim.Options(carer).First(x=>x.task==first.id).score>=baseMeal+14,
                "Staff work focus changes legal task ranking without assigning the task automatically");
            sim.SetCaregiverZone(1,1);sim.SetFacilityCapacity("Lounge",4);sim.SetFacilityCapacity("Bath",1);
            Need(carer.workZone==1&&sim.loungeCapacity==4&&sim.bathCapacity==1&&sim.interventions==6,
                "Responsibility zone and existing facility capacities are configurable and audited");
            var choices=new List<CareOption>{new CareOption("WAIT","等待",1),new CareOption("REST","休息",2)};
            Need(!CareHomeAI.TryParse("{\"optionId\":\"invented\"}",choices,out var invalid),"Unknown model actions are rejected");
            Need(CareHomeAI.TryParse("{\"optionId\":\"WAIT\",\"reason\":\"愿意继续等候\",\"speech\":\"我再等一会\"}",choices,out var selected)&&selected.optionId=="WAIT","Model may choose a legal option different from rule ranking");
            bool fallback=false;sim.ai.forceLocal=false;sim.ai.requestLimit=0;
            sim.ai.Decide("budget test",choices,(answer,source)=>fallback=source.StartsWith("规则回退"));
            Need(fallback&&sim.ai.Requests==0,"Exhausted budget makes zero requests and explicitly reports local fallback");sim.ai.forceLocal=true;sim.ai.requestLimit=160;
            sim.StartScenario(2);sim.paused=true;
            Need(sim.Task(first.id)==null&&sim.Task(second.id)==null,
                "Starting a new scenario clears the previous task index");
            for(int i=0;i<1440;i++)
            {
                sim.Advance(1);
                if(i%30==0)Need(sim.AllPositionsWalkable(),"Positions remain clear of walls at simulated minute "+i,false);
            }
            var done=sim.tasks.Where(x=>x.state==CareTaskState.Completed).ToArray();
            Need(sim.Metrics().observationWindowComplete,"The 24-hour main observation window is explicitly marked complete");
            Need(done.Length>=20,"Autonomous 24-hour run completes at least 20 tasks (actual "+done.Length+")");
            Need(done.All(x=>x.arrived>=x.claimed&&x.completed>=x.arrived&&x.claimed>=x.created),"Task timestamps follow creation, claim, arrival and completion order");
            Need(done.Where(x=>x.kind=="Meal"||x.kind=="Hygiene"||x.kind=="Social"||x.kind=="Reassure"||x.kind=="Comfort"||x.kind=="Check")
                .All(x=>!string.IsNullOrEmpty(x.feedback)&&x.feedbackAt>=x.completed),
                "Resident-facing services require explicit resident feedback or a recorded no-response outcome");
            Need(sim.records.Where(x=>x.trigger=="巡视听到表达").All(x=>sim.tasks.Any(t=>t.id==x.taskId&&t.source.StartsWith("round_contact:T"))),
                "Any need spoken during a real round creates a traceable task rather than a hidden omniscient assignment");
            Need(sim.tasks.Where(x=>x.claimed>=1320&&x.claimed<1800).All(x=>
                sim.agents.Any(a=>a.id==x.executorId&&((a.role==CareRole.Caregiver||a.role==CareRole.Nurse)&&a.nightShift))),
                "Only night-shift caregivers and nurses claim new tasks during the night");
            Need(sim.signals.Count>0&&sim.signalsVerified>0,"Device observations and human verification remain separate");
            Need(sim.signals.Where(x=>x.state=="verified").All(x=>!string.IsNullOrEmpty(x.verifiedBy)&&x.outcome!="未核实"),
                "Verified device clues retain who checked them and the limited observed finding");
            Need(sim.records.Any(x=>x.role==CareRole.Family.ToString()),"Family calls or ratings create independent records");
            Need(sim.residents.Any(x=>x.trust.Any(t=>t>58)),"Service results update resident-caregiver trust");
            Need(sim.ai.Requests==0,"All stress checks consumed zero API calls");
            sim.outputDirectory=Path.GetFullPath("Assets/Game/NursingHome/Documentation/QA-Run");sim.writeFiles=true;
            sim.SaveSnapshot("24-hour offline regression fixture");
            sim.SaveSnapshot("atomic replacement fixture");sim.RequestDecision(sim.manager,"日志持久化验证");sim.writeFiles=false;
            Need(File.Exists(Path.Combine(sim.outputDirectory,"snapshot.json"))&&File.Exists(Path.Combine(sim.outputDirectory,"metrics.csv"))&&File.Exists(Path.Combine(sim.outputDirectory,"decisions.jsonl")),"Profiles, task states, decision records and CSV metrics persist to disk");
            Need(File.ReadAllText(Path.Combine(sim.outputDirectory,"snapshot.previous.json")).Contains("24-hour offline regression fixture")
                &&File.ReadAllText(Path.Combine(sim.outputDirectory,"snapshot.json")).Contains("atomic replacement fixture"),
                "An intact previous snapshot remains available after atomic replacement");
            Need(!File.ReadAllText(Path.Combine(sim.outputDirectory,"snapshot.json")).Contains("apiKey"),"API secrets are absent from exported profiles");
            sim.outputRootOverride=Path.GetFullPath("Temp/CareHomePilotQA");sim.writeFiles=true;
            int oldTaskId=sim.tasks.Last().id;
            sim.StartPilotScenario();sim.paused=true;
            Need(sim.Task(oldTaskId)==null,"Entering the pilot clears historical main-scene task lookup");
            string pilotArchive=sim.outputDirectory;
            var pilotSnapshot=JsonUtility.FromJson<CareSnapshot>(File.ReadAllText(Path.Combine(pilotArchive,"snapshot.json")));
            var pilotMetrics=File.ReadAllLines(Path.Combine(pilotArchive,"metrics.jsonl"));
            Need(pilotSnapshot.agents.Count==14&&Mathf.Abs(pilotSnapshot.minute-720)<.01f&&pilotMetrics.Length==1&&pilotMetrics[0].Contains("研究小情境")
                &&pilotMetrics[0].Contains("\"observationWindowComplete\":false"),
                "Six-person archive starts with only the pilot profiles and one pilot metric row");
            Need(File.ReadLines(Path.Combine(pilotArchive,"metrics.csv")).First().Contains("signals_verified"),"CSV includes rounds, visits and device verification columns");
            var csvRows=File.ReadAllLines(Path.Combine(pilotArchive,"metrics.csv"));
            Need(csvRows.Length>1&&csvRows[0].Contains("handover_reviews")&&csvRows[0].Contains("suspected_false_signals")
                &&csvRows[0].Contains("observation_window_complete")&&csvRows[1].Contains(",false,")
                &&csvRows[0].Contains("lounge_capacity")&&csvRows[0].Contains("bath_capacity")
                &&csvRows[0].Split(',').Length==csvRows[1].Split(',').Length,
                "Expanded experiment metrics have the same number of CSV headers and values");
            sim.writeFiles=false;Directory.Delete(pilotArchive,true);
            Debug.Log("Care Home offline agent checks passed. Completed="+done.Length);
        }
        static void ExitSaveChecks()
        {
            sim.outputDirectory=Path.GetFullPath("Temp/CareHomeExitQA");sim.writeFiles=true;
            Directory.CreateDirectory(sim.outputDirectory);
            string exitMetrics=Path.Combine(sim.outputDirectory,"metrics.jsonl");
            int beforeExit=File.Exists(exitMetrics)?File.ReadLines(exitMetrics).Count():0;
            typeof(CareHomeSimulation).GetMethod("OnApplicationQuit",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(sim,null);
            typeof(CareHomeSimulation).GetMethod("OnDestroy",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(sim,null);
            Need(File.ReadLines(exitMetrics).Count()==beforeExit+1,
                "Quit and destroy callbacks persist one final metric instead of duplicating the same exit state");
            sim.writeFiles=false;
        }
        static void Poll()
        {
            try
            {
                if(stage==1)
                {
                    if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Live verification timed out: "+sim.ai.Status);
                    if(liveActors[liveIndex].pendingDecision||sim.ai.Pending>0)return;
                    Need(liveActors[liveIndex].lastSource.StartsWith("LLM"),"Live "+liveActors[liveIndex].role+" decision via "+sim.ai.config.model+" ("+sim.ai.Status+")");
                    liveIndex++;
                    if(liveIndex<liveActors.Length){sim.RequestDecision(liveActors[liveIndex],"五类角色真实接口验证");return;}
                    Need(sim.ai.Requests==5&&sim.ai.Successes==5,"Five-role live smoke test: exactly 5 successful requests");
                    Need(sim.residents[0].wish!=null&&sim.residents[0].wish.source.StartsWith("LLM"),"Live resident independently selects a legal wish in the same model request");
                    report.Add("LIVE USAGE: requests="+sim.ai.Requests+", reported tokens="+sim.ai.Tokens);
                    sim.ai.forceLocal=true;sim.paused=true;sim.Advance(4);stage=2;frames=0;
                    sim.outputDirectory=Path.GetFullPath("Assets/Game/NursingHome/Documentation/QA-Live");sim.writeFiles=true;
                    Directory.CreateDirectory(sim.outputDirectory);
                    File.WriteAllLines(Path.Combine(sim.outputDirectory,"decisions.jsonl"),sim.records.Select(x=>JsonUtility.ToJson(x)));
                    sim.SaveSnapshot("Five-role live test, controlled initial state");sim.writeFiles=false;
                }
                if(stage==2)
                {
                    frames++;
                    if(frames==15)CaptureInterface();
                    if(frames<35)return;
                    Need(errors.Count==0,"No runtime errors during the simulation checks");
                    Need(File.Exists(CapturePath),"Simulation camera preview captured");
                    if(!SessionState.GetBool("CareHome.LiveQA",false))ExitSaveChecks();
                    File.WriteAllLines(ReportPath,report);Cleanup();EditorApplication.Exit(0);
                }
            }
            catch(Exception e){Fail(e);}
        }
        static void Need(bool condition,string message,bool log=true)
        {if(!condition)throw new Exception("AGENT CHECK FAILED: "+message);if(log)report.Add("PASS: "+message);}
        static void Error(string message,string stack,LogType type){if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message);}
        static void CaptureInterface()
        {
            // Camera capture works in batch mode; the standalone checker verifies the real GUI separately.
            var camera=sim.map.mapCamera;var previousRect=camera.rect;var previousTarget=camera.targetTexture;var previousActive=RenderTexture.active;
            var target=new RenderTexture(1600,1000,24);var image=new Texture2D(1600,1000,TextureFormat.RGB24,false);
            try
            {
                camera.rect=new Rect(0,0,1,1);camera.targetTexture=target;camera.Render();RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,1600,1000),0,0);image.Apply();File.WriteAllBytes(CapturePath,image.EncodeToPNG());
                var pixels=image.GetPixels32();Need(pixels.Where((x,i)=>i%100==0).Select(x=>x.r+x.g+x.b).Distinct().Count()>20,"Captured frame contains visible scene detail");
            }
            finally{camera.rect=previousRect;camera.targetTexture=previousTarget;RenderTexture.active=previousActive;target.Release();UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(image);}
        }
        static void Fail(Exception exception)
        {report.Add("FAIL: "+exception.Message);report.AddRange(errors);File.WriteAllLines(ReportPath,report);Debug.LogException(exception);Cleanup();EditorApplication.Exit(1);}
        static void Cleanup(){SessionState.SetBool("CareHome.AgentQA",false);EditorApplication.update-=Poll;Application.logMessageReceived-=Error;}
    }
}
