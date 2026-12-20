using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Controller for TopControlBar.uxml V3.0/V4.0:
    /// Replaces full-width SaaS bar with two airy floating corner Swiss x Washi Paper-Craft Islands
    /// (Top-Left Brand Seal + Experiment Arm/Regime/Source; Top-Right Telemetry Drawer Pill +
    /// "走进青禾" Roleplay + "夜间织梦" Dreamscape + Atmosphere/Director Popover + Sound + Photo Mode).
    /// Zero emoji glyphs — all icons rendered via PaperCraftIconElement (Painter2D).
    /// </summary>
    public sealed class TopControlBarController
    {
        public event Action<string> OnArmSelected;
        public event Action<string> OnRegimeSelected;
        public event Action<bool> OnLiveModeToggled;
        public event Action OnTelemetryPillClicked;
        public event Action OnRoleplayToggleClicked;
        public event Action OnDreamscapeToggleClicked;
        public event Action OnAtmospherePopoverClicked;
        public event Action OnSoundMuteToggleClicked;
        public event Action OnPhotoModeClicked;

        private readonly VisualElement _leftIsland;
        private readonly VisualElement _rightIsland;
        private readonly Button _btnBaseline;
        private readonly Button _btnNoCueCard;
        private readonly Button _btnDirectionA;
        private readonly Button _btnRegime2;
        private readonly Button _btnModeReplay;
        private readonly Button _btnModeLive;
        private readonly VisualElement _connDot;

        private readonly Button _btnTelemetryPill;
        private readonly Label _lblTelemetrySummary;
        private readonly Label _lblTelemetryChevron;

        private readonly Button _btnRoleplay;
        private readonly Button _btnDreamscape;
        private readonly Button _btnAtmosphere;
        private readonly Label _lblAtmosphere;
        private readonly Button _btnSound;
        private readonly Button _btnPhoto;

        private readonly PaperCraftIconElement _iconRoleplay;
        private readonly PaperCraftIconElement _iconDreamscape;
        private readonly PaperCraftIconElement _iconSound;

        private string _activeArmId = "DirectionA_Full";
        private string _activeRegimeId = "regime_1_scarcity";
        private string _lastRenderedArmId;
        private string _lastRenderedRegimeId;
        private bool _telemetryOpen;
        private bool _soundMuted;
        private int _lastCommDeciMin = -1;
        private bool _lastEpsOk = true;
        private bool _hasTelemetryCache;
        private HudWeatherPreset _lastWeatherPreset = (HudWeatherPreset)(-1);
        private HudExperienceMode _lastExperienceMode = (HudExperienceMode)(-1);
        private ConnectionState _lastConnState = (ConnectionState)(-1);

        public VisualElement CapsuleElement => _leftIsland;
        public VisualElement RightIslandElement => _rightIsland;

        public TopControlBarController(VisualElement root)
        {
            _leftIsland = root.Q<VisualElement>("top-capsule");
            _rightIsland = root.Q<VisualElement>("top-island-right");
            if (_leftIsland != null) _leftIsland.usageHints = UsageHints.GroupTransform;
            if (_rightIsland != null) _rightIsland.usageHints = UsageHints.GroupTransform;

            // Mount handcrafted Painter2D vector icons
            MountIcon(root, "brand-seal-host", PaperCraftIconKind.QingHeSeal, 20f, SwissPaperPalette.AccentSage, 1.55f);
            MountIcon(root, "icon-telemetry-host", PaperCraftIconKind.TelemetryChart, 14f, SwissPaperPalette.AccentSage, 1.45f);
            _iconRoleplay = MountIcon(root, "icon-roleplay-host", PaperCraftIconKind.RoleplayDoor, 14f, SwissPaperPalette.AccentSage, 1.45f);
            _iconDreamscape = MountIcon(root, "icon-dreamscape-host", PaperCraftIconKind.DreamLantern, 14f, SwissPaperPalette.AccentSlate, 1.45f);
            MountIcon(root, "icon-atmosphere-host", PaperCraftIconKind.AtmosphereSunCloud, 14f, SwissPaperPalette.AccentAmber, 1.45f);
            _iconSound = MountIcon(root, "icon-sound-host", PaperCraftIconKind.SoundOn, 14f, SwissPaperPalette.InkPrimary, 1.45f);
            MountIcon(root, "icon-photo-host", PaperCraftIconKind.PhotoLens, 14f, SwissPaperPalette.InkPrimary, 1.45f);

            _btnBaseline = root.Q<Button>("btn-arm-baseline");
            _btnNoCueCard = root.Q<Button>("btn-arm-nocue");
            _btnDirectionA = root.Q<Button>("btn-arm-direction-a");
            _btnRegime2 = root.Q<Button>("btn-arm-regime2");

            _btnModeReplay = root.Q<Button>("btn-mode-replay");
            _btnModeLive = root.Q<Button>("btn-mode-live");
            _connDot = root.Q<VisualElement>("conn-status-dot");

            _btnTelemetryPill = root.Q<Button>("btn-telemetry-pill");
            _lblTelemetrySummary = root.Q<Label>("lbl-telemetry-summary");
            _lblTelemetryChevron = root.Q<Label>("lbl-telemetry-chevron");

            _btnRoleplay = root.Q<Button>("btn-mode-roleplay");
            _btnDreamscape = root.Q<Button>("btn-mode-dreamscape");
            _btnAtmosphere = root.Q<Button>("btn-atmosphere-popover");
            _lblAtmosphere = root.Q<Label>("lbl-atmosphere-btn");
            _btnSound = root.Q<Button>("btn-sound-toggle");
            _btnPhoto = root.Q<Button>("btn-photo-mode");

            WireEvents();
        }

        public void Render(HudFrameSnapshot frame)
        {
            if (frame == null)
            {
                return;
            }

            _activeArmId = string.IsNullOrEmpty(frame.ArmId) ? _activeArmId : frame.ArmId;
            _activeRegimeId = string.IsNullOrEmpty(frame.RegimeId) ? _activeRegimeId : frame.RegimeId;

            UpdateArmButtons();
            UpdateConnectionIndicator(frame.Connection);
            if (_btnModeLive != null)
            {
                string label = frame.Connection == ConnectionState.LiveConnected ?
                    (frame.InferenceMode == "qoder_cloud" ? "云端" : frame.InferenceMode == "dry_run" ? "模拟" : "实时") :
                    frame.Connection == ConnectionState.LiveReconnecting ? "重连" : "实时";
                if (_btnModeLive.text != label) _btnModeLive.text = label;
                _btnModeLive.tooltip = frame.Connection == ConnectionState.LiveConnected ?
                    (frame.InferenceMode == "qoder_cloud" ? "实时仿真 · Qoder 住户记忆" :
                     frame.InferenceMode == "dry_run" ? "预算模拟 · 无云端调用" : "实时仿真 · 本地记忆") : "连接本地仿真服务";
            }
            if (_btnModeReplay != null)
                _btnModeReplay.text = frame.Connection == ConnectionState.OfflineFallback ? "离线" : "回放";
            UpdateTelemetryPill(frame);
            SetExperienceModeVisual(frame.ActiveExperienceMode);
            SetWeatherLabel(frame.ActiveWeatherPreset);
        }

        public void SetTelemetryExpandedVisual(bool expanded)
        {
            _telemetryOpen = expanded;
            _btnTelemetryPill?.EnableInClassList("qh-telemetry-pill--open", expanded);
            if (_lblTelemetryChevron != null)
            {
                _lblTelemetryChevron.text = expanded ? "▲" : "▼";
            }
        }

        public void SetAtmospherePopoverOpenVisual(bool open)
        {
            _btnAtmosphere?.EnableInClassList("qh-atmosphere-btn--open", open);
        }

        public void SetExperienceModeVisual(HudExperienceMode mode)
        {
            if (_lastExperienceMode == mode) return;
            _lastExperienceMode = mode;

            bool isRoleplay = mode == HudExperienceMode.EmbodiedRoleplay;
            bool isDreamscape = mode == HudExperienceMode.QoderDreamscape;

            _btnRoleplay?.EnableInClassList("qh-mode-pill--roleplay-active", isRoleplay);
            if (_iconRoleplay != null)
            {
                _iconRoleplay.StrokeColor = isRoleplay ? SwissPaperPalette.PaperCardElevated : SwissPaperPalette.AccentSage;
            }

            _btnDreamscape?.EnableInClassList("qh-mode-pill--dreamscape-active", isDreamscape);
            if (_iconDreamscape != null)
            {
                _iconDreamscape.StrokeColor = isDreamscape ? SwissPaperPalette.DreamGold : SwissPaperPalette.AccentSlate;
            }
        }

        public void SetWeatherLabel(HudWeatherPreset preset)
        {
            if (_lblAtmosphere == null || _lastWeatherPreset == preset) return;
            _lastWeatherPreset = preset;
            switch (preset)
            {
                case HudWeatherPreset.GentleRain: _lblAtmosphere.text = "细雨"; break;
                case HudWeatherPreset.MorningMist: _lblAtmosphere.text = "晨雾"; break;
                case HudWeatherPreset.GinkgoAutumn: _lblAtmosphere.text = "金秋"; break;
                default: _lblAtmosphere.text = "光影"; break;
            }
        }

        public void SetSoundMutedVisual(bool muted)
        {
            _soundMuted = muted;
            if (_iconSound != null)
            {
                _iconSound.Kind = muted ? PaperCraftIconKind.SoundOff : PaperCraftIconKind.SoundOn;
                _iconSound.StrokeColor = muted ? SwissPaperPalette.InkMuted : SwissPaperPalette.InkPrimary;
            }
            _btnSound?.EnableInClassList("qh-icon-only-btn--active", !muted);
        }

        private void WireEvents()
        {
            if (_btnBaseline != null) _btnBaseline.clicked += () => OnArmSelected?.Invoke("Baseline");
            if (_btnNoCueCard != null) _btnNoCueCard.clicked += () => OnArmSelected?.Invoke("Ablation_NoCueCard");
            if (_btnDirectionA != null) _btnDirectionA.clicked += () => OnArmSelected?.Invoke("DirectionA_Full");

            if (_btnRegime2 != null)
            {
                _btnRegime2.clicked += () =>
                {
                    string nextRegime = _activeRegimeId == "regime_2_stratified"
                        ? "regime_1_scarcity"
                        : "regime_2_stratified";
                    OnRegimeSelected?.Invoke(nextRegime);
                };
            }

            if (_btnModeReplay != null) _btnModeReplay.clicked += () => OnLiveModeToggled?.Invoke(false);
            if (_btnModeLive != null) _btnModeLive.clicked += () => OnLiveModeToggled?.Invoke(true);
            if (_btnTelemetryPill != null) _btnTelemetryPill.clicked += () => OnTelemetryPillClicked?.Invoke();
            if (_btnRoleplay != null) _btnRoleplay.clicked += () => OnRoleplayToggleClicked?.Invoke();
            if (_btnDreamscape != null) _btnDreamscape.clicked += () => OnDreamscapeToggleClicked?.Invoke();
            if (_btnAtmosphere != null) _btnAtmosphere.clicked += () => OnAtmospherePopoverClicked?.Invoke();
            if (_btnSound != null) _btnSound.clicked += () => OnSoundMuteToggleClicked?.Invoke();
            if (_btnPhoto != null) _btnPhoto.clicked += () => OnPhotoModeClicked?.Invoke();
        }

        private void UpdateArmButtons()
        {
            if (string.Equals(_lastRenderedArmId, _activeArmId, StringComparison.Ordinal)
                && string.Equals(_lastRenderedRegimeId, _activeRegimeId, StringComparison.Ordinal))
            {
                return;
            }
            _lastRenderedArmId = _activeArmId;
            _lastRenderedRegimeId = _activeRegimeId;

            bool isBase = _activeArmId == "Baseline";
            bool isNoCue = _activeArmId == "Ablation_NoCueCard"
                || _activeArmId.StartsWith("Ablation_", StringComparison.Ordinal);
            bool isDirA = _activeArmId == "DirectionA_Full";
            bool isRegime2 = _activeRegimeId == "regime_2_stratified"
                || _activeArmId.StartsWith("R2_", StringComparison.Ordinal)
                || _activeArmId.StartsWith("Int_", StringComparison.Ordinal);

            _btnBaseline?.EnableInClassList("qh-segment-btn--active", isBase);
            _btnNoCueCard?.EnableInClassList("qh-segment-btn--active", isNoCue);
            _btnDirectionA?.EnableInClassList("qh-segment-btn--sage-active", isDirA);
            _btnRegime2?.EnableInClassList("qh-regime-chip--active", isRegime2);
        }

        private void UpdateConnectionIndicator(ConnectionState state)
        {
            if (_lastConnState == state) return;
            _lastConnState = state;

            bool isLive = state == ConnectionState.LiveConnected || state == ConnectionState.LiveReconnecting;
            _btnModeReplay?.EnableInClassList("qh-segment-btn--active", !isLive);
            _btnModeLive?.EnableInClassList("qh-segment-btn--sage-active", state == ConnectionState.LiveConnected);
            _btnModeLive?.EnableInClassList("qh-segment-btn--active", state == ConnectionState.LiveReconnecting);

            if (_connDot != null)
            {
                _connDot.EnableInClassList("qh-conn-dot--live", state == ConnectionState.LiveConnected);
                _connDot.EnableInClassList(
                    "qh-conn-dot--fallback",
                    state == ConnectionState.LiveReconnecting || state == ConnectionState.OfflineFallback);
            }
        }

        private void UpdateTelemetryPill(HudFrameSnapshot frame)
        {
            if (_lblTelemetrySummary == null)
            {
                return;
            }

            int deciMin = Mathf.RoundToInt(frame.Kpis.EffectiveCommMinPerResidentDay * 10f);
            bool ok = Math.Abs(frame.Conservation.ConservationErrorMin) < 1e-9;
            if (!_hasTelemetryCache || deciMin != _lastCommDeciMin || ok != _lastEpsOk)
            {
                _hasTelemetryCache = true;
                _lastCommDeciMin = deciMin;
                _lastEpsOk = ok;
                string epsTag = ok ? "ε<1e-9" : $"ε={Math.Abs(frame.Conservation.ConservationErrorMin):E0}";
                _lblTelemetrySummary.text = $"遥测 · 沟通 {frame.Kpis.EffectiveCommMinPerResidentDay:F1}m · {epsTag}";
            }
            _ = _soundMuted;
        }

        private static PaperCraftIconElement MountIcon(
            VisualElement root,
            string hostName,
            PaperCraftIconKind kind,
            float sizePx,
            Color color,
            float strokeWidth)
        {
            VisualElement host = root.Q<VisualElement>(hostName);
            if (host == null) return null;
            host.Clear();
            PaperCraftIconElement icon = new PaperCraftIconElement(kind, sizePx, color, strokeWidth);
            host.Add(icon);
            return icon;
        }
    }
}
