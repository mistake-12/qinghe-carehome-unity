using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Compact floating Swiss x Washi Atmosphere, Weather, Architectural Vistas,
    /// Cinema Director Auto-Tour & Photo Mode Popover anchored neatly under the top-right cluster.
    /// </summary>
    public sealed class AtmosphereDirectorPopoverController
    {
        public event Action<HudWeatherPreset> OnWeatherSelected;
        public event Action<HudLightingPreset> OnLightingPresetSelected;
        public event Action<HudCameraPreset> OnCameraPresetSelected;
        public event Action<bool> OnTiltShiftToggled;
        public event Action<HudEmpathyBloomMode> OnEmpathyBloomModeSelected;
        public event Action<bool> OnUrbanPulseToggled;
        public event Action<bool> OnCinemaTourToggled;
        public event Action OnPhotoModeClicked;
        public event Action<bool> OnCaptureExhibitionPngClicked;

        private readonly VisualElement _popover;
        private readonly Button _btnWeatherSunny;
        private readonly Button _btnWeatherRain;
        private readonly Button _btnWeatherMist;
        private readonly Button _btnWeatherAutumn;

        private readonly Button _btnLightAuto;
        private readonly Button _btnLightMorning;
        private readonly Button _btnLightDay;
        private readonly Button _btnLightDusk;
        private readonly Button _btnLightBlueHour;
        private readonly Button _btnLightNight;

        private readonly Button _btnCamOverview;
        private readonly Button _btnCamCourtyard;
        private readonly Button _btnCamDining;
        private readonly Button _btnCamRehab;
        private readonly Button _btnCamActivity;
        private readonly Button _btnCamConservatory;

        // V3.5 Exhibition Lens & System-Level Emotional Spectacle Controls
        private readonly Button _btnTiltShiftToggle;
        private readonly Label _lblTiltShift;
        private readonly Button _btnUrbanPulseToggle;
        private readonly Label _lblUrbanPulse;
        private readonly Button _btnBloomAuto;
        private readonly Button _btnBloomWarm;
        private readonly Button _btnBloomCool;

        private readonly Button _btnCinemaTour;
        private readonly Label _cinemaTourLabel;

        // Subtle bottom-left poetic Cinema Director shot caption bar (only visible when tour is running)
        private readonly VisualElement _cinemaCaptionBar;
        private readonly Label _cinemaCaptionText;

        private bool _isOpen;
        private bool _isTourActive;
        private bool _tiltShiftEnabled = true;
        private bool _urbanPulseEnabled = true;
        private HudEmpathyBloomMode _empathyBloomMode = HudEmpathyBloomMode.AutoSimulation;
        private HudWeatherPreset _activeWeather = HudWeatherPreset.Sunny;
        private HudLightingPreset _activeLighting = HudLightingPreset.Auto;
        private HudCameraPreset _activeCamera = HudCameraPreset.OverviewPanorama;

        public bool IsOpen => _isOpen;
        public VisualElement PopoverElement => _popover;

        public AtmosphereDirectorPopoverController(VisualElement popoverLayer, VisualElement cinemaCaptionLayer)
        {
            if (popoverLayer != null) popoverLayer.pickingMode = PickingMode.Ignore;
            if (cinemaCaptionLayer != null) cinemaCaptionLayer.pickingMode = PickingMode.Ignore;

            _popover = new VisualElement { name = "atmosphere-director-popover" };
            _popover.AddToClassList("qh-paper-surface");
            _popover.AddToClassList("qh-atmosphere-popover");
            _popover.pickingMode = PickingMode.Position;
            _popover.usageHints = UsageHints.GroupTransform;
            _popover.style.display = DisplayStyle.None;

            // Section 1: Weather Presets
            _popover.Add(CreateSectionTitle("气象与季节氛围"));
            VisualElement weatherGrid = new VisualElement();
            weatherGrid.AddToClassList("qh-popover-grid-2");

            _btnWeatherSunny = CreateWeatherBtn(PaperCraftIconKind.WeatherSunny, "晴朗日和", HudWeatherPreset.Sunny, SwissPaperPalette.AccentAmber);
            _btnWeatherRain = CreateWeatherBtn(PaperCraftIconKind.WeatherRain, "江南细雨", HudWeatherPreset.GentleRain, SwissPaperPalette.AccentSlate);
            _btnWeatherMist = CreateWeatherBtn(PaperCraftIconKind.WeatherMist, "清晓晨雾", HudWeatherPreset.MorningMist, SwissPaperPalette.InkSecondary);
            _btnWeatherAutumn = CreateWeatherBtn(PaperCraftIconKind.WeatherGinkgo, "银杏金秋", HudWeatherPreset.GinkgoAutumn, SwissPaperPalette.AccentTerracotta);

            weatherGrid.Add(_btnWeatherSunny);
            weatherGrid.Add(_btnWeatherRain);
            weatherGrid.Add(_btnWeatherMist);
            weatherGrid.Add(_btnWeatherAutumn);
            _popover.Add(weatherGrid);

            _popover.Add(CreateDivider());

            // Section 2: Time-of-Day Lighting Preview
            _popover.Add(CreateSectionTitle("天光色本预览"));
            VisualElement lightRow = new VisualElement();
            lightRow.AddToClassList("qh-segment-well");
            lightRow.AddToClassList("qh-popover-segment-full");

            _btnLightAuto = CreateLightBtn("跟随", HudLightingPreset.Auto, false);
            _btnLightMorning = CreateLightBtn("晨", HudLightingPreset.Morning, false);
            _btnLightDay = CreateLightBtn("昼", HudLightingPreset.BrightDay, false);
            _btnLightDusk = CreateLightBtn("昏", HudLightingPreset.GoldenDusk, false);
            _btnLightBlueHour = CreateLightBtn("蓝", HudLightingPreset.BlueHour, false);
            _btnLightNight = CreateLightBtn("夜", HudLightingPreset.WarmNight, true);

            lightRow.Add(_btnLightAuto);
            lightRow.Add(_btnLightMorning);
            lightRow.Add(_btnLightDay);
            lightRow.Add(_btnLightDusk);
            lightRow.Add(_btnLightBlueHour);
            lightRow.Add(_btnLightNight);
            _popover.Add(lightRow);

            _popover.Add(CreateDivider());

            // Section 3: Curated Architectural Vistas
            _popover.Add(CreateSectionTitle("建筑机位速览"));
            VisualElement camGrid = new VisualElement();
            camGrid.AddToClassList("qh-popover-grid-3");

            _btnCamOverview = CreateCamBtn("全景白模", HudCameraPreset.OverviewPanorama);
            _btnCamCourtyard = CreateCamBtn("疗愈庭院", HudCameraPreset.CourtyardGarden);
            _btnCamDining = CreateCamBtn("1F 厨餐", HudCameraPreset.KitchenDining);
            _btnCamRehab = CreateCamBtn("2F 康复厅", HudCameraPreset.RehabTherapyHall);
            _btnCamActivity = CreateCamBtn("3F 活动厅", HudCameraPreset.GrandActivityHall);
            _btnCamConservatory = CreateCamBtn("4F 阳光花房", HudCameraPreset.ConservatorySkyGarden);

            camGrid.Add(_btnCamOverview);
            camGrid.Add(_btnCamCourtyard);
            camGrid.Add(_btnCamDining);
            camGrid.Add(_btnCamRehab);
            camGrid.Add(_btnCamActivity);
            camGrid.Add(_btnCamConservatory);
            _popover.Add(camGrid);

            _popover.Add(CreateDivider());

            // Section 3.5 (V3.5): Exhibition Tilt-Shift Lens & Empathy Bloom / Urban Pulse Controls
            _popover.Add(CreateSectionTitle("移轴镜头与城市共鸣"));

            VisualElement spectacleGrid = new VisualElement();
            spectacleGrid.AddToClassList("qh-popover-grid-2");

            _btnTiltShiftToggle = new Button(() =>
            {
                _tiltShiftEnabled = !_tiltShiftEnabled;
                RefreshStyles();
                OnTiltShiftToggled?.Invoke(_tiltShiftEnabled);
            });
            _btnTiltShiftToggle.AddToClassList("qh-popover-tile");
            PaperCraftIconElement tiltIcon = new PaperCraftIconElement(PaperCraftIconKind.TiltShiftLens, 14f, SwissPaperPalette.AccentSage, 1.45f);
            tiltIcon.style.marginRight = 5f;
            _lblTiltShift = new Label("移轴微缩镜头");
            _lblTiltShift.pickingMode = PickingMode.Ignore;
            _btnTiltShiftToggle.Add(tiltIcon);
            _btnTiltShiftToggle.Add(_lblTiltShift);

            _btnUrbanPulseToggle = new Button(() =>
            {
                _urbanPulseEnabled = !_urbanPulseEnabled;
                RefreshStyles();
                OnUrbanPulseToggled?.Invoke(_urbanPulseEnabled);
            });
            _btnUrbanPulseToggle.AddToClassList("qh-popover-tile");
            PaperCraftIconElement pulseIcon = new PaperCraftIconElement(PaperCraftIconKind.CityLandmark, 14f, SwissPaperPalette.AccentKiln, 1.45f);
            pulseIcon.style.marginRight = 5f;
            _lblUrbanPulse = new Label("都市双速脉搏");
            _lblUrbanPulse.pickingMode = PickingMode.Ignore;
            _btnUrbanPulseToggle.Add(pulseIcon);
            _btnUrbanPulseToggle.Add(_lblUrbanPulse);

            spectacleGrid.Add(_btnTiltShiftToggle);
            spectacleGrid.Add(_btnUrbanPulseToggle);
            _popover.Add(spectacleGrid);

            VisualElement bloomBlock = new VisualElement();
            bloomBlock.AddToClassList("qh-popover-bloom-block");

            VisualElement bloomHeader = new VisualElement();
            bloomHeader.AddToClassList("qh-popover-bloom-header");
            PaperCraftIconElement bloomIcon = new PaperCraftIconElement(PaperCraftIconKind.EmpathyBloom, 13f, SwissPaperPalette.AccentKiln, 1.4f);
            bloomIcon.style.marginRight = 5f;
            Label bloomCaption = new Label("善意染境 · 情绪水彩");
            bloomCaption.AddToClassList("qh-popover-bloom-caption");
            bloomHeader.Add(bloomIcon);
            bloomHeader.Add(bloomCaption);

            VisualElement bloomWell = new VisualElement();
            bloomWell.AddToClassList("qh-segment-well");
            bloomWell.AddToClassList("qh-popover-bloom-well");

            _btnBloomAuto = CreateBloomBtn("自动随模拟", HudEmpathyBloomMode.AutoSimulation, false);
            _btnBloomWarm = CreateBloomBtn("方向A 绽放", HudEmpathyBloomMode.ShowcaseWarmBloom, false);
            _btnBloomCool = CreateBloomBtn("Baseline 对照", HudEmpathyBloomMode.ShowcaseCoolBaseline, true);

            bloomWell.Add(_btnBloomAuto);
            bloomWell.Add(_btnBloomWarm);
            bloomWell.Add(_btnBloomCool);

            bloomBlock.Add(bloomHeader);
            bloomBlock.Add(bloomWell);
            _popover.Add(bloomBlock);

            _popover.Add(CreateDivider());

            // Section 4: Cinema Director Auto-Tour & Photo Mode Capture
            _popover.Add(CreateSectionTitle("导览巡航与展陈摄影"));

            _btnCinemaTour = new Button(() =>
            {
                bool next = !_isTourActive;
                SetCinemaTourVisual(next);
                OnCinemaTourToggled?.Invoke(next);
            });
            _btnCinemaTour.AddToClassList("qh-popover-action-row");
            PaperCraftIconElement tourIcon = new PaperCraftIconElement(PaperCraftIconKind.CinemaTour, 14f, SwissPaperPalette.AccentSage, 1.45f);
            tourIcon.style.marginRight = 6f;
            _cinemaTourLabel = new Label("开启影院导览自动巡航");
            _cinemaTourLabel.pickingMode = PickingMode.Ignore;
            _btnCinemaTour.Add(tourIcon);
            _btnCinemaTour.Add(_cinemaTourLabel);
            _popover.Add(_btnCinemaTour);

            VisualElement photoRow = new VisualElement();
            photoRow.style.flexDirection = FlexDirection.Row;
            photoRow.style.marginTop = 5f;

            Button btnPhoto = new Button(() =>
            {
                SetOpen(false);
                OnPhotoModeClicked?.Invoke();
            });
            btnPhoto.AddToClassList("qh-popover-mini-btn");
            btnPhoto.style.marginRight = 5f;
            PaperCraftIconElement lensIcon = new PaperCraftIconElement(PaperCraftIconKind.PhotoLens, 13f, SwissPaperPalette.InkPrimary, 1.4f);
            lensIcon.style.marginRight = 4f;
            Label photoLbl = new Label("纯净摄影 (H)");
            photoLbl.pickingMode = PickingMode.Ignore;
            btnPhoto.Add(lensIcon);
            btnPhoto.Add(photoLbl);

            Button btnCapture4K = new Button(() =>
            {
                SetOpen(false);
                OnCaptureExhibitionPngClicked?.Invoke(true);
            })
            { text = "导出 4K 静帧" };
            btnCapture4K.AddToClassList("qh-popover-mini-btn");

            photoRow.Add(btnPhoto);
            photoRow.Add(btnCapture4K);
            _popover.Add(photoRow);

            popoverLayer?.Add(_popover);

            // Subtle Cinema Tour Shot Caption Bar
            _cinemaCaptionBar = new VisualElement { name = "cinema-caption-bar" };
            _cinemaCaptionBar.AddToClassList("qh-paper-surface");
            _cinemaCaptionBar.AddToClassList("qh-cinema-caption");
            _cinemaCaptionBar.pickingMode = PickingMode.Position;
            _cinemaCaptionBar.style.display = DisplayStyle.None;

            PaperCraftIconElement capIcon = new PaperCraftIconElement(PaperCraftIconKind.CinemaTour, 14f, SwissPaperPalette.AccentAmber, 1.45f);
            capIcon.style.marginRight = 7f;
            _cinemaCaptionText = new Label("影院导览 · 正在巡航白模城市与青禾庭院");
            _cinemaCaptionText.AddToClassList("qh-cinema-caption-text");

            Button btnStopTour = new Button(() =>
            {
                SetCinemaTourVisual(false);
                OnCinemaTourToggled?.Invoke(false);
            })
            { text = "停止巡航" };
            btnStopTour.AddToClassList("qh-btn-outline");
            btnStopTour.style.marginLeft = 10f;

            _cinemaCaptionBar.Add(capIcon);
            _cinemaCaptionBar.Add(_cinemaCaptionText);
            _cinemaCaptionBar.Add(btnStopTour);
            cinemaCaptionLayer?.Add(_cinemaCaptionBar);

            RefreshStyles();
        }

        public void SetOpen(bool open)
        {
            _isOpen = open;
            _popover.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void ToggleOpen() => SetOpen(!_isOpen);

        public void SetWeatherVisual(HudWeatherPreset preset)
        {
            if (_activeWeather == preset) return;
            _activeWeather = preset;
            RefreshStyles();
        }

        public void SetLightingVisual(HudLightingPreset preset)
        {
            if (_activeLighting == preset) return;
            _activeLighting = preset;
            RefreshStyles();
        }

        public void SetCameraVisual(HudCameraPreset preset)
        {
            if (_activeCamera == preset) return;
            _activeCamera = preset;
            RefreshStyles();
        }

        public void SetTiltShiftVisual(bool enabled)
        {
            if (_tiltShiftEnabled == enabled) return;
            _tiltShiftEnabled = enabled;
            RefreshStyles();
        }

        public void SetEmpathyBloomVisual(HudEmpathyBloomMode mode)
        {
            if (_empathyBloomMode == mode) return;
            _empathyBloomMode = mode;
            RefreshStyles();
        }

        public void SetUrbanPulseVisual(bool enabled)
        {
            if (_urbanPulseEnabled == enabled) return;
            _urbanPulseEnabled = enabled;
            RefreshStyles();
        }

        public void SetCinemaTourVisual(bool active, string captionZh = null)
        {
            _isTourActive = active;
            _cinemaTourLabel.text = active ? "停止影院导览巡航" : "开启影院导览自动巡航";
            _btnCinemaTour.EnableInClassList("qh-popover-action-row--active", active);

            if (!string.IsNullOrEmpty(captionZh))
            {
                _cinemaCaptionText.text = captionZh;
            }

            _cinemaCaptionBar.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void RefreshStyles()
        {
            _btnWeatherSunny?.EnableInClassList("qh-popover-tile--active", _activeWeather == HudWeatherPreset.Sunny);
            _btnWeatherRain?.EnableInClassList("qh-popover-tile--active", _activeWeather == HudWeatherPreset.GentleRain);
            _btnWeatherMist?.EnableInClassList("qh-popover-tile--active", _activeWeather == HudWeatherPreset.MorningMist);
            _btnWeatherAutumn?.EnableInClassList("qh-popover-tile--active", _activeWeather == HudWeatherPreset.GinkgoAutumn);

            _btnLightAuto?.EnableInClassList("qh-segment-btn--active", _activeLighting == HudLightingPreset.Auto);
            _btnLightMorning?.EnableInClassList("qh-segment-btn--amber-active", _activeLighting == HudLightingPreset.Morning);
            _btnLightDay?.EnableInClassList("qh-segment-btn--active", _activeLighting == HudLightingPreset.BrightDay);
            _btnLightDusk?.EnableInClassList("qh-segment-btn--amber-active", _activeLighting == HudLightingPreset.GoldenDusk);
            _btnLightBlueHour?.EnableInClassList("qh-segment-btn--slate-active", _activeLighting == HudLightingPreset.BlueHour);
            _btnLightNight?.EnableInClassList("qh-segment-btn--slate-active", _activeLighting == HudLightingPreset.WarmNight);

            _btnCamOverview?.EnableInClassList("qh-popover-tile--active", _activeCamera == HudCameraPreset.OverviewPanorama);
            _btnCamCourtyard?.EnableInClassList("qh-popover-tile--active", _activeCamera == HudCameraPreset.CourtyardGarden);
            _btnCamDining?.EnableInClassList("qh-popover-tile--active", _activeCamera == HudCameraPreset.KitchenDining || _activeCamera == HudCameraPreset.DiningLounge);
            _btnCamRehab?.EnableInClassList("qh-popover-tile--active", _activeCamera == HudCameraPreset.RehabTherapyHall);
            _btnCamActivity?.EnableInClassList("qh-popover-tile--active", _activeCamera == HudCameraPreset.GrandActivityHall);
            _btnCamConservatory?.EnableInClassList("qh-popover-tile--active", _activeCamera == HudCameraPreset.ConservatorySkyGarden);

            _btnTiltShiftToggle?.EnableInClassList("qh-popover-tile--active", _tiltShiftEnabled);
            if (_lblTiltShift != null)
            {
                _lblTiltShift.text = _tiltShiftEnabled ? "移轴微缩镜头" : "移轴镜头 · 关";
            }

            _btnUrbanPulseToggle?.EnableInClassList("qh-popover-tile--amber-active", _urbanPulseEnabled);
            if (_lblUrbanPulse != null)
            {
                _lblUrbanPulse.text = _urbanPulseEnabled ? "都市双速脉搏" : "都市脉搏 · 关";
            }

            _btnBloomAuto?.EnableInClassList("qh-segment-btn--active", _empathyBloomMode == HudEmpathyBloomMode.AutoSimulation);
            _btnBloomWarm?.EnableInClassList("qh-segment-btn--amber-active", _empathyBloomMode == HudEmpathyBloomMode.ShowcaseWarmBloom);
            _btnBloomCool?.EnableInClassList("qh-segment-btn--slate-active", _empathyBloomMode == HudEmpathyBloomMode.ShowcaseCoolBaseline);
        }

        private Button CreateWeatherBtn(PaperCraftIconKind iconKind, string text, HudWeatherPreset preset, Color tint)
        {
            Button btn = new Button(() =>
            {
                _activeWeather = preset;
                RefreshStyles();
                OnWeatherSelected?.Invoke(preset);
            });
            btn.AddToClassList("qh-popover-tile");
            PaperCraftIconElement icon = new PaperCraftIconElement(iconKind, 14f, tint, 1.45f);
            icon.style.marginRight = 5f;
            Label lbl = new Label(text);
            lbl.pickingMode = PickingMode.Ignore;
            btn.Add(icon);
            btn.Add(lbl);
            return btn;
        }

        private Button CreateLightBtn(string text, HudLightingPreset preset, bool isLast)
        {
            Button btn = new Button(() =>
            {
                _activeLighting = preset;
                RefreshStyles();
                OnLightingPresetSelected?.Invoke(preset);
            })
            { text = text };
            btn.AddToClassList("qh-segment-btn");
            btn.AddToClassList("qh-popover-light-btn");
            if (isLast) btn.AddToClassList("qh-segment-btn--last");
            return btn;
        }

        private Button CreateCamBtn(string text, HudCameraPreset preset)
        {
            Button btn = new Button(() =>
            {
                _activeCamera = preset;
                RefreshStyles();
                OnCameraPresetSelected?.Invoke(preset);
            })
            { text = text };
            btn.AddToClassList("qh-popover-tile");
            btn.AddToClassList("qh-popover-cam-tile");
            return btn;
        }

        private Button CreateBloomBtn(string text, HudEmpathyBloomMode mode, bool isLast)
        {
            Button btn = new Button(() =>
            {
                _empathyBloomMode = mode;
                RefreshStyles();
                OnEmpathyBloomModeSelected?.Invoke(mode);
            })
            { text = text };
            btn.AddToClassList("qh-segment-btn");
            btn.AddToClassList("qh-popover-bloom-btn");
            if (isLast) btn.AddToClassList("qh-segment-btn--last");
            return btn;
        }

        private static Label CreateSectionTitle(string text)
        {
            Label lbl = new Label(text);
            lbl.AddToClassList("qh-label-section");
            lbl.style.marginBottom = 5f;
            return lbl;
        }

        private static VisualElement CreateDivider()
        {
            VisualElement div = new VisualElement();
            div.AddToClassList("qh-h-divider");
            return div;
        }
    }
}
