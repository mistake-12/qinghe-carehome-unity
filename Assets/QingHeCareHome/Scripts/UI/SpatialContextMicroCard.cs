using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Delicate floating Swiss x Washi contextual action micro-card anchored near a clicked
    /// resident or single suite (Follow Camera / Inspect Bedside Memory Card / View Qoder Dream /
    /// Cut to Floor Elevation / Full Profile).
    /// </summary>
    public sealed class SpatialContextMicroCard
    {
        public event Action<SpatialContextTarget> OnFollowCameraClicked;
        public event Action<SpatialContextTarget> OnInspectMemoryCardClicked;
        public event Action<SpatialContextTarget> OnViewDreamEvolutionClicked;
        public event Action<SpatialContextTarget> OnCutToFloorClicked;
        public event Action<SpatialContextTarget> OnOpenFullProfileClicked;
        public event Action OnClosed;

        private readonly VisualElement _layer;
        private readonly VisualElement _card;
        private readonly Label _titleLabel;
        private readonly Label _subtitleLabel;
        private readonly Button _btnFollow;
        private readonly Label _lblFollow;
        private readonly Button _btnMemoryCard;
        private readonly Button _btnDream;
        private readonly Button _btnCutFloor;
        private readonly Button _btnFullProfile;

        private SpatialContextTarget _target;
        private bool _isOpen;
        private Rect _lastPlacedRect;
        private bool _hasLastTranslate;
        private float _lastTranslateX;
        private float _lastTranslateY;
        private bool _isHiddenBehindCamera;

        public bool IsOpen => _isOpen;
        public VisualElement CardElement => _card;
        public SpatialContextTarget ActiveTarget => _target;
        public Rect LastPlacedRect => _lastPlacedRect;

        public SpatialContextMicroCard(VisualElement hostLayer)
        {
            _layer = hostLayer;
            if (_layer != null)
            {
                _layer.pickingMode = PickingMode.Ignore;
            }

            _card = new VisualElement { name = "spatial-context-card" };
            _card.AddToClassList("qh-paper-surface");
            _card.AddToClassList("qh-context-card");
            _card.pickingMode = PickingMode.Position;
            _card.usageHints = UsageHints.DynamicTransform;
            _card.style.left = 0f;
            _card.style.top = 0f;
            _card.style.display = DisplayStyle.None;

            // Header row
            VisualElement header = new VisualElement();
            header.AddToClassList("qh-context-header");

            VisualElement titles = new VisualElement();
            titles.style.flexDirection = FlexDirection.Column;
            titles.style.flexGrow = 1f;
            titles.style.minWidth = 0f;

            _titleLabel = new Label("张阿姨");
            _titleLabel.AddToClassList("qh-context-title");

            _subtitleLabel = new Label("1F · R105 单间套房");
            _subtitleLabel.AddToClassList("qh-context-subtitle");

            titles.Add(_titleLabel);
            titles.Add(_subtitleLabel);

            Button btnClose = new Button(() => Close(true)) { text = "×" };
            btnClose.AddToClassList("qh-btn-ghost");
            btnClose.AddToClassList("qh-context-close");

            header.Add(titles);
            header.Add(btnClose);
            _card.Add(header);

            // 2x2 artisanal icon action grid
            VisualElement grid = new VisualElement();
            grid.AddToClassList("qh-context-action-grid");

            _btnFollow = CreateActionPill(PaperCraftIconKind.FollowEye, "跟随视角", SwissPaperPalette.AccentSage, out _lblFollow);
            _btnFollow.clicked += () => { if (_target != null) OnFollowCameraClicked?.Invoke(_target); };

            _btnMemoryCard = CreateActionPill(PaperCraftIconKind.MemoryCard, "床头记忆卡", SwissPaperPalette.AccentAmber, out _);
            _btnMemoryCard.clicked += () => { if (_target != null) OnInspectMemoryCardClicked?.Invoke(_target); };

            _btnDream = CreateActionPill(PaperCraftIconKind.DreamLantern, "织梦演进", SwissPaperPalette.AccentSlate, out _);
            _btnDream.clicked += () => { if (_target != null) OnViewDreamEvolutionClicked?.Invoke(_target); };

            _btnCutFloor = CreateActionPill(PaperCraftIconKind.FloorCutaway, "切至此层", SwissPaperPalette.InkPrimary, out _);
            _btnCutFloor.clicked += () => { if (_target != null) OnCutToFloorClicked?.Invoke(_target); };

            grid.Add(_btnFollow);
            grid.Add(_btnMemoryCard);
            grid.Add(_btnDream);
            grid.Add(_btnCutFloor);
            _card.Add(grid);

            _btnFullProfile = new Button(() =>
            {
                if (_target != null)
                {
                    OnOpenFullProfileClicked?.Invoke(_target);
                }
            })
            { text = "展开完整档案 →" };
            _btnFullProfile.AddToClassList("qh-context-profile-btn");
            _card.Add(_btnFullProfile);

            _layer?.Add(_card);
        }

        public void Show(SpatialContextTarget target)
        {
            if (target == null)
            {
                Close(false);
                return;
            }

            _target = target;
            _isOpen = true;
            _titleLabel.text = string.IsNullOrEmpty(target.DisplayName) ? target.TargetId : target.DisplayName;
            _subtitleLabel.text = string.IsNullOrEmpty(target.SubtitleZh)
                ? $"{target.FloorIndex + 1}F · {target.RoomId}"
                : target.SubtitleZh;

            if (_lblFollow != null)
            {
                _lblFollow.text = target.IsAgent ? "跟随视角" : "聚焦套房";
            }

            _btnMemoryCard.SetEnabled(target.HasCueCard || target.IsAgent);
            _btnDream.SetEnabled(target.IsAgent);
            _btnFullProfile.style.display = target.IsAgent ? DisplayStyle.Flex : DisplayStyle.None;

            _card.style.display = DisplayStyle.Flex;
            _card.EnableInClassList("qh-context-card--open", true);
            _hasLastTranslate = false;
            _isHiddenBehindCamera = false;
        }

        public void Close(bool notify = true)
        {
            if (!_isOpen)
            {
                return;
            }

            _isOpen = false;
            _target = null;
            _lastPlacedRect = Rect.zero;
            _hasLastTranslate = false;
            _isHiddenBehindCamera = false;
            _card.EnableInClassList("qh-context-card--open", false);
            _card.style.display = DisplayStyle.None;
            if (notify)
            {
                OnClosed?.Invoke();
            }
        }

        public void UpdateProjection(Camera worldCamera, Func<int, Vector3> floorOffsetProvider, IReadOnlyList<Rect> hudExclusionRects)
        {
            if (!_isOpen || _target == null || _layer == null || worldCamera == null)
            {
                return;
            }

            Rect layerRect = _layer.worldBound;
            if (layerRect.width < 20f || layerRect.height < 20f)
            {
                return;
            }

            Vector3 worldPos = _target.WorldPosition;
            if (_target.FollowTransform != null && _target.FollowTransform.gameObject.activeInHierarchy)
            {
                worldPos = _target.FollowTransform.position + Vector3.up * _target.HeightOffset;
            }
            else if (floorOffsetProvider != null && _target.FloorIndex >= 0)
            {
                worldPos += floorOffsetProvider(_target.FloorIndex);
            }

            Vector3 vp = worldCamera.WorldToViewportPoint(worldPos);
            if (vp.z < 0f)
            {
                if (!_isHiddenBehindCamera)
                {
                    _card.style.display = DisplayStyle.None;
                    _isHiddenBehindCamera = true;
                }
                _lastPlacedRect = Rect.zero;
                return;
            }

            if (_isHiddenBehindCamera)
            {
                _card.style.display = DisplayStyle.Flex;
                _isHiddenBehindCamera = false;
            }
            float panelX = vp.x * layerRect.width;
            float panelY = (1f - vp.y) * layerRect.height;

            float cardW = !float.IsNaN(_card.resolvedStyle.width) && _card.resolvedStyle.width > 40f ? _card.resolvedStyle.width : 234f;
            float cardH = !float.IsNaN(_card.resolvedStyle.height) && _card.resolvedStyle.height > 40f ? _card.resolvedStyle.height : 156f;

            // Place cleanly beside the selected resident/suite without crowding overhead speech bubbles or HUD margins
            float x = panelX + 38f;
            float y = panelY - cardH * 0.32f;
            if (x + cardW > layerRect.width - 20f)
            {
                x = panelX - cardW - 38f;
            }

            x = Mathf.Clamp(x, 204f, Mathf.Max(204f, layerRect.width - cardW - 20f));
            y = Mathf.Clamp(y, 74f, Mathf.Max(74f, layerRect.height - cardH - 96f));

            // Respect active drawer/popover rects softly if overlapping
            if (hudExclusionRects != null)
            {
                Rect candidate = new Rect(x, y, cardW, cardH);
                for (int i = 0; i < hudExclusionRects.Count; i++)
                {
                    Rect ex = hudExclusionRects[i];
                    if (ex.width > 200f && candidate.Overlaps(ex) && ex.x > layerRect.width * 0.5f)
                    {
                        x = Mathf.Max(204f, ex.x - cardW - 14f);
                        candidate.x = x;
                    }
                }
            }

            if (!_hasLastTranslate
                || Mathf.Abs(x - _lastTranslateX) >= 0.5f
                || Mathf.Abs(y - _lastTranslateY) >= 0.5f)
            {
                _card.style.translate = new StyleTranslate(new Translate(
                    new Length(x, LengthUnit.Pixel),
                    new Length(y, LengthUnit.Pixel),
                    0f));
                _lastTranslateX = x;
                _lastTranslateY = y;
                _hasLastTranslate = true;
            }
            _lastPlacedRect = new Rect(x, y, cardW, cardH);
        }

        private static Button CreateActionPill(
            PaperCraftIconKind iconKind,
            string labelText,
            Color tint,
            out Label textLabel)
        {
            Button btn = new Button();
            btn.AddToClassList("qh-context-action-btn");

            PaperCraftIconElement icon = new PaperCraftIconElement(iconKind, 14f, tint, 1.45f);
            icon.style.marginRight = 5f;

            textLabel = new Label(labelText);
            textLabel.AddToClassList("qh-context-action-label");
            textLabel.pickingMode = PickingMode.Ignore;

            btn.Add(icon);
            btn.Add(textLabel);
            return btn;
        }
    }
}
