using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Controller for ArchitecturalFloorRail.uxml V3.0:
    /// True-elevation architectural floor sectioning rail (1F ±0.0m / 2F +3.2m / 3F +6.4m / 4F +9.6m),
    /// 30 single suites per floor (120 suites total), ▲/▼ floor stepper, Whole / True Section / Solo /
    /// Axonometric Explode modes, Sims-style Auto Front-Wall Half-Drop toggle, and Clean Labels toggle.
    /// </summary>
    public sealed class ArchitecturalFloorRailController
    {
        public const int AllFloorsIndex = -1;

        private static readonly string[] DefaultFloorLabels =
        {
            "厨餐大堂·庭院",
            "南康复疗养厅",
            "南大活动厅",
            "阳光花房·天台"
        };

        private static readonly string[] DefaultElevationLabels =
        {
            "±0.0m",
            "+3.2m",
            "+6.4m",
            "+9.6m"
        };

        public event Action<int> OnFloorSelected;
        public event Action<HudFloorViewMode> OnFloorViewModeSelected;
        public event Action<int> OnFloorStepRequested;
        public event Action<bool> OnAutoHalfWallToggled;
        public event Action<WorldOverlayMode> OnOverlayModeToggled;

        private readonly VisualElement _host;
        private readonly VisualElement _card;
        private readonly Label _headerBadge;

        private readonly Button _btnStepUp;
        private readonly Button _btnStepDown;

        private readonly Button _btnModeFull;
        private readonly Button _btnModeSolo;
        private readonly Button _btnModeCutaway;
        private readonly Button _btnModeExploded;

        private readonly Button[] _floorButtons;
        private readonly Label[] _floorSubLabels;
        private readonly Label[] _floorElevLabels;
        private readonly Label[] _floorCapLabels;
        private readonly Label[] _floorCountLabels;

        private readonly Button _btnHalfWall;
        private readonly PaperCraftIconElement _halfWallIcon;
        private readonly Button _btnCleanLabels;

        private HudFloorViewMode _activeViewMode = HudFloorViewMode.FullBuilding;
        private int _selectedFloorIndex;
        private int _totalSuites = 120;
        private bool _autoHalfWallEnabled = true;
        private WorldOverlayMode _overlayMode = WorldOverlayMode.AutoProgressive;

        // Dirty caches to avoid per-tick string allocations and text layout invalidation
        private readonly int[] _lastFloorCounts = { -1, -1, -1, -1 };
        private readonly int[] _lastFloorCaps = { -1, -1, -1, -1 };
        private readonly bool[] _lastFloorAlerts = new bool[4];
        private readonly string[] _lastFloorSubRaw = new string[4];
        private readonly int[] _lastFloorElevDeci = { -1, -1, -1, -1 };
        private HudFloorViewMode _lastRenderedViewMode = (HudFloorViewMode)(-1);
        private int _lastRenderedSelectedFloor = -1;
        private int _lastRenderedTotalSuites = -1;
        private int _lastVisibleFloors = -1;

        public VisualElement CardElement => _card;
        public HudFloorViewMode ActiveViewMode => _activeViewMode;
        public int SelectedFloorIndex => _selectedFloorIndex;
        public int ActiveFloorIndex => _activeViewMode == HudFloorViewMode.FullBuilding ? AllFloorsIndex : _selectedFloorIndex;
        public WorldOverlayMode OverlayMode => _overlayMode;
        public bool AutoHalfWallEnabled => _autoHalfWallEnabled;

        public ArchitecturalFloorRailController(VisualElement root)
        {
            _host = root.Q<VisualElement>("floor-rail-host");
            _card = root.Q<VisualElement>("floor-rail-card");
            if (_card != null) _card.usageHints = UsageHints.GroupTransform;
            _headerBadge = root.Q<Label>("lbl-floor-rail-badge");

            VisualElement headerIconHost = root.Q<VisualElement>("icon-floor-rail-host");
            if (headerIconHost != null)
            {
                headerIconHost.Clear();
                headerIconHost.Add(new PaperCraftIconElement(PaperCraftIconKind.FloorCutaway, 13f, SwissPaperPalette.AccentSage, 1.4f));
            }

            _btnStepUp = root.Q<Button>("btn-rail-step-up");
            _btnStepDown = root.Q<Button>("btn-rail-step-down");

            _btnModeFull = root.Q<Button>("btn-mode-full");
            _btnModeSolo = root.Q<Button>("btn-mode-solo");
            _btnModeCutaway = root.Q<Button>("btn-mode-cutaway");
            _btnModeExploded = root.Q<Button>("btn-mode-exploded");

            _floorButtons = new[]
            {
                root.Q<Button>("btn-rail-floor-0"),
                root.Q<Button>("btn-rail-floor-1"),
                root.Q<Button>("btn-rail-floor-2"),
                root.Q<Button>("btn-rail-floor-3")
            };

            _floorSubLabels = new[]
            {
                root.Q<Label>("lbl-rail-sub-0"),
                root.Q<Label>("lbl-rail-sub-1"),
                root.Q<Label>("lbl-rail-sub-2"),
                root.Q<Label>("lbl-rail-sub-3")
            };

            _floorElevLabels = new[]
            {
                root.Q<Label>("lbl-rail-elev-0"),
                root.Q<Label>("lbl-rail-elev-1"),
                root.Q<Label>("lbl-rail-elev-2"),
                root.Q<Label>("lbl-rail-elev-3")
            };

            _floorCapLabels = new[]
            {
                root.Q<Label>("lbl-rail-cap-0"),
                root.Q<Label>("lbl-rail-cap-1"),
                root.Q<Label>("lbl-rail-cap-2"),
                root.Q<Label>("lbl-rail-cap-3")
            };

            _floorCountLabels = new[]
            {
                root.Q<Label>("lbl-rail-cnt-0"),
                root.Q<Label>("lbl-rail-cnt-1"),
                root.Q<Label>("lbl-rail-cnt-2"),
                root.Q<Label>("lbl-rail-cnt-3")
            };

            _btnHalfWall = root.Q<Button>("btn-rail-half-wall");
            VisualElement hwHost = root.Q<VisualElement>("icon-half-wall-host");
            if (hwHost != null)
            {
                hwHost.Clear();
                _halfWallIcon = new PaperCraftIconElement(PaperCraftIconKind.HalfWallDrop, 12f, SwissPaperPalette.AccentSage, 1.4f);
                hwHost.Add(_halfWallIcon);
            }

            _btnCleanLabels = root.Q<Button>("btn-rail-clean-labels");

            WireEvents();
            SetViewModeVisual(HudFloorViewMode.FullBuilding, 0);
            SetAutoHalfWallVisual(true);
            SetOverlayMode(WorldOverlayMode.AutoProgressive);
        }

        public void Render(
            HudFloorViewMode viewMode,
            int selectedFloorIndex,
            int availableFloorCount,
            IReadOnlyList<FloorSummaryEntry> floorSummaries)
        {
            int visibleFloors = Math.Max(1, Math.Min(4, availableFloorCount));
            bool hasSummaries = floorSummaries != null && floorSummaries.Count > 0;
            int totalSuites = 0;

            bool visibleChanged = _lastVisibleFloors != visibleFloors;
            _lastVisibleFloors = visibleFloors;

            for (int f = 0; f < _floorButtons.Length; f++)
            {
                Button btn = _floorButtons[f];
                if (btn != null && visibleChanged)
                {
                    btn.style.display = f < visibleFloors ? DisplayStyle.Flex : DisplayStyle.None;
                }

                FloorSummaryEntry summary = default;
                bool found = false;
                if (hasSummaries)
                {
                    for (int s = 0; s < floorSummaries.Count; s++)
                    {
                        if (floorSummaries[s].FloorIndex == f)
                        {
                            summary = floorSummaries[s];
                            found = true;
                            break;
                        }
                    }
                }

                if (_floorSubLabels[f] != null)
                {
                    string rawSub = found ? summary.LabelZh : null;
                    if (!string.Equals(_lastFloorSubRaw[f], rawSub, StringComparison.Ordinal))
                    {
                        _lastFloorSubRaw[f] = rawSub;
                        _floorSubLabels[f].text = !string.IsNullOrEmpty(rawSub)
                            ? ResolveFloorSubtitle(rawSub, f)
                            : DefaultFloorLabels[f];
                    }
                }

                if (_floorElevLabels[f] != null)
                {
                    float elev = found && summary.ElevationMeters > 0.01f ? summary.ElevationMeters : f * 3.2f;
                    int elevDeci = (int)Math.Round(elev * 10.0);
                    if (_lastFloorElevDeci[f] != elevDeci)
                    {
                        _lastFloorElevDeci[f] = elevDeci;
                        _floorElevLabels[f].text = elev < 0.05f ? "±0.0m" : $"+{elev:F1}m";
                    }
                }

                int cap = found && summary.BedCapacity > 0 ? summary.BedCapacity : 30;
                if (f < visibleFloors) totalSuites += cap;

                if (_floorCapLabels[f] != null && _lastFloorCaps[f] != cap)
                {
                    _lastFloorCaps[f] = cap;
                    _floorCapLabels[f].text = $"{cap}单间";
                }

                if (_floorCountLabels[f] != null)
                {
                    int countVal = found ? (summary.ResidentCount + summary.StaffCount) : -2;
                    if (_lastFloorCounts[f] != countVal)
                    {
                        _lastFloorCounts[f] = countVal;
                        _floorCountLabels[f].text = countVal >= 0 ? (countVal > 0 ? $"{countVal}人" : "0") : "—";
                    }
                }

                bool hasAlert = found && summary.HasAlert;
                if (_lastFloorAlerts[f] != hasAlert)
                {
                    _lastFloorAlerts[f] = hasAlert;
                    btn?.EnableInClassList("qh-floor-tier-btn--alert", hasAlert);
                }
            }

            _totalSuites = totalSuites > 0 ? totalSuites : 120;
            SetViewModeVisual(viewMode, selectedFloorIndex);
        }

        public void SetBottomBarExpanded(bool expanded)
        {
            _host?.EnableInClassList("qh-floor-rail-host--bottom-expanded", expanded);
        }

        public void SetAutoHalfWallVisual(bool enabled)
        {
            _autoHalfWallEnabled = enabled;
            _btnHalfWall?.EnableInClassList("qh-rail-mini-btn--active", enabled);
            if (_halfWallIcon != null)
            {
                _halfWallIcon.StrokeColor = enabled ? SwissPaperPalette.AccentSage : SwissPaperPalette.InkSecondary;
            }
        }

        public void SetOverlayMode(WorldOverlayMode mode)
        {
            _overlayMode = mode;
            if (_btnCleanLabels != null)
            {
                bool isClean = mode == WorldOverlayMode.CleanOverview;
                _btnCleanLabels.text = isClean ? "净景模式" : "标注：自动";
                _btnCleanLabels.EnableInClassList("qh-rail-mini-btn--active", isClean);
            }
        }

        public void SetActiveFloorVisual(int floorIndex)
        {
            if (floorIndex < 0)
            {
                SetViewModeVisual(HudFloorViewMode.FullBuilding, _selectedFloorIndex);
            }
            else
            {
                HudFloorViewMode mode = _activeViewMode == HudFloorViewMode.FullBuilding
                    ? HudFloorViewMode.StackedCutaway
                    : _activeViewMode;
                SetViewModeVisual(mode, floorIndex);
            }
        }

        public void SetViewModeVisual(HudFloorViewMode mode, int selectedFloorIndex)
        {
            int nextFloor = (selectedFloorIndex >= 0 && selectedFloorIndex < 4) ? selectedFloorIndex : _selectedFloorIndex;
            bool badgeDirty = _lastRenderedViewMode != mode || _lastRenderedSelectedFloor != nextFloor || _lastRenderedTotalSuites != _totalSuites;
            if (!badgeDirty)
            {
                return;
            }

            _activeViewMode = mode;
            _selectedFloorIndex = nextFloor;

            _btnModeFull?.EnableInClassList("qh-segment-btn--sage-active", mode == HudFloorViewMode.FullBuilding);
            _btnModeSolo?.EnableInClassList("qh-segment-btn--sage-active", mode == HudFloorViewMode.SoloFloor);
            _btnModeCutaway?.EnableInClassList("qh-segment-btn--sage-active", mode == HudFloorViewMode.StackedCutaway);
            _btnModeExploded?.EnableInClassList("qh-segment-btn--sage-active", mode == HudFloorViewMode.ExplodedDeck);

            bool highlightSingleFloor = mode != HudFloorViewMode.FullBuilding;
            for (int f = 0; f < _floorButtons.Length; f++)
            {
                _floorButtons[f]?.EnableInClassList(
                    "qh-floor-tier-btn--active",
                    highlightSingleFloor && f == _selectedFloorIndex);
            }

            _lastRenderedViewMode = mode;
            _lastRenderedSelectedFloor = _selectedFloorIndex;
            _lastRenderedTotalSuites = _totalSuites;

            if (_headerBadge != null)
            {
                string elev = _selectedFloorIndex < DefaultElevationLabels.Length
                    ? DefaultElevationLabels[_selectedFloorIndex]
                    : $"+{_selectedFloorIndex * 3.2f:F1}m";
                switch (mode)
                {
                    case HudFloorViewMode.SoloFloor:
                        _headerBadge.text = $"单层 · {_selectedFloorIndex + 1}F ({elev})";
                        break;
                    case HudFloorViewMode.StackedCutaway:
                        _headerBadge.text = $"真高剖切 · {_selectedFloorIndex + 1}F ({elev})";
                        break;
                    case HudFloorViewMode.ExplodedDeck:
                        _headerBadge.text = $"轴测展层 · {_selectedFloorIndex + 1}F";
                        break;
                    default:
                        _headerBadge.text = $"整楼 · {_totalSuites}单间";
                        break;
                }
            }
        }

        private void WireEvents()
        {
            if (_btnStepUp != null) _btnStepUp.clicked += () => OnFloorStepRequested?.Invoke(1);
            if (_btnStepDown != null) _btnStepDown.clicked += () => OnFloorStepRequested?.Invoke(-1);

            if (_btnModeFull != null) _btnModeFull.clicked += () => OnFloorViewModeSelected?.Invoke(HudFloorViewMode.FullBuilding);
            if (_btnModeSolo != null) _btnModeSolo.clicked += () => OnFloorViewModeSelected?.Invoke(HudFloorViewMode.SoloFloor);
            if (_btnModeCutaway != null) _btnModeCutaway.clicked += () => OnFloorViewModeSelected?.Invoke(HudFloorViewMode.StackedCutaway);
            if (_btnModeExploded != null) _btnModeExploded.clicked += () => OnFloorViewModeSelected?.Invoke(HudFloorViewMode.ExplodedDeck);

            for (int f = 0; f < _floorButtons.Length; f++)
            {
                int capturedFloor = f;
                if (_floorButtons[f] != null)
                {
                    _floorButtons[f].clicked += () => OnFloorSelected?.Invoke(capturedFloor);
                }
            }

            if (_btnHalfWall != null)
            {
                _btnHalfWall.clicked += () =>
                {
                    bool next = !_autoHalfWallEnabled;
                    SetAutoHalfWallVisual(next);
                    OnAutoHalfWallToggled?.Invoke(next);
                };
            }

            if (_btnCleanLabels != null)
            {
                _btnCleanLabels.clicked += () =>
                {
                    WorldOverlayMode next = _overlayMode == WorldOverlayMode.AutoProgressive
                        ? WorldOverlayMode.CleanOverview
                        : WorldOverlayMode.AutoProgressive;
                    SetOverlayMode(next);
                    OnOverlayModeToggled?.Invoke(next);
                };
            }
        }

        private static string ResolveFloorSubtitle(string labelZh, int floorIndex)
        {
            int idx = Math.Max(0, Math.Min(DefaultFloorLabels.Length - 1, floorIndex));
            if (string.IsNullOrWhiteSpace(labelZh))
            {
                return DefaultFloorLabels[idx];
            }

            string trimmed = labelZh.Trim();
            int dot = trimmed.IndexOf('·');
            if (dot >= 0 && dot + 1 < trimmed.Length)
            {
                trimmed = trimmed.Substring(dot + 1).Trim();
            }

            return trimmed.Length <= 8 ? trimmed : DefaultFloorLabels[idx];
        }
    }
}
