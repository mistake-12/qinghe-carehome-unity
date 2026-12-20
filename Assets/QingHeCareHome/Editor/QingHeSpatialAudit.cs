using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using QingHeCareHome.Bridge;
using QingHeCareHome.Core;
using QingHeCareHome.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.LowLevel;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace QingHeCareHome.Editor
{
    // Both audits read the actual runtime assembly in Unity's disposable PlayMode scene.
    [InitializeOnLoad]
    public static class QingHeSpatialAudit
    {
        const string Key = "QingHe.SpatialAudit.v2.";
        const string ScenePath = "Assets/QingHeCareHome/Scenes/QingHeCareHome.unity";
        const string DefaultOut = @"C:\Users\Vance\orca\workspaces\养老院研究\porbeagle\outputs\v2_spatial_audit";
        static readonly string[] Clips = "Idle Walk WalkCane WalkWalker SitChair SitSofa SitWheelchair LieInBed BedsideCare Converse Agitated".Split(' ');
        static readonly string[] RequiredPoses = "SitChair SitSofa SitWheelchair LieInBed BedsideCare Walk WalkCane WalkWalker".Split(' ');
        static readonly int[] Rates = {1, 3, 10};

        [Serializable] sealed class Finding
        {
            public string check, room_id, prop_name, detail;
            public int floor_index = -1, tick = -1;
            public float overflow_m;
            public Vector3 world_min, world_max;
        }
        [Serializable] sealed class Section
        {
            public string verdict = "SKIPPED";
            public bool completed;
            public int rooms, props, renderers, transforms, console_errors;
            public double building_area_m2, surrounding_area_m2, surrounding_to_building_ratio;
            public Vector3 campus_renderer_span_m;
            public int campus_renderers, campus_material_errors, campus_transform_errors;
            public int dining_routes_checked, mobility_aid_checks;
            public List<string> character_clips = new List<string>();
            public List<Finding> violations = new List<Finding>();
        }
        [Serializable] sealed class Speed
        {
            public int playback_speed, frames_sampled, agent_samples, start_tick, end_tick, teleports,
                courtyard_crossings, elevator_transitions, console_errors;
            public float max_horizontal_step_m, max_observed_speed_mps, elapsed_seconds;
            public string verdict = "PENDING";
            public int attachment_samples;
            // Each index is a zero-based SoloFloor, ordered 1F through 4F.
            public int[] solo_frames = new int[4], solo_background_visible_frames = new int[4];
            public float max_attachment_error_m;
            public List<string> views_sampled = new List<string>();
            public List<int> shafts_used = new List<int>();
            public List<string> postures_observed = new List<string>();
            public List<Finding> violations = new List<Finding>();
        }
        [Serializable] sealed class Report
        {
            public bool overall_passed, city_initialized, smoke_completed, caregiver_entered, wheelchair_entered, roleplay_exited,
                dream_entered, dream_exited, rain_selected, sunny_selected, photo_entered, photo_exited;
            public int city_draw_calls, city_instances, city_colliders, suites, dream_nodes, history_frames, smoke_console_errors;
            public float city_coverage_m;
            public string city_layout_sha256, city_streaming_sha256;
            public double mood_delta, max_seek_conservation_error;
            public List<int> seek_ticks = new List<int>();
            public List<string> section_observations = new List<string>();
            public List<string> v3_violations = new List<string>();
            public string timestamp_utc, unity_version, manifest_schema_version, manifest_sha256, streaming_sha256,
                mode, setup_error, output_dir, original_start_scene;
            public bool batch;
            public int tick_budget;
            public Section static_audit = new Section();
            public List<Speed> playmode_audit = new List<Speed>();
            public List<string> console_errors = new List<string>();
        }
        static Report report;
        static readonly ConcurrentQueue<string> errors = new ConcurrentQueue<string>();
        static volatile bool listening;
        static string Phase
        {
            get => SessionState.GetString(Key+"phase", "");
            set => SessionState.SetString(Key+"phase", value);
        }
        static CareHomeRuntimeService runtime;
        static WorldBridgeBinder binder;
        static WardDioramaAssembler ward;
        static RoomManifestDto manifest;
        static Transform campus, plinth;
        static int index;
        static double started;
        static readonly (FloorViewMode mode, int floor)[] Views = {
            (FloorViewMode.FullBuilding,0), (FloorViewMode.SoloFloor,0), (FloorViewMode.SoloFloor,1),
            (FloorViewMode.SoloFloor,2), (FloorViewMode.SoloFloor,3), (FloorViewMode.StackedCutaway,0), (FloorViewMode.StackedCutaway,1),
            (FloorViewMode.StackedCutaway,2), (FloorViewMode.StackedCutaway,3),
            (FloorViewMode.ExplodedDeck,2), (FloorViewMode.FullBuilding,0)
        };
        static int viewIndex, viewFrames;
        static float viewSeconds;
        static bool seeded;
        static readonly Dictionary<string, Sample> previous = new Dictionary<string, Sample>();
        static readonly Dictionary<int, float> cabY = new Dictionary<int, float>();
        static readonly Dictionary<int, Transform> cabVisual = new Dictionary<int, Transform>();
        static readonly HashSet<string> firstMotionFailure = new HashSet<string>();
        static IReadOnlyDictionary<string,(int,string,Vector2)> occupied;
        static Dictionary<string, RoomDefinitionDto> rooms;
        static readonly FieldInfo Mixer = typeof(CharacterMotionPresenter).GetField("mixer",BindingFlags.NonPublic|BindingFlags.Instance);
        static readonly FieldInfo SelectedClip = typeof(CharacterMotionPresenter).GetField("selected",BindingFlags.NonPublic|BindingFlags.Instance);
        struct Sample { public Vector3 pos; public int floor, teleports; public bool riding; public string room; }
        static Speed Current => report.playmode_audit[index];

        static QingHeSpatialAudit()
        {
            if (Phase.Length != 0)
                report = JsonUtility.FromJson<Report>(SessionState.GetString(Key+"report","{}"));
            listening = report != null;
            EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.update += Update;
            AssemblyReloadEvents.beforeAssemblyReload += Save;
            Application.logMessageReceivedThreaded += OnLog;
        }

        [MenuItem("QingHe Care Home/Audit/Run Full V2 Spatial & Motion Audit")]
        public static void RunFullAuditMenu() => Begin("all", false);
        [MenuItem("QingHe Care Home/Audit/Run Static Geometry & Bounds Audit")]
        public static void RunStaticAuditMenu() => Begin("static", false);
        [MenuItem("QingHe Care Home/Audit/Run PlayMode Motion Audit (1x/3x/10x)")]
        public static void RunPlayModeAuditMenu() => Begin("play", false);
        public static void RunBatch() => Begin("all", Application.isBatchMode);

        static void Save()
        {
            DrainLogs();
            if (report != null && Phase.Length != 0) SessionState.SetString(Key+"report", JsonUtility.ToJson(report));
        }

        static void Begin(string mode, bool batch)
        {
            if (report != null || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("Start the spatial audit from idle Edit Mode.");
                if (batch) EditorApplication.Exit(2);
                return;
            }
            report = new Report { mode = mode, batch = batch, unity_version = Application.unityVersion,
                timestamp_utc = DateTime.UtcNow.ToString("o"), original_start_scene = AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene),
                output_dir = RoomManifestLoader.Load().schema_version == "3.0.0" ?
                    DefaultOut.Replace("v2_spatial_audit","v3_spatial_audit") : DefaultOut };
            try
            {
                listening = true;
                if (batch)
                {
                    var args = Environment.GetCommandLineArgs();
                    string Arg(string key, string fallback)
                    {
                        int i = Array.IndexOf(args, key);
                        if (i < 0) return fallback;
                        if (++i >= args.Length || args[i].StartsWith("-")) throw new ArgumentException("Missing value for "+key);
                        return args[i];
                    }
                    report.output_dir = Path.GetFullPath(Arg("-qingheAuditOut", report.output_dir));
                    report.mode = Arg("-qingheAuditMode", mode).ToLowerInvariant();
                    string ticks = Arg("-qingheAuditTicks", null);
                    if (ticks != null && (!int.TryParse(ticks, out report.tick_budget) || report.tick_budget < 1))
                        throw new ArgumentException("Tick budget must be positive (per speed).");
                }
                Directory.CreateDirectory(report.output_dir);
                if (!new[]{"all","static","play"}.Contains(report.mode)) throw new ArgumentException("Unknown audit mode "+report.mode);
                if (report.mode != "play") report.static_audit.verdict = "PENDING";
                if (report.mode != "static") foreach (int rate in Rates) report.playmode_audit.Add(new Speed { playback_speed = rate });
                var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
                if (!scene) throw new FileNotFoundException(ScenePath);
                EditorSceneManager.playModeStartScene = scene;
                Phase = "enter";
                SessionState.SetString(Key+"deadline", DateTime.UtcNow.AddMinutes(6).Ticks.ToString(CultureInfo.InvariantCulture));
                Save();
                EditorApplication.EnterPlaymode();
            }
            catch (Exception ex) { Fail(ex.ToString()); }
        }
        static void OnLog(string message, string stack, LogType type)
        {
            if (!listening || (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)) return;
            // Recursive exception traces can contain thousands of identical frames.
            errors.Enqueue(message+"\n"+(stack?.Length>4096 ? stack.Substring(0,4096)+" …" : stack));
        }
        static void DrainLogs()
        {
            while (report != null && errors.TryDequeue(out var error))
            {
                report.console_errors.Add(error);
                if (Phase == "sample") Current.console_errors++;
                else if (Phase == "smoke") report.smoke_console_errors++;
                else if (report.mode != "play") report.static_audit.console_errors++;
            }
        }
        static void StateChanged(PlayModeStateChange state)
        {
            if (report == null) return;
            if (state == PlayModeStateChange.EnteredPlayMode && Phase == "enter") Phase = "ready";
            if (state == PlayModeStateChange.ExitingPlayMode)
            {
                if (Phase != "exit") report.setup_error = "Play Mode exited before sampling finished.";
                Phase = "exit";
                Save();
            }
            if (state == PlayModeStateChange.EnteredEditMode) Finish();
        }
        static void Update()
        {
            if (report == null) return;
            try
            {
                if (DateTime.UtcNow.Ticks > long.Parse(SessionState.GetString(Key+"deadline","0"), CultureInfo.InvariantCulture))
                {
                    report.setup_error = "Watchdog expired in "+Phase;
                    if (Phase == "exit" || !EditorApplication.isPlaying) Finish(); else Stop();
                    return;
                }
                if (Phase == "smoke") { SmokeFrame(); return; }
                if (Phase != "ready") return;
                if (SceneManager.GetActiveScene().path != ScenePath) throw new InvalidOperationException("Unexpected Play Mode scene.");
                runtime = Object.FindObjectOfType<CareHomeRuntimeService>();
                binder = Object.FindObjectOfType<WorldBridgeBinder>();
                ward = binder ? binder.Assembler : null;
                if (!runtime || !ward || ward.CurrentManifest == null || runtime.CurrentFrame == null) return;
                manifest = RoomManifestLoader.Load();
                campus = ward.transform.Find("WardExteriorCampusRoot/ExteriorCampus");
                plinth = ward.transform.Find("WardPlinthRoot/CourtyardPlinth");
                report.manifest_schema_version = manifest.schema_version;
                report.manifest_sha256 = Hash("Assets/QingHeCareHome/Art/RoomManifest.json");
                report.streaming_sha256 = Hash("Assets/StreamingAssets/QingHeCareHome/RoomManifest.json");
                if (IsV3) InspectCity();
                if (report.mode != "play") StaticAudit();
                if (report.mode == "static") { Stop(); return; }
                StartMotion();
            }
            catch (Exception ex) { Fail(ex.ToString()); }
        }
        static string Hash(string path)
        {
            using var sha = SHA256.Create();
            using var stream = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        }
        static void Fail(string message)
        {
            report.setup_error = message;
            if (EditorApplication.isPlaying) Stop(); else Finish();
        }
        static void Stop()
        {
            DrainLogs();
            if (Phase == "sample") SetMotionHook(false);
            Phase = "exit";
            Save();
            EditorApplication.ExitPlaymode();
        }
        static void Finish()
        {
            var r = report;
            if (r == null) return;
            listening = false;
            DrainLogs();
            Phase = "";
            report = null;
            int code = 2;
            try
            {
                EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(r.original_start_scene) ? null :
                    AssetDatabase.LoadAssetAtPath<SceneAsset>(r.original_start_scene);
                if (r.static_audit.verdict=="PENDING") r.static_audit.verdict="INCOMPLETE";
                if (r.static_audit.completed && r.static_audit.console_errors > 0) r.static_audit.verdict = "FAIL";
                foreach (var m in r.playmode_audit)
                {
                    if (m.console_errors > 0) m.verdict = "FAIL";
                    else if (m.verdict == "PENDING") m.verdict = "INCOMPLETE";
                }
                r.overall_passed = string.IsNullOrEmpty(r.setup_error) && r.console_errors.Count == 0 &&
                    (r.static_audit.verdict == "PASS" || r.static_audit.verdict == "SKIPPED") &&
                    r.playmode_audit.All(s => s.verdict == "PASS") && r.v3_violations.Count == 0 &&
                    (r.manifest_schema_version != "3.0.0" || r.mode == "static" || r.smoke_completed);
                Directory.CreateDirectory(r.output_dir);
                File.WriteAllText(Path.Combine(r.output_dir,"spatial-audit.json"),JsonUtility.ToJson(r,true),new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(r.output_dir,"spatial-audit.md"),Markdown(r),new UTF8Encoding(false));
                code = !string.IsNullOrEmpty(r.setup_error) ? 2 : r.overall_passed ? 0 : 1;
                Debug.Log($"QingHe spatial audit exit {code}. Reports in {r.output_dir}");
            }
            catch (Exception ex) { Debug.LogException(ex); }
            finally { SessionState.EraseString(Key+"report"); if (r.batch) EditorApplication.Exit(code); }
        }

        static void StaticAudit()
        {
            var s = report.static_audit;
            ward.SetViewMode(FloorViewMode.FullBuilding,0,true);
            bool v21 = manifest.schema_version == "2.1.0";
            if (IsV3) InspectSuites();
            if (!manifest.IsMultiFloorLayout || manifest.floors?.Length != 4 || manifest.rooms?.Length != (IsV3 ? 180 : 124) ||
                manifest.elevators?.Length != 2 || !(manifest.corridor_graph?.nodes?.Length >= (v21 ? 38 : 37)) ||
                manifest.courtyard_restricted_bounds == null || report.manifest_sha256 != report.streaming_sha256 ||
                report.manifest_sha256 != manifest.ContentSha256 || manifest.ContentSha256 != ward.CurrentManifest.ContentSha256)
                Issue("Manifest schema/counts/content hash", manifest.layout_id);
            if (v21)
            {
                bool ValidCampus(ExteriorCampusBoundsDto b) => b!=null && b.x_min==-68 && b.x_max==68 &&
                    b.z_min==-52 && b.z_max==52 && b.y_min==-1.6 && b.y_max==0 && b.zones?.Count>0 &&
                    b.zones.Values.All(z=>z!=null && z.x_min<z.x_max && z.z_min<z.z_max &&
                        z.x_min>=b.x_min && z.x_max<=b.x_max && z.z_min>=b.z_min && z.z_max<=b.z_max);
                if (manifest.architecture?.beds_per_floor!=30 || manifest.architecture.total_beds!=120 ||
                    !ValidCampus(manifest.exterior_campus_bounds) || !ValidCampus(manifest.architecture.exterior_campus_bounds) ||
                    manifest.floors.Any(f=>manifest.rooms.Where(r=>r.floor_index==f.floor_index)
                        .Sum(r=>r.anchors.Count(a=>a.asset_key=="furniture_nursing_bed"))!=30))
                    Issue("Manifest schema/counts/content hash","V2.1 beds or campus");
                foreach (string key in new[]{"arch_exterior_campus","furniture_kitchen_island","furniture_kitchen_stove",
                    "furniture_commercial_fridge","furniture_rehab_bars","furniture_therapy_bed","furniture_wellness_chair","furniture_craft_table"})
                    if (!manifest.asset_catalog.TryGetValue(key,out var path) || !AssetDatabase.LoadAssetAtPath<GameObject>(path))
                        Issue("Missing catalog asset",key);
            }
            var nodes = ward.GetComponentsInChildren<Transform>(true);
            foreach (string name in manifest.floors.Select(f => "WardShell_"+f.floor_code)
                .Concat(new[]{"CourtyardPlinth","RoofParapet","ElevatorCab_0","ElevatorCab_1"}).Concat(v21 || IsV3 ? new[]{"ExteriorCampus"} : Array.Empty<string>()))
            {
                var parts = nodes.Where(n => n.name == name).ToArray();
                if (parts.Length != 1 || parts[0].GetComponentsInChildren<Renderer>(true).Length == 0)
                    Issue("Missing or duplicate architecture",name);
            }
            InspectCampusScale();
            InspectTree(ward.gameObject);
            foreach (var room in manifest.rooms)
            {
                if (!ward.RoomRigs.TryGetValue(room.room_id, out var rig) || !rig || rig.name != "Room_"+room.room_id)
                { Issue("Missing room",room.room_id,room); continue; }
                s.rooms++;
                InspectRoom(room,rig.transform);
                if (room.room_id==FloorRouteGraph.OnFloor(room.floor_index,"dining_room"))
                    InspectDiningRoutes(room,rig.transform);
            }
            var lib = ward.GetComponent<WardAssetLibrary>();
            if (!lib) throw new InvalidOperationException("Missing runtime WardAssetLibrary.");
            if (IsV3)
            {
                var requiredKeys = new[] { "wc_courtyard_house", "wc_low_slab", "wc_stepped_pavilion", "wc_midrise_bar",
                    "wc_slender_tower", "wc_skyline_monolith", "wc_arched_bridge", "wc_model_tree", "wc_ground_and_river" };
                var entries = new SerializedObject(lib).FindProperty("_whiteCityPrefabs");
                var registered = new HashSet<string>();
                for (int i = 0; i < entries.arraySize; i++)
                {
                    var entry = entries.GetArrayElementAtIndex(i);
                    if (entry.FindPropertyRelative("Prefab").objectReferenceValue)
                        registered.Add(entry.FindPropertyRelative("Key").stringValue);
                }
                foreach (string key in requiredKeys.Except(registered)) Issue("Missing catalog asset", key);
                var shaders = new[] { lib.StylizedGouacheLitShader, lib.StylizedFoliageShader, lib.InfiniteWhiteCityFogShader,
                    lib.GlassConservatoryShader, lib.DreamRibbonShader, lib.StylizedCanalWaterShader,
                    lib.CycloramaShader, lib.ContactShadowShader, lib.PostFxShader, Shader.Find("Standard") };
                if (shaders.Any(shader => !shader || !shader.isSupported)) Issue("Missing or incompatible material","WardAssetLibrary shaders");
                foreach (var item in manifest.asset_catalog)
                    if (!lib.ResolveFurniturePrefab(item.Key, item.Value)) Issue("Missing catalog asset", item.Key);
            }
            if (manifest.character_catalog.Count != 11) Issue("Expected eleven character prefabs","character_catalog");
            foreach (var item in manifest.character_catalog)
            {
                var prefab = lib.ResolveCharacterPrefab(item.Key,item.Value);
                if (!prefab) { Issue("Missing character prefab",item.Key); continue; }
                InspectTree(prefab);
                if (v21 && item.Key==Archetype.res_mci_walker)
                    InspectRehabSurfaces(prefab,lib.ResolveCharacterClips(item.Key,item.Value));
                if (!prefab.GetComponentInChildren<Renderer>(true)) Issue("Missing character geometry",item.Key);
                var bones = new HashSet<string>(prefab.GetComponentsInChildren<Transform>(true).Select(t => t.name));
                foreach (string bone in "Hips Spine Chest Head UpperArm_L UpperArm_R Forearm_L Forearm_R Thigh_L Thigh_R Calf_L Calf_R".Split(' '))
                    if (!bones.Contains(bone)) Issue("Missing bone",item.Key+"/"+bone);
                var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(prefab)) as ModelImporter;
                if (!importer || importer.animationType != ModelImporterAnimationType.Generic) Issue("Expected Generic rig",item.Key);
                var clips = lib.ResolveCharacterClips(item.Key,item.Value).Where(c => c && !c.legacy && !c.humanMotion && c.length > 0 &&
                    AnimationUtility.GetCurveBindings(c).Length > 0).Select(c => c.name.Split('|').Last()).Distinct().ToArray();
                s.character_clips.Add(item.Key+" = "+string.Join(", ",clips));
                foreach (string missing in Clips.Except(clips)) Issue("Missing baked clip",item.Key+"/"+missing);
                if (item.Key==Archetype.res_mci_walker || item.Key==Archetype.res_dementia_wheelchair)
                    InspectMobilityAid(item.Key,prefab,lib.ResolveCharacterClips(item.Key,item.Value));
            }
            s.verdict = s.violations.Count == 0 && s.console_errors == 0 ? "PASS" : "FAIL";
            s.completed=true;
        }
        static bool IsV3 => manifest.schema_version == "3.0.0";

        static void InspectSuites()
        {
            var suites = manifest.rooms.Where(r => r.room_type == "resident_single").ToArray();
            report.suites = suites.Length;
            if (suites.Length != 120 || manifest.layout_id != "v3_courtyard_4f_120suites") Issue("Suite inventory", manifest.layout_id);
            for (int f = 0; f < 4; ++f)
            {
                var storeys = manifest.floors.Where(item => item.floor_index == f).ToArray();
                var expected = Enumerable.Range(1,30).Select(n => $"R{f+1}{n:D2}").ToArray();
                var actual = suites.Where(r => r.floor_index == f && r.capacity == 1).Select(r => r.room_id).OrderBy(id => id).ToArray();
                if (storeys.Length != 1 || Math.Abs(storeys[0].y_offset_m - 3.2*f) > .0001 || !actual.SequenceEqual(expected))
                    Issue("Suite IDs, capacity or floor elevation", $"{f+1}F");
            }
        }

        static void InspectCity()
        {
            report.city_layout_sha256 = Hash("Assets/QingHeCareHome/Art/WhiteCity/WhiteCityLayout.json");
            report.city_streaming_sha256 = Hash("Assets/StreamingAssets/QingHeCareHome/WhiteCityLayout.json");
            if (report.city_layout_sha256 != report.city_streaming_sha256) report.v3_violations.Add("WhiteCityLayout SHA-256 mismatch.");
            var city = Object.FindObjectOfType<InfiniteWhiteCityRenderer>();
            if (!city) { report.v3_violations.Add("Missing InfiniteWhiteCityRenderer"); return; }
            report.city_initialized = city.IsInitialized;
            report.city_instances = city.TotalInstanceCount;
            report.city_draw_calls = city.ActiveDrawCallCount;
            report.city_coverage_m = city.MaxCoverageRadiusMeters;
            report.city_colliders = city.GetComponentsInChildren<Collider>(true).Length;
            if (!city.IsInitialized || report.city_instances < 100 || report.city_draw_calls <= 0 ||
                report.city_draw_calls > 36 || !(report.city_coverage_m >= 950) || report.city_colliders != 0)
                report.v3_violations.Add("White city initialization, draw budget, coverage or collider boundary failed.");
            if (report.mode != "play") InspectTree(city.gameObject);
        }

        static int smokeStep, smokeFrame;
        static readonly int[] SeekSequence = {360, 2100, 840, 3900, 840};

        static void SmokeFrame()
        {
            if (Time.frameCount == smokeFrame) return;
            smokeFrame = Time.frameCount;
            DrainLogs();
            if (smokeStep < SeekSequence.Length)
            {
                int tick = SeekSequence[smokeStep++];
                runtime.Seek(tick);
                report.seek_ticks.Add(runtime.CurrentFrame.tick);
                var error = Math.Abs(runtime.CurrentFrame.conservation?.conservation_error_min ?? double.PositiveInfinity);
                if (runtime.CurrentFrame.tick != tick || !(error < 1e-9)) report.v3_violations.Add("Seek or conservation at " + tick);
                if (!double.IsInfinity(error)) report.max_seek_conservation_error = Math.Max(report.max_seek_conservation_error, error);
                return;
            }
            var role = Object.FindObjectOfType<RoleplayController>();
            var dream = Object.FindObjectOfType<DreamscapeTheaterController>();
            var weather = Object.FindObjectOfType<WeatherAtmosphereController>();
            var cinema = Object.FindObjectOfType<CinemaDirectorController>();
            switch (smokeStep++ - SeekSequence.Length)
            {
                case 0:
                    var history = runtime.GetHistorySlice(840);
                    report.history_frames = history.Count;
                    if (history.Count == 0 || history.Any(f => f.tick > 840) ||
                        history.Zip(history.Skip(1), (a,b) => a.tick < b.tick).Any(ok => !ok))
                        report.v3_violations.Add("History not bounded and increasing at 840.");
                    var resident = runtime.CurrentFrame.agents.Where(a => a.role == Role.resident).OrderBy(a => a.mood).First();
                    role.EnterRoleplay(RoleplayRole.Caregiver, resident.room_id);
                    report.caregiver_entered = role.IsActive && role.ActiveRole == RoleplayRole.Caregiver;
                    void Outcome(RoleplayDialogueOutcomeDto result) => report.mood_delta = result.mood_delta;
                    runtime.Events.RoleplayDialogueResolved += Outcome;
                    try { role.TriggerCaregiverDialogue(CaregiverDialogueStyle.PatientReminisce, resident.agent_id); }
                    finally { runtime.Events.RoleplayDialogueResolved -= Outcome; }
                    break;
                case 1:
                    role.SwitchRole(RoleplayRole.ResidentWheelchair);
                    report.wheelchair_entered = role.IsActive && role.ActiveRole == RoleplayRole.ResidentWheelchair;
                    break;
                case 2:
                    role.ExitRoleplay();
                    report.roleplay_exited = !role.IsActive;
                    break;
                case 3:
                    dream.SetDreamscapeActive(true);
                    report.dream_entered = dream.IsActive;
                    report.dream_nodes = runtime.GetDreamscapeNodes().Count;
                    break;
                case 4:
                    dream.SetDreamscapeActive(false);
                    report.dream_exited = !dream.IsActive;
                    weather.SetWeather(WeatherPreset.GentleRain);
                    report.rain_selected = weather.ActiveWeather == WeatherPreset.GentleRain;
                    break;
                case 5:
                    weather.SetWeather(WeatherPreset.Sunny);
                    report.sunny_selected = weather.ActiveWeather == WeatherPreset.Sunny;
                    cinema.SetPhotoMode(true);
                    report.photo_entered = cinema.IsPhotoModeActive;
                    break;
                case 6:
                    cinema.SetPhotoMode(false);
                    report.photo_exited = !cinema.IsPhotoModeActive;
                    break;
                default:
                    report.smoke_completed = true;
                    if (!(report.caregiver_entered && report.wheelchair_entered && report.roleplay_exited &&
                        report.mood_delta > 0 && report.dream_entered && report.dream_exited && report.dream_nodes > 0 &&
                        report.rain_selected && report.sunny_selected && report.photo_entered && report.photo_exited))
                        report.v3_violations.Add("V4 runtime smoke failed.");
                    Stop();
                    break;
            }
        }

        static void InspectCampusScale()
        {
            var s = report.static_audit;
            var bounds = manifest.exterior_campus_bounds;
            var footprint = manifest.architecture?.footprint_bounds;
            if (bounds == null || footprint == null || (!IsV3 && (bounds.x_min != -68 || bounds.x_max != 68 || bounds.z_min != -52 || bounds.z_max != 52)) || footprint.x_max <= footprint.x_min ||
                footprint.z_max <= footprint.z_min || footprint.x_min < bounds.x_min || footprint.x_max > bounds.x_max ||
                footprint.z_min < bounds.z_min || footprint.z_max > bounds.z_max)
                Issue("Exterior campus extent","manifest");
            else
            {
                s.building_area_m2 = (footprint.x_max-footprint.x_min)*(footprint.z_max-footprint.z_min);
                s.surrounding_area_m2 = (bounds.x_max-bounds.x_min)*(bounds.z_max-bounds.z_min)-s.building_area_m2;
                s.surrounding_to_building_ratio = s.surrounding_area_m2/s.building_area_m2;
                if (!IsV3 && (s.surrounding_to_building_ratio < 4 || Math.Round(s.surrounding_to_building_ratio,2) != 6.04))
                    Issue("Exterior surrounding area ratio","manifest");
            }
            var parts = campus ? campus.GetComponentsInChildren<Renderer>(true) : Array.Empty<Renderer>();
            s.campus_renderers = parts.Length;
            if (parts.Length > 0)
            {
                var combined = parts[0].bounds;
                foreach (var part in parts) combined.Encapsulate(part.bounds);
                s.campus_renderer_span_m = combined.size;
            }
            if (!Finite(s.campus_renderer_span_m) || s.campus_renderer_span_m.x < (bounds?.x_max - bounds?.x_min - 2 ?? 0) || s.campus_renderer_span_m.z < (bounds?.z_max - bounds?.z_min - 2 ?? 0))
                Issue("Exterior campus renderer span","ExteriorCampus");
        }

        static void InspectRehabSurfaces(GameObject prefab,AnimationClip[] clips)
        {
            var room=manifest.rooms.First(r=>r.room_type=="rehab_therapy");
            var root=new GameObject("Rehab surface audit");
            try
            {
                var model=Object.Instantiate(prefab,root.transform);
                var presenter=root.AddComponent<CharacterMotionPresenter>();
                const string id="spatial-audit-rehab";
                presenter.Initialize(id,"resident",model.transform);
                presenter.BindSpatialContext(manifest,ward);
                presenter.BindAnimationClips(clips);
                foreach (var a in room.anchors.Where(a=>a.asset_key=="furniture_therapy_bed" || a.asset_key=="furniture_wellness_chair"))
                {
                    bool bed=a.asset_key=="furniture_therapy_bed";
                    var point=FloorRouteGraph.XZ(a.pos);
                    presenter.ApplyState(new AgentVisualState {AgentId=id,Role="resident",Archetype=Archetype.res_mci_walker,
                        RoomId=room.room_id,FloorIndex=room.floor_index,WorldPosXZ=point,Pose=bed ? "lying" : "sit_chair"},true);
                    if (presenter.ActiveClipName!=(bed ? "LieInBed" : "SitChair") || XZ(presenter.LogicalPosition)!=point ||
                        Mathf.Abs(model.transform.localPosition.y-(bed ? .08f : 0f))>=.001f)
                        Issue("Rehab surface alignment",a.slot_id,room);
                }
            }
            finally { Object.DestroyImmediate(root); }
        }
        static void InspectDiningRoutes(RoomDefinitionDto room,Transform root)
        {
            if (IsV3 || manifest.schema_version=="2.1.0")
            {
                var chairs=room.anchors.Where(a=>a.slot_id.StartsWith("dining_chair_")).ToArray();
                if (chairs.Length < 32 || room.doors.Length == 0) Issue("Dining seat route","Expected 32 or more chairs and a doorway",room);
                var waypoints=new List<Vector2>();
                foreach (var door in room.doors)
                foreach (var seat in chairs)
                {
                    report.static_audit.dining_routes_checked++;
                    if (!binder.FloorRouteGraph.TryBuildSameFloorPath(room.floor_index,room.room_id,FloorRouteGraph.XZ(door.pos),
                        room.room_id,FloorRouteGraph.XZ(seat.pos),waypoints))
                        Issue("Dining seat route",door.door_id+" to "+seat.slot_id,room);
                }
                return;
            }
            var sofa=room.anchors.FirstOrDefault(a=>a.slot_id=="dining_tv_sofa");
            if (sofa==null) { Issue("Dining sofa route","Missing sofa",room); return; }
            var chair=room.anchors.First(a=>a.slot_id=="dining_tv_chair");
            var center=FloorRouteGraph.XZ(sofa.pos);
            RoomBoundsDto Box(float x0,float x1,float z0,float z1) =>
                new RoomBoundsDto {x_min=x0-.15f,x_max=x1+.15f,z_min=z0-.15f,z_max=z1+.15f};
            var meshes=root.Find(sofa.slot_id+"_"+sofa.asset_key).GetComponentsInChildren<Renderer>(true);
            var bounds=meshes[0].bounds;
            foreach (var mesh in meshes) bounds.Encapsulate(mesh.bounds);
            var boxes=new[]{Box(center.x-1.07f,center.x+1.07f,center.y-.43f,center.y+.43f),
                Box(bounds.min.x,bounds.max.x,bounds.min.z,bounds.max.z)};
            var starts=room.doors.Select(d=>(d.door_id,FloorRouteGraph.XZ(d.pos))).Concat(
                room.anchors.Where(a=>a.asset_key=="furniture_dining_chair").Select(a=>(a.slot_id,FloorRouteGraph.XZ(a.pos))));
            var path=new List<Vector2>();
            foreach (var (id,start) in starts)
            foreach (var goal in new[]{chair,sofa})
            {
                var end=FloorRouteGraph.XZ(goal.pos);
                report.static_audit.dining_routes_checked++;
                bool clear=binder.FloorRouteGraph.TryBuildSameFloorPath(room.floor_index,room.room_id,start,room.room_id,end,path) &&
                    path.Count>=2 && path[0]==start && path.Last()==end;
                for (int i=1;clear && i<path.Count;i++)
                {
                    // The sofa's own seat transfer terminates at the cushion; all walking
                    // segments (including every segment to the TV chair) must clear both boxes.
                    if (goal==sofa && i==path.Count-1)
                        clear=!boxes.Any(b=>Inside(b,path[i-1])) && Vector2.Distance(path[i-1],end)<=1.30f;
                    else clear=!boxes.Any(b=>Clip(b,path[i-1],path[i],out _,out _));
                }
                if (!clear) Issue("Dining sofa route",id+" to "+goal.slot_id,room,detail:string.Join(" / ",path));
            }
        }

        static void InspectMobilityAid(string archetype,GameObject prefab,AnimationClip[] clips)
        {
            var root=new GameObject("Mobility aid audit");
            try
            {
                var model=Object.Instantiate(prefab,root.transform);
                var aid=model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>
                    t.name.Equals("Prop_Aid",StringComparison.OrdinalIgnoreCase));
                if (!aid) { Issue("Mobility aid scale",archetype,detail:"Prop_Aid missing"); return; }
                var presenter=root.AddComponent<CharacterMotionPresenter>();
                presenter.Initialize("audit","resident",model.transform);
                presenter.BindAnimationClips(clips);
                var animate=typeof(CharacterMotionPresenter).GetMethod("Animate",BindingFlags.NonPublic|BindingFlags.Instance);
                var state=new AgentVisualState {AgentId="audit",Role="resident",Archetype=archetype,Pose="idle"};
                presenter.ApplyState(state,true);
                foreach (var (pose,velocity,clip) in new[]{("sit_chair",0f,"SitChair"),("walk",1f,"WalkWalker"),
                    ("sit_sofa",0f,"SitSofa"),("idle",0f,"Idle"),("lying",0f,"LieInBed"),("conversation",0f,"Converse"),
                    ("agitated",0f,"Agitated"),("bedside_care",0f,"BedsideCare")})
                {
                    state.Pose=pose;
                    presenter.ApplyState(state,false);
                    bool walker=archetype==Archetype.res_mci_walker;
                    float expected=walker && clip is ("SitChair" or "SitSofa" or "LieInBed") ? .001f : 1;
                    float initial=aid.localScale.x;
                    for (int frame=0;frame<15;frame++)
                    {
                        animate.Invoke(presenter,new object[]{1f/60,velocity,false});
                        if (frame==0 && walker && Mathf.Abs(initial-expected)>.01f &&
                            !(aid.localScale.x>Mathf.Min(initial,expected) && aid.localScale.x<Mathf.Max(initial,expected)))
                            Issue("Mobility aid scale",archetype+"/"+pose,detail:"Missing blend on the first frame.");
                    }
                    report.static_audit.mobility_aid_checks++;
                    if ((walker && presenter.ActiveClipName!=clip) || (aid.localScale-Vector3.one*expected).sqrMagnitude>1e-8f)
                        Issue("Mobility aid scale",archetype+"/"+pose,detail:$"{presenter.ActiveClipName}: expected {expected}, observed {aid.localScale:F4}");
                }
                if (archetype==Archetype.res_dementia_wheelchair)
                foreach (var clip in clips.Where(c=>c && Clips.Contains(c.name.Split('|').Last())))
                {
                    clip.SampleAnimation(model,clip.length*.5f);
                    report.static_audit.mobility_aid_checks++;
                    if ((aid.localScale-Vector3.one).sqrMagnitude>1e-8f)
                        Issue("Mobility aid scale",archetype+"/"+clip.name,detail:"Wheelchair clip changes aid scale.");
                }
            }
            finally { Object.DestroyImmediate(root); }
        }
        static void Issue(string check, string prop, RoomDefinitionDto room = null, Bounds box = default, float overflow = 0, string detail = null)
        {
            report.static_audit.violations.Add(new Finding { check = check, prop_name = prop, room_id = room?.room_id,
                floor_index = room?.floor_index ?? -1, world_min = box.min, world_max = box.max, overflow_m = overflow, detail = detail });
        }
        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
        static void InspectTree(GameObject root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                report.static_audit.transforms++;
                var q = t.localRotation;
                var scale = t.localScale;
                if (!Finite(t.position) || !Finite(t.localPosition) || !Finite(q.x) || !Finite(q.y) ||
                    !Finite(q.z) || !Finite(q.w) || !Finite(scale) || !Finite(t.lossyScale) || scale.x <= 0 || scale.y <= 0 || scale.z <= 0)
                {
                    if (campus && t.IsChildOf(campus)) report.static_audit.campus_transform_errors++;
                    Issue("Invalid transform",AnimationUtility.CalculateTransformPath(t,root.transform),detail:root.name);
                }
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                report.static_audit.renderers++;
                var path = root.name+"/"+AnimationUtility.CalculateTransformPath(r.transform,root.transform);
                if (!Finite(r.bounds.min) || !Finite(r.bounds.max)) Issue("Invalid renderer bounds",path);
                var mats = r.sharedMaterials;
                bool campusRenderer = campus && r.transform.IsChildOf(campus);
                if (mats.Length == 0)
                {
                    if (campusRenderer) report.static_audit.campus_material_errors++;
                    Issue("No material slots",path);
                }
                foreach (var mat in mats)
                {
                    var shader = mat ? mat.shader : null;
                    string pipeline = mat ? mat.GetTag("RenderPipeline",false,"") : "";
                    if (!shader || shader.name == "Hidden/InternalErrorShader" || !string.IsNullOrEmpty(pipeline) ||
                        shader.name.StartsWith("Universal Render Pipeline",StringComparison.OrdinalIgnoreCase) ||
                        shader.name.StartsWith("HDRP",StringComparison.OrdinalIgnoreCase) ||
                        (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null && !shader.isSupported))
                    {
                        if (campusRenderer) report.static_audit.campus_material_errors++;
                        Issue("Missing or incompatible material",path,detail:mat ? mat.name+" / "+(shader ? shader.name : "missing shader") : "null");
                    }
                }
            }
        }
        sealed class Prop
        {
            public string name;
            public Bounds box;
            public Renderer[] parts;
            public FurnitureAnchorDto anchor;
        }
        static void InspectRoom(RoomDefinitionDto room, Transform root)
        {
            var props = new List<Prop>();
            var anchors = room.anchors.Where(a => !string.IsNullOrEmpty(a.asset_key)).ToDictionary(a => a.slot_id+"_"+a.asset_key);
            foreach (Transform child in root)
            {
                var renderers = child.GetComponentsInChildren<Renderer>(true);
                anchors.TryGetValue(child.name,out var anchor);
                if (anchor != null) anchors.Remove(child.name);
                if (renderers.Length == 0)
                { if (anchor != null) Issue("Empty prop",child.name,room); continue; }
                var p = new Prop {name = child.name, anchor = anchor, box = renderers[0].bounds, parts = renderers};
                foreach (var r in renderers)
                {
                    p.box.Encapsulate(r.bounds);
                    if (renderers.Length>1)
                        CheckBounds(room,anchor,child.name+"/"+AnimationUtility.CalculateTransformPath(r.transform,child),r.bounds);
                }
                CheckBounds(room,anchor,child.name,p.box);
                props.Add(p);
                report.static_audit.props++;
            }
            foreach (var missing in anchors.Keys) Issue("Missing prop",missing,room);
            for (int i=0;i<props.Count;i++)
            for (int j=i+1;j<props.Count;j++)
            {
                var a = props[i]; var b = props[j];
                if (!a.box.Intersects(b.box) || SupportedStack(a,b) || SupportedStack(b,a) ||
                    TuckedChair(a,b) || TuckedChair(b,a)) continue;
                // Thin surface contact and open space between individual meshes do not count as heavy overlap.
                foreach (var ra in a.parts)
                {
                    var rb = b.parts.FirstOrDefault(r => Heavy(ra.bounds,r.bounds));
                    if (!rb) continue;
                    var lo = Vector3.Max(ra.bounds.min,rb.bounds.min);
                    var hi = Vector3.Min(ra.bounds.max,rb.bounds.max);
                    Issue("Heavy renderer AABB overlap",a.name+" / "+b.name,room,new Bounds((lo+hi)*.5f,hi-lo),
                        Mathf.Min((hi-lo).x,(hi-lo).y,(hi-lo).z),ra.name+" / "+rb.name);
                    break;
                }
            }
        }
        static bool TuckedChair(Prop table,Prop chair)
        {
            if (table.anchor?.asset_key!="furniture_dining_table" || chair.anchor?.asset_key!="furniture_dining_chair")
                return false;
            Vector3 depth=Vector3.Min(table.box.max,chair.box.max)-Vector3.Max(table.box.min,chair.box.min);
            return Mathf.Abs(chair.box.min.y-table.box.min.y)<.03f &&
                depth.x*depth.z <= .45f*chair.box.size.x*chair.box.size.z &&
                (chair.box.center.x<table.box.min.x || chair.box.center.x>table.box.max.x ||
                 chair.box.center.z<table.box.min.z || chair.box.center.z>table.box.max.z);
        }
        static bool SupportedStack(Prop support,Prop item)
        {
            if (!(support.anchor?.asset_key is "furniture_nightstand" or "furniture_sideboard" or "furniture_ensuite_vanity" or "furniture_kitchen_counter_pass" or "furniture_coffee_table" or "furniture_conservatory_potting_table") ||
                !(item.anchor?.asset_key is "prop_call_bell" or "prop_memory_card_stand" or "foliage_indoor_bonsai")) return false;
            float top = support.anchor.surface_height_m > 0 ? support.box.min.y + (float)support.anchor.surface_height_m : support.box.max.y;
            return Mathf.Abs(item.box.min.y-top)<=.025f &&
                item.box.min.x>=support.box.min.x-.02f && item.box.max.x<=support.box.max.x+.02f &&
                item.box.min.z>=support.box.min.z-.02f && item.box.max.z<=support.box.max.z+.02f;
        }
        static bool Heavy(Bounds a, Bounds b)
        {
            Vector3 depth = Vector3.Min(a.max,b.max)-Vector3.Max(a.min,b.min);
            if (depth.x <= .07f || depth.z <= .07f || depth.y <= .07f) return false;
            float Volume(Vector3 v) => v.x*v.y*v.z;
            return Volume(depth) > .3f*Mathf.Min(Volume(a.size),Volume(b.size));
        }
        static void CheckBounds(RoomDefinitionDto room,FurnitureAnchorDto anchor,string name,Bounds b)
        {
            Vector3 lo=b.min, hi=b.max;
            var inner = anchor?.mount_surface == "windowsill" || anchor?.asset_key?.Contains("curtain") == true
                ? room.bounds : room.inner_bounds;
            if (anchor?.mount_surface == "ensuite_interior")
                inner = room.ensuite_bath_bounds;
            float floor=(float)manifest.floors.First(f => f.floor_index == room.floor_index).y_offset_m;
            float height=(float)manifest.architecture.floor_height_m;
            if (lo.y < floor-.03f || hi.y > floor+height+.05f)
                Issue("Vertical bounds",name,room,b,Mathf.Max(floor-lo.y,hi.y-floor-height));
            if (anchor?.mount_surface == "corridor_exterior_wall")
            {
                var door = room.doors.Where(d => (d.connects_to ?? "").Contains("corridor"))
                    .OrderBy(d => Vector2.Distance(FloorRouteGraph.XZ(d.pos),FloorRouteGraph.XZ(anchor.pos))).FirstOrDefault();
                if (door == null) { Issue("Missing corridor wall",name,room,b); }
                else
                {
                    var d=FloorRouteGraph.XZ(door.pos); var wall=room.bounds;
                    double dx=Math.Min(Math.Abs(d.x-wall.x_min),Math.Abs(d.x-wall.x_max));
                    double dz=Math.Min(Math.Abs(d.y-wall.z_min),Math.Abs(d.y-wall.z_max));
                    float gap=dx<dz ? Mathf.Max(Mathf.Abs(lo.x-d.x),Mathf.Abs(hi.x-d.x)) :
                        Mathf.Max(Mathf.Abs(lo.z-d.y),Mathf.Abs(hi.z-d.y));
                    float pastEnd=dx<dz ? Mathf.Max((float)wall.z_min-lo.z,hi.z-(float)wall.z_max) :
                        Mathf.Max((float)wall.x_min-lo.x,hi.x-(float)wall.x_max);
                    float wallDistance=new Vector2(gap,Mathf.Max(0,pastEnd)).magnitude;
                    if (wallDistance>.25f) Issue("Exterior wall mount",name,room,b,wallDistance-.25f,
                        $"Maximum distance to corridor wall face {wallDistance:F4} m; normal {gap:F4} m, lateral {Mathf.Max(0,pastEnd):F4} m.");
                }
            }
            else if (inner==null) Issue("Missing inner bounds",name,room,b);
            else
            {
                float overflow=Mathf.Max((float)inner.x_min-lo.x,hi.x-(float)inner.x_max,(float)inner.z_min-lo.z,hi.z-(float)inner.z_max);
                if (overflow>.02f) Issue("Inner bounds",name,room,b,overflow);
            }
            var g=manifest.courtyard_restricted_bounds;
            if (g!=null && hi.x>g.x_min && lo.x<g.x_max && hi.z>g.z_min && lo.z<g.z_max)
                Issue("Courtyard penetration",name,room,b);
        }

        static void StartMotion()
        {
            DrainLogs();
            runtime.SetMode(DataSourceMode.Offline);
            runtime.Pause();
            runtime.Seek(435); // CareHomeRuntimeService raises TimelineSeek before publishing the replacement frame.
            if (runtime.CurrentFrame.tick != 435) throw new InvalidOperationException("Morning seek did not settle at tick 435.");
            ward.SetActiveFloor(WardDioramaAssembler.AllFloorsIndex,true);
            if (!ward.Agents.Values.Any(a => a && a.isActiveAndEnabled))
                throw new InvalidOperationException("The morning frame reached tick 435 but supplied no active character presenters. See console errors during initialization.");
            rooms = manifest.rooms.ToDictionary(r => r.room_id);
            // The registry has no public occupancy enumeration. Never call Resolve/Arrive from an observer.
            var field = typeof(FurnitureSlotRegistry).GetField("occupied", BindingFlags.Instance | BindingFlags.NonPublic);
            occupied = field?.GetValue(binder.FurnitureSlotRegistry) as IReadOnlyDictionary<string,(int,string,Vector2)>;
            if (occupied == null) throw new InvalidOperationException("Cannot inspect the runtime furniture occupancy table.");
            if (Mixer==null || SelectedClip==null) throw new InvalidOperationException("Cannot inspect runtime Generic clip blend weights.");
            cabVisual.Clear();
            foreach (var spec in manifest.elevators)
                cabVisual.Add(spec.shaft_index,ward.transform.Find("WardElevatorsRoot/ElevatorCab_"+spec.shaft_index));
            previous.Clear(); cabY.Clear(); firstMotionFailure.Clear();
            index = 0;
            seeded = false;
            Phase = "sample";
            StartRate();
            // The last subsystem runs once per player frame after all script Update/LateUpdate work,
            // including batch mode with no cameras or rendered end-of-frame coroutine.
            SetMotionHook(true);
        }
        static void SetMotionHook(bool active)
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            int stage=Array.FindIndex(loop.subSystemList,s=>s.type==typeof(UnityEngine.PlayerLoop.PostLateUpdate));
            if (stage<0) throw new InvalidOperationException("Missing PostLateUpdate player loop.");
            var post=loop.subSystemList[stage];
            var tail=post.subSystemList.Where(s=>s.type!=typeof(QingHeSpatialAudit)).ToList();
            if (active) tail.Add(new PlayerLoopSystem {type=typeof(QingHeSpatialAudit),updateDelegate=MotionFrame});
            post.subSystemList=tail.ToArray();
            loop.subSystemList[stage]=post;
            PlayerLoop.SetPlayerLoop(loop);
        }
        static void StartRate()
        {
            viewIndex=0; viewFrames=0; viewSeconds=0;
            ward.SetViewMode(Views[0].mode,Views[0].floor);
            Current.start_tick = runtime.CurrentFrame.tick;
            started = EditorApplication.timeSinceStartup;
            runtime.SetSpeed(Current.playback_speed);
            runtime.Play();
        }
        static void MotionFrame()
        {
            if (report == null || Phase != "sample") return;
            try
            {
                var s = Current;
                DrainLogs();
                float dt = Time.unscaledDeltaTime;
                if (!Finite(dt) || dt < 0 || !runtime.IsPlaying || runtime.Speed != s.playback_speed)
                    throw new InvalidOperationException("Invalid continuous playback clock.");
                SampleFrame(s,dt);
                if (!seeded)
                {
                    seeded = true;
                    started = EditorApplication.timeSinceStartup;
                    s.start_tick = runtime.CurrentFrame.tick;
                    return;
                }
                s.frames_sampled++;
                s.end_tick=runtime.CurrentFrame.tick;
                s.elapsed_seconds=(float)(EditorApplication.timeSinceStartup-started);
                bool complete = report.tick_budget > 0 ? s.end_tick-s.start_tick>=report.tick_budget :
                    s.elapsed_seconds >= (index == 2 ? 4 : 3) && s.end_tick>s.start_tick;
                viewFrames++;
                viewSeconds+=dt;
                var sampled = Views[viewIndex];
                bool section = IsV3 && (sampled.mode == FloorViewMode.SoloFloor || sampled.mode == FloorViewMode.StackedCutaway);
                bool atElevation = Mathf.Approximately(ward.GetFloorCurrentWorldY(sampled.floor), sampled.floor * 3.2f);
                if (viewIndex<Views.Length-1 && viewFrames>=3 && viewSeconds>=.55f && (!section || atElevation || viewSeconds >= 3f))
                {
                    if (section)
                    {
                        float y = ward.GetFloorCurrentWorldY(sampled.floor);
                        bool visible = Enumerable.Range(0, sampled.floor + 1).All(ward.IsFloorVisible);
                        report.section_observations.Add($"{s.playback_speed}x {sampled.mode} {sampled.floor+1}F Y={y:F3} lower+selected visible={visible}");
                        if (!atElevation || !visible) MotionIssue("Floor section elevation or visibility", sampled.mode.ToString(), sampled.floor);
                    }
                    var view=Views[++viewIndex];
                    ward.SetViewMode(view.mode,view.floor);
                    viewFrames=0; viewSeconds=0;
                }
                if (!complete || viewIndex<Views.Length-1 || viewFrames<3) return;
                // Allow a longer peak window for rare rides and care states; never mark absent coverage PASS.
                if (index == 2 && report.tick_budget == 0 && s.elapsed_seconds < 65 && MissingCoverage().Any()) return;
                for (int floor=0; floor<4; floor++)
                    if (s.solo_frames[floor]==0)
                        MotionIssue("SoloFloor background unsampled","Floor "+floor,floor);
                if (s.agent_samples == 0 || s.max_horizontal_step_m == 0) MotionIssue("No walking samples","population");
                if (index == 2)
                    foreach (var missing in MissingCoverage()) MotionIssue("Missing run coverage",missing);
                s.verdict = s.violations.Count == 0 && s.console_errors == 0 ? "PASS" : "FAIL";
                if (index == 2)
                {
                    if (IsV3)
                    {
                        runtime.Pause();
                        SetMotionHook(false);
                        smokeStep = 0;
                        smokeFrame = -1;
                        Phase = "smoke";
                    }
                    else Stop();
                    return;
                }
                index++;
                StartRate();
            }
            catch (Exception ex) { Fail(ex.ToString()); }
        }
        static IEnumerable<string> MissingCoverage()
        {
            var poses = report.playmode_audit.SelectMany(s=>s.postures_observed);
            foreach (var pose in RequiredPoses.Except(poses)) yield return pose;
            var lifts = report.playmode_audit.SelectMany(s=>s.shafts_used);
            foreach (int shaft in manifest.elevators.Select(e=>e.shaft_index).Except(lifts)) yield return "Floor transition in shaft "+shaft;
        }
        static Vector2 XZ(Vector3 p) => new Vector2(p.x,p.z);
        static void MotionIssue(string check,string subject,int floor=-1,Vector3 from=default,Vector3 to=default,float excess=0)
        {
            // Preserve first evidence per speed/agent/check; encounter counters count every event.
            if (!firstMotionFailure.Add(index+"|"+check+"|"+subject)) return;
            Current.violations.Add(new Finding {check=check,prop_name=subject,floor_index=floor,tick=runtime.CurrentFrame.tick,
                world_min=from,world_max=to,overflow_m=excess});
        }
        static void SampleFrame(Speed s,float dt)
        {
            var view=Views[viewIndex];
            if (view.mode!=ward.ActiveViewMode || view.floor!=ward.SelectedFloorIndex)
                MotionIssue("Unexpected floor view",view.mode+" "+view.floor);
            if (view.mode == FloorViewMode.SoloFloor)
            {
                s.solo_frames[view.floor]++;
                bool campusVisible = campus && campus.gameObject.activeInHierarchy;
                bool plinthVisible = plinth && plinth.gameObject.activeInHierarchy;
                if (!campusVisible) MotionIssue("SoloFloor background inactive","ExteriorCampus "+view.floor,view.floor);
                if (!plinthVisible) MotionIssue("SoloFloor background inactive","CourtyardPlinth "+view.floor,view.floor);
                if (campusVisible && plinthVisible) s.solo_background_visible_frames[view.floor]++;
            }
            var activeIds=new HashSet<string>(runtime.CurrentFrame.agents.Select(a=>a.agent_id));
            foreach (string id in activeIds)
                if (!ward.Agents.ContainsKey(id)) MotionIssue("Missing presenter",id);
            int visibleCount=0;
            var stationary = new List<(string id,int floor,Vector2 p)>();
            var slots = new Dictionary<(int,string,Vector2),string>();
            var seen = new HashSet<string>();
            foreach (var cab in binder.TwinElevatorController.Cabs)
            {
                int shaft=cab.Spec.shaft_index;
                var mesh=cabVisual[shaft];
                var center=FloorRouteGraph.XZ(cab.Spec.cab_center);
                var cabPosition=ward.MapLogicalElevatorPosToVisual(cab.WorldY,new Vector3(center.x,0f,center.y));
                if (!Finite(cab.WorldY) || cab.WorldY < -.02f || cab.WorldY > ward.GetFloorYOffset(3)+.02f ||
                    !mesh || (mesh.gameObject.activeInHierarchy && Vector3.Distance(mesh.position,cabPosition)>.05f))
                    MotionIssue("Cab outside shaft or rendered height mismatch","shaft "+shaft);
                if (cabY.TryGetValue(shaft,out float old) && Mathf.Abs(cab.WorldY-old)>2.2f*s.playback_speed*dt+.02f)
                    MotionIssue("Cab speed","shaft "+shaft);
                cabY[shaft]=cab.WorldY;
            }
            foreach (var pair in ward.Agents)
            {
                var a=pair.Value;
                if (!a) { MotionIssue("Missing presenter",pair.Key); continue; }
                bool live=activeIds.Contains(pair.Key);
                bool floorVisible = ward.IsFloorVisible(a.VisualFloorIndex);
                if (a.isActiveAndEnabled!=(live && floorVisible))
                    MotionIssue("Floor visibility",pair.Key,a.VisualFloorIndex);
                if (!live) continue;
                if (a.isActiveAndEnabled)
                {
                    visibleCount++;
                    var logical=a.LogicalPosition;
                    var expected=a.IsRidingElevator ? ward.MapLogicalElevatorPosToVisual(logical.y,new Vector3(logical.x,0f,logical.z))
                        : logical+ward.GetFloorCurrentWorldOffset(a.VisualFloorIndex);
                    float error=Vector3.Distance(a.transform.position,expected);
                    s.attachment_samples++;
                    s.max_attachment_error_m=Mathf.Max(s.max_attachment_error_m,error);
                    if (!Finite(error) || error>=.01f) MotionIssue("Floor attachment",pair.Key,a.VisualFloorIndex,expected,a.transform.position,error);
                }
                seen.Add(pair.Key);
                var p=a.LogicalPosition;
                int floor=a.VisualFloorIndex;
                var now=new Sample {pos=p,floor=floor,riding=a.IsRidingElevator,teleports=a.TotalTeleportCount,room=a.CurrentRoomId};
                bool have=previous.TryGetValue(pair.Key,out var old);
                previous[pair.Key]=now;
                if (!have) continue; // spawn or first sample after explicit seek
                s.agent_samples++;
                float step=Vector2.Distance(XZ(p),XZ(old.pos));
                float allowed=1.25f*s.playback_speed*dt+.002f;
                s.max_horizontal_step_m=Mathf.Max(s.max_horizontal_step_m,step);
                if (dt>0) s.max_observed_speed_mps=Mathf.Max(s.max_observed_speed_mps,step/dt);
                var mixer=(AnimationMixerPlayable)Mixer.GetValue(a);
                int selected=(int)SelectedClip.GetValue(a);
                if (!mixer.IsValid() || selected<0 || selected>=mixer.GetInputCount())
                    MotionIssue("Unbound character animation",pair.Key,floor,p,p);
                else if (mixer.GetInputWeight(selected)>.05f)
                {
                    var clip=((AnimationClipPlayable)mixer.GetInput(selected)).GetAnimationClip();
                    if (!clip || clip.name.Split('|').Last()!=a.ActiveClipName)
                        MotionIssue("Bound clip differs from presented posture",pair.Key,floor,p,p);
                    else if (!s.postures_observed.Contains(a.ActiveClipName)) s.postures_observed.Add(a.ActiveClipName);
                }
                int count=Math.Max(0,now.teleports-old.teleports);
                if (step>allowed || now.teleports!=0)
                {
                    s.teleports+=Math.Max(count,step>allowed ? 1 : 0);
                    MotionIssue("Teleport or excessive step",pair.Key,floor,old.pos,p,Mathf.Max(0,step-allowed));
                }
                if (!Finite(p) || floor<0 || floor>=ward.FloorCount || (!now.riding && Mathf.Abs(p.y-ward.GetFloorYOffset(floor))>.05f))
                    MotionIssue("Invalid character elevation",pair.Key,floor,old.pos,p);
                if (binder.FloorRouteGraph.SegmentCrossesCourtyard(XZ(old.pos),XZ(p)))
                {
                    s.courtyard_crossings++;
                    MotionIssue("Swept courtyard crossing",pair.Key,floor,old.pos,p);
                }
                if (floor!=old.floor)
                {
                    s.elevator_transitions++;
                    var cab=binder.TwinElevatorController.Cabs.FirstOrDefault(c=>Inside(c.Spec.shaft_bounds,XZ(p),.04f) &&
                        Inside(c.Spec.shaft_bounds,XZ(old.pos),.04f) && Mathf.Abs(c.WorldY-p.y)<.06f);
                    if (cab==null || !(now.riding || old.riding)) MotionIssue("Floor change outside riding cab",pair.Key,floor,old.pos,p);
                    else if (!s.shafts_used.Contains(cab.Spec.shaft_index)) s.shafts_used.Add(cab.Spec.shaft_index);
                }
                if (step>.00001f && !Walkable(old,now)) MotionIssue("Swept wall crossing",pair.Key,floor,old.pos,p);
                if (step>.00001f && !a.IsTransferringAtSofa &&
                    (binder.FloorRouteGraph.CrossesSofa(old.room,XZ(old.pos),XZ(p)) ||
                     (now.room!=old.room && binder.FloorRouteGraph.CrossesSofa(now.room,XZ(old.pos),XZ(p)))))
                    MotionIssue("Swept sofa crossing",pair.Key,floor,old.pos,p);
                if (now.riding || step>.00001f || a.LastFrameHorizontalStepMeters>.00001f) continue;
                if (occupied.TryGetValue(pair.Key,out var key))
                {
                    if (slots.TryGetValue(key,out string other)) MotionIssue("Shared occupied slot",other+"/"+pair.Key,floor,old.pos,p);
                    else slots.Add(key,pair.Key);
                }
                foreach (var other in stationary)
                    if (floor==other.floor && (XZ(p)-other.p).sqrMagnitude<.25f*.25f)
                        MotionIssue("Stationary overlap",other.id+"/"+pair.Key,floor,new Vector3(other.p.x,p.y,other.p.y),p);
                stationary.Add((pair.Key,floor,XZ(p)));
            }
            if (visibleCount>0 && !s.views_sampled.Contains(view.mode+" "+view.floor)) s.views_sampled.Add(view.mode+" "+view.floor);
            if (visibleCount==0) MotionIssue("No visible character samples",view.mode+" "+view.floor);
            foreach (string id in previous.Keys.Where(k=>!seen.Contains(k)).ToArray()) previous.Remove(id);
        }
        static bool Inside(RoomBoundsDto b,Vector2 p,float tolerance=0) =>
            p.x>=b.x_min-tolerance && p.x<=b.x_max+tolerance && p.y>=b.z_min-tolerance && p.y<=b.z_max+tolerance;
        // Exact segment/rectangle interval. Check architectural thresholds along the measured chord.
        static bool Clip(RoomBoundsDto box,Vector2 a,Vector2 b,out float enter,out float leave)
        {
            float lo=0,hi=1;
            bool Axis(float p,float d,float min,float max)
            {
                if (Mathf.Abs(d)<1e-8f) return p>=min && p<=max;
                float x=(min-p)/d,y=(max-p)/d;
                lo=Mathf.Max(lo,Mathf.Min(x,y)); hi=Mathf.Min(hi,Mathf.Max(x,y));
                return lo<=hi;
            }
            bool hit=Axis(a.x,b.x-a.x,(float)box.x_min,(float)box.x_max) &&
                Axis(a.y,b.y-a.y,(float)box.z_min,(float)box.z_max);
            enter=lo; leave=hi; return hit;
        }
        static bool Walkable(Sample before,Sample after)
        {
            var graph=binder.FloorRouteGraph;
            Vector2 a=XZ(before.pos), b=XZ(after.pos);
            string start=graph.Locate(before.floor,a,before.room), end=graph.Locate(after.floor,b,after.room);
            if (start==null || end==null) return false;
            var r=rooms[start]; var t=rooms[end];
            foreach (var bounds in new[]{r.ensuite_bath_bounds,t.ensuite_bath_bounds})
                if (bounds!=null && Clip(bounds,a,b,out _,out _)) return false;
            foreach (var spec in manifest.elevators)
            {
                if (!Clip(spec.shaft_bounds,a,b,out float enter,out float leave)) continue;
                // Boarding and alighting may cross the shaft perimeter only at the cab door.
                var door=FloorRouteGraph.XZ(spec.door_pos);
                if (!Inside(spec.shaft_bounds,a,.0001f) && Vector2.Distance(Vector2.Lerp(a,b,enter),door)>spec.door_width_m*.5+.002 ||
                    !Inside(spec.shaft_bounds,b,.0001f) && Vector2.Distance(Vector2.Lerp(a,b,leave),door)>spec.door_width_m*.5+.002) return false;
            }
            if (start==end) return true;
            if (!Clip(r.bounds,a,b,out _,out float exit) || !Clip(t.bounds,a,b,out float entry,out _) ||
                Vector2.Distance(Vector2.Lerp(a,b,exit),Vector2.Lerp(a,b,entry))>.02f) return false;
            var crossing=Vector2.Lerp(a,b,exit);
            return r.doors.Where(d=>d.connects_to==end).Concat(t.doors.Where(d=>d.connects_to==start))
                .Any(d=>Vector2.Distance(crossing,FloorRouteGraph.XZ(d.pos))<=d.width_m*.5+.002);
        }

        static string Markdown(Report r)
        {
            var b=new StringBuilder("# QingHe spatial and motion audit\n\n");
            b.AppendLine($"**{(r.overall_passed ? "PASS" : "FAIL")}** · {r.timestamp_utc} · Unity {r.unity_version} · {r.mode}");
            b.AppendLine($"\nManifest {r.manifest_schema_version} · SHA-256 `{r.manifest_sha256}`");
            if (r.manifest_schema_version == "3.0.0")
            {
                if (r.mode != "play") b.AppendLine($"Single suites: {r.suites}");
                b.AppendLine($"WhiteCityLayout SHA-256 art={r.city_layout_sha256}, streaming={r.city_streaming_sha256}");
                b.AppendLine($"White city initialized={r.city_initialized}, draws={r.city_draw_calls}, instances={r.city_instances}, radius={r.city_coverage_m:F1} m, colliders={r.city_colliders}");
                if (r.mode != "static")
                {
                    foreach (var sample in r.section_observations) b.AppendLine("- " + sample);
                    b.AppendLine($"Seek ticks {string.Join(", ",r.seek_ticks)}, history frames={r.history_frames}, maximum conservation error={r.max_seek_conservation_error:G17} min");
                    b.AppendLine($"Caregiver={r.caregiver_entered}, mood delta={r.mood_delta}, wheelchair={r.wheelchair_entered}, exit={r.roleplay_exited}");
                    b.AppendLine($"Dream entered={r.dream_entered}, nodes={r.dream_nodes}, exited={r.dream_exited}, rain={r.rain_selected}, sunny={r.sunny_selected}, photo on/off={r.photo_entered}/{r.photo_exited}, smoke completed={r.smoke_completed}, console errors={r.smoke_console_errors}");
                }
                foreach (var finding in r.v3_violations) b.AppendLine("- " + finding);
            }
            b.AppendLine("\n| Check | Verdict | Evidence |\n|---|---|---|");
            var s=r.static_audit;
            b.AppendLine($"| Static geometry, materials and rigs | {s.verdict} | {s.rooms} rooms, {s.props} props, {s.renderers} renderers, {s.violations.Count} violations |");
            if (s.completed)
            {
                void Row(string label,params string[] checks)
                {
                    int count=s.violations.Count(f=>checks.Contains(f.check));
                    b.AppendLine($"| {label} | {(count==0 ? "PASS" : "FAIL")} | {count} findings |");
                }
                bool scalePassed = !s.violations.Any(f => f.check.StartsWith("Exterior campus") || f.check=="Exterior surrounding area ratio")
                    && s.campus_material_errors==0 && s.campus_transform_errors==0;
                b.AppendLine($"| Exterior surrounding world | {(scalePassed ? "PASS" : "FAIL")} | {s.surrounding_area_m2:F2} / {s.building_area_m2:F2} m² = {s.surrounding_to_building_ratio:F2}×; renderer span {s.campus_renderer_span_m.x:F2} × {s.campus_renderer_span_m.z:F2} m, {s.campus_renderers} renderers, {s.campus_material_errors} material and {s.campus_transform_errors} transform errors |");
                Row("Manifest and SHA-256 parity","Manifest schema/counts/content hash");
                Row("Architecture, rooms and prop presence","Missing or duplicate architecture","Missing room","Empty prop","Missing prop","Missing catalog asset");
                Row("Furniture bounds and exterior wall mounts","Invalid renderer bounds","Missing inner bounds","Inner bounds","Vertical bounds","Missing corridor wall","Exterior wall mount");
                Row("Courtyard clearance and sibling penetration","Courtyard penetration","Heavy renderer AABB overlap");
                if (r.manifest_schema_version=="2.1.0") Row("Therapy bed and wellness chair posture heights","Rehab surface alignment");
                Row("Transform sanity","Invalid transform");
                Row($"Dining furniture access ({s.dining_routes_checked} routes)","Dining sofa route","Dining seat route");
                Row($"Walker and wheelchair aids ({s.mobility_aid_checks} pose checks)","Mobility aid scale");
                Row("Built-in materials","No material slots","Missing or incompatible material");
                Row("Character rigs and baked clips","Expected eleven character prefabs","Missing character prefab","Missing character geometry","Missing bone","Expected Generic rig","Missing baked clip");
            }
            b.AppendLine($"| Console errors and exceptions | {(r.console_errors.Count==0 ? "PASS" : "FAIL")} | {r.console_errors.Count} |");
            if (!string.IsNullOrEmpty(r.setup_error)) b.AppendLine("| Setup / completion | ERROR | See diagnostic below |");
            foreach (var m in r.playmode_audit)
                b.AppendLine($"| Motion {m.playback_speed}x | {m.verdict} | ticks {m.start_tick}–{m.end_tick}, {m.frames_sampled} frames, {m.attachment_samples} attachment samples, max error {m.max_attachment_error_m:F5} m, {m.views_sampled.Count} views, {m.violations.Count} violations |");
            foreach (var m in r.playmode_audit)
            {
                bool visible = m.solo_frames.All(n=>n>0) && m.solo_frames.SequenceEqual(m.solo_background_visible_frames);
                var counts=Enumerable.Range(0,4).Select(i=>$"{i+1}F {m.solo_background_visible_frames[i]}/{m.solo_frames[i]}");
                b.AppendLine($"| SoloFloor campus + courtyard at {m.playback_speed}x | {(visible ? "PASS" : "FAIL")} | {string.Join(", ",counts)} frames active |");
            }
            if (r.playmode_audit.Count>0)
            {
                b.AppendLine("\n| Speed | Max step (m) | Max speed (m/s) | Teleports | Courtyard crossings | Floor changes | Shafts | Console errors | Observed clips |\n|---|---:|---:|---:|---:|---:|---|---:|---|");
                foreach (var m in r.playmode_audit)
                    b.AppendLine($"| {m.playback_speed}x | {m.max_horizontal_step_m:F4} | {m.max_observed_speed_mps:F3} | {m.teleports} | {m.courtyard_crossings} | {m.elevator_transitions} | {string.Join(", ",m.shafts_used)} | {m.console_errors} | {string.Join(", ",m.postures_observed)} |");
            }
            if (!string.IsNullOrEmpty(r.setup_error)) b.AppendLine("\n```\n"+r.setup_error+"\n```");
            var findings=s.violations.Concat(r.playmode_audit.SelectMany(m=>m.violations));
            foreach (var group in findings.GroupBy(f=>f.check)) b.AppendLine($"\n- {group.Key} — {group.Count()}. First subject: {group.First().room_id} {group.First().prop_name}");
            b.AppendLine("\nFull coordinates, joint/clip availability, console stacks and per-speed findings are in spatial-audit.json.");
            return b.ToString();
        }
    }
}
