using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BattleCity.Editor
{
    [InitializeOnLoad]
    public static class FullDemoSoakCheck
    {
        const string ReportPath="Assets/Game/Documentation/FullDemoOnlineSoakCheck.txt";
        const string ProgressPath="Temp/FullDemoSoak.progress";
        const float SimulationSpeed=6f;
        static readonly List<string> report=new List<string>();
        static readonly List<string> errors=new List<string>();
        static readonly HashSet<int> movedAgents=new HashSet<int>();
        static readonly Dictionary<int,Vector2> initialPositions=new Dictionary<int,Vector2>();
        static FullDemoManager manager;
        static bool running;
        static double startedAt,lastSampleAt,lastProgressAt;
        static int lastDay,maxCases;
        static DemoPhase lastPhase;
        static string savePath;
        static byte[] originalSave,originalBackup;
        static bool hadSave,hadBackup;

        static FullDemoSoakCheck()
        {
            EditorApplication.playModeStateChanged+=OnPlayMode;
            EditorApplication.update+=Tick;
        }

        public static void RunMenu()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)return;
            AgentDecisionService.ForceOffline=false;
            FullDemoInstaller.PrepareData();
            EditorSceneManager.OpenScene(CityDemoBuilder.ScenePath);
            SessionState.SetBool("FullDemo.Soak",true);
            EditorApplication.isPlaying=true;
        }

        static void OnPlayMode(PlayModeStateChange state)
        {
            if(state==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool("FullDemo.Soak",false))
            {
                try
                {
                    running=true;
                    report.Clear();errors.Clear();movedAgents.Clear();initialPositions.Clear();
                    manager=UnityEngine.Object.FindObjectOfType<FullDemoManager>();
                    if(!manager)throw new Exception("FullDemoManager was not found in Play Mode.");
                    BackUpSave();
                    Application.logMessageReceived+=CaptureError;
                    AgentDecisionService.ForceOffline=false;
                    manager.BeginNewGame(DemoMayorMode.NormalCitizen);
                    startedAt=lastSampleAt=lastProgressAt=EditorApplication.timeSinceStartup;
                    lastDay=manager.Day;lastPhase=manager.Phase;maxCases=0;
                    foreach(var boss in manager.Bosses)
                    {
                        var actor=manager.CombatantById(boss.id);
                        if(actor)initialPositions[boss.id]=actor.transform.position;
                    }
                    report.Add("ONLINE NATURAL PLAY MODE • "+DateTime.Now.ToString("O"));
                    report.Add("Normal citizen; seven days and nights advance through FullDemoManager.Update, without debug phase skips. Time scale="+SimulationSpeed+" when gameplay is active.");
                    Sample();
                }
                catch(Exception exception){report.Add("START FAILURE: "+exception);Finish(false);}
            }
            if(state==PlayModeStateChange.ExitingPlayMode&&SessionState.GetBool("FullDemo.Soak",false))
            {
                if(running){report.Add("FAIL: Play Mode exited before the natural run finished.");Finish(false,false);}
                SessionState.SetBool("FullDemo.Soak",false);
            }
        }

        static void CaptureError(string message,string trace,LogType type)
        {
            if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message+"\n"+trace);
        }

        static void Tick()
        {
            if(!running||!EditorApplication.isPlaying)return;
            try
            {
                if(!manager)throw new Exception("FullDemoManager was destroyed during the run.");
                double now=EditorApplication.timeSinceStartup;
                if(Time.timeScale>0&&manager.Phase!=DemoPhase.Complete&&manager.Phase!=DemoPhase.GameOver)Time.timeScale=SimulationSpeed;
                if(manager.Day!=lastDay||manager.Phase!=lastPhase)
                {
                    lastDay=manager.Day;lastPhase=manager.Phase;lastProgressAt=now;Sample();
                }
                if(now-lastSampleAt>=20){lastSampleAt=now;Sample();}
                if(manager.Phase==DemoPhase.Complete)
                {
                    bool passed=manager.DaysCompleted==manager.Database.totalDays&&manager.LlmSuccessfulRequests>=100&&movedAgents.Count>=10&&errors.Count==0;
                    report.Add("RESULT: "+(passed?"PASS":"FAIL")+"; natural campaign reached completion; LLM success="+manager.LlmSuccessfulRequests+", failed="+manager.LlmFailedRequests+", tokens="+manager.LlmTotalTokens+", moved NPCs="+movedAgents.Count+", cases="+maxCases+", console errors="+errors.Count);
                    Finish(passed);return;
                }
                if(manager.Phase==DemoPhase.GameOver){report.Add("RESULT: GAME OVER before day seven; "+Snapshot());Finish(false);return;}
                if(now-startedAt>2700){report.Add("FAIL: 45-minute wall-clock deadline; "+Snapshot());Finish(false);return;}
                if(now-lastProgressAt>600){report.Add("FAIL: No day or night transition for ten minutes; "+Snapshot());Finish(false);}
            }
            catch(Exception exception){report.Add("FAIL: "+exception);Finish(false);}
        }

        static void Sample()
        {
            if(!manager||manager.Bosses==null)return;
            foreach(var boss in manager.Bosses.Where(x=>x.alive))
            {
                var actor=manager.CombatantById(boss.id);
                if(actor&&initialPositions.TryGetValue(boss.id,out var start)&&Vector2.Distance(start,actor.transform.position)>1f)movedAgents.Add(boss.id);
            }
            maxCases=Math.Max(maxCases,manager.MurderCases.Count);
            string line=DateTime.Now.ToString("HH:mm:ss")+" "+Snapshot();
            report.Add(line);
            File.WriteAllText(ProgressPath,line+Environment.NewLine);
        }

        static string Snapshot()
        {
            return "day="+manager.Day+" phase="+manager.Phase+" clock="+manager.ClockMinutes.ToString("0")+" nightLeft="+manager.NightRemaining.ToString("0")+" living="+manager.Bosses.Count(x=>x.alive)+" decisions="+manager.Bosses.Sum(x=>x.decisionRevision)+" LLM="+manager.LlmSuccessfulRequests+"/"+manager.LlmFailedRequests+" tokens="+manager.LlmTotalTokens+" cases="+manager.MurderCases.Count+" moved="+movedAgents.Count+" scale="+Time.timeScale.ToString("0.0");
        }

        static void BackUpSave()
        {
            savePath=Path.Combine(Application.persistentDataPath,"BattleCityDemoSave.json");
            hadSave=File.Exists(savePath);hadBackup=File.Exists(savePath+".bak");
            originalSave=hadSave?File.ReadAllBytes(savePath):null;
            originalBackup=hadBackup?File.ReadAllBytes(savePath+".bak"):null;
            if(hadSave)File.WriteAllBytes("Temp/FullDemoSoakOriginalSave.json",originalSave);
            if(hadBackup)File.WriteAllBytes("Temp/FullDemoSoakOriginalSave.bak",originalBackup);
        }

        static void RestoreSave()
        {
            if(string.IsNullOrEmpty(savePath))return;
            if(hadSave)File.WriteAllBytes(savePath,originalSave);else if(File.Exists(savePath))File.Delete(savePath);
            if(hadBackup)File.WriteAllBytes(savePath+".bak",originalBackup);else if(File.Exists(savePath+".bak"))File.Delete(savePath+".bak");
            if(File.Exists("Temp/FullDemoSoakOriginalSave.json"))File.Delete("Temp/FullDemoSoakOriginalSave.json");
            if(File.Exists("Temp/FullDemoSoakOriginalSave.bak"))File.Delete("Temp/FullDemoSoakOriginalSave.bak");
            savePath=null;
        }

        static void Finish(bool passed,bool stopPlayMode=true)
        {
            if(!running&&savePath==null)return;
            running=false;Time.timeScale=1;
            Application.logMessageReceived-=CaptureError;
            report.Add("Runtime Console errors: "+errors.Count);
            report.AddRange(errors.Take(30));
            try{RestoreSave();}catch(Exception exception){passed=false;report.Add("SAVE RESTORE FAILURE: "+exception);}
            Directory.CreateDirectory("Assets/Game/Documentation");
            File.WriteAllLines(ReportPath,report);
            File.WriteAllText("Temp/FullDemoQA.done",DateTime.Now.ToString("O")+" exit="+(passed?0:1));
            if(File.Exists("Temp/FullDemoQA.running"))File.Delete("Temp/FullDemoQA.running");
            if(stopPlayMode&&EditorApplication.isPlaying)EditorApplication.isPlaying=false;
        }
    }
}
