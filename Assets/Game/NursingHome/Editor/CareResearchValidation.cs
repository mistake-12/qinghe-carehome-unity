using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CareHome.Editor
{
    [InitializeOnLoad]
    public static class CareResearchValidation
    {
        static readonly List<string> report=new List<string>(),errors=new List<string>();
        static CareHomeSimulation sim;
        static double deadline;
        static string Output=>Path.GetFullPath("../research-pilot-results");
        static CareResearchValidation(){EditorApplication.playModeStateChanged+=OnState;}
        public static void RunOfflineBatch()=>Begin(false);
        public static void RunLiveBatch()=>Begin(true);
        static void Begin(bool live)
        {
            EditorSceneManager.OpenScene(NursingHomeBuilder.ScenePath,OpenSceneMode.Single);
            UnityEngine.Object.FindObjectOfType<NursingHomeMap>().enableSimulation=false;
            SessionState.SetBool("CareHome.ResearchQA",true);SessionState.SetBool("CareHome.ResearchLive",live);
            EditorApplication.isPlaying=true;
        }
        static void Check(bool condition,string message)
        {if(!condition)throw new Exception(message);report.Add("PASS: "+message);}
        static void Error(string message,string stack,LogType type)
        {if(type==LogType.Exception||type==LogType.Error||type==LogType.Assert)errors.Add(message);}
        static void OnState(PlayModeStateChange state)
        {
            if(state!=PlayModeStateChange.EnteredPlayMode||!SessionState.GetBool("CareHome.ResearchQA",false))return;
            report.Clear();errors.Clear();Directory.CreateDirectory(Output);Application.logMessageReceived+=Error;
            report.Add("NEED VISIBILITY PILOT "+DateTime.UtcNow.ToString("s"));
            try
            {
                CoreChecks();
                var map=UnityEngine.Object.FindObjectOfType<NursingHomeMap>();
                sim=map.GetComponent<CareHomeSimulation>();if(!sim)sim=map.gameObject.AddComponent<CareHomeSimulation>();
                sim.Initialize(map,0,true,false);sim.paused=true;
                foreach(ResearchPolicy policy in Enum.GetValues(typeof(ResearchPolicy)))
                {
                    sim.BeginResearch(policy,false);sim.paused=true;sim.researchOutput=Path.Combine(Output,"policy-"+policy);
                    for(int i=0;i<20000&&!sim.research.finished;i++)
                    {
                        sim.AdvanceResearch(.25f);
                        if(!sim.AllPositionsWalkable())throw new Exception("Research actor crossed an obstacle.");
                        if(sim.research.phase=="接触")
                            if(Vector2.Distance(sim.caregivers[0].position,sim.residents[sim.research.target].position)>.06f)throw new Exception("Caregiver perceived room before actual arrival.");
                    }
                    var m=sim.research.Metrics();
                    Check(sim.research.finished&&m.duration==240,"Map-integrated "+policy+" completes 4 simulated hours");
                    Check(m.staffMinutes<=240.01f&&m.staffMinutes>=m.travelMinutes+m.askingMinutes+m.serviceMinutes-.01f,"Travel, asking and service fit one caregiver's time budget");
                    Check(sim.agents.Count(a=>a.body&&a.body.gameObject.activeSelf)==4,"Research mode shows exactly three residents and one caregiver");
                    Check(sim.research.residents.All(r=>r.contacts>=1),"All three residents retain routine rounds even without requests");
                    report.Add("RESULT "+policy+": "+JsonUtility.ToJson(m));sim.ExportResearch();
                    Check(File.Exists(Path.Combine(sim.researchOutput,"research.json"))&&File.Exists(Path.Combine(sim.researchOutput,"metrics.csv")),"Research truth, decision contexts and CSV metrics exported");
                    Check(!File.ReadAllText(Path.Combine(sim.researchOutput,"research.json")).Contains("apiKey"),"Exports contain no API configuration");
                }
                sim.StartScenario(0);sim.paused=true;
                Check(sim.research==null&&sim.residents.Count==24&&sim.agents.Count(a=>a.body&&a.body.gameObject.activeSelf)==36,"Returning restores 24 residents, 9 caregivers, 2 nurses and the care lead");
                CareAgentRegression.Run(sim,Check);CareLifeRegression.Run(sim,Check);
                Check(sim.ai.Requests==0,"All rule comparisons and existing regressions made zero API requests");
                if(SessionState.GetBool("CareHome.ResearchLive",false))
                {
                    sim.ai.forceLocal=false;sim.ai.config.enabled=true;
                    Check(!string.IsNullOrWhiteSpace(sim.ai.config.apiKey),"Live fixture has a credential (value omitted)");
                    sim.ai.requestLimit=8;sim.ai.tokenLimit=16000;sim.researchRequestLimit=8;
                    sim.BeginResearch(ResearchPolicy.AskDuringRounds,true);sim.paused=true;sim.researchOutput=Path.Combine(Output,"live-smoke");
                    deadline=EditorApplication.timeSinceStartup+210;EditorApplication.update+=Poll;
                }
                else Finish();
            }
            catch(Exception e){Fail(e);}
        }
        static void Run(CareResearchSession session)
        {
            for(int i=0;i<20000&&!session.finished;i++)
            {
                if(session.pending!=null){var p=session.pending;if(!session.Accept(p.ticket,CareHomeAI.LocalChoice(p.options),"规则基线"))throw new Exception("Legal action rejected.");}
                else session.Step(.25f);
            }
            if(!session.finished)throw new Exception("Pure research engine stalled.");
        }
        static void CoreChecks()
        {
            var s=new CareResearchSession(ResearchPolicy.Reactive);string context=s.CaregiverContext(2);
            s.residents[2].privateGoal="PRIVATE_SENTINEL";s.residents[2].need=ResearchNeed.Blanket;
            Check(context==s.CaregiverContext(2)&&!s.CaregiverContext(2).Contains("PRIVATE_SENTINEL"),"Changing hidden needs does not change caregiver context");
            var options=s.InterpretationOptions(2).Select(o=>o.id+"="+o.score).ToArray();s.residents[2].need=ResearchNeed.Company;
            Check(options.SequenceEqual(s.InterpretationOptions(2).Select(o=>o.id+"="+o.score)),"Caregiver legal actions and fallback scores do not leak hidden needs");
            s.Step(.25f);var pending=s.pending;
            Check(!s.Accept(pending.ticket,new CareChoice{optionId="INVENTED"},"test")&&s.pending==pending,"Illegal response is rejected without losing the decision");
            Check(s.Accept(pending.ticket,CareHomeAI.LocalChoice(pending.options),"规则基线")&&!s.Accept(pending.ticket,CareHomeAI.LocalChoice(pending.options),"test"),"A decision ticket can be applied only once");
            s.Step(.25f);pending=s.pending;s.Cancel();Check(!s.Accept(pending.ticket,CareHomeAI.LocalChoice(pending.options),"test"),"Cancelled sessions reject late responses");
            s=new CareResearchSession(ResearchPolicy.Reactive);
            for(int i=0;i<3;i++){s.Step(.25f);pending=s.pending;s.Accept(pending.ticket,CareHomeAI.LocalChoice(pending.options),"规则基线");}
            Check(s.residents[1].gestureVisible&&!s.residents[1].requestPending&&s.residents[1].observed=="尚未接触","Unseen gestures do not appear in a central task board");
            bool sawStarted=false,sawWrong=false,sawConfirmation=false;
            for(int i=0;i<20000&&!s.finished;i++)
            {
                if(s.pending!=null)
                {
                    pending=s.pending;
                    if(pending.kind=="confirmation"&&pending.resident==2&&s.residents[2].fulfilledAt<0)
                    {sawConfirmation=true;Check(!pending.options.Any(o=>o.id=="YES"),"Unmet need cannot receive a fabricated positive confirmation");}
                    s.Accept(pending.ticket,CareHomeAI.LocalChoice(pending.options),"规则基线");
                }
                else s.Step(.25f);
                if(s.phase=="服务"&&s.target==0&&s.residents[0].fulfilledAt<0)sawStarted=true;
                if(s.wrongServices>0&&s.residents[2].fulfilledAt<0)sawWrong=true;
            }
            Check(sawStarted,"Starting or promising service does not fulfill a need");
            Check(sawWrong&&sawConfirmation,"Wrong service consumes work but does not fulfill the underlying need");
            Check(s.residents[1].fulfilledAt>=0&&s.residents[1].expressedAt<0,"Routine observation can fulfill an unspoken need");
            Check(s.residents[0].confirmedAt>=s.residents[0].fulfilledAt&&s.residents[0].fulfilledAt>=s.residents[0].discoveredAt,"Discovery, actual service and confirmation retain separate ordered timestamps");
            s=new CareResearchSession(ResearchPolicy.Reactive);
            for(int i=0;i<2000&&s.phase!="服务";i++)
            {if(s.pending!=null){pending=s.pending;s.Accept(pending.ticket,CareHomeAI.LocalChoice(pending.options),"规则基线");}else s.Step(.25f);}
            Check(s.phase=="服务"&&s.target==0,"Boundary fixture reaches an actual service");
            s.elapsed=239;s.remaining=1;s.Step(1);
            Check(s.finished&&s.residents[0].fulfilledAt==240&&s.residents[0].confirmedAt<0,"Service ending exactly at 240 minutes completes without inventing confirmation");
            var with=new CareResearchSession(ResearchPolicy.Reactive);var without=new CareResearchSession(ResearchPolicy.Reactive,260930,false);
            foreach(var v in new[]{with,without})for(int i=0;i<4;i++)v.residents[0].memories.Add(new ResearchMemory{caregiver=v.caregiver,eventText="MEMORY_SENTINEL",outcome="实际未解决",effect=-1});
            Check(CareHomeAI.LocalChoice(with.ExpressionOptions(0,false)).optionId!=CareHomeAI.LocalChoice(without.ExpressionOptions(0,false)).optionId,"Past experiences change expression choices; ablation removes that influence");
            Check(!without.ResidentContext(0,"test").Contains("MEMORY_SENTINEL"),"Experience ablation also removes private histories from model prompts");
            s=new CareResearchSession(ResearchPolicy.AskDuringRounds);s.residents[0].need=ResearchNeed.None;s.residents[0].privateGoal="没有当前需求";Run(s);
            Check(s.Metrics().needs==2&&s.residents[0].fulfilledAt<0,"No need is not classified as unmet need");
            s=new CareResearchSession(ResearchPolicy.AskDuringRounds);s.ResolveExternally(1,"家属");Run(s);
            Check(s.residents[1].provider=="家属"&&s.residents[1].fulfilledAt==0,"Family-resolved needs count as fulfilled without inventing caregiver service");
            foreach(ResearchPolicy policy in Enum.GetValues(typeof(ResearchPolicy)))foreach(bool experience in new[]{true,false})
            {s=new CareResearchSession(policy,260930,experience);Run(s);Check(s.elapsed==240&&s.staffMinutes<=240.01f,"Pure engine finishes "+policy+" experience="+experience+" within identical time budget");}
        }
        static void Poll()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Live research smoke test timed out: "+sim.ai.Status);
                for(int i=0;i<100&&!sim.research.finished;i++)
                {sim.AdvanceResearch(.25f);if(sim.ai.Pending>0)break;}
                if(!sim.research.finished)return;
                sim.ExportResearch();
                Check(sim.ai.Requests<=8&&sim.ai.Requests>0,"Live smoke uses at most eight real API requests");
                Check(sim.ai.Successes==sim.ai.Requests&&sim.research.llmDecisions==sim.ai.Successes,"Every reported live decision has a successful real model response");
                Check(sim.research.events.Any(e=>e.kind=="interpretation"&&(e.source??"").StartsWith("LLM")),"A real caregiver model choice reached the research flow");
                Check(sim.research.events.Any(e=>e.kind=="expression"&&(e.source??"").StartsWith("LLM")),"Real resident model choices reached the research flow");
                Check(sim.research.residents.Any(r=>r.fulfilledAt>=0),"Live-assisted run produced actual executed care");
                report.Add("LIVE USAGE: requests="+sim.ai.Requests+", successes="+sim.ai.Successes+", tokens="+sim.ai.Tokens+", uncertain="+sim.ai.UncertainTokens);
                report.Add("LIVE RESULT: "+JsonUtility.ToJson(sim.research.Metrics()));
                Finish();
            }
            catch(Exception e){Fail(e);}
        }
        static void Finish()
        {
            Check(errors.Count==0,"No Unity runtime errors during the pilot");
            File.WriteAllLines(Path.Combine(Output,"Validation.txt"),report);Cleanup();Debug.Log("Research pilot passed. "+Output);EditorApplication.Exit(0);
        }
        static void Fail(Exception e)
        {report.Add("FAIL: "+e);report.AddRange(errors);Directory.CreateDirectory(Output);File.WriteAllLines(Path.Combine(Output,"Validation.txt"),report);Cleanup();Debug.LogException(e);EditorApplication.Exit(1);}
        static void Cleanup(){SessionState.SetBool("CareHome.ResearchQA",false);EditorApplication.update-=Poll;Application.logMessageReceived-=Error;}
    }
}
