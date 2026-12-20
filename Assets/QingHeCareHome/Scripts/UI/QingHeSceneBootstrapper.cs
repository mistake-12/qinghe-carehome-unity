using QingHeCareHome.Bridge;
using QingHeCareHome.Core;
using QingHeCareHome.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// One-stop V3.5 & V4.0 scene orchestrator ensuring QingHeCareHome.unity boots cleanly in Play Mode
    /// with 100% pure UI Toolkit (zero legacy IMGUI dependencies). Auto-wires CareHomeRuntimeService,
    /// UIDocument + ChineseSdfFontBootstrap, DioramaCameraController, DioramaLightingController,
    /// WeatherAtmosphereController, AmbientSoundscapeController, WardDioramaAssembler, WorldBridgeBinder,
    /// MetropolisEmpathySpectacleController, RoleplayController, DreamscapeTheaterController,
    /// CinemaDirectorController, and HudBridgeBinder.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class QingHeSceneBootstrapper : MonoBehaviour
    {
        [Header("Scene Components (Optional — Auto-Resolved if Null)")]
        [SerializeField] private CareHomeRuntimeService _runtimeService = null;
        [SerializeField] private DioramaCameraController _cameraController = null;
        [SerializeField] private DioramaLightingController _lightingController = null;
        [SerializeField] private WeatherAtmosphereController _weatherController = null;
        [SerializeField] private AmbientSoundscapeController _soundscapeController = null;
        [SerializeField] private DioramaInteractionEffects _interactionEffects = null;
        [SerializeField] private WardAssetLibrary _assetLibrary = null;
        [SerializeField] private WardDioramaAssembler _assembler = null;
        [SerializeField] private WorldBridgeBinder _worldBinder = null;
        [SerializeField] private MetropolisEmpathySpectacleController _spectacleController = null;
        [SerializeField] private RoleplayController _roleplayController = null;
        [SerializeField] private DreamscapeTheaterController _dreamscapeController = null;
        [SerializeField] private CinemaDirectorController _cinemaDirector = null;
        [SerializeField] private UIDocument _hudDocument = null;
        [SerializeField] private QingHeHudManager _hudManager = null;
        [SerializeField] private HudBridgeBinder _hudBinder = null;

        [Header("UI Toolkit Fallbacks")]
        [SerializeField] private VisualTreeAsset _mainHudUxml = null;
        [SerializeField] private PanelSettings _panelSettings = null;

        [Header("Startup Defaults")]
        [SerializeField] private string _defaultArmId = ArmId.DirectionA_Full;
        [SerializeField] private DataSourceMode _defaultMode = DataSourceMode.Auto;
        [SerializeField] private float _defaultSpeed = 1.0f;

        [System.NonSerialized] private bool _bootstrapped;

        private void Awake()
        {
            EnsureWired();
        }

        private void Start()
        {
            EnsureWired();
            ApplyStartupPreferences();
        }

        public void EnsureWired()
        {
            if (_bootstrapped)
            {
                return;
            }

            _runtimeService = EnsureComponent(_runtimeService, "CareHomeRuntime");
            EnsureCameraAndLighting();
            EnsureWorldSystems();
            EnsureV4Systems();
            EnsureHudSystems();

            _assembler.ConfigureDependencies(_assetLibrary, _cameraController, _lightingController, _interactionEffects);
            _worldBinder.Configure(_runtimeService, _assembler, _cameraController, _lightingController, _interactionEffects);
            _hudBinder.ConfigureV4(
                _runtimeService,
                _hudManager,
                _cameraController,
                _lightingController,
                _weatherController,
                _soundscapeController,
                _assembler,
                _interactionEffects,
                _worldBinder,
                _roleplayController,
                _dreamscapeController,
                _cinemaDirector);
            if (_spectacleController == null)
            {
                _spectacleController = MetropolisEmpathySpectacleController.Instance
                    ?? FindObjectOfType<MetropolisEmpathySpectacleController>();
            }
            if (_spectacleController != null)
            {
                _hudBinder.SetSpectacleController(_spectacleController);
            }

            _bootstrapped = true;
        }

        private void ApplyStartupPreferences()
        {
            if (_runtimeService == null)
            {
                return;
            }

            if (_defaultMode != DataSourceMode.Auto && _runtimeService.ActiveMode != _defaultMode)
            {
                _runtimeService.SetMode(_defaultMode);
            }

            if (!string.IsNullOrEmpty(_defaultArmId) && _runtimeService.Metadata?.arm_id != _defaultArmId)
            {
                _runtimeService.SwitchArm(_defaultArmId);
            }

            _runtimeService.SetSpeed(_defaultSpeed);

            bool isAutomatedCapture = false;
#if UNITY_EDITOR
            isAutomatedCapture = UnityEditor.SessionState.GetBool("QingHe_V35Capture_Active", false)
                || UnityEditor.SessionState.GetBool("QingHe_BatchCaptureActive", false);
#endif
            if (!isAutomatedCapture)
            {
                // Boot live interactive experience directly at Signature Golden Dusk (Day 03 · 17:45)
                _runtimeService.Seek(3945);
                _lightingController?.SetLightingPreset(DioramaLightingPreset.GoldenDusk);
            }

            _runtimeService.Play();
        }

        private void EnsureCameraAndLighting()
        {
            if (_cameraController == null)
            {
                _cameraController = FindObjectOfType<DioramaCameraController>();
            }

            if (_cameraController == null)
            {
                Camera mainCam = Camera.main;
                GameObject camGo = mainCam != null ? mainCam.gameObject : new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                if (camGo.GetComponent<Camera>() == null) camGo.AddComponent<Camera>();
                _cameraController = camGo.AddComponent<DioramaCameraController>();
            }

            _lightingController = EnsureComponent(_lightingController, "DioramaLighting");
            _lightingController.SetCamera(_cameraController.ControlledCamera);

            _weatherController = EnsureComponent(_weatherController, "WeatherAtmosphere");
            _weatherController.SetLightingController(_lightingController);

            _soundscapeController = EnsureComponent(_soundscapeController, "AmbientSoundscape");

            _interactionEffects = EnsureComponent(_interactionEffects, "DioramaInteraction");
            _interactionEffects.SetCamera(_cameraController.ControlledCamera);
        }

        private void EnsureWorldSystems()
        {
            _assetLibrary = EnsureComponent(_assetLibrary, "WardDiorama");
            if (_assembler == null)
            {
                _assembler = _assetLibrary.GetComponent<WardDioramaAssembler>()
                    ?? _assetLibrary.gameObject.AddComponent<WardDioramaAssembler>();
            }

            if (_worldBinder == null)
            {
                _worldBinder = _assetLibrary.GetComponent<WorldBridgeBinder>()
                    ?? _assetLibrary.gameObject.AddComponent<WorldBridgeBinder>();
            }
        }

        private void EnsureV4Systems()
        {
            _roleplayController = EnsureComponent(_roleplayController, "EmbodiedRoleplay");
            _dreamscapeController = EnsureComponent(_dreamscapeController, "QoderDreamscapeTheater");
            _cinemaDirector = EnsureComponent(_cinemaDirector, "CinemaDirector");
        }

        private void EnsureHudSystems()
        {
            if (_hudDocument == null)
            {
                _hudDocument = FindObjectOfType<UIDocument>();
            }

            if (_hudDocument == null)
            {
                GameObject hudGo = new GameObject("QingHeHud");
                _hudDocument = hudGo.AddComponent<UIDocument>();
            }

            if (_hudDocument.panelSettings == null)
            {
                PanelSettings ps = _panelSettings != null ? _panelSettings : ResolveOrCreatePanelSettings();
                ChineseSdfFontBootstrap.ConfigureResponsivePanelSettings(ps);
                _hudDocument.panelSettings = ps;
            }

            if (_hudDocument.visualTreeAsset == null)
            {
                VisualTreeAsset uxml = _mainHudUxml != null ? _mainHudUxml : ResolveEditorMainHudUxml();
                if (uxml != null)
                {
                    _hudDocument.visualTreeAsset = uxml;
                }
            }

            if (_hudManager == null)
            {
                _hudManager = _hudDocument.GetComponent<QingHeHudManager>()
                    ?? _hudDocument.gameObject.AddComponent<QingHeHudManager>();
            }

            if (_hudBinder == null)
            {
                _hudBinder = _hudDocument.GetComponent<HudBridgeBinder>()
                    ?? _hudDocument.gameObject.AddComponent<HudBridgeBinder>();
            }
        }

        private static PanelSettings ResolveOrCreatePanelSettings()
        {
#if UNITY_EDITOR
            PanelSettings existing = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(
                "Assets/QingHeCareHome/UI/QingHePanelSettings.asset");
            if (existing != null)
            {
                return existing;
            }
#endif
            PanelSettings ps = ScriptableObject.CreateInstance<PanelSettings>();
#if UNITY_EDITOR
            ThemeStyleSheet tss = UnityEditor.AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(
                "Assets/QingHeCareHome/UI/QingHeTheme.tss");
            if (tss != null)
            {
                ps.themeStyleSheet = tss;
            }
#endif
            return ps;
        }

        private static VisualTreeAsset ResolveEditorMainHudUxml()
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/QingHeCareHome/UI/MainHudRoot.uxml");
#else
            return null;
#endif
        }

        private static T EnsureComponent<T>(T existing, string defaultGoName) where T : Component
        {
            if (existing != null)
            {
                return existing;
            }

            T found = FindObjectOfType<T>();
            if (found != null)
            {
                return found;
            }

            GameObject go = new GameObject(defaultGoName);
            return go.AddComponent<T>();
        }
    }
}
