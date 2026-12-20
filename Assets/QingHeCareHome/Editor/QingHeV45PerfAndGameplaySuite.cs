using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using QingHeCareHome.Bridge;
using QingHeCareHome.Core;
using QingHeCareHome.UI;
using QingHeCareHome.World;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace QingHeCareHome.Editor
{
    [InitializeOnLoad]
    public static class QingHeV45PerfAndGameplaySuite
    {
        private const string ScenePath = "Assets/QingHeCareHome/Scenes/QingHeCareHome.unity";
        private const string Workspace = @"C:\Users\Vance\orca\workspaces\养老院研究\porbeagle";
        private const string DefaultOutDir = Workspace + @"\outputs\v4_5_perf_and_captures";
        private const string Prefix = "QingHe_V45Suite_";
        private const string ActiveKey = Prefix + "Active";
        private const string OutKey = Prefix + "Out";
        private const string ModeKey = Prefix + "Mode";
        private const string CliKey = Prefix + "Cli";
        private const string SoftKey = Prefix + "Soft";
        private const string StartKey = Prefix + "Start";
        private const string ExitKey = Prefix + "ExitCode";
        private const int Samples = 120;
        private const int Warmup = 36;
        private const int QhdWidth = 2560;
        private const int QhdHeight = 1440;
        private const int MorningTick = 3420;
        private const int DayTick = 3495;
        private const int DuskTick = 3945;
        private const int DreamTick = 4200;
        private const int CityCount = 5334;
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const string SuiteTag = "[QingHeV45Suite]";
        private static readonly Vector3 FamilyBridge = new Vector3(1.8f, 0.58f, 44.5f);
        private static readonly Vector3 Boardwalk = new Vector3(14.5f, 0.09f, 64.55f);
        private static readonly Vector3 SouthGarden = new Vector3(-12.5f, 0f, -46.5f);
        private static readonly string[] ScenarioNames =
        {
            "01_FullBuilding_Overview", "02_Cutaway_1F", "03_Cutaway_2F_Rehab",
            "04_Cutaway_3F_Activity", "05_Cutaway_4F_Conservatory", "06_Roleplay_Caregiver_Indoor",
            "07_Roleplay_Family_LotusBridge", "08_Roleplay_Wheelchair_Boardwalk",
            "09_Roleplay_Dialogue_EmpathyRipple", "10_Dreamscape_Nocturnal"
        };
        private static readonly string[] ShotNames =
        {
            "01_v45_overview_golden_dusk_qhd.png", "02_v45_overview_bright_day_qhd.png",
            "03_v45_cutaway_2f_rehab_qhd.png", "04_v45_autocutaway_suite_zoom_qhd.png",
            "05_v45_doubleclick_drop_transition_qhd.png", "06_v45_roleplay_caregiver_corridor_qhd.png",
            "07_v45_roleplay_caregiver_dialogue_ethics_qhd.png", "08_v45_roleplay_caregiver_empathy_feedback_qhd.png",
            "09_v45_roleplay_family_lotus_bridge_stroll_qhd.png", "10_v45_roleplay_wheelchair_arch_bridge_pitch_qhd.png",
            "11_v45_roleplay_wheelchair_boardwalk_dialogue_qhd.png", "12_v45_roleplay_south_garden_campus_qhd.png",
            "13_v45_spectacle_empathy_ripple_beacon_qhd.png", "14_v45_qoder_dreamscape_memory_ribbons_qhd.png"
        };
        private static readonly string[] Highlights =
        {
            "Golden Dusk campus, White City and live HUD", "Bright Day telephoto campus and guidance",
            "2F rehab cutaway and instanced interiors", "Suite proximity cutaway and bedside cue",
            "Double-click swoop landing, zone and reticle", "Caregiver corridor and contextual reticle",
            "Bedside ethics choices, cognitive tier and memory card", "Empathetic turn feedback and world caption",
            "Family reminiscence and wheelchair stroll at the Lotus bridge", "Wheelchair eye height and Lotus bridge incline",
            "Waterfront viewpoint and contemplation dialogue", "South arrival garden and accessible campus",
            "Watercolor wave, landmark light and memory filament", "Nocturnal dream ribbons with daytime memory"
        };
        private static readonly ConcurrentQueue<string> Errors = new ConcurrentQueue<string>();
        private static Run _run;
        private static bool _hooked;
        private static bool _listening;
        private static bool _finishing;

        static QingHeV45PerfAndGameplaySuite()
        {
            EditorApplication.update += PumpEditor;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            if (SessionState.GetBool(ActiveKey, false))
                Listen();
        }

        [MenuItem("QingHe Care Home/V4.5 QA/Run Full Perf (1080p+QHD) & 14x QHD Capture Suite")]
        public static void RunFullSuiteBatch() => Start("all");

        [MenuItem("QingHe Care Home/V4.5 QA/Run Perf Benchmark Only (1080p+QHD)")]
        public static void RunPerfOnlyBatch() => Start("perf");

        [MenuItem("QingHe Care Home/V4.5 QA/Run 14x QHD Captures Only")]
        public static void RunCapturesOnlyBatch() => Start("capture");

        private static void Start(string mode)
        {
            if (SessionState.GetBool(ActiveKey, false))
                return;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException(SuiteTag + " Start the suite from Edit Mode.");

            string[] args = Environment.GetCommandLineArgs();
            int outputIndex = Array.FindIndex(args, a => ArgIs(a, "-qingheV45Out"));
            if (outputIndex >= 0 && (outputIndex + 1 == args.Length || args[outputIndex + 1].StartsWith("-", StringComparison.Ordinal)))
                throw new ArgumentException("-qingheV45Out requires a directory.");
            string output = outputIndex >= 0 ? args[outputIndex + 1] : Environment.GetEnvironmentVariable("QINGHE_V45_OUT_DIR");
            output = Path.GetFullPath(string.IsNullOrWhiteSpace(output) ? DefaultOutDir : output);
            Directory.CreateDirectory(output);
            bool cli = Application.isBatchMode || args.Any(a => ArgIs(a, "-executeMethod"));
            if (!cli && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            while (Errors.TryDequeue(out _)) { }
            SessionState.SetString(OutKey, output);
            SessionState.SetString(ModeKey, mode);
            SessionState.SetBool(CliKey, cli);
            SessionState.SetBool(SoftKey, args.Any(a => ArgIs(a, "-qingheV45SoftExit")));
            SessionState.SetString(StartKey, EditorApplication.timeSinceStartup.ToString("R", CultureInfo.InvariantCulture));
            SessionState.SetInt(ExitKey, -1);
            SessionState.SetBool(ActiveKey, true);
            _finishing = false;
            Listen();

            try
            {
                ValidateGraphics(args);
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                EditorApplication.isPlaying = true;
            }
            catch (Exception ex)
            {
                Finish(ex);
            }
        }

        private static bool ArgIs(string actual, string expected) =>
            string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);

        private static void ValidateGraphics(string[] args)
        {
            if (args.Any(a => ArgIs(a, "-nographics")) || SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11)
                throw new InvalidOperationException("Real Direct3D 11 is required. Graphics device: " + SystemInfo.graphicsDeviceType);
            if (QualitySettings.activeColorSpace != ColorSpace.Linear || GraphicsSettings.currentRenderPipeline != null)
                throw new InvalidOperationException("The suite requires Linear color space and the Built-in Render Pipeline.");
        }

        private static void Listen()
        {
            if (_listening)
                return;
            Application.logMessageReceivedThreaded += OnLog;
            _listening = true;
        }

        private static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)
                return;
            if (condition.IndexOf("[Licensing::", StringComparison.OrdinalIgnoreCase) >= 0 &&
                condition.IndexOf("IPC", StringComparison.OrdinalIgnoreCase) >= 0)
                return;
            Errors.Enqueue(type + " " + condition + "\n" + stackTrace);
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ActiveKey, false))
            {
                Listen();
                TryInstallHooks();
            }
            else if (state == PlayModeStateChange.ExitingPlayMode && SessionState.GetBool(ActiveKey, false))
            {
                Finish(new InvalidOperationException("Play Mode ended before the suite completed."), false);
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                ExitIfPending();
            }
        }

        private static void ExitIfPending()
        {
            int code = SessionState.GetInt(ExitKey, -1);
            if (code < 0)
                return;
            SessionState.SetInt(ExitKey, -1);
            EditorApplication.Exit(code);
        }

        private static void PumpEditor()
        {
            // Keep the Editor callback dormant during native Game View sampling.
            if (_run != null && _run.IsSampling)
                return;
            if (!SessionState.GetBool(ActiveKey, false))
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode)
                    ExitIfPending();
                return;
            }
            if (double.TryParse(SessionState.GetString(StartKey, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out double started) &&
                EditorApplication.timeSinceStartup - started > 900)
            {
                Finish(new TimeoutException("Timed out waiting for V4.5 Play Mode QA."));
                return;
            }
            if (EditorApplication.isPlaying && !EditorApplication.isCompiling)
            {
                TryInstallHooks();
                if (Application.isBatchMode)
                    EditorApplication.QueuePlayerLoopUpdate();
            }
        }

        private static void TryInstallHooks()
        {
            if (_hooked)
                return;
            try
            {
                SetHooks(true);
            }
            catch (Exception ex)
            {
                Finish(ex);
            }
        }

        private sealed class FrameStart { }
        private sealed class FrameEnd { }

        private static void SetHooks(bool attach)
        {
            if (_hooked == attach)
                return;
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            ModifyStage(ref loop, typeof(EarlyUpdate), typeof(FrameStart), BeginPlayerFrame, attach, true);
            ModifyStage(ref loop, typeof(PostLateUpdate), typeof(FrameEnd), EndPlayerFrame, attach, false);
            PlayerLoop.SetPlayerLoop(loop);
            _hooked = attach;
        }

        private static void ModifyStage(ref PlayerLoopSystem loop, Type stageType, Type marker,
            PlayerLoopSystem.UpdateFunction callback, bool attach, bool atStart)
        {
            int index = Array.FindIndex(loop.subSystemList, s => s.type == stageType);
            if (index < 0)
                throw new InvalidOperationException("Missing PlayerLoop stage " + stageType.Name);
            PlayerLoopSystem stage = loop.subSystemList[index];
            var children = new List<PlayerLoopSystem>(stage.subSystemList ?? Array.Empty<PlayerLoopSystem>());
            children.RemoveAll(s => s.type == marker);
            if (attach)
                children.Insert(atStart ? 0 : children.Count, new PlayerLoopSystem { type = marker, updateDelegate = callback });
            stage.subSystemList = children.ToArray();
            loop.subSystemList[index] = stage;
        }

        private static void BeginPlayerFrame()
        {
            if (_run != null && _run.IsSampling)
                _run.BeginSample();
        }

        private static void EndPlayerFrame()
        {
            if (_finishing)
                return;
            try
            {
                if (_run == null)
                    _run = new Run(SessionState.GetString(ModeKey, "all"), SessionState.GetString(OutKey, DefaultOutDir));
                if (_run.IsSampling)
                {
                    _run.EndSample();
                    return;
                }
                if (_run.Advance())
                    Finish(null);
            }
            catch (Exception ex)
            {
                Finish(ex);
            }
        }

        private static void Finish(Exception failure, bool stopPlaying = true)
        {
            if (_finishing)
                return;
            _finishing = true;
            SessionState.SetBool(ActiveKey, false);
            var report = _run?.Report ?? new SuiteReport { mode = SessionState.GetString(ModeKey, "all") };
            if (failure != null)
                report.diagnostics.Add(failure.ToString());
            try
            {
                SetHooks(false);
            }
            catch (Exception ex)
            {
                report.diagnostics.Add("PlayerLoop cleanup: " + ex);
            }
            try
            {
                _run?.Dispose();
            }
            catch (Exception ex)
            {
                report.diagnostics.Add("State cleanup: " + ex);
            }
            _run = null;
            Application.logMessageReceivedThreaded -= OnLog;
            _listening = false;
            while (Errors.TryDequeue(out string error))
                report.console_errors.Add(error);
            report.Complete();
            string output = SessionState.GetString(OutKey, DefaultOutDir);
            int code = report.all_hard_gates_passed || SessionState.GetBool(SoftKey, false) ? 0 : 1;
            try
            {
                var utf8 = new UTF8Encoding(false);
                File.WriteAllText(Path.Combine(output, "v45_perf_and_gameplay_report.json"), JsonUtility.ToJson(report, true), utf8);
                File.WriteAllText(Path.Combine(output, "v45_perf_and_gameplay_report.md"), report.ToMarkdown(), utf8);
                UnityEngine.Debug.Log(SuiteTag + " " + Verdict(report.all_hard_gates_passed) + " · " + output);
            }
            catch (Exception ex)
            {
                code = 1;
                UnityEngine.Debug.LogError(SuiteTag + " Could not write suite reports: " + ex);
            }
            if (SessionState.GetBool(CliKey, false))
                SessionState.SetInt(ExitKey, code);
            if (stopPlaying && EditorApplication.isPlaying)
                EditorApplication.isPlaying = false;
        }

        private static string Verdict(bool pass) => pass ? "PASS" : "FAIL";
        private static string Number(double value, string format = "0.###") => value.ToString(format, CultureInfo.InvariantCulture);
        private static string Cell(string value) => (value ?? "").Replace("|", "\\|").Replace("\r", "").Replace("\n", " ");

        [Serializable]
        private sealed class Distribution
        {
            public double min, p50, avg, p95, max;

            public static Distribution Of(double[] source)
            {
                var sorted = (double[])source.Clone();
                Array.Sort(sorted);
                return new Distribution
                {
                    min = sorted[0], p50 = (sorted[59] + sorted[60]) * 0.5, avg = sorted.Average(),
                    p95 = sorted[(int)Math.Ceiling(Samples * 0.95) - 1], max = sorted[Samples - 1]
                };
            }
        }

        [Serializable]
        private sealed class Benchmark
        {
            public string scenario, render_path;
            public int width, height, actual_width, actual_height, frame_count;
            public Distribution frameMs, batches, setPassCalls, drawCalls, triangles, shadowCasters, gcFrameBytes, gcPlayerLoopScriptBytes;
            public double avgFrameMs, p50FrameMs, p95FrameMs, avgFps, avgGcRecorderBytes, medianGcRecorderBytes;
            public double avgScriptLoopGcBytes, maxScriptLoopGcBytes;
            public int maxBatches, zeroScriptGcFrameCount, whiteCityInstances, whiteCityDrawCalls, activeAgentsCount;
            public bool shadowsEnabled, postFxEnabled, unityStatsFallback, gcRecorderAvailable, imeOff;
            public bool scenarioVerified, singleCamera, tiltShiftEnabled;
            public float tiltShiftWeight;
            public string verification, view, role, zone;
            public int tick, floor;

            public bool Valid => frame_count == Samples && actual_width == width && actual_height == height &&
                scenarioVerified && singleCamera && imeOff && gcRecorderAvailable &&
                whiteCityInstances == CityCount && whiteCityDrawCalls > 0 && activeAgentsCount > 0 &&
                shadowsEnabled && postFxEnabled && tiltShiftEnabled && batches.min > 0 &&
                drawCalls.min > 0 && triangles.min > 0 && shadowCasters.max > 0 && avgFrameMs > 0;
        }

        [Serializable]
        private sealed class Gameplay
        {
            public bool ime_off, auto_cutaway, double_click_drop, wall_collision, three_role_eye_heights;
            public bool wheelchair_bridge_pitch, multi_turn_dialogue_3roles, empathy_ripple_and_beacon, qoder_dream_trace_persisted;
            public bool south_garden_traversal, family_wheelchair_stroll, cutaway_half_wall, bedside_cue_card;
            public float caregiver_eye_height, family_eye_height, wheelchair_eye_height, bridge_elevation, bridge_slope_pitch_deg;
            public int caregiver_dialogue_choices, family_dialogue_choices, wheelchair_dialogue_choices;
            public string dialogue_resident, cognitive_label_zh, cue_topic_zh, landmark_title_zh, world_feedback_caption_zh;
            public string dream_trace_id, corridor_zone, corridor_primary_action, south_garden_zone;
            public string wall_probe_details, drop_dispatch_path;
            public int dream_count_before, dream_count_after;
            public string dream_quote_before, dream_quote_after;

            public bool Passed => ime_off && auto_cutaway && double_click_drop && wall_collision && three_role_eye_heights &&
                wheelchair_bridge_pitch && multi_turn_dialogue_3roles && empathy_ripple_and_beacon &&
                qoder_dream_trace_persisted && south_garden_traversal && family_wheelchair_stroll && cutaway_half_wall && bedside_cue_card;
        }

        [Serializable]
        private sealed class Shot
        {
            public string filename, full_path, highlight_summary, error, view, role, zone, lighting, active_landmark_id, empathy_mode;
            public int width, height, ui_pixels, world_nonblack_pixels, tick, white_city_instances, white_city_draw_calls;
            public bool orthographic, captured, shadows_enabled, post_fx_enabled;
            public float ortho_size_or_fov, empathy_warmth, empathy_radius_m;
            public Vector3 camera_position, camera_euler;
            public Vector4 tilt_shift_params;
        }

        [Serializable]
        private sealed class FileParity
        {
            public string file, authoring_path, asset_path, streaming_path;
            public string authoring_sha256, asset_sha256, streaming_sha256;

            public bool Matches => !string.IsNullOrEmpty(authoring_sha256) &&
                authoring_sha256 == asset_sha256 && authoring_sha256 == streaming_sha256;
        }

        [Serializable]
        private sealed class SuiteReport
        {
            public string schema_version = "4.5.0";
            public string timestamp_utc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            public string unity_version = Application.unityVersion;
            public string graphics_device_type = SystemInfo.graphicsDeviceType.ToString();
            public string graphics_device_name = SystemInfo.graphicsDeviceName;
            public bool real_dx11_linear_built_in, v45_dialogue_controller_found, all_hard_gates_passed;
            public int supported_custom_shaders, pink_or_null_materials, on_gui_method_count, console_error_count;
            public bool room_manifest_sha256_3way_match, white_city_sha256_3way_match, handoff_verified;
            public double handoff_conservation_error_min = -1;
            public string mode;
            public string v36_baseline_batches_range = "69259-83804";
            public string v36_baseline_fps_range = "6.4-7.1";
            public string v36_baseline_frame_ms_range = "140.8-156.3";
            public readonly bool BatchRendering = Application.isBatchMode;
            public List<Benchmark> benchmarks_1080p = new List<Benchmark>();
            public List<Benchmark> benchmarks_1440p = new List<Benchmark>();
            public bool all_modes_batches_under_400, all_modes_steady_zero_script_gc, all_modes_frame_ms_under_8_5;
            public bool all_modes_frame_ms_under_8_3, all_modes_rendering_verified;
            public Gameplay gameplay_verifications = new Gameplay();
            public List<Shot> screenshots = new List<Shot>();
            public List<FileParity> sha256_files = new List<FileParity>();
            public List<string> diagnostics = new List<string>();
            public List<string> console_errors = new List<string>();
            public List<string> on_gui_methods = new List<string>();
            public List<string> invalid_material_slots = new List<string>();
            public List<string> instanced_capture_flush_paths = new List<string>();

            public void Complete()
            {
                console_error_count = console_errors.Count;
                bool measured = benchmarks_1080p.Count == 10 && benchmarks_1440p.Count == 10;
                var benchmarks = benchmarks_1080p.Concat(benchmarks_1440p).ToArray();
                all_modes_batches_under_400 = measured && benchmarks.All(b => b.frame_count == Samples && b.maxBatches > 0 && b.maxBatches < 400);
                all_modes_steady_zero_script_gc = measured && benchmarks.All(b => b.zeroScriptGcFrameCount == Samples);
                all_modes_frame_ms_under_8_5 = measured && benchmarks.All(b => b.avgFrameMs > 0 && b.avgFrameMs < 8.5);
                all_modes_frame_ms_under_8_3 = measured && benchmarks.All(b => b.avgFrameMs > 0 && b.avgFrameMs < 8.3);
                all_modes_rendering_verified = measured && benchmarks.All(b => b.Valid);
                all_hard_gates_passed = real_dx11_linear_built_in && supported_custom_shaders == 9 && pink_or_null_materials == 0 &&
                    on_gui_method_count == 0 && console_error_count == 0 && room_manifest_sha256_3way_match &&
                    white_city_sha256_3way_match && handoff_verified && v45_dialogue_controller_found && gameplay_verifications.Passed &&
                    (mode == "capture" || (all_modes_batches_under_400 && all_modes_steady_zero_script_gc &&
                        all_modes_frame_ms_under_8_5 && all_modes_rendering_verified)) &&
                    (mode == "perf" || (screenshots.Count == 14 && screenshots.All(s => s.captured &&
                        s.width == QhdWidth && s.height == QhdHeight && s.ui_pixels > 0 && s.world_nonblack_pixels > 0 &&
                        s.white_city_instances == CityCount && s.white_city_draw_calls > 0 && s.shadows_enabled && s.post_fx_enabled)));
            }

            public string ToMarkdown()
            {
                var md = new StringBuilder();
                md.AppendLine("# QingHe Care Home V4.5 QA").AppendLine()
                    .AppendLine($"{timestamp_utc} · Unity {unity_version} · {graphics_device_type} · {Cell(graphics_device_name)}")
                    .AppendLine($"{mode} · {(BatchRendering ? "offscreen batch" : "native Game View benchmarks")} · **{Verdict(all_hard_gates_passed)}**")
                    .AppendLine().AppendLine("## Performance").AppendLine()
                    .AppendLine("V3.6 cells show the historical range across modes. V4.5 cells show max batches, average ms, average FPS and zero-allocation script frames.")
                    .AppendLine()
                    .AppendLine("| Scenario | V3.6 batches / ms / FPS | V4.5 1920×1080 | V4.5 2560×1440 |")
                    .AppendLine("| --- | --- | --- | --- |");
                foreach (string scenario in ScenarioNames)
                    md.AppendLine($"| {scenario} | {v36_baseline_batches_range} / {v36_baseline_frame_ms_range} / {v36_baseline_fps_range} | {BenchmarkCell(benchmarks_1080p, scenario)} | {BenchmarkCell(benchmarks_1440p, scenario)} |");
                md.AppendLine().AppendLine("## Engineering and gameplay gates").AppendLine()
                    .AppendLine("| Gate | Evidence | Verdict |").AppendLine("| --- | --- | --- |");
                AddGate(md, "DX11 / Linear / Built-in", graphics_device_type, real_dx11_linear_built_in);
                AddGate(md, "Supported QingHe shaders", supported_custom_shaders + "/9", supported_custom_shaders == 9);
                AddGate(md, "Invalid renderer material slots", pink_or_null_materials.ToString(), pink_or_null_materials == 0);
                AddGate(md, "Runtime OnGUI methods", on_gui_method_count.ToString(), on_gui_method_count == 0);
                AddGate(md, "Console errors / exceptions / asserts", console_error_count.ToString(), console_error_count == 0);
                AddGate(md, "RoomManifest SHA-256 parity", sha256_files.FirstOrDefault()?.asset_sha256, room_manifest_sha256_3way_match);
                AddGate(md, "WhiteCityLayout SHA-256 parity", sha256_files.ElementAtOrDefault(1)?.asset_sha256, white_city_sha256_3way_match);
                AddGate(md, "480-min four-bucket handoff", handoff_conservation_error_min < 0 ? "Unavailable" : Number(handoff_conservation_error_min, "G17") + " min", handoff_verified);
                PerfGate(md, "Max batches < 400", all_modes_batches_under_400);
                PerfGate(md, "Script GC 0 B/frame", all_modes_steady_zero_script_gc);
                PerfGate(md, "Average frame < 8.5 ms", all_modes_frame_ms_under_8_5);
                PerfGate(md, "Average frame < 8.3 ms target", all_modes_frame_ms_under_8_3);
                PerfGate(md, "Measured resolution, camera, White City, shadows, PostFX and agents", all_modes_rendering_verified);
                Gameplay g = gameplay_verifications;
                AddGate(md, "IME Off", "", g.ime_off);
                AddGate(md, "Proximity auto-cutaway and half wall", "", g.auto_cutaway && g.cutaway_half_wall);
                AddGate(md, "Double-click swoop", g.drop_dispatch_path, g.double_click_drop);
                AddGate(md, "Wall collision and slide", g.wall_probe_details, g.wall_collision);
                AddGate(md, "Three role eye heights", $"{Number(g.caregiver_eye_height)} / {Number(g.family_eye_height)} / {Number(g.wheelchair_eye_height)} m", g.three_role_eye_heights);
                AddGate(md, "Wheelchair bridge pitch", $"{Number(g.bridge_elevation)} m / {Number(g.bridge_slope_pitch_deg)}°", g.wheelchair_bridge_pitch);
                AddGate(md, "V4.5 dialogue controller", "", v45_dialogue_controller_found);
                AddGate(md, "Three-role multi-turn dialogue", $"{g.caregiver_dialogue_choices} / {g.family_dialogue_choices} / {g.wheelchair_dialogue_choices} choices", g.multi_turn_dialogue_3roles);
                AddGate(md, "Bedside cue card", g.cognitive_label_zh + " " + g.cue_topic_zh, g.bedside_cue_card);
                AddGate(md, "Family wheelchair stroll", "", g.family_wheelchair_stroll);
                AddGate(md, "South garden traversal", g.south_garden_zone, g.south_garden_traversal);
                AddGate(md, "Empathy ripple and beacon", g.landmark_title_zh, g.empathy_ripple_and_beacon);
                AddGate(md, "Qoder Dream trace", g.dream_trace_id, g.qoder_dream_trace_persisted);
                md.AppendLine().AppendLine("## QHD screenshot manifest").AppendLine()
                    .AppendLine("| PNG | Size | UI pixels | Highlight | Verdict |").AppendLine("| --- | --- | ---: | --- | --- |");
                foreach (Shot shot in screenshots)
                    md.AppendLine($"| {shot.filename} | {shot.width}×{shot.height} | {shot.ui_pixels} | {Cell(shot.error ?? shot.highlight_summary)} | {Verdict(shot.captured)} |");
                if (mode == "perf")
                    md.AppendLine("| — | — | — | Capture pass skipped in perf mode | SKIP |");
                md.AppendLine().AppendLine("## Diagnostics").AppendLine();
                foreach (string message in diagnostics.Concat(console_errors).Concat(on_gui_methods).Concat(invalid_material_slots))
                    md.Append("- ").AppendLine(Cell(message));
                return md.ToString();
            }

            private void PerfGate(StringBuilder md, string name, bool pass) =>
                md.AppendLine($"| {name} | | {(mode == "capture" ? "SKIP" : Verdict(pass))} |");
            private static void AddGate(StringBuilder md, string name, string evidence, bool pass) =>
                md.AppendLine($"| {name} | {Cell(evidence)} | {Verdict(pass)} |");
            private static string BenchmarkCell(IEnumerable<Benchmark> list, string scenario)
            {
                Benchmark b = list.FirstOrDefault(x => x.scenario == scenario);
                return b == null ? "—" : $"{b.maxBatches} / {Number(b.avgFrameMs)} / {Number(b.avgFps)} / {b.zeroScriptGcFrameCount}/{Samples}";
            }
        }

        // The recorder arrays and the two PlayerLoop callbacks are reused for every scenario.
        private sealed class FrameSampler : IDisposable
        {
            private readonly double[] _frameMs = new double[Samples];
            private readonly int[] _batches = new int[Samples];
            private readonly int[] _setPass = new int[Samples];
            private readonly int[] _draws = new int[Samples];
            private readonly int[] _triangles = new int[Samples];
            private readonly int[] _shadows = new int[Samples];
            private readonly long[] _recorderGc = new long[Samples];
            private readonly long[] _scriptGc = new long[Samples];
            private readonly ProfilerRecorder _batchRecorder, _passRecorder, _drawRecorder, _triangleRecorder, _shadowRecorder, _gcRecorder;
            private long _startBytes, _previousStamp;
            private int _previousFrame;
            private bool _marked, _fallback;
            public int Count { get; private set; }

            public FrameSampler()
            {
                _batchRecorder = Start(ProfilerCategory.Render, "Batches Count");
                _passRecorder = Start(ProfilerCategory.Render, "SetPass Calls Count");
                _drawRecorder = Start(ProfilerCategory.Render, "Draw Calls Count");
                _triangleRecorder = Start(ProfilerCategory.Render, "Triangles Count");
                _shadowRecorder = Start(ProfilerCategory.Render, "Shadow Casters Count");
                _gcRecorder = Start(ProfilerCategory.Memory, "GC Allocated In Frame");
            }

            private static ProfilerRecorder Start(ProfilerCategory category, string name)
            {
                try { return ProfilerRecorder.StartNew(category, name, 1); }
                catch (ArgumentException) { return default; }
            }

            public void Reset()
            {
                Count = 0;
                _previousStamp = 0;
                _previousFrame = -1;
                _marked = false;
                _fallback = false;
            }

            public void Begin()
            {
                _marked = true;
                _startBytes = GC.GetAllocatedBytesForCurrentThread();
            }

            public void End()
            {
                if (!_marked)
                    return;
                long allocated = GC.GetAllocatedBytesForCurrentThread() - _startBytes;
                long stamp = Stopwatch.GetTimestamp();
                _marked = false;
                int frame = Time.frameCount;
                if (frame == _previousFrame)
                    return;
                if (_previousStamp != 0 && frame == _previousFrame + 1)
                {
                    int index = Count++;
                    _frameMs[index] = (stamp - _previousStamp) * (1000.0 / Stopwatch.Frequency);
                    _scriptGc[index] = allocated;
                    _batches[index] = Read(_batchRecorder, UnityStats.batches);
                    _setPass[index] = Read(_passRecorder, UnityStats.setPassCalls);
                    _draws[index] = Read(_drawRecorder, UnityStats.drawCalls);
                    _triangles[index] = Read(_triangleRecorder, UnityStats.triangles);
                    _shadows[index] = Read(_shadowRecorder, UnityStats.shadowCasters, true);
                    _recorderGc[index] = Ready(_gcRecorder) ? _gcRecorder.LastValue : -1;
                }
                _previousStamp = stamp;
                _previousFrame = frame;
            }

            private static bool Ready(ProfilerRecorder recorder) => recorder.Valid && recorder.Count > 0;

            private int Read(ProfilerRecorder recorder, int fallback, bool allowZero = false)
            {
                if (Ready(recorder))
                {
                    long value = recorder.LastValue;
                    if (value > 0 || (value == 0 && allowZero && fallback == 0))
                        return (int)Math.Min(value, int.MaxValue);
                }
                _fallback = true;
                return fallback;
            }

            public void Write(Benchmark b)
            {
                b.frame_count = Count;
                b.frameMs = Distribution.Of(_frameMs);
                b.batches = Distribution.Of(Array.ConvertAll(_batches, x => (double)x));
                b.setPassCalls = Distribution.Of(Array.ConvertAll(_setPass, x => (double)x));
                b.drawCalls = Distribution.Of(Array.ConvertAll(_draws, x => (double)x));
                b.triangles = Distribution.Of(Array.ConvertAll(_triangles, x => (double)x));
                b.shadowCasters = Distribution.Of(Array.ConvertAll(_shadows, x => (double)x));
                b.gcFrameBytes = Distribution.Of(Array.ConvertAll(_recorderGc, x => (double)x));
                b.gcPlayerLoopScriptBytes = Distribution.Of(Array.ConvertAll(_scriptGc, x => (double)x));
                b.avgFrameMs = b.frameMs.avg;
                b.p50FrameMs = b.frameMs.p50;
                b.p95FrameMs = b.frameMs.p95;
                b.avgFps = 1000 / b.avgFrameMs;
                b.maxBatches = (int)b.batches.max;
                b.avgGcRecorderBytes = b.gcFrameBytes.avg;
                b.medianGcRecorderBytes = b.gcFrameBytes.p50;
                b.gcRecorderAvailable = b.gcFrameBytes.min >= 0;
                b.avgScriptLoopGcBytes = b.gcPlayerLoopScriptBytes.avg;
                b.maxScriptLoopGcBytes = b.gcPlayerLoopScriptBytes.max;
                b.zeroScriptGcFrameCount = _scriptGc.Count(x => x == 0);
                b.unityStatsFallback = _fallback;
            }

            public void Dispose()
            {
                _batchRecorder.Dispose();
                _passRecorder.Dispose();
                _drawRecorder.Dispose();
                _triangleRecorder.Dispose();
                _shadowRecorder.Dispose();
                _gcRecorder.Dispose();
            }
        }

        private sealed class GameViews : IDisposable
        {
            private sealed class SavedView
            {
                public EditorWindow Window;
                public int Size;
                public bool Maximized, Gizmos;
            }

            private readonly Type _type = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView", true);
            private readonly List<SavedView> _saved = new List<SavedView>();
            private readonly PropertyInfo _selected, _gizmos, _targetSize, _minimumScale;
            private readonly MethodInfo _snapZoom;
            private readonly FieldInfo _defaultScale, _renderTexture;
            private EditorWindow _main;
            private Object _savedContainerWindow;
            private Rect _savedContainerPos;
            private bool _savedContainerMaximized;
            private bool _containerSaved;

            public GameViews()
            {
                _selected = _type.GetProperty("selectedSizeIndex", Members);
                _gizmos = _type.GetProperty("drawGizmos", Members) ?? _type.GetProperty("showGizmos", Members);
                _targetSize = _type.GetProperty("targetRenderSize", Members) ?? _type.GetProperty("targetSize", Members);
                _minimumScale = _type.GetProperty("minScale", Members);
                _defaultScale = _type.GetField("m_defaultScale", Members);
                _renderTexture = _type.GetField("m_RenderTexture", Members);
                _snapZoom = _type.GetMethod("SnapZoom", Members, null, new[] { typeof(float) }, null);
            }

            public void SetResolution(int width, int height)
            {
                if (_selected == null || _gizmos?.CanWrite != true)
                    throw new MissingMemberException("GameView size and gizmo controls could not be resolved.");
                _main = EditorWindow.GetWindow(_type);
                EnsureContainerSize(QhdWidth, QhdHeight);
                _main.Focus();
                int index = FindFixedSize(width, height);
                foreach (EditorWindow window in Resources.FindObjectsOfTypeAll(_type))
                {
                    if (!_saved.Any(x => x.Window == window))
                    {
                        _saved.Add(new SavedView
                        {
                            Window = window, Size = (int)_selected.GetValue(window),
                            Gizmos = (bool)_gizmos.GetValue(window), Maximized = window.maximized
                        });
                    }
                    _gizmos.SetValue(window, false);
                    _selected.SetValue(window, index);
                }
                _main.maximized = true;
                foreach (SavedView view in _saved)
                {
                    if (view.Window == null)
                        continue;
                    float scale = _minimumScale?.GetValue(view.Window) is float minimum ? minimum :
                        _defaultScale?.GetValue(view.Window) is float defaultScale ? defaultScale : 0.25f;
                    _snapZoom?.Invoke(view.Window, new object[] { Mathf.Max(0.01f, scale) });
                }
            }

            public bool Maximized => _main != null && _main.maximized;

            public Vector2 TargetSize
            {
                get
                {
                    if (_main == null)
                        return Vector2.zero;
                    if (_renderTexture?.GetValue(_main) is RenderTexture target && target != null && target.IsCreated())
                        return new Vector2(target.width, target.height);
                    return _targetSize?.GetValue(_main) is Vector2 size ? size : Vector2.zero;
                }
            }

            private int FindFixedSize(int width, int height)
            {
                Assembly editor = _type.Assembly;
                Type sizesType = editor.GetType("UnityEditor.GameViewSizes", true);
                Type singleton = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
                object sizes = singleton.GetProperty("instance", BindingFlags.Public | BindingFlags.Static).GetValue(null);
                MethodInfo getGroup = sizesType.GetMethod("GetGroup", Members);
                object groupType = sizesType.GetProperty("currentGroupType", Members)?.GetValue(sizes) ??
                    Enum.Parse(getGroup.GetParameters()[0].ParameterType, "Standalone");
                object group = getGroup.Invoke(sizes, new[] { groupType });
                Type type = group.GetType();
                MethodInfo getSize = type.GetMethod("GetGameViewSize", Members);
                int total = (int)type.GetMethod("GetTotalCount", Members).Invoke(group, null);
                Type sizeType = editor.GetType("UnityEditor.GameViewSize", true);
                Type sizeKind = editor.GetType("UnityEditor.GameViewSizeType", true);
                object fixedSize = Enum.Parse(sizeKind, "FixedResolution");
                for (int i = 0; i < total; i++)
                {
                    object entry = getSize.Invoke(group, new object[] { i });
                    if ((int)sizeType.GetProperty("width", Members).GetValue(entry) == width &&
                        (int)sizeType.GetProperty("height", Members).GetValue(entry) == height &&
                        Equals(sizeType.GetProperty("sizeType", Members).GetValue(entry), fixedSize))
                        return i;
                }
                object custom = Activator.CreateInstance(sizeType, Members, null,
                    new[] { fixedSize, (object)width, height, $"QingHe QA {width}x{height}" }, CultureInfo.InvariantCulture);
                type.GetMethod("AddCustomSize", Members).Invoke(group, new[] { custom });
                return total;
            }

            private void EnsureContainerSize(int minWidth, int minHeight)
            {
                try
                {
                    if (_main == null)
                        return;
                    FieldInfo parentField = typeof(EditorWindow).GetField("m_Parent", Members);
                    object hostView = parentField?.GetValue(_main);
                    PropertyInfo windowProp = hostView?.GetType().GetProperty("window", Members);
                    Object container = windowProp?.GetValue(hostView) as Object;
                    PropertyInfo posProp = container?.GetType().GetProperty("position", Members);
                    PropertyInfo maxProp = container?.GetType().GetProperty("maximized", Members);
                    if (container == null || posProp == null || !posProp.CanRead || !posProp.CanWrite)
                        return;
                    Rect current = (Rect)posProp.GetValue(container);
                    if (!_containerSaved)
                    {
                        _savedContainerWindow = container;
                        _savedContainerPos = current;
                        if (maxProp != null && maxProp.CanRead)
                            _savedContainerMaximized = (bool)maxProp.GetValue(container);
                        _containerSaved = true;
                    }
                    if (current.width < minWidth || current.height < minHeight)
                        posProp.SetValue(container, new Rect(0f, 0f, Mathf.Max(current.width, minWidth), Mathf.Max(current.height, minHeight)));
                    if (maxProp != null && maxProp.CanRead && maxProp.CanWrite && !(bool)maxProp.GetValue(container))
                        maxProp.SetValue(container, true);
                }
                catch
                {
                    // Best-effort Editor ContainerWindow sizing only.
                }
            }

            public void Dispose()
            {
                foreach (SavedView view in _saved)
                {
                    if (view.Window == null)
                        continue;
                    view.Window.maximized = view.Maximized;
                    _selected.SetValue(view.Window, view.Size);
                    _gizmos.SetValue(view.Window, view.Gizmos);
                }
                if (_containerSaved && _savedContainerWindow != null)
                {
                    try
                    {
                        Type ct = _savedContainerWindow.GetType();
                        PropertyInfo posProp = ct.GetProperty("position", Members);
                        posProp?.SetValue(_savedContainerWindow, _savedContainerPos);
                        PropertyInfo maxProp = ct.GetProperty("maximized", Members);
                        if (maxProp != null && maxProp.CanWrite)
                            maxProp.SetValue(_savedContainerWindow, _savedContainerMaximized);
                    }
                    catch
                    {
                        // Ignore layout restore failure on exit.
                    }
                }
            }
        }

        private sealed class InstancedFlush
        {
            private static readonly string[] Guards =
                { "submittedFrame", "_submittedFrame", "_lastInstancedFrame", "_lastSubmittedFrame" };
            private static readonly string[] SubmissionMethods =
            {
                "SubmitForCurrentFrame", "SubmitInstancedBatchesForCurrentFrame", "SubmitTrafficAndFilaments", "SubmitInstancedBatches",
                "SubmitInstancedProps", "SubmitInstancedFurniture", "SubmitFurnitureBatches", "RenderInstancedBatches"
            };
            private readonly object _target;
            private readonly FieldInfo[] _guards;
            private readonly MethodInfo _submit;

            private InstancedFlush(object target, FieldInfo[] guards, MethodInfo submit)
            {
                _target = target;
                _guards = guards;
                _submit = submit;
            }

            public void Submit()
            {
                if (_target is MonoBehaviour component && !component.isActiveAndEnabled)
                    return;
                foreach (FieldInfo guard in _guards)
                    guard.SetValue(_target, -1);
                _submit.Invoke(_target, null);
            }

            public static List<InstancedFlush> Find(WardDioramaAssembler assembler, List<string> paths)
            {
                var list = new List<InstancedFlush>();
                var worldAssembly = typeof(WardDioramaAssembler).Assembly;
                var nested = typeof(WardDioramaAssembler).GetFields(Members).Where(f => f.FieldType == typeof(DioramaGroundVisuals));
                var behaviours = Object.FindObjectsOfType<MonoBehaviour>(true)
                    .Where(b => b != null && b.GetType().Assembly == worldAssembly).Cast<object>();
                foreach (object target in behaviours.Concat(nested.Select(f => f.GetValue(assembler))).Where(o => o != null))
                {
                    Type type = target.GetType();
                    var guards = Guards.Select(n => type.GetField(n, Members)).Where(f => f?.FieldType == typeof(int)).ToArray();
                    MethodInfo submit = SubmissionMethods.Select(n => NoArgs(type, n)).FirstOrDefault(m => m != null);
                    if (submit == null && (guards.Length > 0 || target is InfiniteWhiteCityRenderer ||
                        target is MetropolisEmpathySpectacleController))
                        submit = NoArgs(type, "LateUpdate");
                    if (submit == null)
                        continue;
                    list.Add(new InstancedFlush(target, guards, submit));
                    string path = type.Name + "." + submit.Name;
                    if (!paths.Contains(path))
                        paths.Add(path);
                }
                return list;
            }
        }

        private static MethodInfo NoArgs(Type type, string name) =>
            type?.GetMethod(name, Members, null, Type.EmptyTypes, null);

        private sealed class MemberReader
        {
            private readonly FieldInfo _field;
            private readonly PropertyInfo _property;

            public MemberReader(Type type, string name)
            {
                _field = type?.GetField(name, Members);
                _property = type?.GetProperty(name, Members);
            }

            public object Read(object owner) => owner == null ? null : _field != null ?
                _field.GetValue(owner) : _property?.GetValue(owner);
            public T Read<T>(object owner) => Read(owner) is T value ? value : default;
        }

        private sealed class GameplayBindings
        {
            private readonly Type _dialogueType, _navigatorType;
            private readonly PropertyInfo _instance;
            private readonly MethodInfo _begin, _waterfront, _select, _close;
            private readonly Type _entryKind;
            private readonly MemberReader _open, _session, _options, _tone, _index, _trigger, _playerRole;
            private readonly MemberReader _turn, _total, _completed, _cognitive, _cueCard, _topic, _feedback;
            private readonly MemberReader _ripple, _beacon, _landmarkTitle, _written, _caption;
            public readonly MemberReader Zone, Floor, Stroll, Reticle, Pitch, PrimaryLabel, HintZone;
            public readonly FieldInfo Player, Yaw, TargetYaw, LegacyFloor;
            public readonly MethodInfo Teleport, EnterAt, PrimaryInteract, SecondaryInteract, RequestElevator, DispatchDrop;
            public readonly ConstructorInfo DropConstructor;
            public readonly MethodInfo FindNavigator, NavigatorMove, NearestWalkable;
            public readonly FieldInfo PostFxEnabled, PostFxMaterial, KeyLight;
            public readonly EventInfo DoubleClickEvent;

            public GameplayBindings()
            {
                Type role = typeof(RoleplayController);
                Assembly world = role.Assembly;
                _dialogueType = world.GetType("QingHeCareHome.World.GameplayDialogueController");
                Type snapshot = world.GetType("QingHeCareHome.World.DialogueSessionSnapshot");
                Type option = world.GetType("QingHeCareHome.World.DialogueBranchOption");
                Type feedback = world.GetType("QingHeCareHome.World.DialogueTurnFeedback");
                Type reticle = world.GetType("QingHeCareHome.World.RoleplayReticleHint");
                Type drop = world.GetType("QingHeCareHome.World.RoleplayDropTarget");
                _entryKind = world.GetType("QingHeCareHome.World.RoleplayInteractKind");
                _instance = _dialogueType?.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (_entryKind != null)
                    _begin = _dialogueType?.GetMethod("TryBeginSession", Members, null, new[] { typeof(string), typeof(RoleplayRole), _entryKind }, null);
                _begin = _begin ?? _dialogueType?.GetMethod("TryBeginSession", Members, null, new[] { typeof(string), typeof(RoleplayRole) }, null);
                _select = _dialogueType?.GetMethod("SelectOptionByIndex", Members, null, new[] { typeof(int) }, null);
                _waterfront = _dialogueType?.GetMethod("TryBeginWaterfrontContemplation", Members, null, new[] { typeof(RoleplayRole) }, null);
                _close = NoArgs(_dialogueType, "CloseSession");
                _open = new MemberReader(_dialogueType, "IsSessionOpen");
                _session = new MemberReader(_dialogueType, "ActiveSession");
                _options = new MemberReader(snapshot, "Options");
                _tone = new MemberReader(option, "Tone");
                _index = new MemberReader(option, "Index");
                _trigger = new MemberReader(option, "TriggerAction");
                _playerRole = new MemberReader(snapshot, "PlayerRole");
                _turn = new MemberReader(snapshot, "CurrentTurn");
                _total = new MemberReader(snapshot, "TotalPlannedTurns");
                _completed = new MemberReader(snapshot, "IsCompleted");
                _cognitive = new MemberReader(snapshot, "CognitiveLabelZh");
                _cueCard = new MemberReader(snapshot, "HasCueCard");
                _topic = new MemberReader(snapshot, "CueCardSoothingTopicZh");
                _feedback = new MemberReader(snapshot, "LastFeedback");
                _ripple = new MemberReader(feedback, "WatercolorRippleTriggered");
                _beacon = new MemberReader(feedback, "LandmarkBeaconLit");
                _landmarkTitle = new MemberReader(feedback, "LitLandmarkTitleZh");
                _written = new MemberReader(feedback, "WrittenToQoderDream");
                _caption = new MemberReader(feedback, "WorldFeedbackCaptionZh");
                Zone = new MemberReader(role, "CurrentZoneNameZh");
                Floor = new MemberReader(role, "CurrentFloorIndex");
                Stroll = new MemberReader(role, "IsPushingWheelchairStroll");
                Reticle = new MemberReader(role, "CurrentReticleHint");
                Pitch = new MemberReader(reticle, "SlopePitchDeg");
                PrimaryLabel = new MemberReader(reticle, "PrimaryActionLabelZh");
                HintZone = new MemberReader(reticle, "CurrentZoneNameZh");
                Player = role.GetField("player", Members) ?? role.GetField("_player", Members);
                Yaw = role.GetField("yaw", Members);
                TargetYaw = role.GetField("targetYaw", Members);
                LegacyFloor = role.GetField("floor", Members);
                Teleport = role.GetMethod("TeleportToAnchorForQa", Members, null,
                    new[] { typeof(Vector3), typeof(int), typeof(float), typeof(float) }, null) ??
                    role.GetMethod("TeleportToAnchorForQa", Members, null, new[] { typeof(Vector3), typeof(int), typeof(float) }, null);
                PrimaryInteract = NoArgs(role, "ExecutePrimaryInteract");
                SecondaryInteract = NoArgs(role, "ExecuteSecondaryInteract");
                RequestElevator = role.GetMethod("RequestElevatorToFloor", Members, null, new[] { typeof(int) }, null);
                Type effects = typeof(DioramaInteractionEffects);
                DoubleClickEvent = effects.GetEvent("OnWorldDoubleClickDropRequested", Members);
                if (drop != null)
                {
                    EnterAt = role.GetMethod("EnterRoleplayAtTarget", Members, null, new[] { typeof(RoleplayRole), drop }, null);
                    DispatchDrop = effects.GetMethod("SimulateDoubleClickDrop", Members, null, new[] { drop }, null);
                    DropConstructor = drop.GetConstructor(new[] { typeof(string), typeof(string), typeof(string), typeof(int), typeof(Vector3), typeof(bool) });
                }
                _navigatorType = world.GetType("QingHeCareHome.World.GameplaySpatialNavigator");
                FindNavigator = _navigatorType?.GetMethod("ForManifest", BindingFlags.Static | BindingFlags.Public);
                NavigatorMove = _navigatorType?.GetMethod("TryMove", Members, null,
                    new[] { typeof(int), typeof(Vector2).MakeByRefType(), typeof(string).MakeByRefType(), typeof(Vector2) }, null);
                NearestWalkable = _navigatorType?.GetMethod("ResolveNearestWalkablePoint", Members, null,
                    new[] { typeof(int), typeof(Vector2), typeof(string) }, null);
                PostFxEnabled = typeof(DioramaCameraController).GetField("_enablePostFx", Members);
                PostFxMaterial = typeof(DioramaCameraController).GetField("_postFxMaterial", Members);
                KeyLight = typeof(DioramaLightingController).GetField("_keyDirectionalLight", Members);
            }

            public Object Dialogue => _instance?.GetValue(null) as Object ??
                (_dialogueType == null ? null : Object.FindObjectOfType(_dialogueType));

            public bool IsOpen(Object dialogue) => _open.Read<bool>(dialogue);
            public object Session(Object dialogue) => _session.Read(dialogue);
            public void Close(Object dialogue)
            {
                if (dialogue != null)
                    _close?.Invoke(dialogue, null);
            }

            public bool Begin(Object dialogue, string resident, RoleplayRole role, string entry)
            {
                if (dialogue == null || _begin == null)
                    return false;
                object[] args = _begin.GetParameters().Length == 3 ?
                    new[] { (object)resident, role, Enum.Parse(_entryKind, entry) } : new object[] { resident, role };
                return _begin.Invoke(dialogue, args) is true && IsOpen(dialogue) &&
                    _playerRole.Read(Session(dialogue)) is RoleplayRole actual && actual == role;
            }

            public bool Waterfront(Object dialogue) => dialogue != null &&
                _waterfront?.Invoke(dialogue, new object[] { RoleplayRole.ResidentWheelchair }) is true &&
                IsOpen(dialogue) && _playerRole.Read(Session(dialogue)) is RoleplayRole role && role == RoleplayRole.ResidentWheelchair;

            public bool IsMultiTurn(object session) => _turn.Read<int>(session) >= 1 && _total.Read<int>(session) >= 3;
            public bool IsCompleted(object session) => _completed.Read<bool>(session);

            public bool ChooseWarm(Object dialogue, bool preferStroll, Gameplay g)
            {
                object session = Session(dialogue);
                if (!IsOpen(dialogue) || !IsMultiTurn(session) || _select == null ||
                    !(_options.Read(session) is IEnumerable options))
                    return false;
                int turn = _turn.Read<int>(session);
                object chosen = null;
                foreach (object option in options)
                {
                    string tone = _tone.Read(option)?.ToString();
                    if (tone != "EmpatheticAnchor" && tone != "WarmCompanionship")
                        continue;
                    if (chosen == null)
                        chosen = option;
                    if (preferStroll && _trigger.Read(option)?.ToString() == "PushWheelchairStroll")
                    {
                        chosen = option;
                        break;
                    }
                }
                if (chosen == null || _select.Invoke(dialogue, new object[] { _index.Read<int>(chosen) }) is false)
                    return false;
                object next = Session(dialogue) ?? session;
                object feedback = _feedback.Read(next);
                if (g != null && feedback != null && _ripple.Read<bool>(feedback) && _beacon.Read<bool>(feedback))
                {
                    g.landmark_title_zh = _landmarkTitle.Read<string>(feedback);
                    g.world_feedback_caption_zh = _caption.Read<string>(feedback);
                }
                return _turn.Read<int>(next) > turn || IsCompleted(next) || (!IsOpen(dialogue) && feedback != null);
            }

            public bool WarmFeedback(object session)
            {
                object feedback = _feedback.Read(session);
                return _ripple.Read<bool>(feedback) && _beacon.Read<bool>(feedback) &&
                    !string.IsNullOrEmpty(_landmarkTitle.Read<string>(feedback)) && !string.IsNullOrEmpty(_caption.Read<string>(feedback));
            }

            public bool WrittenFeedback(object session) => _written.Read<bool>(_feedback.Read(session));

            public bool ReadBedside(object session, Gameplay g)
            {
                g.cognitive_label_zh = _cognitive.Read<string>(session);
                g.cue_topic_zh = _topic.Read<string>(session);
                return _cueCard.Read<bool>(session) && !string.IsNullOrEmpty(g.cognitive_label_zh) && !string.IsNullOrEmpty(g.cue_topic_zh);
            }
        }

        private sealed class Run : IDisposable
        {
            private enum Phase { Prepare, BenchmarkWarmup, BenchmarkSample, BenchmarkResult, ShotSettle }

            private readonly string _mode, _output;
            private readonly bool _batch = Application.isBatchMode;
            private readonly int _savedVSync = QualitySettings.vSyncCount;
            private readonly int _savedRate = Application.targetFrameRate;
            private readonly bool _savedBackground = Application.runInBackground;
            private readonly int _savedCaptureRate = Time.captureFramerate;
            private Phase _phase;
            private int _benchmarkIndex, _shotIndex, _lastFrame = -1, _waitUntilFrame, _width, _height;
            private float _waitUntilTime;
            private long _sampleDeadline;
            private bool _ready, _settingsApplied, _targetsSaved, _allImeOff = true, _sawDropTransition, _dropContractInvoked;
            private bool _shotConfigured;
            private string _shotError;
            private CareHomeRuntimeService _runtime;
            private WardDioramaAssembler _assembler;
            private DioramaCameraController _cameraController;
            private DioramaLightingController _lighting;
            private WeatherAtmosphereController _weather;
            private RoleplayController _roleplay;
            private DreamscapeTheaterController _dreamscape;
            private CinemaDirectorController _cinema;
            private InfiniteWhiteCityRenderer _city;
            private MetropolisEmpathySpectacleController _spectacle;
            private DioramaInteractionEffects _effects;
            private QingHeHudManager _hud;
            private UIDocument _uiDocument;
            private PanelSettings _panelSettings;
            private Camera _camera;
            private Light _keyLight;
            private RenderTexture _worldRt, _uiRt, _postRt, _originalCameraRt, _originalPanelRt;
            private bool _originalPanelClear, _originalPanelDepth;
            private Color _originalPanelColor;
            private float _originalAspect;
            private MethodInfo _panelApply, _panelUpdate, _panelRender, _panelRepaint;
            private FrameSampler _sampler;
            private Benchmark _benchmark;
            private GameViews _views;
            private GameplayBindings _api;
            private Object _dialogue;
            private object _navigator;
            private List<InstancedFlush> _flushers;
            private string _bedsideResident = "RES_01", _bedsideRoom = "R101";
            private int _bedsideTick = MorningTick;
            private bool _dialogueConfigured, _dialogueWarm, _dreamSelected;
            private bool _caregiverSession, _familySession, _wheelchairSession;
            private HashSet<string> _traceIdsBefore;
            private Object[] _savedSelection;
            private bool _selectionSaved;
            private bool _warmupGcFlushed;
            private readonly float[] _gammaToLinear = new float[256];
            private Gameplay Gameplay => Report.gameplay_verifications;
            public SuiteReport Report { get; }
            public bool IsSampling => _phase == Phase.BenchmarkSample && Stopwatch.GetTimestamp() < _sampleDeadline;

            public Run(string mode, string output)
            {
                _mode = mode;
                _output = output;
                Report = new SuiteReport { mode = mode };
            }

            public bool Advance()
            {
                if (_lastFrame == Time.frameCount)
                    return false;
                _lastFrame = Time.frameCount;
                if (!_ready)
                {
                    if (!FindScene())
                        return false;
                    SetUp();
                    _ready = true;
                }

                if (_shotIndex == 4 && _phase == Phase.ShotSettle && _roleplay.IsActive &&
                    !_roleplay.IsCameraTransitionComplete)
                    _sawDropTransition = true;

                switch (_phase)
                {
                    case Phase.Prepare:
                        return PrepareNext();
                    case Phase.BenchmarkWarmup:
                        if (!_warmupGcFlushed && Time.frameCount >= _waitUntilFrame - 6)
                        {
                            _warmupGcFlushed = true;
                            GC.Collect();
                            GC.WaitForPendingFinalizers();
                            GC.Collect();
                        }
                        if (Settled)
                        {
                            ReadRendering(_benchmark);
                            VerifyBenchmarkState(_benchmark);
                            _sampler.Reset();
                            _sampleDeadline = Stopwatch.GetTimestamp() + 60L * Stopwatch.Frequency;
                            _phase = Phase.BenchmarkSample;
                        }
                        break;
                    case Phase.BenchmarkSample:
                        throw new TimeoutException("No complete, consecutive benchmark sample set within 60 seconds.");
                    case Phase.BenchmarkResult:
                        CompleteBenchmark();
                        break;
                    case Phase.ShotSettle:
                        if (Settled)
                            CompleteShot();
                        break;
                }
                return false;
            }

            private bool Settled => Time.frameCount >= _waitUntilFrame && Time.realtimeSinceStartup >= _waitUntilTime;

            public void BeginSample() => _sampler.Begin();

            public void EndSample()
            {
                _sampler.End();
                if (_sampler.Count == Samples)
                    _phase = Phase.BenchmarkResult;
                if (_batch)
                    EditorApplication.QueuePlayerLoopUpdate();
            }

            private bool FindScene()
            {
                _runtime = Object.FindObjectOfType<CareHomeRuntimeService>();
                _assembler = Object.FindObjectOfType<WardDioramaAssembler>();
                _cameraController = Object.FindObjectOfType<DioramaCameraController>();
                _lighting = Object.FindObjectOfType<DioramaLightingController>();
                _weather = Object.FindObjectOfType<WeatherAtmosphereController>();
                _roleplay = Object.FindObjectOfType<RoleplayController>();
                _dreamscape = Object.FindObjectOfType<DreamscapeTheaterController>();
                _cinema = Object.FindObjectOfType<CinemaDirectorController>();
                _city = Object.FindObjectOfType<InfiniteWhiteCityRenderer>();
                _spectacle = Object.FindObjectOfType<MetropolisEmpathySpectacleController>();
                _effects = Object.FindObjectOfType<DioramaInteractionEffects>();
                _hud = Object.FindObjectOfType<QingHeHudManager>();
                _uiDocument = Object.FindObjectOfType<UIDocument>();
                _camera = _cameraController != null ? _cameraController.ControlledCamera : null;
                _panelSettings = _uiDocument != null ? _uiDocument.panelSettings : null;
                return _runtime != null && _runtime.CurrentFrame != null && _assembler != null &&
                    _assembler.CurrentManifest != null && _assembler.Agents.Count > 0 && _lighting != null && _weather != null &&
                    _roleplay != null && _dreamscape != null && _cinema != null && _city != null && _city.IsInitialized &&
                    _spectacle != null && _effects != null && _hud != null && _camera != null && _panelSettings != null &&
                    _uiDocument.rootVisualElement?.panel != null;
            }

            private void SetUp()
            {
                ValidateGraphics(Environment.GetCommandLineArgs());
                if (!_camera.allowHDR || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.DefaultHDR))
                    throw new InvalidOperationException("The main camera must support live HDR rendering.");
                Report.real_dx11_linear_built_in = true;
                _settingsApplied = true;
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                Application.runInBackground = true;
                Time.captureFramerate = 0;
                _originalCameraRt = _camera.targetTexture;
                _originalPanelRt = _panelSettings.targetTexture;
                _originalPanelClear = _panelSettings.clearColor;
                _originalPanelDepth = _panelSettings.clearDepthStencil;
                _originalPanelColor = _panelSettings.colorClearValue;
                _originalAspect = _camera.aspect;
                _targetsSaved = true;
                _savedSelection = Selection.objects;
                _selectionSaved = true;
                Selection.activeObject = null;
                _api = new GameplayBindings();
                _dialogue = _api.Dialogue;
                Report.v45_dialogue_controller_found = _dialogue != null;
                if (_dialogue == null)
                    Report.diagnostics.Add("GameplayDialogueController missing. Legacy caregiver dialogue can be captured, and V4.5 dialogue gates require the new controller.");
                var binder = Object.FindObjectOfType<WorldBridgeBinder>();
                if (binder != null)
                    _navigator = _api.FindNavigator?.Invoke(null, new object[] { _assembler.CurrentManifest, binder.FloorRouteGraph, _assembler.CampusBounds.size.z });
                Report.diagnostics.Add($"Roleplay bindings · teleport: {_api.Teleport?.GetParameters().Length ?? 0} argument(s) · primary: {_api.PrimaryInteract != null} · secondary: {_api.SecondaryInteract != null} · elevator: {_api.RequestElevator != null}");
                _keyLight = _api.KeyLight?.GetValue(_lighting) as Light ?? RenderSettings.sun;
                _panelApply = NoArgs(typeof(PanelSettings), "ApplyPanelSettings");
                Type panel = _uiDocument.rootVisualElement.panel.GetType();
                _panelUpdate = NoArgs(panel, "UpdateForRepaint");
                _panelRender = NoArgs(panel, "Render");
                _panelRepaint = panel.GetMethod("Repaint", Members, null, new[] { typeof(Event) }, null);
                for (int i = 0; i < _gammaToLinear.Length; i++)
                    _gammaToLinear[i] = Mathf.GammaToLinearSpace(i / 255f);
                if (!_batch)
                    _views = new GameViews();
                if (_mode != "capture")
                    _sampler = new FrameSampler();
                AuditStatic();
                _runtime.SetMode(DataSourceMode.Offline);
                _runtime.SwitchArm(ArmId.DirectionA_Full);
                _runtime.Pause();
                _runtime.SetSpeed(1f);
                AuditHandoff();
                ResolveBedside();
                RecordDreamBefore();
                ApplyBloom(EmpathyBloomMode.AutoSimulation);
            }

            private void AuditStatic()
            {
                var library = _assembler.GetComponent<WardAssetLibrary>() ?? Object.FindObjectOfType<WardAssetLibrary>();
                if (library != null)
                {
                    Shader[] shaders =
                    {
                        library.StylizedGouacheLitShader, library.StylizedFoliageShader, library.InfiniteWhiteCityFogShader,
                        library.GlassConservatoryShader, library.DreamRibbonShader, library.StylizedCanalWaterShader,
                        library.CycloramaShader, library.ContactShadowShader, library.PostFxShader
                    };
                    Report.supported_custom_shaders = shaders.Where(s => s != null && s.isSupported &&
                        (s.name.StartsWith("QingHe/", StringComparison.Ordinal) ||
                        s.name == "Hidden/QingHe/DioramaPostFX")).Select(s => s.name).Distinct().Count();
                }
                AuditMaterials();
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies().Where(a =>
                    a.GetName().Name.StartsWith("QingHeCareHome.", StringComparison.Ordinal) &&
                    !a.GetName().Name.EndsWith(".Editor", StringComparison.Ordinal)))
                {
                    const BindingFlags all = Members | BindingFlags.Static | BindingFlags.DeclaredOnly;
                    foreach (Type type in assembly.GetTypes())
                    {
                        foreach (MethodInfo method in type.GetMethods(all))
                        {
                            if (method.Name == "OnGUI")
                                Report.on_gui_methods.Add(type.FullName + ".OnGUI");
                        }
                    }
                }
                Report.on_gui_method_count = Report.on_gui_methods.Count;
                Report.sha256_files.Add(ReadParity("RoomManifest.json", "RoomManifest.json"));
                Report.sha256_files.Add(ReadParity("WhiteCityLayout.json", "WhiteCity/WhiteCityLayout.json"));
                Report.room_manifest_sha256_3way_match = Report.sha256_files[0].Matches;
                Report.white_city_sha256_3way_match = Report.sha256_files[1].Matches;
            }

            private void AuditMaterials()
            {
                var invalid = new HashSet<string>(Report.invalid_material_slots);
                foreach (Renderer renderer in Object.FindObjectsOfType<Renderer>(true))
                {
                    if (renderer == null)
                        continue;
                    Material[] materials = renderer.sharedMaterials;
                    if (materials.Length == 0 && (renderer is MeshRenderer || renderer is SkinnedMeshRenderer))
                        invalid.Add($"{renderer.name} ({renderer.GetInstanceID()}) has no material slots");
                    for (int i = 0; i < materials.Length; i++)
                    {
                        Material material = materials[i];
                        if (material == null || material.shader == null || !material.shader.isSupported ||
                            material.shader.name == "Hidden/InternalErrorShader")
                            invalid.Add($"{renderer.name} ({renderer.GetInstanceID()}) slot {i}");
                    }
                }
                Report.invalid_material_slots = invalid.OrderBy(x => x, StringComparer.Ordinal).ToList();
                Report.pink_or_null_materials = invalid.Count;
            }

            private FileParity ReadParity(string filename, string relative)
            {
                var result = new FileParity
                {
                    file = filename,
                    authoring_path = Path.Combine(Workspace, "tools", "blender_assets", "out", relative),
                    asset_path = Path.Combine(Application.dataPath, "QingHeCareHome", "Art", relative),
                    streaming_path = Path.Combine(Application.streamingAssetsPath, "QingHeCareHome", filename)
                };
                result.authoring_sha256 = Hash(result.authoring_path);
                result.asset_sha256 = Hash(result.asset_path);
                result.streaming_sha256 = Hash(result.streaming_path);
                return result;
            }

            private string Hash(string path)
            {
                if (!File.Exists(path))
                {
                    Report.diagnostics.Add("Missing parity input " + path);
                    return null;
                }
                using (SHA256 sha = SHA256.Create())
                using (FileStream input = File.OpenRead(path))
                    return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
            }

            private void AuditHandoff()
            {
                _runtime.Seek(3900);
                var counters = _runtime.CurrentFrame?.conservation;
                if (counters == null)
                    return;
                _runtime.Seek(_runtime.CurrentFrame.tick - (int)counters.shift_elapsed_min);
                counters = _runtime.CurrentFrame?.conservation;
                var shift = counters?.completed_shift_avg;
                if (shift == null)
                    return;
                double sum = shift.walk_min + shift.care_min + shift.dedicated_comm_min + shift.idle_min;
                double error = Math.Max(Math.Abs(sum - 480), Math.Max(Math.Abs(shift.max_conservation_error_min),
                    Math.Abs(counters.conservation_error_min)));
                if (double.IsNaN(error) || double.IsInfinity(error))
                    return;
                Report.handoff_conservation_error_min = error;
                Report.handoff_verified = shift.shift_target_min == 480 && counters.shift_elapsed_min >= 0 &&
                    counters.shift_elapsed_min < 1 && error < 1e-9;
            }

            private void ResolveBedside()
            {
                var suites = _assembler.CurrentManifest.rooms
                    .Where(room => room.room_type == "resident_single")
                    .ToDictionary(room => room.room_id, room => room.bounds != null && (
                        Math.Abs(room.bounds.x_max - 36.0) < 0.3 || Math.Abs(room.bounds.x_min + 36.0) < 0.3 ||
                        Math.Abs(room.bounds.z_max - 27.0) < 0.3 || Math.Abs(room.bounds.z_min + 25.0) < 0.3 ||
                        (room.bounds.z_min >= -6.25 &&
                            (Math.Abs(room.bounds.x_min - 21.2) < 0.3 || Math.Abs(room.bounds.x_max + 21.2) < 0.3))));
                var candidates =
                    from frame in _runtime.GetHistorySlice(3330, 165)
                    from resident in frame.agents
                    where resident.role == Role.resident && resident.room_id != null && suites.ContainsKey(resident.room_id)
                    let hasWindowWall = suites[resident.room_id]
                    let sentinel = resident.agent_id is "RES_01" or "RES_02" or "RES_03" or "RES_04" or "RES_06" or "RES_07"
                    let bedside = frame.agents.Any(a => a.role != Role.resident && a.pose == QingHeCareHome.Core.Pose.bedside_care &&
                        a.room_id == resident.room_id)
                    orderby hasWindowWall descending, sentinel descending, bedside descending, resident.pose == QingHeCareHome.Core.Pose.lying descending
                    select new { frame.tick, resident };
                var best = candidates.FirstOrDefault();
                if (best != null)
                {
                    _bedsideTick = best.tick;
                    _bedsideResident = best.resident.agent_id;
                    _bedsideRoom = best.resident.room_id;
                }
                Gameplay.dialogue_resident = _bedsideResident;
                Report.diagnostics.Add($"Bedside anchor · {_bedsideResident} · {_bedsideRoom} · tick {_bedsideTick}");
            }

            private bool PrepareNext()
            {
                if (_mode != "capture" && _benchmarkIndex < ScenarioNames.Length * 2)
                {
                    int index = _benchmarkIndex % ScenarioNames.Length;
                    int width = _benchmarkIndex < ScenarioNames.Length ? 1920 : QhdWidth;
                    int height = _benchmarkIndex < ScenarioNames.Length ? 1080 : QhdHeight;
                    _benchmark = new Benchmark
                    {
                        scenario = ScenarioNames[index], width = width, height = height,
                        render_path = _batch ? "batch_hdr_targets" : "native_game_view"
                    };
                    try
                    {
                        if (_width != width || _height != height)
                            SetResolution(width, height, _batch);
                        ConfigureBenchmark(index);
                        _warmupGcFlushed = false;
                        Wait(Warmup, 0f, Phase.BenchmarkWarmup);
                    }
                    catch (Exception ex)
                    {
                        _benchmark.verification = ex.Message;
                        Report.diagnostics.Add(_benchmark.scenario + " setup: " + ex);
                        SaveBenchmark();
                    }
                    return false;
                }
                if (_shotIndex == ShotNames.Length)
                {
                    Gameplay.ime_off = _allImeOff;
                    Gameplay.three_role_eye_heights = NearHeight(Gameplay.caregiver_eye_height, 1.62f) &&
                        NearHeight(Gameplay.family_eye_height, 1.65f) && NearHeight(Gameplay.wheelchair_eye_height, 1.08f);
                    Gameplay.multi_turn_dialogue_3roles = _caregiverSession && _familySession && _wheelchairSession &&
                        Gameplay.caregiver_dialogue_choices >= 3 && Gameplay.family_dialogue_choices >= 3 && Gameplay.wheelchair_dialogue_choices >= 3;
                    AuditMaterials();
                    return true;
                }
                _shotError = null;
                _shotConfigured = false;
                try
                {
                    if (_shotIndex == 0 && _mode != "perf")
                    {
                        SetResolution(QhdWidth, QhdHeight, true);
                        _flushers = InstancedFlush.Find(_assembler, Report.instanced_capture_flush_paths);
                    }
                    ConfigureShot(_shotIndex);
                    _shotConfigured = true;
                }
                catch (Exception ex)
                {
                    _shotError = ex.Message;
                    Report.diagnostics.Add(ShotNames[_shotIndex] + " setup: " + ex);
                }
                float seconds = _shotIndex == 4 ? 1.15f : _shotIndex == 3 ? 0.75f : 0.45f;
                Wait(24, seconds, Phase.ShotSettle);
                return false;
            }

            private void Wait(int frames, float seconds, Phase phase)
            {
                _waitUntilFrame = Time.frameCount + frames;
                _waitUntilTime = Time.realtimeSinceStartup + seconds;
                _phase = phase;
            }

            private void SetResolution(int width, int height, bool offscreen)
            {
                if (!_batch)
                    _views.SetResolution(width, height);
                _camera.targetTexture = null;
                _panelSettings.targetTexture = null;
                ReleaseTarget(ref _worldRt);
                ReleaseTarget(ref _uiRt);
                ReleaseTarget(ref _postRt);
                _camera.ResetAspect();
                _panelSettings.clearColor = _originalPanelClear;
                _panelSettings.clearDepthStencil = _originalPanelDepth;
                _panelSettings.colorClearValue = _originalPanelColor;
                if (offscreen)
                {
                    _worldRt = CreateTarget(width, height, 24, RenderTextureFormat.DefaultHDR, RenderTextureReadWrite.Linear, 4);
                    _uiRt = CreateTarget(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 1);
                    _camera.targetTexture = _worldRt;
                    _camera.aspect = (float)width / height;
                    _panelSettings.targetTexture = _uiRt;
                    _panelSettings.clearColor = true;
                    _panelSettings.clearDepthStencil = true;
                    _panelSettings.colorClearValue = Color.clear;
                }
                _panelApply?.Invoke(_panelSettings, null);
                _width = width;
                _height = height;
            }

            private static RenderTexture CreateTarget(int width, int height, int depth, RenderTextureFormat format,
                RenderTextureReadWrite colorSpace, int samples)
            {
                var target = new RenderTexture(width, height, depth, format, colorSpace)
                {
                    antiAliasing = samples, filterMode = FilterMode.Bilinear, name = SuiteTag + " " + format
                };
                if (!target.Create() || target.antiAliasing != samples)
                {
                    ReleaseTarget(ref target);
                    throw new InvalidOperationException($"Could not create {width}x{height} {format} {samples}x MSAA render target.");
                }
                return target;
            }

            private static void ReleaseTarget(ref RenderTexture target)
            {
                if (target == null)
                    return;
                target.Release();
                Object.DestroyImmediate(target);
                target = null;
            }

            private void ResetScene(int tick, DioramaLightingPreset light)
            {
                _api.Close(_dialogue);
                if (_roleplay.IsActive)
                {
                    _roleplay.ExitRoleplay();
                    _roleplay.CompleteCameraReturn();
                }
                if (_dreamscape.IsActive)
                    _dreamscape.SetDreamscapeActive(false);
                _runtime.Pause();
                _runtime.Seek(tick);
                _runtime.SelectAgent(null);
                _cinema.SetTourActive(false);
                _cinema.SetPhotoMode(false);
                _hud.CloseCharacterDrawer();
                _hud.SetBottomBarExpanded(false);
                if (_weather.ActiveWeather != WeatherPreset.Sunny)
                    _weather.SetWeather(WeatherPreset.Sunny);
                _spectacle.ClearFocusedLandmark();
                ApplyBloom(EmpathyBloomMode.AutoSimulation);
                _lighting.SetLightingPreset(light);
                _assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                _assembler.SetAutoFrontWallHalfDrop(false);
                _cameraController.SetExternalCameraControl(false);
                _cameraController.ClearAgentFollow();
                _cameraController.SetTiltShiftEnabled(true);
                _cameraController.ClearTiltShiftOverride();
            }

            private void ApplyBloom(EmpathyBloomMode mode)
            {
                _spectacle.SetUrbanPulseEnabled(true);
                _spectacle.SetEmpathyBloomMode(mode, true);
            }

            private void Hero()
            {
                _cameraController.SetTiltShiftOverride(0.92f);
                _cameraController.SnapToTelephotoPose(new Vector3(1.5f, 3.5f, 6f), 67.5f, 142f, 23.8f, 28.5f);
            }

            private void Cutaway(int floor, float span)
            {
                _assembler.SetViewMode(FloorViewMode.StackedCutaway, floor, true);
                _assembler.SetAutoFrontWallHalfDrop(true);
                _cameraController.SetTiltShiftOverride(0f);
                Vector3 center = new Vector3(3f, _assembler.GetFloorCurrentWorldY(floor) + 0.8f, 2f);
                _cameraController.SnapToPose(center, span, 142f, 35f);
            }

            private void ConfigureBenchmark(int scenario)
            {
                _dialogueConfigured = _dialogueWarm = _dreamSelected = false;
                bool day = scenario == 1 || scenario == 3;
                int tick = day ? DayTick : scenario == 5 ? MorningTick : scenario == 9 ? DreamTick : DuskTick;
                var light = day ? DioramaLightingPreset.BrightDay : scenario == 5 ? DioramaLightingPreset.Morning :
                    scenario == 9 ? DioramaLightingPreset.WarmNight : DioramaLightingPreset.GoldenDusk;
                ResetScene(tick, light);
                switch (scenario)
                {
                    case 0: Hero(); break;
                    case 1: Cutaway(0, 24f); break;
                    case 2: Cutaway(1, 23f); break;
                    case 3: Cutaway(2, 23f); break;
                    case 4: Cutaway(3, 28f); break;
                    case 5: EnterRole(RoleplayRole.Caregiver, "R105"); break;
                    case 6: EnterAtAnchor(RoleplayRole.VisitingFamily, FamilyBridge, 12f, 4f); break;
                    case 7: EnterAtAnchor(RoleplayRole.ResidentWheelchair, Boardwalk, 24f, 0f); break;
                    case 8:
                        OpenCaregiverDialogue();
                        _dialogueWarm = ChooseAndObserveWarm(null) && _api.WarmFeedback(_api.Session(_dialogue));
                        break;
                    case 9: EnterDreamscape(); break;
                }
                if (scenario != 8)
                    _runtime.Play();
            }

            private void VerifyBenchmarkState(Benchmark b)
            {
                int index = _benchmarkIndex % ScenarioNames.Length;
                bool viewCorrect;
                switch (index)
                {
                    case 0:
                        viewCorrect = _assembler.ActiveViewMode == FloorViewMode.FullBuilding && !_camera.orthographic &&
                            Mathf.Abs(_camera.fieldOfView - 28.5f) < 0.1f && b.tiltShiftWeight > 0.8f;
                        break;
                    case 1:
                    case 2:
                    case 3:
                    case 4:
                        viewCorrect = _assembler.ActiveViewMode == FloorViewMode.StackedCutaway &&
                            _assembler.SelectedFloorIndex == index - 1 && _assembler.AutoFrontWallHalfDrop && _camera.orthographic;
                        break;
                    case 5: viewCorrect = HasRole(RoleplayRole.Caregiver); break;
                    case 6: viewCorrect = HasRole(RoleplayRole.VisitingFamily) && NearAnchor(FamilyBridge); break;
                    case 7: viewCorrect = HasRole(RoleplayRole.ResidentWheelchair) && NearAnchor(Boardwalk); break;
                    case 8:
                        viewCorrect = HasRole(RoleplayRole.Caregiver) && _dialogueConfigured && _dialogueWarm &&
                            _api.IsOpen(_dialogue) && !string.IsNullOrEmpty(_spectacle.ActiveLandmarkId);
                        break;
                    default:
                        viewCorrect = !_roleplay.IsActive && _dreamscape.IsActive && _dreamSelected && !_camera.orthographic;
                        break;
                }
                b.scenarioVerified = viewCorrect && (index == 8 ? !_runtime.IsPlaying : _runtime.IsPlaying) &&
                    Mathf.Approximately(_runtime.Speed, 1f);
                if (!b.scenarioVerified)
                    b.verification = $"Unexpected play state or framing: {b.view}, {b.role}, {b.zone}, tick {b.tick}.";
            }

            private void ReadRendering(Benchmark b)
            {
                Vector2 size = _batch && _camera.targetTexture != null ?
                    new Vector2(_camera.targetTexture.width, _camera.targetTexture.height) : _views?.TargetSize ?? Vector2.zero;
                b.actual_width = Mathf.RoundToInt(size.x);
                b.actual_height = Mathf.RoundToInt(size.y);
                if (b.actual_width < 1 || b.actual_height < 1)
                {
                    b.actual_width = _camera.pixelWidth;
                    b.actual_height = _camera.pixelHeight;
                }
                b.singleCamera = _camera.isActiveAndEnabled && Camera.allCamerasCount == 1 &&
                    (_batch ? _camera.targetTexture == _worldRt && _panelSettings.targetTexture == _uiRt &&
                        _worldRt != null && _uiRt != null && _worldRt.IsCreated() && _uiRt.IsCreated() :
                        _camera.targetTexture == null && _panelSettings.targetTexture == null && _views.Maximized && SceneView.sceneViews.Cast<SceneView>()
                            .All(view => !view.hasFocus && !view.maximized));
                b.whiteCityInstances = _city.isActiveAndEnabled ? _city.TotalInstanceCount : 0;
                b.whiteCityDrawCalls = _city.ActiveDrawCallCount;
                b.shadowsEnabled = ShadowsActive;
                b.postFxEnabled = PostFxActive;
                b.tiltShiftEnabled = _cameraController.TiltShiftEnabled;
                b.tiltShiftWeight = _cameraController.EffectiveTiltShiftWeight;
                b.activeAgentsCount = _assembler.Agents.Values.Count(a => a != null && a.gameObject.activeInHierarchy);
                b.imeOff = CheckIme();
                b.tick = _runtime.CurrentFrame?.tick ?? -1;
                b.view = _assembler.ActiveViewMode.ToString();
                b.floor = CurrentFloor;
                b.role = _roleplay.IsActive ? _roleplay.ActiveRole.ToString() : "";
                b.zone = Zone;
            }

            private bool ShadowsActive => QualitySettings.shadows != ShadowQuality.Disable && _keyLight != null &&
                _keyLight.isActiveAndEnabled && _keyLight.shadows != LightShadows.None;

            private bool PostFxActive => _camera.allowHDR && _cameraController.isActiveAndEnabled &&
                _api.PostFxEnabled?.GetValue(_cameraController) is true &&
                _api.PostFxMaterial?.GetValue(_cameraController) is Material material && material != null &&
                material.shader != null && material.shader.isSupported;

            private void CompleteBenchmark()
            {
                bool initialVerification = _benchmark.scenarioVerified;
                bool initialIme = _benchmark.imeOff;
                _sampler.Write(_benchmark);
                ReadRendering(_benchmark);
                VerifyBenchmarkState(_benchmark);
                _benchmark.scenarioVerified &= initialVerification;
                _benchmark.imeOff &= initialIme;
                if (!_benchmark.Valid)
                    Report.diagnostics.Add($"{_benchmark.scenario} {_benchmark.width}x{_benchmark.height} evidence gate failed. {_benchmark.verification}");
                SaveBenchmark();
            }

            private void SaveBenchmark()
            {
                (_benchmark.width == 1920 ? Report.benchmarks_1080p : Report.benchmarks_1440p).Add(_benchmark);
                _benchmarkIndex++;
                _phase = Phase.Prepare;
            }

            private bool CheckIme()
            {
                bool off = Input.imeCompositionMode == IMECompositionMode.Off;
                _allImeOff &= off;
                return off;
            }

            private void ConfigureShot(int shot)
            {
                if (shot == 7)
                {
                    Gameplay.caregiver_dialogue_choices += ChooseAndObserveWarm(Gameplay) ? 1 : 0;
                    Gameplay.caregiver_dialogue_choices += ChooseAndObserveWarm(Gameplay) ? 1 : 0;
                    return;
                }

                bool day = shot == 1;
                int tick = day ? DayTick : shot == 5 ? MorningTick : shot == 6 ? _bedsideTick : shot == 13 ? DreamTick : DuskTick;
                var light = day ? DioramaLightingPreset.BrightDay : shot == 5 || shot == 6 || shot == 11 ? DioramaLightingPreset.Morning :
                    shot == 13 ? DioramaLightingPreset.WarmNight : DioramaLightingPreset.GoldenDusk;
                if (shot == 8)
                {
                    FinishDialogue(ref Gameplay.caregiver_dialogue_choices, Gameplay);
                    CheckDreamTrace();
                }
                ResetScene(tick, light);
                switch (shot)
                {
                    case 0:
                    case 1: Hero(); break;
                    case 2: Cutaway(1, 23f); break;
                    case 3: SetAutoCutawayFraming(); break;
                    case 4: BeginDrop(); break;
                    case 5:
                        EnterRole(RoleplayRole.Caregiver, Corridor().room_id);
                        Gameplay.wall_collision = ProbeCorridorWall(Corridor());
                        break;
                    case 6:
                        OpenCaregiverDialogue();
                        _caregiverSession = _dialogueConfigured && _api.IsMultiTurn(_api.Session(_dialogue));
                        Gameplay.bedside_cue_card = _api.ReadBedside(_api.Session(_dialogue), Gameplay);
                        break;
                    case 8:
                        EnterAtAnchor(RoleplayRole.VisitingFamily, new Vector3(1.5f, 0.52f, 42f), 14f, 3f);
                        _familySession = _api.Begin(_dialogue, _bedsideResident, RoleplayRole.VisitingFamily, "PushWheelchairStroll") &&
                            _api.IsMultiTurn(_api.Session(_dialogue));
                        Gameplay.family_dialogue_choices += _api.ChooseWarm(_dialogue, true, Gameplay) ? 1 : 0;
                        break;
                    case 9:
                        EnterAtAnchor(RoleplayRole.ResidentWheelchair, new Vector3(1.8f, 0.46f, 41.2f), 8f, 0f);
                        break;
                    case 10:
                        EnterAtAnchor(RoleplayRole.ResidentWheelchair, Boardwalk, 24f, 0f);
                        _wheelchairSession = _api.Waterfront(_dialogue) && _api.IsMultiTurn(_api.Session(_dialogue));
                        break;
                    case 11: EnterAtAnchor(RoleplayRole.Caregiver, SouthGarden, 22f, 2f); break;
                    case 12:
                        ApplyBloom(EmpathyBloomMode.ShowcaseWarmBloom);
                        _spectacle.FocusPastLifeLandmark(_bedsideResident, null, true);
                        _cameraController.SnapToTelephotoPose(new Vector3(4f, 4.5f, 34f), 68.5f, 26f, 23.8f, 28.5f);
                        break;
                    case 13: EnterDreamscape(); break;
                }
            }

            private void OpenCaregiverDialogue()
            {
                EnterRole(RoleplayRole.Caregiver, _bedsideRoom, _bedsideResident);
                _dialogueConfigured = _api.Begin(_dialogue, _bedsideResident, RoleplayRole.Caregiver, "TalkToResident");
                if (_dialogue != null)
                    return;
                AgentStateDto resident = _runtime.CurrentFrame?.agents?.FirstOrDefault(a => a.agent_id == _bedsideResident);
                AgentStaticDto profile = _runtime.Metadata?.agents_static?.FirstOrDefault(a => a.agent_id == _bedsideResident);
                string topic = profile?.cue_card?.soothing_topics?.FirstOrDefault() ?? "熟悉的往事";
                _hud.OpenRoleplayDialogueChoice(new RoleplayPromptViewModel
                {
                    ResidentAgentId = _bedsideResident, ResidentName = resident?.name ?? profile?.name ?? _bedsideResident,
                    RoomId = _bedsideRoom, Mood = (float)(resident?.mood ?? 0.5),
                    Agitation = (float)(resident?.agitation ?? 0.15), WarmTopicAnchor = topic,
                    WarmOptionTextZh = $"不着急，我们慢慢来。您愿意说说{topic}吗？"
                });
            }

            private bool ChooseAndObserveWarm(Gameplay gameplay)
            {
                if (_dialogue == null)
                {
                    _roleplay.TriggerCaregiverDialogue(CaregiverDialogueStyle.PatientReminisce, _bedsideResident);
                    return false;
                }
                bool advanced = _api.ChooseWarm(_dialogue, false, gameplay);
                if (advanced && gameplay != null)
                {
                    object session = _api.Session(_dialogue);
                    gameplay.empathy_ripple_and_beacon |= _api.WarmFeedback(session) && !string.IsNullOrEmpty(_spectacle.ActiveLandmarkId);
                    _traceFeedback |= _api.WrittenFeedback(session);
                }
                return advanced;
            }

            private void FinishDialogue(ref int choices, Gameplay gameplay)
            {
                for (int i = 0; i < 4 && _api.IsOpen(_dialogue) && !_api.IsCompleted(_api.Session(_dialogue)); i++)
                {
                    bool advanced = gameplay != null ? ChooseAndObserveWarm(gameplay) : _api.ChooseWarm(_dialogue, false, null);
                    if (!advanced)
                        break;
                    choices++;
                }
            }

            private bool _traceFeedback;

            private void RecordDreamBefore()
            {
                var dreams = Consolidations();
                _traceIdsBefore = new HashSet<string>(dreams.Where(d => d != null).Select(d => d.dream_id), StringComparer.Ordinal);
                Gameplay.dream_count_before = dreams.Length;
                Gameplay.dream_quote_before = DreamQuote();
                _traceFeedback = false;
            }

            private DreamConsolidationDto[] Consolidations()
            {
                QoderDreamStore store = _runtime.Dreams;
                var bundle = store?.GetAgent(_bedsideResident) ?? _runtime.GetDream(_bedsideResident);
                return bundle?.consolidations ?? Array.Empty<DreamConsolidationDto>();
            }

            private string DreamQuote() => _runtime.GetDreamscapeNodes()?.FirstOrDefault(n => n.agent_id == _bedsideResident)?.direction_a_quote_zh;

            private void CheckDreamTrace()
            {
                if (_traceIdsBefore == null)
                    return;
                var dreams = Consolidations();
                Gameplay.dream_count_after = dreams.Length;
                Gameplay.dream_quote_after = DreamQuote();
                Gameplay.dream_trace_id = dreams.FirstOrDefault(d => d?.dream_id != null &&
                    d.dream_id.StartsWith("roleplay_trace", StringComparison.Ordinal) && !_traceIdsBefore.Contains(d.dream_id))?.dream_id;
                Gameplay.qoder_dream_trace_persisted |= !string.IsNullOrEmpty(Gameplay.dream_trace_id) || (_traceFeedback &&
                    (Gameplay.dream_count_after > Gameplay.dream_count_before ||
                    (!string.IsNullOrEmpty(Gameplay.dream_quote_after) && Gameplay.dream_quote_after != Gameplay.dream_quote_before)));
            }

            private void EnterDreamscape()
            {
                _dreamscape.SetDreamscapeActive(true);
                var nodes = _runtime.GetDreamscapeNodes();
                var node = nodes?.FirstOrDefault(n => n.agent_id == _bedsideResident) ??
                    nodes?.FirstOrDefault(n => n.agent_id == "RES_01" || n.agent_id == "RES_07");
                _dreamSelected = node != null;
                if (node != null)
                {
                    _dreamscape.SelectRibbon(node.agent_id);
                    _spectacle.FocusPastLifeLandmark(node.agent_id, null, true);
                }
                _cameraController.SnapToTelephotoPose(new Vector3(16f, 6.8f, 62f), 71.5f, 24f, 23.8f, 29f);
            }

            private void EnterRole(RoleplayRole role, string room = null, string resident = null)
            {
                _roleplay.EnterRoleplay(role, room);
                if (!string.IsNullOrEmpty(resident))
                    _roleplay.FaceBedsideResident(resident);
                _roleplay.CompleteCameraTransitionImmediate();
            }

            private void EnterAtAnchor(RoleplayRole role, Vector3 point, float yaw, float pitch)
            {
                EnterRole(role);
                if (_api.Teleport != null)
                {
                    object[] args = _api.Teleport.GetParameters().Length == 4 ?
                        new object[] { point, 0, yaw, pitch } : new object[] { point, 0, yaw };
                    _api.Teleport.Invoke(_roleplay, args);
                    return;
                }
                // Legacy framing uses the actual roleplay state, so normal Update still owns the camera.
                _api.Player?.SetValue(_roleplay, point);
                _api.LegacyFloor?.SetValue(_roleplay, 0);
                _api.Yaw?.SetValue(_roleplay, yaw);
                _api.TargetYaw?.SetValue(_roleplay, yaw);
                _roleplay.CompleteCameraTransitionImmediate();
            }

            private bool HasRole(RoleplayRole role) => _roleplay.IsActive && _roleplay.ActiveRole == role && !_camera.orthographic;
            private int CurrentFloor => _api.Floor.Read(_roleplay) is int floor && _roleplay.IsActive ? floor : _assembler.SelectedFloorIndex;
            private string Zone => _api.Zone.Read<string>(_roleplay) ?? _api.HintZone.Read<string>(_api.Reticle.Read(_roleplay));
            private Vector3 Foot => _api.Player?.GetValue(_roleplay) is Vector3 position ?
                position : new Vector3(float.NaN, float.NaN, float.NaN);
            private bool NearAnchor(Vector3 anchor)
            {
                Vector3 foot = Foot;
                return Vector2.Distance(new Vector2(foot.x, foot.z), new Vector2(anchor.x, anchor.z)) < 2f;
            }

            private float EyeHeight()
            {
                float height = _camera.transform.position.y - Foot.y;
                return float.IsNaN(height) || float.IsInfinity(height) ? -1f : height;
            }

            private static bool NearHeight(float measured, float expected) => Mathf.Abs(measured - expected) <= 0.07f;

            private RoomDefinitionDto Corridor() => _assembler.CurrentManifest.rooms.First(r => r.room_id == "corridor_south");

            private RoomDefinitionDto CutawaySuite() => _assembler.CurrentManifest.rooms.FirstOrDefault(r =>
                r.room_id == "R201" && r.floor_index == 1) ?? _assembler.CurrentManifest.rooms.First(r => r.room_id == _bedsideRoom);

            private Vector3 Center(RoomDefinitionDto room)
            {
                if (room.center == null || room.center.Length < 2)
                    throw new InvalidOperationException("Room anchor unavailable: " + room.room_id);
                return new Vector3((float)room.center[0], _assembler.GetFloorCurrentWorldY(room.floor_index),
                    (float)room.center[room.center.Length - 1]);
            }

            private void SetAutoCutawayFraming()
            {
                RoomDefinitionDto suite = CutawaySuite();
                Vector3 center = Center(suite);
                _cameraController.SetTiltShiftOverride(0f);
                _cameraController.SnapToPose(center, 24f, 142f, 44f);
                _cameraController.FocusWorldPoint(center, 5.2f);
            }

            private void BeginDrop()
            {
                Hero();
                _sawDropTransition = false;
                _dropContractInvoked = false;
                var courtyard = new Vector3(1.2f, 0f, 16.5f);
                object target = _api.DropConstructor?.Invoke(new object[] { null, null, "中心疗愈中庭", 0, courtyard, true });
                if (target != null && _api.DispatchDrop != null && _api.DoubleClickEvent != null)
                {
                    _api.DispatchDrop.Invoke(_effects, new[] { target });
                    _dropContractInvoked = _roleplay.IsActive;
                    if (_dropContractInvoked)
                        Gameplay.drop_dispatch_path = "OnWorldDoubleClickDropRequested";
                }
                if (!_roleplay.IsActive && target != null && _api.EnterAt != null)
                {
                    _api.EnterAt.Invoke(_roleplay, new[] { (object)RoleplayRole.Caregiver, target });
                    Gameplay.drop_dispatch_path = "EnterRoleplayAtTarget";
                    _dropContractInvoked = _roleplay.IsActive;
                }
                if (!_roleplay.IsActive)
                {
                    Gameplay.drop_dispatch_path = "Legacy EnterRoleplay";
                    _roleplay.EnterRoleplay(RoleplayRole.Caregiver, _bedsideRoom);
                }
            }

            private bool ProbeCorridorWall(RoomDefinitionDto corridor)
            {
                if (_navigator == null || _api.NavigatorMove == null)
                {
                    Gameplay.wall_probe_details = "V4.5 navigator TryMove unavailable";
                    return false;
                }
                RoomBoundsDto bounds = corridor.inner_bounds ?? corridor.bounds;
                Vector2 minimum = new Vector2((float)bounds.x_min, (float)bounds.z_min);
                Vector2 maximum = new Vector2((float)bounds.x_max, (float)bounds.z_max);
                bool longX = maximum.x - minimum.x >= maximum.y - minimum.y;
                Vector2 tangent = longX ? Vector2.right : Vector2.up;
                Vector2 outward = longX ? Vector2.up : Vector2.right;
                foreach (float sign in new[] { 1f, -1f })
                {
                    Vector2 normal = outward * sign;
                    for (int step = 2; step <= 8; step++)
                    {
                        Vector2 start = Vector2.Lerp(minimum, maximum, step / 10f);
                        if (longX)
                            start.y = sign > 0 ? maximum.y - 0.28f : minimum.y + 0.28f;
                        else
                            start.x = sign > 0 ? maximum.x - 0.28f : minimum.x + 0.28f;
                        if (_api.NearestWalkable?.Invoke(_navigator, new object[] { 0, start, corridor.room_id }) is Vector2 nearest &&
                            Vector2.Distance(nearest, start) > 0.1f)
                            continue;
                        var normalTest = new object[] { 0, start, corridor.room_id, normal * 0.8f };
                        _api.NavigatorMove.Invoke(_navigator, normalTest);
                        var diagonalTest = new object[] { 0, start, corridor.room_id, normal * 0.8f + tangent * 0.75f };
                        bool slides = _api.NavigatorMove.Invoke(_navigator, diagonalTest) is true;
                        Vector2 blocked = (Vector2)normalTest[1] - start;
                        Vector2 slid = (Vector2)diagonalTest[1] - start;
                        if (Vector2.Dot(blocked, normal) < 0.28f && diagonalTest[2] as string == corridor.room_id &&
                            slides && Vector2.Dot(slid, normal) < 0.28f && Vector2.Dot(slid, tangent) > 0.25f)
                        {
                            Gameplay.wall_probe_details = $"{corridor.room_id} {start:F2} · normal {blocked:F2} · diagonal {slid:F2}";
                            return true;
                        }
                    }
                }
                Gameplay.wall_probe_details = $"{corridor.room_id} had no probe point with both wall blocking and tangential motion";
                return false;
            }

            private void VerifyShotState(int index)
            {
                switch (index)
                {
                    case 3:
                        Gameplay.auto_cutaway = _assembler.ActiveViewMode == FloorViewMode.StackedCutaway &&
                            _assembler.SelectedFloorIndex == CutawaySuite().floor_index && _camera.orthographic &&
                            _cameraController.CurrentOrthoSize <= 14.5f;
                        Gameplay.cutaway_half_wall = Gameplay.auto_cutaway && _assembler.AutoFrontWallHalfDrop;
                        break;
                    case 4:
                        Gameplay.double_click_drop = _dropContractInvoked && _sawDropTransition &&
                            _roleplay.IsActive && _roleplay.IsCameraTransitionComplete && !_camera.orthographic &&
                            CurrentFloor == 0 && NearAnchor(new Vector3(1.2f, 0f, 16.5f));
                        break;
                    case 5:
                        Gameplay.caregiver_eye_height = EyeHeight();
                        Gameplay.corridor_zone = Zone;
                        Gameplay.corridor_primary_action = _api.PrimaryLabel.Read<string>(_api.Reticle.Read(_roleplay));
                        break;
                    case 8:
                        Gameplay.family_eye_height = EyeHeight();
                        Gameplay.family_wheelchair_stroll = _api.Stroll.Read<bool>(_roleplay);
                        break;
                    case 9:
                        Gameplay.wheelchair_eye_height = EyeHeight();
                        Gameplay.bridge_elevation = float.IsNaN(Foot.y) ? -1f : Foot.y - _assembler.GetFloorCurrentWorldY(0);
                        Gameplay.bridge_slope_pitch_deg = _api.Pitch.Read<float>(_api.Reticle.Read(_roleplay));
                        Gameplay.wheelchair_bridge_pitch = HasRole(RoleplayRole.ResidentWheelchair) &&
                            NearAnchor(new Vector3(1.8f, 0.46f, 41.2f)) && Gameplay.bridge_elevation > 0.2f &&
                            Mathf.Abs(Gameplay.bridge_slope_pitch_deg) > 0.25f;
                        break;
                    case 11:
                        Gameplay.south_garden_zone = Zone;
                        Gameplay.south_garden_traversal = HasRole(RoleplayRole.Caregiver) && CurrentFloor == 0 &&
                            NearAnchor(SouthGarden) && !string.IsNullOrEmpty(Zone);
                        break;
                    case 13:
                        CheckDreamTrace();
                        Gameplay.qoder_dream_trace_persisted &= _dreamscape.IsActive && _dreamSelected &&
                            (_runtime.GetDreamscapeNodes()?.Any(n => n.agent_id == _bedsideResident) ?? false);
                        break;
                }
            }

            private void CompleteShot()
            {
                CheckIme();
                if (_shotConfigured)
                    VerifyShotState(_shotIndex);
                if (_mode != "perf")
                {
                    Shot shot = DescribeShot();
                    try
                    {
                        if (_shotConfigured)
                            CompositeAndSaveFrame(shot);
                    }
                    catch (Exception ex)
                    {
                        shot.error = ex.Message;
                        Report.diagnostics.Add(shot.filename + " capture: " + ex);
                    }
                    Report.screenshots.Add(shot);
                }
                if (_shotConfigured && _shotIndex == 8)
                {
                    FinishDialogue(ref Gameplay.family_dialogue_choices, null);
                    Gameplay.family_wheelchair_stroll |= _api.Stroll.Read<bool>(_roleplay);
                }
                if (_shotConfigured && _shotIndex == 10)
                    FinishDialogue(ref Gameplay.wheelchair_dialogue_choices, null);
                _shotIndex++;
                _phase = Phase.Prepare;
            }

            private Shot DescribeShot() => new Shot
            {
                filename = ShotNames[_shotIndex], full_path = Path.Combine(_output, ShotNames[_shotIndex]),
                width = QhdWidth, height = QhdHeight, highlight_summary = Highlights[_shotIndex], error = _shotError,
                camera_position = _camera.transform.position, camera_euler = _camera.transform.eulerAngles,
                orthographic = _camera.orthographic, ortho_size_or_fov = _camera.orthographic ? _camera.orthographicSize : _camera.fieldOfView,
                tilt_shift_params = _cameraController.CurrentTiltShiftParams, view = _assembler.ActiveViewMode.ToString(),
                role = _roleplay.IsActive ? _roleplay.ActiveRole.ToString() : null, zone = Zone,
                lighting = _lighting.ActivePreset.ToString(), tick = _runtime.CurrentFrame?.tick ?? -1,
                empathy_mode = _spectacle.ActiveBloomMode.ToString(), empathy_warmth = _spectacle.CurrentEmpathyWarmth01,
                empathy_radius_m = _spectacle.CurrentBloomRadiusMeters, active_landmark_id = _spectacle.ActiveLandmarkId,
                white_city_instances = _city.TotalInstanceCount, white_city_draw_calls = _city.ActiveDrawCallCount,
                post_fx_enabled = PostFxActive, shadows_enabled = ShadowsActive
            };

            private void CompositeAndSaveFrame(Shot shot)
            {
                if (_worldRt == null || _uiRt == null || !_worldRt.IsCreated() || !_uiRt.IsCreated())
                    throw new InvalidOperationException("The live HDR and UI render targets are unavailable.");
                if (_postRt == null)
                    _postRt = CreateTarget(QhdWidth, QhdHeight, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 1);
                var worldTex = new Texture2D(QhdWidth, QhdHeight, TextureFormat.RGBA32, false, false);
                var uiTex = new Texture2D(QhdWidth, QhdHeight, TextureFormat.RGBA32, false, false);
                var outputTex = new Texture2D(QhdWidth, QhdHeight, TextureFormat.RGB24, false, false);
                RenderTexture active = RenderTexture.active;
                bool srgb = GL.sRGBWrite;
                try
                {
                    _camera.targetTexture = _worldRt;
                    _panelSettings.targetTexture = _uiRt;
                    FlushAllInstancedRenderersBeforeManualRender();
                    _camera.Render();
                    GL.sRGBWrite = true;
                    Graphics.Blit(_worldRt, _postRt);
                    GL.sRGBWrite = srgb;
                    RenderUiDocumentToTargetTexture();
                    Color32[] world = ReadPixels(_postRt, worldTex);
                    Color32[] ui = ReadPixels(_uiRt, uiTex);
                    for (int i = 0; i < world.Length; i++)
                    {
                        Color32 background = world[i];
                        Color32 foreground = ui[i];
                        if (background.r > 8 || background.g > 8 || background.b > 8)
                            shot.world_nonblack_pixels++;
                        if (foreground.a > 0)
                        {
                            shot.ui_pixels++;
                            // UI Toolkit writes premultiplied color. Decode each sRGB channel before source-over.
                            float uncovered = 1f - foreground.a / 255f;
                            background = new Color32(Blend(foreground.r, background.r, uncovered),
                                Blend(foreground.g, background.g, uncovered), Blend(foreground.b, background.b, uncovered), 255);
                        }
                        background.a = 255;
                        world[i] = background;
                    }
                    if (shot.world_nonblack_pixels < world.Length / 100 || shot.ui_pixels == 0)
                        throw new InvalidOperationException($"Camera/UI readback is empty or nearly black (world {shot.world_nonblack_pixels}, UI {shot.ui_pixels}).");
                    outputTex.SetPixels32(world);
                    outputTex.Apply(false, false);
                    byte[] png = outputTex.EncodeToPNG();
                    if (png == null || png.Length == 0)
                        throw new InvalidOperationException("PNG encoding produced no bytes.");
                    File.WriteAllBytes(shot.full_path, png);
                    shot.captured = true;
                }
                finally
                {
                    GL.sRGBWrite = srgb;
                    RenderTexture.active = active;
                    Object.DestroyImmediate(worldTex);
                    Object.DestroyImmediate(uiTex);
                    Object.DestroyImmediate(outputTex);
                }
            }

            private void FlushAllInstancedRenderersBeforeManualRender()
            {
                foreach (InstancedFlush flusher in _flushers)
                    flusher.Submit();
            }

            private byte Blend(byte premultiplied, byte opaque, float uncovered)
            {
                float linear = _gammaToLinear[premultiplied] + _gammaToLinear[opaque] * uncovered;
                return (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.LinearToGammaSpace(linear) * 255f), 0, 255);
            }

            private void RenderUiDocumentToTargetTexture()
            {
                IPanel panel = _uiDocument.rootVisualElement.panel;
                if (panel == null || (_panelRender == null && _panelRepaint == null))
                    throw new InvalidOperationException("The live UI Toolkit panel render path is unavailable.");
                _panelApply?.Invoke(_panelSettings, null);
                _panelUpdate?.Invoke(panel, null);
                RenderTexture.active = _uiRt;
                GL.Clear(true, true, Color.clear);
                if (_panelRender != null)
                    _panelRender.Invoke(panel, null);
                else
                    _panelRepaint.Invoke(panel, new object[] { new Event { type = UnityEngine.EventType.Repaint } });
            }

            private static Color32[] ReadPixels(RenderTexture source, Texture2D destination)
            {
                RenderTexture.active = source;
                destination.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0, false);
                destination.Apply(false, false);
                return destination.GetPixels32();
            }

            public void Dispose()
            {
                if (_settingsApplied)
                {
                    QualitySettings.vSyncCount = _savedVSync;
                    Application.targetFrameRate = _savedRate;
                    Application.runInBackground = _savedBackground;
                    Time.captureFramerate = _savedCaptureRate;
                }
                if (_targetsSaved)
                {
                    if (_camera != null)
                    {
                        _camera.targetTexture = _originalCameraRt;
                        _camera.aspect = _originalAspect;
                    }
                    if (_panelSettings != null)
                    {
                        _panelSettings.targetTexture = _originalPanelRt;
                        _panelSettings.clearColor = _originalPanelClear;
                        _panelSettings.clearDepthStencil = _originalPanelDepth;
                        _panelSettings.colorClearValue = _originalPanelColor;
                        _panelApply?.Invoke(_panelSettings, null);
                    }
                }
                ReleaseTarget(ref _worldRt);
                ReleaseTarget(ref _uiRt);
                ReleaseTarget(ref _postRt);
                if (_selectionSaved)
                    Selection.objects = _savedSelection;
                _sampler?.Dispose();
                _views?.Dispose();
            }
        }
    }
}
