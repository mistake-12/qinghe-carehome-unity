using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Controller for RightProfileDrawer.uxml V3.0:
    /// Swiss x Washi Monograph Drawer with zero header/tab overlap, Follow Camera & Bedside Memory
    /// Card Modal quick triggers, strictly vertical-only ScrollViews, Bedside Memory Card,
    /// dual-channel dialogue stream, and Qoder Memory & Dream Evolution view.
    /// </summary>
    public sealed class RightProfileDrawerController
    {
        public event Action OnDrawerClosed;
        public event Action<string> OnRoomFocusRequested;
        public event Action<string> OnFollowAgentRequested;
        public event Action<BedsideCueCardData, string, string> OnInspectCardModalRequested;
        public event Action<string, string, int> OnDreamDiffRequested;
        public event Action<string, PastLifeLandmarkViewModel> OnPastLifeLandmarkFocusRequested;

        private readonly VisualElement _drawerPanel;
        private readonly VisualElement _avatarBox;
        private readonly Label _avatarChar;
        private readonly Label _agentName;
        private readonly Label _agentRole;
        private readonly Label _agentFloor;
        private readonly Button _btnFocusRoom;
        private readonly Button _btnFollowAgent;
        private readonly Button _btnCardModal;
        private readonly Label _agentAction;
        private readonly Button _btnLandmarkStrip;
        private readonly Label _lblLandmarkEcho;
        private readonly Button _btnClose;

        private readonly Button _btnTabProfile;
        private readonly Button _btnTabDream;
        private readonly ScrollView _tabProfileScroll;
        private readonly ScrollView _tabDreamScroll;

        private readonly Label _meter1Title;
        private readonly Label _meter1Val;
        private readonly VisualElement _meter1Bar;
        private readonly Label _meter2Title;
        private readonly Label _meter2Val;
        private readonly VisualElement _meter2Bar;
        private readonly Label _meter3Title;
        private readonly Label _meter3Val;
        private readonly VisualElement _meter3Bar;

        private readonly BedsideMemoryCardView _memoryCardView;
        private readonly VisualElement _dialogueContainer;
        private readonly QoderDreamDiffView _dreamDiffView;
        private readonly SensesEvolutionChartElement _sensesChart;

        private bool _isOpen;
        private bool _showingDreamTab;
        private string _activeRoomId;
        private string _activeAgentId;
        private AgentProfileSnapshot _activeProfile;

        // Dirty caches to prevent per-tick DOM rebuilds and string allocations
        private string _lastDialogueAgentId;
        private int _lastDialogueCount = -1;
        private int _lastDialogueTailTick = -1;
        private string _lastDialogueTailText;
        private int _lastMeter1Pct = -1;
        private int _lastMeter2Val = -1;
        private int _lastMeter3Val = -1;
        private bool _lastMeterIsStaff;
        private bool _hasMeterCache;

        public VisualElement PanelElement => _drawerPanel;
        public bool IsOpen => _isOpen;
        public bool IsShowingDreamTab => _showingDreamTab;
        public string ActiveAgentId => _activeAgentId;

        public RightProfileDrawerController(VisualElement root)
        {
            _drawerPanel = root.Q<VisualElement>("drawer-panel");
            if (_drawerPanel != null) _drawerPanel.usageHints = UsageHints.GroupTransform;
            _avatarBox = root.Q<VisualElement>("avatar-monogram-box");
            _avatarChar = root.Q<Label>("lbl-avatar-char");
            _agentName = root.Q<Label>("lbl-agent-name");
            _agentRole = root.Q<Label>("lbl-agent-role");
            _agentFloor = root.Q<Label>("lbl-agent-floor");
            _btnFocusRoom = root.Q<Button>("btn-focus-agent-room");
            _btnFollowAgent = root.Q<Button>("btn-drawer-follow");
            _btnCardModal = root.Q<Button>("btn-drawer-card-modal");
            _agentAction = root.Q<Label>("lbl-agent-action");
            _btnLandmarkStrip = root.Q<Button>("btn-drawer-landmark");
            _lblLandmarkEcho = root.Q<Label>("lbl-drawer-landmark-echo");
            VisualElement lmIconHost = root.Q<VisualElement>("icon-drawer-landmark-host");
            if (lmIconHost != null)
            {
                lmIconHost.Clear();
                lmIconHost.Add(new PaperCraftIconElement(PaperCraftIconKind.CityLandmark, 13f, SwissPaperPalette.AccentKiln, 1.45f));
            }
            _btnClose = root.Q<Button>("btn-drawer-close");

            _btnTabProfile = root.Q<Button>("btn-tab-profile");
            _btnTabDream = root.Q<Button>("btn-tab-dream");
            _tabProfileScroll = root.Q<ScrollView>("tab-profile-scroll");
            _tabDreamScroll = root.Q<ScrollView>("tab-dream-scroll");

            ConfigureVerticalOnlyScroll(_tabProfileScroll);
            ConfigureVerticalOnlyScroll(_tabDreamScroll);

            _meter1Title = root.Q<Label>("lbl-meter-1-title");
            _meter1Val = root.Q<Label>("lbl-meter-1-val");
            _meter1Bar = root.Q<VisualElement>("bar-meter-1");
            _meter2Title = root.Q<Label>("lbl-meter-2-title");
            _meter2Val = root.Q<Label>("lbl-meter-2-val");
            _meter2Bar = root.Q<VisualElement>("bar-meter-2");
            _meter3Title = root.Q<Label>("lbl-meter-3-title");
            _meter3Val = root.Q<Label>("lbl-meter-3-val");
            _meter3Bar = root.Q<VisualElement>("bar-meter-3");

            _dialogueContainer = root.Q<VisualElement>("dialogue-stream-container");

            _memoryCardView = new BedsideMemoryCardView();
            _memoryCardView.OnPastLifeLandmarkFocusRequested += lm =>
            {
                if (lm != null && !string.IsNullOrEmpty(_activeAgentId))
                {
                    OnPastLifeLandmarkFocusRequested?.Invoke(_activeAgentId, lm);
                }
            };
            VisualElement cardMount = root.Q<VisualElement>("memory-card-mount");
            if (cardMount != null)
            {
                cardMount.Clear();
                cardMount.Add(_memoryCardView);
            }

            _dreamDiffView = new QoderDreamDiffView();
            _dreamDiffView.OnBranchSelectionChanged += (agentId, branch, day) =>
                OnDreamDiffRequested?.Invoke(agentId, branch, day);
            VisualElement dreamMount = root.Q<VisualElement>("dream-diff-mount");
            if (dreamMount != null)
            {
                dreamMount.Clear();
                dreamMount.Add(_dreamDiffView);
            }

            _sensesChart = new SensesEvolutionChartElement();
            VisualElement sensesMount = root.Q<VisualElement>("senses-chart-mount");
            if (sensesMount != null)
            {
                sensesMount.Clear();
                sensesMount.Add(_sensesChart);
            }

            WireEvents();
            SetOpenState(false);
        }

        public void OpenForAgent(AgentProfileSnapshot profile, AgentDreamBundle dreamBundle = null)
        {
            if (profile == null) return;

            _activeAgentId = profile.AgentId;
            UpdateProfile(profile);
            if (dreamBundle != null)
            {
                UpdateDreamBundle(dreamBundle);
            }

            SetOpenState(true);
        }

        public void UpdateProfile(AgentProfileSnapshot profile)
        {
            if (profile == null) return;

            _activeProfile = profile;
            _activeAgentId = profile.AgentId;
            _activeRoomId = profile.RoomId;

            bool isStaff = profile.Role != "resident";
            _avatarBox?.EnableInClassList("qh-avatar-monogram--staff", isStaff);

            if (_avatarChar != null)
            {
                _avatarChar.text = !string.IsNullOrEmpty(profile.Name) ? profile.Name.Substring(0, 1) : "青";
            }

            if (_agentName != null) _agentName.text = profile.Name ?? profile.AgentId;
            if (_agentRole != null) _agentRole.text = profile.RoleLabelZh ?? profile.Role;
            if (_agentFloor != null)
            {
                _agentFloor.text = !string.IsNullOrEmpty(profile.FloorLabelZh)
                    ? profile.FloorLabelZh
                    : FormatFloorTag(profile.FloorIndex);
            }

            if (_btnFocusRoom != null)
            {
                string roomTitle = string.IsNullOrEmpty(profile.RoomDisplayName)
                    ? (string.IsNullOrEmpty(profile.RoomId) ? "楼层走廊" : profile.RoomId)
                    : profile.RoomDisplayName;
                _btnFocusRoom.text = $"◎ {roomTitle}";
            }

            if (_btnCardModal != null)
            {
                _btnCardModal.style.display = profile.CueCard != null ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (_agentAction != null)
            {
                _agentAction.text = profile.ActionLabelZh ?? "日常活动中";
            }

            PastLifeLandmarkViewModel landmark = profile.PastLifeLandmark ?? profile.CueCard?.PastLifeLandmark;
            if (_btnLandmarkStrip != null)
            {
                bool showLandmark = !isStaff && landmark != null && !string.IsNullOrWhiteSpace(landmark.EchoLineZh);
                _btnLandmarkStrip.style.display = showLandmark ? DisplayStyle.Flex : DisplayStyle.None;
                if (showLandmark && _lblLandmarkEcho != null)
                {
                    _lblLandmarkEcho.text = landmark.EchoLineZh;
                }
            }

            UpdateMeters(profile, isStaff);
            // Inline drawer card hides its own duplicate landmark strip since the drawer header surfaces it across both tabs
            _memoryCardView.Bind(profile.CueCard, isStaff, landmark, showLandmarkStrip: false);
            RenderDialogueHistory(profile);
        }

        public void UpdateDreamBundle(AgentDreamBundle bundle)
        {
            _dreamDiffView.Bind(bundle);
            _sensesChart.SetData(bundle);
        }

        public void Close(bool notify = true)
        {
            if (!_isOpen) return;

            SetOpenState(false);
            if (notify)
            {
                OnDrawerClosed?.Invoke();
            }
        }

        public void SelectTab(bool showDreamTab)
        {
            _showingDreamTab = showDreamTab;
            _btnTabProfile?.EnableInClassList("qh-tab-btn--active", !showDreamTab);
            _btnTabDream?.EnableInClassList("qh-tab-btn--active", showDreamTab);
            _tabProfileScroll?.EnableInClassList("qh-tab-content--hidden", showDreamTab);
            _tabDreamScroll?.EnableInClassList("qh-tab-content--hidden", !showDreamTab);

            if (showDreamTab && !string.IsNullOrEmpty(_activeAgentId))
            {
                OnDreamDiffRequested?.Invoke(_activeAgentId, "direction_a", 14);
            }
        }

        private static void ConfigureVerticalOnlyScroll(ScrollView scroll)
        {
            if (scroll == null) return;
            scroll.mode = ScrollViewMode.Vertical;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.verticalScrollerVisibility = ScrollerVisibility.Auto;
            scroll.touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped;
        }

        private void WireEvents()
        {
            if (_btnClose != null) _btnClose.clicked += () => Close(true);
            if (_btnFocusRoom != null)
            {
                _btnFocusRoom.clicked += () =>
                {
                    if (!string.IsNullOrEmpty(_activeRoomId))
                    {
                        OnRoomFocusRequested?.Invoke(_activeRoomId);
                    }
                };
            }

            if (_btnFollowAgent != null)
            {
                _btnFollowAgent.clicked += () =>
                {
                    if (!string.IsNullOrEmpty(_activeAgentId))
                    {
                        OnFollowAgentRequested?.Invoke(_activeAgentId);
                    }
                };
            }

            if (_btnCardModal != null)
            {
                _btnCardModal.clicked += () =>
                {
                    if (_activeProfile?.CueCard != null)
                    {
                        OnInspectCardModalRequested?.Invoke(_activeProfile.CueCard, _activeProfile.Name, _activeProfile.RoomDisplayName);
                    }
                };
            }

            if (_btnLandmarkStrip != null)
            {
                _btnLandmarkStrip.clicked += () =>
                {
                    PastLifeLandmarkViewModel lm = _activeProfile?.PastLifeLandmark ?? _activeProfile?.CueCard?.PastLifeLandmark;
                    if (lm != null && !string.IsNullOrEmpty(_activeAgentId))
                    {
                        OnPastLifeLandmarkFocusRequested?.Invoke(_activeAgentId, lm);
                    }
                };
            }

            if (_btnTabProfile != null) _btnTabProfile.clicked += () => SelectTab(false);
            if (_btnTabDream != null) _btnTabDream.clicked += () => SelectTab(true);
        }

        private void SetOpenState(bool open)
        {
            _isOpen = open;
            if (_drawerPanel == null) return;

            _drawerPanel.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            _drawerPanel.EnableInClassList("qh-drawer-panel--open", open);
            _drawerPanel.pickingMode = open ? PickingMode.Position : PickingMode.Ignore;
        }

        private void UpdateMeters(AgentProfileSnapshot profile, bool isStaff)
        {
            int m1 = Mathf.RoundToInt(Mathf.Clamp01(profile.Mood) * 100f);
            float v2 = !isStaff ? (profile.Loneliness ?? 0f) : (profile.Burnout ?? 0f);
            float v3 = !isStaff
                ? (profile.Agitation ?? 0f)
                : (profile.SilenceBurnout.HasValue && profile.SilenceBurnout.Value > 0.001f
                    ? profile.SilenceBurnout.Value
                    : (profile.Fatigue ?? 0f));
            int m2 = Mathf.RoundToInt(v2 * 100f);
            int m3 = Mathf.RoundToInt(v3 * 100f);

            if (_hasMeterCache && _lastMeterIsStaff == isStaff && _lastMeter1Pct == m1 && _lastMeter2Val == m2 && _lastMeter3Val == m3)
            {
                return;
            }

            _hasMeterCache = true;
            _lastMeterIsStaff = isStaff;
            _lastMeter1Pct = m1;
            _lastMeter2Val = m2;
            _lastMeter3Val = m3;

            SetMeter(_meter1Title, _meter1Val, _meter1Bar, "情绪安稳度", profile.Mood, $"{m1}%");

            if (!isStaff)
            {
                SetMeter(_meter2Title, _meter2Val, _meter2Bar, "孤独感指数", v2, $"{v2:F2}");
                SetMeter(_meter3Title, _meter3Val, _meter3Bar, "烦躁 / 照护阻力 (RTC)", v3, $"{v3:F2}");
            }
            else
            {
                string thirdLabel = profile.SilenceBurnout.HasValue && profile.SilenceBurnout.Value > 0.001f
                    ? "沉默耗竭 (Regime 2)"
                    : "生理疲劳度";
                SetMeter(_meter2Title, _meter2Val, _meter2Bar, "情绪耗竭指数", v2, $"{v2:F2}");
                SetMeter(_meter3Title, _meter3Val, _meter3Bar, thirdLabel, v3, $"{v3:F2}");
            }
        }

        private static void SetMeter(
            Label titleLabel,
            Label valueLabel,
            VisualElement fillBar,
            string title,
            float normalized01,
            string formattedValue)
        {
            if (titleLabel != null) titleLabel.text = title;
            if (valueLabel != null) valueLabel.text = formattedValue;
            if (fillBar != null)
            {
                float pct = Mathf.Clamp01(normalized01) * 100f;
                fillBar.style.width = new Length(pct, LengthUnit.Percent);
            }
        }

        private void RenderDialogueHistory(AgentProfileSnapshot profile)
        {
            if (_dialogueContainer == null) return;

            int count = profile.DialogueHistory != null ? profile.DialogueHistory.Count : 0;
            int tailTick = count > 0 ? profile.DialogueHistory[count - 1].Tick : -1;
            string tailText = count > 0 ? profile.DialogueHistory[count - 1].Text : null;
            if (string.Equals(_lastDialogueAgentId, profile.AgentId, StringComparison.Ordinal)
                && _lastDialogueCount == count
                && _lastDialogueTailTick == tailTick
                && string.Equals(_lastDialogueTailText, tailText, StringComparison.Ordinal))
            {
                return;
            }

            _lastDialogueAgentId = profile.AgentId;
            _lastDialogueCount = count;
            _lastDialogueTailTick = tailTick;
            _lastDialogueTailText = tailText;

            _dialogueContainer.Clear();
            if (profile.DialogueHistory == null || profile.DialogueHistory.Count == 0)
            {
                Label empty = new Label("暂无近期双通道沟通记录。");
                empty.AddToClassList("qh-label-muted");
                empty.style.whiteSpace = WhiteSpace.Normal;
                _dialogueContainer.Add(empty);
                return;
            }

            int start = Math.Max(0, profile.DialogueHistory.Count - 12);
            for (int i = profile.DialogueHistory.Count - 1; i >= start; i--)
            {
                DialogueEntryData entry = profile.DialogueHistory[i];
                VisualElement item = new VisualElement();
                item.AddToClassList("qh-dialogue-item");

                bool isWarm = entry.Severity == "warm" || entry.Channel == "person_centered";
                bool isWarn = entry.Severity == "warn" || entry.Severity == "alert"
                    || entry.Channel == "rtc_alert" || entry.Channel == "elderspeak";
                item.EnableInClassList("qh-dialogue-item--warm", isWarm);
                item.EnableInClassList("qh-dialogue-item--warn", isWarn);

                VisualElement meta = new VisualElement();
                meta.AddToClassList("qh-dialogue-meta");
                Label speaker = new Label($"{entry.SpeakerName} · {entry.Timestamp}");
                speaker.AddToClassList("qh-dialogue-speaker");
                Label channel = new Label(TranslateChannel(entry.Channel));
                channel.AddToClassList("qh-dialogue-channel");
                meta.Add(speaker);
                meta.Add(channel);

                Label body = new Label(entry.Text);
                body.AddToClassList("qh-dialogue-text");

                item.Add(meta);
                item.Add(body);
                _dialogueContainer.Add(item);
            }
        }

        private static string FormatFloorTag(int floorIndex)
        {
            switch (floorIndex)
            {
                case 0: return "1F 厨餐大堂·庭院";
                case 1: return "2F 康复疗养厅";
                case 2: return "3F 大型活动厅";
                case 3: return "4F 阳光花房";
                default: return $"{floorIndex + 1}F";
            }
        }

        private static string TranslateChannel(string channel)
        {
            switch (channel)
            {
                case "person_centered": return "言语 · 以人为本";
                case "nonverbal": return "非言语 · 温和安抚";
                case "task_only": return "言语 · 事务指令";
                case "elderspeak": return "警示 · 幼稚化口吻";
                case "rtc_alert": return "警示 · 照护阻力";
                case "proactive_round": return "主动微巡访";
                case "supervisor_chat": return "组长共情巡查";
                default: return "日常互动";
            }
        }
    }
}
