using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BattleCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CareHome.Editor
{
    [InitializeOnLoad]
    public static partial class NursingHomeBuilder
    {
        static int playFrames;
        static readonly List<string> playErrors = new List<string>();
        static NursingHomeBuilder()
        {
            EditorApplication.playModeStateChanged += OnPlayState;
        }

        [MenuItem("Care Home/Validate Floor Navigation")]
        public static void ValidateMap()
        {
            var m = UnityEngine.Object.FindObjectOfType<NursingHomeMap>();
            if (!m) throw new InvalidOperationException("Open the nursing home main map: " + ScenePath);
            var report = new List<string> { "NURSING HOME MAP ACCEPTANCE", DateTime.Now.ToString("s"), "Map-only prototype: no agent or API calls." };
            Require(m.rooms.Count(x => x.kind == "Resident" && x.capacity == 1) == 12, "12 single resident rooms", report);
            Require(m.rooms.Count(x => x.kind == "Resident" && x.capacity == 2) == 6, "6 double resident rooms", report);
            Require(m.rooms.Where(x => x.kind == "Resident").Sum(x => x.capacity) == 24, "24 distinct bed slots", report);
            Require(m.rooms.Count(x => x.kind == "NightStaff") == 3, "3 separate night staff bedrooms", report);
            Require(m.rooms.Count(x => x.kind == "Arrival") == 1, "1 staff arrival landmark; no scene transitions", report);
            Require(m.personSlots.Count(x => x.role == "Resident") == 24, "24 resident appearance slots", report);
            Require(m.personSlots.Count(x => x.role == "RecruitableCaregiver") == 9, "9 recruitable caregiver appearance slots", report);
            Require(m.personSlots.Select(x => x.characterIndex + ":" + x.skinIndex).Distinct().Count() == 33, "All 33 appearances assigned exactly once", report);
            Require(m.personSlots.Where(x => x.role == "RecruitableCaregiver").All(x => x.level >= 1 && x.level <= 5), "Caregiver level metadata within 1..5", report);
            foreach (var kind in new[] { "Dining", "Lounge", "Bath", "Nurse", "Kitchen", "Office", "Laundry", "Storage" })
                Require(m.rooms.Any(x => x.kind == kind), "Facility exists: " + kind, report);
            foreach (var kind in new[] { "Cinema", "Stage", "Visiting", "Music", "Workshop", "Quiet" })
                Require(m.rooms.Any(x => x.kind == kind), "New facility exists: " + kind, report);
            Require(m.personSlots.Where(x=>x.role=="Resident").Select(x=>x.bedId).Distinct().Count()==24,"Every resident has a distinct bed",report);
            var enclosed = m.rooms.Where(x => x.kind != "Arrival").ToArray();
            for (int i = 0; i < enclosed.Length; i++) for (int j = i + 1; j < enclosed.Length; j++)
                Require(!enclosed[i].bounds.Overlaps(enclosed[j].bounds), "No overlap: " + enclosed[i].id + "/" + enclosed[j].id, null);
            report.Add("PASS: All 35 enclosed rooms have non-overlapping floor areas.");
            Require(UnityEngine.Object.FindObjectsOfType<MonoBehaviour>().All(x => x.GetType().Name != "FullDemoManager"), "Legacy game manager absent", report);
            Physics2D.SyncTransforms();
            var navigation = new FloorFlood(m.staffArrival);
            foreach (var r in m.rooms)
            {
                Require(navigation.Reachable(r.door), r.id + " door reachable from arrival", report);
                Require(navigation.Reachable(r.servicePoint), r.id + " interior reachable from arrival", report);
                if (r.kind == "Resident" || r.kind == "NightStaff")
                    Require(navigation.Reachable(r.bedsidePoint), r.id + " bedside reachable", report);
                if(r.kind=="Resident")foreach(var bed in r.bedPoints)
                    Require(navigation.Reachable(bed),r.id+" bed service point reachable",report);
            }
            foreach (var p in m.personSlots)
                Require(navigation.Reachable(p.position), p.id + " appearance point clear and reachable", report);
            Require(navigation.Reachable(new Vector2(0, 32)), "Central north/south spine connected", report);
            Require(navigation.Reachable(new Vector2(-46, 22.5f)) && navigation.Reachable(new Vector2(46, 22.5f)), "North corridor connects both wings", report);
            Require(navigation.Reachable(new Vector2(-46, -22.5f)) && navigation.Reachable(new Vector2(46, -22.5f)), "South corridor connects both wings", report);
            Require(!navigation.Walkable(new Vector2(-48.25f, 0)) && !navigation.Walkable(new Vector2(48.25f, 0)), "Exterior boundary blocks walking", report);
            report.Add("PASS: Navigation clearance uses a radius of 0.36 units, 0.5-unit grid, four-way flood fill.");
            report.Add("NOTE: Static character placeholders only. No behavior, recruitment, or API integration is implemented.");
            Directory.CreateDirectory(RootPath + "/Documentation");
            File.WriteAllLines(RootPath + "/Documentation/MapValidation.txt", report);
            Debug.Log("Care Home navigation passed: all rooms, bedsides and 33 spawn anchors reachable.");
        }
        static void Require(bool pass, string message, List<string> report)
        {
            if (!pass) throw new InvalidOperationException("MAP CHECK FAILED: " + message);
            if (report != null) report.Add("PASS: " + message);
        }
        sealed class FloorFlood
        {
            const int Width = 198, Height = 142;
            const float Cell = .5f, Radius = .36f;
            readonly bool[] open = new bool[Width * Height], reached = new bool[Width * Height];
            readonly Vector2 origin = new Vector2(-49.5f, -35.5f);
            public FloorFlood(Vector2 start)
            {
                for (int i = 0; i < open.Length; i++) open[i] = !Physics2D.OverlapCircle(Point(i), Radius, 1 << 8);
                int first = Index(start); if (first < 0 || !open[first]) throw new InvalidOperationException("Arrival point is obstructed.");
                var queue = new Queue<int>(); queue.Enqueue(first); reached[first] = true;
                while (queue.Count > 0)
                {
                    int i = queue.Dequeue(), x = i % Width, y = i / Width;
                    if (x > 0) Visit(i - 1, queue); if (x + 1 < Width) Visit(i + 1, queue);
                    if (y > 0) Visit(i - Width, queue); if (y + 1 < Height) Visit(i + Width, queue);
                }
            }
            void Visit(int i, Queue<int> queue) { if (!open[i] || reached[i]) return; reached[i] = true; queue.Enqueue(i); }
            int Index(Vector2 p)
            {
                int x = Mathf.FloorToInt((p.x - origin.x) / Cell), y = Mathf.FloorToInt((p.y - origin.y) / Cell);
                return x < 0 || x >= Width || y < 0 || y >= Height ? -1 : y * Width + x;
            }
            Vector2 Point(int i) { return origin + new Vector2(i % Width + .5f, i / Width + .5f) * Cell; }
            public bool Walkable(Vector2 p) { return !Physics2D.OverlapCircle(p, Radius, 1 << 8); }
            public bool Reachable(Vector2 p) { int i = Index(p); return i >= 0 && Walkable(p) && reached[i]; }
        }

        public static void BuildAndVerifyBatch()
        {
            try
            {
                BuildBatch();
                UnityEngine.Object.FindObjectOfType<NursingHomeMap>().enableSimulation = false;
                SessionState.SetBool("CareHome.BatchPlayCheck", true);
                EditorApplication.isPlaying = true;
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        public static void VerifyMainMapBatch()
        {
            try
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
                ValidateMap();
                ValidateMainProject();
                UnityEngine.Object.FindObjectOfType<NursingHomeMap>().enableSimulation = false;
                SessionState.SetBool("CareHome.BatchPlayCheck", true);
                EditorApplication.isPlaying = true;
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }
        public static void CaptureV2Batch()
        {
            try
            {
                EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
                var m=UnityEngine.Object.FindObjectOfType<NursingHomeMap>();
                ValidateMap();
                Capture(m,"V2Overview.png",Vector2.zero,37.5f,1920,1440);
                Capture(m,"V2Bedrooms.png",new Vector2(-27,22),14,1600,1000);
                Capture(m,"V2ActivityWing.png",new Vector2(-27,22),25,1800,1000);
                File.WriteAllText(RootPath+"/Documentation/V2Capture.txt","Captured updated map in batch editor after navigation validation.\n");
                EditorApplication.Exit(0);
            }
            catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }

        static void ValidateMainProject()
        {
            var report = new List<string> { "PRIMARY MAP AND DEPENDENCY CHECK" };
            Require(ScenePath == "Assets/Game/Scenes/CityDemo.unity" && UnityEngine.SceneManagement.SceneManager.GetActiveScene().path == ScenePath,
                "The original CityDemo scene now contains the nursing home", report);
            Require(EditorBuildSettings.scenes.Length == 1 && EditorBuildSettings.scenes[0].path == ScenePath && EditorBuildSettings.scenes[0].enabled,
                "Only the replaced main scene is present in build settings", report);
            Require(AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) == ScenePath, "Editor Play starts the replaced main scene", report);
            var catalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>("Assets/Game/Resources/CharacterCatalog.asset");
            Require(catalog && catalog.looks.Length == 33 && catalog.looks.All(x => x.IsComplete), "All 33 original character appearances remain complete", report);
            foreach (string asset in new[] { ScenePath, "Assets/Game/Resources/CharacterCatalog.asset" })
            {
                string text = File.ReadAllText(asset);
                foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(text, @"guid: ([0-9a-f]{32})"))
                {
                    string guid = match.Groups[1].Value;
                    if (guid.StartsWith("0000000000000000", StringComparison.Ordinal)) continue;
                    Require(!string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(guid)), "Asset reference resolves: " + guid, null);
                }
            }
            report.Add("PASS: All serialized scene and character catalog GUID references resolve.");
            foreach (var renderer in UnityEngine.Object.FindObjectsOfType<SpriteRenderer>())
                Require(renderer.sprite != null, "Sprite assigned: " + renderer.name, null);
            report.Add("PASS: Every scene SpriteRenderer has a valid sprite.");
            Require(FullDemoBootstrap.EnsureManager(UnityEngine.SceneManagement.SceneManager.GetActiveScene()) == null,
                "Legacy bootstrap skips the nursing home even though the scene retains its original name", report);
            File.WriteAllLines(RootPath + "/Documentation/MainMapValidation.txt", report);
        }

        static void OnPlayState(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("CareHome.BatchPlayCheck", false)) return;
            playFrames = 0; playErrors.Clear();
            Application.logMessageReceived += CaptureError;
            EditorApplication.update += CheckPlay;
        }
        static void CaptureError(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) playErrors.Add(message);
        }
        static void CheckPlay()
        {
            if (++playFrames < 20) return;
            EditorApplication.update -= CheckPlay;
            try
            {
                var m = UnityEngine.Object.FindObjectOfType<NursingHomeMap>();
                if (!m || !m.initialized || !m.mapCamera) throw new InvalidOperationException("Map controller failed to initialize in Play Mode.");
                ValidateMap();
                Capture(m, "FloorOverview.png", Vector2.zero, 37.5f, 1920, 1440);
                Capture(m, "ResidentRooms.png", new Vector2(-27, 22), 14, 1600, 1000);
                Capture(m, "CommonFacilities.png", Vector2.zero, 15.8f, 1800, 1000);
                m.FocusRoom(0);
                if (m.selectedRoom != 0 || m.mapCamera.orthographicSize < 6) throw new InvalidOperationException("Room focus failed.");
                m.FitMap();
                if (playErrors.Count > 0) throw new InvalidOperationException(string.Join("\n", playErrors));
                File.WriteAllText(RootPath + "/Documentation/PlayValidation.txt", "PASS: Entered Play Mode.\nPASS: NursingHomeMap initialized.\nPASS: Scene contains no legacy game manager.\nPASS: All navigation checks repeated in Play Mode.\nPASS: Focus and overview controls.\nPASS: 3 camera captures rendered.\nPASS: No runtime errors during verification.\n");
                SessionState.SetBool("CareHome.BatchPlayCheck", false);
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }
        static void Capture(NursingHomeMap m, string name, Vector2 center, float size, int width, int height)
        {
            var camera = m.mapCamera;
            var oldRect = camera.rect; var oldPosition = camera.transform.position; float oldSize = camera.orthographicSize;
            var oldTarget = camera.targetTexture; var oldActive = RenderTexture.active;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.rect = new Rect(0, 0, 1, 1); camera.targetTexture = rt;
                camera.transform.position = new Vector3(center.x, center.y, -20); camera.orthographicSize = size;
                camera.Render(); RenderTexture.active = rt;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
                File.WriteAllBytes(RootPath + "/Documentation/" + name, image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = oldTarget; camera.rect = oldRect; camera.transform.position = oldPosition; camera.orthographicSize = oldSize;
                RenderTexture.active = oldActive; rt.Release(); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(image);
            }
        }
    }
}
