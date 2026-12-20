using System;
using System.Collections.Generic;
using QingHeCareHome.Core;
using QingHeCareHome.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// V4.5 "走进青禾" Storybook Cinematic Roleplay & Multi-Turn Branching Dialogue Overlay Controller.
    ///
    /// Craftsmanship & 0-GC Guarantees:
    /// - Warm Washi Paper Craft x Gouache aesthetic (Florence / What Remains of Edith Finch / Monument Valley).
    /// - Anchors multi-turn branching dialogue strictly in the lower 30%-35% band so 65%+ upper-center
    ///   viewport stays unobstructed for elder micro-expressions, canal watercolor ripples & lit landmarks.
    /// - Minimalist breathing center reticle + context action callout + spatial zone capsule.
    /// - All choice cards, turn dots, and feedback ribbons are pre-built and pooled (0 DOM churn, 0 B/frame GC).
    /// </summary>
    public sealed class EmbodiedRoleplayOverlayController
    {
        private const int MaxChoiceCards = 3;
        private const int MaxTurnDots = 4;

        // Legacy & Core Events (100% backward compatible)
        public event Action<HudRoleplayRole> OnRoleSelected;
        public event Action OnExitRoleplayClicked;
        public event Action<string, HudDialogueStyle, string> OnDialogueChoiceSelected;
        public event Action OnInspectMemoryCardClicked;
        public event Action OnOpenDialogueModalClicked;
        public event Action<string, PastLifeLandmarkViewModel> OnPastLifeLandmarkFocusRequested;

        // V4.5 Multi-Turn Dialogue & Roam Interaction Events
        public event Action<int> OnBranchOptionSelected;
        public event Action OnDialogueSessionCloseRequested;
        public event Action OnPrimaryReticleInteractClicked;
        public event Action OnSecondaryReticleInteractClicked;
        public event Action<int> OnElevatorFloorRequested;
        public event Action<bool> OnDialogueVisibilityChanged;

        private struct ChoiceCardSlot
        {
            public Button Button;
            public Label KeycapLabel;
            public Label EthicsTagLabel;
            public Label SparkLabel;
            public Label TitleLabel;
            public Label PreviewLabel;
        }

        private readonly VisualElement _rootLayer;

        // 1. Top-Center Role Switcher Ribbon & Spatial Zone Capsule
        private readonly VisualElement _roleRibbon;
        private readonly Button _btnCaregiver;
        private readonly Button _btnFamily;
        private readonly Button _btnWheelchair;

        private readonly VisualElement _zoneCapsule;
        private readonly Label _zoneCapsuleMainLabel;
        private readonly Label _zoneCapsuleStatusLabel;

        // 2. Center Breathing Reticle & Context Action Float Callout
        private readonly VisualElement _reticleLayer;
        private readonly VisualElement _reticleRing;
        private readonly VisualElement _reticleDot;
        private readonly VisualElement _reticleCallout;
        private readonly Label _reticleTargetName;
        private readonly Label _reticleTargetSub;
        private readonly Button _btnReticlePrimary;
        private readonly Label _lblReticlePrimaryKey;
        private readonly Label _lblReticlePrimaryAction;
        private readonly Button _btnReticleSecondary;
        private readonly Label _lblReticleSecondaryKey;
        private readonly Label _lblReticleSecondaryAction;
        private readonly VisualElement _elevatorFloorRow;
        private readonly Button[] _elevatorFloorBtns = new Button[4];

        // 3. Compact Bottom Whisper Bar (Roleplay Roam Guide)
        private readonly VisualElement _empathyBanner;
        private readonly Label _empathyBannerTitle;
        private readonly Label _empathyBannerText;

        // 4. Legacy Nearby Prompt Bar (fallback when V4.5 ReticleHint is not active)
        private readonly VisualElement _interactPromptBar;
        private readonly Label _interactPromptText;
        private readonly Button _btnPromptCard;
        private readonly Button _btnPromptTalk;

        // 5. Tactile Bedside Memory Card Modal (usable in Diorama & Roleplay)
        private readonly VisualElement _cardModalBackdrop;
        private readonly VisualElement _cardModalPanel;
        private readonly Label _cardModalSubtitle;
        private readonly BedsideMemoryCardView _modalMemoryCardView;
        private readonly Button _btnCardStartTalk;

        // 6. V4.5 Storybook Cinematic Multi-Turn Branching Dialogue Stage (Lower 30%-35% Band)
        private readonly VisualElement _storyStage;
        private readonly Label _storyResidentName;
        private readonly Label _storyRoomTag;
        private readonly Label _storyCognitiveBadge;
        private readonly Label _storyActivityTag;
        private readonly Button _btnStoryLandmarkPill;
        private readonly Label _lblStoryLandmarkText;
        private readonly VisualElement[] _turnDots = new VisualElement[MaxTurnDots];
        private readonly Label _storyTurnLabel;

        private readonly VisualElement _storyCueStrip;
        private readonly Label _storyCueText;
        private readonly Label _storyCueTabooBadge;
        private readonly Button _btnStoryCueOpenFull;

        private readonly Label _storyContextCue;
        private readonly Label _storyElderLine;
        private readonly Label _storyEmotionMetrics;

        private readonly VisualElement _storyChoicesRow;
        private readonly ChoiceCardSlot[] _choiceSlots = new ChoiceCardSlot[MaxChoiceCards];

        private readonly VisualElement _storyCompleteFooter;
        private readonly Label _storyCompleteNote;
        private readonly Button _btnStoryCompleteLandmark;
        private readonly Button _btnStoryCompleteClose;

        // 7. Legacy 2-Choice Caregiver Dialogue Modal (kept for full compatibility)
        private readonly VisualElement _dialogueModal;
        private readonly Label _dialogueResidentTitle;
        private readonly Label _dialogueResidentState;
        private readonly Button _btnChoiceRushed;
        private readonly Label _lblChoiceRushedSub;
        private readonly Button _btnChoiceWarm;
        private readonly Label _lblChoiceWarmSub;

        // 8. Instant Empathy Ripple & World-Feedback Ribbon Toast
        private readonly VisualElement _feedbackToast;
        private readonly Label _feedbackReplyLabel;
        private readonly Label _feedbackDeltaLabel;
        private readonly Label _feedbackWorldLabel;

        // Runtime State
        private bool _isActive;
        private HudRoleplayRole _activeRole = HudRoleplayRole.Caregiver;
        private RoleplayPromptViewModel _currentPrompt;
        private RoleplayReticleHint _currentReticleHint;
        private DialogueSessionSnapshot _activeSession;
        private bool _isStoryDialogueOpen;
        private string _modalResidentAgentId;
        private float _feedbackHideTime = -1f;

        // Cached dirty-check values for zero-GC updates
        private string _lastZoneMainText;
        private string _lastZoneStatusText;
        private bool _lastReticleTargeted;
        private RoleplayInteractKind _lastReticleKind;

        public bool IsActive => _isActive;
        public bool IsDialogueSessionOpen => _isStoryDialogueOpen;
        public bool IsAnyModalOpen =>
            _isStoryDialogueOpen
            || (_cardModalBackdrop != null && _cardModalBackdrop.style.display == DisplayStyle.Flex)
            || (_dialogueModal != null && _dialogueModal.style.display == DisplayStyle.Flex);

        public EmbodiedRoleplayOverlayController(VisualElement hostLayer)
        {
            _rootLayer = hostLayer;
            if (_rootLayer != null)
            {
                _rootLayer.pickingMode = PickingMode.Ignore;
            }

            // 1. Floating Top-Center Role Switcher Ribbon
            _roleRibbon = new VisualElement { name = "roleplay-ribbon" };
            _roleRibbon.AddToClassList("qh-paper-surface");
            _roleRibbon.AddToClassList("qh-roleplay-ribbon");
            _roleRibbon.pickingMode = PickingMode.Position;
            _roleRibbon.usageHints = UsageHints.GroupTransform;
            _roleRibbon.style.display = DisplayStyle.None;

            Label badge = new Label("走进青禾 · 沉浸漫游");
            badge.AddToClassList("qh-roleplay-badge");
            _roleRibbon.Add(badge);

            VisualElement roleWell = new VisualElement();
            roleWell.AddToClassList("qh-segment-well");
            roleWell.style.marginRight = 8f;

            _btnCaregiver = CreateRoleBtn(PaperCraftIconKind.CaregiverWalk, "一线护工", HudRoleplayRole.Caregiver, false);
            _btnFamily = CreateRoleBtn(PaperCraftIconKind.VisitingFamily, "探访家属", HudRoleplayRole.VisitingFamily, false);
            _btnWheelchair = CreateRoleBtn(PaperCraftIconKind.Wheelchair, "轮椅共情", HudRoleplayRole.ResidentWheelchair, true);
            roleWell.Add(_btnCaregiver);
            roleWell.Add(_btnFamily);
            roleWell.Add(_btnWheelchair);
            _roleRibbon.Add(roleWell);

            Button btnExit = new Button(() => OnExitRoleplayClicked?.Invoke()) { text = "返回鸟瞰 (ESC)" };
            btnExit.AddToClassList("qh-btn-outline");
            btnExit.AddToClassList("qh-roleplay-exit-btn");
            _roleRibbon.Add(btnExit);
            _rootLayer?.Add(_roleRibbon);

            // 1B. Minimalist Spatial Zone Capsule (sits gently beneath Role Ribbon)
            _zoneCapsule = new VisualElement { name = "roleplay-zone-capsule" };
            _zoneCapsule.AddToClassList("qh-paper-surface");
            _zoneCapsule.AddToClassList("qh-zone-capsule");
            _zoneCapsule.pickingMode = PickingMode.Ignore;
            _zoneCapsule.usageHints = UsageHints.GroupTransform;
            _zoneCapsule.style.display = DisplayStyle.None;

            _zoneCapsuleMainLabel = new Label("◆ 1F · 迎宾大堂");
            _zoneCapsuleMainLabel.AddToClassList("qh-zone-capsule-main");
            _zoneCapsuleMainLabel.pickingMode = PickingMode.Ignore;

            _zoneCapsuleStatusLabel = new Label(string.Empty);
            _zoneCapsuleStatusLabel.AddToClassList("qh-zone-capsule-status");
            _zoneCapsuleStatusLabel.pickingMode = PickingMode.Ignore;
            _zoneCapsuleStatusLabel.style.display = DisplayStyle.None;

            _zoneCapsule.Add(_zoneCapsuleMainLabel);
            _zoneCapsule.Add(_zoneCapsuleStatusLabel);
            _rootLayer?.Add(_zoneCapsule);

            // 2. Center Breathing Reticle & Context Action Float Callout
            _reticleLayer = new VisualElement { name = "roleplay-reticle-layer" };
            _reticleLayer.AddToClassList("qh-reticle-layer");
            _reticleLayer.pickingMode = PickingMode.Ignore;
            _reticleLayer.style.display = DisplayStyle.None;

            VisualElement reticleAnchor = new VisualElement { name = "roleplay-reticle-anchor" };
            reticleAnchor.AddToClassList("qh-reticle-anchor");
            reticleAnchor.pickingMode = PickingMode.Ignore;

            _reticleRing = new VisualElement { name = "roleplay-reticle-ring" };
            _reticleRing.AddToClassList("qh-reticle-ring");
            _reticleRing.pickingMode = PickingMode.Ignore;

            _reticleDot = new VisualElement { name = "roleplay-reticle-dot" };
            _reticleDot.AddToClassList("qh-reticle-dot");
            _reticleDot.pickingMode = PickingMode.Ignore;

            _reticleRing.Add(_reticleDot);
            reticleAnchor.Add(_reticleRing);

            // Context Callout floating right-below reticle
            _reticleCallout = new VisualElement { name = "roleplay-reticle-callout" };
            _reticleCallout.AddToClassList("qh-paper-surface");
            _reticleCallout.AddToClassList("qh-reticle-callout");
            _reticleCallout.pickingMode = PickingMode.Position;
            _reticleCallout.usageHints = UsageHints.GroupTransform;
            _reticleCallout.style.display = DisplayStyle.None;

            _reticleTargetName = new Label("张阿姨 · R105");
            _reticleTargetName.AddToClassList("qh-reticle-target-name");
            _reticleTargetName.pickingMode = PickingMode.Ignore;

            _reticleTargetSub = new Label("认知完好 · 窗边小憩");
            _reticleTargetSub.AddToClassList("qh-reticle-target-sub");
            _reticleTargetSub.pickingMode = PickingMode.Ignore;

            VisualElement actionsRow = new VisualElement();
            actionsRow.AddToClassList("qh-reticle-actions-row");

            _btnReticlePrimary = CreateKeycapActionBtn("E", "轻声交谈", true, out _lblReticlePrimaryKey, out _lblReticlePrimaryAction);
            _btnReticlePrimary.clicked += () => OnPrimaryReticleInteractClicked?.Invoke();

            _btnReticleSecondary = CreateKeycapActionBtn("C", "查阅床头卡", false, out _lblReticleSecondaryKey, out _lblReticleSecondaryAction);
            _btnReticleSecondary.clicked += () => OnSecondaryReticleInteractClicked?.Invoke();

            actionsRow.Add(_btnReticlePrimary);
            actionsRow.Add(_btnReticleSecondary);

            _elevatorFloorRow = new VisualElement();
            _elevatorFloorRow.AddToClassList("qh-reticle-elevator-row");
            _elevatorFloorRow.style.display = DisplayStyle.None;
            for (int f = 0; f < 4; f++)
            {
                int capturedFloor = f;
                Button fBtn = new Button(() => OnElevatorFloorRequested?.Invoke(capturedFloor))
                {
                    text = $"{f + 1}F"
                };
                fBtn.AddToClassList("qh-reticle-floor-btn");
                if (f == 3) fBtn.AddToClassList("qh-reticle-floor-btn--last");
                _elevatorFloorBtns[f] = fBtn;
                _elevatorFloorRow.Add(fBtn);
            }

            _reticleCallout.Add(_reticleTargetName);
            _reticleCallout.Add(_reticleTargetSub);
            _reticleCallout.Add(actionsRow);
            _reticleCallout.Add(_elevatorFloorRow);

            reticleAnchor.Add(_reticleCallout);
            _reticleLayer.Add(reticleAnchor);
            _rootLayer?.Add(_reticleLayer);

            // 3. Role Context / Wheelchair Empathy Whisper Banner
            _empathyBanner = new VisualElement { name = "roleplay-empathy-banner" };
            _empathyBanner.AddToClassList("qh-paper-surface");
            _empathyBanner.AddToClassList("qh-roleplay-empathy-banner");
            _empathyBanner.pickingMode = PickingMode.Ignore;
            _empathyBanner.usageHints = UsageHints.GroupTransform;
            _empathyBanner.style.display = DisplayStyle.None;

            _empathyBannerTitle = new Label("一线护工视角 (1.62m) · WASD 漫步 · 右键环视 · E 交互 · F 乘梯");
            _empathyBannerTitle.AddToClassList("qh-roleplay-empathy-title");
            _empathyBannerText = new Label("走近单间套房与庭院园林，借床头记忆线索展开有温度的多轮床旁共情对话。");
            _empathyBannerText.AddToClassList("qh-roleplay-empathy-text");
            _empathyBanner.Add(_empathyBannerTitle);
            _empathyBanner.Add(_empathyBannerText);
            _rootLayer?.Add(_empathyBanner);

            // 4. Legacy Nearby Resident Prompt Bar (shown only if V4.5 ReticleHint has no target)
            _interactPromptBar = new VisualElement { name = "roleplay-interact-bar" };
            _interactPromptBar.AddToClassList("qh-paper-surface");
            _interactPromptBar.AddToClassList("qh-roleplay-interact-bar");
            _interactPromptBar.pickingMode = PickingMode.Position;
            _interactPromptBar.style.display = DisplayStyle.None;

            _interactPromptText = new Label("靠近单间套房 · 张阿姨 (R105)");
            _interactPromptText.AddToClassList("qh-roleplay-interact-text");

            _btnPromptCard = CreateMiniIconBtn(PaperCraftIconKind.MemoryCard, "查阅床头卡", SwissPaperPalette.AccentAmber);
            _btnPromptCard.clicked += () =>
            {
                if (_currentPrompt?.CueCard != null)
                {
                    OpenMemoryCardModal(_currentPrompt.CueCard, _currentPrompt.ResidentName, _currentPrompt.RoomDisplayName, _currentPrompt.ResidentAgentId);
                }
                OnInspectMemoryCardClicked?.Invoke();
            };

            _btnPromptTalk = CreateMiniIconBtn(PaperCraftIconKind.CaregiverWalk, "轻声交谈 (E)", SwissPaperPalette.AccentSage);
            _btnPromptTalk.AddToClassList("qh-roleplay-primary-btn");
            _btnPromptTalk.clicked += () =>
            {
                if (_currentReticleHint != null && _currentReticleHint.PrimaryKind != RoleplayInteractKind.None)
                {
                    OnPrimaryReticleInteractClicked?.Invoke();
                }
                else if (_currentPrompt != null)
                {
                    OpenDialogueChoiceModal(_currentPrompt);
                }
                OnOpenDialogueModalClicked?.Invoke();
            };

            _interactPromptBar.Add(_interactPromptText);
            _interactPromptBar.Add(_btnPromptCard);
            _interactPromptBar.Add(_btnPromptTalk);
            _rootLayer?.Add(_interactPromptBar);

            // 5. Tactile Bedside Memory Card Modal
            _cardModalBackdrop = new VisualElement { name = "memory-card-modal-backdrop" };
            _cardModalBackdrop.AddToClassList("qh-modal-backdrop");
            _cardModalBackdrop.pickingMode = PickingMode.Position;
            _cardModalBackdrop.style.display = DisplayStyle.None;
            _cardModalBackdrop.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.target == _cardModalBackdrop)
                {
                    CloseMemoryCardModal();
                }
            });

            _cardModalPanel = new VisualElement { name = "memory-card-modal-panel" };
            _cardModalPanel.AddToClassList("qh-paper-surface");
            _cardModalPanel.AddToClassList("qh-memory-modal-panel");
            _cardModalPanel.pickingMode = PickingMode.Position;

            VisualElement modalHead = new VisualElement();
            modalHead.AddToClassList("qh-modal-header");

            VisualElement modalHeadLeft = new VisualElement();
            modalHeadLeft.style.flexDirection = FlexDirection.Row;
            modalHeadLeft.style.alignItems = Align.Center;
            PaperCraftIconElement cardIcon = new PaperCraftIconElement(PaperCraftIconKind.MemoryCard, 16f, SwissPaperPalette.AccentAmber, 1.5f);
            cardIcon.style.marginRight = 7f;
            _cardModalSubtitle = new Label("床头记忆提示卡 · 纸质近览");
            _cardModalSubtitle.AddToClassList("qh-modal-title");
            modalHeadLeft.Add(cardIcon);
            modalHeadLeft.Add(_cardModalSubtitle);

            Button btnCloseCard = new Button(CloseMemoryCardModal) { text = "×" };
            btnCloseCard.AddToClassList("qh-btn-ghost");
            btnCloseCard.AddToClassList("qh-close-btn");

            modalHead.Add(modalHeadLeft);
            modalHead.Add(btnCloseCard);
            _cardModalPanel.Add(modalHead);

            _modalMemoryCardView = new BedsideMemoryCardView();
            _modalMemoryCardView.OnPastLifeLandmarkFocusRequested += lm =>
            {
                if (lm != null)
                {
                    CloseMemoryCardModal();
                    OnPastLifeLandmarkFocusRequested?.Invoke(_modalResidentAgentId ?? _currentPrompt?.ResidentAgentId, lm);
                }
            };
            _cardModalPanel.Add(_modalMemoryCardView);

            VisualElement cardFooter = new VisualElement();
            cardFooter.AddToClassList("qh-modal-footer");

            _btnCardStartTalk = new Button(() =>
            {
                CloseMemoryCardModal();
                if (_currentReticleHint != null && _currentReticleHint.PrimaryKind != RoleplayInteractKind.None)
                {
                    OnPrimaryReticleInteractClicked?.Invoke();
                }
                else if (_currentPrompt != null)
                {
                    OpenDialogueChoiceModal(_currentPrompt);
                }
            })
            { text = "借助记忆锚点展开床旁沟通 →" };
            _btnCardStartTalk.AddToClassList("qh-btn-outline");
            _btnCardStartTalk.AddToClassList("qh-roleplay-primary-btn");
            cardFooter.Add(_btnCardStartTalk);
            _cardModalPanel.Add(cardFooter);

            _cardModalBackdrop.Add(_cardModalPanel);
            _rootLayer?.Add(_cardModalBackdrop);

            // 6. V4.5 Storybook Cinematic Multi-Turn Branching Dialogue Stage
            _storyStage = BuildStorybookDialogueStage(
                out _storyResidentName,
                out _storyRoomTag,
                out _storyCognitiveBadge,
                out _storyActivityTag,
                out _btnStoryLandmarkPill,
                out _lblStoryLandmarkText,
                out _storyTurnLabel,
                out _storyCueStrip,
                out _storyCueText,
                out _storyCueTabooBadge,
                out _btnStoryCueOpenFull,
                out _storyContextCue,
                out _storyElderLine,
                out _storyEmotionMetrics,
                out _storyChoicesRow,
                out _storyCompleteFooter,
                out _storyCompleteNote,
                out _btnStoryCompleteLandmark,
                out _btnStoryCompleteClose);
            _rootLayer?.Add(_storyStage);

            // 7. Legacy 2-Choice Caregiver Dialogue Modal
            _dialogueModal = new VisualElement { name = "roleplay-dialogue-modal" };
            _dialogueModal.AddToClassList("qh-paper-surface");
            _dialogueModal.AddToClassList("qh-dialogue-choice-modal");
            _dialogueModal.pickingMode = PickingMode.Position;
            _dialogueModal.style.display = DisplayStyle.None;

            VisualElement dlgHead = new VisualElement();
            dlgHead.AddToClassList("qh-modal-header");

            VisualElement dlgMeta = new VisualElement();
            dlgMeta.style.flexDirection = FlexDirection.Column;
            _dialogueResidentTitle = new Label("床旁互动 · 张阿姨");
            _dialogueResidentTitle.AddToClassList("qh-modal-title");
            _dialogueResidentState = new Label("当前情绪 64% · 照护阻力倾向 0.34");
            _dialogueResidentState.AddToClassList("qh-label-muted");
            dlgMeta.Add(_dialogueResidentTitle);
            dlgMeta.Add(_dialogueResidentState);

            Button btnCloseDlg = new Button(CloseDialogueChoiceModal) { text = "×" };
            btnCloseDlg.AddToClassList("qh-btn-ghost");
            btnCloseDlg.AddToClassList("qh-close-btn");

            dlgHead.Add(dlgMeta);
            dlgHead.Add(btnCloseDlg);
            _dialogueModal.Add(dlgHead);

            VisualElement choicesRow = new VisualElement();
            choicesRow.AddToClassList("qh-dialogue-choices-row");

            _btnChoiceRushed = CreateDialogueChoiceCard(
                "急促催促",
                "“阿姨快一点，后面还有好几位老人等着换洗呢。”",
                false,
                out _lblChoiceRushedSub);
            _btnChoiceRushed.clicked += () => SubmitChoice(HudDialogueStyle.RushedPrompt);

            _btnChoiceWarm = CreateDialogueChoiceCard(
                "放慢节奏聊起往事",
                "“不着急，慢慢来。听说您年轻时在江南织绸厂最拿手的是苏绣？”",
                true,
                out _lblChoiceWarmSub);
            _btnChoiceWarm.clicked += () => SubmitChoice(HudDialogueStyle.PatientReminisce);

            choicesRow.Add(_btnChoiceRushed);
            choicesRow.Add(_btnChoiceWarm);
            _dialogueModal.Add(choicesRow);
            _rootLayer?.Add(_dialogueModal);

            // 8. Live Emotion Ripple & World-Feedback Ribbon Toast
            _feedbackToast = new VisualElement { name = "roleplay-feedback-toast" };
            _feedbackToast.AddToClassList("qh-paper-surface");
            _feedbackToast.AddToClassList("qh-feedback-toast");
            _feedbackToast.pickingMode = PickingMode.Ignore;
            _feedbackToast.usageHints = UsageHints.GroupTransform;
            _feedbackToast.style.display = DisplayStyle.None;

            _feedbackReplyLabel = new Label("◆ 眼角舒展，轻轻点头");
            _feedbackReplyLabel.AddToClassList("qh-feedback-reply");

            _feedbackDeltaLabel = new Label("情绪 +0.14 · 孤独 -0.12 · 信任 +0.18");
            _feedbackDeltaLabel.AddToClassList("qh-feedback-delta");

            _feedbackWorldLabel = new Label("善意染境涟漪已漫过运河 · 点亮旧日地标 · 已记录这次相处");
            _feedbackWorldLabel.AddToClassList("qh-feedback-world");

            _feedbackToast.Add(_feedbackReplyLabel);
            _feedbackToast.Add(_feedbackDeltaLabel);
            _feedbackToast.Add(_feedbackWorldLabel);
            _rootLayer?.Add(_feedbackToast);
        }

        public void SetRoleplayActive(bool active, HudRoleplayRole role)
        {
            _isActive = active;
            _activeRole = role;

            _roleRibbon.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;

            if (!active)
            {
                _zoneCapsule.style.display = DisplayStyle.None;
                _reticleLayer.style.display = DisplayStyle.None;
                _interactPromptBar.style.display = DisplayStyle.None;
                CloseStoryDialogueStage(notifyHost: true);
                CloseDialogueChoiceModal();
                _feedbackToast.style.display = DisplayStyle.None;
                _feedbackHideTime = -1f;
                _currentPrompt = null;
                _currentReticleHint = null;
            }
            else
            {
                UpdateRoleButtons(role);
                UpdateEmpathyBanner(role);
            }

            RefreshAuxBannerVisibility();
        }

        public void SetActiveRole(HudRoleplayRole role)
        {
            _activeRole = role;
            UpdateRoleButtons(role);
            if (_isActive)
            {
                UpdateEmpathyBanner(role);
            }
        }

        /// <summary>
        /// V4.5 Zero-GC Reticle, Spatial Zone Capsule & Context Action Callout updater.
        /// </summary>
        public void UpdateReticleHint(RoleplayReticleHint hint)
        {
            _currentReticleHint = hint;
            if (!_isActive)
            {
                return;
            }

            // 1. Update Spatial Zone Capsule
            if (hint != null)
            {
                string zoneName = string.IsNullOrEmpty(hint.CurrentZoneNameZh)
                    ? $"{hint.CurrentFloorIndex + 1}F · 青禾康养园"
                    : hint.CurrentZoneNameZh;
                string mainText = zoneName.StartsWith("1F", StringComparison.Ordinal)
                    || zoneName.StartsWith("2F", StringComparison.Ordinal)
                    || zoneName.StartsWith("3F", StringComparison.Ordinal)
                    || zoneName.StartsWith("4F", StringComparison.Ordinal)
                    || zoneName.Contains("荷池")
                    || zoneName.Contains("运河")
                    || zoneName.Contains("落客")
                    || zoneName.Contains("健步")
                    || zoneName.Contains("太极")
                    || zoneName.Contains("竹林")
                    || zoneName.Contains("中庭")
                    ? $"◆ {zoneName}"
                    : $"◆ {hint.CurrentFloorIndex + 1}F · {zoneName}";

                if (!string.Equals(_lastZoneMainText, mainText, StringComparison.Ordinal))
                {
                    _lastZoneMainText = mainText;
                    _zoneCapsuleMainLabel.text = mainText;
                }

                string statusText = null;
                if (hint.IsStrollingWithResident)
                {
                    statusText = "伴行 · 推轮椅游园中";
                }
                else if (hint.IsSeatedContemplating)
                {
                    statusText = "静坐 · 慢时光陪伴";
                }
                else if (_activeRole == HudRoleplayRole.ResidentWheelchair && Mathf.Abs(hint.SlopePitchDeg) >= 1.2f)
                {
                    statusText = hint.SlopePitchDeg > 0f
                        ? $"木桥上坡 +{hint.SlopePitchDeg:F1}°"
                        : $"木桥缓降 {hint.SlopePitchDeg:F1}°";
                }

                if (!string.Equals(_lastZoneStatusText, statusText, StringComparison.Ordinal))
                {
                    _lastZoneStatusText = statusText;
                    bool hasStatus = !string.IsNullOrEmpty(statusText);
                    _zoneCapsuleStatusLabel.style.display = hasStatus ? DisplayStyle.Flex : DisplayStyle.None;
                    if (hasStatus)
                    {
                        _zoneCapsuleStatusLabel.text = statusText;
                    }
                }
            }

            // 2. Update Center Reticle Target State & Context Callout
            bool hasTarget = hint != null && hint.PrimaryKind != RoleplayInteractKind.None;
            if (_lastReticleTargeted != hasTarget || (hasTarget && _lastReticleKind != hint.PrimaryKind))
            {
                _lastReticleTargeted = hasTarget;
                _lastReticleKind = hasTarget ? hint.PrimaryKind : RoleplayInteractKind.None;
                _reticleRing.EnableInClassList("qh-reticle-ring--active", hasTarget);
                _reticleDot.EnableInClassList("qh-reticle-dot--active", hasTarget);

                bool isWarm = hasTarget && (hint.PrimaryKind == RoleplayInteractKind.SitForTea
                    || hint.PrimaryKind == RoleplayInteractKind.PushWheelchairStroll
                    || hint.PrimaryKind == RoleplayInteractKind.WaterfrontContemplation);
                bool isElevator = hasTarget && hint.PrimaryKind == RoleplayInteractKind.UseElevator;
                _reticleCallout.EnableInClassList("qh-reticle-callout--warm", isWarm);
                _reticleCallout.EnableInClassList("qh-reticle-callout--elevator", isElevator);
            }

            if (hasTarget)
            {
                _reticleTargetName.text = string.IsNullOrEmpty(hint.TargetDisplayNameZh)
                    ? hint.PrimaryActionLabelZh
                    : hint.TargetDisplayNameZh;

                bool hasSub = !string.IsNullOrEmpty(hint.TargetSublineZh);
                _reticleTargetSub.style.display = hasSub ? DisplayStyle.Flex : DisplayStyle.None;
                if (hasSub)
                {
                    _reticleTargetSub.text = hint.TargetSublineZh;
                }

                _lblReticlePrimaryKey.text = string.IsNullOrEmpty(hint.PrimaryKeyHint) ? "E" : hint.PrimaryKeyHint;
                _lblReticlePrimaryAction.text = string.IsNullOrEmpty(hint.PrimaryActionLabelZh) ? "互动" : hint.PrimaryActionLabelZh;

                bool hasSecondary = hint.SecondaryKind != RoleplayInteractKind.None
                    && !string.IsNullOrEmpty(hint.SecondaryActionLabelZh);
                _btnReticleSecondary.style.display = hasSecondary ? DisplayStyle.Flex : DisplayStyle.None;
                if (hasSecondary)
                {
                    _lblReticleSecondaryKey.text = string.IsNullOrEmpty(hint.SecondaryKeyHint) ? "C" : hint.SecondaryKeyHint;
                    _lblReticleSecondaryAction.text = hint.SecondaryActionLabelZh;
                }

                bool showFloors = hint.PrimaryKind == RoleplayInteractKind.UseElevator;
                _elevatorFloorRow.style.display = showFloors ? DisplayStyle.Flex : DisplayStyle.None;
                if (showFloors)
                {
                    for (int f = 0; f < 4; f++)
                    {
                        _elevatorFloorBtns[f].EnableInClassList("qh-reticle-floor-btn--current", f == hint.CurrentFloorIndex);
                    }
                }
            }

            RefreshAuxBannerVisibility();
        }

        /// <summary>
        /// V4.5 Storybook Multi-Turn Branching Dialogue Stage binder.
        /// Anchors cleanly in the bottom 30%-35% band so 65%+ upper-center scene & ripples shine freely.
        /// </summary>
        public void RenderDialogueSession(DialogueSessionSnapshot session)
        {
            _activeSession = session;
            if (session == null || !session.IsActive)
            {
                CloseStoryDialogueStage(notifyHost: true);
                return;
            }

            bool wasOpen = _isStoryDialogueOpen;
            _isStoryDialogueOpen = true;

            // Role-themed paper border accent
            _storyStage.EnableInClassList("qh-story-stage--caregiver", session.PlayerRole == RoleplayRole.Caregiver);
            _storyStage.EnableInClassList("qh-story-stage--family", session.PlayerRole == RoleplayRole.VisitingFamily);
            _storyStage.EnableInClassList("qh-story-stage--wheelchair", session.PlayerRole == RoleplayRole.ResidentWheelchair);

            // Header: Nameplate, Room, Cognitive Tier Badge, Activity
            _storyResidentName.text = string.IsNullOrEmpty(session.ResidentNameZh)
                ? (session.ResidentAgentId ?? "青禾长辈")
                : session.ResidentNameZh;

            string roomDisplay = !string.IsNullOrEmpty(session.RoomDisplayNameZh)
                ? session.RoomDisplayNameZh
                : (session.RoomId ?? string.Empty);
            _storyRoomTag.text = string.IsNullOrEmpty(roomDisplay) ? string.Empty : $"· {roomDisplay}";
            _storyRoomTag.style.display = string.IsNullOrEmpty(roomDisplay) ? DisplayStyle.None : DisplayStyle.Flex;

            BindCognitiveBadge(session.CognitiveTier, session.CognitiveLabelZh);

            bool hasActivity = !string.IsNullOrEmpty(session.CurrentActivityLabelZh);
            _storyActivityTag.style.display = hasActivity ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasActivity)
            {
                _storyActivityTag.text = session.CurrentActivityLabelZh;
            }

            // Past-Life Landmark Echo Pill
            bool hasLandmark = session.HasPastLifeLandmark && !string.IsNullOrEmpty(session.PastLifeLandmark.TitleZh);
            _btnStoryLandmarkPill.style.display = hasLandmark ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasLandmark)
            {
                _lblStoryLandmarkText.text = $"旧日地标 · {session.PastLifeLandmark.TitleZh}";
            }

            // Turn Progress Dots
            int totalTurns = Mathf.Clamp(session.TotalPlannedTurns > 0 ? session.TotalPlannedTurns : 3, 1, MaxTurnDots);
            int curTurn = Mathf.Clamp(session.CurrentTurn, 1, totalTurns);
            for (int i = 0; i < MaxTurnDots; i++)
            {
                _turnDots[i].style.display = i < totalTurns ? DisplayStyle.Flex : DisplayStyle.None;
                _turnDots[i].EnableInClassList("qh-turn-dot--filled", i < curTurn);
                _turnDots[i].EnableInClassList("qh-turn-dot--current", !session.IsCompleted && i == curTurn - 1);
            }
            _storyTurnLabel.text = session.IsCompleted ? "本段陪伴已圆满" : $"第 {curTurn} / {totalTurns} 轮";

            // Bedside Memory Card Whisper Strip (for Caregiver / Family when HasCueCard)
            bool showCue = session.HasCueCard
                && session.PlayerRole != RoleplayRole.ResidentWheelchair
                && (!string.IsNullOrEmpty(session.CueCardBioHintZh) || !string.IsNullOrEmpty(session.CueCardSoothingTopicZh));
            _storyCueStrip.style.display = showCue ? DisplayStyle.Flex : DisplayStyle.None;
            if (showCue)
            {
                string bioPart = string.IsNullOrEmpty(session.CueCardBioHintZh) ? string.Empty : session.CueCardBioHintZh;
                string topicPart = string.IsNullOrEmpty(session.CueCardSoothingTopicZh)
                    ? string.Empty
                    : $"推荐话题：{session.CueCardSoothingTopicZh}";
                _storyCueText.text = string.IsNullOrEmpty(bioPart)
                    ? $"床头记忆线索 · {topicPart}"
                    : (string.IsNullOrEmpty(topicPart) ? $"床头记忆线索 · {bioPart}" : $"床头记忆线索 · {bioPart} · {topicPart}");

                bool hasTaboo = !string.IsNullOrEmpty(session.CueCardTabooHintZh);
                _storyCueTabooBadge.style.display = hasTaboo ? DisplayStyle.Flex : DisplayStyle.None;
                if (hasTaboo)
                {
                    _storyCueTabooBadge.text = $"避忌：{session.CueCardTabooHintZh}";
                }

                _btnStoryCueOpenFull.style.display = (_currentPrompt?.CueCard != null) ? DisplayStyle.Flex : DisplayStyle.None;
            }

            // Narrative Context + Body Cue + Elder Dialogue Line
            string scenePart = session.SceneContextCaptionZh;
            string bodyPart = session.ResidentBodyCueZh;
            string combinedCue;
            if (!string.IsNullOrEmpty(scenePart) && !string.IsNullOrEmpty(bodyPart))
            {
                combinedCue = $"{scenePart}  {bodyPart}";
            }
            else
            {
                combinedCue = !string.IsNullOrEmpty(bodyPart) ? bodyPart : (scenePart ?? string.Empty);
            }

            _storyContextCue.style.display = string.IsNullOrEmpty(combinedCue) ? DisplayStyle.None : DisplayStyle.Flex;
            _storyContextCue.text = combinedCue;

            string elderLine = session.WaitingForResident ? "正在听你说，稍等一会儿……" : session.ResidentLineZh ?? string.Empty;
            _storyElderLine.text = elderLine.StartsWith("“", StringComparison.Ordinal) || string.IsNullOrEmpty(elderLine)
                ? elderLine
                : $"“{elderLine}”";

            // Compact Emotional Pulse Metrics
            int moodPct = Mathf.RoundToInt(Mathf.Clamp01(session.Mood01) * 100f);
            _storyEmotionMetrics.text =
                $"情绪 {moodPct}%  ·  孤独 {session.Loneliness01:F2}  ·  信任 {session.Trust01:F2}";

            // Choice Cards vs Completion Footer
            IReadOnlyList<DialogueBranchOption> options = session.Options;
            _storyChoicesRow.SetEnabled(!session.WaitingForResident);
            bool hasOptions = !session.IsCompleted && options != null && options.Count > 0;
            _storyChoicesRow.style.display = hasOptions ? DisplayStyle.Flex : DisplayStyle.None;
            _storyCompleteFooter.style.display = hasOptions ? DisplayStyle.None : DisplayStyle.Flex;

            if (hasOptions)
            {
                int optCount = Mathf.Min(MaxChoiceCards, options.Count);
                for (int i = 0; i < MaxChoiceCards; i++)
                {
                    ChoiceCardSlot slot = _choiceSlots[i];
                    if (i < optCount && options[i] != null)
                    {
                        DialogueBranchOption opt = options[i];
                        slot.Button.style.display = DisplayStyle.Flex;
                        slot.Button.EnableInClassList("qh-story-choice--last", i == optCount - 1);
                        ApplyChoiceToneClasses(slot.Button, slot.EthicsTagLabel, slot.KeycapLabel, opt.Tone);

                        slot.KeycapLabel.text = (i + 1).ToString();
                        slot.EthicsTagLabel.text = string.IsNullOrEmpty(opt.EthicsTagZh)
                            ? ResolveDefaultToneLabel(opt.Tone)
                            : opt.EthicsTagZh;
                        slot.SparkLabel.style.display = (opt.TriggersWatercolorBloom || opt.IlluminatesLandmark || opt.WritesToDreamTrail)
                            ? DisplayStyle.Flex
                            : DisplayStyle.None;
                        slot.TitleLabel.text = opt.TitleZh ?? string.Empty;
                        slot.PreviewLabel.text = opt.LinePreviewZh ?? string.Empty;
                        _choiceSlots[i] = slot;
                    }
                    else
                    {
                        slot.Button.style.display = DisplayStyle.None;
                    }
                }
            }
            else
            {
            string completeHint = session.LastFeedback != null && !string.IsNullOrEmpty(session.LastFeedback.WorldFeedbackCaptionZh)
                    ? $"◆ {SanitizeSdfGlyphs(session.LastFeedback.WorldFeedbackCaptionZh)}"
                    : "这段温情对话已沉淀进青禾的慢时光与今夜梦境。";
                _storyCompleteNote.text = completeHint;
                _btnStoryCompleteLandmark.style.display = hasLandmark ? DisplayStyle.Flex : DisplayStyle.None;
            }

            // Close legacy modal if open and show Storybook Stage
            _dialogueModal.style.display = DisplayStyle.None;
            _storyStage.style.display = DisplayStyle.Flex;
            _feedbackToast.EnableInClassList("qh-feedback-toast--above-story", true);

            if (!wasOpen)
            {
                OnDialogueVisibilityChanged?.Invoke(true);
            }
            RefreshAuxBannerVisibility();
        }

        public void CloseStoryDialogueStage(bool notifyHost = true)
        {
            bool wasOpen = _isStoryDialogueOpen;
            _isStoryDialogueOpen = false;
            _activeSession = null;
            _storyStage.style.display = DisplayStyle.None;
            _feedbackToast.EnableInClassList("qh-feedback-toast--above-story", false);

            if (wasOpen && notifyHost)
            {
                OnDialogueVisibilityChanged?.Invoke(false);
            }
            RefreshAuxBannerVisibility();
        }

        /// <summary>
        /// V4.5 Instant per-turn empathy & watercolor-ripple feedback ribbon.
        /// </summary>
        public void ShowTurnFeedback(DialogueTurnFeedback feedback)
        {
            if (feedback == null)
            {
                return;
            }

            bool isWarn = feedback.ChosenTone == DialogueChoiceTone.RushedEfficiency;
            _feedbackToast.EnableInClassList("qh-feedback-toast--warm", !isWarn);
            _feedbackToast.EnableInClassList("qh-feedback-toast--warn", isWarn);
            _feedbackToast.EnableInClassList("qh-feedback-toast--above-story", _isStoryDialogueOpen);

            string expr = !string.IsNullOrEmpty(feedback.ResidentMicroExpressionZh)
                ? $"◆ {feedback.ResidentNameZh} · {feedback.ResidentMicroExpressionZh}"
                : (string.IsNullOrEmpty(feedback.ResidentReplyZh)
                    ? $"◆ {feedback.ResidentNameZh}"
                    : $"“{feedback.ResidentReplyZh}”");
            _feedbackReplyLabel.text = expr;

            _feedbackDeltaLabel.text =
                $"情绪 {feedback.MoodDelta:+0.00;-0.00;0.00}  ·  孤独 {feedback.LonelinessDelta:+0.00;-0.00;0.00}  ·  信任 {feedback.TrustDelta:+0.00;-0.00;0.00}"
                + (Mathf.Abs(feedback.RtcRiskDelta) >= 0.005f ? $"  ·  照护阻力 {feedback.RtcRiskDelta:+0.00;-0.00;0.00}" : string.Empty);

            string worldCaption = feedback.WorldFeedbackCaptionZh;
            if (string.IsNullOrEmpty(worldCaption))
            {
                if (feedback.WatercolorRippleTriggered || feedback.LandmarkBeaconLit || feedback.WrittenToQoderDream)
                {
                    string lm = !string.IsNullOrEmpty(feedback.LitLandmarkTitleZh)
                        ? $" · 点亮「{feedback.LitLandmarkTitleZh}」"
                        : string.Empty;
                    string dr = feedback.WrittenToQoderDream ? " · 已记录这次相处" : string.Empty;
                    worldCaption = $"善意染境涟漪已漫过运河{lm}{dr}";
                }
                else
                {
                    worldCaption = isWarn
                        ? "效率催促引发了短暂防卫，下一轮仍可放慢脚步温柔挽回。"
                        : "长辈情绪更趋安稳，青禾院内慢时光静静流淌。";
                }
            }

            _feedbackWorldLabel.text = SanitizeSdfGlyphs(worldCaption);
            _feedbackWorldLabel.style.display = DisplayStyle.Flex;
            _feedbackToast.style.display = DisplayStyle.Flex;
            _feedbackHideTime = Time.realtimeSinceStartup + 6.2f;
        }

        /// <summary>
        /// V4.5 World-level empathy spectacle ripple confirmation (watercolor wave + landmark beacon + dream trail).
        /// </summary>
        public void ShowWorldEmpathyFeedback(WorldEmpathyFeedbackEvent evt)
        {
            if (_feedbackToast == null)
            {
                return;
            }

            string lm = evt.LandmarkBeaconLit && !string.IsNullOrEmpty(evt.LandmarkTitleZh)
                ? $" · 点亮远方「{evt.LandmarkTitleZh}」"
                : string.Empty;
            string dream = evt.DreamTrailRecorded ? " · 已记录这次相处" : string.Empty;
            string caption = $"◆ 善意染境水彩涟漪已漫过运河{lm}{dream}";

            _feedbackWorldLabel.text = caption;
            _feedbackWorldLabel.style.display = DisplayStyle.Flex;

            if (_feedbackToast.style.display != DisplayStyle.Flex)
            {
                _feedbackToast.EnableInClassList("qh-feedback-toast--warm", true);
                _feedbackToast.EnableInClassList("qh-feedback-toast--warn", false);
                _feedbackToast.EnableInClassList("qh-feedback-toast--above-story", _isStoryDialogueOpen);
                _feedbackReplyLabel.text = string.IsNullOrEmpty(evt.ResidentNameZh)
                    ? "◆ 善意共鸣"
                    : $"◆ 与 {evt.ResidentNameZh} 的共情回响";
                _feedbackDeltaLabel.text = string.IsNullOrEmpty(evt.DreamSummaryZh)
                    ? "温柔陪伴化作城市天际线的暖金光波"
                    : evt.DreamSummaryZh;
                _feedbackToast.style.display = DisplayStyle.Flex;
            }

            _feedbackHideTime = Time.realtimeSinceStartup + 6.8f;
        }

        public void SetNearbyInteractable(RoleplayPromptViewModel prompt)
        {
            _currentPrompt = prompt;
            if (!_isActive || prompt == null || string.IsNullOrEmpty(prompt.ResidentAgentId))
            {
                _interactPromptBar.style.display = DisplayStyle.None;
                return;
            }

            string roomTag = string.IsNullOrEmpty(prompt.RoomDisplayName) ? prompt.RoomId : prompt.RoomDisplayName;
            _interactPromptText.text = $"靠近 {prompt.ResidentName} · {roomTag}";
            _btnPromptCard.style.display = prompt.CueCard != null ? DisplayStyle.Flex : DisplayStyle.None;
            _btnPromptTalk.style.display = DisplayStyle.Flex;
            RefreshAuxBannerVisibility();
        }

        public void OpenMemoryCardModal(
            BedsideCueCardData card,
            string residentName,
            string roomDisplayName,
            string residentAgentId = null)
        {
            if (card == null)
            {
                return;
            }

            _modalResidentAgentId = residentAgentId;
            string namePart = string.IsNullOrEmpty(residentName) ? card.PreferredName : residentName;
            string roomPart = string.IsNullOrEmpty(roomDisplayName) ? string.Empty : $" · {roomDisplayName}";
            _cardModalSubtitle.text = $"{namePart}{roomPart} · 床头记忆提示卡";
            _modalMemoryCardView.Bind(card, false, card.PastLifeLandmark, showLandmarkStrip: true);
            _btnCardStartTalk.style.display = (_isActive && !_isStoryDialogueOpen && _currentPrompt != null)
                ? DisplayStyle.Flex
                : DisplayStyle.None;
            _cardModalBackdrop.style.display = DisplayStyle.Flex;
            RefreshAuxBannerVisibility();
        }

        public void CloseMemoryCardModal()
        {
            _cardModalBackdrop.style.display = DisplayStyle.None;
            RefreshAuxBannerVisibility();
        }

        public void OpenDialogueChoiceModal(RoleplayPromptViewModel prompt)
        {
            if (prompt == null || _isStoryDialogueOpen)
            {
                return;
            }

            _currentPrompt = prompt;
            _dialogueResidentTitle.text = $"床旁照护沟通 · {prompt.ResidentName}";
            _dialogueResidentState.text = $"当前情绪 {Mathf.RoundToInt(prompt.Mood * 100f)}% · 照护阻力倾向 {prompt.Agitation:F2}";
            _lblChoiceRushedSub.text = string.IsNullOrEmpty(prompt.RushedOptionTextZh)
                ? "“快点配合换洗吧，后面还有几位老人等着呢。”"
                : prompt.RushedOptionTextZh;
            _lblChoiceWarmSub.text = string.IsNullOrEmpty(prompt.WarmOptionTextZh)
                ? "“不急，咱们慢慢来，顺便聊聊您最牵挂的往事和拿手事。”"
                : prompt.WarmOptionTextZh;

            _dialogueModal.style.display = DisplayStyle.Flex;
            RefreshAuxBannerVisibility();
        }

        public void CloseDialogueChoiceModal()
        {
            _dialogueModal.style.display = DisplayStyle.None;
            RefreshAuxBannerVisibility();
        }

        public void ShowDialogueOutcome(RoleplayOutcomeViewModel outcome)
        {
            if (outcome == null)
            {
                return;
            }

            CloseDialogueChoiceModal();
            bool isWarm = outcome.Style == HudDialogueStyle.PatientReminisce;
            _feedbackToast.EnableInClassList("qh-feedback-toast--warm", isWarm);
            _feedbackToast.EnableInClassList("qh-feedback-toast--warn", !isWarm);
            _feedbackToast.EnableInClassList("qh-feedback-toast--above-story", _isStoryDialogueOpen);

            _feedbackReplyLabel.text = string.IsNullOrEmpty(outcome.ResidentReplyZh)
                ? (isWarm ? "“谢谢你愿意听我讲这些旧事，心里踏实多了。”" : "“催什么催，别碰我！”")
                : $"“{outcome.ResidentReplyZh}”";

            _feedbackDeltaLabel.text =
                $"{outcome.ResidentName} · 情绪 {outcome.MoodDelta:+0.00;-0.00;0.00} · 孤独 {outcome.LonelinessDelta:+0.00;-0.00;0.00} · RTC {outcome.RtcRiskDelta:+0.00;-0.00;0.00}";
            _feedbackWorldLabel.text = string.IsNullOrEmpty(outcome.SummaryZh)
                ? (isWarm ? "善意染境涟漪已漫过运河 · 已记录共情互动" : "已记录照护互动反馈")
                : outcome.SummaryZh;

            _feedbackToast.style.display = DisplayStyle.Flex;
            _feedbackHideTime = Time.realtimeSinceStartup + 6.5f;
        }

        /// <summary>
        /// Zero-GC per-frame tick handling toast auto-fade and 1/2/3 storybook dialogue hotkeys.
        /// </summary>
        public void Tick()
        {
            if (_feedbackHideTime > 0f && Time.realtimeSinceStartup >= _feedbackHideTime)
            {
                _feedbackHideTime = -1f;
                _feedbackToast.style.display = DisplayStyle.None;
            }

            if (_isStoryDialogueOpen && _activeSession != null && _cardModalBackdrop.style.display != DisplayStyle.Flex)
            {
                if (!_activeSession.IsCompleted && _activeSession.Options != null)
                {
                    int optCount = _activeSession.Options.Count;
                    if (optCount >= 1 && (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)))
                    {
                        OnBranchOptionSelected?.Invoke(0);
                    }
                    else if (optCount >= 2 && (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)))
                    {
                        OnBranchOptionSelected?.Invoke(1);
                    }
                    else if (optCount >= 3 && (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)))
                    {
                        OnBranchOptionSelected?.Invoke(2);
                    }
                }
                else if (_activeSession.IsCompleted && (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)))
                {
                    OnDialogueSessionCloseRequested?.Invoke();
                }
            }
        }

        private void RefreshAuxBannerVisibility()
        {
            bool modalOpen = IsAnyModalOpen;
            bool showRoamHud = _isActive && !modalOpen;

            _zoneCapsule.style.display = _isActive ? DisplayStyle.Flex : DisplayStyle.None;
            _reticleLayer.style.display = showRoamHud ? DisplayStyle.Flex : DisplayStyle.None;

            bool hasReticleTarget = _currentReticleHint != null && _currentReticleHint.PrimaryKind != RoleplayInteractKind.None;
            _reticleCallout.style.display = (showRoamHud && hasReticleTarget) ? DisplayStyle.Flex : DisplayStyle.None;

            _empathyBanner.style.display = showRoamHud ? DisplayStyle.Flex : DisplayStyle.None;

            // Legacy bottom prompt bar only appears as fallback if V4.5 ReticleHint isn't driving the callout
            bool showLegacyPrompt = showRoamHud && !hasReticleTarget
                && _currentPrompt != null && !string.IsNullOrEmpty(_currentPrompt.ResidentAgentId);
            _interactPromptBar.style.display = showLegacyPrompt ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void SubmitChoice(HudDialogueStyle style)
        {
            if (_currentPrompt == null)
            {
                return;
            }

            OnDialogueChoiceSelected?.Invoke(_currentPrompt.ResidentAgentId, style, _currentPrompt.WarmTopicAnchor);
            CloseDialogueChoiceModal();
        }

        private void UpdateRoleButtons(HudRoleplayRole role)
        {
            _btnCaregiver?.EnableInClassList("qh-segment-btn--sage-active", role == HudRoleplayRole.Caregiver);
            _btnFamily?.EnableInClassList("qh-segment-btn--amber-active", role == HudRoleplayRole.VisitingFamily);
            _btnWheelchair?.EnableInClassList("qh-segment-btn--slate-active", role == HudRoleplayRole.ResidentWheelchair);
        }

        private void UpdateEmpathyBanner(HudRoleplayRole role)
        {
            switch (role)
            {
                case HudRoleplayRole.VisitingFamily:
                    _empathyBannerTitle.text = "探访家属视角 (1.65m) · WASD 漫步 · 右键环视 · E 追忆品茶 · G 推轮椅游园 · F 乘梯";
                    _empathyBannerText.text = "走近长辈可倾听旧日往事、房内陪坐品茶，或推着轮椅漫步北侧荷池木拱桥与运河亲水栈道。";
                    break;
                case HudRoleplayRole.ResidentWheelchair:
                    _empathyBannerTitle.text = "轮椅共情视角 (1.08m) · W/S 双轮推滑 · A/D 惯性转向 · E 与院友寒暄或凭栏观城";
                    _empathyBannerText.text = "感受荷池木拱桥的柔和起伏与 1.08m 低视点，在亲水栈道凝望对岸奔涌的现代白膜城。";
                    break;
                default:
                    _empathyBannerTitle.text = "一线护工视角 (1.62m) · WASD 漫步 · Shift 轻快步履 · 右键环视 · E 交谈 · C 床头卡 · F 乘梯";
                    _empathyBannerText.text = "走近单间套房查阅床头记忆线索，在效率催促与共情安抚之间体验照护伦理的真实回响。";
                    break;
            }
        }

        private void BindCognitiveBadge(ResidentCognitiveTier tier, string labelZh)
        {
            string text = !string.IsNullOrEmpty(labelZh)
                ? labelZh
                : (tier == ResidentCognitiveTier.Dementia ? "失智照护" : (tier == ResidentCognitiveTier.Mci ? "轻度认知 · MCI" : "认知完好"));
            _storyCognitiveBadge.text = text;
            _storyCognitiveBadge.EnableInClassList("qh-cog-badge--intact", tier == ResidentCognitiveTier.Intact);
            _storyCognitiveBadge.EnableInClassList("qh-cog-badge--mci", tier == ResidentCognitiveTier.Mci);
            _storyCognitiveBadge.EnableInClassList("qh-cog-badge--dementia", tier == ResidentCognitiveTier.Dementia);
        }

        private VisualElement BuildStorybookDialogueStage(
            out Label residentName,
            out Label roomTag,
            out Label cognitiveBadge,
            out Label activityTag,
            out Button landmarkPill,
            out Label landmarkText,
            out Label turnLabel,
            out VisualElement cueStrip,
            out Label cueText,
            out Label cueTabooBadge,
            out Button btnCueFull,
            out Label contextCue,
            out Label elderLine,
            out Label emotionMetrics,
            out VisualElement choicesRow,
            out VisualElement completeFooter,
            out Label completeNote,
            out Button btnCompleteLandmark,
            out Button btnCompleteClose)
        {
            VisualElement stage = new VisualElement { name = "storybook-dialogue-stage" };
            stage.AddToClassList("qh-paper-surface");
            stage.AddToClassList("qh-story-stage");
            stage.pickingMode = PickingMode.Position;
            stage.usageHints = UsageHints.GroupTransform;
            stage.style.display = DisplayStyle.None;

            // Row 1: Editorial Header Band
            VisualElement header = new VisualElement();
            header.AddToClassList("qh-story-header");

            VisualElement headerLeft = new VisualElement();
            headerLeft.AddToClassList("qh-story-header-left");

            residentName = new Label("张阿姨");
            residentName.AddToClassList("qh-story-name");

            roomTag = new Label("· 1F R105");
            roomTag.AddToClassList("qh-story-room");

            cognitiveBadge = new Label("认知完好");
            cognitiveBadge.AddToClassList("qh-cog-badge");
            cognitiveBadge.AddToClassList("qh-cog-badge--intact");

            activityTag = new Label("窗边小憩");
            activityTag.AddToClassList("qh-story-activity");

            headerLeft.Add(residentName);
            headerLeft.Add(roomTag);
            headerLeft.Add(cognitiveBadge);
            headerLeft.Add(activityTag);

            VisualElement headerRight = new VisualElement();
            headerRight.AddToClassList("qh-story-header-right");

            // Past-Life Landmark Echo Pill
            landmarkPill = new Button(() =>
            {
                if (_activeSession != null && _activeSession.HasPastLifeLandmark)
                {
                    PastLifeLandmarkInfo info = _activeSession.PastLifeLandmark;
                    OnPastLifeLandmarkFocusRequested?.Invoke(
                        _activeSession.ResidentAgentId,
                        new PastLifeLandmarkViewModel
                        {
                            LandmarkId = info.LandmarkId,
                            TitleZh = info.TitleZh,
                            EchoLineZh = info.BadgeLineZh,
                            CategoryZh = "城市旧日印记",
                            WorldPosition = info.WorldPosition,
                            HasWorldPosition = true
                        });
                }
            });
            landmarkPill.AddToClassList("qh-story-landmark-pill");
            landmarkPill.style.display = DisplayStyle.None;

            PaperCraftIconElement lmIcon = new PaperCraftIconElement(PaperCraftIconKind.CityLandmark, 12f, SwissPaperPalette.AccentKiln, 1.45f);
            lmIcon.style.marginRight = 4f;
            landmarkText = new Label("旧日地标");
            landmarkText.AddToClassList("qh-story-landmark-text");
            landmarkText.pickingMode = PickingMode.Ignore;
            landmarkPill.Add(lmIcon);
            landmarkPill.Add(landmarkText);

            // Turn Progress Dots
            VisualElement turnGroup = new VisualElement();
            turnGroup.AddToClassList("qh-turn-group");
            for (int i = 0; i < MaxTurnDots; i++)
            {
                VisualElement dot = new VisualElement();
                dot.AddToClassList("qh-turn-dot");
                _turnDots[i] = dot;
                turnGroup.Add(dot);
            }
            turnLabel = new Label("第 1 / 3 轮");
            turnLabel.AddToClassList("qh-turn-label");
            turnGroup.Add(turnLabel);

            Button btnClose = new Button(() => OnDialogueSessionCloseRequested?.Invoke()) { text = "×" };
            btnClose.AddToClassList("qh-btn-ghost");
            btnClose.AddToClassList("qh-close-btn");

            headerRight.Add(landmarkPill);
            headerRight.Add(turnGroup);
            headerRight.Add(btnClose);

            header.Add(headerLeft);
            header.Add(headerRight);
            stage.Add(header);

            // Row 2: Bedside Memory Card Whisper Strip
            cueStrip = new VisualElement();
            cueStrip.AddToClassList("qh-story-cue-strip");
            cueStrip.style.display = DisplayStyle.None;

            VisualElement cueLeft = new VisualElement();
            cueLeft.AddToClassList("qh-story-cue-left");

            PaperCraftIconElement cueIcon = new PaperCraftIconElement(PaperCraftIconKind.MemoryCard, 12f, SwissPaperPalette.AccentAmber, 1.45f);
            cueIcon.style.marginRight = 5f;
            cueText = new Label("床头记忆线索 · —");
            cueText.AddToClassList("qh-story-cue-text");
            cueLeft.Add(cueIcon);
            cueLeft.Add(cueText);

            VisualElement cueRight = new VisualElement();
            cueRight.AddToClassList("qh-story-cue-right");

            cueTabooBadge = new Label("避忌：—");
            cueTabooBadge.AddToClassList("qh-story-cue-taboo");
            cueTabooBadge.style.display = DisplayStyle.None;

            btnCueFull = new Button(() =>
            {
                if (_currentPrompt?.CueCard != null)
                {
                    OpenMemoryCardModal(_currentPrompt.CueCard, _currentPrompt.ResidentName, _currentPrompt.RoomDisplayName, _currentPrompt.ResidentAgentId);
                }
                OnInspectMemoryCardClicked?.Invoke();
            })
            { text = "查阅全卡" };
            btnCueFull.AddToClassList("qh-story-cue-btn");

            cueRight.Add(cueTabooBadge);
            cueRight.Add(btnCueFull);

            cueStrip.Add(cueLeft);
            cueStrip.Add(cueRight);
            stage.Add(cueStrip);

            // Row 3: Storybook Narrative & Elder Dialogue Body
            VisualElement bodyBox = new VisualElement();
            bodyBox.AddToClassList("qh-story-body");

            VisualElement bodyTopMeta = new VisualElement();
            bodyTopMeta.AddToClassList("qh-story-body-meta");

            contextCue = new Label("午后斜阳穿过白纱帘，她慢慢摩挲着袖口。");
            contextCue.AddToClassList("qh-story-context-cue");

            emotionMetrics = new Label("情绪 72% · 孤独 0.28 · 信任 0.74");
            emotionMetrics.AddToClassList("qh-story-emotion-metrics");

            bodyTopMeta.Add(contextCue);
            bodyTopMeta.Add(emotionMetrics);

            elderLine = new Label("“外头那座白桥修得真宽敞……”");
            elderLine.AddToClassList("qh-story-elder-line");

            bodyBox.Add(bodyTopMeta);
            bodyBox.Add(elderLine);
            stage.Add(bodyBox);

            // Row 4: Pre-built Pooled Branching Choice Cards (up to 3)
            choicesRow = new VisualElement();
            choicesRow.AddToClassList("qh-story-choices-row");
            for (int i = 0; i < MaxChoiceCards; i++)
            {
                int slotIdx = i;
                ChoiceCardSlot slot = CreateStoryChoiceCardSlot(slotIdx);
                slot.Button.clicked += () => OnBranchOptionSelected?.Invoke(slotIdx);
                _choiceSlots[i] = slot;
                choicesRow.Add(slot.Button);
            }
            stage.Add(choicesRow);

            // Row 5: Completion Footer
            completeFooter = new VisualElement();
            completeFooter.AddToClassList("qh-story-complete-footer");
            completeFooter.style.display = DisplayStyle.None;

            completeNote = new Label("这段温情对话已沉淀进青禾的慢时光。");
            completeNote.AddToClassList("qh-story-complete-note");

            VisualElement completeBtns = new VisualElement();
            completeBtns.style.flexDirection = FlexDirection.Row;
            completeBtns.style.alignItems = Align.Center;
            completeBtns.style.flexShrink = 0f;

            btnCompleteLandmark = new Button(() =>
            {
                if (_activeSession != null && _activeSession.HasPastLifeLandmark)
                {
                    PastLifeLandmarkInfo info = _activeSession.PastLifeLandmark;
                    OnPastLifeLandmarkFocusRequested?.Invoke(
                        _activeSession.ResidentAgentId,
                        new PastLifeLandmarkViewModel
                        {
                            LandmarkId = info.LandmarkId,
                            TitleZh = info.TitleZh,
                            EchoLineZh = info.BadgeLineZh,
                            CategoryZh = "城市旧日印记",
                            WorldPosition = info.WorldPosition,
                            HasWorldPosition = true
                        });
                }
            })
            { text = "眺望点亮的旧日地标 →" };
            btnCompleteLandmark.AddToClassList("qh-btn-outline");
            btnCompleteLandmark.AddToClassList("qh-story-complete-landmark-btn");

            btnCompleteClose = new Button(() => OnDialogueSessionCloseRequested?.Invoke())
            { text = "继续漫步 (Space / ESC)" };
            btnCompleteClose.AddToClassList("qh-btn-outline");
            btnCompleteClose.AddToClassList("qh-roleplay-primary-btn");

            completeBtns.Add(btnCompleteLandmark);
            completeBtns.Add(btnCompleteClose);

            completeFooter.Add(completeNote);
            completeFooter.Add(completeBtns);
            stage.Add(completeFooter);

            return stage;
        }

        private static ChoiceCardSlot CreateStoryChoiceCardSlot(int index)
        {
            Button btn = new Button();
            btn.AddToClassList("qh-story-choice");

            VisualElement topRow = new VisualElement();
            topRow.AddToClassList("qh-story-choice-top");
            topRow.pickingMode = PickingMode.Ignore;

            Label keycap = new Label((index + 1).ToString());
            keycap.AddToClassList("qh-story-keycap");
            keycap.pickingMode = PickingMode.Ignore;

            Label ethics = new Label("记忆卡共鸣");
            ethics.AddToClassList("qh-story-ethics-tag");
            ethics.pickingMode = PickingMode.Ignore;

            Label spark = new Label("◆");
            spark.AddToClassList("qh-story-spark");
            spark.pickingMode = PickingMode.Ignore;

            topRow.Add(keycap);
            topRow.Add(ethics);
            topRow.Add(spark);

            Label title = new Label();
            title.AddToClassList("qh-story-choice-title");
            title.pickingMode = PickingMode.Ignore;

            Label preview = new Label();
            preview.AddToClassList("qh-story-choice-preview");
            preview.pickingMode = PickingMode.Ignore;

            btn.Add(topRow);
            btn.Add(title);
            btn.Add(preview);

            return new ChoiceCardSlot
            {
                Button = btn,
                KeycapLabel = keycap,
                EthicsTagLabel = ethics,
                SparkLabel = spark,
                TitleLabel = title,
                PreviewLabel = preview
            };
        }

        private static void ApplyChoiceToneClasses(Button btn, Label tag, Label keycap, DialogueChoiceTone tone)
        {
            bool isEmp = tone == DialogueChoiceTone.EmpatheticAnchor;
            bool isWarm = tone == DialogueChoiceTone.WarmCompanionship;
            bool isGentle = tone == DialogueChoiceTone.GentleRespect;
            bool isRushed = tone == DialogueChoiceTone.RushedEfficiency;

            btn.EnableInClassList("qh-story-choice--empathetic", isEmp);
            btn.EnableInClassList("qh-story-choice--warm", isWarm);
            btn.EnableInClassList("qh-story-choice--gentle", isGentle);
            btn.EnableInClassList("qh-story-choice--rushed", isRushed);

            tag.EnableInClassList("qh-story-ethics-tag--empathetic", isEmp);
            tag.EnableInClassList("qh-story-ethics-tag--warm", isWarm);
            tag.EnableInClassList("qh-story-ethics-tag--gentle", isGentle);
            tag.EnableInClassList("qh-story-ethics-tag--rushed", isRushed);

            keycap.EnableInClassList("qh-story-keycap--empathetic", isEmp);
            keycap.EnableInClassList("qh-story-keycap--warm", isWarm);
            keycap.EnableInClassList("qh-story-keycap--gentle", isGentle);
            keycap.EnableInClassList("qh-story-keycap--rushed", isRushed);
        }

        private static string SanitizeSdfGlyphs(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            return s.IndexOf('\u2726') >= 0 ? s.Replace("\u2726", "◆") : s;
        }

        private static string ResolveDefaultToneLabel(DialogueChoiceTone tone)
        {
            switch (tone)
            {
                case DialogueChoiceTone.EmpatheticAnchor: return "以人为本 · 记忆卡共鸣";
                case DialogueChoiceTone.WarmCompanionship: return "温情陪伴 · 慢时光";
                case DialogueChoiceTone.GentleRespect: return "尊重自主 · 平视倾听";
                default: return "照护伦理 · 效率催促";
            }
        }

        private static Button CreateKeycapActionBtn(
            string keyText,
            string actionText,
            bool primary,
            out Label keyLabel,
            out Label actionLabel)
        {
            Button btn = new Button();
            btn.AddToClassList("qh-reticle-action-btn");
            if (primary) btn.AddToClassList("qh-reticle-action-btn--primary");

            keyLabel = new Label(keyText);
            keyLabel.AddToClassList("qh-reticle-keycap");
            keyLabel.pickingMode = PickingMode.Ignore;

            actionLabel = new Label(actionText);
            actionLabel.AddToClassList("qh-reticle-action-label");
            actionLabel.pickingMode = PickingMode.Ignore;

            btn.Add(keyLabel);
            btn.Add(actionLabel);
            return btn;
        }

        private Button CreateRoleBtn(PaperCraftIconKind iconKind, string text, HudRoleplayRole role, bool isLast)
        {
            Button btn = new Button(() =>
            {
                SetActiveRole(role);
                OnRoleSelected?.Invoke(role);
            });
            btn.AddToClassList("qh-segment-btn");
            btn.AddToClassList("qh-icon-segment-btn");
            if (isLast) btn.AddToClassList("qh-segment-btn--last");

            PaperCraftIconElement icon = new PaperCraftIconElement(iconKind, 13f, SwissPaperPalette.InkPrimary, 1.4f);
            icon.style.marginRight = 4f;
            Label lbl = new Label(text);
            lbl.pickingMode = PickingMode.Ignore;

            btn.Add(icon);
            btn.Add(lbl);
            return btn;
        }

        private static Button CreateMiniIconBtn(PaperCraftIconKind iconKind, string text, Color tint)
        {
            Button btn = new Button();
            btn.AddToClassList("qh-btn-outline");
            btn.AddToClassList("qh-icon-pill-btn");

            PaperCraftIconElement icon = new PaperCraftIconElement(iconKind, 13f, tint, 1.45f);
            icon.style.marginRight = 5f;
            Label lbl = new Label(text);
            lbl.pickingMode = PickingMode.Ignore;

            btn.Add(icon);
            btn.Add(lbl);
            return btn;
        }

        private static Button CreateDialogueChoiceCard(string title, string quote, bool isWarm, out Label quoteLabel)
        {
            Button btn = new Button();
            btn.AddToClassList("qh-choice-card");
            btn.AddToClassList(isWarm ? "qh-choice-card--warm" : "qh-choice-card--rushed");

            Label tag = new Label(isWarm ? "以人为本 · 记忆卡共振" : "事务催促 · 高压快节奏");
            tag.AddToClassList(isWarm ? "qh-choice-tag--warm" : "qh-choice-tag--rushed");
            tag.pickingMode = PickingMode.Ignore;

            Label ttl = new Label(title);
            ttl.AddToClassList("qh-choice-title");
            ttl.pickingMode = PickingMode.Ignore;

            quoteLabel = new Label(quote);
            quoteLabel.AddToClassList("qh-choice-quote");
            quoteLabel.pickingMode = PickingMode.Ignore;

            btn.Add(tag);
            btn.Add(ttl);
            btn.Add(quoteLabel);
            return btn;
        }
    }
}
