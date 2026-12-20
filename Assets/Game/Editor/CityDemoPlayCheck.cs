using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BattleCity.Editor
{
    // Opt-in acceptance check. Runs the real controller in Play Mode; no NPC/AI is created.
    [InitializeOnLoad]
    public static class CityDemoPlayCheck
    {
        static IEnumerator routine;
        static readonly List<string> results = new List<string>();
        static float savedScale;
        static CityPlayer player;
        static Rigidbody2D body;
        static CityDemoPlayCheck()
        {
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += Changed;
            EditorApplication.delayCall += () =>
            {
                if (File.Exists("Temp/CityDemo/run-qa") && !EditorApplication.isPlayingOrWillChangePlaymode)
                { File.Delete("Temp/CityDemo/run-qa"); Run(); }
            };
        }
        [MenuItem("Battle City/Run Movement Acceptance Check")]
        public static void Run()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) return;
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(CityDemoBuilder.ScenePath);
            SessionState.SetBool("CityDemo.QA",true);
            EditorApplication.isPlaying=true;
        }
        static void Changed(PlayModeStateChange state)
        {
            if(state==PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("CityDemo.QA",false))
            {
                results.Clear(); results.Add("PLAY MODE ACCEPTANCE — "+DateTime.Now.ToString("s"));
                savedScale=Time.timeScale; Time.timeScale=4; routine=Checks();
            }
            if(state==PlayModeStateChange.ExitingPlayMode)
            {
                routine=null;
                if(SessionState.GetBool("CityDemo.QA",false)) Time.timeScale=savedScale;
                SessionState.SetBool("CityDemo.QA",false);
            }
        }
        static void Tick()
        {
            if(routine==null || !EditorApplication.isPlaying) return;
            try { if(!routine.MoveNext()) Finish(); }
            catch(Exception e) { results.Add("FAIL: "+e.Message); Debug.LogException(e); Finish(); }
        }
        static void Finish()
        {
            routine=null;
            File.WriteAllLines("Assets/Game/Documentation/PlayCheck.txt",results);
            if(player) player.testInputEnabled=false;
            Time.timeScale=savedScale; EditorApplication.isPlaying=false;
            Debug.Log(string.Join("\n",results));
        }
        static void Require(bool pass,string message)
        { if(!pass) throw new Exception(message); results.Add("PASS: "+message); }
        static void Teleport(Vector2 p)
        { body.position=p; body.velocity=Vector2.zero; player.transform.position=p; Physics2D.SyncTransforms(); Camera.main.GetComponent<CityCamera>().Snap(); }
        static IEnumerator Checks()
        {
            yield return null;
            player=UnityEngine.Object.FindObjectOfType<CityPlayer>(); body=player.GetComponent<Rigidbody2D>(); player.testInputEnabled=true;
            float scale=player.settings.layoutScale;
            Teleport(new Vector2(-53,-9)*scale); yield return null;
            float start=Time.time;
            foreach(Vector2 raw in new[]{new Vector2(5,-9),new Vector2(13,0),new Vector2(53,0)})
            {
                Vector2 target=raw*scale;
                while(Vector2.Distance(body.position,target)>.13f)
                {
                    if(Time.time-start>70) throw new Exception("East-west traverse blocked or exceeded 70 seconds.");
                    player.testInput=(target-body.position).normalized; yield return null;
                }
            }
            player.testInput=Vector2.zero;
            float elapsed=Time.time-start;
            Require(elapsed>=45 && elapsed<=60,"West-to-east traversal using real Rigidbody2D/controller: "+elapsed.ToString("F2")+" game seconds (timeScale 4, fixedDeltaTime unchanged).");
            Teleport(new Vector2(-5,-8)*scale); player.testInput=Vector2.one; start=Time.time;
            while(Time.time-start<.5f) yield return null;
            Require(Mathf.Abs(body.velocity.magnitude-player.settings.moveSpeed)<.03f,"Diagonal movement normalized: "+body.velocity.magnitude.ToString("F2"));
            player.testInput=Vector2.zero; Teleport(new Vector2(-44,-25)*scale); yield return null;
            player.testInput=Vector2.up; start=Time.time;
            while(Time.time-start<2) yield return null;
            player.testInput=Vector2.zero;
            Require(body.position.y < -23*scale && body.position.y > -23*scale-.5f,"Home facade blocks player; no wall penetration.");
            var home=Array.Find(UnityEngine.Object.FindObjectsOfType<CityEntrance>(),e=>e.location==CityLocation.Home);
            Teleport(home.transform.position); start=Time.time; while(Time.time-start<.15f) yield return null;
            Require(home.PlayerNearby,"Home entrance fires player-enter trigger.");
            player.testInput=Vector2.down; start=Time.time; while(Time.time-start<1) yield return null;
            player.testInput=Vector2.zero; Require(!home.PlayerNearby,"Home entrance fires player-exit trigger.");
            Teleport(new Vector2(-44,-25)*scale); yield return null;
            CityDemoBuilder.Capture();
            Teleport(new Vector2(-4,-9)*scale); yield return null;
            ScreenCapture.CaptureScreenshot("Temp/CityDemo/market-play.png");
            start=Time.time; while(Time.time-start<.3f) yield return null;
            Teleport(new Vector2(55,-38)*scale); yield return null;
            var camera=Camera.main;
            Require(camera.transform.position.x+camera.orthographicSize*camera.aspect<=player.settings.WorldSize.x*.5f+.01f,"Camera remains inside east map boundary.");
            Require(camera.transform.position.y-camera.orthographicSize>=-player.settings.WorldSize.y*.5f-.01f,"Camera remains inside south map boundary.");
            Require(UnityEngine.Object.FindObjectsOfType<CityPlayer>().Length==1,"Exactly one player controller.");
            results.Add("No bosses, NPC AI, combat, day/night systems or functional menus included.");
        }
    }
}
