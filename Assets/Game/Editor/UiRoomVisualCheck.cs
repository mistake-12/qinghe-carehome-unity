using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BattleCity.Editor
{
    [InitializeOnLoad]
    public static class UiRoomVisualCheck
    {
        static UiRoomVisualCheck(){EditorApplication.playModeStateChanged+=state=>{if(state==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool("City.UIRoomQA",false)){SessionState.SetBool("City.UIRoomQA",false);new GameObject("UI Room Visual QA").AddComponent<UiRoomCheckRunner>();}};}
        public static void RunBatch()
        {
            EditorSceneManager.OpenScene(CityDemoBuilder.ScenePath);SetGameSize(1280,720);SessionState.SetBool("City.UIRoomQA",true);EditorApplication.isPlaying=true;
        }
        public static void SetGameSize(int width,int height)
        {
            var assembly=typeof(UnityEditor.Editor).Assembly;var sizesType=assembly.GetType("UnityEditor.GameViewSizes");
            var singleton=typeof(ScriptableSingleton<>).MakeGenericType(sizesType);var sizes=singleton.GetProperty("instance").GetValue(null);
            var group=sizesType.GetMethod("GetGroup").Invoke(sizes,new object[]{GameViewSizeGroupType.Standalone});
            var sizeType=assembly.GetType("UnityEditor.GameViewSize");var mode=assembly.GetType("UnityEditor.GameViewSizeType");
            var size=Activator.CreateInstance(sizeType,new object[]{Enum.ToObject(mode,1),width,height,"UI room QA "+width});group.GetType().GetMethod("AddCustomSize").Invoke(group,new[]{size});
            int total=(int)group.GetType().GetMethod("GetTotalCount").Invoke(group,null);var view=EditorWindow.GetWindow(assembly.GetType("UnityEditor.GameView"));
            view.GetType().GetProperty("selectedSizeIndex",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).SetValue(view,total-1);view.Show();view.Repaint();
        }
    }
    public sealed class UiRoomCheckRunner:MonoBehaviour
    {
        readonly List<string> report=new List<string>();readonly List<string> errors=new List<string>();FullDemoManager manager;
        string output=>Path.Combine(Directory.GetParent(Application.dataPath).FullName,"UIRoomQA");
        void Awake(){Application.logMessageReceived+=Log;}
        void Log(string message,string stack,LogType type){if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message+"\n"+stack);}
        IEnumerator Start()
        {
            // Artifacts live outside Assets and never touch the user's active scene or save.
            Directory.CreateDirectory(output);yield return new WaitForSecondsRealtime(1);
            manager=FindObjectOfType<FullDemoManager>();manager.CancelAgentRequests();
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"01-title.png"));yield return new WaitForSecondsRealtime(.7f);
            manager.DebugStartGame();manager.DebugEnterHome();foreach(var ai in FindObjectsOfType<DemoBossController>())ai.enabled=false;
            Check(FindObjectOfType<DemoHomeInterior>()&&FindObjectOfType<DemoHomeInterior>().GetComponentsInChildren<SpriteRenderer>().Count(x=>x.sprite&&x.sprite.texture.width>8)>100,"Room uses the supplied furniture and floor atlases.");
            yield return new WaitForSecondsRealtime(1);ScreenCapture.CaptureScreenshot(Path.Combine(output,"02-home-1280.png"));yield return new WaitForSecondsRealtime(.7f);
            var motor=manager.PlayerCombatant.GetComponent<CityPlayer>();manager.DebugPlace(manager.PlayerCombatant,new Vector2(93.8f,99));motor.testInputEnabled=true;motor.testInput=Vector2.left;
            yield return new WaitForSecondsRealtime(.75f);Check(manager.PlayerCombatant.transform.position.x>93.2f,"Left wall blocks continuous WASD movement.");
            motor.testInput=Vector2.zero;manager.DebugPlace(manager.PlayerCombatant,new Vector2(100,96.6f));motor.testInput=Vector2.down;
            yield return new WaitForSecondsRealtime(.7f);motor.testInput=Vector2.zero;motor.testInputEnabled=false;
            Check(!manager.DebugInHomeInterior&&manager.PlayerCombatant.transform.position.x<80,"Walking through the doorway automatically returns to the city.");
            Check(FindObjectsOfType<BoxCollider2D>(true).Any(x=>x.name=="门槛安全碰撞"),"A safety collider seals the room behind the exit trigger.");
            manager.DebugEnterHome();SetPanel("Inventory");manager.Player.inventory=new List<string>{"武器:匕首","武器:手枪","绷带","急救包","合作面具"};
            yield return new WaitForSecondsRealtime(.5f);ScreenCapture.CaptureScreenshot(Path.Combine(output,"03-inventory-1280.png"));yield return new WaitForSecondsRealtime(.7f);
            manager.DebugExitHome();Set("selectedEntrance",FindObjectsOfType<CityEntrance>().First(x=>x.location==CityLocation.Shop));SetPanel("Location");
            yield return new WaitForSecondsRealtime(.5f);ScreenCapture.CaptureScreenshot(Path.Combine(output,"04-shop-1280.png"));yield return new WaitForSecondsRealtime(.7f);
            UiRoomVisualCheck.SetGameSize(960,540);yield return new WaitForSecondsRealtime(.7f);ScreenCapture.CaptureScreenshot(Path.Combine(output,"05-shop-960.png"));yield return new WaitForSecondsRealtime(.7f);
            SetPanel("None");manager.DebugEnterHome();yield return new WaitForSecondsRealtime(.5f);ScreenCapture.CaptureScreenshot(Path.Combine(output,"06-home-960.png"));yield return new WaitForSecondsRealtime(.7f);
            Check(Directory.GetFiles(output,"*.png").Length>=6,"Six actual rendered title, room, inventory and shop screenshots captured at two sizes.");
            report.Add("Runtime Console errors: "+errors.Count);report.AddRange(errors);File.WriteAllLines(Path.Combine(output,"Report.txt"),report);Debug.Log(string.Join("\n",report));
            Application.logMessageReceived-=Log;EditorApplication.isPlaying=false;EditorApplication.delayCall+=()=>EditorApplication.Exit(errors.Count==0&&report.All(x=>!x.StartsWith("FAIL"))?0:1);
        }
        void Check(bool value,string message){report.Add((value?"PASS: ":"FAIL: ")+message);}
        void Set(string field,object value){typeof(FullDemoManager).GetField(field,BindingFlags.NonPublic|BindingFlags.Instance).SetValue(manager,value);}
        void SetPanel(string name){var field=typeof(FullDemoManager).GetField("panel",BindingFlags.NonPublic|BindingFlags.Instance);field.SetValue(manager,Enum.Parse(field.FieldType,name));}
    }
}
