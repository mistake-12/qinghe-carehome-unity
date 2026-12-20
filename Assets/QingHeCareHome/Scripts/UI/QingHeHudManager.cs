using System;
using System.Collections.Generic;
using QingHeCareHome.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Top-level UI Toolkit HUD coordinator for 青禾养老院 V3.5 & V4.0.
    /// Pure Swiss x Washi Paper-Craft Floating Islands (100% UI Toolkit, 85%+ open viewport),
    /// crisp Chinese Dynamic SDF font bootstrap, HERO painterly Chronology Timeline Scrubber,
    /// True-Elevation 4-Floor Architectural Rail + Sims Half-Wall toggle, Contextual Spatial
    /// Action Micro-Card, V3.5 Tilt-Shift / Empathy Bloom / Past-Life Landmark integration,
    /// V4.0 Embodied Roleplay / Qoder Dreamscape / Atmosphere & Cinema Director overlays,
    /// and clean 100%-hidden Photo Mode (ESC / H to restore).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class QingHeHudManager : MonoBehaviour
    {
        [Header("UI Toolkit Assets")]
        [SerializeField] private UIDocument _uiDocument;
        [SerializeField] private Font _chineseFontOverride = null;
        [SerializeField] private Camera _worldCamera;

        // V2.x & V3.0 Core Simulation / Camera / Floor Events
        public event Action<string> OnArmSelected;
        public event Action<string> OnRegimeSelected;
        public event Action<bool> OnLiveModeToggled;
        public event Action OnPlayPauseClicked;
        public event Action<float> OnSpeedSelected;
        public event Action OnCameraResetClicked;
        public event Action<HudCameraPreset> OnCameraPresetSelected;
        public event Action<HudLightingPreset> OnLightingPresetSelected;
        public event Action<WorldOverlayMode> OnOverlayModeToggled;
        public event Action<int> OnFloorSelected;
        public event Action<HudFloorViewMode> OnFloorViewModeSelected;
        public event Action<int> OnFloorStepRequested;
        public event Action<bool> OnAutoHalfWallToggled;
        public event Action<string> OnRoomFocusRequested;
        public event Action<KpiChartMetric> OnChartMetricChanged;
        public event Action<bool> OnBottomBarExpandedChanged;
        public event Action<string, string, int> OnDreamDiffRequested;
        public event Action OnAgentDrawerClosed;

        // V3.0 Hero Chronology Timeline Scrubber Events
        public event Action OnTimelineScrubBegin;
        public event Action<int> OnTimelineScrubTick;
        public event Action<int> OnTimelineScrubEnd;
        public event Action<TimelineAnchorViewModel> OnTimelineAnchorClicked;

        // V3.0 Contextual Spatial Action Micro-Card Events
        public event Action<SpatialContextTarget> OnContextFollowRequested;
        public event Action<SpatialContextTarget> OnContextInspectMemoryCardRequested;
        public event Action<SpatialContextTarget> OnContextViewDreamRequested;
        public event Action<SpatialContextTarget> OnContextCutFloorRequested;
        public event Action<SpatialContextTarget> OnContextOpenProfileRequested;
        public event Action<string> OnDrawerFollowAgentRequested;

        // V4.0 Immersive Experience, Weather, Director & Photo Mode Events
        public event Action<bool> OnRoleplayToggleRequested;
        public event Action<HudRoleplayRole> OnRoleplayRoleSelected;
        public event Action<string, HudDialogueStyle, string> OnRoleplayDialogueChoiceSelected;
        public event Action<int> OnRoleplayBranchOptionSelected;
        public event Action OnRoleplayDialogueSessionCloseRequested;
        public event Action OnRoleplayPrimaryInteractClicked;
        public event Action OnRoleplaySecondaryInteractClicked;
        public event Action<int> OnRoleplayElevatorFloorRequested;
        public event Action<bool> OnDreamscapeToggleRequested;
        public event Action<string> OnDreamRibbonSelected;
        public event Action<string> OnDreamOpenFullDiffRequested;
        public event Action<HudWeatherPreset> OnWeatherSelected;
        public event Action<bool> OnTiltShiftToggled;
        public event Action<HudEmpathyBloomMode> OnEmpathyBloomModeSelected;
        public event Action<bool> OnUrbanPulseToggled;
        public event Action<string, PastLifeLandmarkViewModel> OnPastLifeLandmarkFocusRequested;
        public event Action<bool> OnCinemaTourToggled;
        public event Action<bool> OnSoundMuteToggled;
        public event Action<bool> OnPhotoModeChanged;
        public event Action<bool> OnCaptureExhibitionPngRequested;

        private readonly ChineseSdfFontBootstrap _fontBootstrap = new ChineseSdfFontBootstrap();
        private readonly List<Rect> _hudExclusionRects = new List<Rect>(10);

        [NonSerialized] private TopControlBarController _topBar;
        [NonSerialized] private ArchitecturalFloorRailController _floorRail;
        [NonSerialized] private RightProfileDrawerController _drawer;
        [NonSerialized] private BottomDataBarController _bottomBar;
        [NonSerialized] private WorldOverlayProjector _worldOverlay;
        [NonSerialized] private SpatialContextMicroCard _contextMicroCard;
        [NonSerialized] private EmbodiedRoleplayOverlayController _roleplayOverlay;
        [NonSerialized] private DreamscapeOverlayController _dreamscapeOverlay;
        [NonSerialized] private AtmosphereDirectorPopoverController _atmospherePopover;

        [NonSerialized] private VisualElement _root;
        [NonSerialized] private VisualElement _hudLayer;
        [NonSerialized] private VisualElement _floorRailHost;
        [NonSerialized] private VisualElement _bottomBarHost;
        [NonSerialized] private VisualElement _dioramaMicroGuide;
        [NonSerialized] private VisualElement _photoToast;
        [NonSerialized] private Func<float> _zoomNormalizedProvider;
        [NonSerialized] private Func<int, Vector3> _floorOffsetProvider;

        [NonSerialized] private bool _initialized;
        [NonSerialized] private bool _isPhotoMode;
        [NonSerialized] private bool _isSoundMuted;
        [NonSerialized] private bool _dioramaGuideDismissed;
        [NonSerialized] private HudExperienceMode _experienceMode = HudExperienceMode.Diorama;
        [NonSerialized] private float _photoToastHideTime = -1f;

        public bool IsDrawerOpen => _drawer != null && _drawer.IsOpen;
        public bool IsBottomBarExpanded => _bottomBar != null && _bottomBar.IsExpanded;
        public bool IsPhotoMode => _isPhotoMode;
        public bool IsTimelineScrubbing => _bottomBar != null && _bottomBar.IsScrubbing;
        public bool IsRoleplayDialogueOpen => _roleplayOverlay != null && _roleplayOverlay.IsDialogueSessionOpen;
        public string ActiveDrawerAgentId => _drawer != null ? _drawer.ActiveAgentId : null;
        public KpiChartMetric ActiveChartMetric => _bottomBar != null ? _bottomBar.ActiveMetric : KpiChartMetric.Deadheading;
        public WorldOverlayMode ActiveOverlayMode => _worldOverlay != null ? _worldOverlay.OverlayMode : WorldOverlayMode.AutoProgressive;
        public HudExperienceMode ActiveExperienceMode => _experienceMode;

        private void Awake()
        {
            InitializeIfNeeded();
        }

        private void OnEnable()
        {
            InitializeIfNeeded();
        }

        private void Update()
        {
            if (!_initialized) return;

            _roleplayOverlay?.Tick();

            if (_photoToastHideTime > 0f && Time.realtimeSinceStartup >= _photoToastHideTime)
            {
                _photoToastHideTime = -1f;
                if (_photoToast != null) _photoToast.style.display = DisplayStyle.None;
            }

            HandleGlobalHotkeys();
        }

        private void LateUpdate()
        {
            if (!_initialized || _worldOverlay == null || _isPhotoMode)
            {
                return;
            }

            bool needMicroCard = _contextMicroCard != null && _contextMicroCard.IsOpen;
            bool needOverlay = !_worldOverlay.IsSuppressed;
            if (!needMicroCard && !needOverlay)
            {
                return;
            }

            if (_worldCamera == null)
            {
                _worldCamera = Camera.main;
            }

            if (_worldCamera == null)
            {
                return;
            }

            CollectHudExclusionRects();

            if (needMicroCard)
            {
                _contextMicroCard.UpdateProjection(_worldCamera, _floorOffsetProvider, _hudExclusionRects);
                Rect mcRect = _contextMicroCard.LastPlacedRect;
                if (mcRect.width > 4f && mcRect.height > 4f)
                {
                    _hudExclusionRects.Add(mcRect);
                }
                else
                {
                    AddExclusionIfVisible(_contextMicroCard.CardElement);
                }
            }

            if (needOverlay)
            {
                float zoom01 = ResolveZoomNormalized(_worldCamera);
                _worldOverlay.ProjectFrame(_worldCamera, zoom01, _hudExclusionRects, _floorOffsetProvider);
            }
        }

        public void InitializeIfNeeded()
        {
            if (_initialized && _root != null && _floorRail != null && _topBar != null && _bottomBar != null && _drawer != null && _worldOverlay != null && _atmospherePopover != null)
            {
                return;
            }
            _initialized = false;

            if (_uiDocument == null)
            {
                _uiDocument = GetComponent<UIDocument>();
            }

            if (_uiDocument == null)
            {
                return;
            }

            ChineseSdfFontBootstrap.ConfigureResponsivePanelSettings(_uiDocument.panelSettings);
            _root = _uiDocument.rootVisualElement;
            if (_root == null)
            {
                return;
            }

            _root.pickingMode = PickingMode.Ignore;
            _fontBootstrap.ApplyToRoot(_root, _chineseFontOverride);

            _hudLayer = _root.Q<VisualElement>("hud-layer");
            _floorRailHost = _root.Q<VisualElement>("floor-rail-host");
            _bottomBarHost = _root.Q<VisualElement>("bottom-bar-host");
            _photoToast = _root.Q<VisualElement>("photo-mode-toast");

            _topBar = new TopControlBarController(_root);
            _floorRail = new ArchitecturalFloorRailController(_root);
            _drawer = new RightProfileDrawerController(_root);
            _bottomBar = new BottomDataBarController(_root);
            _worldOverlay = new WorldOverlayProjector(_root.Q<VisualElement>("world-overlay-layer"));
            _contextMicroCard = new SpatialContextMicroCard(_root.Q<VisualElement>("spatial-context-layer"));
            _roleplayOverlay = new EmbodiedRoleplayOverlayController(_root.Q<VisualElement>("v4-roleplay-layer"));
            _dreamscapeOverlay = new DreamscapeOverlayController(_root.Q<VisualElement>("v4-dreamscape-layer"));
            _atmospherePopover = new AtmosphereDirectorPopoverController(
                _root.Q<VisualElement>("atmosphere-popover-layer"),
                _root.Q<VisualElement>("cinema-caption-layer"));

            BuildDioramaMicroGuide();
            BindControllerEvents();
            _initialized = true;
            RefreshDioramaMicroGuideVisibility();
        }

        public void SetWorldCamera(Camera cam) => _worldCamera = cam;
        public void SetZoomProvider(Func<float> zoomNormalizedProvider) => _zoomNormalizedProvider = zoomNormalizedProvider;
        public void SetFloorOffsetProvider(Func<int, Vector3> floorOffsetProvider) => _floorOffsetProvider = floorOffsetProvider;

        public void RenderFrame(HudFrameSnapshot frame)
        {
            InitializeIfNeeded();
            if (!_initialized || frame == null) return;

            _topBar.Render(frame);
            _floorRail.Render(
                frame.ActiveFloorViewMode,
                frame.SelectedFloorIndex,
                frame.AvailableFloorCount,
                frame.FloorSummaries);
            _floorRail.SetAutoHalfWallVisual(frame.AutoFrontWallHalfDrop);
            _bottomBar.RenderFrame(frame);
            _atmospherePopover.SetWeatherVisual(frame.ActiveWeatherPreset);
            _atmospherePopover.SetLightingVisual(frame.ActiveLightingPreset);
            _atmospherePopover.SetCameraVisual(frame.ActiveCameraPreset);
            _atmospherePopover.SetTiltShiftVisual(frame.TiltShiftEnabled);
            _atmospherePopover.SetEmpathyBloomVisual(frame.EmpathyBloomMode);
            _atmospherePopover.SetUrbanPulseVisual(frame.UrbanPulseEnabled);
        }

        public void SetTimelineRangeAndAnchors(int minTick, int maxTick, IReadOnlyList<TimelineAnchorViewModel> anchors)
        {
            InitializeIfNeeded();
            if (_initialized)
            {
                _bottomBar.SetTimelineRangeAndAnchors(minTick, maxTick, anchors);
            }
        }

        public void SetActiveFloorVisual(int floorIndex)
        {
            InitializeIfNeeded();
            if (_initialized) _floorRail?.SetActiveFloorVisual(floorIndex);
        }

        public void SetFloorViewModeVisual(HudFloorViewMode viewMode, int selectedFloorIndex)
        {
            InitializeIfNeeded();
            if (_initialized) _floorRail?.SetViewModeVisual(viewMode, selectedFloorIndex);
        }

        public void SetAutoHalfWallVisual(bool enabled)
        {
            InitializeIfNeeded();
            if (_initialized) _floorRail?.SetAutoHalfWallVisual(enabled);
        }

        public void SetLightingPresetVisual(HudLightingPreset preset, string periodLabelZh = null)
        {
            InitializeIfNeeded();
            if (_initialized)
            {
                _atmospherePopover?.SetLightingVisual(preset);
                _bottomBar?.SetLightingPeriodLabel(preset, periodLabelZh);
            }
        }

        public void SetCameraPresetVisual(HudCameraPreset preset)
        {
            InitializeIfNeeded();
            if (_initialized) _atmospherePopover?.SetCameraVisual(preset);
        }

        public void SetWeatherVisual(HudWeatherPreset preset)
        {
            InitializeIfNeeded();
            if (_initialized)
            {
                _topBar?.SetWeatherLabel(preset);
                _atmospherePopover?.SetWeatherVisual(preset);
            }
        }

        public void SetTiltShiftVisual(bool enabled)
        {
            InitializeIfNeeded();
            if (_initialized) _atmospherePopover?.SetTiltShiftVisual(enabled);
        }

        public void SetEmpathyBloomVisual(HudEmpathyBloomMode mode)
        {
            InitializeIfNeeded();
            if (_initialized) _atmospherePopover?.SetEmpathyBloomVisual(mode);
        }

        public void SetUrbanPulseVisual(bool enabled)
        {
            InitializeIfNeeded();
            if (_initialized) _atmospherePopover?.SetUrbanPulseVisual(enabled);
        }

        public void SetSoundMutedVisual(bool muted)
        {
            _isSoundMuted = muted;
            InitializeIfNeeded();
            if (_initialized) _topBar?.SetSoundMutedVisual(muted);
        }

        public void SetOverlayMode(WorldOverlayMode mode)
        {
            InitializeIfNeeded();
            if (_initialized)
            {
                _worldOverlay.SetOverlayMode(mode);
                _floorRail.SetOverlayMode(mode);
            }
        }

        public void UpdateComparisonSeries(
            IReadOnlyList<KpiSeriesPoint> series,
            string activeArmLabel,
            string unitSuffix)
        {
            InitializeIfNeeded();
            if (_initialized) _bottomBar.UpdateComparisonSeries(series, activeArmLabel, unitSuffix);
        }

        public void ClearEventStream()
        {
            InitializeIfNeeded();
            if (_initialized) _bottomBar?.ClearEvents();
        }

        // Spatial Context Micro-Card API
        public void ShowSpatialContextCard(SpatialContextTarget target)
        {
            InitializeIfNeeded();
            if (_initialized) _contextMicroCard.Show(target);
        }

        public void CloseSpatialContextCard(bool notify = false)
        {
            if (_initialized) _contextMicroCard?.Close(notify);
        }

        // Tactile Bedside Memory Card Modal API
        public void OpenBedsideMemoryCardModal(
            BedsideCueCardData card,
            string residentName,
            string roomDisplayName,
            string residentAgentId = null)
        {
            InitializeIfNeeded();
            if (_initialized) _roleplayOverlay.OpenMemoryCardModal(card, residentName, roomDisplayName, residentAgentId);
        }

        // V4.0 Experience Mode Overlays
        public void SetExperienceModeVisual(HudExperienceMode mode, HudRoleplayRole role = HudRoleplayRole.Caregiver)
        {
            InitializeIfNeeded();
            if (!_initialized) return;

            _experienceMode = mode;
            _topBar.SetExperienceModeVisual(mode);

            bool isRoleplay = mode == HudExperienceMode.EmbodiedRoleplay;
            bool isDreamscape = mode == HudExperienceMode.QoderDreamscape;
            bool isCinema = mode == HudExperienceMode.CinemaTour;

            _roleplayOverlay.SetRoleplayActive(isRoleplay, role);
            _dreamscapeOverlay.SetDreamscapeActive(isDreamscape);
            _atmospherePopover.SetCinemaTourVisual(isCinema);

            // In immersive Roleplay / Dreamscape / Cinema modes, keep world clutter quiet
            bool suppressFloorRail = isRoleplay || isCinema;
            if (_floorRailHost != null)
            {
                _floorRailHost.style.display = suppressFloorRail ? DisplayStyle.None : DisplayStyle.Flex;
            }

            if (!isRoleplay && _bottomBarHost != null)
            {
                _bottomBarHost.style.display = DisplayStyle.Flex;
            }

            if (isRoleplay || isDreamscape)
            {
                _contextMicroCard.Close(false);
            }

            _worldOverlay.SetSuppressed(_isPhotoMode || isRoleplay || isDreamscape || isCinema);
            RefreshDioramaMicroGuideVisibility();
        }

        public void SetRoleplayRoleVisual(HudRoleplayRole role)
        {
            InitializeIfNeeded();
            if (_initialized) _roleplayOverlay?.SetActiveRole(role);
        }

        public void UpdateRoleplayReticleHint(RoleplayReticleHint hint)
        {
            InitializeIfNeeded();
            if (_initialized) _roleplayOverlay?.UpdateReticleHint(hint);
        }

        public void RenderRoleplayDialogueSession(DialogueSessionSnapshot session)
        {
            InitializeIfNeeded();
            if (_initialized) _roleplayOverlay?.RenderDialogueSession(session);
        }

        public void ShowRoleplayTurnFeedback(DialogueTurnFeedback feedback)
        {
            InitializeIfNeeded();
            if (_initialized) _roleplayOverlay?.ShowTurnFeedback(feedback);
        }

        public void ShowRoleplayWorldEmpathyFeedback(WorldEmpathyFeedbackEvent evt)
        {
            InitializeIfNeeded();
            if (_initialized) _roleplayOverlay?.ShowWorldEmpathyFeedback(evt);
        }

        public void SetRoleplayNearbyInteractable(RoleplayPromptViewModel prompt)
        {
            InitializeIfNeeded();
            if (_initialized) _roleplayOverlay?.SetNearbyInteractable(prompt);
        }

        public void OpenRoleplayDialogueChoice(RoleplayPromptViewModel prompt)
        {
            InitializeIfNeeded();
            if (_initialized) _roleplayOverlay?.OpenDialogueChoiceModal(prompt);
        }

        public void ShowRoleplayDialogueOutcome(RoleplayOutcomeViewModel outcome)
        {
            InitializeIfNeeded();
            if (_initialized) _roleplayOverlay?.ShowDialogueOutcome(outcome);
        }

        public void SetDreamscapeRibbonNodes(IReadOnlyList<DreamRibbonViewModel> nodes)
        {
            InitializeIfNeeded();
            if (_initialized) _dreamscapeOverlay.SetRibbonNodes(nodes);
        }

        public void ShowDreamscapeTestimony(DreamRibbonViewModel node)
        {
            InitializeIfNeeded();
            if (_initialized) _dreamscapeOverlay.ShowTestimony(node);
        }

        public void SetCinemaTourVisual(bool active, string captionZh = null)
        {
            InitializeIfNeeded();
            if (_initialized)
            {
                _atmospherePopover.SetCinemaTourVisual(active, captionZh);
                if (active) _experienceMode = HudExperienceMode.CinemaTour;
                else if (_experienceMode == HudExperienceMode.CinemaTour) _experienceMode = HudExperienceMode.Diorama;
                _worldOverlay.SetSuppressed(_isPhotoMode || _experienceMode != HudExperienceMode.Diorama);
            }
        }

        /// <summary>
        /// Cleanly hides 100% of HUD islands and world overlays for 16:9 / 4K exhibition capture.
        /// Press ESC or H to restore cleanly.
        /// </summary>
        public void SetPhotoMode(bool enabled, bool suppressToast = false, bool notify = true)
        {
            InitializeIfNeeded();
            if (!_initialized) return;

            _isPhotoMode = enabled;
            if (_hudLayer != null)
            {
                _hudLayer.style.display = enabled ? DisplayStyle.None : DisplayStyle.Flex;
            }

            _worldOverlay.SetSuppressed(enabled || _experienceMode != HudExperienceMode.Diorama);

            if (enabled)
            {
                _atmospherePopover.SetOpen(false);
                _contextMicroCard.Close(false);
                if (!suppressToast && _photoToast != null)
                {
                    _photoToast.style.display = DisplayStyle.Flex;
                    _photoToastHideTime = Time.realtimeSinceStartup + 2.2f;
                }
                else if (_photoToast != null)
                {
                    _photoToast.style.display = DisplayStyle.None;
                    _photoToastHideTime = -1f;
                }
            }
            else
            {
                if (_photoToast != null) _photoToast.style.display = DisplayStyle.None;
                _photoToastHideTime = -1f;
            }

            if (notify)
            {
                OnPhotoModeChanged?.Invoke(enabled);
            }
        }

        // Right Character Profile & Qoder Dream Drawer API (100% V2.x compatible)
        public void OpenCharacterDrawer(AgentProfileSnapshot profile, AgentDreamBundle dreamBundle = null)
        {
            InitializeIfNeeded();
            if (!_initialized || profile == null) return;

            // Keep spatial micro-card suppressed whenever the full Profile Drawer is open so it never overlaps speech bubbles or the bed
            _contextMicroCard.Close(false);
            _drawer.OpenForAgent(profile, dreamBundle);
            _bottomBar.SetDrawerOpenOffset(true);
            RefreshDioramaMicroGuideVisibility();
        }

        public void UpdateCharacterProfile(AgentProfileSnapshot profile)
        {
            InitializeIfNeeded();
            if (_initialized && _drawer != null && _drawer.IsOpen && profile != null)
            {
                _drawer.UpdateProfile(profile);
            }
        }

        public void UpdateCharacterDreamBundle(AgentDreamBundle dreamBundle)
        {
            InitializeIfNeeded();
            if (_initialized && _drawer != null && dreamBundle != null)
            {
                _drawer.UpdateDreamBundle(dreamBundle);
            }
        }

        public void CloseCharacterDrawer(bool notify = true)
        {
            if (_initialized)
            {
                _drawer?.Close(notify);
                if (!notify)
                {
                    _bottomBar?.SetDrawerOpenOffset(false);
                }
                RefreshDioramaMicroGuideVisibility();
            }
        }

        public void SetDrawerDreamTab(bool showDreamTab)
        {
            InitializeIfNeeded();
            if (_initialized) _drawer?.SelectTab(showDreamTab);
        }

        public void SetBottomBarExpanded(bool expanded)
        {
            InitializeIfNeeded();
            if (_initialized)
            {
                _bottomBar?.SetExpanded(expanded);
                _topBar?.SetTelemetryExpandedVisual(expanded);
            }
        }

        public void SetWorldMarkers(IReadOnlyList<WorldMarkerData> markers)
        {
            InitializeIfNeeded();
            if (_initialized) _worldOverlay?.SetMarkers(markers);
        }

        public bool IsPointerOverHud()
        {
            if (!_initialized || _isPhotoMode || _root == null || _root.panel == null)
            {
                return false;
            }

            if (_bottomBar != null && _bottomBar.IsScrubbing)
            {
                return true;
            }

            Vector3 mouse = Input.mousePosition;
            Vector2 screenTopLeft = new Vector2(mouse.x, Screen.height - mouse.y);
            Vector2 panelPoint = RuntimePanelUtils.ScreenToPanel(_root.panel, screenTopLeft);
            VisualElement picked = _root.panel.Pick(panelPoint);
            return picked != null && picked.pickingMode == PickingMode.Position;
        }

        private void HandleGlobalHotkeys()
        {
            if (Input.GetKeyDown(KeyCode.H))
            {
                SetPhotoMode(!_isPhotoMode, false, true);
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_isPhotoMode)
                {
                    SetPhotoMode(false, true, true);
                    return;
                }

                if (_roleplayOverlay != null && _roleplayOverlay.IsAnyModalOpen)
                {
                    if (_roleplayOverlay.IsDialogueSessionOpen)
                    {
                        OnRoleplayDialogueSessionCloseRequested?.Invoke();
                        _roleplayOverlay.CloseStoryDialogueStage(notifyHost: true);
                    }
                    _roleplayOverlay.CloseMemoryCardModal();
                    _roleplayOverlay.CloseDialogueChoiceModal();
                    return;
                }

                if (_atmospherePopover != null && _atmospherePopover.IsOpen)
                {
                    _atmospherePopover.SetOpen(false);
                    _topBar.SetAtmospherePopoverOpenVisual(false);
                    return;
                }

                if (_contextMicroCard != null && _contextMicroCard.IsOpen)
                {
                    _contextMicroCard.Close(true);
                    return;
                }

                if (_experienceMode == HudExperienceMode.EmbodiedRoleplay)
                {
                    OnRoleplayToggleRequested?.Invoke(false);
                    return;
                }

                if (_experienceMode == HudExperienceMode.QoderDreamscape)
                {
                    OnDreamscapeToggleRequested?.Invoke(false);
                    return;
                }

                if (_experienceMode == HudExperienceMode.CinemaTour)
                {
                    SetCinemaTourVisual(false);
                    OnCinemaTourToggled?.Invoke(false);
                    return;
                }

                if (_drawer != null && _drawer.IsOpen)
                {
                    CloseCharacterDrawer(true);
                }
            }
        }

        private float ResolveZoomNormalized(Camera cam)
        {
            if (_zoomNormalizedProvider != null)
            {
                return Mathf.Clamp01(_zoomNormalizedProvider());
            }

            if (cam != null && cam.orthographic)
            {
                return Mathf.Clamp01(Mathf.InverseLerp(26.0f, 3.8f, cam.orthographicSize));
            }

            return 0.25f;
        }

        private void CollectHudExclusionRects()
        {
            _hudExclusionRects.Clear();
            AddExclusionIfVisible(_topBar?.CapsuleElement);
            AddExclusionIfVisible(_topBar?.RightIslandElement);
            AddExclusionIfVisible(_floorRail?.CardElement);
            AddExclusionIfVisible(_bottomBar?.PanelElement);
            if (_bottomBar != null && _bottomBar.IsExpanded)
            {
                AddExclusionIfVisible(_bottomBar.TelemetryDrawerElement);
            }

            if (_drawer != null && _drawer.IsOpen)
            {
                AddExclusionIfVisible(_drawer.PanelElement);
            }

            if (_atmospherePopover != null && _atmospherePopover.IsOpen)
            {
                AddExclusionIfVisible(_atmospherePopover.PopoverElement);
            }

            if (_dreamscapeOverlay != null && _dreamscapeOverlay.IsActive)
            {
                AddExclusionIfVisible(_dreamscapeOverlay.TestimonyCardElement);
            }
        }

        private void AddExclusionIfVisible(VisualElement el)
        {
            if (el == null || el.resolvedStyle.display == DisplayStyle.None)
            {
                return;
            }

            Rect wb = el.worldBound;
            if (wb.width > 4f && wb.height > 4f)
            {
                _hudExclusionRects.Add(wb);
            }
        }

        private void BindControllerEvents()
        {
            // Top Corner Islands
            _topBar.OnArmSelected += arm => OnArmSelected?.Invoke(arm);
            _topBar.OnRegimeSelected += regime => OnRegimeSelected?.Invoke(regime);
            _topBar.OnLiveModeToggled += live => OnLiveModeToggled?.Invoke(live);
            _topBar.OnTelemetryPillClicked += () => SetBottomBarExpanded(!_bottomBar.IsExpanded);
            _topBar.OnRoleplayToggleClicked += () =>
            {
                bool next = _experienceMode != HudExperienceMode.EmbodiedRoleplay;
                OnRoleplayToggleRequested?.Invoke(next);
            };
            _topBar.OnDreamscapeToggleClicked += () =>
            {
                bool next = _experienceMode != HudExperienceMode.QoderDreamscape;
                OnDreamscapeToggleRequested?.Invoke(next);
            };
            _topBar.OnAtmospherePopoverClicked += () =>
            {
                _atmospherePopover.ToggleOpen();
                _topBar.SetAtmospherePopoverOpenVisual(_atmospherePopover.IsOpen);
            };
            _topBar.OnSoundMuteToggleClicked += () =>
            {
                bool next = !_isSoundMuted;
                SetSoundMutedVisual(next);
                OnSoundMuteToggled?.Invoke(next);
            };
            _topBar.OnPhotoModeClicked += () => SetPhotoMode(true, false, true);

            // Architectural Floor Rail
            _floorRail.OnFloorSelected += floor => OnFloorSelected?.Invoke(floor);
            _floorRail.OnFloorViewModeSelected += mode => OnFloorViewModeSelected?.Invoke(mode);
            _floorRail.OnFloorStepRequested += delta => OnFloorStepRequested?.Invoke(delta);
            _floorRail.OnAutoHalfWallToggled += enabled => OnAutoHalfWallToggled?.Invoke(enabled);
            _floorRail.OnOverlayModeToggled += mode =>
            {
                _worldOverlay.SetOverlayMode(mode);
                OnOverlayModeToggled?.Invoke(mode);
            };

            // Right Monograph Drawer
            _drawer.OnDrawerClosed += () =>
            {
                _bottomBar.SetDrawerOpenOffset(false);
                OnAgentDrawerClosed?.Invoke();
            };
            _drawer.OnRoomFocusRequested += roomId => OnRoomFocusRequested?.Invoke(roomId);
            _drawer.OnFollowAgentRequested += agentId => OnDrawerFollowAgentRequested?.Invoke(agentId);
            _drawer.OnInspectCardModalRequested += (card, name, room) =>
                _roleplayOverlay.OpenMemoryCardModal(card, name, room, _drawer.ActiveAgentId);
            _drawer.OnDreamDiffRequested += (agentId, branch, day) =>
                OnDreamDiffRequested?.Invoke(agentId, branch, day);
            _drawer.OnPastLifeLandmarkFocusRequested += (agentId, lm) =>
                OnPastLifeLandmarkFocusRequested?.Invoke(agentId, lm);

            // Bottom Chronology Timeline + Collapsible Telemetry Drawer
            _bottomBar.OnPlayPauseClicked += () => OnPlayPauseClicked?.Invoke();
            _bottomBar.OnSpeedSelected += spd => OnSpeedSelected?.Invoke(spd);
            _bottomBar.OnTimelineScrubBegin += () => OnTimelineScrubBegin?.Invoke();
            _bottomBar.OnTimelineScrubTick += tick => OnTimelineScrubTick?.Invoke(tick);
            _bottomBar.OnTimelineScrubEnd += tick => OnTimelineScrubEnd?.Invoke(tick);
            _bottomBar.OnTimelineAnchorClicked += anchor => OnTimelineAnchorClicked?.Invoke(anchor);
            _bottomBar.OnRoomFocusRequested += roomId => OnRoomFocusRequested?.Invoke(roomId);
            _bottomBar.OnChartMetricChanged += metric => OnChartMetricChanged?.Invoke(metric);
            _bottomBar.OnExpandedChanged += expanded =>
            {
                _floorRail.SetBottomBarExpanded(expanded);
                _topBar.SetTelemetryExpandedVisual(expanded);
                RefreshDioramaMicroGuideVisibility();
                OnBottomBarExpandedChanged?.Invoke(expanded);
            };
            _bottomBar.OnFloorSelected += floor => OnFloorSelected?.Invoke(floor);

            // Spatial Contextual Micro-Card
            _contextMicroCard.OnFollowCameraClicked += t => OnContextFollowRequested?.Invoke(t);
            _contextMicroCard.OnInspectMemoryCardClicked += t => OnContextInspectMemoryCardRequested?.Invoke(t);
            _contextMicroCard.OnViewDreamEvolutionClicked += t => OnContextViewDreamRequested?.Invoke(t);
            _contextMicroCard.OnCutToFloorClicked += t => OnContextCutFloorRequested?.Invoke(t);
            _contextMicroCard.OnOpenFullProfileClicked += t => OnContextOpenProfileRequested?.Invoke(t);

            // V4.0 / V4.5 Roleplay Overlay
            _roleplayOverlay.OnRoleSelected += role => OnRoleplayRoleSelected?.Invoke(role);
            _roleplayOverlay.OnExitRoleplayClicked += () => OnRoleplayToggleRequested?.Invoke(false);
            _roleplayOverlay.OnDialogueChoiceSelected += (agentId, style, topic) =>
                OnRoleplayDialogueChoiceSelected?.Invoke(agentId, style, topic);
            _roleplayOverlay.OnPastLifeLandmarkFocusRequested += (agentId, lm) =>
                OnPastLifeLandmarkFocusRequested?.Invoke(agentId, lm);
            _roleplayOverlay.OnBranchOptionSelected += index => OnRoleplayBranchOptionSelected?.Invoke(index);
            _roleplayOverlay.OnDialogueSessionCloseRequested += () => OnRoleplayDialogueSessionCloseRequested?.Invoke();
            _roleplayOverlay.OnPrimaryReticleInteractClicked += () => OnRoleplayPrimaryInteractClicked?.Invoke();
            _roleplayOverlay.OnSecondaryReticleInteractClicked += () => OnRoleplaySecondaryInteractClicked?.Invoke();
            _roleplayOverlay.OnElevatorFloorRequested += floor => OnRoleplayElevatorFloorRequested?.Invoke(floor);
            _roleplayOverlay.OnDialogueVisibilityChanged += open =>
            {
                if (_bottomBarHost != null)
                {
                    _bottomBarHost.style.display = open ? DisplayStyle.None : DisplayStyle.Flex;
                }
            };

            // V4.0 Qoder Dreamscape Overlay
            _dreamscapeOverlay.OnExitDreamscapeClicked += () => OnDreamscapeToggleRequested?.Invoke(false);
            _dreamscapeOverlay.OnRibbonSelectedFromUi += agentId => OnDreamRibbonSelected?.Invoke(agentId);
            _dreamscapeOverlay.OnOpenFullDreamDiffClicked += agentId => OnDreamOpenFullDiffRequested?.Invoke(agentId);
            _dreamscapeOverlay.OnPastLifeLandmarkFocusRequested += (agentId, lm) =>
                OnPastLifeLandmarkFocusRequested?.Invoke(agentId, lm);

            // Atmosphere & Cinema Director Popover
            _atmospherePopover.OnWeatherSelected += weather =>
            {
                _topBar.SetWeatherLabel(weather);
                OnWeatherSelected?.Invoke(weather);
            };
            _atmospherePopover.OnLightingPresetSelected += preset => OnLightingPresetSelected?.Invoke(preset);
            _atmospherePopover.OnCameraPresetSelected += preset =>
            {
                OnCameraPresetSelected?.Invoke(preset);
                if (preset == HudCameraPreset.OverviewPanorama)
                {
                    OnCameraResetClicked?.Invoke();
                }
            };
            _atmospherePopover.OnTiltShiftToggled += enabled => OnTiltShiftToggled?.Invoke(enabled);
            _atmospherePopover.OnEmpathyBloomModeSelected += mode => OnEmpathyBloomModeSelected?.Invoke(mode);
            _atmospherePopover.OnUrbanPulseToggled += enabled => OnUrbanPulseToggled?.Invoke(enabled);
            _atmospherePopover.OnCinemaTourToggled += active => OnCinemaTourToggled?.Invoke(active);
            _atmospherePopover.OnPhotoModeClicked += () =>
            {
                _topBar.SetAtmospherePopoverOpenVisual(false);
                SetPhotoMode(true, false, true);
            };
            _atmospherePopover.OnCaptureExhibitionPngClicked += hiRes =>
            {
                _topBar.SetAtmospherePopoverOpenVisual(false);
                OnCaptureExhibitionPngRequested?.Invoke(hiRes);
            };
        }

        private void BuildDioramaMicroGuide()
        {
            if (_hudLayer == null)
            {
                return;
            }

            VisualElement existing = _hudLayer.Q<VisualElement>("diorama-micro-guide");
            if (existing != null)
            {
                _dioramaMicroGuide = existing;
                return;
            }

            _dioramaMicroGuide = new VisualElement { name = "diorama-micro-guide" };
            _dioramaMicroGuide.AddToClassList("qh-paper-surface");
            _dioramaMicroGuide.AddToClassList("qh-diorama-micro-guide");
            _dioramaMicroGuide.pickingMode = PickingMode.Ignore;
            _dioramaMicroGuide.usageHints = UsageHints.GroupTransform;

            Label guideText = new Label("滚轮指针缩放 · 右键 / QE 环绕 · 双击房间 / 园林 / 长辈平滑降落切入「走进青禾」");
            guideText.AddToClassList("qh-diorama-micro-guide-text");
            guideText.pickingMode = PickingMode.Ignore;

            Button btnDismiss = new Button(() =>
            {
                _dioramaGuideDismissed = true;
                RefreshDioramaMicroGuideVisibility();
            })
            { text = "×" };
            btnDismiss.AddToClassList("qh-diorama-micro-guide-close");

            _dioramaMicroGuide.Add(guideText);
            _dioramaMicroGuide.Add(btnDismiss);
            _hudLayer.Add(_dioramaMicroGuide);
        }

        private void RefreshDioramaMicroGuideVisibility()
        {
            if (_dioramaMicroGuide == null)
            {
                return;
            }

            bool show = !_dioramaGuideDismissed
                && !_isPhotoMode
                && _experienceMode == HudExperienceMode.Diorama
                && !IsBottomBarExpanded
                && !IsDrawerOpen;
            _dioramaMicroGuide.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
