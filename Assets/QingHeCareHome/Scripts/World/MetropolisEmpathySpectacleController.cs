using System;
using System.Collections.Generic;
using QingHeCareHome.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace QingHeCareHome.World
{
    public enum EmpathyBloomMode
    {
        AutoSimulation = 0,
        ShowcaseWarmBloom = 1,
        ShowcaseCoolBaseline = 2
    }

    [Serializable]
    public readonly struct PastLifeLandmarkInfo
    {
        public readonly string AgentId;
        public readonly string ResidentName;
        public readonly string LandmarkId;
        public readonly string TitleZh;
        public readonly string SubtitleZh;
        public readonly string BadgeLineZh;
        public readonly string ArchetypeKey;
        public readonly Vector3 WorldPosition;
        public readonly float HeightMeters;
        public readonly float FootprintRadiusMeters;

        public PastLifeLandmarkInfo(
            string agentId,
            string residentName,
            string landmarkId,
            string titleZh,
            string subtitleZh,
            string badgeLineZh,
            string archetypeKey,
            Vector3 worldPosition,
            float heightMeters,
            float footprintRadiusMeters)
        {
            AgentId = agentId;
            ResidentName = residentName;
            LandmarkId = landmarkId;
            TitleZh = titleZh;
            SubtitleZh = subtitleZh;
            BadgeLineZh = badgeLineZh;
            ArchetypeKey = archetypeKey;
            WorldPosition = worldPosition;
            HeightMeters = heightMeters;
            FootprintRadiusMeters = footprintRadiusMeters;
        }
    }

    /// <summary>
    /// QingHe CareHome V3.5 System-Level Emotional Visual Spectacles:
    /// 1. Chromatic Empathy Bloom ("善意染境 · 情绪水彩晕染白膜城"):
    ///    Drives organic watercolor warmth radius, washi-feathered wavefront ripples,
    ///    Sakura/Ginkgo white street-tree blossoming, and warm canal reflections live from
    ///    Direction A human-centered care vs Baseline mechanical task rush.
    /// 2. Dual-Tempo Metropolis & Past-Life Memory Landmarks ("双速都市脉搏 × 旧日人生地标回声"):
    ///    - Zero-GC, zero-collider GPU-instanced streams of miniature white vehicles & dusk/night
    ///      light ribbons gliding along surrounding boulevards and canal bridges.
    ///    - Deterministic 30-resident Past-Life City Landmark registry igniting 2700K amber
    ///      architectural beacons and soaring gossamer calligraphic memory filaments from each
    ///      elder's single-suite window across the canal to their personal city landmark.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MetropolisEmpathySpectacleController : MonoBehaviour
    {
        // Global V3.5 shader uniform IDs (locked across Art Bible Sec 6.1 & shader-lookdev #20)
        private static readonly int EmpathyBloomOriginId = Shader.PropertyToID("_QingHeEmpathyBloomOrigin");
        private static readonly int EmpathyBloomRadiusId = Shader.PropertyToID("_QingHeEmpathyBloomRadius");
        private static readonly int EmpathyWarmthId = Shader.PropertyToID("_QingHeEmpathyWarmth");
        private static readonly int EmpathyWaveParamsId = Shader.PropertyToID("_QingHeEmpathyWaveParams");
        private static readonly int EmpathyPaletteAId = Shader.PropertyToID("_QingHeEmpathyPaletteA");
        private static readonly int EmpathyPaletteBId = Shader.PropertyToID("_QingHeEmpathyPaletteB");
        private static readonly int LandmarkBeaconPosId = Shader.PropertyToID("_QingHeLandmarkBeaconPos");
        private static readonly int LandmarkBeaconColorId = Shader.PropertyToID("_QingHeLandmarkBeaconColor");
        private static readonly int LandmarkBeaconParamsId = Shader.PropertyToID("_QingHeLandmarkBeaconParams");
        private static readonly int UrbanPulsePhaseId = Shader.PropertyToID("_QingHeUrbanPulsePhase");
        private static readonly int UrbanPulseId = Shader.PropertyToID("_QingHeUrbanPulse");

        // Local MaterialPropertyBlock property IDs
        private static readonly int ColorPropId = Shader.PropertyToID("_Color");
        private static readonly int SecondaryColorPropId = Shader.PropertyToID("_SecondaryColor");
        private static readonly int HighlightPulsePropId = Shader.PropertyToID("_HighlightPulse");
        private static readonly int EmpathyTintPropId = Shader.PropertyToID("_EmpathyTint");
        private static readonly int IsFoliageOrPropId = Shader.PropertyToID("_IsFoliageOrProp");
        private static readonly int IntensityPropId = Shader.PropertyToID("_Intensity");

        private const float SanctuaryInnerRadiusMeters = 92.0f;
        private const float BaselineRetractedRadiusMeters = 82.0f;
        private const float DirectionAFullBloomRadiusMeters = 320.0f;
        private const int MaxFilamentSlots = 8;

        private readonly struct CanonicalLandmarkTemplate
        {
            public readonly string LandmarkId;
            public readonly string TitleZh;
            public readonly string SubtitleZh;
            public readonly string ArchetypeKey;
            public readonly Vector3 FallbackPos;
            public readonly float FallbackHeight;
            public readonly float FallbackRadius;

            public CanonicalLandmarkTemplate(
                string landmarkId,
                string titleZh,
                string subtitleZh,
                string archetypeKey,
                Vector3 fallbackPos,
                float fallbackHeight,
                float fallbackRadius)
            {
                LandmarkId = landmarkId;
                TitleZh = titleZh;
                SubtitleZh = subtitleZh;
                ArchetypeKey = archetypeKey;
                FallbackPos = fallbackPos;
                FallbackHeight = fallbackHeight;
                FallbackRadius = fallbackRadius;
            }
        }

        // Canonical Ring 1-2 Past-Life Landmarks matching V3.6 WhiteCityLayout.json around 184x152m Sanctuary Park
        private static readonly CanonicalLandmarkTemplate[] SentinelTemplates =
        {
            // 0: RES_01 张阿姨
            new CanonicalLandmarkTemplate(
                "LM_ACADEMY_HALL", "青河第一小学教学楼", "执教三十五年",
                "lowslab", new Vector3(-34f, -0.18f, 122f), 13.1f, 14.5f),
            // 1: RES_02 李大爷
            new CanonicalLandmarkTemplate(
                "LM_NORTH_BRIDGE", "北岸白桥工程", "参建高级工程师",
                "archedbridge", new Vector3(42f, -0.38f, 78f), 2.8f, 14.8f),
            // 2: RES_03 王奶奶
            new CanonicalLandmarkTemplate(
                "LM_TECH_TOWER", "东区工科研究院", "外孙每日求学处",
                "skylinemonolith", new Vector3(134f, -0.18f, 128f), 74.6f, 12.5f),
            // 3: RES_04 赵伯伯
            new CanonicalLandmarkTemplate(
                "LM_RIVER_HALL", "滨河市民体育馆", "年轻时晨跑终点",
                "midrisebar", new Vector3(-134f, -0.18f, 124f), 30.3f, 13.2f),
            // 4: RES_06 刘爷爷
            new CanonicalLandmarkTemplate(
                "LM_CRAFT_ATELIER", "老城榫卯工艺坊", "曾以木艺营造半生",
                "courtyardhouse", new Vector3(-132f, -0.18f, -14f), 19.3f, 10.2f),
            // 5: RES_07 周奶奶
            new CanonicalLandmarkTemplate(
                "LM_CIVIC_ROTUNDA", "市民圆顶音乐厅", "曾任合唱伴奏",
                "steppedpavilion", new Vector3(36f, -0.18f, 126f), 16.0f, 14.0f)
        };

        private static readonly CanonicalLandmarkTemplate[] CohortTemplates =
        {
            new CanonicalLandmarkTemplate(
                "LM_CITY_02", "市社区医院东院楼", "曾任内科护士长",
                "midrisebar", new Vector3(134f, -0.18f, -16f), 29.2f, 12.6f),
            new CanonicalLandmarkTemplate(
                "LM_CITY_04", "东岸水文设计院", "退休技术骨干",
                "slendertower", new Vector3(134f, -0.18f, 22f), 45.3f, 10.4f),
            new CanonicalLandmarkTemplate(
                "LM_CITY_05", "西岸老书店街", "守望书香三十载",
                "lowslab", new Vector3(-136f, -0.18f, -116f), 12.9f, 14.2f),
            new CanonicalLandmarkTemplate(
                "LM_CITY_07", "北岸数理教研大楼", "中学数学教研组长",
                "midrisebar", new Vector3(2f, -0.18f, 142f), 31.4f, 12.2f),
            new CanonicalLandmarkTemplate(
                "LM_CITY_01", "滨河市立图书馆", "旧日午后阅览处",
                "lowslab", new Vector3(-136f, -0.18f, 196f), 13.6f, 14.5f),
            new CanonicalLandmarkTemplate(
                "LM_CITY_03", "南大道通勤写字楼", "子女每日通勤处",
                "slendertower", new Vector3(136f, -0.18f, -118f), 47.2f, 10.2f),
            new CanonicalLandmarkTemplate(
                "LM_CITY_06", "北岸社区艺术剧场", "票友清唱相聚处",
                "steppedpavilion", new Vector3(-4f, -0.18f, 198f), 16.6f, 14.2f),
            new CanonicalLandmarkTemplate(
                "LM_CITY_08", "南前庭市民讲堂", "老街坊茶叙雅集处",
                "lowslab", new Vector3(0f, -0.18f, -112f), 11.2f, 13.8f)
        };

        private static readonly string[] SentinelIds =
        {
            "RES_01", "RES_02", "RES_03", "RES_04", "RES_06", "RES_07"
        };

        private struct VehicleLane
        {
            public Vector3 Start;
            public Vector3 End;
            public Quaternion Rotation;
            public float Length;
            public float SpeedMps;
            public bool CrossesCanalBridge;
        }

        private struct VehicleAgent
        {
            public int LaneIndex;
            public float Phase01;
            public float SpeedScale;
            public Vector3 Scale;
        }

        private sealed class FilamentSlot
        {
            public Mesh ArcMesh;
            public Mesh CrownHaloMesh;
            public readonly List<Vector3> Vertices = new List<Vector3>(300);
            public readonly List<Vector2> Uvs = new List<Vector2>(300);
            public readonly List<Color32> Colors = new List<Color32>(300);
            public readonly List<int> Triangles = new List<int>(900);
            public MaterialPropertyBlock Props;
            public Vector3 LastStart;
            public Vector3 LastEnd;
            public Vector3 LastOutward;
            public float AlphaWeight;
            public bool DrawHalo;
            public bool Active;
        }

        [SerializeField] private InfiniteWhiteCityRenderer _cityRenderer = null;
        [SerializeField] private WardDioramaAssembler _assembler = null;
        [SerializeField] private DioramaCameraController _cameraController = null;
        [SerializeField] private DioramaLightingController _lightingController = null;
        [SerializeField] private DreamscapeTheaterController _dreamscapeController = null;
        [SerializeField] private RoleplayController _roleplayController = null;

        public static MetropolisEmpathySpectacleController Instance { get; private set; }

        [field: NonSerialized] public EmpathyBloomMode ActiveBloomMode { get; private set; } = EmpathyBloomMode.AutoSimulation;
        [field: NonSerialized] public bool UrbanPulseEnabled { get; private set; } = true;
        [field: NonSerialized] public float CurrentEmpathyWarmth01 { get; private set; } = 0.62f;
        [field: NonSerialized] public float CurrentBloomRadiusMeters { get; private set; } = 168f;
        [field: NonSerialized] public string ActiveLandmarkAgentId { get; private set; }
        [field: NonSerialized] public string ActiveLandmarkId { get; private set; }

        [field: NonSerialized] public event Action<EmpathyBloomMode, float, float> OnEmpathyBloomStateChanged;
        [field: NonSerialized] public event Action<bool> OnUrbanPulseChanged;
        [field: NonSerialized] public event Action<PastLifeLandmarkInfo, bool> OnActiveLandmarkChanged;

        [NonSerialized] private readonly Dictionary<string, PastLifeLandmarkInfo> _residentLandmarks =
            new Dictionary<string, PastLifeLandmarkInfo>(StringComparer.OrdinalIgnoreCase);
        [NonSerialized] private readonly List<PastLifeLandmarkInfo> _landmarkList = new List<PastLifeLandmarkInfo>(32);
        [NonSerialized] private readonly List<Mesh> _ownedMeshes = new List<Mesh>(24);

        [NonSerialized] private ICareHomeRuntimeService _runtime;
        [NonSerialized] private bool _subscribed;
        [NonSerialized] private bool _trafficInitialized;
        [NonSerialized] private bool _showcaseFrozenTime;
        [NonSerialized] private float _deterministicTimeSec;

        // Empathy Bloom animation state
        [NonSerialized] private Vector3 _bloomOrigin = new Vector3(0f, 0f, 4.0f);
        [NonSerialized] private Vector3 _targetBloomOrigin = new Vector3(0f, 0f, 4.0f);
        [NonSerialized] private float _targetWarmth01 = 0.68f;
        [NonSerialized] private float _targetRadiusMeters = 178f;
        [NonSerialized] private float _dialogueBoost01;
        [NonSerialized] private float _dialogueWaveUntil;
        [NonSerialized] private Vector3 _dialogueOrigin;
        [NonSerialized] private string _dialogueOriginAgentId;
        [NonSerialized] private bool _peersResolved;
        [NonSerialized] private float _nextPeerLookupTime;
        [NonSerialized] private float _nextBindTime;
        [NonSerialized] private Camera _fallbackCamera;
        [NonSerialized] private float _waveRingRadiusMeters = 52f;
        [NonSerialized] private float _waveRingIntensity01;
        [NonSerialized] private float _waveRingWidthMeters = 11.5f;
        [NonSerialized] private int _lastProcessedEventTick = -1;

        // Past-Life Landmark Beacon & Gossamer Filament state
        [NonSerialized] private ExperienceMode _experienceMode = ExperienceMode.Diorama;
        [NonSerialized] private string _selectedResidentId;
        [NonSerialized] private string _explicitFocusedResidentId;
        [NonSerialized] private float _beaconFade01;
        [NonSerialized] private float _urbanPulseWeight01 = 1f;
        [NonSerialized] private float _urbanPulsePhase;
        [NonSerialized] private Material _filamentMaterial;
        [NonSerialized] private readonly FilamentSlot[] _filamentSlots = new FilamentSlot[MaxFilamentSlots];

        // Dual-Tempo GPU-instanced traffic state (0 colliders, 0 child GameObjects)
        [NonSerialized] private Mesh _carMesh;
        [NonSerialized] private Mesh _lightStreakMesh;
        [NonSerialized] private Material _carMaterial;
        [NonSerialized] private Material _lightRibbonMaterial;
        [NonSerialized] private VehicleLane[] _lanes;
        [NonSerialized] private VehicleAgent[] _vehicles;
        [NonSerialized] private Matrix4x4[] _carMatrices;
        [NonSerialized] private Matrix4x4[] _headlightMatrices;
        [NonSerialized] private Matrix4x4[] _taillightMatrices;
        [NonSerialized] private MaterialPropertyBlock _carMpb;
        [NonSerialized] private MaterialPropertyBlock _headlightMpb;
        [NonSerialized] private MaterialPropertyBlock _taillightMpb;

        private void Awake()
        {
            if (Instance == null || Instance == this)
            {
                Instance = this;
            }

            InitializeFilamentPool();
            BroadcastGlobalUniforms();
        }

        private void OnEnable()
        {
            if (Instance == null)
            {
                Instance = this;
            }

            TryBind();
            BroadcastGlobalUniforms();
        }

        private void Start()
        {
            TryBind();
            EnsureTrafficInitialized();
            RebuildResidentLandmarkRegistry();
            EvaluateAutoSimulationTargets(true);
            BroadcastGlobalUniforms();
        }

        private void OnDisable()
        {
            Unbind();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            if (_carMaterial != null) Destroy(_carMaterial);
            if (_lightRibbonMaterial != null) Destroy(_lightRibbonMaterial);
            if (_filamentMaterial != null) Destroy(_filamentMaterial);

            for (int i = 0; i < _ownedMeshes.Count; i++)
            {
                if (_ownedMeshes[i] != null)
                {
                    Destroy(_ownedMeshes[i]);
                }
            }
            _ownedMeshes.Clear();
        }

        public void Configure(
            ICareHomeRuntimeService runtime,
            InfiniteWhiteCityRenderer cityRenderer,
            WardDioramaAssembler assembler,
            DioramaLightingController lightingController,
            DreamscapeTheaterController dreamscapeController = null,
            RoleplayController roleplayController = null)
        {
            Unbind();
            _runtime = runtime;
            if (cityRenderer != null) _cityRenderer = cityRenderer;
            if (assembler != null) _assembler = assembler;
            if (lightingController != null) _lightingController = lightingController;
            if (dreamscapeController != null) _dreamscapeController = dreamscapeController;
            if (roleplayController != null) _roleplayController = roleplayController;

            TryBind();
            EnsureTrafficInitialized();
            RebuildResidentLandmarkRegistry();
            EvaluateAutoSimulationTargets(true);
            BroadcastGlobalUniforms();
        }

        public void SetEmpathyBloomMode(EmpathyBloomMode mode, bool immediate = false)
        {
            bool changed = ActiveBloomMode != mode;
            ActiveBloomMode = mode;
            _showcaseFrozenTime = false;
            _dialogueWaveUntil = 0f;

            if (mode == EmpathyBloomMode.ShowcaseWarmBloom)
            {
                _targetWarmth01 = 1.00f;
                _targetRadiusMeters = DirectionAFullBloomRadiusMeters;
                _targetBloomOrigin = new Vector3(0f, 0f, 6.0f);
                if (_experienceMode != ExperienceMode.QoderDreamscape && (_dreamscapeController == null || !_dreamscapeController.IsActive))
                {
                    ClearFocusedLandmark();
                    _beaconFade01 = 0f;
                }
                TriggerEmpathyWavePulse(_targetBloomOrigin, 0.96f);
                if (immediate)
                {
                    // Calibrated so the organic rose-gold washi wavefront ring arcs directly across
                    // the V3.6 North Urban Canal (Z in [68, 88], X in [-90, +90] -> R ~ 84..118m from (0,6))!
                    _waveRingRadiusMeters = 104.0f;
                    _waveRingWidthMeters = 14.5f;
                    _waveRingIntensity01 = 0.96f;
                }
            }
            else if (mode == EmpathyBloomMode.ShowcaseCoolBaseline)
            {
                _targetWarmth01 = 0.00f;
                _targetRadiusMeters = BaselineRetractedRadiusMeters;
                _targetBloomOrigin = new Vector3(0f, 0f, 2.0f);
                _dialogueBoost01 = 0f;
                _waveRingIntensity01 = 0f;
            }
            else
            {
                EvaluateAutoSimulationTargets(immediate);
            }

            if (immediate)
            {
                CurrentEmpathyWarmth01 = _targetWarmth01;
                CurrentBloomRadiusMeters = _targetRadiusMeters;
                _bloomOrigin = _targetBloomOrigin;
            }

            BroadcastGlobalUniforms();
            if (changed || immediate)
            {
                OnEmpathyBloomStateChanged?.Invoke(ActiveBloomMode, CurrentEmpathyWarmth01, CurrentBloomRadiusMeters);
            }
        }

        public void SetUrbanPulseEnabled(bool enabled)
        {
            if (UrbanPulseEnabled == enabled)
            {
                return;
            }

            UrbanPulseEnabled = enabled;
            BroadcastGlobalUniforms();
            OnUrbanPulseChanged?.Invoke(enabled);
        }

        public void TriggerEmpathyWavePulse(Vector3 worldOrigin, float intensity01 = 1f)
        {
            _targetBloomOrigin = new Vector3(
                Mathf.Clamp(worldOrigin.x * 0.35f, -24f, 24f),
                0f,
                Mathf.Clamp(worldOrigin.z * 0.35f + 4f, -12f, 18f));
            _waveRingRadiusMeters = SanctuaryInnerRadiusMeters + 2.0f;
            _waveRingWidthMeters = 11.5f;
            _waveRingIntensity01 = Mathf.Clamp01(intensity01);
        }

        public void TriggerDialogueEmpathySpectacle(string residentAgentId, Vector3 worldOrigin, float intensity01 = 1f,
            bool focusLandmark = true, bool immediateWaveForCapture = false)
        {
            ResolveScenePeers();
            float intensity = Mathf.Clamp01(intensity01);
            _dialogueBoost01 = Mathf.Max(_dialogueBoost01, intensity);
            _dialogueWaveUntil = Time.unscaledTime + 6f;
            _dialogueOrigin = worldOrigin;
            if (focusLandmark) _dialogueOriginAgentId = residentAgentId;
            _targetWarmth01 = Mathf.Max(_targetWarmth01, Mathf.Lerp(.68f, 1f, intensity));
            _targetRadiusMeters = Mathf.Max(_targetRadiusMeters, Mathf.Lerp(260f, 320f, intensity));
            _targetBloomOrigin = new Vector3(worldOrigin.x, 0f, worldOrigin.z);
            _waveRingRadiusMeters = immediateWaveForCapture ? 104f : SanctuaryInnerRadiusMeters + 2f;
            _waveRingWidthMeters = 14f;
            _waveRingIntensity01 = intensity;
            if (immediateWaveForCapture)
            {
                CurrentEmpathyWarmth01 = _targetWarmth01;
                CurrentBloomRadiusMeters = _targetRadiusMeters;
                _bloomOrigin = _targetBloomOrigin;
            }
            if (focusLandmark) FocusPastLifeLandmark(residentAgentId, triggerWave: false);
            BroadcastGlobalUniforms();
        }

        public bool TryGetPastLifeLandmark(string agentId, out PastLifeLandmarkInfo info)
        {
            if (string.IsNullOrEmpty(agentId))
            {
                info = default;
                return false;
            }

            if (_residentLandmarks.TryGetValue(agentId, out info))
            {
                info = RefreshLandmarkWorldTransform(info);
                return true;
            }

            info = GetOrAssignPastLifeLandmark(agentId);
            return !string.IsNullOrEmpty(info.LandmarkId);
        }

        public PastLifeLandmarkInfo GetOrAssignPastLifeLandmark(
            string agentId,
            string residentName = null,
            string bioHintZh = null)
        {
            if (string.IsNullOrEmpty(agentId))
            {
                return default;
            }

            if (_residentLandmarks.TryGetValue(agentId, out PastLifeLandmarkInfo existing))
            {
                if (string.IsNullOrEmpty(existing.ResidentName) && !string.IsNullOrEmpty(residentName))
                {
                    existing = BuildLandmarkInfo(agentId, residentName, bioHintZh);
                    _residentLandmarks[agentId] = existing;
                }
                return RefreshLandmarkWorldTransform(existing);
            }

            PastLifeLandmarkInfo created = BuildLandmarkInfo(agentId, residentName, bioHintZh);
            _residentLandmarks[agentId] = created;
            _landmarkList.Add(created);
            return created;
        }

        public IReadOnlyList<PastLifeLandmarkInfo> GetAllLandmarks()
        {
            if (_landmarkList.Count == 0)
            {
                RebuildResidentLandmarkRegistry();
            }
            return _landmarkList;
        }

        public bool FocusPastLifeLandmark(string agentId, string landmarkId = null, bool triggerWave = true)
        {
            if (string.IsNullOrEmpty(agentId))
            {
                return false;
            }

            PastLifeLandmarkInfo info = GetOrAssignPastLifeLandmark(agentId);
            if (!string.IsNullOrEmpty(landmarkId)
                && !string.Equals(info.LandmarkId, landmarkId, StringComparison.OrdinalIgnoreCase))
            {
                info = BuildLandmarkInfoForExplicitId(agentId, info.ResidentName, landmarkId);
                _residentLandmarks[agentId] = info;
            }

            _explicitFocusedResidentId = agentId;
            _selectedResidentId = agentId;
            ActiveLandmarkAgentId = agentId;
            ActiveLandmarkId = info.LandmarkId;
            _beaconFade01 = Mathf.Max(_beaconFade01, 0.85f);

            if (triggerWave)
            {
                Vector3 suiteAnchor = ResolveResidentWindowWorldPos(agentId, out _, out _);
                TriggerEmpathyWavePulse(suiteAnchor, 0.95f);
            }

            UpdateBeaconsAndFilaments(0f, true);
            BroadcastGlobalUniforms();
            OnActiveLandmarkChanged?.Invoke(info, true);
            return true;
        }

        public void ClearFocusedLandmark()
        {
            bool hadActive = !string.IsNullOrEmpty(ActiveLandmarkAgentId);
            _explicitFocusedResidentId = null;
            _selectedResidentId = null;
            ActiveLandmarkAgentId = null;
            ActiveLandmarkId = null;
            if (hadActive)
            {
                OnActiveLandmarkChanged?.Invoke(default, false);
            }
        }

        /// <summary>
        /// Deterministic single-call showcase configurator for automated DX11 Play Mode verification captures
        /// (e.g. 12a Baseline Cool Isolation vs 12b Direction A Warm Watercolor Empathy Bloom, & 11 Dreamscape Beacons).
        /// </summary>
        public void ApplyDeterministicShowcaseState(
            EmpathyBloomMode mode,
            string featuredAgentId = null,
            float simTimeSec = 18.5f)
        {
            ResolveScenePeers();
            EnsureTrafficInitialized();
            RebuildResidentLandmarkRegistry();

            _showcaseFrozenTime = true;
            _deterministicTimeSec = simTimeSec;
            _urbanPulsePhase = simTimeSec * 1.35f;
            _urbanPulseWeight01 = UrbanPulseEnabled ? 1f : 0f;

            SetEmpathyBloomMode(mode, immediate: true);

            if (!string.IsNullOrEmpty(featuredAgentId))
            {
                _explicitFocusedResidentId = featuredAgentId;
                _selectedResidentId = featuredAgentId;
                PastLifeLandmarkInfo info = GetOrAssignPastLifeLandmark(featuredAgentId);
                ActiveLandmarkAgentId = featuredAgentId;
                ActiveLandmarkId = info.LandmarkId;
                _beaconFade01 = 1.0f;
            }
            else
            {
                // Keep 12a & 12b 100% pure Chromatic Empathy Bloom comparisons with zero stray roof memory arcs!
                ClearFocusedLandmark();
                _beaconFade01 = 0f;
            }

            UpdateTrafficTransforms(0f, deterministicOverride: true);
            UpdateBeaconsAndFilaments(0f, forceImmediate: true);
            BroadcastGlobalUniforms();
        }

        private void TryBind()
        {
            ResolveScenePeers();
            if (_subscribed)
            {
                return;
            }

            if (_runtime == null)
            {
                if (Time.unscaledTime < _nextBindTime) return;
                _nextBindTime = Time.unscaledTime + 2f;
                _runtime = WorldRuntimeLookup.Resolve();
            }

            if (_runtime == null || _runtime.Events == null)
            {
                return;
            }

            _runtime.Events.MetadataChanged += HandleMetadataChanged;
            _runtime.Events.RoomManifestLoaded += HandleRoomManifestLoaded;
            _runtime.Events.FrameUpdated += HandleFrameUpdated;
            _runtime.Events.ArmChanged += HandleArmChanged;
            _runtime.Events.AgentSelected += HandleAgentSelected;
            _runtime.Events.RoleplayDialogueResolved += HandleRoleplayDialogueResolved;
            _runtime.Events.ExperienceModeChanged += HandleExperienceModeChanged;
            _runtime.Events.DreamRibbonSelected += HandleDreamRibbonSelected;
            _subscribed = true;

            if (_dreamscapeController != null && _dreamscapeController.IsActive)
            {
                _experienceMode = ExperienceMode.QoderDreamscape;
            }
            else if (_roleplayController != null && _roleplayController.IsActive)
            {
                _experienceMode = ExperienceMode.EmbodiedRoleplay;
            }
        }

        private void Unbind()
        {
            if (!_subscribed)
            {
                return;
            }

            if (_runtime != null && _runtime.Events != null)
            {
                _runtime.Events.MetadataChanged -= HandleMetadataChanged;
                _runtime.Events.RoomManifestLoaded -= HandleRoomManifestLoaded;
                _runtime.Events.FrameUpdated -= HandleFrameUpdated;
                _runtime.Events.ArmChanged -= HandleArmChanged;
                _runtime.Events.AgentSelected -= HandleAgentSelected;
                _runtime.Events.RoleplayDialogueResolved -= HandleRoleplayDialogueResolved;
                _runtime.Events.ExperienceModeChanged -= HandleExperienceModeChanged;
                _runtime.Events.DreamRibbonSelected -= HandleDreamRibbonSelected;
            }

            _subscribed = false;
        }

        private void ResolveScenePeers()
        {
            if (_peersResolved && _cityRenderer && _assembler && _cameraController && _lightingController &&
                _dreamscapeController && _roleplayController) return;
            if (Time.unscaledTime < _nextPeerLookupTime) return;
            _nextPeerLookupTime = Time.unscaledTime + 2f;
            if (_cityRenderer == null)
            {
                _cityRenderer = GetComponent<InfiniteWhiteCityRenderer>() ?? FindObjectOfType<InfiniteWhiteCityRenderer>();
            }
            if (_assembler == null)
            {
                _assembler = FindObjectOfType<WardDioramaAssembler>();
            }
            if (_cameraController == null)
            {
                _cameraController = FindObjectOfType<DioramaCameraController>();
            }
            if (_lightingController == null)
            {
                _lightingController = FindObjectOfType<DioramaLightingController>();
            }
            if (_dreamscapeController == null)
            {
                _dreamscapeController = FindObjectOfType<DreamscapeTheaterController>();
            }
            if (_roleplayController == null)
            {
                _roleplayController = FindObjectOfType<RoleplayController>();
            }
            if (!_cameraController && !_fallbackCamera) _fallbackCamera = Camera.main;
            _peersResolved = _cityRenderer && _assembler && _cameraController && _lightingController &&
                _dreamscapeController && _roleplayController;
        }

        private void HandleMetadataChanged(TraceMetadataDto _)
        {
            RebuildResidentLandmarkRegistry();
            EvaluateAutoSimulationTargets(false);
        }

        private void HandleRoomManifestLoaded(RoomManifestDto _)
        {
            RebuildResidentLandmarkRegistry();
        }

        private void HandleArmChanged(string _)
        {
            _dialogueBoost01 = 0f;
            _dialogueWaveUntil = 0f;
            if (ActiveBloomMode == EmpathyBloomMode.AutoSimulation)
            {
                EvaluateAutoSimulationTargets(false);
                if (_targetWarmth01 > 0.45f)
                {
                    TriggerEmpathyWavePulse(new Vector3(0f, 0f, 5f), 0.78f);
                }
            }
        }

        private void HandleFrameUpdated(SimulationFrameDto frame)
        {
            if (frame == null)
            {
                return;
            }

            if (ActiveBloomMode == EmpathyBloomMode.AutoSimulation)
            {
                EvaluateFrameEmpathyTargets(frame, false);
            }
        }

        private void HandleAgentSelected(string agentId)
        {
            if (string.IsNullOrEmpty(agentId))
            {
                _selectedResidentId = null;
                if (string.IsNullOrEmpty(_explicitFocusedResidentId) && _experienceMode != ExperienceMode.QoderDreamscape)
                {
                    ActiveLandmarkAgentId = null;
                    ActiveLandmarkId = null;
                    OnActiveLandmarkChanged?.Invoke(default, false);
                }
                return;
            }

            if (!IsResidentAgentId(agentId))
            {
                return;
            }

            _selectedResidentId = agentId;
            _explicitFocusedResidentId = null;
            PastLifeLandmarkInfo info = GetOrAssignPastLifeLandmark(agentId);
            ActiveLandmarkAgentId = agentId;
            ActiveLandmarkId = info.LandmarkId;
            OnActiveLandmarkChanged?.Invoke(info, true);
        }

        private void HandleDreamRibbonSelected(DreamRibbonNodeDto node)
        {
            if (node == null || string.IsNullOrEmpty(node.agent_id))
            {
                return;
            }

            _selectedResidentId = node.agent_id;
            PastLifeLandmarkInfo info = GetOrAssignPastLifeLandmark(node.agent_id, node.agent_name);
            ActiveLandmarkAgentId = node.agent_id;
            ActiveLandmarkId = info.LandmarkId;
            TriggerEmpathyWavePulse(ResolveResidentWindowWorldPos(node.agent_id, out _, out _), 0.85f);
            OnActiveLandmarkChanged?.Invoke(info, true);
        }

        private void HandleRoleplayDialogueResolved(RoleplayDialogueOutcomeDto outcome)
        {
            if (outcome == null || (GameplayDialogueController.Instance && GameplayDialogueController.Instance.IsSubmittingChoice))
            {
                return;
            }

            if (outcome.style == CaregiverDialogueStyle.PatientReminisce || outcome.mood_delta > 0.005)
            {
                _dialogueBoost01 = Mathf.Clamp01(_dialogueBoost01 + 0.34f);
                if (!string.IsNullOrEmpty(outcome.resident_agent_id))
                {
                    _selectedResidentId = outcome.resident_agent_id;
                    PastLifeLandmarkInfo info = GetOrAssignPastLifeLandmark(outcome.resident_agent_id, outcome.resident_name);
                    ActiveLandmarkAgentId = outcome.resident_agent_id;
                    ActiveLandmarkId = info.LandmarkId;
                    TriggerEmpathyWavePulse(ResolveResidentWindowWorldPos(outcome.resident_agent_id, out _, out _), 1.0f);
                    OnActiveLandmarkChanged?.Invoke(info, true);
                }
                else
                {
                    TriggerEmpathyWavePulse(new Vector3(0f, 0f, 6f), 0.9f);
                }
            }
            else
            {
                _dialogueBoost01 = Mathf.Max(0f, _dialogueBoost01 - 0.18f);
            }
        }

        private void HandleExperienceModeChanged(ExperienceMode mode)
        {
            _experienceMode = mode;
            if (mode == ExperienceMode.QoderDreamscape && string.IsNullOrEmpty(_selectedResidentId))
            {
                _selectedResidentId = "RES_01";
                PastLifeLandmarkInfo info = GetOrAssignPastLifeLandmark("RES_01");
                ActiveLandmarkAgentId = "RES_01";
                ActiveLandmarkId = info.LandmarkId;
            }
        }

        private void EvaluateAutoSimulationTargets(bool immediate)
        {
            SimulationFrameDto frame = _runtime?.CurrentFrame;
            if (frame != null)
            {
                EvaluateFrameEmpathyTargets(frame, immediate);
                return;
            }

            // Default serene Chromatic Sanctuary contrast (pure ivory city trees) until Empathy Bloom pulses or ShowcaseWarmBloom engages
            _targetWarmth01 = 0.14f;
            _targetRadiusMeters = 104.0f;
            _targetBloomOrigin = new Vector3(0f, 0f, 5.0f);
            if (immediate)
            {
                CurrentEmpathyWarmth01 = _targetWarmth01;
                CurrentBloomRadiusMeters = _targetRadiusMeters;
                _bloomOrigin = _targetBloomOrigin;
            }
        }

        private void EvaluateFrameEmpathyTargets(SimulationFrameDto frame, bool immediate)
        {
            string arm = frame.arm_id ?? ArmId.DirectionA_Full;
            bool isBaseline = string.Equals(arm, ArmId.Baseline, StringComparison.OrdinalIgnoreCase);
            bool isNoCueCard = string.Equals(arm, ArmId.Ablation_NoCueCard, StringComparison.OrdinalIgnoreCase);

            if (isBaseline)
            {
                _targetWarmth01 = Mathf.Clamp01(_dialogueBoost01 * 0.42f);
                _targetRadiusMeters = Mathf.Lerp(BaselineRetractedRadiusMeters, 136f, _dialogueBoost01);
            }
            else
            {
                float meanLoneliness = frame.kpis != null ? Mathf.Clamp01((float)frame.kpis.mean_loneliness) : 0.26f;
                float commMin = frame.kpis != null ? (float)frame.kpis.effective_comm_min_per_resident_day : 14f;
                float commScore = Mathf.Clamp01(commMin / 22f);
                float comfortScore = Mathf.Clamp01(1.0f - (meanLoneliness - 0.16f) / 0.44f);
                float empathyScore = Mathf.Clamp01(0.55f * comfortScore + 0.45f * commScore);

                // Preserve pure-ivory Chromatic Sanctuary Law during standard day/night/rain views,
                // surging outward across the canal during live caregiving empathy pulses!
                if (isNoCueCard)
                {
                    _targetWarmth01 = Mathf.Clamp01(0.08f + 0.10f * empathyScore + _dialogueBoost01 * 0.65f);
                    _targetRadiusMeters = Mathf.Lerp(98f, 205f, Mathf.Clamp01(0.25f * empathyScore + _dialogueBoost01));
                }
                else
                {
                    _targetWarmth01 = Mathf.Clamp01(0.14f + 0.14f * empathyScore + _dialogueBoost01 * 0.78f);
                    _targetRadiusMeters = Mathf.Lerp(112f, DirectionAFullBloomRadiusMeters, Mathf.Clamp01(0.20f * empathyScore + _dialogueBoost01));
                }

                if (_experienceMode == ExperienceMode.QoderDreamscape)
                {
                    _targetWarmth01 = Mathf.Max(_targetWarmth01, 0.22f);
                    _targetRadiusMeters = Mathf.Max(_targetRadiusMeters, 132f);
                }
            }

            if (frame.events != null && frame.tick != _lastProcessedEventTick)
            {
                _lastProcessedEventTick = frame.tick;
                for (int i = 0; i < frame.events.Length; i++)
                {
                    SimulationEventDto ev = frame.events[i];
                    if (ev == null) continue;
                    if (ev.type == Core.EventType.cue_card_used
                        || ev.type == Core.EventType.rtc_resolved
                        || ev.type == Core.EventType.dream_consolidated)
                    {
                        if (!isBaseline && _waveRingIntensity01 < 0.25f)
                        {
                            Vector3 evPos = ResolveRoomCenterWorldPos(ev.room_id, ev.floor_index);
                            TriggerEmpathyWavePulse(evPos, 0.82f);
                        }
                        break;
                    }
                }
            }

            if (immediate)
            {
                CurrentEmpathyWarmth01 = _targetWarmth01;
                CurrentBloomRadiusMeters = _targetRadiusMeters;
                _bloomOrigin = _targetBloomOrigin;
            }
        }

        private void LateUpdate()
        {
            if (!_subscribed)
            {
                TryBind();
            }

            ResolveScenePeers();
            EnsureTrafficInitialized();

            float dt = _showcaseFrozenTime ? 0f : Mathf.Min(0.1f, Time.unscaledDeltaTime);

            if (!_showcaseFrozenTime)
            {
                _dialogueBoost01 = Mathf.MoveTowards(_dialogueBoost01, 0f, dt * 0.045f);
                float lerpRate = 1f - Mathf.Exp(-2.6f * dt);
                bool dialogueWave = Time.unscaledTime < _dialogueWaveUntil;
                if (!dialogueWave && _dialogueWaveUntil > 0f)
                {
                    _dialogueWaveUntil = 0f;
                    if (ActiveBloomMode == EmpathyBloomMode.AutoSimulation) EvaluateAutoSimulationTargets(false);
                }
                float warmth = dialogueWave ? Mathf.Max(.86f, _targetWarmth01) : _targetWarmth01;
                float radius = dialogueWave ? Mathf.Max(260f, _targetRadiusMeters) : _targetRadiusMeters;
                CurrentEmpathyWarmth01 = Mathf.Lerp(CurrentEmpathyWarmth01, warmth, lerpRate);
                CurrentBloomRadiusMeters = Mathf.Lerp(CurrentBloomRadiusMeters, radius, lerpRate);
                Vector3 bloomOrigin = dialogueWave ? new Vector3(_dialogueOrigin.x, 0f, _dialogueOrigin.z) : _targetBloomOrigin;
                _bloomOrigin = Vector3.Lerp(_bloomOrigin, bloomOrigin, lerpRate);

                if (_waveRingIntensity01 > 0.002f)
                {
                    float maxWaveR = Mathf.Max(140f, CurrentBloomRadiusMeters + 24f);
                    _waveRingRadiusMeters += dt * (dialogueWave ? 57f : 36f);
                    float progress = Mathf.InverseLerp(SanctuaryInnerRadiusMeters, maxWaveR, _waveRingRadiusMeters);
                    _waveRingIntensity01 = Mathf.MoveTowards(_waveRingIntensity01, 0f, dt * (dialogueWave ? .085f + .13f * progress : .20f + .35f * progress));
                    if (_waveRingRadiusMeters >= maxWaveR)
                    {
                        _waveRingIntensity01 = 0f;
                    }
                }
                else if (ActiveBloomMode == EmpathyBloomMode.ShowcaseWarmBloom)
                {
                    // Gentle cyclic watercolor wave ripple in continuous live ShowcaseWarmBloom mode
                    float cycle = Mathf.Repeat(Time.unscaledTime * 0.16f, 1f);
                    _waveRingRadiusMeters = Mathf.Lerp(SanctuaryInnerRadiusMeters + 6f, 308f, cycle);
                    _waveRingIntensity01 = Mathf.Sin(cycle * Mathf.PI) * 0.76f;
                }

                float targetPulse = UrbanPulseEnabled ? 1f : 0f;
                _urbanPulseWeight01 = Mathf.MoveTowards(_urbanPulseWeight01, targetPulse, dt * 3.2f);
                float tempoFactor = Mathf.Lerp(1.16f, 0.86f, CurrentEmpathyWarmth01);
                _urbanPulsePhase += dt * 1.45f * tempoFactor * _urbanPulseWeight01;
            }

            UpdateTrafficTransforms(dt, _showcaseFrozenTime);
            UpdateBeaconsAndFilaments(dt, _showcaseFrozenTime);
            BroadcastGlobalUniforms();
            SubmitTrafficAndFilaments();
        }

        private void BroadcastGlobalUniforms()
        {
            float tempoFactor = Mathf.Lerp(1.16f, 0.86f, CurrentEmpathyWarmth01) * _urbanPulseWeight01;

            Shader.SetGlobalVector(
                EmpathyBloomOriginId,
                new Vector4(_bloomOrigin.x, _bloomOrigin.y, _bloomOrigin.z, SanctuaryInnerRadiusMeters));
            Shader.SetGlobalFloat(EmpathyBloomRadiusId, CurrentBloomRadiusMeters);
            Shader.SetGlobalFloat(EmpathyWarmthId, CurrentEmpathyWarmth01);
            Shader.SetGlobalVector(
                EmpathyWaveParamsId,
                new Vector4(_waveRingRadiusMeters, _waveRingWidthMeters, _waveRingIntensity01, tempoFactor));

            // Locked Linear RGB Sakura-Rose Blush (#F4B8C4) & Ginkgo-Honey Gold (#F2C464) watercolor palettes
            Shader.SetGlobalVector(EmpathyPaletteAId, new Vector4(0.905f, 0.479f, 0.552f, 1.0f));
            Shader.SetGlobalVector(EmpathyPaletteBId, new Vector4(0.888f, 0.552f, 0.127f, 1.0f));

            Shader.SetGlobalFloat(UrbanPulseId, _urbanPulseWeight01);
            Shader.SetGlobalFloat(UrbanPulsePhaseId, _urbanPulsePhase);

            // Active Past-Life Landmark Beacon uniforms
            bool dreamMulti = _experienceMode == ExperienceMode.QoderDreamscape
                || (_dreamscapeController != null && _dreamscapeController.IsActive);
            string focusAgent = ResolvePrimaryLandmarkAgentId(dreamMulti);

            if (_beaconFade01 > 0.005f && !string.IsNullOrEmpty(focusAgent)
                && TryGetPastLifeLandmark(focusAgent, out PastLifeLandmarkInfo info))
            {
                float timeVal = _showcaseFrozenTime ? _deterministicTimeSec : Time.unscaledTime;
                float pulse = 0.88f + 0.12f * Mathf.Sin(timeVal * 2.4f);
                float intensity = _beaconFade01 * (dreamMulti ? 1.35f : 1.15f) * pulse;
                float topY = info.WorldPosition.y + Mathf.Max(3.0f, info.HeightMeters);

                Shader.SetGlobalVector(
                    LandmarkBeaconPosId,
                    new Vector4(info.WorldPosition.x, info.WorldPosition.y, info.WorldPosition.z, Mathf.Max(6f, info.FootprintRadiusMeters)));
                Shader.SetGlobalVector(
                    LandmarkBeaconColorId,
                    new Vector4(2.15f, 1.14f, 0.32f, 1.0f)); // Rich 2700K HDR amber
                Shader.SetGlobalVector(
                    LandmarkBeaconParamsId,
                    new Vector4(intensity, topY, timeVal * 2.2f, dreamMulti ? 1.0f : 0.0f));
            }
            else
            {
                Shader.SetGlobalVector(LandmarkBeaconPosId, Vector4.zero);
                Shader.SetGlobalVector(LandmarkBeaconColorId, new Vector4(2.15f, 1.14f, 0.32f, 0.0f));
                Shader.SetGlobalVector(LandmarkBeaconParamsId, Vector4.zero);
            }
        }

        // =====================================================================
        // PAST-LIFE LANDMARK REGISTRY & GOSSAMER MEMORY FILAMENTS (ZERO COLLIDERS)
        // =====================================================================

        private void InitializeFilamentPool()
        {
            for (int i = 0; i < MaxFilamentSlots; i++)
            {
                var arcMesh = new Mesh { name = "QingHe_PastLifeMemoryFilament_" + i };
                arcMesh.MarkDynamic();
                var haloMesh = new Mesh { name = "QingHe_LandmarkCrownHalo_" + i };
                haloMesh.MarkDynamic();
                _ownedMeshes.Add(arcMesh);
                _ownedMeshes.Add(haloMesh);

                _filamentSlots[i] = new FilamentSlot
                {
                    ArcMesh = arcMesh,
                    CrownHaloMesh = haloMesh,
                    Props = new MaterialPropertyBlock(),
                    LastStart = new Vector3(9999f, 9999f, 9999f),
                    LastEnd = new Vector3(9999f, 9999f, 9999f)
                };
            }
        }

        private void EnsureFilamentMaterial()
        {
            if (_filamentMaterial != null)
            {
                return;
            }

            WardAssetLibrary lib = _cityRenderer != null && _cityRenderer.BoundAssets != null
                ? _cityRenderer.BoundAssets
                : FindObjectOfType<WardAssetLibrary>();
            Shader shader = lib != null ? lib.DreamRibbonShader : Shader.Find("QingHe/DreamRibbon");
            _filamentMaterial = new Material(shader != null && shader.isSupported ? shader : Shader.Find("Sprites/Default"))
            {
                enableInstancing = true
            };
            if (_filamentMaterial.HasProperty(IntensityPropId))
            {
                _filamentMaterial.SetFloat(IntensityPropId, 1.15f);
            }
        }

        private void RebuildResidentLandmarkRegistry()
        {
            _residentLandmarks.Clear();
            _landmarkList.Clear();

            AgentStaticDto[] agents = _runtime?.Metadata?.agents_static;
            if (agents != null && agents.Length > 0)
            {
                for (int i = 0; i < agents.Length; i++)
                {
                    AgentStaticDto a = agents[i];
                    if (a == null || a.role != Role.resident || string.IsNullOrEmpty(a.agent_id))
                    {
                        continue;
                    }

                    string bio = a.cue_card?.biographical_anchors != null && a.cue_card.biographical_anchors.Length > 0
                        ? string.Join(" ", a.cue_card.biographical_anchors)
                        : null;
                    PastLifeLandmarkInfo info = BuildLandmarkInfo(a.agent_id, a.name, bio);
                    _residentLandmarks[a.agent_id] = info;
                    _landmarkList.Add(info);
                }
            }

            // Guarantee all 30 thesis resident slots RES_01..RES_30 are always populated deterministically
            for (int r = 1; r <= 30; r++)
            {
                string id = $"RES_{r:00}";
                if (!_residentLandmarks.ContainsKey(id))
                {
                    PastLifeLandmarkInfo info = BuildLandmarkInfo(id, null, null);
                    _residentLandmarks[id] = info;
                    _landmarkList.Add(info);
                }
            }
        }

        private PastLifeLandmarkInfo BuildLandmarkInfo(string agentId, string residentName, string bioHintZh)
        {
            CanonicalLandmarkTemplate tpl = SelectCanonicalTemplate(agentId, residentName, bioHintZh);
            return CreateLandmarkFromTemplate(agentId, residentName, tpl);
        }

        private PastLifeLandmarkInfo BuildLandmarkInfoForExplicitId(string agentId, string residentName, string landmarkId)
        {
            for (int i = 0; i < SentinelTemplates.Length; i++)
            {
                if (string.Equals(SentinelTemplates[i].LandmarkId, landmarkId, StringComparison.OrdinalIgnoreCase))
                {
                    return CreateLandmarkFromTemplate(agentId, residentName, SentinelTemplates[i]);
                }
            }

            for (int i = 0; i < CohortTemplates.Length; i++)
            {
                if (string.Equals(CohortTemplates[i].LandmarkId, landmarkId, StringComparison.OrdinalIgnoreCase))
                {
                    return CreateLandmarkFromTemplate(agentId, residentName, CohortTemplates[i]);
                }
            }

            CanonicalLandmarkTemplate fallback = SelectCanonicalTemplate(agentId, residentName, null);
            return CreateLandmarkFromTemplate(agentId, residentName, fallback);
        }

        private PastLifeLandmarkInfo CreateLandmarkFromTemplate(
            string agentId,
            string residentName,
            CanonicalLandmarkTemplate tpl)
        {
            Vector3 worldPos = tpl.FallbackPos;
            float height = tpl.FallbackHeight;
            float radius = tpl.FallbackRadius;
            string archKey = tpl.ArchetypeKey;

            if (_cityRenderer != null && _cityRenderer.TryGetPlacedLandmark(tpl.LandmarkId, out PlacedLandmarkRecord placed))
            {
                worldPos = placed.WorldPosition;
                height = placed.HeightMeters;
                radius = placed.FootprintRadiusMeters;
                archKey = placed.ArchetypeKey;
            }

            string badge = $"城市旧日印记 · {tpl.TitleZh}（{tpl.SubtitleZh}）";
            return new PastLifeLandmarkInfo(
                agentId,
                residentName ?? agentId,
                tpl.LandmarkId,
                tpl.TitleZh,
                tpl.SubtitleZh,
                badge,
                archKey,
                worldPos,
                height,
                radius);
        }

        private PastLifeLandmarkInfo RefreshLandmarkWorldTransform(PastLifeLandmarkInfo info)
        {
            if (_cityRenderer != null
                && !string.IsNullOrEmpty(info.LandmarkId)
                && _cityRenderer.TryGetPlacedLandmark(info.LandmarkId, out PlacedLandmarkRecord placed))
            {
                return new PastLifeLandmarkInfo(
                    info.AgentId,
                    info.ResidentName,
                    info.LandmarkId,
                    info.TitleZh,
                    info.SubtitleZh,
                    info.BadgeLineZh,
                    placed.ArchetypeKey,
                    placed.WorldPosition,
                    placed.HeightMeters,
                    placed.FootprintRadiusMeters);
            }

            return info;
        }

        private static CanonicalLandmarkTemplate SelectCanonicalTemplate(
            string agentId,
            string residentName,
            string bioHintZh)
        {
            string upper = (agentId ?? string.Empty).Trim().ToUpperInvariant();
            if (upper == "RES_01") return SentinelTemplates[0];
            if (upper == "RES_02") return SentinelTemplates[1];
            if (upper == "RES_03") return SentinelTemplates[2];
            if (upper == "RES_04") return SentinelTemplates[3];
            if (upper == "RES_06") return SentinelTemplates[4];
            if (upper == "RES_07") return SentinelTemplates[5];

            if (!string.IsNullOrEmpty(residentName))
            {
                if (residentName.StartsWith("张阿姨", StringComparison.Ordinal)) return SentinelTemplates[0];
                if (residentName.StartsWith("李大爷", StringComparison.Ordinal)) return SentinelTemplates[1];
                if (residentName.StartsWith("王奶奶", StringComparison.Ordinal)) return SentinelTemplates[2];
                if (residentName.StartsWith("赵伯伯", StringComparison.Ordinal)) return SentinelTemplates[3];
                if (residentName.StartsWith("刘爷爷", StringComparison.Ordinal)) return SentinelTemplates[4];
                if (residentName.StartsWith("周奶奶", StringComparison.Ordinal)) return SentinelTemplates[5];
                if (residentName.StartsWith("陈婆婆", StringComparison.Ordinal) || residentName.StartsWith("陈阿姨", StringComparison.Ordinal))
                    return CohortTemplates[0];
                if (residentName.StartsWith("吴大爷", StringComparison.Ordinal) || residentName.StartsWith("吴伯伯", StringComparison.Ordinal))
                    return CohortTemplates[1];
                if (residentName.StartsWith("孙婆婆", StringComparison.Ordinal) || residentName.StartsWith("孙阿姨", StringComparison.Ordinal))
                    return CohortTemplates[2];
                if (residentName.StartsWith("钱爷爷", StringComparison.Ordinal))
                    return CohortTemplates[3];
            }

            if (!string.IsNullOrEmpty(bioHintZh))
            {
                if (bioHintZh.Contains("语文") || bioHintZh.Contains("小学")) return SentinelTemplates[0];
                if (bioHintZh.Contains("铁路") || bioHintZh.Contains("工程师")) return SentinelTemplates[1];
                if (bioHintZh.Contains("纺织") || bioHintZh.Contains("工科")) return SentinelTemplates[2];
                if (bioHintZh.Contains("象棋") || bioHintZh.Contains("长跑")) return SentinelTemplates[3];
                if (bioHintZh.Contains("木工") || bioHintZh.Contains("榫卯")) return SentinelTemplates[4];
                if (bioHintZh.Contains("音乐") || bioHintZh.Contains("手风琴")) return SentinelTemplates[5];
                if (bioHintZh.Contains("护士") || bioHintZh.Contains("医院")) return CohortTemplates[0];
                if (bioHintZh.Contains("农机") || bioHintZh.Contains("天气")) return CohortTemplates[1];
                if (bioHintZh.Contains("书店") || bioHintZh.Contains("读书")) return CohortTemplates[2];
                if (bioHintZh.Contains("数学") || bioHintZh.Contains("教研")) return CohortTemplates[3];
            }

            int num = ParseResidentNumber(upper);
            return CohortTemplates[Mathf.Abs(num) % CohortTemplates.Length];
        }

        private static int ParseResidentNumber(string upperAgentId)
        {
            if (upperAgentId.StartsWith("RES_", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(upperAgentId.AsSpan(4), out int n) && n > 0)
            {
                return n - 1;
            }

            int hash = 17;
            for (int i = 0; i < upperAgentId.Length; i++)
            {
                hash = hash * 31 + char.ToUpperInvariant(upperAgentId[i]);
            }
            return hash & 0x7FFFFFFF;
        }

        private static bool IsResidentAgentId(string agentId)
        {
            return !string.IsNullOrEmpty(agentId)
                && agentId.StartsWith("RES_", StringComparison.OrdinalIgnoreCase);
        }

        private string ResolvePrimaryLandmarkAgentId(bool dreamMulti)
        {
            if (!string.IsNullOrEmpty(_explicitFocusedResidentId))
            {
                return _explicitFocusedResidentId;
            }
            if (!string.IsNullOrEmpty(_selectedResidentId))
            {
                return _selectedResidentId;
            }
            if (_roleplayController != null
                && _roleplayController.IsActive
                && IsResidentAgentId(_roleplayController.NearbyResidentId))
            {
                return _roleplayController.NearbyResidentId;
            }
            if (dreamMulti)
            {
                return "RES_01";
            }
            return null;
        }

        private static bool IsSentinelId(string id)
        {
            for (int i = 0; i < SentinelIds.Length; i++)
                if (string.Equals(id, SentinelIds[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private float ComputeFilamentCameraVisibility(bool dreamMulti)
        {
            if (_roleplayController != null && _roleplayController.IsActive)
            {
                return _roleplayController.IsInExteriorPark && !string.IsNullOrEmpty(_explicitFocusedResidentId) ? .86f : 0f;
            }

            if (!dreamMulti && _assembler != null && _assembler.ActiveViewMode != FloorViewMode.FullBuilding)
            {
                // Suppress exterior sky-filaments during SoloFloor / StackedCutaway indoor room inspections (e.g. Shot 04, 05, 07)
                return 0f;
            }

            Camera cam = _cameraController != null ? _cameraController.ControlledCamera : _fallbackCamera;
            if (cam != null && cam.orthographic && !dreamMulti)
            {
                // Smoothly fade filaments to 0 when zoomed closely onto individual bedrooms/suites (orthoSize < 18m)
                return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(14.5f, 22.0f, cam.orthographicSize));
            }

            return 1f;
        }

        private void UpdateBeaconsAndFilaments(float dt, bool forceImmediate)
        {
            bool dreamMulti = _experienceMode == ExperienceMode.QoderDreamscape
                || (_dreamscapeController != null && _dreamscapeController.IsActive);
            string primaryAgent = ResolvePrimaryLandmarkAgentId(dreamMulti);
            bool shouldShow = !string.IsNullOrEmpty(primaryAgent) || dreamMulti;

            float targetFade = shouldShow ? 1f : 0f;
            _beaconFade01 = forceImmediate
                ? targetFade
                : Mathf.MoveTowards(_beaconFade01, targetFade, dt * 2.2f);

            for (int i = 0; i < MaxFilamentSlots; i++)
            {
                _filamentSlots[i].Active = false;
            }

            if (_cityRenderer != null)
            {
                _cityRenderer.ClearAllLandmarkBeacons();
            }

            if (_beaconFade01 <= 0.004f)
            {
                return;
            }

            ActiveLandmarkAgentId = primaryAgent;
            float timeVal = _showcaseFrozenTime ? _deterministicTimeSec : Time.unscaledTime;
            float gentlePulse = 0.90f + 0.10f * Mathf.Sin(timeVal * 2.5f);
            float filamentCamVis = ComputeFilamentCameraVisibility(dreamMulti);

            if (dreamMulti)
            {
                // In V4.0 Qoder Dreamscape, all 6 sentinel Past-Life Landmarks glow across the white city
                // with delicate gossamer golden memory threads arching over the reflective canal!
                int slotCursor = 0;
                for (int s = 0; s < SentinelIds.Length && slotCursor < MaxFilamentSlots; s++)
                {
                    string sid = SentinelIds[s];
                    if (!TryGetPastLifeLandmark(sid, out PastLifeLandmarkInfo lm))
                    {
                        continue;
                    }

                    bool isPrimary = string.Equals(sid, primaryAgent, StringComparison.OrdinalIgnoreCase);
                    if (isPrimary)
                    {
                        ActiveLandmarkId = lm.LandmarkId;
                    }

                    float beaconBoost = _beaconFade01 * (isPrimary ? 1.85f : 0.62f) * gentlePulse;
                    _cityRenderer?.SetLandmarkBeaconIntensity(lm.LandmarkId, beaconBoost);

                    Vector3 suiteWin = ResolveResidentWindowWorldPos(sid, out _, out Vector3 outwardDir);
                    Vector3 crown = lm.WorldPosition + Vector3.up * Mathf.Max(2.6f, lm.HeightMeters * 0.96f);
                    float threadAlpha = (isPrimary ? 0.86f : 0.26f) * _beaconFade01 * filamentCamVis;
                    ConfigureFilamentSlot(
                        _filamentSlots[slotCursor++],
                        suiteWin,
                        crown,
                        outwardDir,
                        Mathf.Max(5.5f, lm.FootprintRadiusMeters * 0.70f),
                        threadAlpha,
                        isPrimary);
                }

                // If user selected a non-sentinel resident during Dreamscape, render their filament too
                if (!string.IsNullOrEmpty(primaryAgent)
                    && !IsSentinelId(primaryAgent)
                    && slotCursor < MaxFilamentSlots
                    && TryGetPastLifeLandmark(primaryAgent, out PastLifeLandmarkInfo extraLm))
                {
                    ActiveLandmarkId = extraLm.LandmarkId;
                    _cityRenderer?.SetLandmarkBeaconIntensity(extraLm.LandmarkId, 1.85f * _beaconFade01 * gentlePulse);
                    Vector3 suiteWin = ResolveResidentWindowWorldPos(primaryAgent, out _, out Vector3 outwardDir);
                    Vector3 crown = extraLm.WorldPosition + Vector3.up * Mathf.Max(2.6f, extraLm.HeightMeters * 0.96f);
                    ConfigureFilamentSlot(
                        _filamentSlots[slotCursor],
                        suiteWin,
                        crown,
                        outwardDir,
                        Mathf.Max(5.5f, extraLm.FootprintRadiusMeters * 0.70f),
                        0.86f * _beaconFade01 * filamentCamVis,
                        true);
                }
            }
            else if (!string.IsNullOrEmpty(primaryAgent)
                     && TryGetPastLifeLandmark(primaryAgent, out PastLifeLandmarkInfo primaryLm))
            {
                ActiveLandmarkId = primaryLm.LandmarkId;
                _cityRenderer?.SetLandmarkBeaconIntensity(primaryLm.LandmarkId, 1.75f * _beaconFade01 * gentlePulse);

                if (filamentCamVis > 0.01f)
                {
                    Vector3 suiteWin;
                    Vector3 outwardDir;
                    if (_roleplayController && _roleplayController.IsActive && _roleplayController.IsInExteriorPark &&
                        string.Equals(primaryAgent, _dialogueOriginAgentId, StringComparison.OrdinalIgnoreCase))
                    {
                        suiteWin = _dialogueOrigin + Vector3.up * 1.25f;
                        outwardDir = Vector3.forward;
                    }
                    else suiteWin = ResolveResidentWindowWorldPos(primaryAgent, out _, out outwardDir);
                    Vector3 crown = primaryLm.WorldPosition + Vector3.up * Mathf.Max(2.6f, primaryLm.HeightMeters * 0.96f);
                    ConfigureFilamentSlot(
                        _filamentSlots[0],
                        suiteWin,
                        crown,
                        outwardDir,
                        Mathf.Max(5.5f, primaryLm.FootprintRadiusMeters * 0.70f),
                        0.84f * _beaconFade01 * filamentCamVis,
                        true);
                }
            }
        }

        private void ConfigureFilamentSlot(
            FilamentSlot slot,
            Vector3 startWorld,
            Vector3 endWorld,
            Vector3 outwardDir,
            float haloRadius,
            float alphaWeight,
            bool isPrimary)
        {
            slot.Active = alphaWeight > 0.01f;
            slot.AlphaWeight = alphaWeight;
            slot.DrawHalo = isPrimary;
            if (!slot.Active)
            {
                return;
            }

            if ((startWorld - slot.LastStart).sqrMagnitude > 0.01f
                || (endWorld - slot.LastEnd).sqrMagnitude > 0.01f
                || (outwardDir - slot.LastOutward).sqrMagnitude > 0.01f
                || slot.ArcMesh.vertexCount == 0)
            {
                slot.LastStart = startWorld;
                slot.LastEnd = endWorld;
                slot.LastOutward = outwardDir;
                // Slimmed gossamer calligraphy silk (~0.62x Round 1 width so converging arcs stay delicate)
                RebuildGossamerArcMesh(slot, startWorld, endWorld, outwardDir, isPrimary ? 0.22f : 0.125f);
                if (isPrimary)
                {
                    RebuildCrownHaloMesh(slot, endWorld + Vector3.up * 0.42f, haloRadius, 0.17f);
                }
            }

            Color primaryGold = isPrimary
                ? new Color(1.42f, 0.98f, 0.38f, alphaWeight)
                : new Color(1.10f, 0.76f, 0.30f, alphaWeight);
            Color secondaryIvory = isPrimary
                ? new Color(1.86f, 1.48f, 0.86f, alphaWeight)
                : new Color(1.38f, 1.08f, 0.62f, alphaWeight);
            slot.Props.Clear();
            slot.Props.SetColor(ColorPropId, primaryGold);
            slot.Props.SetColor(SecondaryColorPropId, secondaryIvory);
            slot.Props.SetFloat(HighlightPulsePropId, isPrimary ? 1.15f : 0.18f);
        }

        private static void RebuildGossamerArcMesh(
            FilamentSlot slot,
            Vector3 start,
            Vector3 end,
            Vector3 outwardDir,
            float maxRibbonWidth)
        {
            const int segments = 56;
            const int stride = 4;

            slot.Vertices.Clear();
            slot.Uvs.Clear();
            slot.Colors.Clear();
            slot.Triangles.Clear();

            Vector3 span = end - start;
            float horizDist = new Vector2(span.x, span.z).magnitude;
            float apexBoost = Mathf.Clamp(13.0f + horizDist * 0.17f, 15.0f, 36.0f);
            Vector3 outNorm = outwardDir.sqrMagnitude > 0.01f ? outwardDir.normalized : Vector3.forward;

            // Outward-launching cubic Bezier control points ensure the filament rises cleanly OUTSIDE
            // the exterior window facade and arches over the roof without ever slicing indoor rooms!
            Vector3 p0 = start;
            Vector3 p1 = start + outNorm * 10.5f + Vector3.up * (apexBoost * 0.88f);
            Vector3 p2 = Vector3.Lerp(start, end, 0.68f) + Vector3.up * (apexBoost * 1.05f);
            Vector3 p3 = end;

            Vector3 EvalArc(float t)
            {
                float u = 1f - t;
                float tt = t * t;
                float uu = u * u;
                return (uu * u) * p0 + (3f * uu * t) * p1 + (3f * u * tt) * p2 + (tt * t) * p3;
            }

            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 center = EvalArc(t);
                Vector3 tangent = (EvalArc(Mathf.Min(1f, t + 0.008f)) - EvalArc(Mathf.Max(0f, t - 0.008f))).normalized;
                if (tangent.sqrMagnitude < 0.001f) tangent = Vector3.forward;

                Vector3 normal = Vector3.Cross(tangent, Vector3.up);
                if (normal.sqrMagnitude < 0.001f) normal = Vector3.right;
                normal = (Quaternion.AngleAxis(120f * t, tangent) * normal.normalized).normalized;

                float width = Mathf.Lerp(0.075f, maxRibbonWidth, Mathf.Sin(t * Mathf.PI));
                for (int strip = 0; strip < 2; strip++)
                {
                    Vector3 axis = strip == 0 ? normal : Vector3.Cross(tangent, normal).normalized;
                    Vector3 brush = axis * (0.5f * width);
                    int k = i * stride + strip * 2;

                    slot.Vertices.Add(center - brush);
                    slot.Vertices.Add(center + brush);
                    slot.Uvs.Add(new Vector2(t, 0f));
                    slot.Uvs.Add(new Vector2(t, 1f));
                    slot.Colors.Add(new Color32(255, 248, 232, 240));
                    slot.Colors.Add(new Color32(255, 248, 232, 240));

                    if (i < segments)
                    {
                        slot.Triangles.Add(k);
                        slot.Triangles.Add(k + 1);
                        slot.Triangles.Add(k + stride);
                        slot.Triangles.Add(k + stride);
                        slot.Triangles.Add(k + 1);
                        slot.Triangles.Add(k + stride + 1);
                    }
                }
            }

            slot.ArcMesh.Clear();
            slot.ArcMesh.SetVertices(slot.Vertices);
            slot.ArcMesh.SetUVs(0, slot.Uvs);
            slot.ArcMesh.SetColors(slot.Colors);
            slot.ArcMesh.SetTriangles(slot.Triangles, 0);
            slot.ArcMesh.RecalculateNormals();
            slot.ArcMesh.RecalculateBounds();
        }

        private static void RebuildCrownHaloMesh(
            FilamentSlot slot,
            Vector3 center,
            float radius,
            float width)
        {
            const int segments = 40;
            slot.Vertices.Clear();
            slot.Uvs.Clear();
            slot.Colors.Clear();
            slot.Triangles.Clear();

            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float ang = t * Mathf.PI * 2f;
                Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Vector3 ringPt = center + radial * radius;
                Vector3 offset = (radial * 0.65f + Vector3.up * 0.75f).normalized * (width * 0.5f);

                int k = i * 2;
                slot.Vertices.Add(ringPt - offset);
                slot.Vertices.Add(ringPt + offset);
                float u = Mathf.Lerp(0.15f, 0.85f, t);
                slot.Uvs.Add(new Vector2(u, 0f));
                slot.Uvs.Add(new Vector2(u, 1f));
                slot.Colors.Add(new Color32(255, 236, 188, 210));
                slot.Colors.Add(new Color32(255, 236, 188, 210));

                if (i < segments)
                {
                    slot.Triangles.Add(k);
                    slot.Triangles.Add(k + 1);
                    slot.Triangles.Add(k + 2);
                    slot.Triangles.Add(k + 2);
                    slot.Triangles.Add(k + 1);
                    slot.Triangles.Add(k + 3);
                }
            }

            slot.CrownHaloMesh.Clear();
            slot.CrownHaloMesh.SetVertices(slot.Vertices);
            slot.CrownHaloMesh.SetUVs(0, slot.Uvs);
            slot.CrownHaloMesh.SetColors(slot.Colors);
            slot.CrownHaloMesh.SetTriangles(slot.Triangles, 0);
            slot.CrownHaloMesh.RecalculateNormals();
            slot.CrownHaloMesh.RecalculateBounds();
        }

        private Vector3 ResolveResidentWindowWorldPos(string agentId, out int floorIndex, out Vector3 outwardDir)
        {
            floorIndex = 0;
            outwardDir = Vector3.forward;
            if (_assembler == null)
            {
                return new Vector3(0f, 3.0f, 18f);
            }

            string homeRoomId = null;
            int profileFloor = 0;

            AgentStaticDto[] statics = _runtime?.Metadata?.agents_static;
            if (statics != null)
            {
                for (int i = 0; i < statics.Length; i++)
                {
                    if (statics[i] != null && string.Equals(statics[i].agent_id, agentId, StringComparison.OrdinalIgnoreCase))
                    {
                        homeRoomId = statics[i].home_room_id;
                        profileFloor = statics[i].floor_index;
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(homeRoomId) && _runtime?.CurrentFrame?.agents != null)
            {
                AgentStateDto[] live = _runtime.CurrentFrame.agents;
                for (int i = 0; i < live.Length; i++)
                {
                    if (live[i] != null && string.Equals(live[i].agent_id, agentId, StringComparison.OrdinalIgnoreCase))
                    {
                        homeRoomId = live[i].room_id;
                        profileFloor = live[i].floor_index;
                        break;
                    }
                }
            }

            if (TryResolveSuiteLayout(homeRoomId, profileFloor, agentId, out RoomLayoutSpec suite))
            {
                floorIndex = suite.FloorIndex;
                RoomBoundsSpec b = suite.Bounds;
                float cx = 0.5f * (b.XMin + b.XMax);
                float cz = 0.5f * (b.ZMin + b.ZMax);

                // Start cleanly OUTSIDE the exterior/courtyard window glass (+0.65m outward) so filaments never pierce rooms!
                float winX = cx;
                if (b.XMax >= 35.5f)
                {
                    winX = b.XMax + 0.65f;
                    outwardDir = Vector3.right;
                }
                else if (b.XMin <= -35.5f)
                {
                    winX = b.XMin - 0.65f;
                    outwardDir = Vector3.left;
                }
                else if (cx > 18f)
                {
                    winX = b.XMin - 0.55f;
                    outwardDir = new Vector3(-0.65f, 0f, 0.76f).normalized;
                }
                else if (cx < -18f)
                {
                    winX = b.XMax + 0.55f;
                    outwardDir = new Vector3(0.65f, 0f, 0.76f).normalized;
                }

                float baseY = _assembler.GetFloorYOffset(floorIndex) + 1.85f;
                Vector3 floorOffset = _assembler.GetFloorCurrentWorldOffset(floorIndex);
                return new Vector3(winX, baseY, cz) + floorOffset;
            }

            Transform agentTf = _assembler.GetAgentTransform(agentId);
            if (agentTf != null)
            {
                Vector3 p = agentTf.position;
                outwardDir = new Vector3(p.x, 0f, Mathf.Max(6f, p.z)).normalized;
                return p + outwardDir * 0.65f + Vector3.up * 1.65f;
            }

            // Deterministic suite fallback around U-courtyard
            int resIdx = ParseResidentNumber(agentId ?? "RES_01");
            floorIndex = Mathf.Clamp(resIdx % 4, 0, 3);
            bool eastSide = (resIdx % 2 == 0);
            float sideX = eastSide ? 20.65f : -20.65f;
            outwardDir = new Vector3(eastSide ? -0.6f : 0.6f, 0f, 0.8f).normalized;
            float suiteZ = Mathf.Lerp(-10f, 15f, ((resIdx / 2) % 15) / 14f);
            return new Vector3(sideX, _assembler.GetFloorYOffset(floorIndex) + 1.8f, suiteZ)
                + _assembler.GetFloorCurrentWorldOffset(floorIndex);
        }

        private static readonly string[,] SuiteIds = BuildSuiteIds();

        private static string[,] BuildSuiteIds()
        {
            var ids = new string[4, 30];
            for (int floor = 0; floor < 4; floor++)
                for (int suite = 0; suite < 30; suite++) ids[floor, suite] = $"R{floor + 1}{suite + 1:00}";
            return ids;
        }

        private bool TryResolveSuiteLayout(
            string roomId,
            int fallbackFloor,
            string agentId,
            out RoomLayoutSpec layout)
        {
            layout = null;
            if (_assembler == null || _assembler.RoomLayouts == null)
            {
                return false;
            }

            if (!string.IsNullOrEmpty(roomId))
            {
                if (_assembler.RoomLayouts.TryGetValue(roomId, out layout) && layout != null)
                {
                    return true;
                }

                // Translate V2/Replay prefixed suite IDs (e.g. "F2_R101" or "F3_R204") -> V3 single-suite IDs ("R201", "R319")
                if (roomId.Length >= 6 && roomId[0] == 'F' && char.IsDigit(roomId[1]) && roomId[2] == '_')
                {
                    int fNum = Mathf.Clamp(roomId[1] - '0', 1, 4);
                    if (roomId.Length == 7 && roomId[3] == 'R' && int.TryParse(roomId.AsSpan(5), out int idx9))
                    {
                        bool west = roomId[4] == '2';
                        int slot30 = west ? (15 + Mathf.Clamp(idx9 * 15 / 9, 1, 15)) : Mathf.Clamp(idx9 * 15 / 9, 1, 15);
                        string v3Id = SuiteIds[fNum - 1, slot30 - 1];
                        if (_assembler.RoomLayouts.TryGetValue(v3Id, out layout) && layout != null)
                        {
                            return true;
                        }
                    }
                }
            }

            // Deterministic fallback to resident's 1-to-1 single suite
            int resNum = ParseResidentNumber(agentId ?? "RES_01");
            int f = Mathf.Clamp(fallbackFloor > 0 ? fallbackFloor : (resNum % 4), 0, 3) + 1;
            int s = (resNum % 30) + 1;
            string fallbackSuiteId = SuiteIds[f - 1, s - 1];
            return _assembler.RoomLayouts.TryGetValue(fallbackSuiteId, out layout) && layout != null;
        }

        private Vector3 ResolveRoomCenterWorldPos(string roomId, int floorIndex)
        {
            if (_assembler != null && !string.IsNullOrEmpty(roomId)
                && _assembler.RoomLayouts.TryGetValue(roomId, out RoomLayoutSpec spec) && spec != null)
            {
                return spec.Bounds.CenterOnFloor(_assembler.GetFloorYOffset(spec.FloorIndex));
            }
            return new Vector3(0f, Mathf.Max(0, floorIndex) * 3.2f, 5f);
        }

        // =====================================================================
        // DUAL-TEMPO GPU-INSTANCED WHITE VEHICLES & LIGHT RIBBONS (ZERO COLLIDERS)
        // =====================================================================

        private void EnsureTrafficInitialized()
        {
            if (_trafficInitialized)
            {
                return;
            }

            WardAssetLibrary assets = _cityRenderer != null && _cityRenderer.BoundAssets != null
                ? _cityRenderer.BoundAssets
                : FindObjectOfType<WardAssetLibrary>();

            _carMesh = InfiniteWhiteCityRenderer.ResolveCityMesh(assets, "moderncar", _ownedMeshes);
            if (_carMesh == null)
            {
                _carMesh = InfiniteWhiteCityRenderer.MakeProceduralFallbackMesh("moderncar");
                _ownedMeshes.Add(_carMesh);
            }

            _lightStreakMesh = BuildLightStreakQuadMesh();
            _ownedMeshes.Add(_lightStreakMesh);

            Shader cityShader = assets != null ? assets.InfiniteWhiteCityFogShader : Shader.Find("QingHe/InfiniteWhiteCityFog");
            _carMaterial = new Material(cityShader != null && cityShader.isSupported ? cityShader : Shader.Find("Standard"))
            {
                enableInstancing = true
            };

            Shader ribbonShader = assets != null ? assets.DreamRibbonShader : Shader.Find("QingHe/DreamRibbon");
            _lightRibbonMaterial = new Material(ribbonShader != null && ribbonShader.isSupported ? ribbonShader : Shader.Find("Sprites/Default"))
            {
                enableInstancing = true
            };

            BuildTrafficLanesAndAgents();
            _trafficInitialized = true;
            UpdateTrafficTransforms(0f, true);
        }

        private static Mesh BuildLightStreakQuadMesh()
        {
            // Horizontal tapered light ribbon (0.28m W x 3.4m trailing L) aligned behind/ahead of vehicle +Z
            var verts = new Vector3[]
            {
                new Vector3(-0.15f, 0.0f, -1.7f),
                new Vector3( 0.15f, 0.0f, -1.7f),
                new Vector3(-0.15f, 0.0f,  1.7f),
                new Vector3( 0.15f, 0.0f,  1.7f),
                new Vector3( 0.0f, -0.12f, -1.7f),
                new Vector3( 0.0f,  0.12f, -1.7f),
                new Vector3( 0.0f, -0.12f,  1.7f),
                new Vector3( 0.0f,  0.12f,  1.7f)
            };
            var uvs = new Vector2[]
            {
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 0f), new Vector2(1f, 1f),
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 0f), new Vector2(1f, 1f)
            };
            var cols = new Color32[]
            {
                new Color32(255, 255, 255, 220), new Color32(255, 255, 255, 220),
                new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 200), new Color32(255, 255, 255, 200),
                new Color32(255, 255, 255, 240), new Color32(255, 255, 255, 240)
            };
            var tris = new int[]
            {
                0, 1, 2, 2, 1, 3,
                4, 5, 6, 6, 5, 7
            };

            var mesh = new Mesh { name = "QingHe_CarLightRibbon" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void BuildTrafficLanesAndAgents()
        {
            const float roadY = -0.335f;
            var laneList = new List<VehicleLane>(24);

            void AddLane(Vector3 a, Vector3 b, float speed, bool crossesCanal = false)
            {
                Vector3 dir = b - a;
                float len = dir.magnitude;
                Quaternion rot = len > 0.01f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : Quaternion.identity;
                laneList.Add(new VehicleLane
                {
                    Start = a,
                    End = b,
                    Rotation = rot,
                    Length = Mathf.Max(1f, len),
                    SpeedMps = speed,
                    CrossesCanalBridge = crossesCanal
                });
            }

            // 1. Hero North Canal Boulevard (Z = +98.5m) — visible across the Z=[68,88] canal from 1.08m Wheelchair Overlook & Aerial!
            AddLane(new Vector3(-560f, roadY, 96.4f), new Vector3(560f, roadY, 96.4f), 14.2f);
            AddLane(new Vector3(560f, roadY, 100.6f), new Vector3(-560f, roadY, 100.6f), 15.0f);

            // 2. Hero South Grand Boulevard (Z = -84.0m) — right outside the Grand Ceremonial Arrival Gate Portal (Shot 14 & 01a/01b)!
            AddLane(new Vector3(-560f, roadY, -86.2f), new Vector3(560f, roadY, -86.2f), 14.5f);
            AddLane(new Vector3(560f, roadY, -81.8f), new Vector3(-560f, roadY, -81.8f), 13.8f);

            // 3. West & East 2.8ha Sanctuary Perimeter Boulevards (X = -100.0m & X = +100.0m, crossing X=+-100m canal bridges!)
            AddLane(new Vector3(-102.1f, roadY, 520f), new Vector3(-102.1f, roadY, -520f), 14.0f, true);
            AddLane(new Vector3(-97.9f, roadY, -520f), new Vector3(-97.9f, roadY, 520f), 14.4f, true);
            AddLane(new Vector3(97.9f, roadY, 520f), new Vector3(97.9f, roadY, -520f), 14.3f, true);
            AddLane(new Vector3(102.1f, roadY, -520f), new Vector3(102.1f, roadY, 520f), 13.9f, true);

            // 4. Outer Bridge-Crossing N-S Arterials (X = -180m, +180m, -276m, +276m — gliding over flat white bridges!)
            AddLane(new Vector3(-182.1f, roadY, 520f), new Vector3(-182.1f, roadY, -520f), 15.6f, true);
            AddLane(new Vector3(-177.9f, roadY, -520f), new Vector3(-177.9f, roadY, 520f), 15.2f, true);
            AddLane(new Vector3(177.9f, roadY, 520f), new Vector3(177.9f, roadY, -520f), 15.4f, true);
            AddLane(new Vector3(182.1f, roadY, -520f), new Vector3(182.1f, roadY, 520f), 15.8f, true);
            AddLane(new Vector3(-278.1f, roadY, 520f), new Vector3(-278.1f, roadY, -520f), 16.0f, true);
            AddLane(new Vector3(278.1f, roadY, -520f), new Vector3(278.1f, roadY, 520f), 16.2f, true);

            // 5. Mid-City E-W Arterials (Z = +166.0m, Z = -152.0m)
            AddLane(new Vector3(-520f, roadY, 163.9f), new Vector3(520f, roadY, 163.9f), 15.5f);
            AddLane(new Vector3(520f, roadY, 168.1f), new Vector3(-520f, roadY, 168.1f), 16.0f);
            AddLane(new Vector3(-520f, roadY, -154.1f), new Vector3(520f, roadY, -154.1f), 15.2f);
            AddLane(new Vector3(520f, roadY, -149.9f), new Vector3(-520f, roadY, -149.9f), 15.7f);

            _lanes = laneList.ToArray();

            // Populate 144 deterministic scale-model vehicles across all 20 lanes
            var agentList = new List<VehicleAgent>(160);
            int seed = 73519;
            for (int l = 0; l < _lanes.Length; l++)
            {
                int carsOnLane = l < 4 ? 10 : (l < 12 ? 6 : 7);
                for (int c = 0; c < carsOnLane; c++)
                {
                    seed = seed * 1664525 + 1013904223;
                    float jitter = ((seed >> 8) & 0xFFFF) / 65535f;
                    float phase = Mathf.Repeat((c + 0.18f + 0.64f * jitter) / carsOnLane, 1f);
                    bool isShuttleVan = ((c + l) % 6) == 0;
                    Vector3 sc = isShuttleVan
                        ? new Vector3(1.06f, 1.24f, 1.22f)
                        : new Vector3(0.96f + 0.08f * jitter, 0.96f + 0.08f * jitter, 0.96f + 0.10f * jitter);

                    agentList.Add(new VehicleAgent
                    {
                        LaneIndex = l,
                        Phase01 = phase,
                        SpeedScale = 0.94f + 0.12f * jitter,
                        Scale = sc
                    });
                }
            }

            _vehicles = agentList.ToArray();
            int count = _vehicles.Length;
            _carMatrices = new Matrix4x4[count];
            _headlightMatrices = new Matrix4x4[count];
            _taillightMatrices = new Matrix4x4[count];

            bool isLinear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            var carColors = new Vector4[count];
            var carEmpathy = new Vector4[count];
            for (int i = 0; i < count; i++)
            {
                Color alabaster = (i % 3 == 0)
                    ? new Color(0.965f, 0.955f, 0.935f, 1f)
                    : new Color(0.940f, 0.928f, 0.904f, 1f);
                carColors[i] = isLinear ? alabaster.linear : alabaster;
                carEmpathy[i] = new Vector4(0.96f, 0.86f, 0.72f, 0.35f);
            }

            _carMpb = new MaterialPropertyBlock();
            _carMpb.SetVectorArray(ColorPropId, carColors);
            _carMpb.SetVectorArray(EmpathyTintPropId, carEmpathy);
            _carMpb.SetFloat(IsFoliageOrPropId, 2.0f);

            _headlightMpb = new MaterialPropertyBlock();
            _headlightMpb.SetColor(ColorPropId, new Color(1.75f, 1.38f, 0.78f, 0.78f));
            _headlightMpb.SetColor(SecondaryColorPropId, new Color(2.20f, 1.92f, 1.35f, 0.85f));
            _headlightMpb.SetFloat(HighlightPulsePropId, 0.2f);

            _taillightMpb = new MaterialPropertyBlock();
            _taillightMpb.SetColor(ColorPropId, new Color(1.65f, 0.48f, 0.36f, 0.72f));
            _taillightMpb.SetColor(SecondaryColorPropId, new Color(2.05f, 0.76f, 0.56f, 0.80f));
            _taillightMpb.SetFloat(HighlightPulsePropId, 0.2f);
        }

        private void UpdateTrafficTransforms(float dt, bool deterministicOverride)
        {
            if (_vehicles == null || _lanes == null)
            {
                return;
            }

            float tempoFactor = Mathf.Lerp(1.16f, 0.86f, CurrentEmpathyWarmth01) * _urbanPulseWeight01;

            for (int i = 0; i < _vehicles.Length; i++)
            {
                VehicleAgent v = _vehicles[i];
                VehicleLane lane = _lanes[v.LaneIndex];

                float phase;
                if (deterministicOverride)
                {
                    float dist = _deterministicTimeSec * lane.SpeedMps * v.SpeedScale * Mathf.Max(0.85f, tempoFactor);
                    phase = Mathf.Repeat(v.Phase01 + dist / lane.Length, 1f);
                }
                else
                {
                    v.Phase01 = Mathf.Repeat(v.Phase01 + (dt * lane.SpeedMps * v.SpeedScale * tempoFactor) / lane.Length, 1f);
                    _vehicles[i] = v;
                    phase = v.Phase01;
                }

                Vector3 pos = Vector3.Lerp(lane.Start, lane.End, phase);
                Quaternion rot = lane.Rotation;

                if (lane.CrossesCanalBridge && pos.z > 58.0f && pos.z < 98.0f)
                {
                    // Smoothly ramp onto the V3.6 30.4m flat bridge deck (Y = +0.185m across Z in [63.5, 92.5])
                    float rampIn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(58.0f, 64.0f, pos.z));
                    float rampOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(92.0f, 98.0f, pos.z));
                    float deckBlend = rampIn * rampOut;
                    pos.y = Mathf.Lerp(lane.Start.y, 0.185f, deckBlend);
                }

                _carMatrices[i] = Matrix4x4.TRS(pos, rot, v.Scale);

                Vector3 fwd = rot * Vector3.forward;
                Vector3 headPos = pos + fwd * (2.55f * v.Scale.z) + Vector3.up * 0.42f;
                Vector3 tailPos = pos - fwd * (2.65f * v.Scale.z) + Vector3.up * 0.46f;
                _headlightMatrices[i] = Matrix4x4.TRS(headPos, rot, new Vector3(1.15f, 1f, 0.92f));
                _taillightMatrices[i] = Matrix4x4.TRS(tailPos, rot, new Vector3(1.05f, 1f, 1.05f));
            }
        }

        private void SubmitTrafficAndFilaments()
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            int layer = gameObject.layer;

            // 1. Submit Dual-Tempo GPU-instanced White Miniature Vehicles & Evening Light Ribbons
            if (_trafficInitialized && _urbanPulseWeight01 > 0.02f && SystemInfo.supportsInstancing)
            {
                Graphics.DrawMeshInstanced(
                    _carMesh,
                    0,
                    _carMaterial,
                    _carMatrices,
                    _carMatrices.Length,
                    _carMpb,
                    ShadowCastingMode.On,
                    true,
                    layer,
                    null,
                    LightProbeUsage.Off);

                float nightFactor = _lightingController != null ? _lightingController.CurrentNightFactor : 0.35f;
                bool isDuskOrEvening = _lightingController == null
                    || _lightingController.ActivePreset == DioramaLightingPreset.GoldenDusk
                    || _lightingController.ActivePreset == DioramaLightingPreset.BlueHour
                    || _lightingController.ActivePreset == DioramaLightingPreset.WarmNight
                    || nightFactor > 0.12f;

                if (isDuskOrEvening && _lightRibbonMaterial != null)
                {
                    float ribbonAlpha = Mathf.Clamp01(0.32f + nightFactor * 0.68f) * _urbanPulseWeight01;
                    _headlightMpb.SetColor(ColorPropId, new Color(1.75f, 1.38f, 0.78f, ribbonAlpha * 0.80f));
                    _taillightMpb.SetColor(ColorPropId, new Color(1.65f, 0.48f, 0.36f, ribbonAlpha * 0.75f));

                    Graphics.DrawMeshInstanced(
                        _lightStreakMesh,
                        0,
                        _lightRibbonMaterial,
                        _headlightMatrices,
                        _headlightMatrices.Length,
                        _headlightMpb,
                        ShadowCastingMode.Off,
                        false,
                        layer,
                        null,
                        LightProbeUsage.Off);

                    Graphics.DrawMeshInstanced(
                        _lightStreakMesh,
                        0,
                        _lightRibbonMaterial,
                        _taillightMatrices,
                        _taillightMatrices.Length,
                        _taillightMpb,
                        ShadowCastingMode.Off,
                        false,
                        layer,
                        null,
                        LightProbeUsage.Off);
                }
            }

            // 2. Submit Past-Life Gossamer Calligraphic Memory Filaments & Landmark Crown Halos
            if (_beaconFade01 > 0.005f)
            {
                EnsureFilamentMaterial();
                if (_filamentMaterial != null)
                {
                    for (int i = 0; i < MaxFilamentSlots; i++)
                    {
                        FilamentSlot slot = _filamentSlots[i];
                        if (!slot.Active || slot.ArcMesh.vertexCount == 0)
                        {
                            continue;
                        }

                        Graphics.DrawMesh(
                            slot.ArcMesh,
                            Matrix4x4.identity,
                            _filamentMaterial,
                            layer,
                            null,
                            0,
                            slot.Props,
                            ShadowCastingMode.Off,
                            false,
                            null,
                            false);

                        if (slot.DrawHalo && slot.CrownHaloMesh.vertexCount > 0)
                        {
                            Graphics.DrawMesh(
                                slot.CrownHaloMesh,
                                Matrix4x4.identity,
                                _filamentMaterial,
                                layer,
                                null,
                                0,
                                slot.Props,
                                ShadowCastingMode.Off,
                                false,
                                null,
                                false);
                        }
                    }
                }
            }
        }
    }
}
