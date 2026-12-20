using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EventType = UnityEngine.EventType;
using Pose = QingHeCareHome.Core.Pose;
using System.Reflection;
using QingHeCareHome.Bridge;
using QingHeCareHome.Core;
using QingHeCareHome.UI;
using QingHeCareHome.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace QingHeCareHome.Editor
{
    /// <summary>
    /// One-click Editor utility for rebuilding Assets/QingHeCareHome/Scenes/QingHeCareHome.unity,
    /// binding the four architectural floor FBXs, plinth/roof/elevator prefabs, furniture,
    /// character FBXs + embedded Generic AnimationClips, Built-in RP LookDev shaders, and
    /// Swiss-Paper UI Toolkit assets, plus capturing V3/V4 HD 16:9 verification shots.
    /// </summary>
    [InitializeOnLoad]
    public static class QingHeSceneBuilder
    {
        private const string ScenePath = "Assets/QingHeCareHome/Scenes/QingHeCareHome.unity";
        private const string MainHudUxmlPath = "Assets/QingHeCareHome/UI/MainHudRoot.uxml";
        private const string ThemeTssPath = "Assets/QingHeCareHome/UI/QingHeTheme.tss";
        private const string PanelSettingsPath = "Assets/QingHeCareHome/UI/QingHePanelSettings.asset";
        private const string FontPath = "Assets/Game/Resources/Fonts/SourceHanSansSC-Regular.otf";

        private const string PostFxShaderPath = "Assets/QingHeCareHome/Art/Shaders/QingHeDioramaPostFX.shader";
        private const string CycloramaShaderPath = "Assets/QingHeCareHome/Art/Shaders/QingHeStudioCyclorama.shader";
        private const string ContactShadowShaderPath = "Assets/QingHeCareHome/Art/Shaders/QingHeContactShadow.shader";
        private const string CanalWaterShaderPath = "Assets/QingHeCareHome/Art/Shaders/QingHeStylizedCanalWater.shader";

        private const string MaterialsDir = "Assets/QingHeCareHome/Art/Materials";
        private const string ArchitectureDir = "Assets/QingHeCareHome/Art/Architecture";

        private const string BatchCaptureActiveKey = "QingHe_BatchCaptureActive";
        private const string BatchCaptureOutDirKey = "QingHe_BatchCaptureOutDir";
        private const string BatchCaptureExitKey = "QingHe_BatchCaptureExitOnDone";
        private const string BatchCaptureStartTimeKey = "QingHe_BatchCaptureStartTime";

        private static int _captureStep = -1;
        private static int _captureWaitFrames;
        private static RenderTexture _captureWorldRt;
        private static RenderTexture _captureUiRt;
        private static RenderTexture _origCamTargetRt;
        private static RenderTexture _origUiTargetRt;
        private static bool _origUiClearColor;
        private static bool _origUiClearDepthStencil;
        private static Color _origUiClearValue;
        private static int _bedsideTick;
        private static string _bedsideResident;
        private static readonly Dictionary<EditorWindow, bool> CaptureGizmos = new Dictionary<EditorWindow, bool>();

        static QingHeSceneBuilder()
        {
            EditorApplication.delayCall += BindPlayModeStartScene;
            EditorApplication.delayCall += ConsumePerfHotApplyFlag;
            EditorApplication.update += PollAutoRebuildFlag;
            EditorApplication.update += PollLiveViewTuneFlag;
            EditorApplication.update += TickPlayModeBatchCapture;
        }

        private static void ConsumePerfHotApplyFlag()
        {
            string hotFlag = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "QingHePerfHotApply");
            if (!File.Exists(hotFlag))
            {
                return;
            }

            try
            {
                File.Delete(hotFlag);
                Type logEntries = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.LogEntries");
                logEntries?.GetMethod("Clear", BindingFlags.Static | BindingFlags.Public)?.Invoke(null, null);
                TuneEditorWindowsAndEnterExhibitionPlay();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[QingHeSceneBuilder] PerfHotApply skipped: " + ex.Message);
            }
        }

        private static int _liveVerifyFrames;

        private static void PollLiveViewTuneFlag()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            string flag = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "QingHeLiveViewTune");
            if (File.Exists(flag))
            {
                try
                {
                    File.Delete(flag);
                    TuneEditorWindowsAndEnterExhibitionPlay();
                }
                catch (Exception ex)
                {
                    Debug.LogError("[QingHeSceneBuilder] LiveViewTune failed: " + ex);
                }
                return;
            }

            if (SessionState.GetBool("QingHe_PendingEnterPlay", false))
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    SessionState.SetBool("QingHe_PendingEnterPlay", false);
                    SessionState.SetBool("QingHe_PendingLiveVerify", true);
                    _liveVerifyFrames = 0;
                    PlayerSettings.runInBackground = true;
                    Application.runInBackground = true;
                    EditorApplication.isPlaying = true;
                }
                else if (EditorApplication.isPlaying)
                {
                    SessionState.SetBool("QingHe_PendingEnterPlay", false);
                    SessionState.SetBool("QingHe_PendingLiveVerify", true);
                    _liveVerifyFrames = 0;
                }
                return;
            }

            if (SessionState.GetBool("QingHe_PendingLiveVerify", false) && EditorApplication.isPlaying)
            {
                Application.runInBackground = true;
                WardDioramaAssembler wa = UnityEngine.Object.FindObjectOfType<WardDioramaAssembler>();
                DioramaCameraController cc = UnityEngine.Object.FindObjectOfType<DioramaCameraController>();
                DioramaLightingController lc = UnityEngine.Object.FindObjectOfType<DioramaLightingController>();
                CareHomeRuntimeService rt = UnityEngine.Object.FindObjectOfType<CareHomeRuntimeService>();
                InfiniteWhiteCityRenderer wc = UnityEngine.Object.FindObjectOfType<InfiniteWhiteCityRenderer>();
                EditorApplication.QueuePlayerLoopUpdate();
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
                if (wa == null || cc == null || lc == null || rt == null || wa.Agents == null || wa.Agents.Count == 0)
                {
                    return;
                }

                _liveVerifyFrames++;
                if (_liveVerifyFrames == 3)
                {
                    rt.SwitchArm(ArmId.DirectionA_Full);
                    rt.Seek(3945);
                    rt.Play();
                    wa.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                    lc.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
                    cc.SnapToTelephotoPose(new Vector3(1.5f, 3.5f, 6.0f), 67.5f, 142.0f, 23.8f, 28.5f);
                }
                if (_liveVerifyFrames < 18)
                {
                    return;
                }

                SessionState.SetBool("QingHe_PendingLiveVerify", false);
                try
                {
                    Camera cam = cc.ControlledCamera;
                    string verifyPath = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "QingHeLiveEditorVerify.png");
                    RenderTexture hdrRt = RenderTexture.GetTemporary(1920, 1080, 24, RenderTextureFormat.DefaultHDR);
                    RenderTexture srgbRt = RenderTexture.GetTemporary(1920, 1080, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    RenderTexture prevCamRt = cam.targetTexture;
                    RenderTexture prevActive = RenderTexture.active;
                    try
                    {
                        wc?.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                        cam.targetTexture = hdrRt;
                        cam.Render();
                        cam.targetTexture = prevCamRt;
                        cc.ApplyPostFxBlit(hdrRt, srgbRt);
                        RenderTexture.active = srgbRt;
                        Texture2D tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false, false);
                        tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                        tex.Apply(false, false);
                        File.WriteAllBytes(verifyPath, tex.EncodeToPNG());
                        UnityEngine.Object.DestroyImmediate(tex);
                    }
                    finally
                    {
                        cam.targetTexture = prevCamRt;
                        RenderTexture.active = prevActive;
                        RenderTexture.ReleaseTemporary(hdrRt);
                        RenderTexture.ReleaseTemporary(srgbRt);
                    }
                    UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
                    float approxFps = 1.0f / Mathf.Max(0.0005f, Time.unscaledDeltaTime);
                    Debug.Log($"[QingHeSceneBuilder] VERIFIED_IN_PLAY_MODE: isPlaying={EditorApplication.isPlaying}, fps={approxFps:F1}, drawCalls={UnityStats.drawCalls}, batches={UnityStats.batches}, shadowCasters={UnityStats.shadowCasters}, tris={UnityStats.triangles}, agents={wa.Agents.Count} -> {verifyPath}");
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[QingHeSceneBuilder] Live verify render error: " + ex.Message);
                }
            }
        }

        [MenuItem("QingHe Care Home/Tune Editor Views (3D + 16:9 + Golden Dusk Play)")]
        public static void TuneEditorWindowsAndEnterExhibitionPlay()
        {
            // 1. Switch all SceneView windows out of 2D flat mode into 3D aerial diorama view
            foreach (SceneView sv in SceneView.sceneViews)
            {
                if (sv == null) continue;
                sv.in2DMode = false;
                sv.orthographic = false;
                sv.LookAtDirect(new Vector3(1.5f, 3.5f, 6.0f), Quaternion.Euler(25.0f, 142.0f, 0f), 115.0f);
                sv.Repaint();
            }

            // 2. Ensure Main Camera even in Edit Mode is positioned at the V3.6 Hero 3/4 aerial angle (never 0 deg flat horizon)
            Camera mainCam = Camera.main ?? UnityEngine.Object.FindObjectOfType<Camera>();
            if (mainCam != null && !EditorApplication.isPlaying)
            {
                Quaternion heroRot = Quaternion.Euler(23.8f, 142.0f, 0f);
                float halfFovRad = 28.5f * 0.5f * Mathf.Deg2Rad;
                float teleDist = 67.5f / Mathf.Tan(halfFovRad);
                mainCam.orthographic = false;
                mainCam.fieldOfView = 28.5f;
                mainCam.nearClipPlane = 1.5f;
                mainCam.farClipPlane = 3200f;
                mainCam.transform.SetPositionAndRotation(new Vector3(1.5f, 3.5f, 6.0f) + heroRot * new Vector3(0f, 0f, -teleDist), heroRot);
                EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            }

            // 3. Configure GameView: 16:9 aspect, Gizmos OFF, clean fit scale
            Type gvType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView");
            if (gvType != null)
            {
                UnityEngine.Object[] gvs = Resources.FindObjectsOfTypeAll(gvType);
                PropertyInfo gizmoProp = gvType.GetProperty("drawGizmos", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                PropertyInfo sizeProp = gvType.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo snapZoom = gvType.GetMethod("SnapZoom", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                FieldInfo minScaleField = gvType.GetField("m_defaultScale", BindingFlags.Instance | BindingFlags.NonPublic);

                // Resolve 16:9 index in GameViewSizes (typically index 2 in Standalone: Free=0, 16:10=1, 16:9=2)
                int aspect16x9Index = Resolve16x9GameViewSizeIndex();
                foreach (UnityEngine.Object obj in gvs)
                {
                    EditorWindow gv = obj as EditorWindow;
                    if (gv == null) continue;
                    gizmoProp?.SetValue(gv, false);
                    // Maximize GameView during Play Mode so Unity renders ONLY 1 camera (GameView) instead of rendering
                    // both SceneView + GameView simultaneously (eliminates 50% Editor dual-camera overhead & fills screen!)
                    gv.maximized = true;
                    if (aspect16x9Index >= 0 && sizeProp != null)
                    {
                        try { sizeProp.SetValue(gv, aspect16x9Index); } catch { /* ignore */ }
                    }
                    if (snapZoom != null && minScaleField != null)
                    {
                        try
                        {
                            float defScale = (float)minScaleField.GetValue(gv);
                            if (defScale > 0.05f) snapZoom.Invoke(gv, new object[] { defScale });
                        }
                        catch { /* ignore */ }
                    }
                    gv.Repaint();
                }
            }

            // 4. Enter live Play Mode cleanly on next idle EditorApplication.update tick after SaveScene refresh completes!
            QualitySettings.pixelLightCount = 4;
            QualitySettings.shadowCascades = 2;
            QualitySettings.shadowResolution = ShadowResolution.High;
            QualitySettings.shadowDistance = 340f;
            PlayerSettings.runInBackground = true;
            Application.runInBackground = true;
            SessionState.SetBool("QingHe_PendingEnterPlay", true);
            Debug.Log("[QingHeSceneBuilder] LiveViewTune applied: SceneView=3D, GameView=16:9 Maximized Gizmos=OFF, pixelLightCount=4, shadowCascades=2, queued Play Mode!");
        }

        private static int Resolve16x9GameViewSizeIndex()
        {
            try
            {
                Type sizesType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameViewSizes");
                Type singleType = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
                object instance = singleType.GetProperty("instance")?.GetValue(null);
                object group = sizesType.GetMethod("GetGroup")?.Invoke(instance, new object[] { BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget) });
                if (group == null) return 2;
                int total = (int)(group.GetType().GetMethod("GetTotalCount")?.Invoke(group, null) ?? 0);
                MethodInfo getSize = group.GetType().GetMethod("GetGameViewSize");
                for (int i = 0; i < total; i++)
                {
                    object gvs = getSize?.Invoke(group, new object[] { i });
                    string text = gvs?.GetType().GetProperty("baseText")?.GetValue(gvs) as string;
                    if (!string.IsNullOrEmpty(text) && (text.Contains("16:9") || text.Contains("1920x1080") || text.Contains("Full HD")))
                    {
                        return i;
                    }
                }
            }
            catch
            {
                // Fallback
            }
            return 2;
        }

        private static void PollAutoRebuildFlag()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            string autoRebuildFlag = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "QingHeAutoRebuild");
            if (!File.Exists(autoRebuildFlag))
            {
                return;
            }

            try
            {
                File.Delete(autoRebuildFlag);
                OpenAndRebuildMainScene();
            }
            catch (Exception ex)
            {
                Debug.LogError("[QingHeSceneBuilder] AutoRebuild failed: " + ex);
            }
        }

        private static void BindPlayModeStartScene()
        {
            SceneAsset mainScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            if (mainScene == null)
            {
                return;
            }

            EditorSceneManager.playModeStartScene = mainScene;
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };

            if (!Application.isBatchMode && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Scene active = SceneManager.GetActiveScene();
                if (active.path != ScenePath && !active.isDirty)
                {
                    EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                }

                string autoPlayFlag = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "QingHeAutoPlay");
                if (File.Exists(autoPlayFlag))
                {
                    File.Delete(autoPlayFlag);
                    EditorApplication.delayCall += () =>
                    {
                        if (!EditorApplication.isPlaying)
                        {
                            EditorApplication.isPlaying = true;
                        }
                    };
                }
            }
        }

        /// <summary>
        /// Real Live Play Mode 1920x1080 HD 16:9 Capture Runner (Gizmos OFF).
        /// Opens QingHeCareHome.unity, enters real Unity Play Mode, composites live DX11 Camera +
        /// HDR ACES/Bloom PostFX with live 1920x1080 UI Toolkit PanelSettings.targetTexture
        /// (linear-space sRGB-safe Porter-Duff composite), and captures all 13 Gate 2 shots.
        /// </summary>
        [MenuItem("QingHe Care Home/Capture V2.2 PlayMode Shots (14x16:9)")]
        public static void CapturePlayModeShotsBatch() => CaptureV3V4PlayModeShotsBatch();

        [MenuItem("QingHe Care Home/Capture V3 & V4 PlayMode Shots (13x16:9)")]
        public static void CaptureV3V4PlayModeShotsBatch()
        {
            string outDir = Environment.GetEnvironmentVariable("QINGHE_CAPTURE_OUT_DIR");
            if (string.IsNullOrEmpty(outDir))
            {
                outDir = @"C:\Users\Vance\orca\workspaces\养老院研究\porbeagle\outputs\v3_v4_unity_captures";
            }
            Directory.CreateDirectory(outDir);

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            SessionState.SetBool(BatchCaptureActiveKey, true);
            SessionState.SetString(BatchCaptureOutDirKey, outDir);
            SessionState.SetBool(BatchCaptureExitKey, Application.isBatchMode);
            SessionState.SetFloat(BatchCaptureStartTimeKey, (float)EditorApplication.timeSinceStartup);
            _captureStep = -1;
            _captureWaitFrames = 0;

            Debug.Log("[QingHeCapture] Starting real Play Mode V3/V4 13-shot HD 16:9 capture -> " + outDir);
            EditorApplication.isPlaying = true;
        }

        private static void TickPlayModeBatchCapture()
        {
            if (!SessionState.GetBool(BatchCaptureActiveKey, false))
            {
                return;
            }

            float startedAt = SessionState.GetFloat(BatchCaptureStartTimeKey, 0f);
            if (startedAt > 0f && (float)EditorApplication.timeSinceStartup - startedAt > 900f)
            {
                Debug.LogError("[QingHeCapture] Timed out waiting for Play Mode capture sequence.");
                FinishPlayModeBatchCapture(1);
                return;
            }

            if (!EditorApplication.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            CareHomeRuntimeService runtime = UnityEngine.Object.FindObjectOfType<CareHomeRuntimeService>();
            WardDioramaAssembler assembler = UnityEngine.Object.FindObjectOfType<WardDioramaAssembler>();
            DioramaCameraController camCtrl = UnityEngine.Object.FindObjectOfType<DioramaCameraController>();
            DioramaLightingController lightingCtrl = UnityEngine.Object.FindObjectOfType<DioramaLightingController>();
            QingHeHudManager hud = UnityEngine.Object.FindObjectOfType<QingHeHudManager>();
            UIDocument uiDoc = UnityEngine.Object.FindObjectOfType<UIDocument>();

            if (runtime == null || assembler == null || camCtrl == null || lightingCtrl == null || hud == null || uiDoc == null)
            {
                return;
            }

            if (assembler.Agents == null || assembler.Agents.Count == 0 || uiDoc.rootVisualElement == null || uiDoc.panelSettings == null)
            {
                return;
            }

            if (Time.frameCount == _lastCaptureFrame) return;
            _lastCaptureFrame = Time.frameCount;
            if (Time.realtimeSinceStartup < _settleUntil) return;
            if (_captureWaitFrames > 0)
            {
                _captureWaitFrames--;
                return;
            }

            string outDir = SessionState.GetString(BatchCaptureOutDirKey, Path.Combine(Directory.GetCurrentDirectory(), "VerificationShots"));
            Directory.CreateDirectory(outDir);

            try
            {
                if (_captureStep < 0)
                {
                    if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D11)
                        throw new InvalidOperationException("Gate 2 capture requires a Direct3D 11 graphics device.");
                    SetCaptureGizmos(false);
                    // Bind 1920x1080 24-bit Depth+Stencil offscreen targetTexture onto live UIDocument PanelSettings
                    // (24-bit depth+stencil is REQUIRED by UI Toolkit UIRenderDevice for child z-order & ScrollView clipping!)
                    _origUiTargetRt = uiDoc.panelSettings.targetTexture;
                    _origUiClearColor = uiDoc.panelSettings.clearColor;
                    _origUiClearDepthStencil = uiDoc.panelSettings.clearDepthStencil;
                    _origUiClearValue = uiDoc.panelSettings.colorClearValue;

                    _captureUiRt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    _captureUiRt.filterMode = FilterMode.Bilinear;
                    _captureUiRt.Create();

                    uiDoc.panelSettings.targetTexture = _captureUiRt;
                    uiDoc.panelSettings.clearColor = true;
                    uiDoc.panelSettings.clearDepthStencil = true;
                    uiDoc.panelSettings.colorClearValue = new Color(0f, 0f, 0f, 0f);
                    ApplyPanelSettingsImmediate(uiDoc.panelSettings);

                    // Bind persistent 1920x1080 HDR targetTexture onto Camera so cam.pixelWidth/Height == 1920x1080
                    // during QingHeHudManager.LateUpdate() -> exact WorldOverlayProjector screen projection!
                    Camera cam = camCtrl.ControlledCamera != null ? camCtrl.ControlledCamera : camCtrl.GetComponent<Camera>();
                    if (cam != null)
                    {
                        _origCamTargetRt = cam.targetTexture;
                        RenderTextureFormat hdrFmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.DefaultHDR)
                            ? RenderTextureFormat.DefaultHDR
                            : RenderTextureFormat.ARGB32;
                        _captureWorldRt = new RenderTexture(1920, 1080, 24, hdrFmt);
                        _captureWorldRt.Create();
                        cam.targetTexture = _captureWorldRt;
                        cam.aspect = 1920f / 1080f;
                    }

                    runtime.SetMode(DataSourceMode.Offline);
                    runtime.SwitchArm(ArmId.DirectionA_Full);
                    runtime.SetSpeed(1.0f);
                    runtime.Pause();
                    runtime.Seek(3420); // Day 3 09:00 active morning

                    // Start with a wide, full-building dusk view.
                    hud.CloseCharacterDrawer();
                    hud.SetBottomBarExpanded(false);
                    assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                    lightingCtrl.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
                    camCtrl.ApplyPreset(DioramaCameraPreset.OverviewPanorama, true);
                    camCtrl.SetZoomNormalized(Mathf.InverseLerp(camCtrl.MaxOrthoSize, camCtrl.MinOrthoSize, camCtrl.CurrentOrthoSize * 1.18f), true);

                    _captureStep = 0;
                    _captureWaitFrames = 24;
                    _settleUntil = Time.realtimeSinceStartup + 1.5f;
                    return;
                }

                Camera activeCam = camCtrl.ControlledCamera != null ? camCtrl.ControlledCamera : camCtrl.GetComponent<Camera>();

                var timeline = uiDoc.rootVisualElement.Q<TimelineScrubberElement>();
                if (_captureStep == 6 && !hud.IsTimelineScrubbing)
                {
                    int anchor = runtime.TimelineAnchors.OrderByDescending(a => a.category == "WarmCommunication" ||
                        a.category == "RtcDeescalation").ThenBy(a => Mathf.Abs(a.tick - 840)).First().tick;
                    SendScrub(timeline, EventType.MouseDown, timeline.MaxTick);
                    SendScrub(timeline, EventType.MouseDrag, anchor);
                    if (!hud.IsTimelineScrubbing || runtime.CurrentFrame.tick != anchor)
                        throw new InvalidOperationException("Timeline pointer drag did not reach the requested anchor.");
                    _captureWaitFrames = 12;
                    return;
                }
                if ((_captureStep == 8 || _captureStep == 9) && activeCam.orthographic)
                    throw new InvalidOperationException("Roleplay camera did not switch to perspective.");
                if (_captureStep == 11 && !hud.IsPhotoMode) throw new InvalidOperationException("Photo HUD still visible.");
                CompositeAndSavePlayModeFrame(activeCam, uiDoc, _captureUiRt, Path.Combine(outDir, ShotNames[_captureStep]), hud.IsPhotoMode);
                if (_captureStep == 6) SendScrub(timeline, EventType.MouseUp, timeline.CurrentTick);
                if (++_captureStep == ShotNames.Length)
                {
                    FinishPlayModeBatchCapture(0);
                    return;
                }
                var role = UnityEngine.Object.FindObjectOfType<RoleplayController>();
                var dream = UnityEngine.Object.FindObjectOfType<DreamscapeTheaterController>();
                var cinema = UnityEngine.Object.FindObjectOfType<CinemaDirectorController>();
                var weather = UnityEngine.Object.FindObjectOfType<WeatherAtmosphereController>();
                switch (_captureStep)
                {
                    case 1:
                        lightingCtrl.SetLightingPreset(DioramaLightingPreset.WarmNight);
                        camCtrl.ApplyPreset(DioramaCameraPreset.NightGlow, true);
                        camCtrl.SetZoomNormalized(Mathf.InverseLerp(camCtrl.MaxOrthoSize, camCtrl.MinOrthoSize, camCtrl.CurrentOrthoSize * 1.18f), true);
                        break;
                    case 2:
                    case 3:
                        int floor = _captureStep - 1;
                        assembler.SetViewMode(FloorViewMode.SoloFloor, floor, true);
                        lightingCtrl.SetLightingPreset(DioramaLightingPreset.BrightDay);
                        camCtrl.SnapToPose(assembler.RoomLayouts[$"F{floor + 1}_activity_room"].Bounds.CenterOnFloor(assembler.GetFloorYOffset(floor)), 15f, -16f, 37f);
                        break;
                    case 4:
                        SetupBedsideCareCloseUp(runtime, assembler, camCtrl, lightingCtrl, hud);
                        runtime.Pause();
                        break;
                    case 5:
                        assembler.SetViewMode(FloorViewMode.SoloFloor, 0, true);
                        camCtrl.SnapToPose(Vector3.up, 12f, -16f, 48f);
                        break;
                    case 6:
                        assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                        camCtrl.ApplyPreset(DioramaCameraPreset.OverviewPanorama, true);
                        lightingCtrl.ClearTimeOverride();
                        hud.SetBottomBarExpanded(false);
                        break;
                    case 7:
                        runtime.Pause();
                        hud.SetBottomBarExpanded(false);
                        assembler.SetViewMode(FloorViewMode.SoloFloor, 3, true);
                        lightingCtrl.SetLightingPreset(DioramaLightingPreset.BrightDay);
                        camCtrl.SnapToPose(assembler.RoomLayouts["F4_living_room"].Bounds.CenterOnFloor(9.6f), 14f, -24f, 39f);
                        break;
                    case 8:
                        runtime.Seek(_bedsideTick);
                        var resident = runtime.CurrentFrame.agents.First(a => a.agent_id == _bedsideResident);
                        assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                        camCtrl.ApplyPreset(DioramaCameraPreset.OverviewPanorama, true);
                        role.EnterRoleplay(RoleplayRole.Caregiver, resident.room_id);
                        role.FaceBedsideResident(resident.agent_id);
                        var profile = runtime.Metadata.agents_static.FirstOrDefault(a => a.agent_id == resident.agent_id);
                        var topic = profile?.cue_card?.soothing_topics?.FirstOrDefault();
                        if (!role.IsActive) throw new InvalidOperationException("Could not enter caregiver role.");
                        hud.OpenRoleplayDialogueChoice(new RoleplayPromptViewModel { ResidentAgentId = resident.agent_id,
                            ResidentName = resident.name, RoomId = resident.room_id, Mood = (float)resident.mood,
                            Agitation = (float)(resident.agitation ?? 0), WarmTopicAnchor = topic,
                            WarmOptionTextZh = string.IsNullOrEmpty(topic) ? null : $"我们慢慢来，您愿意聊聊{topic}吗？" });
                        break;
                    case 9:
                        role.ExitRoleplay();
                        role.EnterRoleplay(RoleplayRole.ResidentWheelchair);
                        break;
                    case 10:
                        role.ExitRoleplay();
                        assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                        role.CompleteCameraReturn();
                        camCtrl.ApplyPreset(DioramaCameraPreset.OverviewPanorama, true);
                        camCtrl.SnapToPose(Vector3.up * 9f, camCtrl.CurrentOrthoSize * 1.08f,
                            camCtrl.ControlledCamera.transform.eulerAngles.y, 36f);
                        dream.SetDreamscapeActive(true);
                        var node = runtime.GetDreamscapeNodes().First(n => n.agent_name == "张阿姨" && !string.IsNullOrEmpty(n.direction_a_quote_zh));
                        dream.SelectRibbon(node.agent_id);
                        break;
                    case 11:
                        dream.SetDreamscapeActive(false);
                        assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
                        lightingCtrl.SetLightingPreset(DioramaLightingPreset.WarmNight);
                        camCtrl.ApplyPreset(DioramaCameraPreset.NightGlow, true);
                        weather.SetWeather(WeatherPreset.GentleRain);
                        cinema.SetPhotoMode(true);
                        break;
                    case 12:
                        cinema.SetPhotoMode(false);
                        weather.SetWeather(WeatherPreset.Sunny);
                        runtime.Pause();
                        runtime.Seek(3900);
                        // At handoff the HUD displays the complete 480-minute shift average.
                        runtime.Seek(runtime.CurrentFrame.tick - (int)runtime.CurrentFrame.conservation.shift_elapsed_min);
                        var counters = runtime.CurrentFrame.conservation;
                        var shift = counters?.completed_shift_avg;
                        if (shift == null || shift.shift_target_min != 480 || counters.shift_elapsed_min >= 1 ||
                            !(Math.Abs(shift.walk_min + shift.care_min + shift.dedicated_comm_min + shift.idle_min - 480) < 1e-9) ||
                            !(Math.Abs(counters.completed_shift_avg.max_conservation_error_min) < 1e-9) ||
                            !(Math.Abs(counters.conservation_error_min) < 1e-9))
                            throw new InvalidOperationException("Conservation error exceeds tolerance.");
                        hud.SetBottomBarExpanded(true);
                        break;
                }
                _captureWaitFrames = 24;
                _settleUntil = Time.realtimeSinceStartup + 1.5f;
            }
            catch (Exception ex)
            {
                Debug.LogError("[QingHeCapture] Error during Play Mode capture step " + _captureStep + ": " + ex);
                FinishPlayModeBatchCapture(1);
            }
        }

        private static readonly string[] ShotNames = {
            "01_v3_white_city_golden_dusk.png", "02_v3_white_city_2700k_night.png",
            "03_v3_true_elevation_2f_rehab.png", "04_v3_true_elevation_3f_activity.png",
            "05_v3_single_suite_closeup.png", "06_v3_botanical_courtyard_closeup.png",
            "07_v3_papercraft_ui_timeline_scrub.png", "08_v3_4f_conservatory_sky_garden.png",
            "09a_v4_roleplay_caregiver_bedside.png", "09b_v4_roleplay_wheelchair_fence_vista.png",
            "10_v4_qoder_dreamscape_theater.png", "11_v4_gentle_rain_photo_mode.png",
            "12_v3_telemetry_conservation_drawer.png"
        };
        private static float _settleUntil;
        private static int _lastCaptureFrame = -1;

        private static void SendScrub(TimelineScrubberElement timeline, EventType type, int tick)
        {
            var track = timeline[0];
            float x = Mathf.Lerp(12f, track.contentRect.width - 12f,
                Mathf.InverseLerp(timeline.MinTick, timeline.MaxTick, tick));
            var mouse = new Event { type = type, button = 0, mousePosition = track.LocalToWorld(new Vector2(x, 32f)) };
            using (EventBase evt = type == EventType.MouseDown ? PointerDownEvent.GetPooled(mouse) :
                type == EventType.MouseUp ? (EventBase)PointerUpEvent.GetPooled(mouse) : PointerMoveEvent.GetPooled(mouse))
            {
                evt.target = track;
                track.SendEvent(evt);
            }
        }

        private static void SetupBedsideCareCloseUp(CareHomeRuntimeService runtime, WardDioramaAssembler assembler,
            DioramaCameraController camera, DioramaLightingController lighting, QingHeHudManager hud)
        {
            var suites = new HashSet<string>(assembler.CurrentManifest.rooms.Where(r => r.room_type == "resident_single")
                .Select(r => r.room_id));
            var candidates = from frame in runtime.GetHistorySlice(4260, 192)
                             from resident in frame.agents
                             where resident.role == Role.resident && suites.Contains(resident.room_id)
                             let bedside = frame.agents.Any(a => a.role != Role.resident && a.pose == Pose.bedside_care &&
                                 a.room_id == resident.room_id)
                             orderby bedside descending, resident.pose == Pose.lying descending
                             select new { frame.tick, resident };
            var shot = candidates.First();
            _bedsideTick = shot.tick;
            _bedsideResident = shot.resident.agent_id;
            runtime.Seek(shot.tick);
            int floor = shot.resident.floor_index;
            assembler.SetViewMode(FloorViewMode.SoloFloor, floor, true);
            hud.CloseCharacterDrawer();
            hud.SetBottomBarExpanded(false);
            lighting.SetLightingPreset(DioramaLightingPreset.Morning);
            var room = assembler.RoomLayouts[shot.resident.room_id];
            var focus = room.Bounds.CenterOnFloor(assembler.GetFloorCurrentWorldY(floor) + .55f);
            camera.SnapToPose(focus, 3.25f, -18f, 42f);
        }

        // Camera.Render targets a camera-only RT. Also suppress editor gizmos in open Game views.
        private static void SetCaptureGizmos(bool restore)
        {
            var type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            var toggle = type?.GetProperty("showGizmos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (toggle?.CanWrite != true || toggle.PropertyType != typeof(bool)) return;
            if (restore)
            {
                foreach (var pair in CaptureGizmos)
                    if (pair.Key) toggle.SetValue(pair.Key, pair.Value);
                CaptureGizmos.Clear();
                return;
            }
            foreach (EditorWindow view in Resources.FindObjectsOfTypeAll(type))
            {
                CaptureGizmos[view] = (bool)toggle.GetValue(view);
                toggle.SetValue(view, false);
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

            // 1. Trigger UIElementsRuntimeUtility.UpdateRuntimePanels() / panel.UpdateForRepaint()
            MethodInfo updateForRepaint = panelType.GetMethod("UpdateForRepaint", flags, null, Type.EmptyTypes, null);
            updateForRepaint?.Invoke(panel, null);

            // 2. Render live UI Toolkit VisualTree directly into targetTexture (works in -batchmode with no GameView!)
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

        private static void CompositeAndSavePlayModeFrame(
            Camera cam,
            UIDocument uiDoc,
            RenderTexture uiRt,
            string pngPath, bool hideUi)
        {
            const int width = 1920;
            const int height = 1080;

            RenderTexture postRt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D worldTex = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
            Texture2D uiTex = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
            Texture2D outTex = new Texture2D(width, height, TextureFormat.RGB24, false, false);

            RenderTexture prevActive = RenderTexture.active;
            try
            {
                if (!Mathf.Approximately(cam.aspect, (float)width / height)) cam.aspect = (float)width / height;
                cam.targetTexture = _captureWorldRt;
                cam.Render();
                // Camera.Render has applied the HDR image effect. Encode once for sRGB readback.
                bool oldSrgbWrite = GL.sRGBWrite;
                try
                {
                    GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
                    Graphics.Blit(_captureWorldRt, postRt);
                }
                finally { GL.sRGBWrite = oldSrgbWrite; }

                // Explicitly force UI Toolkit offscreen panel layout + repaint into 24-bit depth/stencil uiRt
                if (!hideUi) RenderUiDocumentToTargetTexture(uiDoc, uiRt);

                RenderTexture.active = postRt;
                worldTex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                worldTex.Apply(false, false);

                if (hideUi)
                {
                    File.WriteAllBytes(pngPath, worldTex.EncodeToPNG());
                    return;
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

                if (nonZeroUiPixels == 0) throw new InvalidOperationException("The live HUD target is empty.");
                outTex.SetPixels32(comp);
                outTex.Apply(false, false);
                File.WriteAllBytes(pngPath, outTex.EncodeToPNG());
                Debug.Log($"[QingHeCapture] Saved 1920x1080 PlayMode shot ({nonZeroUiPixels} live UI px): {pngPath}");
            }
            finally
            {
                RenderTexture.active = prevActive;
                postRt.Release();
                UnityEngine.Object.DestroyImmediate(postRt);
                UnityEngine.Object.DestroyImmediate(worldTex);
                UnityEngine.Object.DestroyImmediate(uiTex);
                UnityEngine.Object.DestroyImmediate(outTex);
            }
        }

        private static void FinishPlayModeBatchCapture(int exitCode)
        {
            bool shouldExit = SessionState.GetBool(BatchCaptureExitKey, false);
            SessionState.SetBool(BatchCaptureActiveKey, false);
            _captureStep = -1;
            _captureWaitFrames = 0;

            SetCaptureGizmos(true);
            UIDocument uiDoc = UnityEngine.Object.FindObjectOfType<UIDocument>();
            if (_captureUiRt && uiDoc != null && uiDoc.panelSettings != null)
            {
                uiDoc.panelSettings.targetTexture = _origUiTargetRt;
                uiDoc.panelSettings.clearColor = _origUiClearColor;
                uiDoc.panelSettings.clearDepthStencil = _origUiClearDepthStencil;
                uiDoc.panelSettings.colorClearValue = _origUiClearValue;
            }

            Camera cam = Camera.main;
            if (_captureWorldRt && cam != null)
            {
                cam.targetTexture = _origCamTargetRt;
                cam.ResetAspect();
            }

            if (_captureWorldRt != null)
            {
                _captureWorldRt.Release();
                UnityEngine.Object.DestroyImmediate(_captureWorldRt);
                _captureWorldRt = null;
            }

            if (_captureUiRt != null)
            {
                _captureUiRt.Release();
                UnityEngine.Object.DestroyImmediate(_captureUiRt);
                _captureUiRt = null;
            }

            EditorApplication.isPlaying = false;
            if (shouldExit)
            {
                EditorApplication.delayCall += () => EditorApplication.Exit(exitCode);
            }
        }

        /// <summary>
        /// Batch-mode entry point: rebuilds QingHeCareHome.unity with all V2.0 assets/shaders,
        /// audits for zero pink materials/missing refs, and renders 5 GPU 1920x1080 LookDev previews
        /// (Golden Dusk 4F, 2700K Night 4F, 1F Cutaway Day, 2F Cutaway Dusk, Dining Close-Up)
        /// without modifying the saved scene.
        /// </summary>
        public static void RebuildAndRenderLookDevBatch()
        {
            OpenAndRebuildMainScene();

            string previewDir = Environment.GetEnvironmentVariable("QINGHE_LOOKDEV_PREVIEW_DIR");
            if (string.IsNullOrEmpty(previewDir))
            {
                previewDir = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "LookDevPreviews");
            }
            Directory.CreateDirectory(previewDir);

            // Re-open saved scene and assemble in-memory preview (never re-saved)
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            WardDioramaAssembler assembler = UnityEngine.Object.FindObjectOfType<WardDioramaAssembler>();
            DioramaCameraController camCtrl = UnityEngine.Object.FindObjectOfType<DioramaCameraController>();
            DioramaLightingController lightingCtrl = UnityEngine.Object.FindObjectOfType<DioramaLightingController>();
            WardAssetLibrary assetLibrary = UnityEngine.Object.FindObjectOfType<WardAssetLibrary>();
            DioramaInteractionEffects interactionFx = UnityEngine.Object.FindObjectOfType<DioramaInteractionEffects>();

            RoomManifestDto manifest = RoomManifestLoader.Load();
            if (assembler == null || camCtrl == null || lightingCtrl == null || manifest == null)
            {
                Debug.LogError("[QingHeSceneBuilder] LookDev batch preview missing required components or manifest.");
                return;
            }

            assembler.ConfigureDependencies(assetLibrary, camCtrl, lightingCtrl, interactionFx);
            assembler.AssembleFromManifest(manifest);

            // Audit every single renderer material in assembled 4-floor diorama for pink/error shaders
            int totalRenderers = 0;
            int pinkOrNullMaterials = 0;
            Renderer[] allRenderers = UnityEngine.Object.FindObjectsOfType<Renderer>(true);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                if (allRenderers[i] == null) continue;
                totalRenderers++;
                Material[] mats = allRenderers[i].sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null
                        || mats[m].shader == null
                        || mats[m].shader.name == "Hidden/InternalErrorShader")
                    {
                        pinkOrNullMaterials++;
                        Debug.LogError($"[LookDevAudit] Pink/null material on {allRenderers[i].gameObject.name} slot {m}");
                    }
                }
            }
            Debug.Log($"[LookDevAudit] TotalRenderers={totalRenderers}, PinkOrNullMaterials={pinkOrNullMaterials}");

            Camera cam = camCtrl.ControlledCamera != null ? camCtrl.ControlledCamera : camCtrl.GetComponent<Camera>();
            if (cam == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Debug.Log("[QingHeSceneBuilder] Skipping GPU preview render under null graphics device.");
                return;
            }

            // 1. V2.1 FullBuilding + Exterior Campus Golden-Hour Dusk Hero Panorama (South-East Front Hero)
            assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
            camCtrl.ApplyPreset(DioramaCameraPreset.OverviewPanorama, true);
            lightingCtrl.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
            RenderLookDevShot(cam, camCtrl, Path.Combine(previewDir, "lookdev_01_v21_campus_golden_dusk.png"), 1920, 1080);

            // 2. V2.1 FullBuilding + Exterior Campus 2700K Warm Jewel-Box Night Panorama (North-East Courtyard Hero)
            assembler.SetViewMode(FloorViewMode.FullBuilding, 0, true);
            camCtrl.ApplyPreset(DioramaCameraPreset.NightGlow, true);
            lightingCtrl.SetLightingPreset(DioramaLightingPreset.WarmNight);
            RenderLookDevShot(cam, camCtrl, Path.Combine(previewDir, "lookdev_02_v21_campus_warm_night.png"), 1920, 1080);

            // 3. SoloFloor 1F Bright Day (Enlarged Kitchen + 32-Seat Dining + 30 Beds + Courtyard + Campus)
            assembler.SetViewMode(FloorViewMode.SoloFloor, 0, true);
            camCtrl.ApplyPreset(DioramaCameraPreset.OverviewPanorama, true);
            lightingCtrl.SetLightingPreset(DioramaLightingPreset.BrightDay);
            RenderLookDevShot(cam, camCtrl, Path.Combine(previewDir, "lookdev_03_v21_solo_1f_day.png"), 1920, 1080);

            // 4. SoloFloor 2F Golden-Hour Dusk (2F South 康复疗养室 + 30 Beds on clean floating travertine stage)
            assembler.SetViewMode(FloorViewMode.SoloFloor, 1, true);
            camCtrl.ApplyPreset(DioramaCameraPreset.OverviewPanorama, true);
            lightingCtrl.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
            RenderLookDevShot(cam, camCtrl, Path.Combine(previewDir, "lookdev_04_v21_solo_2f_rehab_dusk.png"), 1920, 1080);

            // 5. SoloFloor 3F Bright Day (3F South 大型多功能活动室 + 30 Beds on floating travertine stage)
            assembler.SetViewMode(FloorViewMode.SoloFloor, 2, true);
            camCtrl.ApplyPreset(DioramaCameraPreset.OverviewPanorama, true);
            lightingCtrl.SetLightingPreset(DioramaLightingPreset.BrightDay);
            RenderLookDevShot(cam, camCtrl, Path.Combine(previewDir, "lookdev_05_v21_solo_3f_activity_day.png"), 1920, 1080);

            // 6. ExplodedDeck Golden-Hour Dusk (Monument Valley 4-deck flat-file drawer with 2F slid out!)
            assembler.SetViewMode(FloorViewMode.ExplodedDeck, 1, true);
            camCtrl.ApplyPreset(DioramaCameraPreset.OverviewPanorama, true);
            lightingCtrl.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
            RenderLookDevShot(cam, camCtrl, Path.Combine(previewDir, "lookdev_06_v21_exploded_deck_dusk.png"), 1920, 1080);

            // Reload clean untouched scene before exit
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        private static void RenderLookDevShot(Camera cam, DioramaCameraController camCtrl, string pngPath, int width, int height)
        {
            RenderTextureFormat hdrFmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.DefaultHDR)
                ? RenderTextureFormat.DefaultHDR
                : RenderTextureFormat.ARGB32;

            RenderTexture rawRt = new RenderTexture(width, height, 24, hdrFmt);
            RenderTexture postRt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);

            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rawRt;
                cam.Render();
                camCtrl.ApplyPostFxBlit(rawRt, postRt);

                RenderTexture.active = postRt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply(false, false);

                File.WriteAllBytes(pngPath, tex.EncodeToPNG());
                Debug.Log("[LookDevPreview] Saved " + pngPath);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                rawRt.Release();
                postRt.Release();
                UnityEngine.Object.DestroyImmediate(rawRt);
                UnityEngine.Object.DestroyImmediate(postRt);
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        private const string Art = "Assets/QingHeCareHome/Art/";
        private static readonly string[] ArtShaders = { "StylizedGouacheLit", "StylizedFoliage", "InfiniteWhiteCityFog", "GlassConservatory", "DreamRibbon", "StylizedCanalWater" };

        private static void SyncManifest(string relativePath)
        {
            string target = "Assets/StreamingAssets/QingHeCareHome/" + Path.GetFileName(relativePath);
            byte[] bytes = File.ReadAllBytes(Art + relativePath);
            if (File.Exists(target) && File.ReadAllBytes(target).SequenceEqual(bytes)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.WriteAllBytes(target, bytes);
            AssetDatabase.ImportAsset(target);
        }

        private static void ConfigureArtImporters(RoomManifestDto manifest)
        {
            foreach (string path in manifest.character_catalog.Values)
            {
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer && importer.animationType != ModelImporterAnimationType.Generic)
                {
                    importer.animationType = ModelImporterAnimationType.Generic;
                    importer.SaveAndReimport();
                }
            }
            string[] foliage = { "Foliage", "Leaf", "Ginkgo", "Sakura", "Willow", "Bamboo", "GardenShrub", "ShrubBlossom", "BonsaiPine", "IndoorDeep", "FiddleLeaf", "Flower_" };
            foreach (string file in Directory.GetFiles(Art + "Textures", "*.png", SearchOption.AllDirectories))
            {
                if (!foliage.Any(key => Path.GetFileName(file).IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                var importer = AssetImporter.GetAtPath(file.Replace('\\','/')) as TextureImporter;
                if (importer && (!importer.alphaIsTransparency || importer.alphaSource != TextureImporterAlphaSource.FromInput))
                {
                    importer.alphaSource = TextureImporterAlphaSource.FromInput;
                    importer.alphaIsTransparency = true;
                    importer.SaveAndReimport();
                }
            }
        }

        private static void BindCityAndShaders(WardAssetLibrary library, Transform city)
        {
            var so = new SerializedObject(library);
            foreach (string name in ArtShaders)
                SetProp(so, "_" + name, AssetDatabase.LoadAssetAtPath<Shader>(Art + "Shaders/QingHe" + name + ".shader") ?? Shader.Find("QingHe/" + name));
            TextAsset lookDevMap = AssetDatabase.LoadAssetAtPath<TextAsset>(MaterialsDir + "/QingHeLookDevMaterialMap.json");
            SetProp(so, "_lookDevMaterialMap", lookDevMap);
            Material canalMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/Mat_QingHeCanalWater.mat");
            SetPropIfPresent(so, "_canalWaterMaterial", canalMat);
            string folder = Art + "WhiteCity/";
            SetProp(so, "_whiteCityLayout", AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "WhiteCityLayout.json"));
            var list = so.FindProperty("_whiteCityPrefabs");
            list.ClearArray();
            GameObject groundInstance = null;
            var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "WhiteCity_*.fbx") : Array.Empty<string>();
            foreach (string file in files.OrderBy(path => path, StringComparer.Ordinal))
            {
                string model = Path.GetFileNameWithoutExtension(file).Substring("WhiteCity_".Length);
                string key = "wc_" + System.Text.RegularExpressions.Regex.Replace(model, "(?<!^)([A-Z])", "_$1").ToLowerInvariant();
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(folder + Path.GetFileName(file));
                if (!prefab) throw new InvalidDataException("Missing imported model " + file);
                int index = list.arraySize;
                list.arraySize = index + 1;
                var entry = list.GetArrayElementAtIndex(index);
                entry.FindPropertyRelative("Key").stringValue = key;
                entry.FindPropertyRelative("Prefab").objectReferenceValue = prefab;
                if (model == "GroundAndRiver") groundInstance = PrefabUtility.InstantiatePrefab(prefab, city) as GameObject;
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            if (groundInstance != null)
            {
                WardLayoutBuilder.ConfigureLookDev(lookDevMap);
                WardLayoutBuilder.EnsureBuiltInStandardMaterials(groundInstance, library);
            }
        }

        [MenuItem("QingHe Care Home/Open & Rebuild Main Scene")]
        public static void OpenAndRebuildMainScene()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            SyncManifest("RoomManifest.json");
            if (File.Exists(Art + "WhiteCity/WhiteCityLayout.json")) SyncManifest("WhiteCity/WhiteCityLayout.json");
            ConfigureArtImporters(RoomManifestLoader.Load());
            EnsureDirectory("Assets/QingHeCareHome/Scenes");
            EnsureDirectory("Assets/QingHeCareHome/UI");
            EnsureDirectory(MaterialsDir);

            Shader postFxShader = AssetDatabase.LoadAssetAtPath<Shader>(PostFxShaderPath) ?? Shader.Find("Hidden/QingHe/DioramaPostFX");
            Shader cycloramaShader = AssetDatabase.LoadAssetAtPath<Shader>(CycloramaShaderPath) ?? Shader.Find("QingHe/StudioCyclorama");
            Shader contactShadowShader = AssetDatabase.LoadAssetAtPath<Shader>(ContactShadowShaderPath) ?? Shader.Find("QingHe/ContactShadow");

            EnsureLookDevMaterialAssets(cycloramaShader, contactShadowShader);

            PanelSettings panelSettings = LoadOrCreatePanelSettings();
            VisualTreeAsset mainHudUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(MainHudUxmlPath);
            Font chineseFont = AssetDatabase.LoadAssetAtPath<Font>(FontPath);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Runtime Service (Core/Bridge, execution order -500)
            GameObject runtimeGo = new GameObject("CareHomeRuntime");
            CareHomeRuntimeService runtimeService = runtimeGo.AddComponent<CareHomeRuntimeService>();

            // 2. Main Diorama Orthographic 3/4 Camera with Built-in RP HDR ACES Filmic + Warm Bloom PostFX
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.farClipPlane = 2600f;
            cam.orthographic = true;
            cam.allowHDR = true;
            cam.allowMSAA = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.929f, 0.914f, 0.878f, 1f);
            camGo.AddComponent<AudioListener>();
            Quaternion editHeroRot = Quaternion.Euler(23.8f, 142.0f, 0f);
            float editTeleDist = 67.5f / Mathf.Tan(28.5f * 0.5f * Mathf.Deg2Rad);
            cam.orthographic = false;
            cam.fieldOfView = 28.5f;
            cam.nearClipPlane = 1.5f;
            cam.farClipPlane = 3200f;
            camGo.transform.SetPositionAndRotation(new Vector3(1.5f, 3.5f, 6.0f) + editHeroRot * new Vector3(0f, 0f, -editTeleDist), editHeroRot);
            DioramaCameraController camCtrl = camGo.AddComponent<DioramaCameraController>();

            // 3. Built-in RP 5-Period Cinematic Day/Night Lighting & Studio Cyclorama
            GameObject lightingGo = new GameObject("DioramaLighting");
            DioramaLightingController lightingCtrl = lightingGo.AddComponent<DioramaLightingController>();
            lightingCtrl.SetCamera(cam);
            lightingCtrl.SetCycloramaShader(cycloramaShader);

            camCtrl.SetPostFxShader(postFxShader);
            camCtrl.SetLightingController(lightingCtrl);

            GameObject interactionGo = new GameObject("DioramaInteraction");
            DioramaInteractionEffects interactionFx = interactionGo.AddComponent<DioramaInteractionEffects>();
            interactionFx.SetCamera(cam);

            // 4. Ward Diorama Assembler + Serialized 4-Floor V2.0 Asset Library
            GameObject wardGo = new GameObject("WardDiorama");
            WardAssetLibrary assetLibrary = wardGo.AddComponent<WardAssetLibrary>();
            assetLibrary.SetLookDevShaders(postFxShader, cycloramaShader, contactShadowShader);
            PopulateAssetLibrary(assetLibrary);

            WardDioramaAssembler assembler = wardGo.AddComponent<WardDioramaAssembler>();
            assembler.ConfigureDependencies(assetLibrary, camCtrl, lightingCtrl, interactionFx);
            WorldBridgeBinder worldBinder = wardGo.AddComponent<WorldBridgeBinder>();

            // 5. Swiss-Paper UI Toolkit HUD
            GameObject hudGo = new GameObject("QingHeHud");
            UIDocument uiDoc = hudGo.AddComponent<UIDocument>();
            uiDoc.panelSettings = panelSettings;
            uiDoc.visualTreeAsset = mainHudUxml;
            QingHeHudManager hudManager = hudGo.AddComponent<QingHeHudManager>();
            HudBridgeBinder hudBinder = hudGo.AddComponent<HudBridgeBinder>();

            // 6. One-Stop Scene Bootstrapper
            GameObject bootGo = new GameObject("QingHeSceneBootstrapper");
            QingHeSceneBootstrapper bootstrapper = bootGo.AddComponent<QingHeSceneBootstrapper>();

            AssignSerializedFields(
                bootstrapper,
                runtimeService,
                camCtrl,
                lightingCtrl,
                interactionFx,
                assetLibrary,
                assembler,
                worldBinder,
                uiDoc,
                hudManager,
                hudBinder,
                mainHudUxml,
                panelSettings,
                chineseFont,
                postFxShader,
                cycloramaShader);

            var city = new GameObject("InfiniteWhiteCity").AddComponent<InfiniteWhiteCityRenderer>();
            BindCityAndShaders(assetLibrary, city.transform);
            var spectacle = city.gameObject.AddComponent<MetropolisEmpathySpectacleController>();
            var weather = lightingGo.AddComponent<WeatherAtmosphereController>();
            weather.SetLightingController(lightingCtrl);
            var sound = lightingGo.AddComponent<AmbientSoundscapeController>();
            var roleplay = wardGo.AddComponent<RoleplayController>();
            var dream = wardGo.AddComponent<DreamscapeTheaterController>();
            var cinema = wardGo.AddComponent<CinemaDirectorController>();
            foreach (var target in new UnityEngine.Object[] { bootstrapper, hudBinder })
            {
                var so = new SerializedObject(target);
                SetProp(so, "_weatherController", weather);
                SetProp(so, "_soundscapeController", sound);
                SetProp(so, "_roleplayController", roleplay);
                SetProp(so, "_dreamscapeController", dream);
                SetProp(so, "_cinemaDirector", cinema);
                SetPropIfPresent(so, "_spectacleController", spectacle);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            {
                var wbSo = new SerializedObject(worldBinder);
                SetPropIfPresent(wbSo, "_spectacleController", spectacle);
                wbSo.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            WriteRebuildAuditReport(assetLibrary, postFxShader, cycloramaShader, contactShadowShader);
            Debug.Log("[QingHeSceneBuilder] Built and saved the QingHe 4-floor scene: " + ScenePath);
        }

        private static void WriteRebuildAuditReport(
            WardAssetLibrary library,
            Shader postFxShader,
            Shader cycloramaShader,
            Shader contactShadowShader)
        {
            try
            {
                RoomManifestDto manifest = RoomManifestLoader.Load();
                int floorShellsFound = 0;
                for (int f = 1; f <= 4; f++)
                {
                    if (library.ResolveFloorShellPrefab(f - 1, $"{f}F", null) != null) floorShellsFound++;
                }

                int furnCount = 0;
                int furnMissing = 0;
                if (manifest?.asset_catalog != null)
                {
                    foreach (KeyValuePair<string, string> kvp in manifest.asset_catalog)
                    {
                        if (library.ResolveFurniturePrefab(kvp.Key, kvp.Value) != null) furnCount++;
                        else furnMissing++;
                    }
                }

                int charCount = 0;
                int totalClips = 0;
                if (manifest?.character_catalog != null)
                {
                    foreach (KeyValuePair<string, string> kvp in manifest.character_catalog)
                    {
                        if (library.ResolveCharacterPrefab(kvp.Key, kvp.Value) != null) charCount++;
                        AnimationClip[] clips = library.ResolveCharacterClips(kvp.Key, kvp.Value);
                        if (clips != null) totalClips += clips.Length;
                    }
                }

                string reportPath = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "QingHeRebuildReport.txt");
                string summary =
                    $"schema_version={(manifest != null ? manifest.schema_version : "null")}\n" +
                    $"manifest_floors={(manifest?.floors != null ? manifest.floors.Length : 0)}\n" +
                    $"manifest_rooms={(manifest?.rooms != null ? manifest.rooms.Length : 0)}\n" +
                    $"floor_shells_bound={floorShellsFound}/4\n" +
                    $"plinth_bound={(library.CourtyardPlinthPrefab != null)}\n" +
                    $"exterior_campus_bound={(library.ExteriorCampusPrefab != null)}\n" +
                    $"roof_bound={(library.RoofParapetPrefab != null)}\n" +
                    $"elevator_cab_bound={(library.ElevatorCabPrefab != null)}\n" +
                    $"furniture_bound={furnCount} (missing={furnMissing})\n" +
                    $"characters_bound={charCount} (total_clips={totalClips})\n" +
                    $"shader_postfx={(postFxShader != null && postFxShader.isSupported)}\n" +
                    $"shader_cyclorama={(cycloramaShader != null && cycloramaShader.isSupported)}\n" +
                    $"shader_contact_shadow={(contactShadowShader != null && contactShadowShader.isSupported)}\n" +
                    $"saved_utc={DateTime.UtcNow:O}\n";
                summary += $"single_suites={manifest.rooms.Count(r => r.room_type == "resident_single" && r.capacity == 1)}\n";
                var bindings = new SerializedObject(library);
                summary += $"white_city_prefabs={bindings.FindProperty("_whiteCityPrefabs").arraySize}\n";
                foreach (string name in ArtShaders)
                {
                    var shader = bindings.FindProperty("_" + name).objectReferenceValue as Shader;
                    summary += $"shader_{name}={shader && shader.isSupported}\n";
                }
                Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
                File.WriteAllText(reportPath, summary);
                Debug.Log("[QingHeSceneBuilder] Audit Report:\n" + summary);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[QingHeSceneBuilder] Audit report write skipped: " + ex.Message);
            }
        }

        [MenuItem("QingHe Care Home/Open Main Scene & Play")]
        public static void OpenAndPlayMainScene()
        {
            if (!File.Exists(ScenePath))
            {
                OpenAndRebuildMainScene();
            }
            else
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlaying)
                {
                    EditorApplication.isPlaying = true;
                }
            };
        }

        [MenuItem("QingHe Care Home/Capture V2 Verification Shots (16:9)")]
        public static void CaptureFourVerificationShots()
        {
            if (!EditorApplication.isPlaying)
            {
                Debug.LogWarning("[QingHeSceneBuilder] Enter Play Mode in QingHeCareHome.unity before capturing runtime verification shots.");
                return;
            }

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "VerificationShots");
            Directory.CreateDirectory(outDir);

            DioramaCameraController cam = UnityEngine.Object.FindObjectOfType<DioramaCameraController>();
            DioramaLightingController lighting = UnityEngine.Object.FindObjectOfType<DioramaLightingController>();
            WardDioramaAssembler assembler = UnityEngine.Object.FindObjectOfType<WardDioramaAssembler>();
            QingHeHudManager hud = UnityEngine.Object.FindObjectOfType<QingHeHudManager>();
            CareHomeRuntimeService runtime = UnityEngine.Object.FindObjectOfType<CareHomeRuntimeService>();

            if (cam == null || lighting == null || hud == null || runtime == null)
            {
                Debug.LogError("[QingHeSceneBuilder] Missing required QingHe runtime components in active scene.");
                return;
            }

            runtime.Pause();
            runtime.SwitchArm(ArmId.DirectionA_Full);
            runtime.Seek(3360);

            // Shot 1: 4-Floor U-Courtyard Golden-Hour Dusk Panorama
            hud.CloseCharacterDrawer();
            hud.SetBottomBarExpanded(false);
            assembler?.SetActiveFloor(WardDioramaAssembler.AllFloorsIndex, true);
            cam.ApplyPreset(DioramaCameraPreset.OverviewPanorama, true);
            lighting.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "shot1_v2_golden_dusk_panorama_16x9.png"), 1);

            // Shot 2: 2700K Warm Jewel-Box Night Panorama
            cam.ApplyPreset(DioramaCameraPreset.NightGlow, true);
            lighting.SetLightingPreset(DioramaLightingPreset.WarmNight);
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "shot2_v2_warm_night_panorama_16x9.png"), 1);

            // Shot 3: 1F Architectural Cutaway Bright Day View
            assembler?.SetActiveFloor(0, true);
            cam.ApplyPreset(DioramaCameraPreset.OverviewPanorama, true);
            lighting.SetLightingPreset(DioramaLightingPreset.BrightDay);
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "shot3_v2_1f_cutaway_day_16x9.png"), 1);

            // Shot 4: Right Slide-Out Resident Profile + Qoder Dream Drawer
            runtime.SelectAgent("RES_03");
            hud.SetDrawerDreamTab(true);
            cam.ApplyPreset(DioramaCameraPreset.CareSuite, true);
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "shot4_v2_dream_drawer_16x9.png"), 1);

            // Shot 5: Bottom Expanded Metrics & 4-Bucket Conservation Panel
            hud.CloseCharacterDrawer();
            hud.SetBottomBarExpanded(true);
            assembler?.SetActiveFloor(WardDioramaAssembler.AllFloorsIndex, true);
            cam.ApplyPreset(DioramaCameraPreset.OverviewPanorama, true);
            lighting.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "shot5_v2_bottom_conservation_16x9.png"), 1);

            Debug.Log("[QingHeSceneBuilder] Queued V2 HD verification screenshots in: " + outDir);
        }

        private static void EnsureLookDevMaterialAssets(Shader cycloramaShader, Shader contactShadowShader)
        {
            if (cycloramaShader != null)
            {
                string matPath = MaterialsDir + "/Mat_QingHeStudioCyclorama.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(cycloramaShader);
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else if (mat.shader != cycloramaShader)
                {
                    mat.shader = cycloramaShader;
                    EditorUtility.SetDirty(mat);
                }
            }

            if (contactShadowShader != null)
            {
                string matPath = MaterialsDir + "/Mat_QingHeContactShadow.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(contactShadowShader) { enableInstancing = true };
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else if (mat.shader != contactShadowShader || !mat.enableInstancing)
                {
                    mat.shader = contactShadowShader;
                    mat.enableInstancing = true;
                    EditorUtility.SetDirty(mat);
                }
            }

            Shader canalWaterShader = AssetDatabase.LoadAssetAtPath<Shader>(CanalWaterShaderPath) ?? Shader.Find("QingHe/StylizedCanalWater");
            if (canalWaterShader != null)
            {
                string matPath = MaterialsDir + "/Mat_QingHeCanalWater.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(canalWaterShader) { enableInstancing = true };
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else if (mat.shader != canalWaterShader || !mat.enableInstancing)
                {
                    mat.shader = canalWaterShader;
                    mat.enableInstancing = true;
                    EditorUtility.SetDirty(mat);
                }
            }
        }

        private static PanelSettings LoadOrCreatePanelSettings()
        {
            PanelSettings settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(settings, PanelSettingsPath);
            }

            ChineseSdfFontBootstrap.ConfigureResponsivePanelSettings(settings);
            ThemeStyleSheet theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemeTssPath);
            if (theme != null)
            {
                settings.themeStyleSheet = theme;
            }

            EditorUtility.SetDirty(settings);
            return settings;
        }

        private static void PopulateAssetLibrary(WardAssetLibrary library)
        {
            RoomManifestDto manifest = RoomManifestLoader.Load();

            library.SetMaterialTextures(AssetDatabase.FindAssets("t:Texture2D", new[] { Art + "Textures" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(path => new WardAssetLibrary.KeyedTexture { Key = Path.GetFileNameWithoutExtension(path),
                    Texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path) }).ToList());

            // 1. Floor Shells (1F..4F from manifest AND Architecture/ directory auto-discovery)
            List<WardAssetLibrary.KeyedPrefab> floorShells = new List<WardAssetLibrary.KeyedPrefab>();
            HashSet<string> addedShellKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (manifest != null && manifest.floors != null)
            {
                for (int i = 0; i < manifest.floors.Length; i++)
                {
                    FloorManifestDto f = manifest.floors[i];
                    if (f == null) continue;
                    string code = string.IsNullOrEmpty(f.floor_code) ? $"{f.floor_index + 1}F" : f.floor_code;
                    GameObject shell = !string.IsNullOrEmpty(f.shell_prefab_path)
                        ? AssetDatabase.LoadAssetAtPath<GameObject>(f.shell_prefab_path)
                        : null;
                    if (shell == null)
                    {
                        shell = AssetDatabase.LoadAssetAtPath<GameObject>($"{ArchitectureDir}/WardFloor_{code}.fbx");
                    }

                    if (shell != null && addedShellKeys.Add(code))
                    {
                        floorShells.Add(new WardAssetLibrary.KeyedPrefab { Key = code, Prefab = shell });
                    }
                }
            }

            for (int fNum = 1; fNum <= 4; fNum++)
            {
                string code = $"{fNum}F";
                if (addedShellKeys.Contains(code)) continue;
                GameObject shell = AssetDatabase.LoadAssetAtPath<GameObject>($"{ArchitectureDir}/WardFloor_{code}.fbx");
                if (shell != null && addedShellKeys.Add(code))
                {
                    floorShells.Add(new WardAssetLibrary.KeyedPrefab { Key = code, Prefab = shell });
                }
            }

            // 2. Plinth, Exterior Campus, Roof Parapet & Elevator Cab Prefabs
            GameObject plinth = ResolveCatalogOrDefaultPrefab(manifest?.asset_catalog, "arch_courtyard_plinth", $"{ArchitectureDir}/CourtyardPlinth.fbx");
            GameObject exteriorCampus = ResolveCatalogOrDefaultPrefab(manifest?.asset_catalog, "arch_exterior_campus", $"{ArchitectureDir}/ExteriorCampus.fbx");
            GameObject roof = ResolveCatalogOrDefaultPrefab(manifest?.asset_catalog, "arch_roof_parapet", $"{ArchitectureDir}/RoofParapet.fbx");
            GameObject elevatorCab = ResolveCatalogOrDefaultPrefab(manifest?.asset_catalog, "arch_elevator_cab", $"{ArchitectureDir}/ElevatorCab.fbx");

            library.SetArchitecturePrefabs(floorShells, plinth, roof, elevatorCab, exteriorCampus);

            // 3. Furniture, Characters & Embedded Character Generic AnimationClips
            if (manifest != null)
            {
                List<WardAssetLibrary.KeyedPrefab> furniture = LoadCatalogPrefabs(manifest.asset_catalog);
                List<WardAssetLibrary.KeyedPrefab> characters = LoadCatalogPrefabs(manifest.character_catalog);
                List<WardAssetLibrary.KeyedAnimationClipSet> characterClips = LoadCatalogCharacterClips(manifest.character_catalog);
                library.SetCatalogEntries(furniture, characters, characterClips);
            }

            EditorUtility.SetDirty(library);
        }

        private static GameObject ResolveCatalogOrDefaultPrefab(
            Dictionary<string, string> catalog,
            string catalogKey,
            string fallbackAssetPath)
        {
            if (catalog != null && catalog.TryGetValue(catalogKey, out string catalogPath) && !string.IsNullOrEmpty(catalogPath))
            {
                GameObject found = AssetDatabase.LoadAssetAtPath<GameObject>(catalogPath);
                if (found != null) return found;
            }

            return AssetDatabase.LoadAssetAtPath<GameObject>(fallbackAssetPath);
        }

        private static List<WardAssetLibrary.KeyedPrefab> LoadCatalogPrefabs(Dictionary<string, string> catalog)
        {
            List<WardAssetLibrary.KeyedPrefab> list = new List<WardAssetLibrary.KeyedPrefab>();
            if (catalog == null)
            {
                return list;
            }

            foreach (KeyValuePair<string, string> kvp in catalog)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(kvp.Value);
                if (prefab != null)
                {
                    list.Add(new WardAssetLibrary.KeyedPrefab { Key = kvp.Key, Prefab = prefab });
                }
            }
            return list;
        }

        private static List<WardAssetLibrary.KeyedAnimationClipSet> LoadCatalogCharacterClips(Dictionary<string, string> catalog)
        {
            List<WardAssetLibrary.KeyedAnimationClipSet> list = new List<WardAssetLibrary.KeyedAnimationClipSet>();
            if (catalog == null)
            {
                return list;
            }

            foreach (KeyValuePair<string, string> kvp in catalog)
            {
                if (string.IsNullOrEmpty(kvp.Value)) continue;
                UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(kvp.Value);
                if (subAssets == null || subAssets.Length == 0) continue;

                List<AnimationClip> clips = new List<AnimationClip>(12);
                for (int i = 0; i < subAssets.Length; i++)
                {
                    AnimationClip clip = subAssets[i] as AnimationClip;
                    if (clip != null && !clip.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase))
                    {
                        clips.Add(clip);
                    }
                }

                if (clips.Count > 0)
                {
                    list.Add(new WardAssetLibrary.KeyedAnimationClipSet
                    {
                        Key = kvp.Key,
                        Clips = clips.ToArray()
                    });
                }
            }
            return list;
        }

        private static void AssignSerializedFields(
            QingHeSceneBootstrapper boot,
            CareHomeRuntimeService runtime,
            DioramaCameraController camCtrl,
            DioramaLightingController lightingCtrl,
            DioramaInteractionEffects interactionFx,
            WardAssetLibrary library,
            WardDioramaAssembler assembler,
            WorldBridgeBinder worldBinder,
            UIDocument uiDoc,
            QingHeHudManager hudManager,
            HudBridgeBinder hudBinder,
            VisualTreeAsset uxml,
            PanelSettings panelSettings,
            Font chineseFont,
            Shader postFxShader,
            Shader cycloramaShader)
        {
            SerializedObject bootSo = new SerializedObject(boot);
            SetProp(bootSo, "_runtimeService", runtime);
            SetProp(bootSo, "_cameraController", camCtrl);
            SetProp(bootSo, "_lightingController", lightingCtrl);
            SetProp(bootSo, "_interactionEffects", interactionFx);
            SetProp(bootSo, "_assetLibrary", library);
            SetProp(bootSo, "_assembler", assembler);
            SetProp(bootSo, "_worldBinder", worldBinder);
            SetProp(bootSo, "_hudDocument", uiDoc);
            SetProp(bootSo, "_hudManager", hudManager);
            SetProp(bootSo, "_hudBinder", hudBinder);
            SetProp(bootSo, "_mainHudUxml", uxml);
            SetProp(bootSo, "_panelSettings", panelSettings);
            bootSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject camSo = new SerializedObject(camCtrl);
            SetProp(camSo, "_postFxShader", postFxShader);
            SetProp(camSo, "_lightingController", lightingCtrl);
            camSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject lightSo = new SerializedObject(lightingCtrl);
            SetProp(lightSo, "_cycloramaShader", cycloramaShader);
            SetProp(lightSo, "_dioramaCamera", camCtrl.GetComponent<Camera>());
            lightSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject hudSo = new SerializedObject(hudManager);
            SetProp(hudSo, "_uiDocument", uiDoc);
            SetProp(hudSo, "_chineseFontOverride", chineseFont);
            SetProp(hudSo, "_worldCamera", camCtrl.GetComponent<Camera>());
            hudSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject worldBinderSo = new SerializedObject(worldBinder);
            SetProp(worldBinderSo, "_runtimeServiceBehaviour", runtime);
            SetProp(worldBinderSo, "_assembler", assembler);
            SetProp(worldBinderSo, "_cameraController", camCtrl);
            SetProp(worldBinderSo, "_lightingController", lightingCtrl);
            SetProp(worldBinderSo, "_interactionEffects", interactionFx);
            worldBinderSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject hudBinderSo = new SerializedObject(hudBinder);
            SetProp(hudBinderSo, "_runtimeServiceBehaviour", runtime);
            SetProp(hudBinderSo, "_hudManager", hudManager);
            SetProp(hudBinderSo, "_cameraController", camCtrl);
            SetProp(hudBinderSo, "_lightingController", lightingCtrl);
            SetProp(hudBinderSo, "_assembler", assembler);
            SetProp(hudBinderSo, "_interactionEffects", interactionFx);
            SetProp(hudBinderSo, "_worldBinder", worldBinder);
            hudBinderSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetProp(SerializedObject so, string propName, UnityEngine.Object value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop == null) throw new MissingFieldException(so.targetObject.GetType().FullName, propName);
            prop.objectReferenceValue = value;
        }

        private static void SetPropIfPresent(SerializedObject so, string propName, UnityEngine.Object value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
            }
        }

        private static void EnsureDirectory(string assetDir)
        {
            if (!Directory.Exists(assetDir))
            {
                Directory.CreateDirectory(assetDir);
            }
        }
    }
}
