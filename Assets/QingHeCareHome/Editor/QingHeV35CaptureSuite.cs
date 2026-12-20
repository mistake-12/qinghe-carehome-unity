using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using QingHeCareHome.Bridge;
using QingHeCareHome.Core;
using QingHeCareHome.UI;
using QingHeCareHome.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using Pose = QingHeCareHome.Core.Pose;

namespace QingHeCareHome.Editor
{
    /// <summary>
    /// QingHe CareHome V3.5 Automated Real DX11 Play Mode Exhibition Capture Suite (15 x 16:9 QHD 2560x1440, Gizmos OFF).
    /// Enters live Unity 2022.3 Play Mode on Direct3D 11, enforces 9/9 custom shaders + 0 pink materials + <1e-9 conservation,
    /// explicitly flushes GPU-instanced WhiteCity & Empathy/Dual-Tempo batches before HDR Camera + Tilt-Shift PostFX render,
    /// and composites live UI Toolkit offscreen sRGB PanelSettings cleanly via linear-space Porter-Duff blending.
    /// </summary>
    [InitializeOnLoad]
    public static class QingHeV35CaptureSuite
    {
        private const string ScenePath = "Assets/QingHeCareHome/Scenes/QingHeCareHome.unity";
        private const string DefaultOutDir = @"C:\Users\Vance\orca\workspaces\养老院研究\porbeagle\outputs\v3_5_unity_captures";

        private const string ActiveKey = "QingHe_V35Capture_Active";
        private const string OutDirKey = "QingHe_V35Capture_OutDir";
        private const string ExitOnDoneKey = "QingHe_V35Capture_ExitOnDone";
        private const string StartTimeKey = "QingHe_V35Capture_StartTime";
        private const string WidthKey = "QingHe_V35Capture_Width";
        private const string HeightKey = "QingHe_V35Capture_Height";
        private const string PendingExitKey = "QingHe_V35Capture_PendingExit";
        private const string PendingExitCodeKey = "QingHe_V35Capture_PendingExitCode";

        private static readonly string[] ShotFileNames =
        {
            "01a_v35_golden_dusk_hero_clean.png",
            "01b_v35_golden_dusk_ui.png",
            "02_v35_2700k_night_lantern_panorama.png",
            "03_v35_gentle_rain_canal_reflection.png",
            "04_v35_2f_rehab_cutaway_skyline.png",
            "05_v35_3f_activity_cutaway_skyline.png",
            "06_v35_4f_conservatory_sky_garden_metropolis.png",
            "07_v35_single_suite_memory_cue_closeup.png",
            "08_v35_courtyard_canal_chromatic_boundary.png",
            "09_v35_wheelchair_108m_canal_dual_tempo.png",
            "10_v35_caregiver_bedside_empathy_roleplay.png",
            "11_v35_qoder_dreamscape_past_life_landmarks.png",
            "12a_v35_empathy_bloom_baseline_cool.png",
            "12b_v35_empathy_bloom_directionA_warm.png",
            "13_v35_telemetry_conservation_drawer_ui.png",
            "14_v35_south_arrival_loop_eco_parking.png"
        };

        [Serializable]
        private sealed class ShotTelemetryEntry
        {
            public int index;
            public string file;
            public int width;
            public int height;
            public bool hide_ui;
            public int ui_pixels;
            public string lighting_preset;
            public string weather_preset;
            public string arm_id;
            public int tick;
            public bool orthographic;
            public float ortho_size_or_fov;
            public Vector3 cam_pos;
            public Vector3 cam_euler;
            public Vector4 tilt_shift_params;
            public float empathy_warmth;
            public float empathy_radius_m;
            public string active_landmark_id;
        }

        [Serializable]
        private sealed class CaptureSuiteManifest
        {
            public string schema_version = "3.5.0";
            public string timestamp_utc;
            public string graphics_device_type;
            public string graphics_device_name;
            public int resolution_width;
            public int resolution_height;
            public int total_renderers;
            public int pink_or_null_materials;
            public int supported_custom_shaders;
            public int city_instances;
            public int city_draw_calls;
            public int city_colliders;
            public float city_coverage_m;
            public double handoff_conservation_error_min;
            public List<ShotTelemetryEntry> shots = new List<ShotTelemetryEntry>();
        }

        private static int _step = -1;
        private static int _waitFrames;
        private static float _settleUntil;
        private static int _lastFrame = -1;
        private static int _bedsideTick = 3390;
        private static string _bedsideResidentId = "RES_01";
        private static string _bedsideRoomId = "R101";

        // Diegetic Time-of-Day Simulation Ticks (Day 03 = 2880 + minute_of_day)
        private const int MorningTickFallback = 3390; // Day 03 · 08:30 (Morning)
        private const int BrightDayTick = 3495;       // Day 03 · 10:15 (BrightDay)
        private const int GoldenDuskTick = 3945;      // Day 03 · 17:45 (GoldenDusk)
        private const int RainBlueHourTick = 3980;    // Day 03 · 18:20 (GentleRain BlueHour)
        private const int WarmNightTick = 4170;       // Day 03 · 21:30 (WarmNight)
        private const int DreamscapeTick = 4200;      // Day 03 · 22:00 (Nocturnal Dreamscape)

        private static RenderTexture _worldRt;
        private static RenderTexture _uiRt;
        private static RenderTexture _origCamRt;
        private static RenderTexture _origUiRt;
        private static bool _origUiClearColor;
        private static bool _origUiClearDepth;
        private static Color _origUiClearVal;
        private static CaptureSuiteManifest _suiteManifest;
        private static bool _playerLoopHooked;
        private static readonly Dictionary<EditorWindow, bool> SavedGizmos = new Dictionary<EditorWindow, bool>();

        static QingHeV35CaptureSuite()
        {
            EditorApplication.update += TickCapture;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ActiveKey, false))
            {
                SetPlayerLoopHook(true);
            }
            else if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.EnteredEditMode)
            {
                SetPlayerLoopHook(false);
                if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(PendingExitKey, false))
                {
                    int code = SessionState.GetInt(PendingExitCodeKey, 0);
                    SessionState.SetBool(PendingExitKey, false);
                    EditorApplication.Exit(code);
                }
            }
        }

        private static void SetPlayerLoopHook(bool active)
        {
            if (_playerLoopHooked == active) return;
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            int stage = Array.FindIndex(loop.subSystemList, s => s.type == typeof(PostLateUpdate));
            if (stage < 0) return;
            PlayerLoopSystem post = loop.subSystemList[stage];
            List<PlayerLoopSystem> tail = (post.subSystemList ?? Array.Empty<PlayerLoopSystem>())
                .Where(s => s.type != typeof(QingHeV35CaptureSuite))
                .ToList();
            if (active)
            {
                tail.Add(new PlayerLoopSystem
                {
                    type = typeof(QingHeV35CaptureSuite),
                    updateDelegate = TickCapture
                });
            }
            post.subSystemList = tail.ToArray();
            loop.subSystemList[stage] = post;
            PlayerLoop.SetPlayerLoop(loop);
            _playerLoopHooked = active;
        }

        [MenuItem("QingHe Care Home/Capture V3.5 Exhibition Suite (15x16:9 QHD DX11)")]
        public static void CaptureV35PlayModeShotsBatch()
        {
            string outDir = Environment.GetEnvironmentVariable("QINGHE_V35_CAPTURE_OUT_DIR");
            if (string.IsNullOrEmpty(outDir))
            {
                outDir = DefaultOutDir;
            }

            int width = 2560;
            int height = 1440;
            string resEnv = Environment.GetEnvironmentVariable("QINGHE_V35_CAPTURE_RES");
            if (!string.IsNullOrEmpty(resEnv))
            {
                string[] parts = resEnv.ToLowerInvariant().Split('x');
                if (parts.Length == 2 && int.TryParse(parts[0], out int w) && int.TryParse(parts[1], out int h) && w >= 1280 && h >= 720)
                {
                    width = w;
                    height = h;
                }
            }

            Directory.CreateDirectory(outDir);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            bool cliExecute = Environment.GetCommandLineArgs().Any(a => string.Equals(a, "-executeMethod", StringComparison.OrdinalIgnoreCase));
            SessionState.SetBool(ActiveKey, true);
            SessionState.SetString(OutDirKey, outDir);
            SessionState.SetBool(ExitOnDoneKey, Application.isBatchMode || cliExecute);
            SessionState.SetBool(PendingExitKey, false);
            SessionState.SetFloat(StartTimeKey, (float)EditorApplication.timeSinceStartup);
            SessionState.SetInt(WidthKey, width);
            SessionState.SetInt(HeightKey, height);

            _step = -1;
            _waitFrames = 0;
            _lastFrame = -1;
            _suiteManifest = null;

            Debug.Log($"[QingHeV35Capture] Starting real DX11 Play Mode 16-shot {width}x{height} 16:9 capture suite -> {outDir}");
            Application.runInBackground = true;
            EditorApplication.isPlaying = true;
        }

        private static void TickCapture()
        {
            if (SessionState.GetBool(PendingExitKey, false) && !EditorApplication.isPlaying && !EditorApplication.isCompiling)
            {
                int code = SessionState.GetInt(PendingExitCodeKey, 0);
                SessionState.SetBool(PendingExitKey, false);
                EditorApplication.Exit(code);
                return;
            }

            if (!SessionState.GetBool(ActiveKey, false))
            {
                return;
            }

            float startedAt = SessionState.GetFloat(StartTimeKey, 0f);
            if (startedAt > 0f && (float)EditorApplication.timeSinceStartup - startedAt > 960f)
            {
                Debug.LogError("[QingHeV35Capture] Timed out waiting for V3.5 Play Mode capture sequence.");
                FinishCapture(1);
                return;
            }

            if (!EditorApplication.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            if (!_playerLoopHooked)
            {
                SetPlayerLoopHook(true);
            }
            Application.runInBackground = true;

            CareHomeRuntimeService runtime = UnityEngine.Object.FindObjectOfType<CareHomeRuntimeService>();
            WardDioramaAssembler assembler = UnityEngine.Object.FindObjectOfType<WardDioramaAssembler>();
            DioramaCameraController camCtrl = UnityEngine.Object.FindObjectOfType<DioramaCameraController>();
            DioramaLightingController lightingCtrl = UnityEngine.Object.FindObjectOfType<DioramaLightingController>();
            WeatherAtmosphereController weather = UnityEngine.Object.FindObjectOfType<WeatherAtmosphereController>();
            RoleplayController roleplay = UnityEngine.Object.FindObjectOfType<RoleplayController>();
            DreamscapeTheaterController dream = UnityEngine.Object.FindObjectOfType<DreamscapeTheaterController>();
            CinemaDirectorController cinema = UnityEngine.Object.FindObjectOfType<CinemaDirectorController>();
            InfiniteWhiteCityRenderer city = UnityEngine.Object.FindObjectOfType<InfiniteWhiteCityRenderer>();
            MetropolisEmpathySpectacleController spectacle = UnityEngine.Object.FindObjectOfType<MetropolisEmpathySpectacleController>();
            QingHeHudManager hud = UnityEngine.Object.FindObjectOfType<QingHeHudManager>();
            UIDocument uiDoc = UnityEngine.Object.FindObjectOfType<UIDocument>();

            if (runtime == null || assembler == null || camCtrl == null || lightingCtrl == null
                || weather == null || roleplay == null || dream == null || cinema == null
                || city == null || hud == null || uiDoc == null)
            {
                return;
            }

            if (!city.IsInitialized || assembler.Agents == null || assembler.Agents.Count == 0
                || uiDoc.rootVisualElement == null || uiDoc.panelSettings == null)
            {
                return;
            }

            if (Time.frameCount == _lastFrame)
            {
                return;
            }
            _lastFrame = Time.frameCount;

            if (Time.realtimeSinceStartup < _settleUntil)
            {
                return;
            }
            if (_waitFrames > 0)
            {
                _waitFrames--;
                return;
            }

            string outDir = SessionState.GetString(OutDirKey, DefaultOutDir);
            int width = SessionState.GetInt(WidthKey, 2560);
            int height = SessionState.GetInt(HeightKey, 1440);
            Directory.CreateDirectory(outDir);

            try
            {
                Camera cam = camCtrl.ControlledCamera != null ? camCtrl.ControlledCamera : camCtrl.GetComponent<Camera>();
                if (cam == null)
                {
                    throw new InvalidOperationException("Missing Main Diorama Camera.");
                }

                if (_step < 0)
                {
                    if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11)
                    {
                        throw new InvalidOperationException("V3.5 Exhibition Capture requires real Direct3D 11 GPU rendering (never -nographics).");
                    }

                    SetCaptureGizmos(false);
                    _suiteManifest = BuildInitialSuiteAudit(width, height, assembler, city);
                    if (_suiteManifest.pink_or_null_materials > 0 || _suiteManifest.supported_custom_shaders < 9)
                    {
                        throw new InvalidOperationException($"Shader/material gate failed: pink_or_null={_suiteManifest.pink_or_null_materials}, supported_custom_shaders={_suiteManifest.supported_custom_shaders}/9.");
                    }

                    // 1. Bind 24-bit depth+stencil sRGB RenderTexture onto live UI Toolkit PanelSettings
                    _origUiRt = uiDoc.panelSettings.targetTexture;
                    _origUiClearColor = uiDoc.panelSettings.clearColor;
                    _origUiClearDepth = uiDoc.panelSettings.clearDepthStencil;
                    _origUiClearVal = uiDoc.panelSettings.colorClearValue;

                    _uiRt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                    {
                        filterMode = FilterMode.Bilinear
                    };
                    _uiRt.Create();

                    uiDoc.panelSettings.targetTexture = _uiRt;
                    uiDoc.panelSettings.clearColor = true;
                    uiDoc.panelSettings.clearDepthStencil = true;
                    uiDoc.panelSettings.colorClearValue = new Color(0f, 0f, 0f, 0f);
                    ApplyPanelSettingsImmediate(uiDoc.panelSettings);

                    // 2. Bind HDR RenderTexture onto Camera so screen-space UI markers align 1:1 with capture pixels
                    _origCamRt = cam.targetTexture;
                    RenderTextureFormat hdrFmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.DefaultHDR)
                        ? RenderTextureFormat.DefaultHDR
                        : RenderTextureFormat.ARGB32;
                    _worldRt = new RenderTexture(width, height, 24, hdrFmt)
                    {
                        antiAliasing = 4,
                        filterMode = FilterMode.Bilinear
                    };
                    _worldRt.Create();
                    cam.targetTexture = _worldRt;
                    cam.aspect = (float)width / height;

                    // Pre-resolve best bedside care tick for Shots 07 & 10
                    ResolveBestBedsideMoment(runtime, assembler);

                    // Configure Shot 0 (01a_v35_golden_dusk_hero_clean.png)
                    ConfigureShot(0, runtime, assembler, camCtrl, lightingCtrl, weather, roleplay, dream, cinema, spectacle, hud);
                    _step = 0;
                    _waitFrames = 28;
                    _settleUntil = Time.realtimeSinceStartup + 1.6f;
                    return;
                }

                // Validate camera mode invariants before saving current step
                bool expectOrtho = _step == 4 || _step == 5 || _step == 6 || _step == 7 || _step == 8 || _step == 15;
                if (!expectOrtho && cam.orthographic)
                {
                    throw new InvalidOperationException($"Step {_step} ({ShotFileNames[_step]}) expected perspective / long-telephoto camera.");
                }
                if (expectOrtho && !cam.orthographic)
                {
                    throw new InvalidOperationException($"Step {_step} ({ShotFileNames[_step]}) expected orthographic architectural camera.");
                }

                bool hideUi = _step == 0 || _step == 3 || hud.IsPhotoMode;
                string shotPath = Path.Combine(outDir, ShotFileNames[_step]);
                int uiPixels = CompositeAndSaveFrame(cam, camCtrl, city, spectacle, uiDoc, _uiRt, shotPath, width, height, hideUi);

                _suiteManifest.shots.Add(new ShotTelemetryEntry
                {
                    index = _step,
                    file = ShotFileNames[_step],
                    width = width,
                    height = height,
                    hide_ui = hideUi,
                    ui_pixels = uiPixels,
                    lighting_preset = lightingCtrl.ActivePreset.ToString(),
                    weather_preset = weather.ActiveWeather.ToString(),
                    arm_id = runtime.CurrentFrame?.arm_id ?? string.Empty,
                    tick = runtime.CurrentFrame?.tick ?? 0,
                    orthographic = cam.orthographic,
                    ortho_size_or_fov = cam.orthographic ? cam.orthographicSize : cam.fieldOfView,
                    cam_pos = cam.transform.position,
                    cam_euler = cam.transform.eulerAngles,
                    tilt_shift_params = camCtrl.CurrentTiltShiftParams,
                    empathy_warmth = spectacle != null ? spectacle.CurrentEmpathyWarmth01 : 0f,
                    empathy_radius_m = spectacle != null ? spectacle.CurrentBloomRadiusMeters : 0f,
                    active_landmark_id = spectacle != null ? (spectacle.ActiveLandmarkId ?? string.Empty) : string.Empty
                });

                _step++;
                if (_step >= ShotFileNames.Length)
                {
                    string manifestPath = Path.Combine(outDir, "v35_capture_manifest.json");
                    File.WriteAllText(manifestPath, JsonUtility.ToJson(_suiteManifest, true), new UTF8Encoding(false));
                    Debug.Log("[QingHeV35Capture] Completed all 16 V3.6 DX11 exhibition shots -> " + manifestPath);
                    FinishCapture(0);
                    return;
                }

                ConfigureShot(_step, runtime, assembler, camCtrl, lightingCtrl, weather, roleplay, dream, cinema, spectacle, hud);
                bool longSettle = _step == 9 || _step == 10 || _step == 11;
                _waitFrames = longSettle ? 18 : 10;
                _settleUntil = Time.realtimeSinceStartup + (longSettle ? 0.55f : 0.30f);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[QingHeV35Capture] Failed at step {_step}: {ex}");
                FinishCapture(1);
            }
        }

        private static void ConfigureShot(
            int step,
            CareHomeRuntimeService runtime,
            WardDioramaAssembler assembler,
            DioramaCameraController camCtrl,
            DioramaLightingController lightingCtrl,
            WeatherAtmosphereController weather,
            RoleplayController roleplay,
            DreamscapeTheaterController dream,
            CinemaDirectorController cinema,
            MetropolisEmpathySpectacleController spectacle,
            QingHeHudManager hud)
        {
            // Clean reset between distinct modes
            if (step != 9 && step != 10 && roleplay.IsActive)
            {
                roleplay.ExitRoleplay();
                roleplay.CompleteCameraReturn();
            }
            if (step != 11 && dream.IsActive)
            {
                dream.SetDreamscapeActive(false);
            }
            if (step != 3)
            {
                if (weather.ActiveWeather != WeatherPreset.Sunny)
                {
                    weather.SetWeather(WeatherPreset.Sunny);
                }
                Shader.SetGlobalFloat("_QingHeRainAmount", 0f);
                Shader.SetGlobalFloat("_QingHeGlobalWetness", 0f);
            }

            camCtrl.ClearTiltShiftOverride();
            camCtrl.SetTiltShiftEnabled(true);
            assembler.SetAutoFrontWallHalfDrop(false);

            // Hero V3.6 Golden Dusk framing: North-West 3/4 long-telephoto exhibition lens (+142 deg yaw, 23.8 deg pitch, 28.5 deg FOV)
            // Embraces the entire 2.8-Hectare (184m x 152m) Waterfront Sanctuary Park Estate (North Lotus Pond + Curved Footbridge +
            // Waterfront Boardwalk + Z=+78m 20m Jewel-Teal Canal + Twin 30.4m White Bridges + East Tai-Chi Track + West Horticulture Park +
            // South Arrival Loop & Eco-Parking) PLUS 10+ receding layers of Ring 1-3 skyscrapers dissolving into rose-lavender horizon mist!
            Vector3 heroTarget = new Vector3(1.5f, 3.5f, 6.0f);
            const float heroSpan = 67.5f;
            const float heroYaw = 142.0f;
            const float heroPitch = 23.8f;
            const float heroFov = 28.5f;

            switch (step)
            {
                case 0: // 01a_v35_golden_dusk_hero_clean.png (Zero UI Exhibition Edition — pure ivory street trees & 2.8ha oasis!)
                    runtime.SetMode(DataSourceMode.Offline);
                    runtime.SwitchArm(ArmId.DirectionA_Full);
                    runtime.SetSpeed(1.0f);
                    runtime.Pause();
                    runtime.Seek(GoldenDuskTick);
                    runtime.SelectAgent(null);
                    hud.CloseCharacterDrawer();
                    hud.SetBottomBarExpanded(false);
                    weather.SetWeather(WeatherPreset.Sunny);
                    cinema.SetPhotoMode(true);
                    spectacle?.ClearFocusedLandmark();
                    spectacle?.SetUrbanPulseEnabled(true);
                    spectacle?.SetEmpathyBloomMode(EmpathyBloomMode.ShowcaseCoolBaseline, true);
                    assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
                    camCtrl.SnapToTelephotoPose(heroTarget, heroSpan, heroYaw, heroPitch, heroFov);
                    break;

                case 1: // 01b_v35_golden_dusk_ui.png (Swiss x Washi UI Edition with live Day 03 · 17:45 AutoSimulation Empathy Bloom)
                    runtime.Seek(GoldenDuskTick);
                    cinema.SetPhotoMode(false);
                    hud.CloseCharacterDrawer();
                    hud.SetBottomBarExpanded(false);
                    spectacle?.ClearFocusedLandmark();
                    spectacle?.SetEmpathyBloomMode(EmpathyBloomMode.AutoSimulation, true);
                    assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
                    camCtrl.SnapToTelephotoPose(heroTarget, heroSpan, heroYaw, heroPitch, heroFov);
                    break;

                case 2: // 02_v35_2700k_night_lantern_panorama.png (Day 03 · 21:30 — pure cool indigo-ivory city trees vs 2.8ha 2700K sanctuary jewel box!)
                    runtime.Seek(WarmNightTick);
                    cinema.SetPhotoMode(false);
                    weather.SetWeather(WeatherPreset.Sunny);
                    spectacle?.ClearFocusedLandmark();
                    spectacle?.SetEmpathyBloomMode(EmpathyBloomMode.ShowcaseCoolBaseline, true);
                    assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.WarmNight);
                    camCtrl.SnapToTelephotoPose(new Vector3(1.0f, 3.5f, 6.5f), 67.0f, 144.0f, 24.0f, 28.5f);
                    break;

                case 3: // 03_v35_gentle_rain_canal_reflection.png (Photo Mode Clean — Day 03 · 18:20, North Lotus Park + Canal + Bridges in slanted rain!)
                    runtime.Seek(RainBlueHourTick);
                    assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.BlueHour);
                    weather.SetWeather(WeatherPreset.GentleRain);
                    PrewarmRainParticles(weather);
                    spectacle?.ClearFocusedLandmark();
                    spectacle?.SetEmpathyBloomMode(EmpathyBloomMode.ShowcaseCoolBaseline, true);
                    cinema.SetPhotoMode(true);
                    camCtrl.SnapToTelephotoPose(new Vector3(-1.5f, 2.8f, 34.0f), 50.0f, 139.0f, 24.0f, 28.5f);
                    break;

                case 4: // 04_v35_2f_rehab_cutaway_skyline.png (2F +3.2m True-Elevation Cutaway + North Lotus Park & White Skyline Parallax!)
                    runtime.Seek(GoldenDuskTick);
                    cinema.SetPhotoMode(false);
                    weather.SetWeather(WeatherPreset.Sunny);
                    spectacle?.SetEmpathyBloomMode(EmpathyBloomMode.ShowcaseCoolBaseline, true);
                    assembler.SetViewMode(FloorViewMode.StackedCutaway, 1, true);
                    assembler.SetAutoFrontWallHalfDrop(true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
                    camCtrl.SetTiltShiftOverride(0f);
                    Vector3 rehabFocus = assembler.RoomLayouts.TryGetValue("F2_activity_room", out RoomLayoutSpec r2)
                        ? r2.Bounds.CenterOnFloor(assembler.GetFloorYOffset(1) + 1.5f) + new Vector3(-2.0f, 0f, 14.5f)
                        : new Vector3(10f, 4.7f, 0f);
                    camCtrl.SnapToPose(rehabFocus, 23.0f, 20.0f, 21.0f);
                    break;

                case 5: // 05_v35_3f_activity_cutaway_skyline.png (3F +6.4m True-Elevation Cutaway + North Lotus Park & White Skyline Parallax!)
                    runtime.Seek(BrightDayTick);
                    cinema.SetPhotoMode(false);
                    spectacle?.SetEmpathyBloomMode(EmpathyBloomMode.ShowcaseCoolBaseline, true);
                    assembler.SetViewMode(FloorViewMode.StackedCutaway, 2, true);
                    assembler.SetAutoFrontWallHalfDrop(true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.BrightDay);
                    camCtrl.SetTiltShiftOverride(0f);
                    Vector3 actFocus = assembler.RoomLayouts.TryGetValue("F3_activity_room", out RoomLayoutSpec r3)
                        ? r3.Bounds.CenterOnFloor(assembler.GetFloorYOffset(2) + 1.5f) + new Vector3(-2.0f, 0f, 14.5f)
                        : new Vector3(10f, 7.9f, 0f);
                    camCtrl.SnapToPose(actFocus, 23.0f, 22.0f, 21.0f);
                    break;

                case 6: // 06_v35_4f_conservatory_sky_garden_metropolis.png (4F Conservatory & Rooftop Pergolas overlooking Lotus Park, Canal & Skyline, TS = 0.00!)
                    runtime.Seek(GoldenDuskTick);
                    assembler.SetAutoFrontWallHalfDrop(false);
                    assembler.SetViewMode(FloorViewMode.FullBuilding, 3, true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
                    spectacle?.SetEmpathyBloomMode(EmpathyBloomMode.ShowcaseCoolBaseline, true);
                    camCtrl.ApplyPreset(DioramaCameraPreset.ConservatorySkyGarden, true);
                    camCtrl.SetTiltShiftOverride(0f);
                    camCtrl.SnapToPose(new Vector3(1.5f, 11.4f, 16.0f), 32.5f, 24.0f, 22.5f);
                    break;

                case 7: // 07_v35_single_suite_memory_cue_closeup.png (Single Suite Close-up + Morning + Bedside Memory Cue Card)
                    runtime.Seek(_bedsideTick);
                    runtime.Pause();
                    int suiteFloor = assembler.RoomLayouts.TryGetValue(_bedsideRoomId, out RoomLayoutSpec suiteSpec)
                        ? suiteSpec.FloorIndex
                        : 0;
                    assembler.SetViewMode(FloorViewMode.SoloFloor, suiteFloor, true);
                    assembler.SetAutoFrontWallHalfDrop(true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.Morning);
                    runtime.SelectAgent(_bedsideResidentId);
                    hud.SetBottomBarExpanded(false);
                    camCtrl.ClearAgentFollow();
                    camCtrl.SetTiltShiftOverride(0f);
                    Vector3 suiteFocus = suiteSpec != null
                        ? suiteSpec.Bounds.CenterOnFloor(assembler.GetFloorCurrentWorldY(suiteFloor) + 0.65f) + new Vector3(0.8f, 0f, 0.2f)
                        : new Vector3(24f, 0.65f, -8f);
                    camCtrl.SnapToPose(suiteFocus, 4.15f, -18.0f, 36.0f);
                    break;

                case 8: // 08_v35_courtyard_canal_chromatic_boundary.png (North Waterfront Lotus Koi Pond & Boardwalk <-> 20m Jewel-Teal Canal & White Bridge!)
                    runtime.SelectAgent(null);
                    hud.CloseCharacterDrawer();
                    runtime.Seek(GoldenDuskTick);
                    runtime.Pause();
                    assembler.SetAutoFrontWallHalfDrop(false);
                    assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
                    spectacle?.ClearFocusedLandmark();
                    spectacle?.SetEmpathyBloomMode(EmpathyBloomMode.ShowcaseCoolBaseline, true);
                    camCtrl.SetTiltShiftOverride(0f);
                    camCtrl.SnapToPose(new Vector3(2.0f, 1.2f, 54.0f), 27.5f, 140.0f, 26.5f);
                    break;

                case 9: // 09_v35_wheelchair_108m_canal_dual_tempo.png (V4.0 1.08m Wheelchair on North Waterfront Overlook Z=+63.6m -> Canal, Bridge & Dual-Tempo Skyline)
                    runtime.Seek(GoldenDuskTick);
                    runtime.Pause();
                    assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
                    spectacle?.SetUrbanPulseEnabled(true);
                    spectacle?.SetEmpathyBloomMode(EmpathyBloomMode.ShowcaseCoolBaseline, true);
                    roleplay.EnterRoleplay(RoleplayRole.ResidentWheelchair);
                    roleplay.CompleteCameraTransitionImmediate();
                    break;

                case 10: // 10_v35_caregiver_bedside_empathy_roleplay.png (V4.0 Caregiver Bedside Empathy Roleplay — zero duplicate caregiver!)
                    roleplay.ExitRoleplay();
                    roleplay.CompleteCameraReturn();
                    runtime.Seek(_bedsideTick);
                    runtime.Pause();
                    AgentStateDto resDto = runtime.CurrentFrame.agents.FirstOrDefault(a => a.agent_id == _bedsideResidentId)
                        ?? runtime.CurrentFrame.agents.First(a => a.role == Role.resident);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.Morning);
                    roleplay.EnterRoleplay(RoleplayRole.Caregiver, resDto.room_id);
                    roleplay.FaceBedsideResident(resDto.agent_id);
                    roleplay.CompleteCameraTransitionImmediate();
                    AgentStaticDto staticProfile = runtime.Metadata?.agents_static?.FirstOrDefault(a => a.agent_id == resDto.agent_id);
                    string soothingTopic = staticProfile?.cue_card?.soothing_topics?.FirstOrDefault() ?? "年轻时在青河执教的往事";
                    hud.OpenRoleplayDialogueChoice(new RoleplayPromptViewModel
                    {
                        ResidentAgentId = resDto.agent_id,
                        ResidentName = resDto.name,
                        RoomId = resDto.room_id,
                        Mood = (float)resDto.mood,
                        Agitation = (float)(resDto.agitation ?? 0.15),
                        WarmTopicAnchor = soothingTopic,
                        WarmOptionTextZh = $"“不着急，我们慢慢来。听说您很怀念「{soothingTopic}」，愿意给我讲讲吗？”"
                    });
                    break;

                case 11: // 11_v35_qoder_dreamscape_past_life_landmarks.png (Day 03 · 22:00 Nocturnal Dreamscape — 2.8ha Park + Canal + Beacons & Threads!)
                    roleplay.ExitRoleplay();
                    roleplay.CompleteCameraReturn();
                    runtime.SwitchArm(ArmId.DirectionA_Full);
                    runtime.Seek(DreamscapeTick);
                    runtime.Pause();
                    hud.CloseCharacterDrawer();
                    hud.SetBottomBarExpanded(false);
                    assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                    dream.SetDreamscapeActive(true);
                    IReadOnlyList<DreamRibbonNodeDto> nodes = runtime.GetDreamscapeNodes();
                    DreamRibbonNodeDto targetNode = nodes?.FirstOrDefault(n => n.agent_id == "RES_07" && !string.IsNullOrEmpty(n.direction_a_quote_zh))
                        ?? nodes?.FirstOrDefault(n => n.agent_name == "张阿姨" && !string.IsNullOrEmpty(n.direction_a_quote_zh))
                        ?? nodes?.FirstOrDefault();
                    if (targetNode != null)
                    {
                        dream.SelectRibbon(targetNode.agent_id);
                        spectacle?.FocusPastLifeLandmark(targetNode.agent_id, null, true);
                    }
                    camCtrl.SnapToTelephotoPose(new Vector3(16.0f, 6.8f, 62.0f), 71.5f, 24.0f, 23.8f, 29.0f);
                    break;

                case 12: // 12a_v35_empathy_bloom_baseline_cool.png (Locked Comparison Pair A: Day 03 · 17:45 Baseline R=82m Cool Alabaster Isolation)
                    dream.SetDreamscapeActive(false);
                    spectacle?.ClearFocusedLandmark();
                    runtime.SwitchArm(ArmId.Baseline);
                    runtime.Seek(GoldenDuskTick);
                    runtime.Pause();
                    hud.CloseCharacterDrawer();
                    hud.SetBottomBarExpanded(false);
                    weather.SetWeather(WeatherPreset.Sunny);
                    cinema.SetPhotoMode(false);
                    assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
                    spectacle?.ApplyDeterministicShowcaseState(EmpathyBloomMode.ShowcaseCoolBaseline, null, 18.5f);
                    camCtrl.SnapToTelephotoPose(new Vector3(4.0f, 4.5f, 34.0f), 69.5f, 28.0f, 23.8f, 28.5f);
                    break;

                case 13: // 12b_v35_empathy_bloom_directionA_warm.png (Locked Comparison Pair B: Day 03 · 17:45 Direction A R=320m Warm Watercolor Empathy Wave!)
                    runtime.SwitchArm(ArmId.DirectionA_Full);
                    runtime.Seek(GoldenDuskTick);
                    runtime.Pause();
                    hud.CloseCharacterDrawer();
                    hud.SetBottomBarExpanded(false);
                    weather.SetWeather(WeatherPreset.Sunny);
                    cinema.SetPhotoMode(false);
                    assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
                    spectacle?.ClearFocusedLandmark();
                    spectacle?.ApplyDeterministicShowcaseState(EmpathyBloomMode.ShowcaseWarmBloom, null, 18.5f);
                    // EXACT pixel-locked camera pose matching 12a!
                    camCtrl.SnapToTelephotoPose(new Vector3(4.0f, 4.5f, 34.0f), 69.5f, 28.0f, 23.8f, 28.5f);
                    break;

                case 14: // 13_v35_telemetry_conservation_drawer_ui.png (480-min 4-Bucket Conservation Error < 1e-9 Proof)
                    spectacle?.ClearFocusedLandmark();
                    spectacle?.SetEmpathyBloomMode(EmpathyBloomMode.AutoSimulation, true);
                    runtime.SwitchArm(ArmId.DirectionA_Full);
                    runtime.Pause();
                    runtime.Seek(3900);
                    runtime.Seek(runtime.CurrentFrame.tick - (int)runtime.CurrentFrame.conservation.shift_elapsed_min);
                    ConservationCountersDto counters = runtime.CurrentFrame.conservation;
                    var shift = counters?.completed_shift_avg;
                    double bucketErr = shift != null
                        ? Math.Abs(shift.walk_min + shift.care_min + shift.dedicated_comm_min + shift.idle_min - 480.0)
                        : double.PositiveInfinity;
                    double maxErr = Math.Max(bucketErr, Math.Max(
                        Math.Abs(shift?.max_conservation_error_min ?? double.PositiveInfinity),
                        Math.Abs(counters?.conservation_error_min ?? double.PositiveInfinity)));
                    if (shift == null || shift.shift_target_min != 480 || counters.shift_elapsed_min >= 1 || !(maxErr < 1e-9))
                    {
                        throw new InvalidOperationException($"4-bucket 480-min conservation check failed: err={maxErr}");
                    }
                    _suiteManifest.handoff_conservation_error_min = maxErr;
                    assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
                    camCtrl.SnapToTelephotoPose(heroTarget, heroSpan, heroYaw, heroPitch, heroFov);
                    hud.CloseCharacterDrawer();
                    hud.SetBottomBarExpanded(true);
                    break;

                case 15: // 14_v35_south_arrival_loop_eco_parking.png (Dedicated V3.6 South Ceremonial Gate, Teardrop Loop, Shuttle, Cedar Carports & 14 Gouache Visitor Cars!)
                    hud.SetBottomBarExpanded(false);
                    hud.CloseCharacterDrawer();
                    runtime.SwitchArm(ArmId.DirectionA_Full);
                    runtime.Seek(GoldenDuskTick);
                    runtime.Pause();
                    weather.SetWeather(WeatherPreset.Sunny);
                    cinema.SetPhotoMode(false);
                    spectacle?.ClearFocusedLandmark();
                    spectacle?.SetEmpathyBloomMode(EmpathyBloomMode.ShowcaseCoolBaseline, true);
                    assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
                    camCtrl.ApplyPreset(DioramaCameraPreset.CampusSouthPlaza, true);
                    camCtrl.SetTiltShiftOverride(0f);
                    camCtrl.SnapToPose(new Vector3(7.5f, 1.2f, -54.0f), 36.5f, 18.0f, 29.0f);
                    break;
            }
        }

        private static void PrewarmRainParticles(WeatherAtmosphereController weather)
        {
            if (weather == null) return;
            ParticleSystem[] systems = weather.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i] != null && systems[i].gameObject.activeInHierarchy && systems[i].name.IndexOf("Rain", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    systems[i].Simulate(2.4f, true, true);
                    systems[i].Play(true);
                }
            }
        }

        private static void ResolveBestBedsideMoment(CareHomeRuntimeService runtime, WardDioramaAssembler assembler)
        {
            runtime.SetMode(DataSourceMode.Offline);
            runtime.SwitchArm(ArmId.DirectionA_Full);
            runtime.Pause();

            HashSet<string> suites = new HashSet<string>(
                assembler.CurrentManifest.rooms.Where(r => r.room_type == "resident_single").Select(r => r.room_id));

            // Search Day 03 Morning window (07:30..10:15 -> tick 3330..3495) so Morning lighting preset matches displayed clock!
            var candidates =
                from frame in runtime.GetHistorySlice(3330, 165)
                let minOfDay = frame.tick % 1440
                where minOfDay >= 450 && minOfDay <= 615
                from resident in frame.agents
                where resident.role == Role.resident && suites.Contains(resident.room_id)
                let bedside = frame.agents.Any(a => a.role != Role.resident && a.pose == Pose.bedside_care && a.room_id == resident.room_id)
                orderby bedside descending, resident.pose == Pose.lying descending
                select new { frame.tick, resident };

            var best = candidates.FirstOrDefault();
            if (best != null)
            {
                _bedsideTick = best.tick;
                _bedsideResidentId = best.resident.agent_id;
                _bedsideRoomId = best.resident.room_id;
                return;
            }

            _bedsideTick = MorningTickFallback;
        }

        private static CaptureSuiteManifest BuildInitialSuiteAudit(
            int width,
            int height,
            WardDioramaAssembler assembler,
            InfiniteWhiteCityRenderer city)
        {
            int totalRenderers = 0;
            int pinkOrNull = 0;
            Renderer[] allRenderers = UnityEngine.Object.FindObjectsOfType<Renderer>(true);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                if (allRenderers[i] == null) continue;
                totalRenderers++;
                Material[] mats = allRenderers[i].sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null || mats[m].shader == null || mats[m].shader.name == "Hidden/InternalErrorShader" || !mats[m].shader.isSupported)
                    {
                        pinkOrNull++;
                        Debug.LogError($"[QingHeV35Capture] Pink/unsupported material on {allRenderers[i].gameObject.name} slot {m}");
                    }
                }
            }

            WardAssetLibrary lib = assembler.GetComponent<WardAssetLibrary>() ?? UnityEngine.Object.FindObjectOfType<WardAssetLibrary>();
            Shader[] customShaders = lib != null
                ? new[]
                {
                    lib.StylizedGouacheLitShader,
                    lib.StylizedFoliageShader,
                    lib.InfiniteWhiteCityFogShader,
                    lib.GlassConservatoryShader,
                    lib.DreamRibbonShader,
                    lib.StylizedCanalWaterShader,
                    lib.CycloramaShader,
                    lib.ContactShadowShader,
                    lib.PostFxShader
                }
                : Array.Empty<Shader>();
            int supportedCount = customShaders.Count(s => s != null && s.isSupported);

            return new CaptureSuiteManifest
            {
                timestamp_utc = DateTime.UtcNow.ToString("O"),
                graphics_device_type = SystemInfo.graphicsDeviceType.ToString(),
                graphics_device_name = SystemInfo.graphicsDeviceName,
                resolution_width = width,
                resolution_height = height,
                total_renderers = totalRenderers,
                pink_or_null_materials = pinkOrNull,
                supported_custom_shaders = supportedCount,
                city_instances = city.TotalInstanceCount,
                city_draw_calls = city.ActiveDrawCallCount,
                city_colliders = city.GetComponentsInChildren<Collider>(true).Length,
                city_coverage_m = city.MaxCoverageRadiusMeters
            };
        }

        private static void FlushInstancedRenderersBeforeManualRender(
            InfiniteWhiteCityRenderer city,
            MetropolisEmpathySpectacleController spectacle)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            if (city != null)
            {
                FieldInfo subField = typeof(InfiniteWhiteCityRenderer).GetField("submittedFrame", flags);
                subField?.SetValue(city, -1);
                MethodInfo submit = typeof(InfiniteWhiteCityRenderer).GetMethod("SubmitForCurrentFrame", flags);
                submit?.Invoke(city, null);
            }

            if (spectacle != null)
            {
                Type specType = spectacle.GetType();
                MethodInfo submit = specType.GetMethod("SubmitForCurrentFrame", flags)
                    ?? specType.GetMethod("SubmitTrafficAndFilaments", flags)
                    ?? specType.GetMethod("SubmitInstancedBatches", flags)
                    ?? specType.GetMethod("LateUpdate", flags);
                submit?.Invoke(spectacle, null);
            }
        }

        private static int CompositeAndSaveFrame(
            Camera cam,
            DioramaCameraController camCtrl,
            InfiniteWhiteCityRenderer city,
            MetropolisEmpathySpectacleController spectacle,
            UIDocument uiDoc,
            RenderTexture uiRt,
            string pngPath,
            int width,
            int height,
            bool hideUi)
        {
            RenderTexture postRt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D worldTex = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
            Texture2D uiTex = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
            Texture2D outTex = new Texture2D(width, height, TextureFormat.RGB24, false, false);

            RenderTexture prevActive = RenderTexture.active;
            try
            {
                if (!Mathf.Approximately(cam.aspect, (float)width / height))
                {
                    cam.aspect = (float)width / height;
                }

                // Queue all GPU-instanced WhiteCity buildings, 2400+ fluffy trees, bridges, cars & memory ribbons for cam.Render()
                FlushInstancedRenderersBeforeManualRender(city, spectacle);

                cam.targetTexture = _worldRt;
                cam.Render();

                // Camera.Render triggers DioramaCameraController.OnRenderImage (ACES + Bloom + Tilt-Shift DOF).
                // Encode linear HDR buffer once into sRGB postRt for accurate PNG readback.
                bool oldSrgb = GL.sRGBWrite;
                try
                {
                    GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
                    Graphics.Blit(_worldRt, postRt);
                }
                finally
                {
                    GL.sRGBWrite = oldSrgb;
                }

                if (!hideUi)
                {
                    RenderUiDocumentToTargetTexture(uiDoc, uiRt);
                }

                RenderTexture.active = postRt;
                worldTex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                worldTex.Apply(false, false);

                if (hideUi)
                {
                    Color32[] cleanPx = worldTex.GetPixels32();
                    outTex.SetPixels32(cleanPx);
                    outTex.Apply(false, false);
                    File.WriteAllBytes(pngPath, outTex.EncodeToPNG());
                    Debug.Log($"[QingHeV35Capture] Saved {width}x{height} Clean Exhibition shot (0 UI px, TiltShift={camCtrl.EffectiveTiltShiftWeight:F2}): {pngPath}");
                    return 0;
                }

                RenderTexture.active = uiRt;
                uiTex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                uiTex.Apply(false, false);

                Color32[] bgPx = worldTex.GetPixels32();
                Color32[] uiPx = uiTex.GetPixels32();
                Color32[] comp = new Color32[bgPx.Length];

                int nonZeroUiPixels = 0;
                float[] srgbToLin = new float[256];
                for (int i = 0; i < 256; i++)
                {
                    srgbToLin[i] = Mathf.GammaToLinearSpace(i / 255f);
                }

                for (int i = 0; i < bgPx.Length; i++)
                {
                    byte ua = uiPx[i].a;
                    if (ua == 0)
                    {
                        comp[i] = new Color32(bgPx[i].r, bgPx[i].g, bgPx[i].b, 255);
                        continue;
                    }

                    nonZeroUiPixels++;
                    if (ua == 255)
                    {
                        comp[i] = new Color32(uiPx[i].r, uiPx[i].g, uiPx[i].b, 255);
                        continue;
                    }

                    float invA = 1f - (ua / 255f);
                    float rLin = srgbToLin[uiPx[i].r] + srgbToLin[bgPx[i].r] * invA;
                    float gLin = srgbToLin[uiPx[i].g] + srgbToLin[bgPx[i].g] * invA;
                    float bLin = srgbToLin[uiPx[i].b] + srgbToLin[bgPx[i].b] * invA;

                    comp[i] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.LinearToGammaSpace(rLin) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.LinearToGammaSpace(gLin) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.LinearToGammaSpace(bLin) * 255f), 0, 255),
                        255);
                }

                if (nonZeroUiPixels == 0)
                {
                    throw new InvalidOperationException("Expected live Swiss x Washi UI Toolkit HUD pixels, but targetTexture was empty.");
                }

                outTex.SetPixels32(comp);
                outTex.Apply(false, false);
                File.WriteAllBytes(pngPath, outTex.EncodeToPNG());
                Debug.Log($"[QingHeV35Capture] Saved {width}x{height} UI PlayMode shot ({nonZeroUiPixels} UI px, TiltShift={camCtrl.EffectiveTiltShiftWeight:F2}): {pngPath}");
                return nonZeroUiPixels;
            }
            finally
            {
                if (cam != null)
                {
                    cam.targetTexture = _origCamRt;
                }
                RenderTexture.active = prevActive;
                postRt.Release();
                UnityEngine.Object.DestroyImmediate(postRt);
                UnityEngine.Object.DestroyImmediate(worldTex);
                UnityEngine.Object.DestroyImmediate(uiTex);
                UnityEngine.Object.DestroyImmediate(outTex);
            }
        }

        private static void ApplyPanelSettingsImmediate(PanelSettings panelSettings)
        {
            if (panelSettings == null) return;
            MethodInfo applyPs = panelSettings.GetType().GetMethod(
                "ApplyPanelSettings",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            applyPs?.Invoke(panelSettings, null);
        }

        private static void RenderUiDocumentToTargetTexture(UIDocument uiDoc, RenderTexture uiRt)
        {
            if (uiDoc == null || uiDoc.rootVisualElement == null || uiDoc.rootVisualElement.panel == null || uiRt == null)
            {
                return;
            }

            ApplyPanelSettingsImmediate(uiDoc.panelSettings);

            IPanel panel = uiDoc.rootVisualElement.panel;
            Type panelType = panel.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            MethodInfo updateForRepaint = panelType.GetMethod("UpdateForRepaint", flags, null, Type.EmptyTypes, null);
            updateForRepaint?.Invoke(panel, null);

            RenderTexture prevActive = RenderTexture.active;
            RenderTexture.active = uiRt;
            GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));

            MethodInfo renderZero = panelType.GetMethod("Render", flags, null, Type.EmptyTypes, null);
            if (renderZero != null)
            {
                renderZero.Invoke(panel, null);
            }
            else
            {
                MethodInfo repaintEvent = panelType.GetMethod("Repaint", flags, null, new[] { typeof(Event) }, null);
                repaintEvent?.Invoke(panel, new object[] { new Event { type = UnityEngine.EventType.Repaint } });
            }

            RenderTexture.active = prevActive;
        }

        private static void SetCaptureGizmos(bool restore)
        {
            Type type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            PropertyInfo toggle = type?.GetProperty("showGizmos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (toggle?.CanWrite != true || toggle.PropertyType != typeof(bool))
            {
                return;
            }

            if (restore)
            {
                foreach (KeyValuePair<EditorWindow, bool> pair in SavedGizmos)
                {
                    if (pair.Key) toggle.SetValue(pair.Key, pair.Value);
                }
                SavedGizmos.Clear();
                return;
            }

            foreach (EditorWindow view in Resources.FindObjectsOfTypeAll(type))
            {
                SavedGizmos[view] = (bool)toggle.GetValue(view);
                toggle.SetValue(view, false);
            }
        }

        private static void FinishCapture(int exitCode)
        {
            bool shouldExit = SessionState.GetBool(ExitOnDoneKey, false);
            SessionState.SetBool(ActiveKey, false);
            SetPlayerLoopHook(false);
            _step = -1;
            _waitFrames = 0;

            SetCaptureGizmos(true);

            UIDocument uiDoc = UnityEngine.Object.FindObjectOfType<UIDocument>();
            if (_uiRt != null && uiDoc != null && uiDoc.panelSettings != null)
            {
                uiDoc.panelSettings.targetTexture = _origUiRt;
                uiDoc.panelSettings.clearColor = _origUiClearColor;
                uiDoc.panelSettings.clearDepthStencil = _origUiClearDepth;
                uiDoc.panelSettings.colorClearValue = _origUiClearVal;
            }

            Camera cam = Camera.main;
            if (_worldRt != null && cam != null)
            {
                cam.targetTexture = _origCamRt;
                cam.ResetAspect();
            }

            if (_worldRt != null)
            {
                _worldRt.Release();
                UnityEngine.Object.DestroyImmediate(_worldRt);
                _worldRt = null;
            }

            if (_uiRt != null)
            {
                _uiRt.Release();
                UnityEngine.Object.DestroyImmediate(_uiRt);
                _uiRt = null;
            }

            if (shouldExit)
            {
                SessionState.SetInt(PendingExitCodeKey, exitCode);
                SessionState.SetBool(PendingExitKey, true);
            }
            EditorApplication.isPlaying = false;
            if (shouldExit)
            {
                EditorApplication.delayCall += () =>
                {
                    if (SessionState.GetBool(PendingExitKey, false))
                    {
                        SessionState.SetBool(PendingExitKey, false);
                        EditorApplication.Exit(exitCode);
                    }
                };
            }
        }
    }
}
