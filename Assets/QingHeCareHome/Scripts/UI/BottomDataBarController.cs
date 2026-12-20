using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Controller for BottomDataBar.uxml V3.0/V4.0:
    /// - HERO Floating Chronology Timeline Scrubber Island (Day 1 06:00 -> Day 3 24:00, Painter2D
    ///   Dawn->Noon->Dusk->BlueHour->2700K Night gradient ribbon, Event Anchor Pins, Hover Preview,
    ///   smooth drag scrubbing, and Play/Pause/Speed transport).
    /// - Collapsible Floating Swiss x Washi Academic Telemetry Paper-Card Drawer (4 academic three-line
    ///   KPIs, 480-min 4-bucket conservation with < 1e-9 verification, Baseline vs Active Arm curve,
    ///   1F-4F occupancy pills, and clickable live event stream).
    /// </summary>
    public sealed class BottomDataBarController
    {
        private const int MaxStoredEvents = 48;

        public event Action OnPlayPauseClicked;
        public event Action<float> OnSpeedSelected;
        public event Action OnTimelineScrubBegin;
        public event Action<int> OnTimelineScrubTick;
        public event Action<int> OnTimelineScrubEnd;
        public event Action<TimelineAnchorViewModel> OnTimelineAnchorClicked;
        public event Action<string> OnRoomFocusRequested;
        public event Action<KpiChartMetric> OnChartMetricChanged;
        public event Action<bool> OnExpandedChanged;
        public event Action<int> OnFloorSelected;

        private readonly VisualElement _host;
        private readonly VisualElement _timelineIsland;
        private readonly VisualElement _telemetryDrawer;
        private readonly Button _btnToggle;
        private readonly Button _btnDrawerClose;
        private readonly Button _btnLatestEvent;

        private readonly Button _btnPlayPause;
        private readonly PaperCraftIconElement _playPauseIcon;
        private readonly Label _clockMain;
        private readonly Label _clockShift;
        private readonly Button _btnSpeed1x;
        private readonly Button _btnSpeed3x;
        private readonly Button _btnSpeed10x;

        private readonly Label _telemetryArmNote;
        private readonly Label _kpiDeadhead;
        private readonly Label _kpiDeadheadDelta;
        private readonly Label _kpiBells;
        private readonly Label _kpiBellsDelta;
        private readonly Label _kpiComm;
        private readonly Label _kpiCommDelta;
        private readonly Label _kpiWellbeing;
        private readonly Label _kpiWellbeingDelta;

        private readonly Label _conservationErrLabel;
        private readonly Label _eventCountLabel;
        private readonly ScrollView _eventScroll;

        private readonly Button _btnMetricDeadhead;
        private readonly Button _btnMetricBells;
        private readonly Button _btnMetricComm;
        private readonly Button _btnMetricLonely;

        private readonly Button[] _floorSumButtons;
        private readonly Label[] _floorSumLabels;

        private readonly TimelineScrubberElement _timelineScrubber;
        private readonly ConservationStackedBarElement _fullBar;
        private readonly KpiComparisonChartElement _comparisonChart;

        private readonly List<EventStreamEntry> _events = new List<EventStreamEntry>(MaxStoredEvents);
        private string _latestEventRoomId;
        private bool _isExpanded;
        private bool _telemetryDirty = true;
        private bool _eventStreamDirty;
        private HudFrameSnapshot _lastSnapshot;
        private KpiChartMetric _activeMetric = KpiChartMetric.Deadheading;

        // Dirty caches for transport clock (0-GC when unchanged)
        private int _lastDay = -1;
        private string _lastClockStr;
        private string _lastShift;
        private string _lastPeriodZh;
        private HudLightingPreset _lastLightingPreset = (HudLightingPreset)(-1);
        private bool _lastIsPlaying;
        private bool _hasPlayingCache;
        private float _lastSpeed = -1f;
        private int _lastEventCountDisplayed = -1;
        private string _lastLatestEventId;

        public VisualElement PanelElement => _timelineIsland;
        public VisualElement TelemetryDrawerElement => _telemetryDrawer;
        public bool IsExpanded => _isExpanded;
        public bool IsScrubbing => _timelineScrubber != null && _timelineScrubber.IsScrubbing;
        public KpiChartMetric ActiveMetric => _activeMetric;

        public BottomDataBarController(VisualElement root)
        {
            _host = root.Q<VisualElement>("bottom-bar-host");
            _timelineIsland = root.Q<VisualElement>("bottom-panel");
            _telemetryDrawer = root.Q<VisualElement>("bottom-expanded-deck");
            if (_timelineIsland != null) _timelineIsland.usageHints = UsageHints.GroupTransform;
            if (_telemetryDrawer != null) _telemetryDrawer.usageHints = UsageHints.GroupTransform;
            _btnToggle = root.Q<Button>("btn-bottom-toggle");
            _btnDrawerClose = root.Q<Button>("btn-telemetry-close");
            _btnLatestEvent = root.Q<Button>("btn-latest-event");

            _btnPlayPause = root.Q<Button>("btn-play-pause");
            VisualElement playHost = root.Q<VisualElement>("icon-play-pause-host");
            if (playHost != null)
            {
                playHost.Clear();
                _playPauseIcon = new PaperCraftIconElement(PaperCraftIconKind.Play, 13f, SwissPaperPalette.AccentSage, 1.6f);
                playHost.Add(_playPauseIcon);
            }

            _clockMain = root.Q<Label>("lbl-clock-main");
            _clockShift = root.Q<Label>("lbl-clock-shift");
            _btnSpeed1x = root.Q<Button>("btn-speed-1x");
            _btnSpeed3x = root.Q<Button>("btn-speed-3x");
            _btnSpeed10x = root.Q<Button>("btn-speed-10x");

            _telemetryArmNote = root.Q<Label>("lbl-telemetry-arm-note");
            _kpiDeadhead = root.Q<Label>("lbl-kpi-deadhead");
            _kpiDeadheadDelta = root.Q<Label>("lbl-kpi-deadhead-delta");
            _kpiBells = root.Q<Label>("lbl-kpi-bells");
            _kpiBellsDelta = root.Q<Label>("lbl-kpi-bells-delta");
            _kpiComm = root.Q<Label>("lbl-kpi-comm");
            _kpiCommDelta = root.Q<Label>("lbl-kpi-comm-delta");
            _kpiWellbeing = root.Q<Label>("lbl-kpi-wellbeing");
            _kpiWellbeingDelta = root.Q<Label>("lbl-kpi-wellbeing-delta");

            _conservationErrLabel = root.Q<Label>("lbl-conservation-error");
            _eventCountLabel = root.Q<Label>("lbl-event-count");
            _eventScroll = root.Q<ScrollView>("event-stream-scroll");

            if (_eventScroll != null)
            {
                _eventScroll.mode = ScrollViewMode.Vertical;
                _eventScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                _eventScroll.verticalScrollerVisibility = ScrollerVisibility.Auto;
            }

            _btnMetricDeadhead = root.Q<Button>("btn-metric-deadhead");
            _btnMetricBells = root.Q<Button>("btn-metric-bells");
            _btnMetricComm = root.Q<Button>("btn-metric-comm");
            _btnMetricLonely = root.Q<Button>("btn-metric-lonely");

            _floorSumButtons = new[]
            {
                root.Q<Button>("btn-sum-floor-0"),
                root.Q<Button>("btn-sum-floor-1"),
                root.Q<Button>("btn-sum-floor-2"),
                root.Q<Button>("btn-sum-floor-3")
            };

            _floorSumLabels = new[]
            {
                root.Q<Label>("lbl-sum-floor-0"),
                root.Q<Label>("lbl-sum-floor-1"),
                root.Q<Label>("lbl-sum-floor-2"),
                root.Q<Label>("lbl-sum-floor-3")
            };

            _timelineScrubber = new TimelineScrubberElement();
            VisualElement scrubHost = root.Q<VisualElement>("timeline-scrubber-host");
            if (scrubHost != null)
            {
                scrubHost.Clear();
                scrubHost.Add(_timelineScrubber);
            }

            _fullBar = new ConservationStackedBarElement(false);
            VisualElement fullHost = root.Q<VisualElement>("full-conservation-host");
            if (fullHost != null)
            {
                fullHost.Clear();
                fullHost.Add(_fullBar);
            }

            _comparisonChart = new KpiComparisonChartElement();
            VisualElement chartHost = root.Q<VisualElement>("kpi-chart-host");
            if (chartHost != null)
            {
                chartHost.Clear();
                chartHost.Add(_comparisonChart);
            }

            WireEvents();
            SetExpanded(false);
        }

        public void RenderFrame(HudFrameSnapshot frame)
        {
            if (frame == null)
            {
                return;
            }

            _lastSnapshot = frame;
            UpdateTransportAndClock(frame);
            AppendEvents(frame.RecentEvents);

            if (_isExpanded)
            {
                _telemetryDirty = false;
                UpdateKpis(frame);
                UpdateConservation(frame.Conservation);
                UpdateFloorSummaries(
                    frame.FloorSummaries,
                    frame.ActiveFloorViewMode == HudFloorViewMode.FullBuilding ? -1 : frame.SelectedFloorIndex,
                    frame.AvailableFloorCount);
                if (_eventStreamDirty)
                {
                    _eventStreamDirty = false;
                    RebuildEventStreamDom();
                }
            }
            else
            {
                _telemetryDirty = true;
            }
        }

        public void SetTimelineRangeAndAnchors(int minTick, int maxTick, IReadOnlyList<TimelineAnchorViewModel> anchors)
        {
            _timelineScrubber?.SetRange(minTick, maxTick);
            _timelineScrubber?.SetAnchors(anchors);
        }

        public void SetLightingPeriodLabel(HudLightingPreset preset, string periodLabelZh)
        {
            if (!string.IsNullOrEmpty(periodLabelZh) && _clockShift != null)
            {
                string current = _clockShift.text ?? "白班";
                int sep = current.IndexOf('·');
                string shiftPrefix = sep > 0 ? current.Substring(0, sep).Trim() : "白班";
                string suffix = preset == HudLightingPreset.Auto ? periodLabelZh : $"{periodLabelZh}·预览";
                _clockShift.text = $"{shiftPrefix} · {suffix}";
            }
        }

        public void SetDrawerOpenOffset(bool drawerOpen)
        {
            _host?.EnableInClassList("qh-bottom-bar-host--with-drawer", drawerOpen);
        }

        public void SetExpanded(bool expanded)
        {
            _isExpanded = expanded;
            _telemetryDrawer?.EnableInClassList("qh-telemetry-drawer--collapsed", !expanded);
            if (_btnToggle != null)
            {
                _btnToggle.text = expanded ? "数据 ▼" : "数据 ▲";
            }

            if (expanded && _lastSnapshot != null && (_telemetryDirty || _eventStreamDirty))
            {
                _telemetryDirty = false;
                UpdateKpis(_lastSnapshot);
                UpdateConservation(_lastSnapshot.Conservation);
                UpdateFloorSummaries(
                    _lastSnapshot.FloorSummaries,
                    _lastSnapshot.ActiveFloorViewMode == HudFloorViewMode.FullBuilding ? -1 : _lastSnapshot.SelectedFloorIndex,
                    _lastSnapshot.AvailableFloorCount);
                if (_eventStreamDirty)
                {
                    _eventStreamDirty = false;
                    RebuildEventStreamDom();
                }
            }

            OnExpandedChanged?.Invoke(expanded);
        }

        public void UpdateConservation(ConservationSnapshot conservation)
        {
            _fullBar?.SetData(conservation);

            if (_conservationErrLabel != null)
            {
                double absErr = Math.Abs(conservation.ConservationErrorMin);
                bool ok = absErr < 1e-9;
                _conservationErrLabel.text = ok
                    ? "✓ ε < 1e-9"
                    : $"误差 {absErr:E1}m";
                _conservationErrLabel.EnableInClassList("qh-conservation-badge--warn", !ok);
            }
        }

        public void UpdateFloorSummaries(
            IReadOnlyList<FloorSummaryEntry> summaries,
            int activeFloorIndex,
            int availableFloorCount)
        {
            int visibleCount = Math.Max(1, Math.Min(4, availableFloorCount));
            for (int f = 0; f < _floorSumButtons.Length; f++)
            {
                Button pill = _floorSumButtons[f];
                if (pill == null) continue;

                pill.style.display = f < visibleCount ? DisplayStyle.Flex : DisplayStyle.None;
                pill.EnableInClassList("qh-floor-sum-pill--active", activeFloorIndex == f);

                FloorSummaryEntry entry = default;
                bool found = false;
                if (summaries != null)
                {
                    for (int s = 0; s < summaries.Count; s++)
                    {
                        if (summaries[s].FloorIndex == f)
                        {
                            entry = summaries[s];
                            found = true;
                            break;
                        }
                    }
                }

                pill.EnableInClassList("qh-floor-sum-pill--alert", found && entry.HasAlert);
                if (_floorSumLabels[f] != null)
                {
                    if (found)
                    {
                        _floorSumLabels[f].text = entry.StaffCount > 0
                            ? $"{entry.ResidentCount}+{entry.StaffCount}"
                            : $"{entry.ResidentCount}人";
                    }
                    else
                    {
                        _floorSumLabels[f].text = "—";
                    }
                }
            }
        }

        public void UpdateComparisonSeries(
            IReadOnlyList<KpiSeriesPoint> series,
            string activeArmLabel,
            string unitSuffix)
        {
            _comparisonChart?.SetSeries(series, activeArmLabel, unitSuffix);
        }

        public void AppendEvents(IReadOnlyList<EventStreamEntry> incoming)
        {
            if (incoming == null || incoming.Count == 0)
            {
                return;
            }

            bool changed = false;
            for (int i = 0; i < incoming.Count; i++)
            {
                EventStreamEntry entry = incoming[i];
                if (AlreadyTracked(entry.EventId))
                {
                    continue;
                }

                _events.Add(entry);
                if (_events.Count > MaxStoredEvents)
                {
                    _events.RemoveAt(0);
                }
                changed = true;
            }

            if (changed)
            {
                UpdateLatestEventSummary();
                if (_isExpanded)
                {
                    _eventStreamDirty = false;
                    RebuildEventStreamDom();
                }
                else
                {
                    _eventStreamDirty = true;
                }
            }
        }

        public void ClearEvents()
        {
            _events.Clear();
            _latestEventRoomId = null;
            UpdateLatestEventSummary();
            if (_isExpanded)
            {
                _eventStreamDirty = false;
                RebuildEventStreamDom();
            }
            else
            {
                _eventStreamDirty = true;
            }
        }

        private void UpdateTransportAndClock(HudFrameSnapshot frame)
        {
            _timelineScrubber?.SetRange(frame.MinTick, frame.MaxTick);
            _timelineScrubber?.SetCurrentTick(frame.Tick);

            string clock = string.IsNullOrEmpty(frame.ClockStr) ? "08:00" : frame.ClockStr;
            if (_clockMain != null && (_lastDay != frame.Day || !string.Equals(_lastClockStr, clock, StringComparison.Ordinal)))
            {
                _lastDay = frame.Day;
                _lastClockStr = clock;
                _clockMain.text = $"Day {frame.Day:D2} · {clock}";
            }

            if (_clockShift != null)
            {
                string periodZh = !string.IsNullOrEmpty(frame.PeriodLabelZh)
                    ? frame.PeriodLabelZh
                    : InferPeriodZh(frame.MinuteOfDay);
                if (!string.Equals(_lastShift, frame.Shift, StringComparison.Ordinal)
                    || !string.Equals(_lastPeriodZh, periodZh, StringComparison.Ordinal)
                    || _lastLightingPreset != frame.ActiveLightingPreset)
                {
                    _lastShift = frame.Shift;
                    _lastPeriodZh = periodZh;
                    _lastLightingPreset = frame.ActiveLightingPreset;
                    string shiftZh = TranslateShift(frame.Shift);
                    string tag = frame.ActiveLightingPreset != HudLightingPreset.Auto
                        ? $"{periodZh}·预览"
                        : periodZh;
                    _clockShift.text = $"{shiftZh} · {tag}";
                }
            }

            if (!_hasPlayingCache || _lastIsPlaying != frame.IsPlaying)
            {
                _hasPlayingCache = true;
                _lastIsPlaying = frame.IsPlaying;
                if (_playPauseIcon != null)
                {
                    _playPauseIcon.Kind = frame.IsPlaying ? PaperCraftIconKind.Pause : PaperCraftIconKind.Play;
                }
            }

            if (Mathf.Abs(_lastSpeed - frame.Speed) > 0.01f)
            {
                _lastSpeed = frame.Speed;
                _btnSpeed1x?.EnableInClassList("qh-segment-btn--active", Mathf.Abs(frame.Speed - 1f) < 0.25f);
                _btnSpeed3x?.EnableInClassList("qh-segment-btn--active", Mathf.Abs(frame.Speed - 3f) < 0.5f);
                _btnSpeed10x?.EnableInClassList("qh-segment-btn--active", frame.Speed >= 8f);
            }
        }

        private void UpdateKpis(HudFrameSnapshot frame)
        {
            bool isBaseline = frame.ArmId == "Baseline";
            bool isRegime2 = frame.RegimeId == "regime_2_stratified";
            KpiSnapshot kpis = frame.Kpis;

            if (_telemetryArmNote != null)
            {
                string armZh = isBaseline ? "Baseline 对照组"
                    : (frame.ArmId == "DirectionA_Full" ? "方向 A 完整优化"
                    : (frame.ArmId == "Ablation_NoCueCard" ? "消融：无记忆卡" : (frame.ArmId ?? "当前组")));
                _telemetryArmNote.text = $"{armZh} · 480 min 时间守恒验证";
            }

            if (_kpiDeadhead != null) _kpiDeadhead.text = $"{kpis.DeadheadingDistanceMPerShift:F0}";
            ApplyDelta(_kpiDeadheadDelta, kpis.DeltasVsBaseline.DeadheadingPct, true, true, isBaseline);

            if (_kpiBells != null) _kpiBells.text = $"{kpis.RandomCallBellsToday}";
            ApplyDelta(_kpiBellsDelta, kpis.DeltasVsBaseline.CallBellsPct, true, true, isBaseline);

            if (_kpiComm != null) _kpiComm.text = $"{kpis.EffectiveCommMinPerResidentDay:F1}";
            ApplyDelta(_kpiCommDelta, kpis.DeltasVsBaseline.EffectiveCommPct, false, true, isBaseline);

            if (_kpiWellbeing != null)
            {
                float burnout = isRegime2 ? kpis.SilenceBurnoutIndex : kpis.CaregiverBurnoutIndex;
                _kpiWellbeing.text = $"{kpis.MeanLoneliness:F2} / {burnout:F2}";
            }
            ApplyDelta(_kpiWellbeingDelta, kpis.DeltasVsBaseline.LonelinessDelta, true, false, isBaseline);
        }

        private void WireEvents()
        {
            if (_btnPlayPause != null) _btnPlayPause.clicked += () => OnPlayPauseClicked?.Invoke();
            if (_btnSpeed1x != null) _btnSpeed1x.clicked += () => OnSpeedSelected?.Invoke(1f);
            if (_btnSpeed3x != null) _btnSpeed3x.clicked += () => OnSpeedSelected?.Invoke(3f);
            if (_btnSpeed10x != null) _btnSpeed10x.clicked += () => OnSpeedSelected?.Invoke(10f);

            if (_timelineScrubber != null)
            {
                _timelineScrubber.OnScrubBegin += () => OnTimelineScrubBegin?.Invoke();
                _timelineScrubber.OnScrubTickRequested += tick => OnTimelineScrubTick?.Invoke(tick);
                _timelineScrubber.OnScrubEnd += tick => OnTimelineScrubEnd?.Invoke(tick);
                _timelineScrubber.OnAnchorClicked += anchor => OnTimelineAnchorClicked?.Invoke(anchor);
            }

            if (_btnToggle != null) _btnToggle.clicked += () => SetExpanded(!_isExpanded);
            if (_btnDrawerClose != null) _btnDrawerClose.clicked += () => SetExpanded(false);

            if (_btnLatestEvent != null)
            {
                _btnLatestEvent.clicked += () =>
                {
                    if (!string.IsNullOrEmpty(_latestEventRoomId))
                    {
                        OnRoomFocusRequested?.Invoke(_latestEventRoomId);
                    }
                    else
                    {
                        SetExpanded(!_isExpanded);
                    }
                };
            }

            if (_btnMetricDeadhead != null) _btnMetricDeadhead.clicked += () => SelectMetric(KpiChartMetric.Deadheading);
            if (_btnMetricBells != null) _btnMetricBells.clicked += () => SelectMetric(KpiChartMetric.CallBells);
            if (_btnMetricComm != null) _btnMetricComm.clicked += () => SelectMetric(KpiChartMetric.EffectiveComm);
            if (_btnMetricLonely != null) _btnMetricLonely.clicked += () => SelectMetric(KpiChartMetric.Loneliness);

            for (int f = 0; f < _floorSumButtons.Length; f++)
            {
                int captured = f;
                if (_floorSumButtons[f] != null)
                {
                    _floorSumButtons[f].clicked += () => OnFloorSelected?.Invoke(captured);
                }
            }
        }

        private void SelectMetric(KpiChartMetric metric)
        {
            _activeMetric = metric;
            _btnMetricDeadhead?.EnableInClassList("qh-segment-btn--active", metric == KpiChartMetric.Deadheading);
            _btnMetricBells?.EnableInClassList("qh-segment-btn--active", metric == KpiChartMetric.CallBells);
            _btnMetricComm?.EnableInClassList("qh-segment-btn--active", metric == KpiChartMetric.EffectiveComm);
            _btnMetricLonely?.EnableInClassList("qh-segment-btn--active", metric == KpiChartMetric.Loneliness);
            OnChartMetricChanged?.Invoke(metric);
        }

        private bool AlreadyTracked(string eventId)
        {
            if (string.IsNullOrEmpty(eventId)) return false;
            for (int i = _events.Count - 1; i >= 0; i--)
            {
                if (_events[i].EventId == eventId) return true;
            }
            return false;
        }

        private void UpdateLatestEventSummary()
        {
            if (_eventCountLabel != null && _lastEventCountDisplayed != _events.Count)
            {
                _lastEventCountDisplayed = _events.Count;
                _eventCountLabel.text = $"{_events.Count} 条";
            }

            if (_events.Count > 0)
            {
                EventStreamEntry latest = _events[_events.Count - 1];
                _latestEventRoomId = latest.RoomId;
                string latestKey = latest.EventId ?? latest.Summary ?? string.Empty;
                if (_btnLatestEvent != null && !string.Equals(_lastLatestEventId, latestKey, StringComparison.Ordinal))
                {
                    _lastLatestEventId = latestKey;
                    string shortRoom = FormatShortRoomCode(latest.RoomId);
                    string rawSummary = latest.Summary ?? string.Empty;
                    string compact = rawSummary.Length > 10 ? rawSummary.Substring(0, 9) + "…" : rawSummary;
                    _btnLatestEvent.text = $"{shortRoom} · {compact}";
                }
            }
            else if (_btnLatestEvent != null && _lastLatestEventId != null)
            {
                _lastLatestEventId = null;
                _btnLatestEvent.text = "实时事件流";
            }
        }

        private void RebuildEventStreamDom()
        {
            if (_eventScroll == null) return;

            _eventScroll.Clear();
            for (int i = _events.Count - 1; i >= 0; i--)
            {
                EventStreamEntry ev = _events[i];
                string roomId = ev.RoomId;

                Button row = new Button(() =>
                {
                    if (!string.IsNullOrEmpty(roomId))
                    {
                        OnRoomFocusRequested?.Invoke(roomId);
                    }
                });
                row.AddToClassList("qh-event-row");

                VisualElement dot = new VisualElement();
                dot.AddToClassList("qh-event-dot");
                dot.pickingMode = PickingMode.Ignore;
                dot.EnableInClassList("qh-event-dot--warm", ev.Severity == "warm");
                dot.EnableInClassList("qh-event-dot--alert", ev.Severity == "warn" || ev.Severity == "alert");

                Label timeLbl = new Label(ExtractClock(ev.Timestamp));
                timeLbl.AddToClassList("qh-event-time");
                timeLbl.pickingMode = PickingMode.Ignore;

                Label roomLbl = new Label(FormatShortRoomCode(ev.RoomId));
                roomLbl.AddToClassList("qh-event-room");
                roomLbl.pickingMode = PickingMode.Ignore;

                Label summaryLbl = new Label(ev.Summary ?? ev.Type);
                summaryLbl.AddToClassList("qh-event-summary");
                summaryLbl.pickingMode = PickingMode.Ignore;

                row.Add(dot);
                row.Add(timeLbl);
                row.Add(roomLbl);
                row.Add(summaryLbl);
                _eventScroll.Add(row);
            }
        }

        private static void ApplyDelta(Label label, float delta, bool lowerIsBetter, bool isPercent, bool isBaseline)
        {
            if (label == null) return;

            if (isBaseline || Mathf.Abs(delta) < 0.005f)
            {
                label.text = "—";
                label.EnableInClassList("qh-delta--good", false);
                label.EnableInClassList("qh-delta--warn", false);
                label.EnableInClassList("qh-delta--neutral", true);
                return;
            }

            bool improved = lowerIsBetter ? delta < 0f : delta > 0f;
            string arrow = delta > 0f ? "↑" : "↓";
            string mag = isPercent ? $"{Mathf.Abs(delta):F1}%" : $"{Mathf.Abs(delta):F2}";
            label.text = arrow + mag;
            label.EnableInClassList("qh-delta--good", improved);
            label.EnableInClassList("qh-delta--warn", !improved);
            label.EnableInClassList("qh-delta--neutral", false);
        }

        private static string TranslateShift(string shift)
        {
            switch (shift)
            {
                case "Evening": return "中班";
                case "Night": return "夜班";
                default: return "白班";
            }
        }

        private static string InferPeriodZh(int minuteOfDay)
        {
            float hour = (minuteOfDay % 1440) / 60f;
            if (hour >= 5.5f && hour < 9.5f) return "晨光";
            if (hour >= 9.5f && hour < 16.0f) return "晴昼";
            if (hour >= 16.0f && hour < 18.75f) return "暖昏";
            if (hour >= 18.75f && hour < 20.5f) return "蓝调";
            return "暖夜";
        }

        private static string FormatShortRoomCode(string roomId)
        {
            if (string.IsNullOrEmpty(roomId)) return "—";

            string floorPrefix = string.Empty;
            string core = roomId;
            if (core.Length > 3 && core[0] == 'F' && char.IsDigit(core[1]) && core[2] == '_')
            {
                floorPrefix = $"{core[1]}F ";
                core = core.Substring(3);
            }

            string lower = core.ToLowerInvariant();
            if (lower.Contains("corridor_east")) return floorPrefix + "东翼走廊";
            if (lower.Contains("corridor_west")) return floorPrefix + "西翼走廊";
            if (lower.Contains("corridor_south")) return floorPrefix + "南翼走廊";
            if (lower.Contains("corridor_north")) return floorPrefix + "北翼走廊";
            if (lower.Contains("corridor") || lower.Contains("hallway")) return floorPrefix + "主走廊";
            if (lower.Contains("stair")) return floorPrefix + "楼梯间";
            if (lower.Contains("kitchen")) return floorPrefix + "厨房";
            if (lower.Contains("rehab") || lower.Contains("therapy") || lower.Contains("wellness")) return floorPrefix + "康复厅";
            if (lower.Contains("nurse")) return floorPrefix + "护士站";
            if (lower.Contains("dining")) return floorPrefix + "餐厅";
            if (lower.Contains("courtyard") || lower.Contains("garden")) return "庭院";
            if (lower.Contains("living") || lower.Contains("atrium") || lower.Contains("lounge"))
            {
                return floorPrefix == "4F " ? "4F 花房" : floorPrefix + "客厅";
            }
            if (lower.Contains("conservatory") || lower.Contains("solarium")) return floorPrefix + "花房";
            if (lower.Contains("activity")) return floorPrefix == "2F " ? "2F 康复厅" : (floorPrefix == "3F " ? "3F 活动厅" : floorPrefix + "活动厅");
            if (lower.Contains("elevator")) return floorPrefix + "电梯厅";
            return floorPrefix + core;
        }

        private static string ExtractClock(string timestamp)
        {
            if (string.IsNullOrEmpty(timestamp)) return "--:--";
            int spaceIdx = timestamp.LastIndexOf(' ');
            return spaceIdx >= 0 && spaceIdx + 1 < timestamp.Length
                ? timestamp.Substring(spaceIdx + 1)
                : timestamp;
        }
    }
}
