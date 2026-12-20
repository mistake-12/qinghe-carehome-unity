using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BattleCity.Editor
{
    [InitializeOnLoad]
    public static class EnemyDemoPlayCheck
    {
        static IEnumerator test;
        static readonly List<string> log = new List<string>();
        static readonly List<string> errors = new List<string>();
        static EnemyAttackDemo enemy;
        static CityPlayer player;
        static EnemyDemoPlayCheck()
        {
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += state =>
            {
                if(state==PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("EnemyDemo.QA",false))
                { log.Clear(); errors.Clear(); Application.logMessageReceived+=Error; test=RunChecks(); }
                if(state==PlayModeStateChange.ExitingPlayMode) { test=null; Application.logMessageReceived-=Error; SessionState.SetBool("EnemyDemo.QA",false); }
            };
        }
        static void Error(string message,string trace,LogType type)
        { if(type==LogType.Error || type==LogType.Exception || type==LogType.Assert) errors.Add(message); }
        [MenuItem("Battle City/Enemy Demo/Run Play Mode Checks")]
        public static void Run()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) return;
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(CityDemoBuilder.ScenePath); SessionState.SetBool("EnemyDemo.QA",true); EditorApplication.isPlaying=true;
        }
        static void Tick()
        {
            if(test==null || !EditorApplication.isPlaying) return;
            try { if(!test.MoveNext()) Finish(); }
            catch(Exception e) { log.Add("FAIL: "+e.Message); Finish(); Debug.LogException(e); }
        }
        static void Finish()
        {
            test=null; Application.logMessageReceived-=Error;
            log.Add("Runtime console error count: "+errors.Count); log.AddRange(errors);
            File.WriteAllLines("Assets/Game/Documentation/EnemyDemoPlayCheck.txt",log);
            if(player) player.testInputEnabled=false;
            EditorApplication.isPlaying=false; Debug.Log(string.Join("\n",log));
        }
        static void Check(bool okay,string message) { if(!okay) throw new Exception(message); log.Add("PASS: "+message); }
        static void Place(Transform target,Vector2 p)
        { var body=target.GetComponent<Rigidbody2D>(); body.position=p; body.velocity=Vector2.zero; target.position=p; Physics2D.SyncTransforms(); }
        static IEnumerator RunChecks()
        {
            yield return null;
            log.Add("ENEMY DEMO ACTUAL PLAY MODE • "+DateTime.Now.ToString("s"));
            enemy=UnityEngine.Object.FindObjectOfType<EnemyAttackDemo>(); player=UnityEngine.Object.FindObjectOfType<CityPlayer>();
            Check(enemy && player && enemy.player==player.transform,"One scene enemy references existing player.");
            Check(enemy.character.sprite && enemy.preparations.All(s=>s),"Cropped character and three preparation sprites assigned.");
            Check(enemy.down.bounds.size.y>1.5f && enemy.down.bounds.size.y<1.8f,"Character height ~1.7 world units; map scale unchanged.");
            player.testInputEnabled=true; player.testInput=Vector2.zero;
            foreach(var facing in new[]{Vector2.up,Vector2.down,Vector2.left,Vector2.right})
            {
                Place(enemy.transform,new Vector2(-5,-8)); Place(player.transform,new Vector2(-5,-8)+facing*7);
                enemy.SelectWeapon(DemoWeapon.Pistol);
                float until=Time.time+.12f; while(Time.time<until) yield return null;
                Check(enemy.Facing==facing,"Enemy static facing: "+facing);
            }
            Place(enemy.transform,new Vector2(-5,-8)); Place(player.transform,new Vector2(-5,-15)); enemy.SelectWeapon(DemoWeapon.Pistol);
            Vector2 before=enemy.transform.position; float end=Time.time+.4f; while(Time.time<end) yield return null;
            Check(Vector2.Distance(before,enemy.transform.position)>.25f,"Enemy approaches target with Rigidbody2D.");
            // Solid facade lies above (-44,-23); pursuit cannot enter it.
            Place(enemy.transform,new Vector2(-44,-24)); Place(player.transform,new Vector2(-44,-19)); enemy.SelectWeapon(DemoWeapon.Dagger);
            end=Time.time+.6f; while(Time.time<end) yield return null;
            Check(!Physics2D.OverlapCircle(enemy.transform.position,.27f,1<<8),"Enemy respects existing building colliders.");
            foreach(DemoWeapon weapon in Enum.GetValues(typeof(DemoWeapon)))
            {
                foreach(var old in UnityEngine.Object.FindObjectsOfType<EnemyAttackEffect>()) UnityEngine.Object.Destroy(old.gameObject);
                Place(enemy.transform,new Vector2(-41,-25)); Place(player.transform,new Vector2(-42.6f,-25)); enemy.SelectWeapon(weapon);
                int attacks=enemy.AttacksPerformed, bullets=EnemyAttackEffect.SpawnedProjectiles;
                float timeout=Time.time+4;
                while(enemy.CurrentPhase==EnemyAttackDemo.Phase.Approach) { CheckTimeout(timeout); yield return null; }
                Vector2 locked=enemy.LockedDirection;
                // Dodge after the telegraph; enemy must NOT track the new position.
                Place(player.transform,new Vector2(-42.6f,-27));
                while(enemy.AttacksPerformed==attacks) { CheckTimeout(timeout); yield return null; }
                Check(enemy.PreparationSequence==7,weapon+": all three preparation frames shown before release.");
                Check(Vector2.Distance(locked,enemy.LockedDirection)<.001f,weapon+": aim remains locked while player dodges.");
                Check(enemy.LastAttackWeapon==weapon,weapon+": attack released.");
                if(weapon==DemoWeapon.Shotgun)
                {
                    Check(EnemyAttackEffect.SpawnedProjectiles-bullets==5,"Shotgun spawns exactly FIVE standard bullets.");
                    var shots=UnityEngine.Object.FindObjectsOfType<EnemyAttackEffect>().Where(f=>f.kind==EnemyAttackEffect.Kind.Projectile).ToArray();
                    float[] angles=shots.Select(f=>Vector2.SignedAngle(locked,f.velocity)).OrderBy(a=>a).ToArray();
                    Check(angles.Length==5 && Mathf.Abs(angles[0]+22)<.1f && Mathf.Abs(angles[4]-22)<.1f,"Shotgun spread endpoints -22/+22 degrees (44 total).");
                }
                if(weapon==DemoWeapon.Dagger || weapon==DemoWeapon.Hammer)
                {
                    before=enemy.transform.position; end=Time.time+.2f; while(Time.time<end) yield return null;
                    float moved=Vector2.Distance(before,enemy.transform.position);
                    Check(weapon==DemoWeapon.Dagger ? moved>.6f : moved<.05f,weapon+": "+(weapon==DemoWeapon.Dagger?"forward dash":"no dash"));
                }
                if(weapon==DemoWeapon.Mine)
                {
                    var mine=UnityEngine.Object.FindObjectsOfType<EnemyAttackEffect>().First(f=>f.kind==EnemyAttackEffect.Kind.Mine);
                    int explosions=EnemyAttackEffect.MineExplosions;
                    Place(player.transform,mine.transform.position); end=Time.time+1;
                    while(Time.time<end) yield return null;
                    Check(EnemyAttackEffect.MineExplosions==explosions+1,"Armed mine triggers explosion on player proximity without damage.");
                }
            }
            enemy.enabled=false;
            Place(player.transform,new Vector2(-44,-25)); player.testInput=Vector2.up; end=Time.time+1.1f;
            while(Time.time<end) yield return null;
            Check(player.transform.position.y < -23,"Existing player still blocked by home facade.");
            Place(player.transform,new Vector2(-35,-27)); player.testInput=Vector2.right; before=player.transform.position;
            end=Time.time+1; while(Time.time<end) yield return null;
            Check(player.transform.position.x>before.x+1.8f,"Existing player movement still works.");
            player.testInput=Vector2.zero; end=Time.time+.4f; while(Time.time<end) yield return null;
            Check(Mathf.Abs(Camera.main.transform.position.x-player.transform.position.x)<.3f,"Existing camera follows player.");
            Place(player.transform,new Vector2(-44,-25)); Place(enemy.transform,new Vector2(-42.4f,-25)); enemy.enabled=true; enemy.SelectWeapon(DemoWeapon.Machete);
            Camera.main.GetComponent<CityCamera>().Snap(); end=Time.time+.5f; while(Time.time<end) yield return null;
            Directory.CreateDirectory("Temp/EnemyDemo"); ScreenCapture.CaptureScreenshot("Temp/EnemyDemo/telegraph.png");
            Check(enemy.CurrentPhase==EnemyAttackDemo.Phase.Prepare2,"Final visual capture is in second preparation frame with warning visible.");
            CaptureCamera("Assets/Game/Documentation/EnemyTelegraph.png");
            end=Time.time+.15f; while(Time.time<end) yield return null;
            Check(errors.Count==0,"No runtime Console errors during checks.");
        }
        static void CheckTimeout(float end) { if(Time.time>end) throw new Exception("Attack timed out."); }
        static void CaptureCamera(string path)
        {
            var camera=Camera.main; var rt=RenderTexture.GetTemporary(1280,720,24); var old=RenderTexture.active;
            UnityEngine.Rendering.SortingGroup.UpdateAllSortingGroups();
            camera.targetTexture=rt; camera.aspect=1280f/720; camera.Render(); RenderTexture.active=rt;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false); image.ReadPixels(new Rect(0,0,1280,720),0,0); image.Apply();
            File.WriteAllBytes(path,image.EncodeToPNG()); camera.targetTexture=null; camera.ResetAspect(); RenderTexture.active=old;
            RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.DestroyImmediate(image);
        }
    }
}
