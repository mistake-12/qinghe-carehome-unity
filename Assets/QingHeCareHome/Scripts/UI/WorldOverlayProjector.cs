using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// V4.5 Camera-Zoom Progressive Disclosure, Frustum-Culled & Zero-Reflow World Overlay Projector.
    ///
    /// Performance guarantees (0 B/frame steady-state GC, Zero Yoga Layout Reflow):
    /// - Camera frustum culling + distance-tiered update cadence + static-frame early-out.
    /// - GPU/composite-layer positioning via `style.translate` (left=0, top=0 set once at creation)
    ///   with a 0.5px dirty threshold so minor sub-pixel jitter never touches UI Toolkit styles.
    /// - Cached element slots (zero Q/Query per frame, zero string interpolation on unchanged labels,
    ///   zero array/closure allocations in sorting or collision nudging).
    /// </summary>
    public sealed class WorldOverlayProjector
    {
        private const int MaxWideZoneAnchors = 7;
        private const int MaxMidBubbles = 2;
        private const int MaxCloseBubbles = 3;
        private const int MaxWideUrgentBadges = 2;
        private const int MaxCloseBadges = 4;
        private const int MaxBubbleChars = 20;

        private const float RoomPlaqueFadeStart = 0.46f;
        private const float RoomPlaqueFadeFull = 0.66f;
        private const float BubbleFadeStart = 0.48f;
        private const float BubbleFadeFull = 0.66f;
        private const float PlaqueStartOrthoMeters = 14.5f;
        private const float PlaqueFullOrthoMeters = 9.0f;
        private const float BubbleStartOrthoMeters = 13.5f;
        private const float BubbleFullOrthoMeters = 8.5f;
        private const float CameraSideCullThresholdZ = -0.15f;
        private const float CollisionPaddingPx = 6f;
        private const float HudMarginPx = 8f;

        // Zero-reflow & distance-tiered throttling constants
        private const float PositionDirtyThresholdPx = 0.5f;
        private const float AlphaDirtyThreshold = 0.015f;
        private const float FrustumPaddingMeters = 1.6f;
        private const float CloseDistSq = 45f * 45f;
        private const float MidDistSq = 95f * 95f;
        private const float FarCullDistSq = 240f * 240f;

        private static readonly Comparison<ProjectedCandidate> s_candidateComparer = CompareCandidates;

        private struct LabelSlot
        {
            public Label Element;
            public bool Visible;
            public bool HasPosition;
            public float LastX;
            public float LastY;
            public float LastAlpha;
            public string LastText;
            public byte LastFlags;
            public WorldMarkerKind LastKind;
            public string LastRawTitle;
        }

        private struct BubbleSlot
        {
            public VisualElement Root;
            public Label Tag;
            public Label Body;
            public bool Visible;
            public bool HasPosition;
            public float LastX;
            public float LastY;
            public float LastAlpha;
            public string LastTitle;
            public string LastRawBody;
            public string LastTruncatedBody;
            public byte LastFlags;
        }

        private struct ProjectedCandidate
        {
            public WorldMarkerData Marker;
            public Vector2 PanelPos;
            public float CenterDistSq;
            public float EffectiveAlpha;
            public int SortPriority;
        }

        private readonly VisualElement _layer;
        private readonly List<LabelSlot> _zoneAnchorPool = new List<LabelSlot>(8);
        private readonly List<LabelSlot> _plaquePool = new List<LabelSlot>(32);
        private readonly List<BubbleSlot> _bubblePool = new List<BubbleSlot>(6);
        private readonly List<LabelSlot> _badgePool = new List<LabelSlot>(8);

        private readonly List<WorldMarkerData> _markers = new List<WorldMarkerData>(64);
        private readonly List<ProjectedCandidate> _candidates = new List<ProjectedCandidate>(64);
        private readonly List<Rect> _placedRects = new List<Rect>(48);
        private readonly List<Rect> _hudExclusionRects = new List<Rect>(8);
        private readonly List<Rect> _lastHudExclusionRects = new List<Rect>(8);
        private readonly Plane[] _frustumPlanes = new Plane[6];
        private readonly Vector3[] _lastFloorOffsets = new Vector3[4];

        private WorldOverlayMode _overlayMode = WorldOverlayMode.AutoProgressive;
        private bool _isSuppressed;
        private bool _markersDirty = true;
        private bool _hasFollowTransforms;
        private int _frameTick;

        // Cached camera/panel state for early-out & throttling
        private Vector3 _lastCamPos;
        private Quaternion _lastCamRot = Quaternion.identity;
        private float _lastCamOrthoSize = -1f;
        private float _lastCamFov = -1f;
        private bool _lastCamOrtho;
        private float _lastZoom01 = -1f;
        private Rect _lastLayerRect;
        private bool _hasValidFrame;

        public WorldOverlayMode OverlayMode => _overlayMode;
        public bool IsSuppressed => _isSuppressed;

        public WorldOverlayProjector(VisualElement overlayLayer)
        {
            _layer = overlayLayer;
            if (_layer != null)
            {
                _layer.pickingMode = PickingMode.Ignore;
            }
        }

        public void SetSuppressed(bool suppressed)
        {
            if (_isSuppressed == suppressed)
            {
                return;
            }

            _isSuppressed = suppressed;
            if (_layer != null)
            {
                _layer.style.display = suppressed ? DisplayStyle.None : DisplayStyle.Flex;
            }

            if (suppressed)
            {
                HideUnusedLabels(_zoneAnchorPool, 0);
                HideUnusedLabels(_plaquePool, 0);
                HideUnusedBubbles(_bubblePool, 0);
                HideUnusedLabels(_badgePool, 0);
                _hasValidFrame = false;
            }
            else
            {
                _markersDirty = true;
            }
        }

        public void SetOverlayMode(WorldOverlayMode mode)
        {
            if (_overlayMode != mode)
            {
                _overlayMode = mode;
                _markersDirty = true;
            }
        }

        public void SetMarkers(IReadOnlyList<WorldMarkerData> markers)
        {
            _markers.Clear();
            _hasFollowTransforms = false;
            _markersDirty = true;

            if (markers == null)
            {
                return;
            }

            int count = markers.Count;
            for (int i = 0; i < count; i++)
            {
                WorldMarkerData m = markers[i];
                if (m.FollowTransform != null)
                {
                    _hasFollowTransforms = true;
                }
                _markers.Add(m);
            }
        }

        public void ProjectFrame(
            Camera worldCamera,
            float zoomNormalized01,
            IReadOnlyList<Rect> hudExclusionRects,
            Func<int, Vector3> floorOffsetResolver = null)
        {
            if (_isSuppressed || _layer == null || worldCamera == null || _layer.panel == null)
            {
                return;
            }

            Rect layerRect = _layer.worldBound;
            if (layerRect.width < 10f || layerRect.height < 10f)
            {
                return;
            }

            _frameTick++;
            float zoom01 = Mathf.Clamp01(zoomNormalized01);
            Transform camTf = worldCamera.transform;
            Vector3 camPos = camTf.position;
            Quaternion camRot = camTf.rotation;
            bool isOrtho = worldCamera.orthographic;
            float orthoSize = isOrtho ? worldCamera.orthographicSize : 0f;
            float fov = isOrtho ? 0f : worldCamera.fieldOfView;

            bool camMoved = !_hasValidFrame
                || (camPos - _lastCamPos).sqrMagnitude > 0.0001f
                || Mathf.Abs(Quaternion.Dot(camRot, _lastCamRot)) < 0.999999f
                || isOrtho != _lastCamOrtho
                || Mathf.Abs(orthoSize - _lastCamOrthoSize) > 0.002f
                || Mathf.Abs(fov - _lastCamFov) > 0.02f
                || Mathf.Abs(zoom01 - _lastZoom01) > 0.001f
                || !RectApproxEqual(layerRect, _lastLayerRect);

            bool floorOffsetsChanged = UpdateFloorOffsetCache(floorOffsetResolver);
            bool hudChanged = SyncHudExclusionRects(hudExclusionRects);

            // Fast early-out: zero CPU & zero style touches when camera, markers, floors and HUD are static
            if (!_markersDirty && !camMoved && !floorOffsetsChanged && !hudChanged)
            {
                if (!_hasFollowTransforms)
                {
                    return;
                }

                // Distance-tiered cadence when only following agents are moving:
                // Close view updates every frame; mid view every 2 frames; far view every 3 frames.
                int cadence = isOrtho
                    ? (orthoSize <= 11f ? 1 : (orthoSize <= 22f ? 2 : 3))
                    : (zoom01 >= 0.55f ? 1 : 2);
                if (cadence > 1 && (_frameTick % cadence) != 0)
                {
                    return;
                }
            }

            _lastCamPos = camPos;
            _lastCamRot = camRot;
            _lastCamOrtho = isOrtho;
            _lastCamOrthoSize = orthoSize;
            _lastCamFov = fov;
            _lastZoom01 = zoom01;
            _lastLayerRect = layerRect;
            _hasValidFrame = true;
            _markersDirty = false;

            // Zero-alloc camera frustum plane extraction
            GeometryUtility.CalculateFrustumPlanes(worldCamera, _frustumPlanes);

            bool cleanOverview = _overlayMode == WorldOverlayMode.CleanOverview;
            Vector3 camForward = camTf.forward;

            float plaqueAlpha;
            float bubbleAlpha;
            bool isWide;
            if (isOrtho)
            {
                isWide = orthoSize >= PlaqueStartOrthoMeters;
                plaqueAlpha = orthoSize >= PlaqueStartOrthoMeters
                    ? 0f
                    : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PlaqueStartOrthoMeters, PlaqueFullOrthoMeters, orthoSize)) * 0.92f;
                bubbleAlpha = orthoSize >= BubbleStartOrthoMeters
                    ? 0f
                    : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BubbleStartOrthoMeters, BubbleFullOrthoMeters, orthoSize)) * 0.94f;
            }
            else
            {
                isWide = zoom01 < RoomPlaqueFadeStart;
                plaqueAlpha = isWide
                    ? 0f
                    : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RoomPlaqueFadeStart, RoomPlaqueFadeFull, zoom01)) * 0.92f;
                bubbleAlpha = zoom01 < BubbleFadeStart
                    ? 0f
                    : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BubbleFadeStart, BubbleFadeFull, zoom01)) * 0.94f;
            }

            float zoneAlpha = cleanOverview ? 0f : 1f;

            int bubbleCap = (isOrtho ? orthoSize <= BubbleFullOrthoMeters : zoom01 >= BubbleFadeFull)
                ? MaxCloseBubbles
                : MaxMidBubbles;
            int badgeCap = isWide ? MaxWideUrgentBadges : MaxCloseBadges;

            _candidates.Clear();
            int markerCount = _markers.Count;
            for (int i = 0; i < markerCount; i++)
            {
                WorldMarkerData marker = _markers[i];

                if (marker.CameraSide == WorldMarkerCameraSide.SouthSideOnly && camForward.z < CameraSideCullThresholdZ)
                {
                    continue;
                }

                if (marker.CameraSide == WorldMarkerCameraSide.NorthSideOnly && camForward.z >= CameraSideCullThresholdZ)
                {
                    continue;
                }

                if (cleanOverview && !marker.IsHighlighted && !marker.IsSelectedAgent)
                {
                    continue;
                }

                if (marker.Kind == WorldMarkerKind.RoomPlaque && !marker.IsHighlighted && plaqueAlpha < 0.04f)
                {
                    continue;
                }

                if (marker.Kind == WorldMarkerKind.DialogueBubble && !marker.IsSelectedAgent && bubbleAlpha < 0.04f)
                {
                    continue;
                }

                if (marker.Kind == WorldMarkerKind.ProactiveRound && isWide)
                {
                    continue;
                }

                Vector3 worldPos = marker.WorldPosition;
                if (marker.FollowTransform != null)
                {
                    if (!marker.FollowTransform.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    float yOff = marker.FollowHeightOffset > 0.01f ? marker.FollowHeightOffset : 1.85f;
                    worldPos = marker.FollowTransform.position + Vector3.up * yOff;
                }
                else if (floorOffsetResolver != null && marker.FloorIndex >= 0)
                {
                    worldPos += marker.FloorIndex < 4
                        ? _lastFloorOffsets[marker.FloorIndex]
                        : floorOffsetResolver(marker.FloorIndex);
                }

                // Distance culling for non-priority far markers in perspective/roam camera
                if (!isOrtho && !marker.IsHighlighted && !marker.IsSelectedAgent && marker.Kind != WorldMarkerKind.ZoneAnchor)
                {
                    float worldDistSq = (worldPos - camPos).sqrMagnitude;
                    if (worldDistSq > FarCullDistSq || (marker.Kind == WorldMarkerKind.RoomPlaque && worldDistSq > MidDistSq))
                    {
                        continue;
                    }
                    if (marker.Kind == WorldMarkerKind.DialogueBubble && worldDistSq > CloseDistSq)
                    {
                        continue;
                    }
                }

                // Zero-alloc camera frustum culling before viewport projection
                if (!IsPointInFrustum(worldPos))
                {
                    continue;
                }

                Vector3 vp = worldCamera.WorldToViewportPoint(worldPos);
                if (vp.z < 0f)
                {
                    continue;
                }

                float marginX = marker.Kind == WorldMarkerKind.ZoneAnchor ? 0.04f : 0.06f;
                float marginY = marker.Kind == WorldMarkerKind.ZoneAnchor ? 0.08f : 0.11f;
                if (vp.x < marginX || vp.x > 1f - marginX || vp.y < marginY || vp.y > 1f - marginY)
                {
                    continue;
                }

                Vector2 panelPos = new Vector2(
                    vp.x * layerRect.width,
                    (1f - vp.y) * layerRect.height);

                float dx = vp.x - 0.5f;
                float dy = vp.y - 0.5f;
                float distSq = dx * dx + dy * dy;

                float alpha = ResolveMarkerAlpha(marker, zoom01, zoneAlpha, plaqueAlpha, bubbleAlpha, distSq);
                if (alpha < 0.04f)
                {
                    continue;
                }

                _candidates.Add(new ProjectedCandidate
                {
                    Marker = marker,
                    PanelPos = panelPos,
                    CenterDistSq = distSq,
                    EffectiveAlpha = alpha,
                    SortPriority = ComputeSortPriority(marker, distSq)
                });
            }

            _candidates.Sort(s_candidateComparer);

            _placedRects.Clear();
            Rect safeViewport = new Rect(
                layerRect.xMin + 12f,
                layerRect.yMin + 12f,
                Mathf.Max(10f, layerRect.width - 24f),
                Mathf.Max(10f, layerRect.height - 24f));

            int usedZones = 0;
            int usedPlaques = 0;
            int usedBubbles = 0;
            int usedBadges = 0;

            int candCount = _candidates.Count;
            for (int i = 0; i < candCount; i++)
            {
                ProjectedCandidate c = _candidates[i];
                switch (c.Marker.Kind)
                {
                    case WorldMarkerKind.ZoneAnchor:
                        if (usedZones < MaxWideZoneAnchors || c.Marker.IsHighlighted)
                        {
                            TryPlaceZoneAnchor(ref usedZones, c, safeViewport);
                        }
                        break;

                    case WorldMarkerKind.RoomPlaque:
                        TryPlaceRoomPlaque(ref usedPlaques, c, safeViewport);
                        break;

                    case WorldMarkerKind.DialogueBubble:
                        if (usedBubbles < bubbleCap)
                        {
                            TryPlaceDialogueBubble(ref usedBubbles, c, safeViewport);
                        }
                        break;

                    case WorldMarkerKind.CallBell:
                    case WorldMarkerKind.ProactiveRound:
                    case WorldMarkerKind.RtcAlert:
                        if (usedBadges < badgeCap)
                        {
                            TryPlaceMicroBadge(ref usedBadges, c, safeViewport);
                        }
                        break;
                }
            }

            HideUnusedLabels(_zoneAnchorPool, usedZones);
            HideUnusedLabels(_plaquePool, usedPlaques);
            HideUnusedBubbles(_bubblePool, usedBubbles);
            HideUnusedLabels(_badgePool, usedBadges);
        }

        private bool IsPointInFrustum(Vector3 worldPos)
        {
            for (int i = 0; i < 6; i++)
            {
                if (_frustumPlanes[i].GetDistanceToPoint(worldPos) < -FrustumPaddingMeters)
                {
                    return false;
                }
            }
            return true;
        }

        private bool UpdateFloorOffsetCache(Func<int, Vector3> resolver)
        {
            if (resolver == null)
            {
                return false;
            }

            bool changed = false;
            for (int f = 0; f < 4; f++)
            {
                Vector3 next = resolver(f);
                if ((next - _lastFloorOffsets[f]).sqrMagnitude > 0.00001f)
                {
                    _lastFloorOffsets[f] = next;
                    changed = true;
                }
            }
            return changed;
        }

        private bool SyncHudExclusionRects(IReadOnlyList<Rect> hudExclusionRects)
        {
            _hudExclusionRects.Clear();
            if (hudExclusionRects != null)
            {
                int count = hudExclusionRects.Count;
                for (int i = 0; i < count; i++)
                {
                    Rect r = hudExclusionRects[i];
                    if (r.width > 1f && r.height > 1f)
                    {
                        _hudExclusionRects.Add(ExpandRect(r, HudMarginPx));
                    }
                }
            }

            bool changed = _hudExclusionRects.Count != _lastHudExclusionRects.Count;
            if (!changed)
            {
                for (int i = 0; i < _hudExclusionRects.Count; i++)
                {
                    if (!RectApproxEqual(_hudExclusionRects[i], _lastHudExclusionRects[i]))
                    {
                        changed = true;
                        break;
                    }
                }
            }

            if (changed)
            {
                _lastHudExclusionRects.Clear();
                for (int i = 0; i < _hudExclusionRects.Count; i++)
                {
                    _lastHudExclusionRects.Add(_hudExclusionRects[i]);
                }
            }

            return changed;
        }

        private void TryPlaceZoneAnchor(ref int usedCount, ProjectedCandidate c, Rect safeViewport)
        {
            EnsureZoneAnchorSlot(usedCount);
            LabelSlot slot = _zoneAnchorPool[usedCount];
            Label el = slot.Element;
            string title = c.Marker.Title ?? string.Empty;

            if (!string.Equals(slot.LastText, title, StringComparison.Ordinal))
            {
                el.text = title;
                slot.LastText = title;
            }

            byte flags = (byte)((c.Marker.IsHighlighted ? 1 : 0) | (c.Marker.IsDeckLabel ? 2 : 0));
            if (slot.LastFlags != flags)
            {
                el.EnableInClassList("qh-zone-anchor--hovered", c.Marker.IsHighlighted);
                el.EnableInClassList("qh-zone-anchor--deck", c.Marker.IsDeckLabel);
                slot.LastFlags = flags;
            }

            float estW = EstimatePillWidth(el, title, 64f, 196f);
            float estH = EstimateElementHeight(el, 22f);
            Rect rect = new Rect(c.PanelPos.x - estW * 0.5f, c.PanelPos.y - estH * 0.5f, estW, estH);

            if (!TryResolvePlacement(ref rect, safeViewport, allowNudge: true))
            {
                _zoneAnchorPool[usedCount] = slot;
                return;
            }

            _placedRects.Add(ExpandRect(rect, CollisionPaddingPx));
            ApplyLabelTransform(ref slot, rect.x, rect.y, c.EffectiveAlpha);
            _zoneAnchorPool[usedCount] = slot;
            usedCount++;
        }

        private void TryPlaceRoomPlaque(ref int usedCount, ProjectedCandidate c, Rect safeViewport)
        {
            EnsurePlaqueSlot(usedCount);
            LabelSlot slot = _plaquePool[usedCount];
            Label el = slot.Element;
            string title = c.Marker.Title ?? string.Empty;

            if (!string.Equals(slot.LastText, title, StringComparison.Ordinal))
            {
                el.text = title;
                slot.LastText = title;
            }

            byte flags = (byte)(c.Marker.IsHighlighted ? 1 : 0);
            if (slot.LastFlags != flags)
            {
                el.EnableInClassList("qh-room-plaque--hovered", c.Marker.IsHighlighted);
                slot.LastFlags = flags;
            }

            float estW = EstimatePillWidth(el, title, 48f, 118f);
            float estH = EstimateElementHeight(el, 20f);
            Rect rect = new Rect(c.PanelPos.x - estW * 0.5f, c.PanelPos.y - estH * 0.5f, estW, estH);

            if (!TryResolvePlacement(ref rect, safeViewport, allowNudge: c.Marker.IsHighlighted))
            {
                _plaquePool[usedCount] = slot;
                return;
            }

            _placedRects.Add(ExpandRect(rect, CollisionPaddingPx));
            ApplyLabelTransform(ref slot, rect.x, rect.y, c.EffectiveAlpha);
            _plaquePool[usedCount] = slot;
            usedCount++;
        }

        private void TryPlaceDialogueBubble(ref int usedCount, ProjectedCandidate c, Rect safeViewport)
        {
            EnsureBubbleSlot(usedCount);
            BubbleSlot slot = _bubblePool[usedCount];
            VisualElement bubble = slot.Root;

            string title = c.Marker.Title ?? "对话";
            if (!string.Equals(slot.LastTitle, title, StringComparison.Ordinal))
            {
                if (slot.Tag != null) slot.Tag.text = title;
                slot.LastTitle = title;
            }

            string rawBody = c.Marker.Body ?? string.Empty;
            if (!string.Equals(slot.LastRawBody, rawBody, StringComparison.Ordinal))
            {
                slot.LastRawBody = rawBody;
                slot.LastTruncatedBody = Truncate(rawBody, MaxBubbleChars);
                if (slot.Body != null) slot.Body.text = slot.LastTruncatedBody;
            }

            string truncatedBody = slot.LastTruncatedBody ?? string.Empty;
            bool isAlert = c.Marker.Severity == "warn" || c.Marker.Severity == "alert";
            bool isSlate = c.Marker.Severity == "info";
            byte flags = (byte)((isAlert ? 1 : 0) | (isSlate ? 2 : 0));
            if (slot.LastFlags != flags)
            {
                bubble.EnableInClassList("qh-overhead-bubble--alert", isAlert);
                bubble.EnableInClassList("qh-overhead-bubble--slate", isSlate);
                slot.LastFlags = flags;
            }

            float estW = !float.IsNaN(bubble.resolvedStyle.width) && bubble.resolvedStyle.width > 24f
                ? Mathf.Min(160f, bubble.resolvedStyle.width)
                : Mathf.Clamp(32f + truncatedBody.Length * 9.5f, 94f, 158f);
            float estH = !float.IsNaN(bubble.resolvedStyle.height) && bubble.resolvedStyle.height > 18f
                ? bubble.resolvedStyle.height
                : (truncatedBody.Length > 11 ? 46f : 34f);

            Rect rect = new Rect(c.PanelPos.x - estW * 0.5f, c.PanelPos.y - estH - 12f, estW, estH);
            if (!TryResolvePlacement(ref rect, safeViewport, allowNudge: true))
            {
                _bubblePool[usedCount] = slot;
                return;
            }

            _placedRects.Add(ExpandRect(rect, CollisionPaddingPx + 2f));
            ApplyBubbleTransform(ref slot, rect.x, rect.y, c.EffectiveAlpha);
            _bubblePool[usedCount] = slot;
            usedCount++;
        }

        private void TryPlaceMicroBadge(ref int usedCount, ProjectedCandidate c, Rect safeViewport)
        {
            EnsureBadgeSlot(usedCount);
            LabelSlot slot = _badgePool[usedCount];
            Label badge = slot.Element;

            bool isBell = c.Marker.Kind == WorldMarkerKind.CallBell;
            bool isRound = c.Marker.Kind == WorldMarkerKind.ProactiveRound;
            bool isRtc = c.Marker.Kind == WorldMarkerKind.RtcAlert;

            byte flags = (byte)((isBell ? 1 : 0) | (isRound ? 2 : 0) | (isRtc ? 4 : 0));
            if (slot.LastFlags != flags)
            {
                badge.EnableInClassList("qh-micro-badge--bell", isBell);
                badge.EnableInClassList("qh-micro-badge--round", isRound);
                badge.EnableInClassList("qh-micro-badge--rtc", isRtc);
                slot.LastFlags = flags;
            }

            string rawTitle = c.Marker.Title ?? string.Empty;
            if (slot.LastKind != c.Marker.Kind || !string.Equals(slot.LastRawTitle, rawTitle, StringComparison.Ordinal))
            {
                string prefix = isBell ? "◎ 按铃" : (isRound ? "◆ 微巡访" : "△ 安抚");
                string formatted = rawTitle.Length == 0 ? prefix : (prefix + " · " + rawTitle);
                badge.text = formatted;
                slot.LastKind = c.Marker.Kind;
                slot.LastRawTitle = rawTitle;
                slot.LastText = formatted;
            }

            float estW = EstimatePillWidth(badge, slot.LastText, 68f, 132f);
            float estH = EstimateElementHeight(badge, 22f);
            Rect rect = new Rect(c.PanelPos.x - estW * 0.5f, c.PanelPos.y - estH - 10f, estW, estH);

            if (!TryResolvePlacement(ref rect, safeViewport, allowNudge: true))
            {
                _badgePool[usedCount] = slot;
                return;
            }

            _placedRects.Add(ExpandRect(rect, CollisionPaddingPx));
            ApplyLabelTransform(ref slot, rect.x, rect.y, c.EffectiveAlpha);
            _badgePool[usedCount] = slot;
            usedCount++;
        }

        private static void ApplyLabelTransform(ref LabelSlot slot, float x, float y, float alpha)
        {
            Label el = slot.Element;
            if (!slot.Visible)
            {
                el.style.display = DisplayStyle.Flex;
                slot.Visible = true;
            }

            if (!slot.HasPosition
                || Mathf.Abs(x - slot.LastX) >= PositionDirtyThresholdPx
                || Mathf.Abs(y - slot.LastY) >= PositionDirtyThresholdPx)
            {
                el.style.translate = new StyleTranslate(new Translate(
                    new Length(x, LengthUnit.Pixel),
                    new Length(y, LengthUnit.Pixel),
                    0f));
                slot.LastX = x;
                slot.LastY = y;
                slot.HasPosition = true;
            }

            float targetAlpha = alpha >= 0.82f ? 1f : alpha;
            if (Mathf.Abs(targetAlpha - slot.LastAlpha) >= AlphaDirtyThreshold)
            {
                el.style.opacity = targetAlpha;
                slot.LastAlpha = targetAlpha;
            }
        }

        private static void ApplyBubbleTransform(ref BubbleSlot slot, float x, float y, float alpha)
        {
            VisualElement el = slot.Root;
            if (!slot.Visible)
            {
                el.style.display = DisplayStyle.Flex;
                slot.Visible = true;
            }

            if (!slot.HasPosition
                || Mathf.Abs(x - slot.LastX) >= PositionDirtyThresholdPx
                || Mathf.Abs(y - slot.LastY) >= PositionDirtyThresholdPx)
            {
                el.style.translate = new StyleTranslate(new Translate(
                    new Length(x, LengthUnit.Pixel),
                    new Length(y, LengthUnit.Pixel),
                    0f));
                slot.LastX = x;
                slot.LastY = y;
                slot.HasPosition = true;
            }

            float targetAlpha = alpha >= 0.82f ? 1f : alpha;
            if (Mathf.Abs(targetAlpha - slot.LastAlpha) >= AlphaDirtyThreshold)
            {
                el.style.opacity = targetAlpha;
                slot.LastAlpha = targetAlpha;
            }
        }

        private bool TryResolvePlacement(ref Rect candidate, Rect safeViewport, bool allowNudge)
        {
            if (IsPlacementFree(candidate, safeViewport))
            {
                return true;
            }

            if (!allowNudge)
            {
                return false;
            }

            float stepY = candidate.height + CollisionPaddingPx + 4f;
            float stepX = candidate.width * 0.58f + CollisionPaddingPx;

            // Zero-alloc 4-direction nudge probes
            if (TryShifted(ref candidate, 0f, -stepY, safeViewport)) return true;
            if (TryShifted(ref candidate, stepX, -stepY * 0.4f, safeViewport)) return true;
            if (TryShifted(ref candidate, -stepX, -stepY * 0.4f, safeViewport)) return true;
            if (TryShifted(ref candidate, 0f, stepY, safeViewport)) return true;

            return false;
        }

        private bool TryShifted(ref Rect candidate, float dx, float dy, Rect safeViewport)
        {
            Rect shifted = new Rect(candidate.x + dx, candidate.y + dy, candidate.width, candidate.height);
            if (IsPlacementFree(shifted, safeViewport))
            {
                candidate = shifted;
                return true;
            }
            return false;
        }

        private bool IsPlacementFree(Rect rect, Rect safeViewport)
        {
            if (rect.xMin < safeViewport.xMin || rect.xMax > safeViewport.xMax
                || rect.yMin < safeViewport.yMin || rect.yMax > safeViewport.yMax)
            {
                return false;
            }

            int exCount = _hudExclusionRects.Count;
            for (int i = 0; i < exCount; i++)
            {
                if (rect.Overlaps(_hudExclusionRects[i]))
                {
                    return false;
                }
            }

            int placedCount = _placedRects.Count;
            for (int i = 0; i < placedCount; i++)
            {
                if (rect.Overlaps(_placedRects[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private static int CompareCandidates(ProjectedCandidate a, ProjectedCandidate b)
        {
            int cmp = b.SortPriority.CompareTo(a.SortPriority);
            return cmp != 0 ? cmp : a.CenterDistSq.CompareTo(b.CenterDistSq);
        }

        private static float ResolveMarkerAlpha(
            WorldMarkerData marker,
            float zoom01,
            float zoneAlpha,
            float plaqueAlpha,
            float bubbleAlpha,
            float centerDistSq)
        {
            float focusFade = Mathf.Lerp(1f, 0.72f, Mathf.InverseLerp(0.06f, 0.28f, centerDistSq));

            if (marker.IsHighlighted || marker.IsSelectedAgent)
            {
                return 0.98f;
            }

            switch (marker.Kind)
            {
                case WorldMarkerKind.ZoneAnchor:
                    return zoneAlpha;
                case WorldMarkerKind.RoomPlaque:
                    return plaqueAlpha * focusFade;
                case WorldMarkerKind.DialogueBubble:
                    return bubbleAlpha * focusFade;
                case WorldMarkerKind.CallBell:
                case WorldMarkerKind.RtcAlert:
                    return Mathf.Lerp(0.84f, 0.96f, zoom01);
                case WorldMarkerKind.ProactiveRound:
                    return Mathf.Lerp(0.75f, 0.92f, zoom01) * focusFade;
                default:
                    return plaqueAlpha;
            }
        }

        private static int ComputeSortPriority(WorldMarkerData marker, float distSq)
        {
            if (marker.IsHighlighted) return 120;
            if (marker.IsSelectedAgent) return 110;

            int basePri = marker.Priority;
            switch (marker.Kind)
            {
                case WorldMarkerKind.CallBell:
                case WorldMarkerKind.RtcAlert:
                    basePri = Math.Max(basePri, 90);
                    break;
                case WorldMarkerKind.DialogueBubble:
                    basePri = Math.Max(basePri, 72);
                    break;
                case WorldMarkerKind.ZoneAnchor:
                    basePri = Math.Max(basePri, 60);
                    break;
                case WorldMarkerKind.ProactiveRound:
                    basePri = Math.Max(basePri, 48);
                    break;
                default:
                    basePri = Math.Max(basePri, 36);
                    break;
            }

            int centerBonus = distSq < 0.04f ? 4 : (distSq < 0.12f ? 2 : 0);
            return basePri + centerBonus;
        }

        private static float EstimatePillWidth(VisualElement el, string text, float minW, float maxW)
        {
            if (el != null && !float.IsNaN(el.resolvedStyle.width) && el.resolvedStyle.width > 12f)
            {
                return Mathf.Clamp(el.resolvedStyle.width, minW, maxW);
            }

            int len = string.IsNullOrEmpty(text) ? 2 : text.Length;
            return Mathf.Clamp(18f + len * 9.5f, minW, maxW);
        }

        private static float EstimateElementHeight(VisualElement el, float fallback)
        {
            if (el != null && !float.IsNaN(el.resolvedStyle.height) && el.resolvedStyle.height > 10f)
            {
                return el.resolvedStyle.height;
            }
            return fallback;
        }

        private static Rect ExpandRect(Rect r, float pad)
        {
            return new Rect(r.x - pad, r.y - pad, r.width + pad * 2f, r.height + pad * 2f);
        }

        private static bool RectApproxEqual(Rect a, Rect b)
        {
            return Mathf.Abs(a.x - b.x) < 0.5f
                && Mathf.Abs(a.y - b.y) < 0.5f
                && Mathf.Abs(a.width - b.width) < 0.5f
                && Mathf.Abs(a.height - b.height) < 0.5f;
        }

        private void EnsureZoneAnchorSlot(int index)
        {
            while (_zoneAnchorPool.Count <= index)
            {
                Label lbl = new Label();
                lbl.AddToClassList("qh-zone-anchor");
                lbl.pickingMode = PickingMode.Ignore;
                lbl.usageHints = UsageHints.DynamicTransform;
                lbl.style.left = 0f;
                lbl.style.top = 0f;
                lbl.style.display = DisplayStyle.None;
                _layer.Add(lbl);
                _zoneAnchorPool.Add(new LabelSlot { Element = lbl, LastAlpha = 1f, LastFlags = 255 });
            }
        }

        private void EnsurePlaqueSlot(int index)
        {
            while (_plaquePool.Count <= index)
            {
                Label lbl = new Label();
                lbl.AddToClassList("qh-room-plaque");
                lbl.pickingMode = PickingMode.Ignore;
                lbl.usageHints = UsageHints.DynamicTransform;
                lbl.style.left = 0f;
                lbl.style.top = 0f;
                lbl.style.display = DisplayStyle.None;
                _layer.Add(lbl);
                _plaquePool.Add(new LabelSlot { Element = lbl, LastAlpha = 1f, LastFlags = 255 });
            }
        }

        private void EnsureBubbleSlot(int index)
        {
            while (_bubblePool.Count <= index)
            {
                VisualElement box = new VisualElement();
                box.AddToClassList("qh-overhead-bubble");
                box.pickingMode = PickingMode.Ignore;
                box.usageHints = UsageHints.DynamicTransform;
                box.style.left = 0f;
                box.style.top = 0f;
                box.style.display = DisplayStyle.None;

                Label tag = new Label { name = "tag" };
                tag.AddToClassList("qh-overhead-bubble-tag");
                tag.pickingMode = PickingMode.Ignore;

                Label body = new Label { name = "body" };
                body.AddToClassList("qh-overhead-bubble-text");
                body.pickingMode = PickingMode.Ignore;

                box.Add(tag);
                box.Add(body);
                _layer.Add(box);
                _bubblePool.Add(new BubbleSlot
                {
                    Root = box,
                    Tag = tag,
                    Body = body,
                    LastAlpha = 1f,
                    LastFlags = 255
                });
            }
        }

        private void EnsureBadgeSlot(int index)
        {
            while (_badgePool.Count <= index)
            {
                Label badge = new Label();
                badge.AddToClassList("qh-micro-badge");
                badge.pickingMode = PickingMode.Ignore;
                badge.usageHints = UsageHints.DynamicTransform;
                badge.style.left = 0f;
                badge.style.top = 0f;
                badge.style.display = DisplayStyle.None;
                _layer.Add(badge);
                _badgePool.Add(new LabelSlot
                {
                    Element = badge,
                    LastAlpha = 1f,
                    LastFlags = 255,
                    LastKind = (WorldMarkerKind)255
                });
            }
        }

        private static void HideUnusedLabels(List<LabelSlot> pool, int usedCount)
        {
            int count = pool.Count;
            for (int i = usedCount; i < count; i++)
            {
                LabelSlot slot = pool[i];
                if (slot.Visible)
                {
                    slot.Element.style.display = DisplayStyle.None;
                    slot.Visible = false;
                    pool[i] = slot;
                }
            }
        }

        private static void HideUnusedBubbles(List<BubbleSlot> pool, int usedCount)
        {
            int count = pool.Count;
            for (int i = usedCount; i < count; i++)
            {
                BubbleSlot slot = pool[i];
                if (slot.Visible)
                {
                    slot.Root.style.display = DisplayStyle.None;
                    slot.Visible = false;
                    pool[i] = slot;
                }
            }
        }

        private static string Truncate(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            string clean = text.Replace("\n", " ").Replace("\r", "").Trim();
            return clean.Length <= maxChars ? clean : clean.Substring(0, maxChars - 1) + "…";
        }
    }
}
