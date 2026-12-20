using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// HERO V3.0 INTERACTION — Tactile Painterly Chronology Timeline Scrubber (Day 1 06:00 -> Day 3 24:00).
    /// Renders a continuous Dawn -> Bright Noon -> Golden Dusk -> Blue Hour -> 2700K Night Lantern
    /// sky-ribbon gradient via UI Toolkit Painter2D, narrative/thesis event anchor pins with miniature
    /// Washi hover preview cards, click-to-jump+focus, and jitter-free forward/backward pointer scrubbing.
    /// </summary>
    public sealed class TimelineScrubberElement : VisualElement
    {
        private const int DefaultMinTick = 360;   // Day 1 06:00
        private const int DefaultMaxTick = 4320;  // Day 3 24:00
        private const float ScrubThrottleSec = 0.032f;
        private const float PinHitRadiusPx = 10.5f;
        private const float TrackPadX = 12f;

        public event Action OnScrubBegin;
        public event Action<int> OnScrubTickRequested;
        public event Action<int> OnScrubEnd;
        public event Action<TimelineAnchorViewModel> OnAnchorClicked;

        private readonly VisualElement _trackSurface;
        private readonly VisualElement _previewCard;
        private readonly Label _previewTag;
        private readonly Label _previewTime;
        private readonly Label _previewTitle;
        private readonly Label _previewSummary;
        private readonly Label _previewActionHint;
        private readonly VisualElement _scrubTooltip;
        private readonly Label _scrubTooltipLabel;

        private readonly List<TimelineAnchorViewModel> _anchors = new List<TimelineAnchorViewModel>(24);
        private readonly List<int> _visibleAnchorIndices = new List<int>(24);
        private readonly List<int> _sortedScratch = new List<int>(24);
        private readonly List<float> _placedXScratch = new List<float>(24);
        private readonly Comparison<int> _prioritySortComparer;
        private readonly Comparison<int> _tickSortComparer;
        private const float MinPinSpacingPx = 15.0f;

        private bool _visibleAnchorsDirty = true;
        private float _lastAnchorLayoutWidth = -1f;

        private int _minTick = DefaultMinTick;
        private int _maxTick = DefaultMaxTick;
        private int _currentTick = DefaultMinTick;
        private int _scrubTick = DefaultMinTick;
        private bool _isDragging;
        private int _pointerId = -1;
        private int _hoveredAnchorIndex = -1;
        private float _lastEmitTime;
        private int _lastEmittedTick = -1;

        public bool IsScrubbing => _isDragging;
        public int CurrentTick => _isDragging ? _scrubTick : _currentTick;
        public int MinTick => _minTick;
        public int MaxTick => _maxTick;

        public TimelineScrubberElement()
        {
            _prioritySortComparer = CompareAnchorsByPriority;
            _tickSortComparer = CompareAnchorsByTick;

            style.position = Position.Relative;
            style.flexDirection = FlexDirection.Column;
            style.flexGrow = 1f;
            style.height = 42f;
            style.overflow = Overflow.Visible;
            pickingMode = PickingMode.Position;

            _trackSurface = new VisualElement();
            _trackSurface.style.flexGrow = 1f;
            _trackSurface.style.height = 42f;
            _trackSurface.pickingMode = PickingMode.Position;
            _trackSurface.generateVisualContent += OnGenerateTimeline;
            Add(_trackSurface);

            // Live drag time badge above playhead knob
            _scrubTooltip = new VisualElement();
            _scrubTooltip.AddToClassList("qh-timeline-scrub-badge");
            _scrubTooltip.pickingMode = PickingMode.Ignore;
            _scrubTooltip.style.display = DisplayStyle.None;
            _scrubTooltipLabel = new Label("Day 01 · 08:00");
            _scrubTooltipLabel.AddToClassList("qh-timeline-scrub-badge-text");
            _scrubTooltipLabel.pickingMode = PickingMode.Ignore;
            _scrubTooltip.Add(_scrubTooltipLabel);
            Add(_scrubTooltip);

            // Exquisite Washi Event Anchor Hover Preview Card
            _previewCard = new VisualElement();
            _previewCard.AddToClassList("qh-timeline-preview-card");
            _previewCard.pickingMode = PickingMode.Ignore;
            _previewCard.style.display = DisplayStyle.None;

            VisualElement topRow = new VisualElement();
            topRow.style.flexDirection = FlexDirection.Row;
            topRow.style.justifyContent = Justify.SpaceBetween;
            topRow.style.alignItems = Align.Center;
            topRow.style.marginBottom = 3f;

            _previewTag = new Label("温暖深聊");
            _previewTag.AddToClassList("qh-timeline-preview-tag");

            _previewTime = new Label("Day 01 · 10:20 · R105");
            _previewTime.AddToClassList("qh-timeline-preview-time");

            topRow.Add(_previewTag);
            topRow.Add(_previewTime);

            _previewTitle = new Label("床头记忆卡安抚共振");
            _previewTitle.AddToClassList("qh-timeline-preview-title");

            _previewSummary = new Label("护理员借助床头提示卡放慢节奏，成功化解照护阻力。");
            _previewSummary.AddToClassList("qh-timeline-preview-summary");

            _previewActionHint = new Label("点击跳转此时刻并聚焦房间");
            _previewActionHint.AddToClassList("qh-timeline-preview-hint");

            _previewCard.Add(topRow);
            _previewCard.Add(_previewTitle);
            _previewCard.Add(_previewSummary);
            _previewCard.Add(_previewActionHint);
            Add(_previewCard);

            _trackSurface.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _trackSurface.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _trackSurface.RegisterCallback<PointerUpEvent>(OnPointerUp);
            _trackSurface.RegisterCallback<PointerLeaveEvent>(OnPointerLeave);
            _trackSurface.RegisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
        }

        public void SetRange(int minTick, int maxTick)
        {
            int cleanMin = Math.Max(0, minTick);
            int cleanMax = Math.Max(cleanMin + 60, maxTick);
            if (_minTick != cleanMin || _maxTick != cleanMax)
            {
                _minTick = cleanMin;
                _maxTick = cleanMax;
                _currentTick = Mathf.Clamp(_currentTick, _minTick, _maxTick);
                _visibleAnchorsDirty = true;
                _trackSurface.MarkDirtyRepaint();
            }
        }

        public void SetCurrentTick(int tick)
        {
            int clamped = Mathf.Clamp(tick, _minTick, _maxTick);
            if (!_isDragging && _currentTick != clamped)
            {
                _currentTick = clamped;
                _trackSurface.MarkDirtyRepaint();
            }
        }

        public void SetAnchors(IReadOnlyList<TimelineAnchorViewModel> anchors)
        {
            _anchors.Clear();
            if (anchors != null)
            {
                for (int i = 0; i < anchors.Count; i++)
                {
                    _anchors.Add(anchors[i]);
                }
            }

            if (_hoveredAnchorIndex >= _anchors.Count)
            {
                _hoveredAnchorIndex = -1;
                HidePreviewCard();
            }

            _visibleAnchorsDirty = true;
            _trackSurface.MarkDirtyRepaint();
        }

        /// <summary>
        /// Evaluates the painterly Dawn -> Bright Noon -> Golden Dusk -> Blue Hour -> 2700K Night Lantern
        /// color at any minute of the 24-hour cycle (0..1440), synced 1:1 with QingHe V3 Art Bible A.2 stops:
        /// 00:00 #161E36 -> 05:00 #1E2847 -> 06:15 #F6DEC8 -> 08:00 #FFE7BA -> 12:30 #F3EEE4 ->
        /// 17:45 #FFB66E -> 19:45 #536096 -> 21:30 #223052 -> 24:00 #161E36.
        /// </summary>
        public static Color EvaluateTimeOfDayRibbonColor(float minuteOfDay)
        {
            float m = Mathf.Repeat(minuteOfDay, 1440f);
            if (m < 300f) return Color.Lerp(SwissPaperPalette.SkyMidnight, SwissPaperPalette.SkyPreDawn, m / 300f);
            if (m < 375f) return Color.Lerp(SwissPaperPalette.SkyPreDawn, SwissPaperPalette.SkyDawn, (m - 300f) / 75f);
            if (m < 480f) return Color.Lerp(SwissPaperPalette.SkyDawn, SwissPaperPalette.SkyMorning, (m - 375f) / 105f);
            if (m < 750f) return Color.Lerp(SwissPaperPalette.SkyMorning, SwissPaperPalette.SkyNoon, (m - 480f) / 270f);
            if (m < 1065f) return Color.Lerp(SwissPaperPalette.SkyNoon, SwissPaperPalette.SkyGoldenDusk, (m - 750f) / 315f);
            if (m < 1185f) return Color.Lerp(SwissPaperPalette.SkyGoldenDusk, SwissPaperPalette.SkyBlueHour, (m - 1065f) / 120f);
            if (m < 1290f) return Color.Lerp(SwissPaperPalette.SkyBlueHour, SwissPaperPalette.SkyNightLantern, (m - 1185f) / 105f);
            return Color.Lerp(SwissPaperPalette.SkyNightLantern, SwissPaperPalette.SkyMidnight, (m - 1290f) / 150f);
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0)
            {
                return;
            }

            Vector2 local = evt.localPosition;
            int hitPin = FindAnchorAt(local);
            if (hitPin >= 0)
            {
                TimelineAnchorViewModel anchor = _anchors[hitPin];
                _currentTick = Mathf.Clamp(anchor.Tick, _minTick, _maxTick);
                _scrubTick = _currentTick;
                _hoveredAnchorIndex = hitPin;
                _trackSurface.MarkDirtyRepaint();
                OnAnchorClicked?.Invoke(anchor);
                evt.StopPropagation();
                return;
            }

            _isDragging = true;
            _pointerId = evt.pointerId;
            _trackSurface.CapturePointer(_pointerId);
            HidePreviewCard();

            _scrubTick = LocalXToTick(local.x);
            _lastEmittedTick = _scrubTick;
            _lastEmitTime = Time.realtimeSinceStartup;
            UpdateScrubTooltip(local.x, _scrubTick);
            _trackSurface.MarkDirtyRepaint();

            OnScrubBegin?.Invoke();
            OnScrubTickRequested?.Invoke(_scrubTick);
            evt.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            Vector2 local = evt.localPosition;
            if (_isDragging && evt.pointerId == _pointerId)
            {
                int tick = LocalXToTick(local.x);
                _scrubTick = tick;
                UpdateScrubTooltip(local.x, tick);
                _trackSurface.MarkDirtyRepaint();

                float now = Time.realtimeSinceStartup;
                if (tick != _lastEmittedTick && (now - _lastEmitTime >= ScrubThrottleSec || Mathf.Abs(tick - _lastEmittedTick) >= 15))
                {
                    _lastEmittedTick = tick;
                    _lastEmitTime = now;
                    OnScrubTickRequested?.Invoke(tick);
                }

                evt.StopPropagation();
                return;
            }

            int hitPin = FindAnchorAt(local);
            if (hitPin != _hoveredAnchorIndex)
            {
                _hoveredAnchorIndex = hitPin;
                _trackSurface.MarkDirtyRepaint();
                if (hitPin >= 0)
                {
                    ShowPreviewCard(_anchors[hitPin], TickToLocalX(_anchors[hitPin].Tick));
                }
                else
                {
                    HidePreviewCard();
                }
            }
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (!_isDragging || evt.pointerId != _pointerId)
            {
                return;
            }

            FinishDrag(evt.localPosition.x);
            evt.StopPropagation();
        }

        private void OnPointerCaptureOut(PointerCaptureOutEvent evt)
        {
            if (_isDragging)
            {
                FinishDrag(TickToLocalX(_scrubTick));
            }
        }

        private void OnPointerLeave(PointerLeaveEvent evt)
        {
            if (!_isDragging && _hoveredAnchorIndex >= 0)
            {
                _hoveredAnchorIndex = -1;
                HidePreviewCard();
                _trackSurface.MarkDirtyRepaint();
            }
        }

        private void FinishDrag(float localX)
        {
            int finalTick = LocalXToTick(localX);
            _isDragging = false;
            if (_pointerId >= 0 && _trackSurface.HasPointerCapture(_pointerId))
            {
                _trackSurface.ReleasePointer(_pointerId);
            }

            _pointerId = -1;
            _currentTick = finalTick;
            _scrubTick = finalTick;
            _scrubTooltip.style.display = DisplayStyle.None;
            _trackSurface.MarkDirtyRepaint();

            if (finalTick != _lastEmittedTick)
            {
                OnScrubTickRequested?.Invoke(finalTick);
            }

            OnScrubEnd?.Invoke(finalTick);
        }

        private void UpdateScrubTooltip(float localX, int tick)
        {
            int day = tick / 1440 + 1;
            int minOfDay = tick % 1440;
            string clock = $"{minOfDay / 60:D2}:{minOfDay % 60:D2}";
            string period = InferPeriodZh(minOfDay);
            _scrubTooltipLabel.text = $"Day {day:D2} · {clock} · {period}";
            _scrubTooltip.style.display = DisplayStyle.Flex;

            float width = Mathf.Max(120f, _trackSurface.contentRect.width);
            float clampedX = Mathf.Clamp(localX - 66f, 0f, Mathf.Max(0f, width - 132f));
            _scrubTooltip.style.left = clampedX;
        }

        private void ShowPreviewCard(TimelineAnchorViewModel anchor, float pinX)
        {
            Color catColor = GetCategoryColor(anchor.Category);
            _previewTag.text = GetCategoryLabelZh(anchor.Category);
            _previewTag.style.color = catColor;
            _previewTag.style.borderTopColor = new Color(catColor.r, catColor.g, catColor.b, 0.35f);
            _previewTag.style.borderBottomColor = new Color(catColor.r, catColor.g, catColor.b, 0.35f);
            _previewTag.style.borderLeftColor = new Color(catColor.r, catColor.g, catColor.b, 0.35f);
            _previewTag.style.borderRightColor = new Color(catColor.r, catColor.g, catColor.b, 0.35f);
            _previewTag.style.backgroundColor = new Color(catColor.r, catColor.g, catColor.b, 0.11f);

            string clock = string.IsNullOrEmpty(anchor.ClockStr)
                ? $"{(anchor.MinuteOfDay / 60) % 24:D2}:{anchor.MinuteOfDay % 60:D2}"
                : anchor.ClockStr;
            string roomPart = string.IsNullOrEmpty(anchor.RoomId) ? $"{anchor.FloorIndex + 1}F" : anchor.RoomId;
            _previewTime.text = $"Day {anchor.Day:D2} · {clock} · {roomPart}";
            _previewTitle.text = string.IsNullOrEmpty(anchor.TitleZh) ? GetCategoryLabelZh(anchor.Category) : anchor.TitleZh;
            _previewSummary.text = string.IsNullOrEmpty(anchor.SummaryZh) ? "点击时间锚点跳转并聚焦对应空间。" : anchor.SummaryZh;
            _previewActionHint.text = string.IsNullOrEmpty(anchor.RoomId) ? "点击跳转此时刻" : $"点击跳转并聚焦 {anchor.RoomId}";

            _previewCard.style.display = DisplayStyle.Flex;
            float trackW = Mathf.Max(260f, _trackSurface.contentRect.width);
            const float cardW = 244f;
            float left = Mathf.Clamp(pinX - cardW * 0.5f, -12f, Mathf.Max(-12f, trackW - cardW + 12f));
            _previewCard.style.left = left;
        }

        private void HidePreviewCard()
        {
            _previewCard.style.display = DisplayStyle.None;
        }

        private int FindAnchorAt(Vector2 localPos)
        {
            Rect r = _trackSurface.contentRect;
            if (r.width < 20f || _anchors.Count == 0)
            {
                return -1;
            }

            RebuildVisibleAnchorIndices();
            float pinY = 12f;
            int bestIdx = -1;
            float bestDistSq = PinHitRadiusPx * PinHitRadiusPx;

            for (int k = 0; k < _visibleAnchorIndices.Count; k++)
            {
                int i = _visibleAnchorIndices[k];
                float px = TickToLocalX(_anchors[i].Tick);
                float dx = localPos.x - px;
                float dy = localPos.y - pinY;
                float d2 = dx * dx + dy * dy;
                if (d2 <= bestDistSq)
                {
                    bestDistSq = d2;
                    bestIdx = i;
                }
            }

            return bestIdx;
        }

        /// <summary>
        /// Priority-based spatial de-cluttering so dense backend anchor feeds render as crisp,
        /// non-overlapping sculptural pins along the chronology ribbon (min 15px separation).
        /// </summary>
        private void RebuildVisibleAnchorIndices()
        {
            float currentWidth = _trackSurface.contentRect.width;
            if (!_visibleAnchorsDirty && Mathf.Abs(currentWidth - _lastAnchorLayoutWidth) < 0.5f)
            {
                return;
            }

            _visibleAnchorsDirty = false;
            _lastAnchorLayoutWidth = currentWidth;
            _visibleAnchorIndices.Clear();
            if (_anchors.Count == 0) return;

            _sortedScratch.Clear();
            for (int i = 0; i < _anchors.Count; i++)
            {
                int t = _anchors[i].Tick;
                if (t >= _minTick && t <= _maxTick)
                {
                    _sortedScratch.Add(i);
                }
            }

            _sortedScratch.Sort(_prioritySortComparer);

            _placedXScratch.Clear();
            for (int k = 0; k < _sortedScratch.Count; k++)
            {
                int idx = _sortedScratch[k];
                float px = TickToLocalX(_anchors[idx].Tick);
                bool tooClose = false;
                for (int p = 0; p < _placedXScratch.Count; p++)
                {
                    if (Mathf.Abs(px - _placedXScratch[p]) < MinPinSpacingPx)
                    {
                        tooClose = true;
                        break;
                    }
                }

                if (!tooClose)
                {
                    _placedXScratch.Add(px);
                    _visibleAnchorIndices.Add(idx);
                }
            }

            _visibleAnchorIndices.Sort(_tickSortComparer);
        }

        private int CompareAnchorsByPriority(int a, int b)
        {
            int pa = GetCategoryPriority(_anchors[a].Category);
            int pb = GetCategoryPriority(_anchors[b].Category);
            int cmp = pb.CompareTo(pa);
            return cmp != 0 ? cmp : _anchors[a].Tick.CompareTo(_anchors[b].Tick);
        }

        private int CompareAnchorsByTick(int a, int b)
        {
            return _anchors[a].Tick.CompareTo(_anchors[b].Tick);
        }

        private static int GetCategoryPriority(HudTimelineAnchorCategory cat)
        {
            switch (cat)
            {
                case HudTimelineAnchorCategory.QoderDream: return 6;
                case HudTimelineAnchorCategory.RtcDeescalation: return 5;
                case HudTimelineAnchorCategory.WarmCommunication: return 4;
                case HudTimelineAnchorCategory.CallBell: return 3;
                case HudTimelineAnchorCategory.MealPeak: return 2;
                default: return 1;
            }
        }

        private float TickToLocalX(int tick)
        {
            Rect r = _trackSurface.contentRect;
            float trackW = Mathf.Max(10f, r.width - TrackPadX * 2f);
            float t = Mathf.InverseLerp(_minTick, _maxTick, tick);
            return TrackPadX + t * trackW;
        }

        private int LocalXToTick(float localX)
        {
            Rect r = _trackSurface.contentRect;
            float trackW = Mathf.Max(10f, r.width - TrackPadX * 2f);
            float t = Mathf.Clamp01((localX - TrackPadX) / trackW);
            return Mathf.RoundToInt(Mathf.Lerp(_minTick, _maxTick, t));
        }

        private void OnGenerateTimeline(MeshGenerationContext ctx)
        {
            Rect r = _trackSurface.contentRect;
            if (r.width < 32f || r.height < 18f)
            {
                return;
            }

            Painter2D p = ctx.painter2D;
            float x0 = TrackPadX;
            float trackW = Mathf.Max(16f, r.width - TrackPadX * 2f);
            float ribbonTop = 20f;
            float ribbonH = 10f;
            float ribbonMidY = ribbonTop + ribbonH * 0.5f;

            // 1. Continuous Painterly Dawn -> Noon -> Golden Dusk -> Blue Hour -> 2700K Night Lantern Ribbon
            const int strips = 48;
            float stepW = trackW / strips;
            for (int i = 0; i < strips; i++)
            {
                float t = (i + 0.5f) / strips;
                float tickVal = Mathf.Lerp(_minTick, _maxTick, t);
                float minuteOfDay = tickVal % 1440f;
                Color c = EvaluateTimeOfDayRibbonColor(minuteOfDay);

                // Subtle 2700K golden lantern shimmer band along bottom half during night hours
                bool isNight = minuteOfDay >= 1230f || minuteOfDay < 330f;
                float sx = x0 + i * stepW;
                float sw = stepW + 0.65f;

                p.fillColor = c;
                DrawQuad(p, sx, ribbonTop, sw, ribbonH);

                if (isNight)
                {
                    p.fillColor = new Color(
                        SwissPaperPalette.LanternGold.r,
                        SwissPaperPalette.LanternGold.g,
                        SwissPaperPalette.LanternGold.b,
                        0.32f);
                    DrawQuad(p, sx, ribbonTop + ribbonH - 2.6f, sw, 2.6f);
                }
            }

            // Hairline ink frame around ribbon
            p.strokeColor = new Color(0.45f, 0.42f, 0.37f, 0.48f);
            p.lineWidth = 1f;
            p.BeginPath();
            p.MoveTo(new Vector2(x0, ribbonTop));
            p.LineTo(new Vector2(x0 + trackW, ribbonTop));
            p.LineTo(new Vector2(x0 + trackW, ribbonTop + ribbonH));
            p.LineTo(new Vector2(x0, ribbonTop + ribbonH));
            p.ClosePath();
            p.Stroke();

            // 2. Day boundary vertical ticks (Day 2 00:00 = 1440, Day 3 00:00 = 2880) & 6-hour minor ticks
            for (int tickMark = 360; tickMark <= _maxTick; tickMark += 360)
            {
                if (tickMark < _minTick || tickMark > _maxTick) continue;
                float tx = TickToLocalX(tickMark);
                bool isMidnight = tickMark % 1440 == 0;
                p.strokeColor = isMidnight
                    ? new Color(0.18f, 0.22f, 0.20f, 0.52f)
                    : new Color(0.45f, 0.42f, 0.38f, 0.25f);
                p.lineWidth = isMidnight ? 1.25f : 0.9f;
                p.BeginPath();
                p.MoveTo(new Vector2(tx, isMidnight ? ribbonTop - 2f : ribbonTop + ribbonH));
                p.LineTo(new Vector2(tx, ribbonTop + ribbonH + (isMidnight ? 6f : 3.5f)));
                p.Stroke();
            }

            // 3. Narrative / Thesis Event Anchor Pins above the ribbon (spatially de-cluttered)
            RebuildVisibleAnchorIndices();
            float pinCenterY = 10.5f;
            for (int k = 0; k < _visibleAnchorIndices.Count; k++)
            {
                int i = _visibleAnchorIndices[k];
                TimelineAnchorViewModel anchor = _anchors[i];

                float px = TickToLocalX(anchor.Tick);
                bool isHovered = i == _hoveredAnchorIndex;
                Color pinColor = GetCategoryColor(anchor.Category);

                // Stem from pin to ribbon
                p.strokeColor = new Color(pinColor.r, pinColor.g, pinColor.b, isHovered ? 0.95f : 0.58f);
                p.lineWidth = isHovered ? 1.6f : 1.1f;
                p.BeginPath();
                p.MoveTo(new Vector2(px, pinCenterY + 3.5f));
                p.LineTo(new Vector2(px, ribbonTop));
                p.Stroke();

                // Soft hover halo
                if (isHovered)
                {
                    p.fillColor = new Color(pinColor.r, pinColor.g, pinColor.b, 0.24f);
                    p.BeginPath();
                    p.Arc(new Vector2(px, pinCenterY), 7.5f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
                    p.ClosePath();
                    p.Fill();
                }

                // Distinctive handcrafted pin head by category
                float rad = isHovered ? 4.4f : 3.3f;
                if (anchor.Category == HudTimelineAnchorCategory.QoderDream)
                {
                    DrawDiamond(p, new Vector2(px, pinCenterY), rad + 0.8f, SwissPaperPalette.PaperCardElevated);
                    DrawDiamond(p, new Vector2(px, pinCenterY), rad, pinColor);
                }
                else
                {
                    p.fillColor = SwissPaperPalette.PaperCardElevated;
                    p.BeginPath();
                    p.Arc(new Vector2(px, pinCenterY), rad + 1.2f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
                    p.ClosePath();
                    p.Fill();

                    p.fillColor = pinColor;
                    p.BeginPath();
                    p.Arc(new Vector2(px, pinCenterY), rad, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
                    p.ClosePath();
                    p.Fill();
                }
            }

            // 4. Tactile Ceramic-and-Brass Playhead Needle & Knob
            int activeTick = _isDragging ? _scrubTick : _currentTick;
            float headX = TickToLocalX(activeTick);

            // Subtle progress warm highlight veil left of playhead
            p.strokeColor = new Color(1f, 0.99f, 0.96f, 0.85f);
            p.lineWidth = 2.4f;
            p.BeginPath();
            p.MoveTo(new Vector2(headX, ribbonTop - 3f));
            p.LineTo(new Vector2(headX, ribbonTop + ribbonH + 4f));
            p.Stroke();

            p.strokeColor = SwissPaperPalette.InkPrimary;
            p.lineWidth = 1.4f;
            p.BeginPath();
            p.MoveTo(new Vector2(headX, ribbonTop - 3f));
            p.LineTo(new Vector2(headX, ribbonTop + ribbonH + 4f));
            p.Stroke();

            // Outer ceramic ring + inner celadon/amber core knob
            float knobR = _isDragging ? 7.0f : 5.8f;
            p.fillColor = new Color(0.12f, 0.15f, 0.14f, 0.20f);
            p.BeginPath();
            p.Arc(new Vector2(headX, ribbonMidY + 1.2f), knobR + 1.0f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.ClosePath();
            p.Fill();

            p.fillColor = SwissPaperPalette.PaperCardElevated;
            p.BeginPath();
            p.Arc(new Vector2(headX, ribbonMidY), knobR, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.ClosePath();
            p.Fill();

            p.strokeColor = _isDragging ? SwissPaperPalette.AccentAmber : SwissPaperPalette.InkPrimary;
            p.lineWidth = 1.6f;
            p.BeginPath();
            p.Arc(new Vector2(headX, ribbonMidY), knobR, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.ClosePath();
            p.Stroke();

            p.fillColor = _isDragging ? SwissPaperPalette.AccentAmber : SwissPaperPalette.AccentSage;
            p.BeginPath();
            p.Arc(new Vector2(headX, ribbonMidY), 2.6f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.ClosePath();
            p.Fill();
        }

        private static void DrawQuad(Painter2D p, float x, float y, float w, float h)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(x, y));
            p.LineTo(new Vector2(x + w, y));
            p.LineTo(new Vector2(x + w, y + h));
            p.LineTo(new Vector2(x, y + h));
            p.ClosePath();
            p.Fill();
        }

        private static void DrawDiamond(Painter2D p, Vector2 c, float r, Color color)
        {
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(new Vector2(c.x, c.y - r));
            p.LineTo(new Vector2(c.x + r, c.y));
            p.LineTo(new Vector2(c.x, c.y + r));
            p.LineTo(new Vector2(c.x - r, c.y));
            p.ClosePath();
            p.Fill();
        }

        public static Color GetCategoryColor(HudTimelineAnchorCategory cat)
        {
            switch (cat)
            {
                case HudTimelineAnchorCategory.MealPeak: return SwissPaperPalette.AccentAmber;
                case HudTimelineAnchorCategory.CallBell: return SwissPaperPalette.AccentTerracotta;
                case HudTimelineAnchorCategory.WarmCommunication: return SwissPaperPalette.AccentSage;
                case HudTimelineAnchorCategory.RtcDeescalation: return new Color(0.278f, 0.569f, 0.451f, 1f);
                case HudTimelineAnchorCategory.QoderDream: return SwissPaperPalette.AccentSlate;
                default: return SwissPaperPalette.InkSecondary;
            }
        }

        public static string GetCategoryLabelZh(HudTimelineAnchorCategory cat)
        {
            switch (cat)
            {
                case HudTimelineAnchorCategory.MealPeak: return "三餐高峰";
                case HudTimelineAnchorCategory.CallBell: return "按铃响应";
                case HudTimelineAnchorCategory.WarmCommunication: return "温暖深聊";
                case HudTimelineAnchorCategory.RtcDeescalation: return "阻力化解";
                case HudTimelineAnchorCategory.QoderDream: return "夜间织梦";
                default: return "交接班次";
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
    }
}
