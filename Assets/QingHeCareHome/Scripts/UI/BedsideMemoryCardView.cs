using System;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Tactile warm-paper Bedside Memory Cue Card view (#FAF6EC + Sage/Terracotta rule)
    /// displaying preferred name, biographical anchors, soothing topics, taboos, care preferences,
    /// and V3.5 poetic single-line Past-Life City Landmark echo with focus trigger.
    /// </summary>
    public sealed class BedsideMemoryCardView : VisualElement
    {
        public event Action<PastLifeLandmarkViewModel> OnPastLifeLandmarkFocusRequested;

        private readonly VisualElement _cardFrame;
        private readonly Label _titleLabel;
        private readonly Label _litBadge;
        private readonly Label _preferredNameVal;
        private readonly Label _bioAnchorsVal;
        private readonly Label _soothingTopicsVal;
        private readonly Label _taboosVal;
        private readonly Label _preferencesVal;
        private readonly Button _landmarkStrip;
        private readonly Label _landmarkEchoLabel;

        private PastLifeLandmarkViewModel _activeLandmark;

        public BedsideMemoryCardView()
        {
            style.flexDirection = FlexDirection.Column;
            style.width = new Length(100f, LengthUnit.Percent);

            _cardFrame = new VisualElement();
            _cardFrame.AddToClassList("qh-memory-card");
            Add(_cardFrame);

            VisualElement header = new VisualElement();
            header.AddToClassList("qh-memory-card-header");

            _titleLabel = new Label("床头记忆提示卡");
            _titleLabel.AddToClassList("qh-label-section");
            _titleLabel.style.color = SwissPaperPalette.InkPrimary;
            _titleLabel.style.whiteSpace = WhiteSpace.Normal;

            _litBadge = new Label("● 正在照护引用");
            _litBadge.AddToClassList("qh-memory-lit-tag");

            header.Add(_titleLabel);
            header.Add(_litBadge);
            _cardFrame.Add(header);

            _preferredNameVal = AddField("偏好称呼", false, false);
            _bioAnchorsVal = AddField("生平锚点", false, false);
            _soothingTopicsVal = AddField("安抚话题", false, false);
            _taboosVal = AddField("沟通禁忌", true, false);
            _preferencesVal = AddField("日常照护偏好", false, true);

            // V3.5 Poetic Single-Line Past-Life City Landmark Echo Strip
            _landmarkStrip = new Button(() =>
            {
                if (_activeLandmark != null)
                {
                    OnPastLifeLandmarkFocusRequested?.Invoke(_activeLandmark);
                }
            });
            _landmarkStrip.AddToClassList("qh-landmark-strip");
            _landmarkStrip.AddToClassList("qh-landmark-strip--card");
            _landmarkStrip.style.display = DisplayStyle.None;

            VisualElement lmLeft = new VisualElement();
            lmLeft.AddToClassList("qh-landmark-left");
            lmLeft.pickingMode = PickingMode.Ignore;

            PaperCraftIconElement lmIcon = new PaperCraftIconElement(PaperCraftIconKind.CityLandmark, 13f, SwissPaperPalette.AccentKiln, 1.45f);
            lmIcon.style.marginRight = 5f;

            _landmarkEchoLabel = new Label("城市旧日印记 · —");
            _landmarkEchoLabel.AddToClassList("qh-landmark-text");
            _landmarkEchoLabel.pickingMode = PickingMode.Ignore;

            lmLeft.Add(lmIcon);
            lmLeft.Add(_landmarkEchoLabel);

            Label lmAction = new Label("望向地标 →");
            lmAction.AddToClassList("qh-landmark-action");
            lmAction.pickingMode = PickingMode.Ignore;

            _landmarkStrip.Add(lmLeft);
            _landmarkStrip.Add(lmAction);
            _cardFrame.Add(_landmarkStrip);
        }

        public void Bind(
            BedsideCueCardData card,
            bool isStaffMember,
            PastLifeLandmarkViewModel landmark = null,
            bool showLandmarkStrip = true)
        {
            if (card == null)
            {
                _activeLandmark = null;
                _landmarkStrip.style.display = DisplayStyle.None;
                style.display = DisplayStyle.None;
                return;
            }

            style.display = DisplayStyle.Flex;
            string cardCode = string.IsNullOrEmpty(card.MemoryCardId) ? "MEM" : card.MemoryCardId;
            _titleLabel.text = isStaffMember
                ? $"当前查阅床头卡 · {cardCode}"
                : $"床头记忆提示卡 · {cardCode}";

            _cardFrame.EnableInClassList("qh-memory-card--lit", card.IsCurrentlyLit);
            _litBadge.EnableInClassList("qh-memory-lit-tag--active", card.IsCurrentlyLit);

            _preferredNameVal.text = SafeText(card.PreferredName);
            _bioAnchorsVal.text = JoinItems(card.BiographicalAnchors);
            _soothingTopicsVal.text = JoinItems(card.SoothingTopics);
            _taboosVal.text = JoinItems(card.CommunicationTaboos);
            _preferencesVal.text = SafeText(card.CarePreferences);

            PastLifeLandmarkViewModel resolved = landmark ?? card.PastLifeLandmark;
            _activeLandmark = resolved;
            bool hasEcho = showLandmarkStrip && resolved != null && !string.IsNullOrWhiteSpace(resolved.EchoLineZh);
            _landmarkStrip.style.display = hasEcho ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasEcho)
            {
                _landmarkEchoLabel.text = resolved.EchoLineZh;
            }
        }

        private Label AddField(string keyText, bool isTaboo, bool isLast)
        {
            VisualElement field = new VisualElement();
            field.AddToClassList("qh-memory-field");
            if (isLast)
            {
                field.AddToClassList("qh-memory-field--last");
            }

            Label key = new Label(keyText);
            key.AddToClassList("qh-memory-key");
            field.Add(key);

            Label val = new Label("—");
            val.AddToClassList(isTaboo ? "qh-memory-taboo" : "qh-memory-val");

            if (isTaboo)
            {
                VisualElement box = new VisualElement();
                box.AddToClassList("qh-memory-taboo-box");
                box.Add(val);
                field.Add(box);
            }
            else
            {
                field.Add(val);
            }

            _cardFrame.Add(field);
            return val;
        }

        private static string JoinItems(string[] items)
        {
            if (items == null || items.Length == 0)
            {
                return "—";
            }

            return string.Join(" · ", items);
        }

        private static string SafeText(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "—" : value;
        }
    }
}
