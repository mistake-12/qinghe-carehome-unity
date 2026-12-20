using System;
using System.Collections.Generic;
using QingHeCareHome.Core;
using QingHeCareHome.World;
using UnityEngine;
using CoreConnectionState = QingHeCareHome.Core.ConnectionState;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// V3.0 & V4.0 Bridge binder subscribing to ICareHomeRuntimeService.Events and all LookDev/World
    /// controllers (WardDioramaAssembler, DioramaCameraController, DioramaLightingController,
    /// WeatherAtmosphereController, AmbientSoundscapeController, RoleplayController,
    /// DreamscapeTheaterController, CinemaDirectorController) to drive QingHeHudManager cleanly.
    /// </summary>
    public sealed class HudBridgeBinder : MonoBehaviour
    {
        [SerializeField] private MonoBehaviour _runtimeServiceBehaviour = null;
        [SerializeField] private QingHeHudManager _hudManager = null;
        [SerializeField] private DioramaCameraController _cameraController = null;
        [SerializeField] private DioramaLightingController _lightingController = null;
        [SerializeField] private WeatherAtmosphereController _weatherController = null;
        [SerializeField] private AmbientSoundscapeController _soundscapeController = null;
        [SerializeField] private WardDioramaAssembler _assembler = null;
        [SerializeField] private DioramaInteractionEffects _interactionEffects = null;
        [SerializeField] private WorldBridgeBinder _worldBinder = null;
        [SerializeField] private MetropolisEmpathySpectacleController _spectacleController = null;
        [SerializeField] private RoleplayController _roleplayController = null;
        [SerializeField] private DreamscapeTheaterController _dreamscapeController = null;
        [SerializeField] private CinemaDirectorController _cinemaDirector = null;

        private readonly HudHistoryBuffer _history = new HudHistoryBuffer();
        private readonly List<WorldMarkerData> _worldMarkers = new List<WorldMarkerData>(160);
        private readonly HudFrameSnapshot _reusableFrameSnapshot = new HudFrameSnapshot();

        [NonSerialized] private ICareHomeRuntimeService _runtime;
        [NonSerialized] private GameplayDialogueController _dialogueController;
        [NonSerialized] private Func<float> _cachedZoomProvider;
        [NonSerialized] private Func<int, float> _cachedFloorYResolver;
        [NonSerialized] private Func<string, Transform> _cachedAgentTfResolver;
        [NonSerialized] private string _hoveredRoomId;
        [NonSerialized] private string _selectedAgentId;
        [NonSerialized] private HudFloorViewMode _activeViewMode = HudFloorViewMode.FullBuilding;
        [NonSerialized] private int _selectedFloorIndex;
        [NonSerialized] private int _activeFloorIndex = WardDioramaAssembler.AllFloorsIndex;
        [NonSerialized] private HudExperienceMode _experienceMode = HudExperienceMode.Diorama;
        [NonSerialized] private HudRoleplayRole _roleplayRole = HudRoleplayRole.Caregiver;
        [NonSerialized] private HudWeatherPreset _weatherPreset = HudWeatherPreset.Sunny;
        [NonSerialized] private bool _tiltShiftEnabled = true;
        [NonSerialized] private HudEmpathyBloomMode _empathyBloomMode = HudEmpathyBloomMode.AutoSimulation;
        [NonSerialized] private bool _urbanPulseEnabled = true;
        [NonSerialized] private bool _wasPlayingBeforeScrub;
        [NonSerialized] private bool _subscribed;

        private void OnEnable() => TryBind();
        private void Start() => TryBind();
        private void OnDisable() => Unbind();

        public void Configure(
            ICareHomeRuntimeService runtime,
            QingHeHudManager hudManager,
            DioramaCameraController cameraController,
            DioramaInteractionEffects interactionEffects,
            WorldBridgeBinder worldBinder)
        {
            Configure(
                runtime,
                hudManager,
                cameraController,
                _lightingController,
                _assembler,
                interactionEffects,
                worldBinder);
        }

        public void Configure(
            ICareHomeRuntimeService runtime,
            QingHeHudManager hudManager,
            DioramaCameraController cameraController,
            DioramaLightingController lightingController,
            WardDioramaAssembler assembler,
            DioramaInteractionEffects interactionEffects,
            WorldBridgeBinder worldBinder)
        {
            ConfigureV4(
                runtime,
                hudManager,
                cameraController,
                lightingController,
                _weatherController,
                _soundscapeController,
                assembler,
                interactionEffects,
                worldBinder,
                _roleplayController,
                _dreamscapeController,
                _cinemaDirector);
        }

        public void ConfigureV4(
            ICareHomeRuntimeService runtime,
            QingHeHudManager hudManager,
            DioramaCameraController cameraController,
            DioramaLightingController lightingController,
            WeatherAtmosphereController weatherController,
            AmbientSoundscapeController soundscapeController,
            WardDioramaAssembler assembler,
            DioramaInteractionEffects interactionEffects,
            WorldBridgeBinder worldBinder,
            RoleplayController roleplayController,
            DreamscapeTheaterController dreamscapeController,
            CinemaDirectorController cinemaDirector)
        {
            Unbind();
            _runtime = runtime;
            _hudManager = hudManager;
            _cameraController = cameraController;
            _lightingController = lightingController;
            _weatherController = weatherController;
            _soundscapeController = soundscapeController;
            _assembler = assembler;
            _interactionEffects = interactionEffects;
            _worldBinder = worldBinder;
            _roleplayController = roleplayController;
            _dreamscapeController = dreamscapeController;
            _cinemaDirector = cinemaDirector;
            TryBind();
        }

        public void SetSpectacleController(MetropolisEmpathySpectacleController spectacleController)
        {
            if (_spectacleController == spectacleController)
            {
                return;
            }

            bool wasSubscribed = _subscribed;
            if (wasSubscribed)
            {
                WireSpectacleEvents(false);
            }

            _spectacleController = spectacleController;

            if (wasSubscribed)
            {
                WireSpectacleEvents(true);
                SyncSpectacleVisuals();
            }
        }

        private void TryBind()
        {
            if (_subscribed || _hudManager == null) return;

            if (_runtime == null && _runtimeServiceBehaviour != null)
            {
                _runtime = _runtimeServiceBehaviour as ICareHomeRuntimeService;
            }

            if (_runtime == null)
            {
                MonoBehaviour[] all = FindObjectsOfType<MonoBehaviour>();
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] is ICareHomeRuntimeService found)
                    {
                        _runtime = found;
                        break;
                    }
                }
            }

            if (_cameraController == null) _cameraController = FindObjectOfType<DioramaCameraController>();
            if (_lightingController == null) _lightingController = FindObjectOfType<DioramaLightingController>();
            if (_weatherController == null) _weatherController = FindObjectOfType<WeatherAtmosphereController>();
            if (_soundscapeController == null) _soundscapeController = FindObjectOfType<AmbientSoundscapeController>();
            if (_assembler == null) _assembler = FindObjectOfType<WardDioramaAssembler>();
            if (_interactionEffects == null) _interactionEffects = FindObjectOfType<DioramaInteractionEffects>();
            if (_worldBinder == null) _worldBinder = FindObjectOfType<WorldBridgeBinder>();
            if (_spectacleController == null)
            {
                _spectacleController = MetropolisEmpathySpectacleController.Instance
                    ?? FindObjectOfType<MetropolisEmpathySpectacleController>();
            }
            if (_roleplayController == null) _roleplayController = FindObjectOfType<RoleplayController>();
            if (_dialogueController == null)
            {
                _dialogueController = GameplayDialogueController.Instance
                    ?? FindObjectOfType<GameplayDialogueController>();
            }
            if (_dreamscapeController == null) _dreamscapeController = FindObjectOfType<DreamscapeTheaterController>();
            if (_cinemaDirector == null) _cinemaDirector = FindObjectOfType<CinemaDirectorController>();

            if (_runtime == null || _runtime.Events == null) return;

            _hudManager.InitializeIfNeeded();
            if (_cameraController != null)
            {
                _hudManager.SetWorldCamera(_cameraController.ControlledCamera);
                _cachedZoomProvider = () => _cameraController.CameraZoomNormalized;
                _hudManager.SetZoomProvider(_cachedZoomProvider);
                _cameraController.SetPointerOverUiGate(_hudManager.IsPointerOverHud);
            }

            if (_assembler != null)
            {
                _cachedFloorYResolver = _assembler.GetFloorYOffset;
                _cachedAgentTfResolver = _assembler.GetAgentTransform;
                _hudManager.SetFloorOffsetProvider(_assembler.GetFloorCurrentWorldOffset);
                SyncFloorStateFromAssembler();
                _hudManager.SetAutoHalfWallVisual(_assembler.AutoFrontWallHalfDrop);
            }

            _interactionEffects?.SetPointerOverUiGate(_hudManager.IsPointerOverHud);

            WireHudEvents(true);
            WireWorldEvents(true);
            WireRuntimeEvents(true);
            _subscribed = true;

            _hudManager.SetFloorViewModeVisual(_activeViewMode, _selectedFloorIndex);

            if (_lightingController != null)
            {
                _hudManager.SetLightingPresetVisual(
                    MapFromWorldLighting(_lightingController.ActivePreset),
                    _lightingController.CurrentPeriodLabelZh);
            }

            if (_weatherController != null)
            {
                _weatherPreset = HudDtoMapper.MapWeather(_weatherController.ActiveWeather);
                _hudManager.SetWeatherVisual(_weatherPreset);
            }

            if (_soundscapeController != null)
            {
                _hudManager.SetSoundMutedVisual(_soundscapeController.IsMuted);
            }

            if (_cameraController != null)
            {
                _hudManager.SetCameraPresetVisual(MapFromWorldCamera(_cameraController.ActivePreset));
                _tiltShiftEnabled = _cameraController.TiltShiftEnabled;
                _hudManager.SetTiltShiftVisual(_tiltShiftEnabled);
            }

            SyncSpectacleVisuals();

            SyncTimelineAnchorsFromRuntime();
            SyncDreamscapeNodesFromRuntime();

            if (_runtime.Metadata != null) HandleMetadataChanged(_runtime.Metadata);
            if (_runtime.CurrentFrame != null) HandleFrameUpdated(_runtime.CurrentFrame);
        }

        private void Unbind()
        {
            if (!_subscribed) return;
            WireHudEvents(false);
            WireWorldEvents(false);
            WireRuntimeEvents(false);
            _subscribed = false;
        }

        private void WireRuntimeEvents(bool subscribe)
        {
            CareHomeEventBus bus = _runtime?.Events;
            if (bus == null) return;

            if (subscribe)
            {
                bus.MetadataChanged += HandleMetadataChanged;
                bus.FrameUpdated += HandleFrameUpdated;
                bus.TimelineSeek += HandleRuntimeTimelineSeek;
                bus.TimelineAnchorsUpdated += HandleTimelineAnchorsUpdated;
                bus.ArmChanged += HandleArmOrRegimeReset;
                bus.RegimeChanged += HandleArmOrRegimeReset;
                bus.AgentSelected += HandleAgentSelected;
                bus.RoomHovered += HandleRoomHovered;
                bus.DreamUpdated += HandleDreamUpdated;
                bus.ConnectionStateChanged += HandleConnectionChanged;
                bus.RoleplayDialogueResolved += HandleRoleplayDialogueResolved;
                bus.ExperienceModeChanged += HandleExperienceModeChanged;
                bus.RoleplayRoleChanged += HandleRoleplayRoleChanged;
                bus.WeatherChanged += HandleRuntimeWeatherChanged;
                bus.PhotoModeChanged += HandleRuntimePhotoModeChanged;
                bus.DreamRibbonSelected += HandleDreamRibbonSelected;
            }
            else
            {
                bus.MetadataChanged -= HandleMetadataChanged;
                bus.FrameUpdated -= HandleFrameUpdated;
                bus.TimelineSeek -= HandleRuntimeTimelineSeek;
                bus.TimelineAnchorsUpdated -= HandleTimelineAnchorsUpdated;
                bus.ArmChanged -= HandleArmOrRegimeReset;
                bus.RegimeChanged -= HandleArmOrRegimeReset;
                bus.AgentSelected -= HandleAgentSelected;
                bus.RoomHovered -= HandleRoomHovered;
                bus.DreamUpdated -= HandleDreamUpdated;
                bus.ConnectionStateChanged -= HandleConnectionChanged;
                bus.RoleplayDialogueResolved -= HandleRoleplayDialogueResolved;
                bus.ExperienceModeChanged -= HandleExperienceModeChanged;
                bus.RoleplayRoleChanged -= HandleRoleplayRoleChanged;
                bus.WeatherChanged -= HandleRuntimeWeatherChanged;
                bus.PhotoModeChanged -= HandleRuntimePhotoModeChanged;
                bus.DreamRibbonSelected -= HandleDreamRibbonSelected;
            }
        }

        private void WireWorldEvents(bool subscribe)
        {
            if (_assembler != null)
            {
                if (subscribe)
                {
                    _assembler.OnFloorViewModeChanged += HandleWorldFloorViewModeChanged;
                    _assembler.OnAutoFrontWallHalfDropChanged += HandleWorldAutoHalfWallChanged;
                    _assembler.OnManifestAssembled += HandleWorldManifestAssembled;
                }
                else
                {
                    _assembler.OnFloorViewModeChanged -= HandleWorldFloorViewModeChanged;
                    _assembler.OnAutoFrontWallHalfDropChanged -= HandleWorldAutoHalfWallChanged;
                    _assembler.OnManifestAssembled -= HandleWorldManifestAssembled;
                }
            }

            if (_cameraController != null)
            {
                if (subscribe)
                {
                    _cameraController.OnPresetChanged += HandleWorldCameraPresetChanged;
                    _cameraController.OnTiltShiftChanged += HandleWorldTiltShiftChanged;
                }
                else
                {
                    _cameraController.OnPresetChanged -= HandleWorldCameraPresetChanged;
                    _cameraController.OnTiltShiftChanged -= HandleWorldTiltShiftChanged;
                }
            }

            WireSpectacleEvents(subscribe);

            if (_lightingController != null)
            {
                if (subscribe) _lightingController.OnLightingStateChanged += HandleWorldLightingStateChanged;
                else _lightingController.OnLightingStateChanged -= HandleWorldLightingStateChanged;
            }

            if (_weatherController != null)
            {
                if (subscribe) _weatherController.OnWeatherChanged += HandleWorldWeatherChanged;
                else _weatherController.OnWeatherChanged -= HandleWorldWeatherChanged;
            }

            if (_interactionEffects != null)
            {
                if (subscribe)
                {
                    _interactionEffects.OnRoomClicked += HandleWorldRoomClickedForContext;
                    _interactionEffects.OnWorldDoubleClickDropRequested += HandleWorldDoubleClickDrop;
                }
                else
                {
                    _interactionEffects.OnRoomClicked -= HandleWorldRoomClickedForContext;
                    _interactionEffects.OnWorldDoubleClickDropRequested -= HandleWorldDoubleClickDrop;
                }
            }

            if (_roleplayController != null)
            {
                if (subscribe)
                {
                    _roleplayController.OnRoleplayStateChanged += HandleWorldRoleplayStateChanged;
                    _roleplayController.OnNearbyInteractableChanged += HandleWorldRoleplayNearbyChanged;
                    _roleplayController.OnReticleHintChanged += HandleWorldRoleplayReticleHintChanged;
                }
                else
                {
                    _roleplayController.OnRoleplayStateChanged -= HandleWorldRoleplayStateChanged;
                    _roleplayController.OnNearbyInteractableChanged -= HandleWorldRoleplayNearbyChanged;
                    _roleplayController.OnReticleHintChanged -= HandleWorldRoleplayReticleHintChanged;
                }
            }

            WireDialogueEvents(subscribe);

            if (_dreamscapeController != null)
            {
                if (subscribe)
                {
                    _dreamscapeController.OnDreamscapeChanged += HandleWorldDreamscapeChanged;
                    _dreamscapeController.OnRibbonClicked += HandleDreamRibbonSelected;
                }
                else
                {
                    _dreamscapeController.OnDreamscapeChanged -= HandleWorldDreamscapeChanged;
                    _dreamscapeController.OnRibbonClicked -= HandleDreamRibbonSelected;
                }
            }

            if (_cinemaDirector != null)
            {
                if (subscribe)
                {
                    _cinemaDirector.OnTourStateChanged += HandleWorldCinemaTourChanged;
                    _cinemaDirector.OnPhotoModeChanged += HandleRuntimePhotoModeChanged;
                }
                else
                {
                    _cinemaDirector.OnTourStateChanged -= HandleWorldCinemaTourChanged;
                    _cinemaDirector.OnPhotoModeChanged -= HandleRuntimePhotoModeChanged;
                }
            }
        }

        private void WireHudEvents(bool subscribe)
        {
            if (_hudManager == null) return;
            if (subscribe)
            {
                _hudManager.OnArmSelected += HandleUiArmSelected;
                _hudManager.OnRegimeSelected += HandleUiRegimeSelected;
                _hudManager.OnLiveModeToggled += HandleUiLiveModeToggled;
                _hudManager.OnPlayPauseClicked += HandleUiPlayPause;
                _hudManager.OnSpeedSelected += HandleUiSpeed;
                _hudManager.OnCameraResetClicked += HandleUiCameraReset;
                _hudManager.OnCameraPresetSelected += HandleUiCameraPresetSelected;
                _hudManager.OnLightingPresetSelected += HandleUiLightingPresetSelected;
                _hudManager.OnFloorSelected += HandleUiFloorSelected;
                _hudManager.OnFloorViewModeSelected += HandleUiFloorViewModeSelected;
                _hudManager.OnFloorStepRequested += HandleUiFloorStepRequested;
                _hudManager.OnAutoHalfWallToggled += HandleUiAutoHalfWallToggled;
                _hudManager.OnRoomFocusRequested += HandleUiRoomFocus;
                _hudManager.OnChartMetricChanged += HandleUiChartMetricChanged;
                _hudManager.OnBottomBarExpandedChanged += HandleUiBottomBarExpandedChanged;
                _hudManager.OnDreamDiffRequested += HandleUiDreamDiffRequested;
                _hudManager.OnAgentDrawerClosed += HandleUiDrawerClosed;

                _hudManager.OnTimelineScrubBegin += HandleUiTimelineScrubBegin;
                _hudManager.OnTimelineScrubTick += HandleUiTimelineScrubTick;
                _hudManager.OnTimelineScrubEnd += HandleUiTimelineScrubEnd;
                _hudManager.OnTimelineAnchorClicked += HandleUiTimelineAnchorClicked;

                _hudManager.OnContextFollowRequested += HandleUiContextFollow;
                _hudManager.OnContextInspectMemoryCardRequested += HandleUiContextInspectMemoryCard;
                _hudManager.OnContextViewDreamRequested += HandleUiContextViewDream;
                _hudManager.OnContextCutFloorRequested += HandleUiContextCutFloor;
                _hudManager.OnContextOpenProfileRequested += HandleUiContextOpenProfile;
                _hudManager.OnDrawerFollowAgentRequested += HandleUiFollowAgentById;

                _hudManager.OnRoleplayToggleRequested += HandleUiRoleplayToggled;
                _hudManager.OnRoleplayRoleSelected += HandleUiRoleplayRoleSelected;
                _hudManager.OnRoleplayDialogueChoiceSelected += HandleUiRoleplayDialogueChoice;
                _hudManager.OnRoleplayBranchOptionSelected += HandleUiRoleplayBranchOptionSelected;
                _hudManager.OnRoleplayDialogueSessionCloseRequested += HandleUiRoleplayDialogueSessionClose;
                _hudManager.OnRoleplayPrimaryInteractClicked += HandleUiRoleplayPrimaryInteract;
                _hudManager.OnRoleplaySecondaryInteractClicked += HandleUiRoleplaySecondaryInteract;
                _hudManager.OnRoleplayElevatorFloorRequested += HandleUiRoleplayElevatorFloor;
                _hudManager.OnDreamscapeToggleRequested += HandleUiDreamscapeToggled;
                _hudManager.OnDreamRibbonSelected += HandleUiDreamRibbonSelected;
                _hudManager.OnDreamOpenFullDiffRequested += HandleUiDreamOpenFullDiff;
                _hudManager.OnWeatherSelected += HandleUiWeatherSelected;
                _hudManager.OnTiltShiftToggled += HandleUiTiltShiftToggled;
                _hudManager.OnEmpathyBloomModeSelected += HandleUiEmpathyBloomModeSelected;
                _hudManager.OnUrbanPulseToggled += HandleUiUrbanPulseToggled;
                _hudManager.OnPastLifeLandmarkFocusRequested += HandleUiPastLifeLandmarkFocus;
                _hudManager.OnCinemaTourToggled += HandleUiCinemaTourToggled;
                _hudManager.OnSoundMuteToggled += HandleUiSoundMuteToggled;
                _hudManager.OnPhotoModeChanged += HandleUiPhotoModeChanged;
                _hudManager.OnCaptureExhibitionPngRequested += HandleUiCaptureExhibitionPng;
            }
            else
            {
                _hudManager.OnArmSelected -= HandleUiArmSelected;
                _hudManager.OnRegimeSelected -= HandleUiRegimeSelected;
                _hudManager.OnLiveModeToggled -= HandleUiLiveModeToggled;
                _hudManager.OnPlayPauseClicked -= HandleUiPlayPause;
                _hudManager.OnSpeedSelected -= HandleUiSpeed;
                _hudManager.OnCameraResetClicked -= HandleUiCameraReset;
                _hudManager.OnCameraPresetSelected -= HandleUiCameraPresetSelected;
                _hudManager.OnLightingPresetSelected -= HandleUiLightingPresetSelected;
                _hudManager.OnFloorSelected -= HandleUiFloorSelected;
                _hudManager.OnFloorViewModeSelected -= HandleUiFloorViewModeSelected;
                _hudManager.OnFloorStepRequested -= HandleUiFloorStepRequested;
                _hudManager.OnAutoHalfWallToggled -= HandleUiAutoHalfWallToggled;
                _hudManager.OnRoomFocusRequested -= HandleUiRoomFocus;
                _hudManager.OnChartMetricChanged -= HandleUiChartMetricChanged;
                _hudManager.OnBottomBarExpandedChanged -= HandleUiBottomBarExpandedChanged;
                _hudManager.OnDreamDiffRequested -= HandleUiDreamDiffRequested;
                _hudManager.OnAgentDrawerClosed -= HandleUiDrawerClosed;

                _hudManager.OnTimelineScrubBegin -= HandleUiTimelineScrubBegin;
                _hudManager.OnTimelineScrubTick -= HandleUiTimelineScrubTick;
                _hudManager.OnTimelineScrubEnd -= HandleUiTimelineScrubEnd;
                _hudManager.OnTimelineAnchorClicked -= HandleUiTimelineAnchorClicked;

                _hudManager.OnContextFollowRequested -= HandleUiContextFollow;
                _hudManager.OnContextInspectMemoryCardRequested -= HandleUiContextInspectMemoryCard;
                _hudManager.OnContextViewDreamRequested -= HandleUiContextViewDream;
                _hudManager.OnContextCutFloorRequested -= HandleUiContextCutFloor;
                _hudManager.OnContextOpenProfileRequested -= HandleUiContextOpenProfile;
                _hudManager.OnDrawerFollowAgentRequested -= HandleUiFollowAgentById;

                _hudManager.OnRoleplayToggleRequested -= HandleUiRoleplayToggled;
                _hudManager.OnRoleplayRoleSelected -= HandleUiRoleplayRoleSelected;
                _hudManager.OnRoleplayDialogueChoiceSelected -= HandleUiRoleplayDialogueChoice;
                _hudManager.OnRoleplayBranchOptionSelected -= HandleUiRoleplayBranchOptionSelected;
                _hudManager.OnRoleplayDialogueSessionCloseRequested -= HandleUiRoleplayDialogueSessionClose;
                _hudManager.OnRoleplayPrimaryInteractClicked -= HandleUiRoleplayPrimaryInteract;
                _hudManager.OnRoleplaySecondaryInteractClicked -= HandleUiRoleplaySecondaryInteract;
                _hudManager.OnRoleplayElevatorFloorRequested -= HandleUiRoleplayElevatorFloor;
                _hudManager.OnDreamscapeToggleRequested -= HandleUiDreamscapeToggled;
                _hudManager.OnDreamRibbonSelected -= HandleUiDreamRibbonSelected;
                _hudManager.OnDreamOpenFullDiffRequested -= HandleUiDreamOpenFullDiff;
                _hudManager.OnWeatherSelected -= HandleUiWeatherSelected;
                _hudManager.OnTiltShiftToggled -= HandleUiTiltShiftToggled;
                _hudManager.OnEmpathyBloomModeSelected -= HandleUiEmpathyBloomModeSelected;
                _hudManager.OnUrbanPulseToggled -= HandleUiUrbanPulseToggled;
                _hudManager.OnPastLifeLandmarkFocusRequested -= HandleUiPastLifeLandmarkFocus;
                _hudManager.OnCinemaTourToggled -= HandleUiCinemaTourToggled;
                _hudManager.OnSoundMuteToggled -= HandleUiSoundMuteToggled;
                _hudManager.OnPhotoModeChanged -= HandleUiPhotoModeChanged;
                _hudManager.OnCaptureExhibitionPngRequested -= HandleUiCaptureExhibitionPng;
            }
        }

        private void SyncFloorStateFromAssembler()
        {
            if (_assembler == null) return;
            _activeViewMode = MapFromWorldViewMode(_assembler.ActiveViewMode);
            _selectedFloorIndex = _assembler.SelectedFloorIndex;
            _activeFloorIndex = _assembler.ActiveFloorIndex;
        }

        private void SyncTimelineAnchorsFromRuntime()
        {
            if (_runtime == null || _hudManager == null) return;

            TimelineRangeDto range = _runtime.TimelineRange;
            int minTick = range != null && range.min_tick > 0 ? range.min_tick : 360;
            int maxTick = range != null && range.max_tick > minTick ? range.max_tick : 4320;

            IReadOnlyList<TimelineAnchorDto> rawAnchors = range?.anchors ?? _runtime.TimelineAnchors;
            List<TimelineAnchorViewModel> anchors = rawAnchors != null && rawAnchors.Count > 0
                ? HudDtoMapper.MapTimelineAnchors(rawAnchors)
                : HudHistoryBuffer.BuildFallbackChronologyAnchors(minTick, maxTick);

            _hudManager.SetTimelineRangeAndAnchors(minTick, maxTick, anchors);
        }

        private void SyncDreamscapeNodesFromRuntime()
        {
            if (_runtime == null || _hudManager == null) return;
            IReadOnlyList<DreamRibbonNodeDto> nodes = _runtime.GetDreamscapeNodes();
            if (nodes != null && nodes.Count > 0)
            {
                List<DreamRibbonViewModel> mapped = HudDtoMapper.MapDreamRibbonNodes(nodes);
                for (int i = 0; i < mapped.Count; i++)
                {
                    DreamRibbonViewModel node = mapped[i];
                    if (node != null)
                    {
                        node.PastLifeLandmark = ResolvePastLifeLandmark(node.AgentId, node.AgentName, null);
                    }
                }
                _hudManager.SetDreamscapeRibbonNodes(mapped);
            }
        }

        private void HandleMetadataChanged(TraceMetadataDto meta)
        {
            _history.ApplyMetadata(meta);
            SyncTimelineAnchorsFromRuntime();
            SyncDreamscapeNodesFromRuntime();
        }

        private void HandleRuntimeTimelineSeek(int tick)
        {
            if (_runtime == null) return;
            IReadOnlyList<SimulationFrameDto> slice = _runtime.GetHistorySlice(tick, 96);
            if (slice != null && slice.Count > 0)
            {
                _history.ReplaceHistorySlice(slice, tick);
            }
        }

        private void HandleTimelineAnchorsUpdated(TimelineRangeDto range)
        {
            if (range == null || _hudManager == null) return;
            int minTick = range.min_tick > 0 ? range.min_tick : 360;
            int maxTick = range.max_tick > minTick ? range.max_tick : 4320;
            List<TimelineAnchorViewModel> anchors = range.anchors != null && range.anchors.Length > 0
                ? HudDtoMapper.MapTimelineAnchors(range.anchors)
                : HudHistoryBuffer.BuildFallbackChronologyAnchors(minTick, maxTick);
            _hudManager.SetTimelineRangeAndAnchors(minTick, maxTick, anchors);
        }

        private void HandleFrameUpdated(SimulationFrameDto frame)
        {
            if (frame == null || _hudManager == null || _runtime == null) return;

            if (_dialogueController == null && GameplayDialogueController.Instance != null)
            {
                _dialogueController = GameplayDialogueController.Instance;
                if (_subscribed)
                {
                    WireDialogueEvents(true);
                }
            }

            _history.IngestFrame(frame);

            RoomManifestDto manifest = _assembler?.CurrentManifest ?? _runtime.RoomManifest;
            int floorCount = _assembler != null
                ? Math.Max(1, _assembler.FloorCount)
                : (manifest?.floors != null ? Math.Max(1, manifest.floors.Length) : 4);

            if (_assembler != null)
            {
                SyncFloorStateFromAssembler();
            }

            string periodLabelZh = _lightingController != null ? _lightingController.CurrentPeriodLabelZh : null;
            HudLightingPreset lightingPreset = _lightingController != null
                ? MapFromWorldLighting(_lightingController.ActivePreset)
                : HudLightingPreset.Auto;
            HudCameraPreset cameraPreset = _cameraController != null
                ? MapFromWorldCamera(_cameraController.ActivePreset)
                : HudCameraPreset.OverviewPanorama;

            TimelineRangeDto range = _runtime.TimelineRange;
            int minTick = range != null && range.min_tick > 0 ? range.min_tick : 360;
            int maxTick = range != null && range.max_tick > minTick ? range.max_tick : 4320;
            bool autoHalfWall = _assembler != null ? _assembler.AutoFrontWallHalfDrop : true;

            HudFrameSnapshot hudFrame = HudDtoMapper.MapFrameInto(
                _reusableFrameSnapshot,
                frame,
                _runtime.IsPlaying,
                _runtime.Speed,
                _runtime.ActiveMode,
                _runtime.State,
                floorCount,
                _activeFloorIndex,
                manifest,
                periodLabelZh,
                lightingPreset,
                cameraPreset,
                _activeViewMode,
                _selectedFloorIndex,
                autoHalfWall,
                _weatherPreset,
                _experienceMode,
                _roleplayRole,
                minTick,
                maxTick,
                _tiltShiftEnabled,
                _empathyBloomMode,
                _urbanPulseEnabled);

            hudFrame.InferenceMode = _runtime.Metadata?.inference_mode;
            _hudManager.RenderFrame(hudFrame);
            if (_hudManager.IsBottomBarExpanded)
            {
                PushActiveComparisonChart(frame.arm_id);
            }
            RefreshWorldMarkers(frame);

            if (_soundscapeController != null && _cameraController != null)
            {
                float camElev = _cameraController.ControlledCamera != null
                    ? _cameraController.ControlledCamera.transform.position.y
                    : 24f;
                _soundscapeController.SetExperienceContext(
                    HudDtoMapper.MapExperienceMode(_experienceMode),
                    frame.minute_of_day,
                    camElev);
            }

            if (!string.IsNullOrEmpty(_selectedAgentId) && _hudManager.IsDrawerOpen)
            {
                AgentStateDto ag = FindAgentInFrame(frame, _selectedAgentId);
                if (ag != null)
                {
                    AgentProfileSnapshot prof = _history.BuildProfile(ag);
                    AttachPastLifeLandmark(prof, ag);
                    _hudManager.UpdateCharacterProfile(prof);
                }
            }
        }

        private void HandleArmOrRegimeReset(string _)
        {
            _history.ResetDynamicHistory();
            _hudManager?.ClearEventStream();
            SyncTimelineAnchorsFromRuntime();
        }

        private void HandleAgentSelected(string agentId)
        {
            _selectedAgentId = agentId;
            if (string.IsNullOrEmpty(agentId))
            {
                _hudManager?.CloseCharacterDrawer(false);
                _hudManager?.CloseSpatialContextCard(false);
                if (_experienceMode != HudExperienceMode.QoderDreamscape)
                {
                    _spectacleController?.ClearFocusedLandmark();
                }
                if (_runtime?.CurrentFrame != null) RefreshWorldMarkers(_runtime.CurrentFrame);
                return;
            }

            AgentStateDto ag = FindAgentInFrame(_runtime?.CurrentFrame, agentId);
            if (ag == null) return;

            if (_assembler != null && (_assembler.ActiveViewMode == FloorViewMode.FullBuilding || !_assembler.IsFloorVisible(ag.floor_index)))
            {
                _assembler.SetActiveFloor(ag.floor_index);
            }

            AgentProfileSnapshot profile = _history.BuildProfile(ag);
            AttachPastLifeLandmark(profile, ag);
            AgentDreamBundle dream = HudDtoMapper.MapDreamBundle(_runtime?.GetDream(agentId));
            _hudManager.OpenCharacterDrawer(profile, dream);

            if (ag.role == Role.resident)
            {
                _spectacleController?.FocusPastLifeLandmark(agentId, profile?.PastLifeLandmark?.LandmarkId, triggerWave: false);
            }

            // Right Profile Drawer already provides full actions (Room/Follow/MemoryCard/Landmark/Dream);
            // keep SpatialContextMicroCard closed while Drawer is open so it never obscures speech bubbles or bed interiors.
            _hudManager.CloseSpatialContextCard(false);

            if (_runtime?.CurrentFrame != null) RefreshWorldMarkers(_runtime.CurrentFrame);
        }

        private void HandleWorldRoomClickedForContext(string roomId)
        {
            if (string.IsNullOrEmpty(roomId) || _experienceMode != HudExperienceMode.Diorama) return;

            RoomManifestDto manifest = _assembler?.CurrentManifest ?? _runtime?.RoomManifest;
            RoomDefinitionDto room = FindRoomDefinition(manifest, roomId);
            if (room == null) return;

            // Show delicate contextual floating action micro-card for single suites and key halls
            string roomType = (room.room_type ?? string.Empty).ToLowerInvariant();
            if (roomType.Contains("corridor") || roomType.Contains("stair")) return;

            AgentStateDto occupant = FindResidentInRoom(_runtime?.CurrentFrame, roomId);
            float floorY = _assembler != null ? _assembler.GetFloorYOffset(room.floor_index) : room.floor_index * 3.2f;
            Vector3 center = room.center != null && room.center.Length >= 2
                ? new Vector3((float)room.center[0], floorY + 1.5f, (float)room.center[1])
                : new Vector3(0f, floorY + 1.5f, 0f);

            string title = occupant != null
                ? $"{room.room_id} · {HudDtoMapper.FormatAgentDisplayName(occupant.name ?? occupant.agent_id, occupant.role)}"
                : (string.IsNullOrEmpty(room.display_name) ? room.room_id : room.display_name);

            _hudManager.ShowSpatialContextCard(new SpatialContextTarget
            {
                IsAgent = occupant != null,
                TargetId = occupant != null ? occupant.agent_id : room.room_id,
                DisplayName = title,
                SubtitleZh = $"{room.floor_index + 1}F (+{floorY:F1}m) · {(roomType.StartsWith("resident_", StringComparison.Ordinal) ? "独立单间套房" : "公共照护空间")}",
                RoomId = room.room_id,
                FloorIndex = room.floor_index,
                HasCueCard = occupant != null && _history.GetCueCardForAgent(occupant) != null,
                IsSentinel = occupant != null && (_history.GetAgentStatic(occupant.agent_id)?.is_sentinel ?? false),
                WorldPosition = center,
                FollowTransform = null,
                HeightOffset = 1.6f
            });
        }

        private void HandleRoomHovered(string roomId)
        {
            _hoveredRoomId = roomId;
            if (_runtime?.CurrentFrame != null) RefreshWorldMarkers(_runtime.CurrentFrame);
        }

        private void HandleDreamUpdated(AgentDreamBundleDto dreamDto)
        {
            if (dreamDto == null || !string.Equals(dreamDto.agent_id, _selectedAgentId, StringComparison.OrdinalIgnoreCase)) return;
            _hudManager?.UpdateCharacterDreamBundle(HudDtoMapper.MapDreamBundle(dreamDto));
        }

        private void HandleConnectionChanged(CoreConnectionState _)
        {
            if (_runtime?.CurrentFrame != null) HandleFrameUpdated(_runtime.CurrentFrame);
        }

        private void HandleWorldFloorViewModeChanged(FloorViewMode mode, int activeFloorIndex)
        {
            _activeViewMode = MapFromWorldViewMode(mode);
            _activeFloorIndex = activeFloorIndex;
            _selectedFloorIndex = _assembler != null
                ? _assembler.SelectedFloorIndex
                : (activeFloorIndex >= 0 ? activeFloorIndex : _selectedFloorIndex);

            _hudManager?.SetFloorViewModeVisual(_activeViewMode, _selectedFloorIndex);
            if (_runtime?.CurrentFrame != null) HandleFrameUpdated(_runtime.CurrentFrame);
        }

        private void HandleWorldAutoHalfWallChanged(bool enabled) => _hudManager?.SetAutoHalfWallVisual(enabled);

        private void HandleWorldManifestAssembled()
        {
            if (_assembler != null)
            {
                SyncFloorStateFromAssembler();
                _hudManager?.SetFloorViewModeVisual(_activeViewMode, _selectedFloorIndex);
            }

            if (_runtime?.CurrentFrame != null) HandleFrameUpdated(_runtime.CurrentFrame);
        }

        private void HandleWorldCameraPresetChanged(DioramaCameraPreset preset)
        {
            _hudManager?.SetCameraPresetVisual(MapFromWorldCamera(preset));
            if (_runtime?.CurrentFrame != null) RefreshWorldMarkers(_runtime.CurrentFrame);
        }

        private void HandleWorldLightingStateChanged(DioramaLightingPreset preset, float _, string periodLabelZh) =>
            _hudManager?.SetLightingPresetVisual(MapFromWorldLighting(preset), periodLabelZh);

        private void HandleWorldWeatherChanged(WeatherPreset preset)
        {
            _weatherPreset = HudDtoMapper.MapWeather(preset);
            _hudManager?.SetWeatherVisual(_weatherPreset);
            _soundscapeController?.SetWeather(preset);
        }

        private void HandleRuntimeWeatherChanged(WeatherPreset preset)
        {
            _weatherPreset = HudDtoMapper.MapWeather(preset);
            _hudManager?.SetWeatherVisual(_weatherPreset);
        }

        private void HandleExperienceModeChanged(ExperienceMode mode)
        {
            _experienceMode = HudDtoMapper.MapExperienceMode(mode);
            _hudManager?.SetExperienceModeVisual(_experienceMode, _roleplayRole);
            if (_experienceMode == HudExperienceMode.QoderDreamscape)
            {
                SyncDreamscapeNodesFromRuntime();
            }
        }

        private void HandleRoleplayRoleChanged(RoleplayRole role)
        {
            _roleplayRole = HudDtoMapper.MapRoleplayRole(role);
            _hudManager?.SetRoleplayRoleVisual(_roleplayRole);
        }

        private void HandleWorldRoleplayStateChanged(bool active, RoleplayRole role)
        {
            _roleplayRole = HudDtoMapper.MapRoleplayRole(role);
            _experienceMode = active ? HudExperienceMode.EmbodiedRoleplay : HudExperienceMode.Diorama;
            if (active)
            {
                EnsureDialogueControllerBound();
                if (_roleplayController?.CurrentReticleHint != null)
                {
                    _hudManager?.UpdateRoleplayReticleHint(_roleplayController.CurrentReticleHint);
                }
            }
            _hudManager?.SetExperienceModeVisual(_experienceMode, _roleplayRole);
        }

        private void HandleWorldRoleplayReticleHintChanged(RoleplayReticleHint hint)
        {
            _hudManager?.UpdateRoleplayReticleHint(hint);
        }

        private void HandleWorldDoubleClickDrop(RoleplayDropTarget target)
        {
            if (_roleplayController == null || _roleplayController.IsActive)
            {
                return;
            }

            if (_dreamscapeController != null && _dreamscapeController.IsActive)
            {
                _dreamscapeController.SetDreamscapeActive(false);
            }

            _hudManager?.CloseSpatialContextCard(false);
            _hudManager?.CloseCharacterDrawer(false);
            _lightingController?.SetDreamscapeMode(false, 0f);
            _weatherController?.SetDreamscapeAtmosphere(false);
            _assembler?.SetPaperLanternMode(false, 0f);

            _roleplayController.EnterRoleplayAtTarget(HudDtoMapper.MapRoleplayRole(_roleplayRole), target);
        }

        private void EnsureDialogueControllerBound()
        {
            if (_dialogueController != null) return;
            _dialogueController = GameplayDialogueController.Instance
                ?? FindObjectOfType<GameplayDialogueController>();
            if (_dialogueController != null && _subscribed)
            {
                WireDialogueEvents(true);
            }
        }

        private void WireDialogueEvents(bool subscribe)
        {
            if (_dialogueController == null) return;
            if (subscribe)
            {
                _dialogueController.OnSessionUpdated -= HandleDialogueSessionUpdated;
                _dialogueController.OnTurnFeedbackRaised -= HandleDialogueTurnFeedback;
                _dialogueController.OnWorldEmpathyFeedbackRaised -= HandleWorldEmpathyFeedback;

                _dialogueController.OnSessionUpdated += HandleDialogueSessionUpdated;
                _dialogueController.OnTurnFeedbackRaised += HandleDialogueTurnFeedback;
                _dialogueController.OnWorldEmpathyFeedbackRaised += HandleWorldEmpathyFeedback;
            }
            else
            {
                _dialogueController.OnSessionUpdated -= HandleDialogueSessionUpdated;
                _dialogueController.OnTurnFeedbackRaised -= HandleDialogueTurnFeedback;
                _dialogueController.OnWorldEmpathyFeedbackRaised -= HandleWorldEmpathyFeedback;
            }
        }

        private void HandleDialogueSessionUpdated(DialogueSessionSnapshot session)
        {
            _hudManager?.RenderRoleplayDialogueSession(session);
        }

        private void HandleDialogueTurnFeedback(DialogueTurnFeedback feedback)
        {
            _hudManager?.ShowRoleplayTurnFeedback(feedback);
        }

        private void HandleWorldEmpathyFeedback(WorldEmpathyFeedbackEvent evt)
        {
            _hudManager?.ShowRoleplayWorldEmpathyFeedback(evt);
        }

        private void HandleUiRoleplayBranchOptionSelected(int index)
        {
            EnsureDialogueControllerBound();
            _dialogueController?.SelectOptionByIndex(index);
        }

        private void HandleUiRoleplayDialogueSessionClose()
        {
            EnsureDialogueControllerBound();
            _dialogueController?.CloseSession();
        }

        private void HandleUiRoleplayPrimaryInteract()
        {
            _roleplayController?.ExecutePrimaryInteract();
        }

        private void HandleUiRoleplaySecondaryInteract()
        {
            _roleplayController?.ExecuteSecondaryInteract();
        }

        private void HandleUiRoleplayElevatorFloor(int floorIndex)
        {
            _roleplayController?.RequestElevatorToFloor(floorIndex);
        }

        private void HandleWorldRoleplayNearbyChanged(string residentId, string roomId)
        {
            if (string.IsNullOrEmpty(residentId))
            {
                _hudManager?.SetRoleplayNearbyInteractable(null);
                return;
            }

            AgentStateDto ag = FindAgentInFrame(_runtime?.CurrentFrame, residentId);
            CueCardDto cardDto = _history.GetCueCardForAgent(ag);
            BedsideCueCardData card = HudDtoMapper.MapCueCard(cardDto, ag != null && ag.memory_card_active);
            string name = ag != null ? HudDtoMapper.FormatAgentDisplayName(ag.name ?? ag.agent_id, ag.role) : residentId;
            if (card != null)
            {
                card.PastLifeLandmark = ResolvePastLifeLandmark(residentId, name, card);
            }
            string topic = card?.SoothingTopics != null && card.SoothingTopics.Length > 0
                ? card.SoothingTopics[0]
                : (card?.BiographicalAnchors != null && card.BiographicalAnchors.Length > 0 ? card.BiographicalAnchors[0] : "年轻时的往事");

            _hudManager?.SetRoleplayNearbyInteractable(new RoleplayPromptViewModel
            {
                ResidentAgentId = residentId,
                ResidentName = name,
                RoomId = roomId ?? ag?.room_id,
                RoomDisplayName = _history.GetRoomDisplayName(roomId ?? ag?.room_id),
                Mood = ag != null ? (float)ag.mood : 0.65f,
                Agitation = ag?.agitation.HasValue == true ? (float)ag.agitation.Value : 0.18f,
                CueCard = card,
                WarmTopicAnchor = topic,
                RushedOptionTextZh = "“阿姨快点换洗吧，后面还有几位老人等着呢。”",
                WarmOptionTextZh = $"“不着急，咱们慢慢来。听说您很喜欢聊起「{topic}」，能给我讲讲吗？”"
            });
        }

        private void HandleRoleplayDialogueResolved(RoleplayDialogueOutcomeDto outcome)
        {
            if (outcome == null) return;
            _hudManager?.ShowRoleplayDialogueOutcome(HudDtoMapper.MapRoleplayOutcome(outcome));
        }

        private void HandleWorldDreamscapeChanged(bool active)
        {
            _experienceMode = active ? HudExperienceMode.QoderDreamscape : HudExperienceMode.Diorama;
            _lightingController?.SetDreamscapeMode(active, active ? 1f : 0f);
            _weatherController?.SetDreamscapeAtmosphere(active);
            _assembler?.SetPaperLanternMode(active, active ? 1f : 0f);
            if (active) SyncDreamscapeNodesFromRuntime();
            _hudManager?.SetExperienceModeVisual(_experienceMode, _roleplayRole);
        }

        private void HandleDreamRibbonSelected(DreamRibbonNodeDto node)
        {
            if (node == null) return;
            DreamRibbonViewModel vm = HudDtoMapper.MapDreamRibbonNode(node);
            if (vm != null)
            {
                vm.PastLifeLandmark = ResolvePastLifeLandmark(vm.AgentId, vm.AgentName, null);
                _spectacleController?.FocusPastLifeLandmark(vm.AgentId, vm.PastLifeLandmark?.LandmarkId, triggerWave: true);
            }
            _hudManager?.ShowDreamscapeTestimony(vm);
        }

        private void HandleWorldCinemaTourChanged(bool active) => _hudManager?.SetCinemaTourVisual(active);

        private void HandleRuntimePhotoModeChanged(bool active)
        {
            if (_hudManager != null && _hudManager.IsPhotoMode != active)
            {
                _hudManager.SetPhotoMode(active, true, false);
            }
        }

        // ---------- UI Command Handlers ----------

        private void HandleUiArmSelected(string armId) => _runtime?.SwitchArm(armId);
        private void HandleUiRegimeSelected(string regimeId) => _runtime?.SwitchRegime(regimeId);
        private void HandleUiLiveModeToggled(bool live) => _runtime?.SetMode(live ? DataSourceMode.Live : DataSourceMode.Replay);

        private void HandleUiPlayPause()
        {
            if (_runtime == null) return;
            if (_runtime.IsPlaying) _runtime.Pause();
            else _runtime.Play();
        }

        private void HandleUiSpeed(float speed) => _runtime?.SetSpeed(speed);
        private void HandleUiCameraReset() => _cameraController?.ResetView();

        private void HandleUiCameraPresetSelected(HudCameraPreset preset)
        {
            if (_cameraController == null) return;
            _cameraController.ApplyPreset(MapToWorldCamera(preset), false);
        }

        private void HandleUiLightingPresetSelected(HudLightingPreset preset)
        {
            if (_lightingController == null) return;
            if (preset == HudLightingPreset.Auto) _lightingController.ClearTimeOverride();
            else _lightingController.SetLightingPreset(MapToWorldLighting(preset));
        }

        private void HandleUiTimelineScrubBegin()
        {
            if (_runtime == null) return;
            _wasPlayingBeforeScrub = _runtime.IsPlaying;
            if (_runtime.IsPlaying) _runtime.Pause();
        }

        private void HandleUiTimelineScrubTick(int tick)
        {
            if (_runtime == null) return;
            _runtime.Seek(tick);
            IReadOnlyList<SimulationFrameDto> slice = _runtime.GetHistorySlice(tick, 96);
            if (slice != null && slice.Count > 0)
            {
                _history.ReplaceHistorySlice(slice, tick);
                if (_hudManager != null && _hudManager.IsBottomBarExpanded)
                {
                    PushActiveComparisonChart(_runtime.CurrentFrame?.arm_id);
                }
            }
        }

        private void HandleUiTimelineScrubEnd(int tick)
        {
            if (_runtime == null) return;
            _runtime.Seek(tick);
            IReadOnlyList<SimulationFrameDto> slice = _runtime.GetHistorySlice(tick, 96);
            if (slice != null && slice.Count > 0)
            {
                _history.ReplaceHistorySlice(slice, tick);
                if (_hudManager != null && _hudManager.IsBottomBarExpanded)
                {
                    PushActiveComparisonChart(_runtime.CurrentFrame?.arm_id);
                }
            }

            if (_wasPlayingBeforeScrub)
            {
                _runtime.Play();
            }
        }

        private void HandleUiTimelineAnchorClicked(TimelineAnchorViewModel anchor)
        {
            if (_runtime == null) return;
            if (!string.IsNullOrEmpty(anchor.AnchorId))
            {
                _runtime.JumpToAnchor(anchor.AnchorId, true);
            }

            _runtime.Seek(anchor.Tick);
            if (!string.IsNullOrEmpty(anchor.RoomId))
            {
                HandleUiRoomFocus(anchor.RoomId);
            }
        }

        private void HandleUiFloorViewModeSelected(HudFloorViewMode mode)
        {
            _activeViewMode = mode;
            if (_assembler != null)
            {
                _assembler.SetViewMode(MapToWorldViewMode(mode), null, false);
                SyncFloorStateFromAssembler();
            }

            _hudManager?.SetFloorViewModeVisual(_activeViewMode, _selectedFloorIndex);
            if (_runtime?.CurrentFrame != null) RefreshWorldMarkers(_runtime.CurrentFrame);
        }

        private void HandleUiFloorStepRequested(int delta)
        {
            if (_assembler != null)
            {
                _assembler.StepFloor(delta, false);
                SyncFloorStateFromAssembler();
            }
            else
            {
                _selectedFloorIndex = Mathf.Clamp(_selectedFloorIndex + delta, 0, 3);
                _activeFloorIndex = _selectedFloorIndex;
                _activeViewMode = HudFloorViewMode.StackedCutaway;
                _worldBinder?.SetActiveFloor(_selectedFloorIndex);
            }

            _hudManager?.SetFloorViewModeVisual(_activeViewMode, _selectedFloorIndex);
            if (_runtime?.CurrentFrame != null) RefreshWorldMarkers(_runtime.CurrentFrame);
        }

        private void HandleUiFloorSelected(int floorIndex)
        {
            if (_assembler != null)
            {
                _assembler.SetActiveFloor(floorIndex);
                SyncFloorStateFromAssembler();
            }
            else
            {
                _activeFloorIndex = floorIndex;
                if (floorIndex < 0) _activeViewMode = HudFloorViewMode.FullBuilding;
                else
                {
                    _selectedFloorIndex = floorIndex;
                    if (_activeViewMode == HudFloorViewMode.FullBuilding) _activeViewMode = HudFloorViewMode.StackedCutaway;
                }
                _worldBinder?.SetActiveFloor(floorIndex);
            }

            _hudManager?.SetFloorViewModeVisual(_activeViewMode, _selectedFloorIndex);
            if (_runtime?.CurrentFrame != null) RefreshWorldMarkers(_runtime.CurrentFrame);
        }

        private void HandleUiAutoHalfWallToggled(bool enabled) => _assembler?.SetAutoFrontWallHalfDrop(enabled);

        private void HandleUiRoomFocus(string roomId)
        {
            if (string.IsNullOrEmpty(roomId)) return;

            int roomFloor = FindRoomFloor(roomId);
            if (roomFloor >= 0 && _assembler != null
                && (_assembler.ActiveViewMode == FloorViewMode.FullBuilding || _assembler.SelectedFloorIndex != roomFloor))
            {
                string lower = roomId.ToLowerInvariant();
                if (!lower.Contains("courtyard") && !lower.Contains("garden") && !lower.Contains("plaza"))
                {
                    _assembler.SetActiveFloor(roomFloor);
                }
            }

            _runtime?.FocusRoom(roomId);
        }

        private void HandleUiContextFollow(SpatialContextTarget target)
        {
            if (target == null) return;
            if (target.IsAgent)
            {
                HandleUiFollowAgentById(target.TargetId);
            }
            else if (!string.IsNullOrEmpty(target.RoomId))
            {
                HandleUiRoomFocus(target.RoomId);
            }
        }

        private void HandleUiFollowAgentById(string agentId)
        {
            if (string.IsNullOrEmpty(agentId) || _cameraController == null) return;
            Transform tf = _assembler != null ? _assembler.GetAgentTransform(agentId) : null;
            if (tf != null)
            {
                _cameraController.FocusAgent(tf);
            }
        }

        private void HandleUiContextInspectMemoryCard(SpatialContextTarget target)
        {
            if (target == null) return;
            AgentStateDto ag = target.IsAgent
                ? FindAgentInFrame(_runtime?.CurrentFrame, target.TargetId)
                : FindResidentInRoom(_runtime?.CurrentFrame, target.RoomId);
            if (ag == null) return;

            CueCardDto cardDto = _history.GetCueCardForAgent(ag);
            if (cardDto != null)
            {
                string name = HudDtoMapper.FormatAgentDisplayName(ag.name ?? ag.agent_id, ag.role);
                BedsideCueCardData mappedCard = HudDtoMapper.MapCueCard(cardDto, ag.memory_card_active);
                if (mappedCard != null)
                {
                    mappedCard.PastLifeLandmark = ResolvePastLifeLandmark(ag.agent_id, name, mappedCard);
                }
                _hudManager.OpenBedsideMemoryCardModal(
                    mappedCard,
                    name,
                    _history.GetRoomDisplayName(ag.room_id),
                    ag.agent_id);
                if (ag.role == Role.resident)
                {
                    _spectacleController?.FocusPastLifeLandmark(ag.agent_id, mappedCard?.PastLifeLandmark?.LandmarkId, triggerWave: false);
                }
            }
        }

        private void HandleUiContextViewDream(SpatialContextTarget target)
        {
            if (target == null || !target.IsAgent) return;
            _runtime?.SelectAgent(target.TargetId);
            _hudManager.SetDrawerDreamTab(true);
            _hudManager.CloseSpatialContextCard(false);
        }

        private void HandleUiContextCutFloor(SpatialContextTarget target)
        {
            if (target == null) return;
            if (_assembler != null && target.FloorIndex >= 0)
            {
                _assembler.SetViewMode(FloorViewMode.StackedCutaway, target.FloorIndex, false);
                SyncFloorStateFromAssembler();
                _hudManager.SetFloorViewModeVisual(_activeViewMode, _selectedFloorIndex);
            }

            if (!string.IsNullOrEmpty(target.RoomId))
            {
                _runtime?.FocusRoom(target.RoomId);
            }
        }

        private void HandleUiContextOpenProfile(SpatialContextTarget target)
        {
            if (target == null || !target.IsAgent) return;
            _runtime?.SelectAgent(target.TargetId);
            _hudManager.SetDrawerDreamTab(false);
            _hudManager.CloseSpatialContextCard(false);
        }

        private void HandleUiRoleplayToggled(bool enable)
        {
            if (enable)
            {
                if (_dreamscapeController != null && _dreamscapeController.IsActive)
                {
                    _dreamscapeController.SetDreamscapeActive(false);
                }

                _lightingController?.SetDreamscapeMode(false, 0f);
                _weatherController?.SetDreamscapeAtmosphere(false);
                _assembler?.SetPaperLanternMode(false, 0f);

                if (_roleplayController != null)
                {
                    _roleplayController.EnterRoleplay(HudDtoMapper.MapRoleplayRole(_roleplayRole), null);
                }
                else
                {
                    _experienceMode = HudExperienceMode.EmbodiedRoleplay;
                    _hudManager.SetExperienceModeVisual(_experienceMode, _roleplayRole);
                }
            }
            else
            {
                if (_roleplayController != null && _roleplayController.IsActive)
                {
                    _roleplayController.ExitRoleplay();
                }
                else
                {
                    _experienceMode = HudExperienceMode.Diorama;
                    _hudManager.SetExperienceModeVisual(_experienceMode, _roleplayRole);
                }
            }
        }

        private void HandleUiRoleplayRoleSelected(HudRoleplayRole role)
        {
            _roleplayRole = role;
            _roleplayController?.SwitchRole(HudDtoMapper.MapRoleplayRole(role));
        }

        private void HandleUiRoleplayDialogueChoice(string residentId, HudDialogueStyle style, string topic)
        {
            CaregiverDialogueStyle coreStyle = HudDtoMapper.MapDialogueStyle(style);
            if (_runtime != null)
            {
                AgentStateDto ag = FindAgentInFrame(_runtime.CurrentFrame, residentId);
                _runtime.SubmitRoleplayDialogue(new RoleplayDialogueChoiceDto
                {
                    resident_agent_id = residentId,
                    room_id = ag?.room_id,
                    player_role = HudDtoMapper.MapRoleplayRole(_roleplayRole),
                    style = coreStyle,
                    topic_chosen = topic
                });

            }
            else
            {
                _roleplayController?.TriggerCaregiverDialogue(coreStyle, residentId);
            }
        }

        private void HandleUiDreamscapeToggled(bool enable)
        {
            if (enable && _roleplayController != null && _roleplayController.IsActive)
            {
                _roleplayController.ExitRoleplay();
            }

            if (_dreamscapeController != null)
            {
                _dreamscapeController.SetDreamscapeActive(enable);
            }
            else
            {
                HandleWorldDreamscapeChanged(enable);
            }
        }

        private void HandleUiDreamRibbonSelected(string agentId)
        {
            if (string.IsNullOrEmpty(agentId)) return;
            _dreamscapeController?.SelectRibbon(agentId);
        }

        private void HandleUiDreamOpenFullDiff(string agentId)
        {
            if (string.IsNullOrEmpty(agentId)) return;
            _runtime?.SelectAgent(agentId);
            _hudManager.SetDrawerDreamTab(true);
        }

        private void HandleUiWeatherSelected(HudWeatherPreset preset)
        {
            _weatherPreset = preset;
            WeatherPreset corePreset = HudDtoMapper.MapWeather(preset);
            if (_weatherController != null)
            {
                _weatherController.SetWeather(corePreset);
            }
            else
            {
                _runtime?.Events?.RaiseWeatherChanged(corePreset);
            }
            _lightingController?.SetWeatherMood(corePreset);
            _soundscapeController?.SetWeather(corePreset);
        }

        private void HandleUiTiltShiftToggled(bool enabled)
        {
            _tiltShiftEnabled = enabled;
            _cameraController?.SetTiltShiftEnabled(enabled);
        }

        private void HandleUiEmpathyBloomModeSelected(HudEmpathyBloomMode mode)
        {
            _empathyBloomMode = mode;
            _spectacleController?.SetEmpathyBloomMode(MapToWorldBloomMode(mode), false);
        }

        private void HandleUiUrbanPulseToggled(bool enabled)
        {
            _urbanPulseEnabled = enabled;
            _spectacleController?.SetUrbanPulseEnabled(enabled);
        }

        private void HandleUiPastLifeLandmarkFocus(string agentId, PastLifeLandmarkViewModel landmark)
        {
            if (string.IsNullOrEmpty(agentId) && landmark == null)
            {
                return;
            }

            if (_spectacleController != null && !string.IsNullOrEmpty(agentId))
            {
                _spectacleController.FocusPastLifeLandmark(agentId, landmark?.LandmarkId, triggerWave: true);
            }

            Vector3 landmarkPos = Vector3.zero;
            bool hasLandmarkPos = false;
            if (_spectacleController != null && !string.IsNullOrEmpty(agentId)
                && _spectacleController.TryGetPastLifeLandmark(agentId, out PastLifeLandmarkInfo liveInfo))
            {
                landmarkPos = liveInfo.WorldPosition;
                hasLandmarkPos = true;
            }
            else if (landmark != null && landmark.HasWorldPosition)
            {
                landmarkPos = landmark.WorldPosition;
                hasLandmarkPos = true;
            }

            if (hasLandmarkPos && _cameraController != null)
            {
                Vector3 suitePos = Vector3.zero;
                if (!string.IsNullOrEmpty(agentId))
                {
                    Transform tf = _assembler != null ? _assembler.GetAgentTransform(agentId) : null;
                    if (tf != null)
                    {
                        suitePos = tf.position;
                    }
                    else
                    {
                        AgentStateDto ag = FindAgentInFrame(_runtime?.CurrentFrame, agentId);
                        if (ag != null) suitePos = ResolveAgentWorldPos(ag);
                    }
                }

                _cameraController.FocusLandmarkVista(suitePos, landmarkPos, false);
            }
        }

        private void HandleWorldTiltShiftChanged(bool enabled)
        {
            _tiltShiftEnabled = enabled;
            _hudManager?.SetTiltShiftVisual(enabled);
        }

        private void HandleWorldEmpathyBloomChanged(EmpathyBloomMode mode, float warmth01, float radiusM)
        {
            _empathyBloomMode = MapFromWorldBloomMode(mode);
            _hudManager?.SetEmpathyBloomVisual(_empathyBloomMode);
        }

        private void HandleWorldUrbanPulseChanged(bool enabled)
        {
            _urbanPulseEnabled = enabled;
            _hudManager?.SetUrbanPulseVisual(enabled);
        }

        private void WireSpectacleEvents(bool subscribe)
        {
            if (_spectacleController == null) return;
            if (subscribe)
            {
                _spectacleController.OnEmpathyBloomStateChanged += HandleWorldEmpathyBloomChanged;
                _spectacleController.OnUrbanPulseChanged += HandleWorldUrbanPulseChanged;
            }
            else
            {
                _spectacleController.OnEmpathyBloomStateChanged -= HandleWorldEmpathyBloomChanged;
                _spectacleController.OnUrbanPulseChanged -= HandleWorldUrbanPulseChanged;
            }
        }

        private void SyncSpectacleVisuals()
        {
            if (_spectacleController == null || _hudManager == null) return;
            _empathyBloomMode = MapFromWorldBloomMode(_spectacleController.ActiveBloomMode);
            _urbanPulseEnabled = _spectacleController.UrbanPulseEnabled;
            _hudManager.SetEmpathyBloomVisual(_empathyBloomMode);
            _hudManager.SetUrbanPulseVisual(_urbanPulseEnabled);
        }

        private void AttachPastLifeLandmark(AgentProfileSnapshot profile, AgentStateDto ag)
        {
            if (profile == null || ag == null || ag.role != Role.resident)
            {
                return;
            }

            PastLifeLandmarkViewModel lm = ResolvePastLifeLandmark(profile.AgentId, profile.Name, profile.CueCard);
            profile.PastLifeLandmark = lm;
            if (profile.CueCard != null)
            {
                profile.CueCard.PastLifeLandmark = lm;
            }
        }

        private PastLifeLandmarkViewModel ResolvePastLifeLandmark(string agentId, string displayName, BedsideCueCardData card)
        {
            if (string.IsNullOrEmpty(agentId))
            {
                return null;
            }

            if (_spectacleController != null)
            {
                string bioHint = card?.BiographicalAnchors != null && card.BiographicalAnchors.Length > 0
                    ? string.Join(" ", card.BiographicalAnchors)
                    : null;
                PastLifeLandmarkInfo info = _spectacleController.GetOrAssignPastLifeLandmark(agentId, displayName, bioHint);
                if (!string.IsNullOrEmpty(info.LandmarkId) || !string.IsNullOrEmpty(info.BadgeLineZh))
                {
                    string title = string.IsNullOrEmpty(info.SubtitleZh)
                        ? info.TitleZh
                        : $"{info.TitleZh}（{info.SubtitleZh}）";
                    string echo = !string.IsNullOrWhiteSpace(info.BadgeLineZh)
                        ? info.BadgeLineZh
                        : $"城市旧日印记 · {title}";
                    return new PastLifeLandmarkViewModel
                    {
                        LandmarkId = info.LandmarkId,
                        TitleZh = title,
                        EchoLineZh = echo,
                        CategoryZh = "城市旧日印记",
                        WorldPosition = info.WorldPosition,
                        HasWorldPosition = true
                    };
                }
            }

            return HudDtoMapper.BuildFallbackPastLifeLandmark(agentId, displayName);
        }

        private static EmpathyBloomMode MapToWorldBloomMode(HudEmpathyBloomMode mode)
        {
            switch (mode)
            {
                case HudEmpathyBloomMode.ShowcaseWarmBloom: return EmpathyBloomMode.ShowcaseWarmBloom;
                case HudEmpathyBloomMode.ShowcaseCoolBaseline: return EmpathyBloomMode.ShowcaseCoolBaseline;
                default: return EmpathyBloomMode.AutoSimulation;
            }
        }

        private static HudEmpathyBloomMode MapFromWorldBloomMode(EmpathyBloomMode mode)
        {
            switch (mode)
            {
                case EmpathyBloomMode.ShowcaseWarmBloom: return HudEmpathyBloomMode.ShowcaseWarmBloom;
                case EmpathyBloomMode.ShowcaseCoolBaseline: return HudEmpathyBloomMode.ShowcaseCoolBaseline;
                default: return HudEmpathyBloomMode.AutoSimulation;
            }
        }

        private void HandleUiCinemaTourToggled(bool active)
        {
            if (_cinemaDirector != null)
            {
                _cinemaDirector.SetTourActive(active);
            }
            else
            {
                _hudManager.SetCinemaTourVisual(active);
            }
        }

        private void HandleUiSoundMuteToggled(bool muted) => _soundscapeController?.SetMuted(muted);

        private void HandleUiPhotoModeChanged(bool enabled)
        {
            if (_cinemaDirector != null)
            {
                _cinemaDirector.SetPhotoMode(enabled);
            }
            else
            {
                _runtime?.Events?.RaisePhotoModeChanged(enabled);
            }
        }

        private void HandleUiCaptureExhibitionPng(bool hiRes)
        {
            if (_cinemaDirector == null) return;
            bool wasPhoto = _hudManager.IsPhotoMode;
            _hudManager.SetPhotoMode(true, true, false);
            int w = hiRes ? 3840 : 1920;
            int h = hiRes ? 2160 : 1080;
            string saved = _cinemaDirector.CapturePhotoPng(w, h);
            if (!string.IsNullOrEmpty(saved))
            {
                Debug.Log($"[QingHeUI] Exhibition photo captured -> {saved}");
            }
            if (!wasPhoto)
            {
                _hudManager.SetPhotoMode(false, true, false);
            }
        }

        private void HandleUiChartMetricChanged(KpiChartMetric _)
        {
            if (_hudManager != null && _hudManager.IsBottomBarExpanded)
            {
                PushActiveComparisonChart(_runtime?.CurrentFrame?.arm_id);
            }
        }

        private void HandleUiBottomBarExpandedChanged(bool expanded)
        {
            if (expanded)
            {
                PushActiveComparisonChart(_runtime?.CurrentFrame?.arm_id);
            }
        }
        private void HandleUiDreamDiffRequested(string agentId, string branch, int day) => _runtime?.RequestDreamDiff(agentId, day);

        private void HandleUiDrawerClosed()
        {
            if (string.IsNullOrEmpty(_selectedAgentId)) return;
            _selectedAgentId = null;
            _runtime?.SelectAgent(null);
            _hudManager?.CloseSpatialContextCard(false);
            if (_experienceMode != HudExperienceMode.QoderDreamscape)
            {
                _spectacleController?.ClearFocusedLandmark();
            }
            if (_runtime?.CurrentFrame != null) RefreshWorldMarkers(_runtime.CurrentFrame);
        }

        private void PushActiveComparisonChart(string armId)
        {
            KpiChartMetric metric = _hudManager.ActiveChartMetric;
            string unit = metric == KpiChartMetric.Deadheading ? "m/班"
                : (metric == KpiChartMetric.CallBells ? "次/日"
                : (metric == KpiChartMetric.EffectiveComm ? "min/人" : "指数"));
            string armLabel = armId == ArmId.Baseline ? "Baseline"
                : (armId == ArmId.DirectionA_Full ? "方向 A 优化"
                : (armId == ArmId.Ablation_NoCueCard ? "消融：无记忆卡" : (armId ?? "当前组")));
            _hudManager.UpdateComparisonSeries(_history.GetSeries(metric), armLabel, unit);
        }

        private void RefreshWorldMarkers(SimulationFrameDto frame)
        {
            RoomManifestDto manifest = _assembler?.CurrentManifest ?? _runtime?.RoomManifest;

            HudCameraPreset activeCamPreset = _cameraController != null
                ? MapFromWorldCamera(_cameraController.ActivePreset)
                : HudCameraPreset.OverviewPanorama;

            WorldMarkerMapper.BuildWorldMarkers(
                manifest,
                frame,
                _hoveredRoomId,
                _activeFloorIndex,
                _worldMarkers,
                _selectedAgentId,
                _cachedFloorYResolver,
                _cachedAgentTfResolver,
                _activeViewMode,
                _selectedFloorIndex,
                activeCamPreset);
            _hudManager.SetWorldMarkers(_worldMarkers);
        }

        private int FindRoomFloor(string roomId)
        {
            RoomDefinitionDto r = FindRoomDefinition(_assembler?.CurrentManifest ?? _runtime?.RoomManifest, roomId);
            return r != null ? r.floor_index : -1;
        }

        private static RoomDefinitionDto FindRoomDefinition(RoomManifestDto manifest, string roomId)
        {
            if (manifest?.rooms == null || string.IsNullOrEmpty(roomId)) return null;
            for (int i = 0; i < manifest.rooms.Length; i++)
            {
                RoomDefinitionDto r = manifest.rooms[i];
                if (r != null && string.Equals(r.room_id, roomId, StringComparison.OrdinalIgnoreCase))
                {
                    return r;
                }
            }
            return null;
        }

        private static AgentStateDto FindAgentInFrame(SimulationFrameDto frame, string agentId)
        {
            if (frame?.agents == null || string.IsNullOrEmpty(agentId)) return null;
            for (int i = 0; i < frame.agents.Length; i++)
            {
                if (frame.agents[i] != null && string.Equals(frame.agents[i].agent_id, agentId, StringComparison.OrdinalIgnoreCase))
                {
                    return frame.agents[i];
                }
            }
            return null;
        }

        private static AgentStateDto FindResidentInRoom(SimulationFrameDto frame, string roomId)
        {
            if (frame?.agents == null || string.IsNullOrEmpty(roomId)) return null;
            for (int i = 0; i < frame.agents.Length; i++)
            {
                AgentStateDto ag = frame.agents[i];
                if (ag != null && ag.role == Role.resident && string.Equals(ag.room_id, roomId, StringComparison.OrdinalIgnoreCase))
                {
                    return ag;
                }
            }
            return null;
        }

        private static Vector3 ResolveAgentWorldPos(AgentStateDto ag)
        {
            if (ag?.world_pos == null || ag.world_pos.Length < 2) return Vector3.zero;
            if (ag.world_pos.Length >= 3)
            {
                return new Vector3((float)ag.world_pos[0], (float)ag.world_pos[1], (float)ag.world_pos[2]);
            }
            return new Vector3((float)ag.world_pos[0], ag.floor_index * 3.2f, (float)ag.world_pos[1]);
        }

        private static FloorViewMode MapToWorldViewMode(HudFloorViewMode mode)
        {
            switch (mode)
            {
                case HudFloorViewMode.SoloFloor: return FloorViewMode.SoloFloor;
                case HudFloorViewMode.StackedCutaway: return FloorViewMode.StackedCutaway;
                case HudFloorViewMode.ExplodedDeck: return FloorViewMode.ExplodedDeck;
                default: return FloorViewMode.FullBuilding;
            }
        }

        private static HudFloorViewMode MapFromWorldViewMode(FloorViewMode mode)
        {
            switch (mode)
            {
                case FloorViewMode.SoloFloor: return HudFloorViewMode.SoloFloor;
                case FloorViewMode.StackedCutaway: return HudFloorViewMode.StackedCutaway;
                case FloorViewMode.ExplodedDeck: return HudFloorViewMode.ExplodedDeck;
                default: return HudFloorViewMode.FullBuilding;
            }
        }

        private static DioramaLightingPreset MapToWorldLighting(HudLightingPreset preset)
        {
            switch (preset)
            {
                case HudLightingPreset.Morning: return DioramaLightingPreset.Morning;
                case HudLightingPreset.BrightDay: return DioramaLightingPreset.BrightDay;
                case HudLightingPreset.GoldenDusk: return DioramaLightingPreset.GoldenDusk;
                case HudLightingPreset.BlueHour: return DioramaLightingPreset.BlueHour;
                case HudLightingPreset.WarmNight: return DioramaLightingPreset.WarmNight;
                default: return DioramaLightingPreset.FollowSimulation;
            }
        }

        private static HudLightingPreset MapFromWorldLighting(DioramaLightingPreset preset)
        {
            switch (preset)
            {
                case DioramaLightingPreset.Morning: return HudLightingPreset.Morning;
                case DioramaLightingPreset.BrightDay: return HudLightingPreset.BrightDay;
                case DioramaLightingPreset.GoldenDusk: return HudLightingPreset.GoldenDusk;
                case DioramaLightingPreset.BlueHour: return HudLightingPreset.BlueHour;
                case DioramaLightingPreset.WarmNight: return HudLightingPreset.WarmNight;
                default: return HudLightingPreset.Auto;
            }
        }

        private static DioramaCameraPreset MapToWorldCamera(HudCameraPreset preset)
        {
            switch (preset)
            {
                case HudCameraPreset.CourtyardGarden: return DioramaCameraPreset.CourtyardGarden;
                case HudCameraPreset.DiningLounge: return DioramaCameraPreset.DiningLounge;
                case HudCameraPreset.CareSuite: return DioramaCameraPreset.CareSuite;
                case HudCameraPreset.NightGlow: return DioramaCameraPreset.NightGlow;
                case HudCameraPreset.AtriumNurseHub: return DioramaCameraPreset.AtriumNurseHub;
                case HudCameraPreset.CampusSouthPlaza: return DioramaCameraPreset.CampusSouthPlaza;
                case HudCameraPreset.RehabTherapyHall: return DioramaCameraPreset.RehabTherapyHall;
                case HudCameraPreset.GrandActivityHall: return DioramaCameraPreset.GrandActivityHall;
                case HudCameraPreset.KitchenDining: return DioramaCameraPreset.KitchenDining;
                case HudCameraPreset.ConservatorySkyGarden: return DioramaCameraPreset.ConservatorySkyGarden;
                default: return DioramaCameraPreset.OverviewPanorama;
            }
        }

        private static HudCameraPreset MapFromWorldCamera(DioramaCameraPreset preset)
        {
            switch (preset)
            {
                case DioramaCameraPreset.CourtyardGarden: return HudCameraPreset.CourtyardGarden;
                case DioramaCameraPreset.DiningLounge: return HudCameraPreset.DiningLounge;
                case DioramaCameraPreset.CareSuite: return HudCameraPreset.CareSuite;
                case DioramaCameraPreset.NightGlow: return HudCameraPreset.NightGlow;
                case DioramaCameraPreset.AtriumNurseHub: return HudCameraPreset.AtriumNurseHub;
                case DioramaCameraPreset.CampusSouthPlaza: return HudCameraPreset.CampusSouthPlaza;
                case DioramaCameraPreset.RehabTherapyHall: return HudCameraPreset.RehabTherapyHall;
                case DioramaCameraPreset.GrandActivityHall: return HudCameraPreset.GrandActivityHall;
                case DioramaCameraPreset.KitchenDining: return HudCameraPreset.KitchenDining;
                case DioramaCameraPreset.ConservatorySkyGarden: return HudCameraPreset.ConservatorySkyGarden;
                default: return HudCameraPreset.OverviewPanorama;
            }
        }
    }
}
