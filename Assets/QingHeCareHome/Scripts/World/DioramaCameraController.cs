using System;
using System.Collections.Generic;
using UnityEngine;

namespace QingHeCareHome.World
{
    public enum DioramaCameraPreset
    {
        OverviewPanorama = 0,
        CourtyardGarden = 1,
        DiningLounge = 2,
        CareSuite = 3,
        NightGlow = 4,
        AtriumNurseHub = 5,
        CampusSouthPlaza = 6,
        RehabTherapyHall = 7,
        GrandActivityHall = 8,
        KitchenDining = 9,
        ConservatorySkyGarden = 10
    }

    public enum CameraZoomTier
    {
        WideOverview = 0,
        MidArchitectural = 1,
        CloseDetail = 2
    }

    /// <summary>
    /// Orthographic 3/4 miniature architectural diorama camera (34°-45° pitch) with:
    /// - Normalized zoom (0..1) + ZoomTier progressive-disclosure events for UI overlays
    /// - 6 curated architectural camera presets dynamically fitted to RoomManifest V2
    /// - Smooth damped floor-cutaway elevation & framing transitions (AllFloors & 1F–4F)
    /// - Built-in RP custom HDR ACES Filmic + Dual-Blur Warm Bloom + Vignette PostFX (zero package deps)
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class DioramaCameraController : MonoBehaviour
    {
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int BloomTexId = Shader.PropertyToID("_BloomTex");
        private static readonly int BloomThresholdId = Shader.PropertyToID("_BloomThreshold");
        private static readonly int BloomSoftKneeId = Shader.PropertyToID("_BloomSoftKnee");
        private static readonly int BloomIntensityId = Shader.PropertyToID("_BloomIntensity");
        private static readonly int BloomTintId = Shader.PropertyToID("_BloomTint");
        private static readonly int BlurSpreadId = Shader.PropertyToID("_BlurSpread");
        private static readonly int ExposureId = Shader.PropertyToID("_Exposure");
        private static readonly int TonemapStrengthId = Shader.PropertyToID("_TonemapStrength");
        private static readonly int SaturationId = Shader.PropertyToID("_Saturation");
        private static readonly int ShadowTintColorId = Shader.PropertyToID("_ShadowTintColor");
        private static readonly int HighlightTintColorId = Shader.PropertyToID("_HighlightTintColor");
        private static readonly int SplitToneStrengthId = Shader.PropertyToID("_SplitToneStrength");
        private static readonly int VignetteStrengthId = Shader.PropertyToID("_VignetteStrength");
        private static readonly int VignetteColorId = Shader.PropertyToID("_VignetteColor");
        private static readonly int TiltShiftParamsId = Shader.PropertyToID("_TiltShiftParams");
        private static readonly int GlobalTiltShiftParamsId = Shader.PropertyToID("_QingHeTiltShiftParams");
        private static readonly int TiltBlurTexId = Shader.PropertyToID("_TiltBlurTex");

        [Header("Orthographic 3/4 Framing")]
        [Range(18f, 55f)]
        [SerializeField] private float _pitchDeg = 38.0f;
        [SerializeField] private float _defaultYawDeg = 18f;
        [SerializeField] private float _allFloorsHeroYawDeg = 142.0f;
        [SerializeField] private float _allFloorsHeroPitchDeg = 28.5f;
        [SerializeField] private float _orbitDistance = 168f;
        [SerializeField] private float _defaultOrthoSize = 55.5f;
        [SerializeField] private float _minOrthoSize = 3.2f;
        [SerializeField] private float _maxOrthoSize = 68.0f;
        [SerializeField] private float _focusRoomOrthoSize = 6.0f;
        [SerializeField] private float _focusAgentOrthoSize = 4.6f;

        [Header("Damping & Input")]
        [SerializeField] private float _panKeyboardSpeed = 28f;
        [SerializeField] private float _yawStepSpeed = 72f;
        [SerializeField] private float _smoothTime = 0.16f;
        [SerializeField] private float _panMarginMeters = 12.0f;

        [Header("Built-in RP Filmic PostFX & Tilt-Shift")]
        [SerializeField] private Shader _postFxShader;
        [SerializeField] private DioramaLightingController _lightingController;
        [SerializeField] private bool _enablePostFx = true;
        [SerializeField] private bool _tiltShiftEnabled = true;

        [field: NonSerialized] public event Action<float, CameraZoomTier> OnZoomChanged;
        [field: NonSerialized] public event Action<DioramaCameraPreset> OnPresetChanged;
        [field: NonSerialized] public event Action<bool> OnTiltShiftChanged;

        [NonSerialized] private float? _tiltShiftWeightOverride;
        [NonSerialized] private float? _tiltShiftFocusYOverride;
        [NonSerialized] private float? _tiltShiftBandOverride;
        [NonSerialized] private bool _telephotoMacroActive;
        [NonSerialized] private float _telephotoFovDeg = 28.5f;
        [NonSerialized] private float _telephotoHalfSpan = 46.0f;

        [NonSerialized] private readonly Dictionary<string, Vector3> _roomCenters = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
        [NonSerialized] private readonly Dictionary<string, int> _roomFloors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        [NonSerialized] private Camera _camera;
        [NonSerialized] private Material _postFxMaterial;
        [NonSerialized] private Func<bool> _isPointerOverUi;
        [NonSerialized] private Func<int, Vector3> _floorOffsetResolver;

        [NonSerialized] private Bounds _footprintBounds = new Bounds(
            new Vector3(0f, 6.4f, 0.6f),
            new Vector3(54.0f, 12.8f, 37.2f));
        [NonSerialized] private Bounds _campusBounds = new Bounds(
            new Vector3(0f, 6.4f, 0.0f),
            new Vector3(86.0f, 14.0f, 68.0f));
        [NonSerialized] private float _floorHeightMeters = WardSpatialConstants.FloorHeightMeters;
        [NonSerialized] private int _floorCount = 1;
        [NonSerialized] private int _activeFloorIndex = 0;
        [NonSerialized] private FloorViewMode _activeViewMode = FloorViewMode.FullBuilding;
        [NonSerialized] private bool _isV21CampusLayout;
        [NonSerialized] private bool _isV22VastWorldLayout;
        [NonSerialized] private float _soloFloorOrthoSize = 24.5f;
        [NonSerialized] private float _explodedOrthoSize = 52.0f;

        // Dynamically derived architectural preset anchors (logical base coordinates)
        [NonSerialized] private Vector3 _overviewAnchor = new Vector3(0f, 0f, 0.2f);
        [NonSerialized] private Vector3 _courtyardAnchor = new Vector3(0f, 0.4f, 8.8f);
        [NonSerialized] private Vector3 _diningAnchor = new Vector3(17.6f, 0f, 14.7f);
        [NonSerialized] private Vector3 _kitchenDiningAnchor = new Vector3(20.0f, 0f, 14.7f);
        [NonSerialized] private Vector3 _careSuiteAnchor = new Vector3(24.2f, 0f, -8.1f);
        [NonSerialized] private Vector3 _atriumHubAnchor = new Vector3(0f, 0f, -8.5f);
        [NonSerialized] private Vector3 _southPlazaAnchor = new Vector3(0f, 0.8f, -23.0f);
        [NonSerialized] private Vector3 _rehabHallAnchor = new Vector3(12.7f, 3.2f, -14.4f);
        [NonSerialized] private Vector3 _grandActivityAnchor = new Vector3(12.7f, 6.4f, -14.4f);

        [NonSerialized] private Vector3 _currentTarget;
        [NonSerialized] private Vector3 _desiredTarget;
        [NonSerialized] private Vector3 _targetVelocity;

        [NonSerialized] private float _currentOrthoSize;
        [NonSerialized] private float _desiredOrthoSize;
        [NonSerialized] private float _orthoVelocity;

        [NonSerialized] private float _currentYawDeg;
        [NonSerialized] private float _desiredYawDeg;
        [NonSerialized] private float _yawVelocity;

        [NonSerialized] private float _currentPitchDeg;
        [NonSerialized] private float _desiredPitchDeg;
        [NonSerialized] private float _pitchVelocity;

        [NonSerialized] private Vector3 _skyGardenAnchor = new Vector3(0,11.4f,-14f);
        [NonSerialized] private float _activeFocusY;
        [NonSerialized] private float _targetFocusY;
        [NonSerialized] private bool _trackSectionHeight;
        [NonSerialized] private float _lastNotifiedZoom = -1f;
        [NonSerialized] private CameraZoomTier _lastNotifiedTier = CameraZoomTier.WideOverview;
        [NonSerialized] private DioramaCameraPreset _activePreset = DioramaCameraPreset.OverviewPanorama;

        [NonSerialized] private bool _isDragging;
        [NonSerialized] private bool _isOrbitDragging;
        [NonSerialized] private bool _leftCandidate;
        [NonSerialized] private Vector3 _leftDownPos;
        [NonSerialized] private Vector3 _lastMousePos;
        [NonSerialized] private Transform _followTransform;

        public Camera ControlledCamera => _camera != null ? _camera : (_camera = GetComponent<Camera>());
        public float CurrentOrthoSize => _camera != null ? _camera.orthographicSize : _currentOrthoSize;
        public float MinOrthoSize => _minOrthoSize;
        public float MaxOrthoSize => _maxOrthoSize;
        public float CameraZoomNormalized => Mathf.Clamp01(Mathf.InverseLerp(_maxOrthoSize, _minOrthoSize, _currentOrthoSize));
        public CameraZoomTier ZoomTier => ComputeZoomTier(CameraZoomNormalized);
        public DioramaCameraPreset ActivePreset => _activePreset;
        public bool TiltShiftEnabled => _tiltShiftEnabled;
        public float EffectiveTiltShiftWeight => ComputeEffectiveTiltShiftParams().w;
        public Vector4 CurrentTiltShiftParams => ComputeEffectiveTiltShiftParams();
        public bool IsTransitioning =>
            (_desiredTarget - _currentTarget).sqrMagnitude > 0.0025f
            || Mathf.Abs(_desiredOrthoSize - _currentOrthoSize) > 0.02f
            || Mathf.Abs(_desiredYawDeg - _currentYawDeg) > 0.1f;

        [NonSerialized] private WardDioramaAssembler _cachedAssembler;
        [NonSerialized] private DioramaInteractionEffects _cachedInteraction;
        [NonSerialized] private bool _autoCutawayActive;
        [NonSerialized] private bool _suppressFramingResetDuringAutoCutaway;
        [NonSerialized] private float _nextPeerLookupTime;

        public bool IsAutoCutawayActive => _autoCutawayActive;

        private void Awake()
        {
            if (Input.imeCompositionMode != IMECompositionMode.Off) Input.imeCompositionMode = IMECompositionMode.Off;
            _camera = GetComponent<Camera>();
            _camera.orthographic = true;
            _camera.allowHDR = true;
            _camera.allowMSAA = true;
            _camera.nearClipPlane = 0.5f;
            _camera.farClipPlane = 2600f;

            if (_lightingController == null)
            {
                _lightingController = FindObjectOfType<DioramaLightingController>();
            }

            _currentTarget = _overviewAnchor;
            _desiredTarget = _currentTarget;
            _currentOrthoSize = _defaultOrthoSize;
            _desiredOrthoSize = _defaultOrthoSize;
            _currentYawDeg = _defaultYawDeg;
            _desiredYawDeg = _defaultYawDeg;
            _currentPitchDeg = _pitchDeg;
            _desiredPitchDeg = _pitchDeg;
            ApplyCameraTransformImmediate();
            NotifyZoomIfChanged(true);
        }

        private void OnEnable()
        {
            // Prevent Chinese IME from swallowing WASD / Q / E / Z / C / R camera hotkeys in GameView
            if (Input.imeCompositionMode != IMECompositionMode.Off) Input.imeCompositionMode = IMECompositionMode.Off;
        }

        private void OnDestroy()
        {
            if (_postFxMaterial != null)
            {
                Destroy(_postFxMaterial);
                _postFxMaterial = null;
            }
        }

        [field: NonSerialized] public bool ExternalCameraControl { get; private set; }
        public void SetExternalCameraControl(bool externalActive)
        {
            ExternalCameraControl = externalActive;
            _isDragging = false;
            _isOrbitDragging = false;
            _leftCandidate = false;
        }

        private void Update()
        {
            if (Input.imeCompositionMode != IMECompositionMode.Off) Input.imeCompositionMode = IMECompositionMode.Off;
            if (ExternalCameraControl) return;
            HandleKeyboardShortcuts();
            HandleMousePanAndZoom();

            _activeFocusY = Mathf.Lerp(_activeFocusY,_targetFocusY,1f-Mathf.Exp(-9f*Time.unscaledDeltaTime));
            if (_trackSectionHeight) _desiredTarget.y = _activeFocusY;
            if (_followTransform != null && _followTransform.gameObject.activeInHierarchy)
            {
                Vector3 followPos = _followTransform.position;
                _desiredTarget = ClampTarget(new Vector3(followPos.x, followPos.y + 0.6f, followPos.z));
            }

            float dt = Time.unscaledDeltaTime;
            _currentTarget = Vector3.SmoothDamp(_currentTarget, _desiredTarget, ref _targetVelocity, _smoothTime, Mathf.Infinity, dt);
            _currentOrthoSize = Mathf.SmoothDamp(_currentOrthoSize, _desiredOrthoSize, ref _orthoVelocity, _smoothTime, Mathf.Infinity, dt);
            _currentYawDeg = Mathf.SmoothDampAngle(_currentYawDeg, _desiredYawDeg, ref _yawVelocity, _smoothTime, Mathf.Infinity, dt);
            _currentPitchDeg = Mathf.SmoothDamp(_currentPitchDeg, _desiredPitchDeg, ref _pitchVelocity, _smoothTime, Mathf.Infinity, dt);
            if (_telephotoMacroActive)
            {
                _telephotoHalfSpan = _currentOrthoSize;
            }

            ApplyCameraTransformImmediate();
            NotifyZoomIfChanged(false);
            EvaluateProximityAutoCutawayImmediate();
        }

        private void OnRenderImage(RenderTexture src, RenderTexture dest)
        {
            ApplyPostFxBlit(src, dest);
        }

        /// <summary>
        /// Executes the Built-in RP HDR ACES Filmic + dual-blur warm bloom + studio vignette pipeline.
        /// Invoked automatically by Unity OnRenderImage at runtime and usable by Editor LookDev previews.
        /// </summary>
        public void ApplyPostFxBlit(RenderTexture src, RenderTexture dest)
        {
            if (!_enablePostFx || !EnsurePostFxMaterial())
            {
                Graphics.Blit(src, dest);
                return;
            }

            DioramaPostFxParams fx = ResolveCurrentPostFxParams();
            _postFxMaterial.SetFloat(BloomThresholdId, fx.BloomThreshold);
            _postFxMaterial.SetFloat(BloomSoftKneeId, fx.BloomSoftKnee);
            _postFxMaterial.SetFloat(BloomIntensityId, fx.BloomIntensity);
            _postFxMaterial.SetColor(BloomTintId, fx.BloomTint);
            _postFxMaterial.SetFloat(ExposureId, fx.Exposure);
            _postFxMaterial.SetFloat(TonemapStrengthId, fx.TonemapStrength);
            _postFxMaterial.SetFloat(SaturationId, fx.Saturation);
            _postFxMaterial.SetColor(ShadowTintColorId, fx.ShadowTintColor);
            _postFxMaterial.SetColor(HighlightTintColorId, fx.HighlightTintColor);
            _postFxMaterial.SetFloat(SplitToneStrengthId, fx.SplitToneStrength);
            _postFxMaterial.SetFloat(VignetteStrengthId, fx.VignetteStrength);
            _postFxMaterial.SetColor(VignetteColorId, fx.VignetteColor);

            Vector4 tiltParams = ComputeEffectiveTiltShiftParams();
            _postFxMaterial.SetVector(TiltShiftParamsId, tiltParams);
            Shader.SetGlobalVector(GlobalTiltShiftParamsId, tiltParams);

            RenderTextureFormat rtFormat = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.DefaultHDR)
                ? RenderTextureFormat.DefaultHDR
                : src.format;

            int halfW = Mathf.Max(2, src.width / 2);
            int halfH = Mathf.Max(2, src.height / 2);
            int quarterW = Mathf.Max(2, src.width / 4);
            int quarterH = Mathf.Max(2, src.height / 4);

            RenderTexture prefilter = null;
            RenderTexture blurH1 = null;
            RenderTexture blurV1 = null;
            RenderTexture blurH2 = null;
            RenderTexture blurV2 = null;
            RenderTexture tiltH = null;
            RenderTexture tiltV = null;
            try
            {
                prefilter = RenderTexture.GetTemporary(halfW, halfH, 0, rtFormat);
                prefilter.filterMode = FilterMode.Bilinear;
                blurH1 = RenderTexture.GetTemporary(quarterW, quarterH, 0, rtFormat);
                blurH1.filterMode = FilterMode.Bilinear;
                blurV1 = RenderTexture.GetTemporary(quarterW, quarterH, 0, rtFormat);
                blurV1.filterMode = FilterMode.Bilinear;
                blurH2 = RenderTexture.GetTemporary(quarterW, quarterH, 0, rtFormat);
                blurH2.filterMode = FilterMode.Bilinear;
                blurV2 = RenderTexture.GetTemporary(quarterW, quarterH, 0, rtFormat);
                blurV2.filterMode = FilterMode.Bilinear;

                // Ensure no prior pass texture aliases any destination RT
                _postFxMaterial.SetTexture(MainTexId, Texture2D.blackTexture);
                _postFxMaterial.SetTexture(BloomTexId, Texture2D.blackTexture);
                _postFxMaterial.SetTexture(TiltBlurTexId, Texture2D.blackTexture);

                // Optional half-res Gaussian scene defocus texture for creamy large-format Tilt-Shift miniature DOF
                if (tiltParams.w > 0.001f)
                {
                    tiltH = RenderTexture.GetTemporary(halfW, halfH, 0, rtFormat);
                    tiltH.filterMode = FilterMode.Bilinear;
                    tiltV = RenderTexture.GetTemporary(halfW, halfH, 0, rtFormat);
                    tiltV.filterMode = FilterMode.Bilinear;
                    _postFxMaterial.SetFloat(BlurSpreadId, 1.85f);
                    Graphics.Blit(src, tiltH, _postFxMaterial, 1);
                    Graphics.Blit(tiltH, tiltV, _postFxMaterial, 2);
                }

                // Pass 0: HDR warm bright prefilter
                Graphics.Blit(src, prefilter, _postFxMaterial, 0);

                // Pass 1 & 2: Two-stage soft separable Gaussian blur with distinct RTs (zero dest-as-input aliasing)
                _postFxMaterial.SetFloat(BlurSpreadId, 1.25f);
                Graphics.Blit(prefilter, blurH1, _postFxMaterial, 1);
                Graphics.Blit(blurH1, blurV1, _postFxMaterial, 2);

                _postFxMaterial.SetFloat(BlurSpreadId, 2.20f);
                Graphics.Blit(blurV1, blurH2, _postFxMaterial, 1);
                Graphics.Blit(blurH2, blurV2, _postFxMaterial, 2);

                // Pass 3: Filmic ACES composite + Tilt-Shift DOF + split-tone + studio vignette
                _postFxMaterial.SetTexture(BloomTexId, blurV2);
                _postFxMaterial.SetTexture(TiltBlurTexId, tiltV != null ? tiltV : src);
                Graphics.Blit(src, dest, _postFxMaterial, 3);
            }
            finally
            {
                _postFxMaterial.SetTexture(MainTexId, Texture2D.blackTexture);
                _postFxMaterial.SetTexture(BloomTexId, Texture2D.blackTexture);
                _postFxMaterial.SetTexture(TiltBlurTexId, Texture2D.blackTexture);
                if (prefilter != null) RenderTexture.ReleaseTemporary(prefilter);
                if (blurH1 != null) RenderTexture.ReleaseTemporary(blurH1);
                if (blurV1 != null) RenderTexture.ReleaseTemporary(blurV1);
                if (blurH2 != null) RenderTexture.ReleaseTemporary(blurH2);
                if (blurV2 != null) RenderTexture.ReleaseTemporary(blurV2);
                if (tiltH != null) RenderTexture.ReleaseTemporary(tiltH);
                if (tiltV != null) RenderTexture.ReleaseTemporary(tiltV);
            }
        }

        public void SetPostFxShader(Shader shader)
        {
            if (shader != null)
            {
                _postFxShader = shader;
                if (_postFxMaterial != null)
                {
                    Destroy(_postFxMaterial);
                    _postFxMaterial = null;
                }
            }
        }

        public void SetLightingController(DioramaLightingController lightingController)
        {
            _lightingController = lightingController;
        }

        public void SetPointerOverUiGate(Func<bool> gate)
        {
            _isPointerOverUi = gate;
        }

        public void SetFloorOffsetResolver(Func<int, Vector3> floorOffsetResolver)
        {
            _floorOffsetResolver = floorOffsetResolver;
        }

        public void RegisterRoomCenter(string roomId, Vector3 worldCenter)
        {
            RegisterRoomCenter(roomId, worldCenter, 0);
        }

        public void RegisterRoomCenter(string roomId, Vector3 worldCenter, int floorIndex)
        {
            if (!string.IsNullOrEmpty(roomId))
            {
                _roomCenters[roomId] = worldCenter;
                _roomFloors[roomId] = floorIndex;
            }
        }

        public void ClearRoomCenters()
        {
            _roomCenters.Clear();
            _roomFloors.Clear();
        }

        /// <summary>
        /// Dynamically aligns camera framing, pan limits, and architectural presets with
        /// the loaded RoomManifest V2/V2.1 footprint, Exterior Campus & rooms.
        /// </summary>
        public void ConfigureFootprintBounds(
            Bounds footprintBounds,
            float floorHeightMeters,
            int floorCount,
            IReadOnlyDictionary<string, RoomLayoutSpec> roomLayouts)
        {
            ConfigureFootprintBounds(footprintBounds, footprintBounds, floorHeightMeters, floorCount, roomLayouts);
        }

        public void ConfigureFootprintBounds(
            Bounds footprintBounds,
            Bounds campusBounds,
            float floorHeightMeters,
            int floorCount,
            IReadOnlyDictionary<string, RoomLayoutSpec> roomLayouts)
        {
            _footprintBounds = footprintBounds;
            _campusBounds = campusBounds.size.sqrMagnitude > footprintBounds.size.sqrMagnitude
                ? campusBounds
                : footprintBounds;
            _floorHeightMeters = Mathf.Max(2.2f, floorHeightMeters);
            _floorCount = Mathf.Max(1, floorCount);

            float maxSpan = Mathf.Max(footprintBounds.size.x, footprintBounds.size.z * 1.48f);
            float totalH = _floorCount * _floorHeightMeters;
            bool isV2UCourtyard = footprintBounds.size.x >= 38f && footprintBounds.size.x <= 46f
                                  && footprintBounds.size.z >= 24f && footprintBounds.size.z <= 32f;
            _isV22VastWorldLayout = _campusBounds.size.x >= 110f || _campusBounds.size.z >= 85f;
            _isV21CampusLayout = _isV22VastWorldLayout || footprintBounds.size.x >= 48f || _campusBounds.size.x >= 72f;

            if (_isV22VastWorldLayout)
            {
                // V2.2: 54x37.2m 4-story CareHome nestled inside sweeping 136x104m (>=6x exterior!) Riverside Park & Neighborhood
                float worldDiagScale = Mathf.Max(_campusBounds.size.x / 136.0f, _campusBounds.size.z / 104.0f);
                _defaultOrthoSize = Mathf.Clamp(55.5f * worldDiagScale, 46.0f, 64.0f);
                _soloFloorOrthoSize = Mathf.Clamp(29.0f, 24.0f, 34.0f);
                _explodedOrthoSize = Mathf.Clamp(51.5f * worldDiagScale, 42.0f, 60.0f);
                _maxOrthoSize = Mathf.Max(_defaultOrthoSize + 14.0f, 68.0f);
                _minOrthoSize = 3.2f;
                _allFloorsHeroYawDeg = 30f;
                _allFloorsHeroPitchDeg = 37.5f;

                _overviewAnchor = new Vector3(_campusBounds.center.x, 0f, _campusBounds.center.z - 2.4f);
                _courtyardAnchor = new Vector3(0.0f, 0.4f, 8.8f);
                _diningAnchor = new Vector3(17.6f, 0f, 14.7f);
                _kitchenDiningAnchor = new Vector3(20.0f, 0f, 14.7f);
                _careSuiteAnchor = new Vector3(24.2f, 0f, -8.1f);
                _atriumHubAnchor = new Vector3(0.0f, 0f, -8.5f);
                _southPlazaAnchor = new Vector3(0.0f, 1.0f, Mathf.Lerp(footprintBounds.min.z, _campusBounds.min.z, 0.44f));
                _rehabHallAnchor = new Vector3(12.7f, _floorHeightMeters, -14.4f);
                _grandActivityAnchor = new Vector3(12.7f, _floorHeightMeters * 2f, -14.4f);
            }
            else if (_isV21CampusLayout)
            {
                // V2.1: 54x37.2m 4-story U-courtyard building + 86x68m living Exterior Campus (HUD-safe margins!)
                _defaultOrthoSize = Mathf.Clamp(38.2f, 30.0f, 42.0f);
                _soloFloorOrthoSize = Mathf.Clamp(23.8f, 19.0f, 27.0f);
                _explodedOrthoSize = Mathf.Clamp(40.5f, 32.0f, 44.0f);
                _maxOrthoSize = 48.0f;
                _minOrthoSize = 3.2f;
                _allFloorsHeroYawDeg = 30f;
                _allFloorsHeroPitchDeg = 37.5f;

                _overviewAnchor = new Vector3(footprintBounds.center.x, 0f, footprintBounds.center.z - 1.6f);
                _courtyardAnchor = new Vector3(0.0f, 0.4f, 8.8f);
                _diningAnchor = new Vector3(17.6f, 0f, 14.7f);
                _kitchenDiningAnchor = new Vector3(20.0f, 0f, 14.7f);
                _careSuiteAnchor = new Vector3(24.2f, 0f, -8.1f);
                _atriumHubAnchor = new Vector3(0.0f, 0f, -8.5f);
                _southPlazaAnchor = new Vector3(0.0f, 0.8f, footprintBounds.min.z - 5.2f);
                _rehabHallAnchor = new Vector3(12.7f, _floorHeightMeters, -14.4f);
                _grandActivityAnchor = new Vector3(12.7f, _floorHeightMeters * 2f, -14.4f);
            }
            else if (isV2UCourtyard)
            {
                _defaultOrthoSize = Mathf.Clamp(19.8f + (_floorCount > 1 ? 2.6f : 0f), 17.5f, 25.0f);
                _soloFloorOrthoSize = Mathf.Clamp(_defaultOrthoSize * 0.80f, 14.0f, 20.0f);
                _explodedOrthoSize = Mathf.Clamp(_defaultOrthoSize * 1.28f, 24.0f, 32.0f);
                _maxOrthoSize = Mathf.Max(_explodedOrthoSize + 6.0f, 34.0f);
                _minOrthoSize = 3.4f;
                _allFloorsHeroYawDeg = -146f;
                _allFloorsHeroPitchDeg = 35.5f;

                _overviewAnchor = new Vector3(footprintBounds.center.x, 0f, footprintBounds.center.z - 0.65f);
                _courtyardAnchor = new Vector3(0.0f, 0.4f, 5.8f);
                _diningAnchor = new Vector3(14.7f, 0f, 11.3f);
                _kitchenDiningAnchor = _diningAnchor;
                _careSuiteAnchor = new Vector3(10.9f, 0f, 1.5f);
                _atriumHubAnchor = new Vector3(0.0f, 0f, -6.8f);
                _southPlazaAnchor = new Vector3(0.0f, 0.6f, footprintBounds.min.z - 3.5f);
                _rehabHallAnchor = new Vector3(8.5f, _floorHeightMeters, -9.5f);
                _grandActivityAnchor = new Vector3(8.5f, _floorHeightMeters * 2f, -9.5f);
            }
            else
            {
                _defaultOrthoSize = Mathf.Clamp(maxSpan * 0.36f + totalH * 0.25f, 12.0f, 32.0f);
                _soloFloorOrthoSize = Mathf.Clamp(_defaultOrthoSize * 0.82f, 11.0f, 24.0f);
                _explodedOrthoSize = Mathf.Clamp(_defaultOrthoSize * 1.25f, 18.0f, 36.0f);
                _maxOrthoSize = Mathf.Max(_explodedOrthoSize + 6.0f, 34.0f);
                _minOrthoSize = 3.4f;

                _overviewAnchor = new Vector3(footprintBounds.center.x, 0f, footprintBounds.center.z);
                _courtyardAnchor = new Vector3(footprintBounds.center.x, 0f, footprintBounds.center.z + footprintBounds.size.z * 0.14f);
                _diningAnchor = new Vector3(footprintBounds.max.x - footprintBounds.size.x * 0.22f, 0f, footprintBounds.max.z - footprintBounds.size.z * 0.18f);
                _kitchenDiningAnchor = _diningAnchor;
                _careSuiteAnchor = new Vector3(footprintBounds.min.x + footprintBounds.size.x * 0.22f, 0f, footprintBounds.center.z);
                _atriumHubAnchor = new Vector3(footprintBounds.center.x, 0f, footprintBounds.min.z + footprintBounds.size.z * 0.24f);
                _southPlazaAnchor = new Vector3(footprintBounds.center.x, 0.6f, footprintBounds.min.z - 4.0f);
                _rehabHallAnchor = new Vector3(footprintBounds.center.x + footprintBounds.size.x * 0.20f, _floorHeightMeters, footprintBounds.min.z + 4.0f);
                _grandActivityAnchor = new Vector3(footprintBounds.center.x + footprintBounds.size.x * 0.20f, _floorHeightMeters * 2f, footprintBounds.min.z + 4.0f);
            }

            if (footprintBounds.size.x >= 68f)
            {
                bool v36GrandPark = _campusBounds.size.x >= 145f && _campusBounds.size.z >= 120f;
                _defaultOrthoSize = v36GrandPark ? 67.5f : 45.0f;
                _soloFloorOrthoSize = 30.5f;
                _explodedOrthoSize = v36GrandPark ? 68.0f : 57f;
                _maxOrthoSize = v36GrandPark ? 112f : 88f;
                _allFloorsHeroYawDeg = 142.0f;
                _allFloorsHeroPitchDeg = v36GrandPark ? 23.8f : 28.5f;
                _overviewAnchor = v36GrandPark ? new Vector3(1.5f, 2.95f, 6.0f) : new Vector3(1.5f, 1.6f, 11.5f);
                _courtyardAnchor = v36GrandPark ? new Vector3(0.0f, 1.0f, 34.0f) : new Vector3(-2.5f, 0.8f, 23.5f);
                if (v36GrandPark)
                {
                    _southPlazaAnchor = new Vector3(2.0f, 1.2f, -49.5f);
                }
            }
            // Refine preset anchors directly from actual RoomManifest rooms
            if (roomLayouts != null)
            {
                bool foundCourtyard = false;
                bool foundDining = false;
                bool foundKitchen = false;
                bool foundSuite = false;
                bool foundAtrium = false;
                bool foundRehab = false;
                bool foundGrandActivity = false;
                Vector3 kitchenCenter = _diningAnchor;

                foreach (KeyValuePair<string, RoomLayoutSpec> kvp in roomLayouts)
                {
                    RoomLayoutSpec room = kvp.Value;
                    if (room == null) continue;
                    Vector3 c = room.Bounds.CenterOnFloor(room.FloorIndex * _floorHeightMeters);
                    string rt = room.RoomType ?? string.Empty;
                    string id = room.RoomId ?? string.Empty;

                    if (room.FloorIndex == 3 && (id=="F4_living_room" || ContainsAny(id,"conservatory","sky_garden") || ContainsAny(rt,"conservatory","sky_garden"))) _skyGardenAnchor = c + Vector3.up * 1.8f;
                    if (!foundCourtyard && (ContainsAny(rt, "courtyard", "garden") || ContainsAny(id, "courtyard", "garden")))
                    {
                        _courtyardAnchor = c;
                        foundCourtyard = true;
                    }
                    else if (!foundDining && room.FloorIndex == 0 && (ContainsAny(rt, "dining") || ContainsAny(id, "dining")))
                    {
                        _diningAnchor = c;
                        foundDining = true;
                    }
                    else if (!foundKitchen && room.FloorIndex == 0 && (ContainsAny(rt, "kitchen") || ContainsAny(id, "kitchen")))
                    {
                        kitchenCenter = c;
                        foundKitchen = true;
                    }
                    else if (!foundAtrium && room.FloorIndex == 0 && (ContainsAny(rt, "living", "atrium") || ContainsAny(id, "living", "atrium")))
                    {
                        _atriumHubAnchor = c;
                        foundAtrium = true;
                    }
                    else if (!foundSuite && room.FloorIndex == 0 && (string.Equals(id, "R101", StringComparison.OrdinalIgnoreCase) || ContainsAny(rt, "resident_", "suite", "bedroom")))
                    {
                        _careSuiteAnchor = c;
                        foundSuite = true;
                    }
                    else if (!foundRehab && room.FloorIndex==1 && (ContainsAny(rt, "rehab", "therapy") || ContainsAny(id, "rehab")))
                    {
                        _rehabHallAnchor = c;
                        foundRehab = true;
                    }
                    else if (!foundGrandActivity && room.FloorIndex==2 && (ContainsAny(rt, "grand_activity") || (room.FloorIndex == 2 && ContainsAny(id, "activity"))))
                    {
                        _grandActivityAnchor = c;
                        foundGrandActivity = true;
                    }
                }

                if (foundDining && foundKitchen)
                {
                    _kitchenDiningAnchor = Vector3.Lerp(_diningAnchor, kitchenCenter, 0.36f);
                }
                else if (foundDining)
                {
                    _kitchenDiningAnchor = _diningAnchor;
                }
            }
        }

        public void SetActiveFloorIndex(int floorIndex)
        {
            _activeFloorIndex = floorIndex;
            _trackSectionHeight = floorIndex >= 0;
            if (floorIndex < 0)
            {
                _targetFocusY = (_floorCount > 1) ? (_floorCount - 1) * _floorHeightMeters * 0.42f : 0f;
            }
            else
            {
                Vector3 offset = ResolveFloorOffset(floorIndex);
                _targetFocusY = Mathf.Max(0, floorIndex) * _floorHeightMeters + offset.y;
            }

            _desiredTarget.y = _targetFocusY;
        }

        public void SetFloorCutawayFraming(FloorCutawayMode mode, int floorIndex, float floorY, float totalBuildingHeight)
        {
            FloorViewMode viewMode = mode == FloorCutawayMode.AllFloors
                ? FloorViewMode.FullBuilding
                : FloorViewMode.StackedCutaway;
            SetFloorViewFraming(viewMode, floorIndex, new Vector3(0f, floorY, 0f), totalBuildingHeight);
        }

        public void SetFloorViewFraming(FloorViewMode mode, int floorIndex, Vector3 floorOrigin, float totalBuildingHeight)
        {
            FloorViewMode previousMode = _activeViewMode;
            _activeViewMode = mode;
            _trackSectionHeight = mode == FloorViewMode.SoloFloor || mode == FloorViewMode.StackedCutaway;
            _activeFloorIndex = mode == FloorViewMode.FullBuilding ? WardDioramaAssembler.AllFloorsIndex : floorIndex;

            if (_suppressFramingResetDuringAutoCutaway)
            {
                _targetFocusY = floorOrigin.y;
                if (!_trackSectionHeight) _desiredTarget.y = floorOrigin.y;
                _telephotoMacroActive = false;
                return;
            }
            _autoCutawayActive = false;

            switch (mode)
            {
                case FloorViewMode.FullBuilding:
                    _targetFocusY = totalBuildingHeight > _floorHeightMeters ? totalBuildingHeight * 0.28f : 0f;
                    _desiredPitchDeg = _allFloorsHeroPitchDeg;
                    if (_floorCount > 1)
                    {
                        _desiredYawDeg = _allFloorsHeroYawDeg;
                    }
                    if (_footprintBounds.size.x >= 68f && _floorCount > 1)
                    {
                        _telephotoMacroActive = true;
                        _telephotoFovDeg = 28.5f;
                    }
                    _desiredTarget = ClampTarget(new Vector3(_overviewAnchor.x, _targetFocusY, _overviewAnchor.z));
                    _desiredOrthoSize = Mathf.Clamp(_defaultOrthoSize, _minOrthoSize, _maxOrthoSize);
                    if (_telephotoMacroActive) _telephotoHalfSpan = _desiredOrthoSize;
                    break;

                case FloorViewMode.SoloFloor:
                    _telephotoMacroActive = false;
                    // Track the selected floor datum through the normal damped camera move.
                    _targetFocusY = floorOrigin.y;
                    _desiredPitchDeg = 43.5f;
                    if (previousMode == FloorViewMode.FullBuilding || previousMode == FloorViewMode.ExplodedDeck)
                    {
                        _desiredYawDeg = _defaultYawDeg;
                    }
                    _desiredTarget = ClampTarget(new Vector3(_footprintBounds.center.x + floorOrigin.x, _targetFocusY, _footprintBounds.center.z + floorOrigin.z));
                    _desiredOrthoSize = Mathf.Clamp(_soloFloorOrthoSize, _minOrthoSize, _maxOrthoSize);
                    break;

                case FloorViewMode.StackedCutaway:
                    _telephotoMacroActive = false;
                    _targetFocusY = floorOrigin.y;
                    _desiredPitchDeg = 42.0f;
                    if (previousMode == FloorViewMode.FullBuilding || previousMode == FloorViewMode.ExplodedDeck)
                    {
                        _desiredYawDeg = _isV21CampusLayout ? -16f : _defaultYawDeg;
                    }
                    _desiredTarget = ClampTarget(new Vector3(_footprintBounds.center.x + floorOrigin.x, _targetFocusY, _footprintBounds.center.z + floorOrigin.z));
                    _desiredOrthoSize = Mathf.Clamp(_soloFloorOrthoSize * 1.12f, _minOrthoSize, _maxOrthoSize);
                    break;

                case FloorViewMode.ExplodedDeck:
                    _telephotoMacroActive = false;
                    // Monument Valley / architectural flat-file drawer axonometric showing all 4 expanded decks
                    float stackCenterY = Mathf.Max(9.0f, (_floorCount - 1) * 11.5f * (_isV22VastWorldLayout ? 0.40f : 0.45f));
                    _targetFocusY = stackCenterY;
                    _desiredPitchDeg = _isV22VastWorldLayout ? 29.0f : 27.5f;
                    _desiredYawDeg = -24f;
                    _desiredTarget = ClampTarget(new Vector3(_footprintBounds.center.x - 2.0f, stackCenterY, _footprintBounds.center.z - 2.8f));
                    _desiredOrthoSize = Mathf.Clamp(_explodedOrthoSize, _minOrthoSize, _maxOrthoSize);
                    break;
            }
        }

        [field: NonSerialized] internal Action<int,bool> PresetSectionRequested { get; set; }
        public void ApplyPreset(DioramaCameraPreset preset, bool immediate = false)
        {
            if (!ExternalCameraControl)
            {
                if (preset == DioramaCameraPreset.RehabTherapyHall) PresetSectionRequested?.Invoke(1,immediate);
                else if (preset == DioramaCameraPreset.GrandActivityHall) PresetSectionRequested?.Invoke(2,immediate);
                else if (preset == DioramaCameraPreset.ConservatorySkyGarden && _activeViewMode != FloorViewMode.FullBuilding)
                    PresetSectionRequested?.Invoke(3,immediate);
            }
            _trackSectionHeight = preset == DioramaCameraPreset.OverviewPanorama &&
                (_activeViewMode == FloorViewMode.StackedCutaway || _activeViewMode == FloorViewMode.SoloFloor);
            if (immediate) _activeFocusY = _targetFocusY;
            _activePreset = preset;
            _followTransform = null;

            bool isFullBuildingMulti = _activeViewMode == FloorViewMode.FullBuilding && _floorCount > 1;
            int refFloor = _activeFloorIndex >= 0 ? _activeFloorIndex : 0;
            Vector3 refFloorOffset = ResolveFloorOffset(refFloor);
            Vector3 target;
            float ortho;
            float yaw;
            float pitch;

            switch (preset)
            {
                case DioramaCameraPreset.CourtyardGarden:
                    target = new Vector3(_courtyardAnchor.x, isFullBuildingMulti ? 1.2f : 0.4f, _courtyardAnchor.z);
                    ortho = Mathf.Clamp(_isV21CampusLayout ? 19.5f : _defaultOrthoSize * 0.50f, _minOrthoSize, _maxOrthoSize);
                    yaw = isFullBuildingMulti ? 140f : 18f;
                    pitch = isFullBuildingMulti ? 28.0f : 36.0f;
                    break;

                case DioramaCameraPreset.DiningLounge:
                    target = new Vector3(_diningAnchor.x, refFloor * _floorHeightMeters, _diningAnchor.z) + refFloorOffset;
                    ortho = Mathf.Clamp(_isV21CampusLayout ? 7.2f : 5.6f, _minOrthoSize, _maxOrthoSize);
                    yaw = -12f;
                    pitch = 42.0f;
                    break;

                case DioramaCameraPreset.KitchenDining:
                    target = new Vector3(_kitchenDiningAnchor.x, refFloor * _floorHeightMeters, _kitchenDiningAnchor.z) + refFloorOffset;
                    ortho = Mathf.Clamp(_isV21CampusLayout ? 8.8f : 6.4f, _minOrthoSize, _maxOrthoSize);
                    yaw = -10f;
                    pitch = 42.0f;
                    break;

                case DioramaCameraPreset.CareSuite:
                    target = new Vector3(_careSuiteAnchor.x, refFloor * _floorHeightMeters, _careSuiteAnchor.z) + refFloorOffset;
                    ortho = Mathf.Clamp(_isV21CampusLayout ? 5.2f : 4.6f, _minOrthoSize, _maxOrthoSize);
                    yaw = 14f;
                    pitch = 42.5f;
                    break;

                case DioramaCameraPreset.NightGlow:
                    if (_footprintBounds.size.x >= 68f && isFullBuildingMulti)
                    {
                        target = new Vector3(_overviewAnchor.x, _activeFocusY + 0.8f, _overviewAnchor.z + 1.0f);
                        ortho = Mathf.Clamp(_defaultOrthoSize * 1.01f, _minOrthoSize, _maxOrthoSize);
                        yaw = 144f;
                        pitch = 28.5f;
                    }
                    else if (_isV22VastWorldLayout && isFullBuildingMulti)
                    {
                        // Sweeping North-West 2700K miniature town & riverside canal jewel-box panorama
                        target = new Vector3(_campusBounds.center.x, _activeFocusY + 0.8f, _campusBounds.center.z + 2.4f);
                        ortho = Mathf.Clamp(_defaultOrthoSize * 1.00f, _minOrthoSize, _maxOrthoSize);
                        yaw = 144f;
                        pitch = 29.5f;
                    }
                    else if (_isV21CampusLayout && isFullBuildingMulti)
                    {
                        // Jewel-box North-West angle looking directly into the glowing healing garden, north canal, dining & 4F conservatory
                        target = new Vector3(_overviewAnchor.x, _activeFocusY + 0.6f, _overviewAnchor.z + 1.8f);
                        ortho = Mathf.Clamp(_defaultOrthoSize * 1.00f, _minOrthoSize, _maxOrthoSize);
                        yaw = 144f;
                        pitch = 30.0f;
                    }
                    else
                    {
                        target = new Vector3(_overviewAnchor.x, _activeFocusY + (isFullBuildingMulti ? 0.55f : 0f), _overviewAnchor.z);
                        ortho = Mathf.Clamp(_defaultOrthoSize * 1.00f, _minOrthoSize, _maxOrthoSize);
                        yaw = isFullBuildingMulti ? 144f : 14f;
                        pitch = isFullBuildingMulti ? 30.5f : 39.0f;
                    }
                    break;

                case DioramaCameraPreset.AtriumNurseHub:
                    target = new Vector3(_atriumHubAnchor.x, refFloor * _floorHeightMeters, _atriumHubAnchor.z) + refFloorOffset;
                    ortho = Mathf.Clamp(_isV21CampusLayout ? 10.5f : 7.0f, _minOrthoSize, _maxOrthoSize);
                    yaw = 4f;
                    pitch = 42.0f;
                    break;

                case DioramaCameraPreset.CampusSouthPlaza:
                    bool grandSouthPark = _campusBounds.size.x >= 145f && _campusBounds.size.z >= 120f;
                    target = new Vector3(_southPlazaAnchor.x, 1.2f, _southPlazaAnchor.z);
                    ortho = Mathf.Clamp(grandSouthPark ? 33.0f : (_isV22VastWorldLayout ? 25.5f : (_isV21CampusLayout ? 18.5f : 12.5f)), _minOrthoSize, _maxOrthoSize);
                    yaw = 26f;
                    pitch = grandSouthPark ? 27.5f : 35.0f;
                    break;

                case DioramaCameraPreset.RehabTherapyHall:
                    target = _rehabHallAnchor + (_activeViewMode == FloorViewMode.ExplodedDeck ? ResolveFloorOffset(1) : Vector3.zero);
                    ortho = Mathf.Clamp(_isV21CampusLayout ? 8.4f : 6.5f, _minOrthoSize, _maxOrthoSize);
                    yaw = -14f;
                    pitch = 41.5f;
                    break;

                case DioramaCameraPreset.GrandActivityHall:
                    target = _grandActivityAnchor + (_activeViewMode == FloorViewMode.ExplodedDeck ? ResolveFloorOffset(2) : Vector3.zero);
                    ortho = Mathf.Clamp(_isV21CampusLayout ? 8.4f : 6.5f, _minOrthoSize, _maxOrthoSize);
                    yaw = -14f;
                    pitch = 41.5f;
                    break;

                case DioramaCameraPreset.ConservatorySkyGarden:
                    target = (_activeViewMode == FloorViewMode.FullBuilding ? new Vector3(1.5f, 11.2f, 7.5f) : _skyGardenAnchor)
                        + (_activeViewMode == FloorViewMode.ExplodedDeck ? ResolveFloorOffset(3) : Vector3.zero);
                    ortho = _activeViewMode == FloorViewMode.FullBuilding ? 25.5f : 13.5f;
                    yaw = _activeViewMode == FloorViewMode.FullBuilding ? 24f : 22f;
                    pitch = _activeViewMode == FloorViewMode.FullBuilding ? 23.5f : 27.5f;
                    break;
                default: // OverviewPanorama
                    if (_activeViewMode == FloorViewMode.ExplodedDeck)
                    {
                        float stackCenterY = Mathf.Max(9.0f, (_floorCount - 1) * 11.5f * (_isV22VastWorldLayout ? 0.40f : 0.45f));
                        target = new Vector3(_footprintBounds.center.x - 2.0f, stackCenterY, _footprintBounds.center.z - 2.8f);
                        ortho = Mathf.Clamp(_explodedOrthoSize, _minOrthoSize, _maxOrthoSize);
                        yaw = -24f;
                        pitch = _isV22VastWorldLayout ? 29.0f : 27.5f;
                    }
                    else if (_activeViewMode == FloorViewMode.SoloFloor)
                    {
                        target = new Vector3(_footprintBounds.center.x, _activeFocusY, _footprintBounds.center.z);
                        ortho = Mathf.Clamp(_soloFloorOrthoSize, _minOrthoSize, _maxOrthoSize);
                        yaw = _defaultYawDeg;
                        pitch = 43.5f;
                    }
                    else if (_activeViewMode == FloorViewMode.StackedCutaway)
                    {
                        target = new Vector3(_footprintBounds.center.x, _activeFocusY, _footprintBounds.center.z);
                        ortho = Mathf.Clamp(_soloFloorOrthoSize * 1.12f, _minOrthoSize, _maxOrthoSize);
                        yaw = _isV21CampusLayout ? -16f : _defaultYawDeg;
                        pitch = 42.0f;
                    }
                    else
                    {
                        target = new Vector3(_overviewAnchor.x, _activeFocusY + (isFullBuildingMulti ? 0.55f : 0f), _overviewAnchor.z);
                        ortho = Mathf.Clamp(isFullBuildingMulti ? _defaultOrthoSize : _soloFloorOrthoSize, _minOrthoSize, _maxOrthoSize);
                        yaw = isFullBuildingMulti ? _allFloorsHeroYawDeg : _defaultYawDeg;
                        pitch = isFullBuildingMulti ? _allFloorsHeroPitchDeg : _pitchDeg;
                    }
                    break;
            }

            bool useTelephotoMacro = isFullBuildingMulti
                && _footprintBounds.size.x >= 68f
                && (preset == DioramaCameraPreset.OverviewPanorama || preset == DioramaCameraPreset.NightGlow);

            if (immediate)
            {
                if (useTelephotoMacro)
                {
                    SnapToTelephotoPose(target, ortho, yaw, pitch, 28.5f);
                }
                else
                {
                    SnapToPose(target, ortho, yaw, pitch);
                }
            }
            else
            {
                _telephotoMacroActive = useTelephotoMacro;
                if (useTelephotoMacro)
                {
                    _telephotoFovDeg = 28.5f;
                }
                _desiredTarget = ClampTarget(target);
                _desiredOrthoSize = Mathf.Clamp(ortho, _minOrthoSize, _maxOrthoSize);
                if (_telephotoMacroActive)
                {
                    _telephotoHalfSpan = _desiredOrthoSize;
                }
                _desiredYawDeg = Mathf.Repeat(yaw + 180f, 360f) - 180f;
                _desiredPitchDeg = Mathf.Clamp(pitch, 18f, 55f);
            }

            OnPresetChanged?.Invoke(preset);
        }

        public void SetZoomNormalized(float zoom01, bool immediate = false)
        {
            float clamped = Mathf.Clamp01(zoom01);
            float targetOrtho = Mathf.Lerp(_maxOrthoSize, _minOrthoSize, clamped);
            _desiredOrthoSize = Mathf.Clamp(targetOrtho, _minOrthoSize, _maxOrthoSize);
            if (immediate)
            {
                _currentOrthoSize = _desiredOrthoSize;
                _orthoVelocity = 0f;
                ApplyCameraTransformImmediate();
                NotifyZoomIfChanged(true);
            }
        }

        public void AdjustZoomByStep(float deltaNormalized)
        {
            SetZoomNormalized(CameraZoomNormalized + deltaNormalized, false);
        }

        public void FocusRoom(string roomId)
        {
            _telephotoMacroActive = false;
            _trackSectionHeight = false;
            if (string.IsNullOrEmpty(roomId) || !_roomCenters.TryGetValue(roomId, out Vector3 center))
            {
                return;
            }

            int roomFloor = _roomFloors.TryGetValue(roomId, out int f) ? f : 0;
            Vector3 livePos = center + ResolveFloorOffset(roomFloor);
            _followTransform = null;
            _desiredTarget = ClampTarget(livePos);
            _desiredOrthoSize = Mathf.Clamp(_focusRoomOrthoSize, _minOrthoSize, _maxOrthoSize);
        }

        public void FocusWorldPoint(Vector3 worldPoint, float targetOrthoSize = -1f)
        {
            _telephotoMacroActive = false;
            _trackSectionHeight = false;
            _followTransform = null;
            _desiredTarget = ClampTarget(worldPoint);
            if (targetOrthoSize > 0f)
            {
                _desiredOrthoSize = Mathf.Clamp(targetOrthoSize, _minOrthoSize, _maxOrthoSize);
            }
        }

        public void FocusAgent(Transform agentTransform)
        {
            if (agentTransform == null)
            {
                return;
            }

            _telephotoMacroActive = false;
            _followTransform = agentTransform;
            Vector3 p = agentTransform.position;
            _desiredTarget = ClampTarget(new Vector3(p.x, p.y + 0.6f, p.z));
            _desiredOrthoSize = Mathf.Clamp(_focusAgentOrthoSize, _minOrthoSize, _maxOrthoSize);
        }

        public void ClearAgentFollow()
        {
            _followTransform = null;
        }

        public void ResetView()
        {
            ApplyPreset(DioramaCameraPreset.OverviewPanorama, false);
        }

        public void SetTiltShiftEnabled(bool enabled)
        {
            if (_tiltShiftEnabled == enabled)
            {
                return;
            }

            _tiltShiftEnabled = enabled;
            OnTiltShiftChanged?.Invoke(_tiltShiftEnabled);
        }

        public void SetTiltShiftOverride(float? weight01, float? focusY = null, float? bandHalfWidth = null)
        {
            _tiltShiftWeightOverride = weight01.HasValue ? Mathf.Clamp01(weight01.Value) : (float?)null;
            _tiltShiftFocusYOverride = focusY.HasValue ? Mathf.Clamp(focusY.Value, 0.1f, 0.9f) : (float?)null;
            _tiltShiftBandOverride = bandHalfWidth.HasValue ? Mathf.Clamp(bandHalfWidth.Value, 0.05f, 0.45f) : (float?)null;
        }

        public void ClearTiltShiftOverride()
        {
            _tiltShiftWeightOverride = null;
            _tiltShiftFocusYOverride = null;
            _tiltShiftBandOverride = null;
        }

        public void FocusLandmarkVista(Vector3 suiteWorldPos, Vector3 landmarkWorldPos, bool immediate = false)
        {
            _followTransform = null;
            _trackSectionHeight = false;

            Vector3 midpoint = Vector3.Lerp(suiteWorldPos, landmarkWorldPos, 0.44f);
            midpoint.y = Mathf.Clamp(Mathf.Lerp(suiteWorldPos.y, landmarkWorldPos.y, 0.35f), 2.5f, 18f);

            Vector3 chordXZ = new Vector3(landmarkWorldPos.x - suiteWorldPos.x, 0f, landmarkWorldPos.z - suiteWorldPos.z);
            float dist = chordXZ.magnitude;
            float targetOrtho = Mathf.Clamp(dist * 0.42f + 22f, 32f, _maxOrthoSize);

            // Frame diagonally to the suite->landmark memory filament so the arching gold thread & glowing beacon stand out
            float chordAngle = dist > 1f ? Mathf.Atan2(chordXZ.x, chordXZ.z) * Mathf.Rad2Deg : 0f;
            float vistaYaw = Mathf.Repeat(chordAngle - 128f + 180f, 360f) - 180f;
            const float vistaPitch = 28.0f;

            if (immediate)
            {
                _currentTarget = midpoint;
                _desiredTarget = midpoint;
                _currentOrthoSize = targetOrtho;
                _desiredOrthoSize = targetOrtho;
                _currentYawDeg = vistaYaw;
                _desiredYawDeg = vistaYaw;
                _currentPitchDeg = vistaPitch;
                _desiredPitchDeg = vistaPitch;
                _targetVelocity = Vector3.zero;
                _orthoVelocity = 0f;
                _yawVelocity = 0f;
                _pitchVelocity = 0f;
                ApplyCameraTransformImmediate();
                NotifyZoomIfChanged(true);
            }
            else
            {
                _desiredTarget = midpoint;
                _desiredOrthoSize = targetOrtho;
                _desiredYawDeg = vistaYaw;
                _desiredPitchDeg = vistaPitch;
            }
        }

        private static float SmoothStep01(float edge0, float edge1, float value)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edge0, edge1, value));
        }

        private Vector4 ComputeEffectiveTiltShiftParams()
        {
            Camera cam = ControlledCamera;
            // Centered at 0.53 with +/-0.27 razor-sharp wedge ([0.26..0.80]) so 100% of QingHe's 4F roof corners,
            // full 2.8ha Waterfront Sanctuary Park & twin canal bridges stay crystal-sharp while foreground & 1.5km horizon skyline melt into bokeh.
            float focusY = _tiltShiftFocusYOverride ?? 0.53f;
            float bandHalf = _tiltShiftBandOverride ?? 0.27f;
            const float maxBlurPx = 5.2f;

            if (_tiltShiftWeightOverride.HasValue)
            {
                return new Vector4(focusY, bandHalf, maxBlurPx, _tiltShiftWeightOverride.Value);
            }

            if (!_tiltShiftEnabled || cam == null)
            {
                return new Vector4(focusY, bandHalf, maxBlurPx, 0f);
            }

            // Long-telephoto exhibition macro panorama mode (FOV ~28-30 deg)
            if (_telephotoMacroActive && !ExternalCameraControl)
            {
                float teleZoomW = SmoothStep01(27.5f, 36.5f, _telephotoHalfSpan);
                float teleModeW = (_activeViewMode == FloorViewMode.FullBuilding || _activeViewMode == FloorViewMode.ExplodedDeck)
                    ? 0.92f
                    : 0f;
                return new Vector4(focusY, bandHalf, maxBlurPx, Mathf.Clamp01(teleZoomW * teleModeW));
            }

            // Smoothly attenuate to 0.0 during eye-level perspective V4.0 Embodied Roleplay (1.08m wheelchair / 1.73m caregiver)
            if (!cam.orthographic)
            {
                float perspectiveAerialWeight = ExternalCameraControl
                    ? SmoothStep01(16.0f, 36.0f, cam.transform.position.y) * 0.65f
                    : 0f;
                return new Vector4(focusY, bandHalf, maxBlurPx, perspectiveAerialWeight);
            }

            // Smoothly attenuate to 0.0 when zooming into 4F Conservatory (<=27.5m), 1F-4F room cutaways, or single suites
            float ortho = cam.orthographicSize;
            float zoomWeight = SmoothStep01(27.5f, 36.5f, ortho);
            float modeWeight = (_activeViewMode == FloorViewMode.FullBuilding || _activeViewMode == FloorViewMode.ExplodedDeck)
                ? 0.92f
                : 0.12f * SmoothStep01(30.0f, 42.0f, ortho);

            float weight = Mathf.Clamp01(zoomWeight * modeWeight);
            return new Vector4(focusY, bandHalf, maxBlurPx, weight);
        }

        public void SnapToPose(Vector3 target, float orthoSize, float yawDeg, float pitchDeg = 40f)
        {
            _telephotoMacroActive = false;
            _followTransform = null;
            _currentPitchDeg = Mathf.Clamp(pitchDeg, 16f, 55f);
            _desiredPitchDeg = _currentPitchDeg;
            _currentTarget = ClampTarget(target);
            _desiredTarget = _currentTarget;
            _currentOrthoSize = Mathf.Clamp(orthoSize, _minOrthoSize, _maxOrthoSize);
            _desiredOrthoSize = _currentOrthoSize;
            _currentYawDeg = Mathf.Repeat(yawDeg + 180f, 360f) - 180f;
            _desiredYawDeg = _currentYawDeg;
            _targetVelocity = Vector3.zero;
            _orthoVelocity = 0f;
            _yawVelocity = 0f;
            _pitchVelocity = 0f;
            ApplyCameraTransformImmediate();
            NotifyZoomIfChanged(true);
        }

        /// <summary>
        /// Long-telephoto architectural model perspective lens (FOV ~28-30 deg, pitch ~22-25 deg)
        /// preserving miniature isometric clarity around QingHe while allowing the upper 25% of the frame
        /// to converge across Ring 1-3 skyscrapers into atmospheric rose-lavender / deep indigo horizon mist.
        /// </summary>
        public void SnapToTelephotoPose(
            Vector3 target,
            float verticalHalfSpanMeters,
            float yawDeg,
            float pitchDeg = 23.5f,
            float fovDeg = 28.5f)
        {
            _telephotoMacroActive = true;
            _telephotoFovDeg = Mathf.Clamp(fovDeg, 18f, 42f);
            _telephotoHalfSpan = Mathf.Clamp(verticalHalfSpanMeters, _minOrthoSize, _maxOrthoSize);
            _followTransform = null;
            _currentPitchDeg = Mathf.Clamp(pitchDeg, 16f, 55f);
            _desiredPitchDeg = _currentPitchDeg;
            _currentTarget = ClampTarget(target);
            _desiredTarget = _currentTarget;
            _currentOrthoSize = _telephotoHalfSpan;
            _desiredOrthoSize = _telephotoHalfSpan;
            _currentYawDeg = Mathf.Repeat(yawDeg + 180f, 360f) - 180f;
            _desiredYawDeg = _currentYawDeg;
            _targetVelocity = Vector3.zero;
            _orthoVelocity = 0f;
            _yawVelocity = 0f;
            _pitchVelocity = 0f;
            ApplyCameraTransformImmediate();
            NotifyZoomIfChanged(true);
        }

        private Vector3 ResolveFloorOffset(int floorIndex)
        {
            return _floorOffsetResolver != null ? _floorOffsetResolver(floorIndex) : Vector3.zero;
        }

        private bool EnsurePostFxMaterial()
        {
            if (_postFxMaterial != null)
            {
                return true;
            }

            Shader shader = _postFxShader != null ? _postFxShader : Shader.Find("Hidden/QingHe/DioramaPostFX");
            if (shader == null || !shader.isSupported)
            {
                return false;
            }

            _postFxMaterial = new Material(shader)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            return true;
        }

        private DioramaPostFxParams ResolveCurrentPostFxParams()
        {
            if (_lightingController != null)
            {
                return _lightingController.CurrentPostFx;
            }

            return new DioramaPostFxParams
            {
                Exposure = 1.02f,
                TonemapStrength = 0.72f,
                Saturation = 1.05f,
                BloomThreshold = 1.08f,
                BloomSoftKnee = 0.42f,
                BloomIntensity = 0.16f,
                BloomTint = new Color(1.00f, 0.92f, 0.78f, 1f),
                ShadowTintColor = Color.white,
                HighlightTintColor = Color.white,
                SplitToneStrength = 0.08f,
                VignetteStrength = 0.06f,
                VignetteColor = new Color(0.28f, 0.26f, 0.24f, 1f)
            };
        }

        private void HandleKeyboardShortcuts()
        {
            if (Input.imeCompositionMode != IMECompositionMode.Off)
            {
                Input.imeCompositionMode = IMECompositionMode.Off;
            }

            if (Input.GetKeyDown(KeyCode.R))
            {
                ResetView();
            }

            float dt = Time.unscaledDeltaTime;
            bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            float fastMul = shiftHeld ? 1.75f : 1.0f;

            // 45-degree crisp architectural snap rotation: Z / C or [ / ]
            if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.LeftBracket))
            {
                _desiredYawDeg = Mathf.Repeat(_desiredYawDeg - 45f + 180f, 360f) - 180f;
            }
            else if (Input.GetKeyDown(KeyCode.C) || Input.GetKeyDown(KeyCode.RightBracket))
            {
                _desiredYawDeg = Mathf.Repeat(_desiredYawDeg + 45f + 180f, 360f) - 180f;
            }

            // Smooth continuous horizontal rotation: Q / E, Comma / Period (< / >), or Alt + Left / Right Arrow
            float yawDir = 0f;
            if (Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.Comma) || (altHeld && Input.GetKey(KeyCode.LeftArrow)))
            {
                yawDir -= 1f;
            }
            if (Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.Period) || (altHeld && Input.GetKey(KeyCode.RightArrow)))
            {
                yawDir += 1f;
            }
            if (Mathf.Abs(yawDir) > 0.01f)
            {
                _desiredYawDeg = Mathf.Repeat(_desiredYawDeg + yawDir * _yawStepSpeed * fastMul * dt + 180f, 360f) - 180f;
            }

            // Smooth vertical pitch tilt (18..52 deg): Home / End or Alt + Up / Down Arrow
            float pitchDir = 0f;
            if (Input.GetKey(KeyCode.Home) || (altHeld && Input.GetKey(KeyCode.UpArrow)))
            {
                pitchDir += 1f;
            }
            if (Input.GetKey(KeyCode.End) || (altHeld && Input.GetKey(KeyCode.DownArrow)))
            {
                pitchDir -= 1f;
            }
            if (Mathf.Abs(pitchDir) > 0.01f)
            {
                _desiredPitchDeg = Mathf.Clamp(_desiredPitchDeg + pitchDir * 28f * fastMul * dt, 18f, 52f);
            }

            // Ground panning: WASD or Arrow keys (when Alt is not held)
            float moveX = 0f;
            float moveZ = 0f;
            if (Input.GetKey(KeyCode.A) || (!altHeld && Input.GetKey(KeyCode.LeftArrow))) moveX -= 1f;
            if (Input.GetKey(KeyCode.D) || (!altHeld && Input.GetKey(KeyCode.RightArrow))) moveX += 1f;
            if (Input.GetKey(KeyCode.W) || (!altHeld && Input.GetKey(KeyCode.UpArrow))) moveZ += 1f;
            if (Input.GetKey(KeyCode.S) || (!altHeld && Input.GetKey(KeyCode.DownArrow))) moveZ -= 1f;

            if (Mathf.Abs(moveX) > 0.01f || Mathf.Abs(moveZ) > 0.01f)
            {
                _followTransform = null;
                Quaternion yawRot = Quaternion.Euler(0f, _currentYawDeg, 0f);
                Vector3 right = yawRot * Vector3.right;
                Vector3 forward = yawRot * Vector3.forward;
                float speedScale = Mathf.Lerp(0.42f, 1.35f, Mathf.InverseLerp(_minOrthoSize, _maxOrthoSize, _currentOrthoSize)) * fastMul;
                Vector3 delta = (right * moveX + forward * moveZ).normalized * (_panKeyboardSpeed * speedScale * dt);
                _desiredTarget = ClampTarget(_desiredTarget + delta);
            }
        }

        public bool EvaluateProximityAutoCutawayImmediate()
        {
            if (ExternalCameraControl) return false;
            if ((!_cachedAssembler || !_cachedInteraction) && Time.unscaledTime >= _nextPeerLookupTime)
            {
                _nextPeerLookupTime = Time.unscaledTime + 2f;
                if (!_cachedAssembler) _cachedAssembler = FindObjectOfType<WardDioramaAssembler>();
                if (!_cachedInteraction) _cachedInteraction = FindObjectOfType<DioramaInteractionEffects>();
            }
            if (!_cachedAssembler) return false;

            bool restore = _autoCutawayActive && _desiredOrthoSize >= 34f;
            int targetFloor = WardDioramaAssembler.AllFloorsIndex;
            if (!restore)
            {
                if (_activeViewMode != FloorViewMode.FullBuilding || _floorCount <= 1 ||
                    _desiredOrthoSize > 18f || _currentOrthoSize > 19f) return false;
                Vector3 min = _footprintBounds.min, max = _footprintBounds.max;
                if (_desiredTarget.x < min.x - 1.5f || _desiredTarget.x > max.x + 1.5f ||
                    _desiredTarget.z < min.z - 1.5f || _desiredTarget.z > max.z + 1.5f) return false;
                string hoveredRoom = _cachedInteraction ? _cachedInteraction.HoveredRoomId : null;
                bool hoverNearTarget = !string.IsNullOrEmpty(hoveredRoom) &&
                    _roomFloors.TryGetValue(hoveredRoom, out targetFloor) &&
                    _roomCenters.TryGetValue(hoveredRoom, out var hoveredCenter) &&
                    (hoveredCenter - _desiredTarget).sqrMagnitude <= 49f;
                if (!hoverNearTarget)
                {
                    targetFloor = Mathf.Clamp(Mathf.RoundToInt(_desiredTarget.y / _floorHeightMeters), 0, _floorCount - 1);
                    float best = float.PositiveInfinity;
                    foreach (var pair in _roomCenters)
                    {
                        float distance = (pair.Value - _desiredTarget).sqrMagnitude;
                        if (distance >= best || !_roomFloors.TryGetValue(pair.Key, out var roomFloor)) continue;
                        best = distance;
                        targetFloor = roomFloor;
                    }
                }
            }

            _autoCutawayActive = !restore;
            _suppressFramingResetDuringAutoCutaway = true;
            try
            {
                if (!restore) _cachedAssembler.SetAutoFrontWallHalfDrop(true);
                _cachedAssembler.SetViewMode(restore ? FloorViewMode.FullBuilding : FloorViewMode.StackedCutaway, targetFloor, false);
            }
            finally
            {
                _suppressFramingResetDuringAutoCutaway = false;
            }
            return true;
        }

        private void HandleMousePanAndZoom()
        {
            bool pointerOverUi = _isPointerOverUi != null && _isPointerOverUi();
            bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

            if (!pointerOverUi)
            {
                float scroll = Input.mouseScrollDelta.y;
                if (Mathf.Abs(scroll) > 0.001f)
                {
                    Ray cursorRay = ControlledCamera.ScreenPointToRay(Input.mousePosition);
                    Plane focusPlane = new Plane(Vector3.up, new Vector3(0f, _currentTarget.y, 0f));
                    float prevDesired = _desiredOrthoSize;
                    float nextDesired = Mathf.Clamp(prevDesired * Mathf.Pow(0.87f, scroll), _minOrthoSize, _maxOrthoSize);
                    _desiredOrthoSize = nextDesired;
                    if (focusPlane.Raycast(cursorRay, out float enter) && enter > 0f && enter < 1500f)
                    {
                        Vector3 cursorWorld = cursorRay.GetPoint(enter);
                        float zoomFraction = 1f - nextDesired / Mathf.Max(.01f, prevDesired);
                        _desiredTarget = ClampTarget(_desiredTarget + (cursorWorld - _desiredTarget) * (zoomFraction * .68f));
                        if (Mathf.Abs(zoomFraction) > .01f) _followTransform = null;
                    }
                }

                // Right-mouse drag OR Alt + Left-mouse drag: smooth 360° Yaw + Pitch orbit!
                if (Input.GetMouseButtonDown(1) || (altHeld && Input.GetMouseButtonDown(0)))
                {
                    _isOrbitDragging = true;
                    _isDragging = false;
                    _leftCandidate = false;
                    _lastMousePos = Input.mousePosition;
                }
                else if (Input.GetMouseButtonDown(2))
                {
                    _isDragging = true;
                    _isOrbitDragging = false;
                    _lastMousePos = Input.mousePosition;
                    _followTransform = null;
                }
                else if (Input.GetMouseButtonDown(0))
                {
                    _leftCandidate = true;
                    _leftDownPos = Input.mousePosition;
                    _lastMousePos = Input.mousePosition;
                }
            }

            if (_leftCandidate && Input.GetMouseButton(0) && !_isOrbitDragging)
            {
                if (!_isDragging && (Input.mousePosition - _leftDownPos).sqrMagnitude > 36f)
                {
                    _isDragging = true;
                    _lastMousePos = Input.mousePosition;
                    _followTransform = null;
                }
            }

            if (Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1) || Input.GetMouseButtonUp(2))
            {
                if (!Input.GetMouseButton(1) && !(altHeld && Input.GetMouseButton(0)))
                {
                    _isOrbitDragging = false;
                }
                if (!Input.GetMouseButton(0) && !Input.GetMouseButton(2))
                {
                    _isDragging = false;
                }
                if (Input.GetMouseButtonUp(0))
                {
                    _leftCandidate = false;
                }
            }

            if (_isOrbitDragging && Screen.height > 10)
            {
                Vector3 deltaPx = Input.mousePosition - _lastMousePos;
                _lastMousePos = Input.mousePosition;
                _desiredYawDeg = Mathf.Repeat(_desiredYawDeg + deltaPx.x * 0.24f + 180f, 360f) - 180f;
                _desiredPitchDeg = Mathf.Clamp(_desiredPitchDeg - deltaPx.y * 0.15f, 18f, 52f);
            }
            else if (_isDragging && Screen.height > 10)
            {
                Vector3 deltaPx = Input.mousePosition - _lastMousePos;
                _lastMousePos = Input.mousePosition;

                float unitsPerPixel = (_currentOrthoSize * 2f) / Screen.height;
                Quaternion yawRot = Quaternion.Euler(0f, _currentYawDeg, 0f);
                Vector3 right = yawRot * Vector3.right;
                Vector3 forward = yawRot * Vector3.forward;

                float sinPitch = Mathf.Max(0.45f, Mathf.Sin(_currentPitchDeg * Mathf.Deg2Rad));
                Vector3 worldDelta = (-right * deltaPx.x - forward * (deltaPx.y / sinPitch)) * unitsPerPixel;
                _desiredTarget = ClampTarget(_desiredTarget + worldDelta);
            }
        }

        private Vector3 ClampTarget(Vector3 target)
        {
            Bounds clampBounds = _campusBounds.size.sqrMagnitude > _footprintBounds.size.sqrMagnitude
                ? _campusBounds
                : _footprintBounds;
            target.x = Mathf.Clamp(target.x, clampBounds.min.x - _panMarginMeters, clampBounds.max.x + _panMarginMeters);
            target.z = Mathf.Clamp(target.z, clampBounds.min.z - _panMarginMeters - 12f, clampBounds.max.z + _panMarginMeters + 6f);
            float maxY = Mathf.Max(48f, _floorCount * 14.0f);
            target.y = Mathf.Clamp(target.y, -1.5f, maxY);
            return target;
        }

        private void ApplyCameraTransformImmediate()
        {
            if (ExternalCameraControl) return;
            if (_camera == null)
            {
                _camera = GetComponent<Camera>();
            }
            if (_camera == null)
            {
                return;
            }

            _camera.allowHDR = true;
            Quaternion rot = Quaternion.Euler(_currentPitchDeg, _currentYawDeg, 0f);
            if (_telephotoMacroActive)
            {
                _camera.orthographic = false;
                _camera.fieldOfView = _telephotoFovDeg;
                _camera.nearClipPlane = 1.5f;
                _camera.farClipPlane = 3200f;
                float halfFovRad = Mathf.Max(0.08f, _telephotoFovDeg * 0.5f * Mathf.Deg2Rad);
                float teleDist = _telephotoHalfSpan / Mathf.Tan(halfFovRad);
                transform.position = _currentTarget + rot * new Vector3(0f, 0f, -teleDist);
                transform.rotation = rot;
                return;
            }

            _camera.orthographic = true;
            _camera.nearClipPlane = 0.5f;
            _camera.farClipPlane = 2600f;
            Vector3 offset = rot * new Vector3(0f, 0f, -_orbitDistance);
            transform.position = _currentTarget + offset;
            transform.rotation = rot;
            _camera.orthographicSize = _currentOrthoSize;
        }

        private void NotifyZoomIfChanged(bool force)
        {
            float zoom = CameraZoomNormalized;
            CameraZoomTier tier = ComputeZoomTier(zoom);
            if (force || tier != _lastNotifiedTier || Mathf.Abs(zoom - _lastNotifiedZoom) > 0.008f)
            {
                _lastNotifiedZoom = zoom;
                _lastNotifiedTier = tier;
                OnZoomChanged?.Invoke(zoom, tier);
            }
        }

        private static CameraZoomTier ComputeZoomTier(float zoomNormalized)
        {
            if (zoomNormalized < 0.35f) return CameraZoomTier.WideOverview;
            if (zoomNormalized < 0.68f) return CameraZoomTier.MidArchitectural;
            return CameraZoomTier.CloseDetail;
        }

        private static bool ContainsAny(string text, params string[] tokens)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < tokens.Length; i++)
            {
                if (text.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
