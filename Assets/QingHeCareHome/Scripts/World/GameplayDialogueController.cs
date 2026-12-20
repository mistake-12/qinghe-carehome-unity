using System;
using System.Collections.Generic;
using QingHeCareHome.Bridge;
using QingHeCareHome.Core;
using UnityEngine;

namespace QingHeCareHome.World
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(140)]
    public sealed class GameplayDialogueController : MonoBehaviour
    {
        public static GameplayDialogueController Instance { get; private set; }
        public DialogueSessionSnapshot ActiveSession => session;
        internal bool IsSubmittingChoice => selecting;
        internal bool WasSelectedThisFrame => lastSelectedFrame == Time.frameCount;
        internal bool WasClosedThisFrame => lastClosedFrame == Time.frameCount;
        [field: NonSerialized] public bool IsSessionOpen { get; private set; }
        [field: NonSerialized] public event Action<DialogueSessionSnapshot> OnSessionUpdated;
        [field: NonSerialized] public event Action<DialogueTurnFeedback> OnTurnFeedbackRaised;
        [field: NonSerialized] public event Action<WorldEmpathyFeedbackEvent> OnWorldEmpathyFeedbackRaised;

        [NonSerialized] private DialogueSessionSnapshot session;
        [NonSerialized] private readonly List<DialogueHistoryEntry> history = new List<DialogueHistoryEntry>(9);
        [NonSerialized] private readonly Dictionary<string, float> trustByResident = new Dictionary<string, float>();
        [NonSerialized] private ICareHomeRuntimeService runtime;
        [NonSerialized] private WorldBridgeBinder binder;
        [NonSerialized] private RoleplayController roleplay;
        [NonSerialized] private DioramaInteractionEffects interaction;
        [NonSerialized] private MetropolisEmpathySpectacleController spectacle;
        [NonSerialized] private RoleplayInteractKind entry;
        [NonSerialized] private bool selecting;
        [NonSerialized] private int pendingVersion;
        [NonSerialized] private ABMLiveClient submittingClient;
        [NonSerialized] private int lastSelectedFrame = -1, lastClosedFrame = -1;
        [NonSerialized] private CharacterMotionPresenter posedResident;
        [NonSerialized] private Transform nodBone;
        [NonSerialized] private Quaternion baseNod, appliedNod, baseFacing, appliedFacing;
        [NonSerialized] private AgentStateDto bubbledState;
        [NonSerialized] private string priorBubble, priorChannel, priorSeverity, currentBubble;
        [NonSerialized] private float poseUntil, bubbleUntil;
        [NonSerialized] private bool warmPose;

        private void OnEnable()
        {
            if (!Instance) Instance = this;
            else if (Instance != this)
            {
                enabled = false;
                return;
            }
            roleplay = GetComponent<RoleplayController>();
        }

        private void OnDisable()
        {
            if (Instance == this) Instance = null;
            CloseSession();
            ClearPosture();
            ClearBubble();
        }

        private bool ResolvePeers()
        {
            if (!binder) binder = FindObjectOfType<WorldBridgeBinder>();
            var liveRuntime = binder ? binder.Runtime : WorldRuntimeLookup.Resolve();
            if (liveRuntime == null) return false;
            if (!ReferenceEquals(liveRuntime, runtime)) trustByResident.Clear();
            runtime = liveRuntime;
            if (!roleplay) roleplay = FindObjectOfType<RoleplayController>();
            if (!spectacle) spectacle = FindObjectOfType<MetropolisEmpathySpectacleController>();
            if (!interaction) interaction = FindObjectOfType<DioramaInteractionEffects>();
            return true;
        }

        internal static AgentStateDto FindResident(ICareHomeRuntimeService service, string id)
        {
            var agents = service?.CurrentFrame?.agents;
            if (agents == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < agents.Length; i++)
                if (agents[i]?.agent_id == id && agents[i].role == Role.resident) return agents[i];
            return null;
        }

        internal static AgentStaticDto FindProfile(ICareHomeRuntimeService service, string id)
        {
            var profiles = service?.Metadata?.agents_static;
            if (profiles == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < profiles.Length; i++)
                if (profiles[i]?.agent_id == id) return profiles[i];
            return null;
        }

        internal static ResidentCognitiveTier ResolveTier(AgentStaticDto person, AgentStateDto state)
        {
            string stage = person?.cognitive_stage;
            string archetype = person?.archetype ?? state?.archetype;
            if (IsDementia(stage) || IsDementia(archetype)) return ResidentCognitiveTier.Dementia;
            return stage is "mci" or "res_mci_walker" || archetype is "mci" or "res_mci_walker"
                ? ResidentCognitiveTier.Mci : ResidentCognitiveTier.Intact;
        }

        private static bool IsDementia(string classification) =>
            classification is "severe_dementia" or "moderate_dementia" or "res_dementia_wheelchair" or "res_high_dep_bed";

        internal static string CognitiveLabel(ResidentCognitiveTier tier) => tier switch
        {
            ResidentCognitiveTier.Dementia => "失智照护",
            ResidentCognitiveTier.Mci => "轻度认知 (MCI)",
            _ => "认知完好"
        };

        private static string First(string[] values) => values != null && values.Length > 0 ? values[0] : null;

        public bool TryBeginSession(string residentAgentId, RoleplayRole role, RoleplayInteractKind entryAction = RoleplayInteractKind.TalkToResident)
        {
            if (entryAction == RoleplayInteractKind.WaterfrontContemplation) return TryBeginWaterfrontContemplation(role);
            if (selecting || !ResolvePeers()) return false;
            var resident = FindResident(runtime, residentAgentId);
            return resident != null && Open(resident, role, entryAction);
        }

        public bool TryBeginWaterfrontContemplation(RoleplayRole role)
        {
            if (selecting || role == RoleplayRole.Caregiver || !ResolvePeers()) return false;
            string featuredId = spectacle ? spectacle.ActiveLandmarkAgentId : null;
            if (featuredId != "RES_01" && featuredId != "RES_02" && featuredId != "RES_07")
            {
                float x = roleplay && roleplay.IsActive ? roleplay.PlayerPosition.x : 0f;
                featuredId = x < -20f ? "RES_01" : x > 26f ? "RES_07" : "RES_02";
            }
            var resident = FindResident(runtime, featuredId) ?? FindResident(runtime, "RES_02") ??
                FindResident(runtime, "RES_01") ?? FindResident(runtime, "RES_07");
            if (resident == null || !Open(resident, role, RoleplayInteractKind.WaterfrontContemplation)) return false;
            roleplay?.SetSeatedPose(true, 24f);
            return true;
        }

        private bool Open(AgentStateDto resident, RoleplayRole role, RoleplayInteractKind action)
        {
            CloseSession();
            var profile = FindProfile(runtime, resident.agent_id);
            var card = profile?.cue_card;
            var cognition = ResolveTier(profile, resident);
            string roomId = action == RoleplayInteractKind.WaterfrontContemplation ? GameplaySpatialNavigator.Courtyard : resident.room_id;
            string roomName = roomId;
            var assembler = binder ? binder.Assembler : null;
            if (roomId != null && assembler && assembler.RoomLayouts.TryGetValue(roomId, out var layout))
                roomName = layout.DisplayName;
            var landmark = spectacle ? spectacle.GetOrAssignPastLifeLandmark(resident.agent_id, resident.name, First(card?.biographical_anchors)) : default;
            var senses = runtime.GetDream(resident.agent_id)?.comparison?.day14_direction_a_senses;
            if (!trustByResident.TryGetValue($"{runtime.Metadata?.run_id}:{role}:{resident.agent_id}", out float trust)) trust = Sense01(senses?.security, .52f);
            entry = action;
            history.Clear();
            session = new DialogueSessionSnapshot
            {
                SessionId = "roleplay_" + Guid.NewGuid().ToString("N"),
                IsActive = true, PlayerRole = role,
                PlayerRoleLabelZh = role == RoleplayRole.Caregiver ? "一线护工" : role == RoleplayRole.VisitingFamily ? "探访家属" : "轮椅共情长辈",
                ResidentAgentId = resident.agent_id, ResidentNameZh = card?.preferred_name ?? resident.name ?? resident.agent_id,
                RoomId = roomId, RoomDisplayNameZh = action == RoleplayInteractKind.WaterfrontContemplation ? "运河亲水观城栈道" : roomName,
                CognitiveTier = cognition, CognitiveLabelZh = CognitiveLabel(cognition),
                HasCueCard = card != null, CueCardPreferredNameZh = card?.preferred_name,
                CueCardBioHintZh = First(card?.biographical_anchors), CueCardSoothingTopicZh = First(card?.soothing_topics),
                CueCardTabooHintZh = First(card?.communication_taboos), CueCardCarePrefZh = card?.care_preferences,
                PastLifeLandmark = landmark, HasPastLifeLandmark = !string.IsNullOrEmpty(landmark.LandmarkId),
                CurrentTurn = 1, TotalPlannedTurns = 3, Trust01 = trust,
                SensesBelonging01 = Sense01(senses?.belonging, (float)(1d - (resident.loneliness ?? .45d))),
                SensesContinuity01 = Sense01(senses?.continuity, .52f)
            };
            ReadLiveState(session, resident);
            BuildTurn(session);
            if (resident.action == "waiting_for_visit" && !string.IsNullOrEmpty(resident.bubble_text))
                session.ResidentLineZh = resident.bubble_text;
            AddResidentLine(session);
            IsSessionOpen = true;
            lastClosedFrame = -1;
            OnSessionUpdated?.Invoke(session);
            return true;
        }

        private static float Sense01(double? value, float fallback) => value.HasValue ? Mathf.Clamp01((float)value.Value / 6f) : fallback;

        private static void ReadLiveState(DialogueSessionSnapshot snapshot, AgentStateDto resident)
        {
            if (resident == null) return;
            snapshot.Mood01 = Mathf.Clamp01((float)resident.mood);
            snapshot.Loneliness01 = Mathf.Clamp01((float)(resident.loneliness ?? 1d - resident.mood));
            snapshot.Agitation01 = Mathf.Clamp01((float)(resident.agitation ?? 1d - resident.mood));
            snapshot.CurrentActivityLabelZh = resident.action switch
            {
                "sleep" or "sleeping" or "nap" => "安静休息",
                "waiting_for_care" => "等待床旁照护",
                "read" or "reading" => "窗边读报",
                "garden" or "outdoor" or "walk" or "walking" => "园中散步",
                "meal" or "eating" or "dine" => "慢慢用餐",
                "rehab" or "therapy" => "康复练习",
                _ => resident.pose switch
                {
                    "wheelchair_sit" => "坐在轮椅上小憩",
                    "walk" => "在院内漫步",
                    "lying" => "床边休息",
                    _ => "在熟悉的地方小憩"
                }
            };
        }

        public bool SelectOptionByIndex(int optionIndex)
        {
            if (!IsSessionOpen || session == null || session.IsCompleted || selecting ||
                optionIndex < 0 || optionIndex >= session.Options.Count) return false;
            return Select(session.Options[optionIndex]);
        }

        public bool SelectOptionById(string optionId)
        {
            if (!IsSessionOpen || session == null || session.IsCompleted || selecting || string.IsNullOrEmpty(optionId)) return false;
            for (int i = 0; i < session.Options.Count; i++)
                if (session.Options[i].OptionId == optionId) return Select(session.Options[i]);
            return false;
        }

        public void CloseSession()
        {
            if (!IsSessionOpen) return;
            IsSessionOpen = false;
            pendingVersion++;
            selecting = false;
            lastClosedFrame = Time.frameCount;
            if (session != null) session.IsActive = false;
            OnSessionUpdated?.Invoke(session);
        }

        public DialogueTurnFeedback RunAutomatedBranchForQa(string residentAgentId, RoleplayRole role, int[] optionIndicesPerTurn,
            bool keepOpenOnLastTurn = false)
        {
            bool started = string.IsNullOrEmpty(residentAgentId) && role != RoleplayRole.Caregiver
                ? TryBeginWaterfrontContemplation(role) : TryBeginSession(residentAgentId, role);
            if (!started) return null;
            if (optionIndicesPerTurn != null)
                for (int i = 0; i < Mathf.Min(3, optionIndicesPerTurn.Length); i++)
                    if (!SelectOptionByIndex(optionIndicesPerTurn[i])) break;
            var feedback = session.LastFeedback;
            if (!keepOpenOnLastTurn) CloseSession();
            return feedback;
        }

        private void AddResidentLine(DialogueSessionSnapshot snapshot)
        {
            history.Add(new DialogueHistoryEntry
            {
                TurnNumber = snapshot.CurrentTurn, SpeakerNameZh = entry == RoleplayInteractKind.WaterfrontContemplation ?
                    "河畔心声" : snapshot.ResidentNameZh, UtteranceZh = snapshot.ResidentLineZh,
                Tone = snapshot.LastFeedback?.ChosenTone ?? DialogueChoiceTone.GentleRespect
            });
            snapshot.History = history.ToArray();
        }

        private enum Tone { Anchor, Warm, Respect, Rush }

        private void BuildTurn(DialogueSessionSnapshot d)
        {
            string topic = d.CueCardSoothingTopicZh ?? "年轻时喜欢做的事";
            string place = d.HasPastLifeLandmark ? d.PastLifeLandmark.TitleZh : "河对岸的旧街";
            bool rushed = d.LastFeedback?.ChosenTone == DialogueChoiceTone.RushedEfficiency;
            d.SceneContextCaptionZh = entry == RoleplayInteractKind.WaterfrontContemplation
                ? "河风掠过雪松栏杆。白色车流一辆接一辆，从青碧的运河对岸亮过去。"
                : entry == RoleplayInteractKind.InspectMemoryCard && d.CurrentTurn == 1
                    ? "你在灯下翻开床头卡。纸角微翘，最上面写着长辈希望被怎样称呼。"
                    : roleplay && roleplay.IsInExteriorPark ? "池面把日光送到衣袖上，远处桥板传来轻轻的脚步声。"
                    : "白纱帘缓缓落下，窗边的光挪到了半盏温水旁。";
            d.ResidentBodyCueZh = rushed ? "目光避开来人，两只手把被角攥在一起。" : d.CognitiveTier switch
            {
                ResidentCognitiveTier.Dementia => "捻着袖口，等一等才把视线抬起来。",
                ResidentCognitiveTier.Mci => "想了一会儿，手指在膝上轻轻画出一个熟悉的形状。",
                _ => "把杯把转向来人，留了一小块可以坐下的位置。"
            };
            if (entry == RoleplayInteractKind.WaterfrontContemplation) { BuildWaterfront(d, place); return; }
            if (d.PlayerRole == RoleplayRole.VisitingFamily) { BuildFamily(d, topic, place); return; }
            if (d.PlayerRole == RoleplayRole.ResidentWheelchair) { BuildPeer(d, topic, place); return; }

            string taboo = d.CueCardTabooHintZh ?? "先告诉我你要做什么";
            if (d.CurrentTurn == 1)
            {
                d.ResidentLineZh = d.CognitiveTier switch
                {
                    ResidentCognitiveTier.Dementia => "你要做什么？先等一下……让我看看你。",
                    ResidentCognitiveTier.Mci => "我忘了今天是星期几。你坐近一点，我想认出你的声音。",
                    _ => "今天做什么，先跟我说一声吧。窗边这一会儿，我还想再坐坐。"
                };
                SetOptions(d,
                    Option(Tone.Anchor, "循着记忆卡轻声问候", $"您好，{d.ResidentNameZh}。我听说您喜欢聊{topic}。我能坐在这里听一会儿吗？", "记忆卡共鸣", topic, landmark: true, bloom: true),
                    Option(Tone.Respect, "俯身等一句同意", "我把要用的东西先放在这里。您愿意的时候点个头，我们从您选的那一件开始。", "自主与同意", d.CueCardCarePrefZh, bloom: true),
                    Option(Tone.Rush, "催促完成床旁照护", "先照我说的做吧，后面还有几间房等着。来，把手抬起来，咱们赶快做完。", $"触及避忌 · {taboo}", taboo));
            }
            else if (d.CurrentTurn == 2 && rushed)
            {
                d.ResidentLineZh = d.CognitiveTier == ResidentCognitiveTier.Dementia ? "别拉我。我……还没有准备好。" :
                    "你刚才已经替我决定了。手先放下吧，我需要知道接下来会发生什么。";
                SetOptions(d,
                    Option(Tone.Anchor, "停下致歉再翻记忆卡", $"刚刚我太急了，把您吓到了。我先退开。若您愿意，我们就聊聊{topic}，等您说可以再继续。", "伦理修复 · 承认伤害", topic, bloom: true),
                    Option(Tone.Rush, "继续按流程催促", "再拖下去就轮不到下一间了。您别管刚才的事，先按我说的做。", "效率催促 · 拒绝修复", taboo));
            }
            else if (d.CurrentTurn == 2)
            {
                d.ResidentLineZh = d.CognitiveTier == ResidentCognitiveTier.Dementia ? $"我记得那儿，{place}。光很亮。你听我说吗？" :
                    $"说起{topic}，我就会想起{place}。还没进门，隔老远就知道自己到了哪儿。";
                SetOptions(d,
                    Option(Tone.Anchor, "请长辈说说旧日地标", $"您想到{place}的时候，最先听见的是什么？我很想听听您记得的那一刻。", "旧日地标 · 共鸣", place, landmark: true, bloom: true),
                    Option(Tone.Respect, "顺着动作等一等", "您可以先想一会儿。要是愿意，我们把刚才那一步一起做完，您带着我做。", "照护节奏", topic));
            }
            else
            {
                bool repaired = d.History != null && d.History.Count > 1 && d.History[1].Tone == DialogueChoiceTone.RushedEfficiency && !rushed;
                d.ResidentLineZh = rushed ? "我的手还在抖。今天剩下的事，能让我自己选吗？" : repaired ?
                    "你刚才退开的那一步，我知道。现在把杯子递给我吧，我自己拿。" :
                    "故事还没说完，不过不急。今天这杯水，我想自己端起来。你在旁边就好。";
                SetOptions(d,
                    Option(Tone.Anchor, rushed ? "归还决定权并再致歉" : "让长辈自己端起杯子",
                        $"刚才的每一步都由您来定。把{place}的故事留在今晚，等您愿意，下回再接着告诉我。", "尊严与照护 · 今夜织梦", place, landmark: true, bloom: true, dream: true),
                    Option(Tone.Respect, "约好明日的照护顺序", "我记得了，先说明，再等您点头。明天我会照这个顺序来，您随时都可以喊停。", "稳定与信任", d.CueCardCarePrefZh ?? topic, bloom: true, dream: true),
                    Option(Tone.Rush, "匆忙结束记录", "先到这里，我还得去交班。剩下的我替您写在记录里。", "效率催促", taboo));
            }
        }

        private void BuildFamily(DialogueSessionSnapshot d, string topic, string place)
        {
            if (d.CurrentTurn == 1)
            {
                d.ResidentLineZh = d.CognitiveTier switch
                {
                    ResidentCognitiveTier.Dementia => "这个声音，我认得。你坐这儿，好不好？",
                    ResidentCognitiveTier.Mci => "我还在想你是哪趟车来的。记不清也好，你这会儿就在这里。",
                    _ => "把外套放下吧。你不必一下子把这个星期的事都讲完。"
                };
                var tea = Option(Tone.Warm, "把另一只茶杯放近", "我不赶车。茶凉过一回也没关系，我给你续一点。今天我想和你一起坐坐。", "陪坐品茶", topic, RoleplayInteractKind.SitForTea, bloom: true);
                var memory = Option(Tone.Anchor, "递来熟悉的小物件", $"路上碰见一件东西，我忽然想起你说的{topic}。你愿意再讲给我听一次吗？", "私密家常", topic, landmark: true, bloom: true);
                if (entry == RoleplayInteractKind.PushWheelchairStroll || (roleplay && roleplay.IsInExteriorPark))
                    SetOptions(d, tea, memory, Option(Tone.Warm, "先问能不能推你过去",
                        "桥上有风。你想坐着看看，还是让我推你过去？等你点了头，我才松开刹车。",
                        "推轮椅游园", topic, RoleplayInteractKind.PushWheelchairStroll, landmark: true, bloom: true));
                else if (runtime.ActiveMode == DataSourceMode.Live && runtime.Metadata?.inference_mode == "qoder_cloud")
                    SetOptions(d, tea, memory, Option(Tone.Respect, "问问住得怎么样",
                        "这阵子在院里住得怎么样？今天哪些时候让你觉得舒服，或者不太自在？", "居住感受", "住在这里的感受"));
                else SetOptions(d, tea, memory);
            }
            else if (d.CurrentTurn == 2)
            {
                if (d.AskingAboutHome)
                {
                    SetOptions(d,
                        Option(Tone.Respect, "听听独处时的感受", "有人的时候和自己待着的时候，你心里有什么不同？有没有想找人却说不上话的时候，还是一个人也挺好？", "居住感受", "独处和陪伴"),
                        Option(Tone.Warm, "问问能不能自己做主", "在这儿过日子，哪些事能自己做主？有没有想按自己步调来的时候？", "居住感受", "自主选择"));
                    return;
                }
                d.ResidentLineZh = $"说到{place}，我想起以前的风。现在我坐得久了，手也想摸一摸栏杆外的风。";
                SetOptions(d,
                    Option(Tone.Anchor, "拾起地标里的旧时光", $"你说{place}那天的光是什么颜色？这回我慢慢听，你想到哪里就说到哪里。", "旧日地标", place, landmark: true, bloom: true),
                    Option(Tone.Warm, "推轮椅去荷池和运河边", "我们到荷池木拱桥上走走，再到运河边看看。出发前我数到三，觉得风大了，你就叫我停。", "推轮椅游园", place, RoleplayInteractKind.PushWheelchairStroll, bloom: true),
                    Option(Tone.Respect, "在茶边再等一会儿", "我们也可以就留在这儿。你不想走，我就再坐一会儿，等你把这一口茶喝完。", "陪坐品茶", topic, RoleplayInteractKind.SitForTea));
            }
            else
            {
                if (d.AskingAboutHome)
                {
                    SetOptions(d,
                        Option(Tone.Respect, "听听心里盼的改变", "如果院里愿意听你说，你最希望保留什么、改变什么？你觉得自己在这儿算有归属吗？", "居住感受", "归属和改变"),
                        Option(Tone.Warm, "留一点安静的时间", "你还有什么想让我知道的吗？不想说也没关系，我陪你坐会儿。", "居住感受", "陪伴"));
                    return;
                }
                d.ResidentLineZh = d.LastFeedback?.ChosenTone == DialogueChoiceTone.WarmCompanionship ?
                    "你推得慢，我还能数桥下的光。下次来，还是这条路吗？" :
                    "天快暗了。杯子里的热气不多了，不过刚才说过的话，我还想记住。";
                SetOptions(d,
                    Option(Tone.Warm, "约好下午两点再来", $"下一个下午两点，我带着老照片来看你，咱们再聊{topic}，好不好？", "探访约定", topic, landmark: true, bloom: true, dream: true),
                    Option(Tone.Anchor, "请留一件事给下次", $"也给我留一个关于{topic}的故事吧。你不用记得全部，记得哪一句，我们就从那一句接下去。", "家人间的记忆", topic, landmark: true, bloom: true, dream: true));
            }
        }

        private static void BuildPeer(DialogueSessionSnapshot d, string topic, string place)
        {
            if (d.CurrentTurn == 1)
            {
                d.ResidentLineZh = d.CognitiveTier == ResidentCognitiveTier.Dementia ?
                    "坐这儿吧。太阳……在这边。" : "你也喜欢在这个高度看花吗？叶子底下，光从薄的地方透过来。";
                SetOptions(d,
                    Option(Tone.Warm, "把一角光分给对方", "我也坐得低，看见的是叶子的背面。你看这一片，光从这边照过去，有两种颜色。", "院友并肩", topic, bloom: true),
                    Option(Tone.Anchor, "从熟悉的手艺说起", $"我听你提过{topic}。换了我，怕是连开头都不知道，你愿不愿教我听懂一点？", "记忆卡共鸣", topic, landmark: true, bloom: true));
            }
            else if (d.CurrentTurn == 2)
            {
                d.ResidentLineZh = $"从前经过{place}，我总觉得自己还有许多事要做。如今也有，就是步子小了。";
                SetOptions(d,
                    Option(Tone.Anchor, "问起旧城的一声回音", $"那你在{place}最想听见的声音是什么？我陪你听，慢一点也来得及。", "旧日地标", place, landmark: true, bloom: true),
                    Option(Tone.Warm, "坐近些听完这段回忆", $"你刚说到{topic}。慢慢说，我把轮子停稳了，省得风把后半句带走。", "相伴倾听", topic));
            }
            else
            {
                d.ResidentLineZh = "明天我也到这儿来。你先到的话，帮我把有光的这边留一小块。";
                SetOptions(d,
                    Option(Tone.Warm, "给老朋友留一处光", $"我记得，给你留向着{place}的那一边。你一来，我们就一起把今天的故事讲完。", "院友相约 · 今夜织梦", place, landmark: true, bloom: true, dream: true),
                    Option(Tone.Anchor, "把这句慢慢带回房里", "有个人肯等我把一句话讲完，这一天就好过多了。明天我们还挨在一起坐。", "彼此作伴", topic, bloom: true, dream: true));
            }
        }

        private static void BuildWaterfront(DialogueSessionSnapshot d, string place)
        {
            d.ResidentBodyCueZh = "扶手与栏杆之间，目光贴着河面缓缓向白桥移动。";
            if (d.CurrentTurn == 1)
            {
                d.ResidentLineZh = "坐下来，河面就与眼睛齐平了。这么远的车灯，原来一盏接着一盏。";
                SetOptions(d,
                    Option(Tone.Warm, "把一刻钟留给流水", "我不急着起身。旧日过河时没顾上看的水纹，我想在这里慢慢看一回。", "河畔观城", "运河水纹", RoleplayInteractKind.WaterfrontContemplation, bloom: true),
                    Option(Tone.Anchor, "从白桥的倒影认路", $"桥影在水里断了一下又接上了。再望远一点，{place}是不是就在那头？", "旧日地标", place, landmark: true, bloom: true));
            }
            else if (d.CurrentTurn == 2)
            {
                d.ResidentLineZh = $"隔着河看{place}，好像还听得到年轻时熟悉的声音。闭上眼，它比眼前的灯更近。";
                SetOptions(d,
                    Option(Tone.Anchor, "点亮对岸那道旧光", $"替{place}留一盏灯吧。河风吹不到它，回去的路上我还看得见。", "旧日地标灯塔", place, landmark: true, bloom: true),
                    Option(Tone.Respect, "听一会儿车轮过桥", $"我想再等一辆车过桥。它的声音会和{place}的记忆挨在一起，一直留在这里。", "河畔静听", place));
            }
            else
            {
                d.ResidentLineZh = "水还在走。我没追它，今天在这里坐了够久，也看见了够多。";
                SetOptions(d,
                    Option(Tone.Anchor, "把河上的灯带进梦里", $"今夜梦见{place}时，就让那一盏灯亮着。醒来以后，我还能沿着那点暖光认出回来的路。", "今夜织梦 · 点亮地标", place, landmark: true, bloom: true, dream: true),
                    Option(Tone.Warm, "约自己明天再来看水", "明早来的人还是我。座位留在这里，不论天晴下雨，我都想回来看看河。", "河畔相约 · 今夜织梦", place, landmark: true, bloom: true, dream: true));
            }
        }

        private static DialogueBranchOption Option(Tone tone, string title, string line, string tag, string topic,
            RoleplayInteractKind action = RoleplayInteractKind.None, bool landmark = false, bool bloom = false, bool dream = false)
        {
            return new DialogueBranchOption
            {
                Tone = (DialogueChoiceTone)tone, TitleZh = title, LinePreviewZh = line, EthicsTagZh = tag, TopicAnchorZh = topic,
                LegacyStyle = tone == Tone.Rush ? CaregiverDialogueStyle.RushedPrompt : CaregiverDialogueStyle.PatientReminisce,
                TriggerAction = action, IlluminatesLandmark = landmark, TriggersWatercolorBloom = bloom, WritesToDreamTrail = dream
            };
        }

        private static void SetOptions(DialogueSessionSnapshot d, params DialogueBranchOption[] options)
        {
            for (int i = 0; i < options.Length; i++)
            {
                options[i].Index = i;
                options[i].OptionId = $"{d.SessionId}_t{d.CurrentTurn}_{i}";
            }
            d.Options = options;
        }

        private bool Select(DialogueBranchOption option)
        {
            var d = session;
            var resident = FindResident(runtime, d.ResidentAgentId);
            if (resident == null) return false;
            ReadLiveState(d, resident);
            bool waterfront = entry == RoleplayInteractKind.WaterfrontContemplation;
            var choice = new RoleplayDialogueChoiceDto
            {
                resident_agent_id = d.ResidentAgentId, room_id = waterfront ? GameplaySpatialNavigator.Courtyard : resident.room_id,
                player_role = d.PlayerRole, style = option.LegacyStyle, topic_chosen = option.TopicAnchorZh ?? "",
                request_id = option.OptionId, session_id = d.SessionId, turn = d.CurrentTurn,
                tone = option.Tone.ToString(), line_zh = option.LinePreviewZh ?? "", action = option.TriggerAction.ToString(),
                intent = option.EthicsTagZh == "探访约定" ? "promise" : "talk"
            };
            selecting = true;
            if (runtime.ActiveMode == DataSourceMode.Live && runtime is CareHomeRuntimeService bridge)
            {
                int version = ++pendingVersion;
                submittingClient = bridge.Live;
                d.WaitingForResident = true;
                OnSessionUpdated?.Invoke(d);
                bridge.SubmitLiveChoice(choice, resolved =>
                {
                    if (!this || version != pendingVersion || session != d || !IsSessionOpen) return;
                    d.WaitingForResident = false;
                    if (resolved == null)
                    {
                        selecting = false;
                        d.ResidentBodyCueZh = "未收到回复，重试同一选项可查询原结果。";
                        OnSessionUpdated?.Invoke(d);
                        return;
                    }
                    FinishChoice(option, resolved, true);
                });
                return true;
            }
            return FinishChoice(option, runtime.SubmitRoleplayDialogue(choice), false);
        }

        private bool FinishChoice(DialogueBranchOption option, RoleplayDialogueOutcomeDto outcome, bool live)
        {
            try
            {
                var d = session;
                var resident = FindResident(runtime, d.ResidentAgentId);
                if (resident == null) return false;
                float moodBefore = d.Mood01;
                float trustBefore = d.Trust01;
                bool waterfront = entry == RoleplayInteractKind.WaterfrontContemplation;
                if (outcome == null) return false;

                resident = FindResident(runtime, d.ResidentAgentId) ?? resident;
                ReadLiveState(d, resident);
                d.Mood01 = Mathf.Clamp01((float)outcome.new_mood);
                d.Agitation01 = Mathf.Clamp01((float)outcome.new_agitation);
                if (live) d.Loneliness01 = Mathf.Clamp01((float)outcome.new_loneliness);
                bool consent = !live || outcome.decision == "accept";
                bool warm = option.Tone != DialogueChoiceTone.RushedEfficiency && (!live || (outcome.decision != "decline" && outcome.decision != "defer"));
                float trustGain = option.Tone switch
                {
                    DialogueChoiceTone.EmpatheticAnchor => .16f,
                    DialogueChoiceTone.WarmCompanionship => .13f,
                    DialogueChoiceTone.GentleRespect => .095f,
                    _ => -.18f
                };
                if (warm && d.LastFeedback?.ChosenTone == DialogueChoiceTone.RushedEfficiency) trustGain += .035f;
                d.Trust01 = live ? Mathf.Clamp01((float)outcome.new_trust) : Mathf.Clamp01(trustBefore + trustGain);
                trustByResident[$"{runtime.Metadata?.run_id}:{d.PlayerRole}:{d.ResidentAgentId}"] = d.Trust01;
                d.SensesBelonging01 = Mathf.Clamp01(d.SensesBelonging01 + (warm ? .08f : -.09f));
                d.SensesContinuity01 = Mathf.Clamp01(d.SensesContinuity01 + (warm ? option.IlluminatesLandmark ? .13f : .07f : -.06f));

                string reaction = live ? outcome.resident_reply_zh : waterfront ? (d.CurrentTurn == 3 ? "今晚，我想把对岸那点光记下来。" : "河风缓了一阵，桥上的灯还亮着。") :
                    !warm ? "先放开手。我还没答应呢。" :
                    d.LastFeedback?.ChosenTone == DialogueChoiceTone.RushedEfficiency ? "你愿意等我？好，从头慢慢来。" :
                    option.TriggerAction == RoleplayInteractKind.SitForTea ? "茶先放这儿，你坐在我看得见的地方。" :
                    option.TriggerAction == RoleplayInteractKind.PushWheelchairStroll ? "好，过桥时慢一些，我想低头看看水。" :
                    d.CognitiveTier == ResidentCognitiveTier.Dementia ? "嗯……我认得。你再坐会儿。" : outcome.resident_reply_zh;
                string micro = warm ? "眼角舒展，轻轻点头。" : "眉头微蹙，下意识攥紧衣角。";
                var feedback = new DialogueTurnFeedback
                {
                    SessionId = d.SessionId, ResidentAgentId = d.ResidentAgentId, ResidentNameZh = d.ResidentNameZh, RoomId = d.RoomId,
                    TurnIndex = d.CurrentTurn, ChosenTone = option.Tone, ResidentReplyZh = reaction, ResidentMicroExpressionZh = micro,
                    MoodBefore01 = moodBefore, MoodAfter01 = d.Mood01, MoodDelta = (float)outcome.mood_delta,
                    LonelinessAfter01 = d.Loneliness01, LonelinessDelta = (float)outcome.loneliness_delta,
                    TrustAfter01 = d.Trust01, TrustDelta = d.Trust01 - trustBefore, RtcRiskDelta = (float)outcome.rtc_risk_delta
                };

                if (consent) ApplyChoiceAction(option.TriggerAction, d.ResidentAgentId);
                feedback.MemoryPending = outcome.memory_status == "pending";
                CharacterMotionPresenter presenter = null;
                if (!waterfront && binder && binder.Assembler)
                    binder.Assembler.Agents.TryGetValue(d.ResidentAgentId, out presenter);
                if (!waterfront)
                {
                    ShowReaction(presenter, resident, reaction, warm);
                    interaction?.ShowDialogueFeedback(resident.room_id, warm);
                }
                ApplyWorldFeedback(d, option, feedback, presenter);
                if (live)
                    feedback.WorldFeedbackCaptionZh = outcome.source switch
                    {
                        "qoder_cloud" => "云端回应 · 已记下，等待夜间整理",
                        "local_guard" => "照护进行中 · 已暂缓行动",
                        "local_fallback" => "云端暂不可用 · 本地记忆已更新",
                        "dry_run" => "预算模拟 · 本地记忆已更新",
                        _ => "本地回应 · 本次相处已记录"
                    };
                history.Add(new DialogueHistoryEntry
                {
                    TurnNumber = d.CurrentTurn, SpeakerNameZh = d.PlayerRoleLabelZh, IsPlayerSpeaker = true,
                    UtteranceZh = option.LinePreviewZh, Tone = option.Tone
                });
                history.Add(new DialogueHistoryEntry
                {
                    TurnNumber = d.CurrentTurn, SpeakerNameZh = waterfront ? "河畔心声" : d.ResidentNameZh,
                    UtteranceZh = reaction, Tone = option.Tone
                });
                d.AskingAboutHome = option.EthicsTagZh == "居住感受";
                d.LastFeedback = feedback;
                d.IsCompleted = d.CurrentTurn >= d.TotalPlannedTurns;
                if (d.IsCompleted)
                {
                    d.Options = Array.Empty<DialogueBranchOption>();
                    d.ResidentLineZh = reaction;
                    d.ResidentBodyCueZh = micro;
                    d.History = history.ToArray();
                }
                else
                {
                    d.CurrentTurn++;
                    d.History = history.ToArray();
                    BuildTurn(d);
                    if (live) { d.ResidentLineZh = reaction; d.ResidentBodyCueZh = micro; }
                    else AddResidentLine(d);
                }

                lastSelectedFrame = Time.frameCount;
                OnTurnFeedbackRaised?.Invoke(feedback);
                OnSessionUpdated?.Invoke(d);
                return true;
            }
            finally
            {
                selecting = false;
            }
        }

        private void ApplyChoiceAction(RoleplayInteractKind action, string id)
        {
            if (!roleplay) return;
            switch (action)
            {
                case RoleplayInteractKind.SitForTea: roleplay.SetSeatedPose(true); break;
                case RoleplayInteractKind.PushWheelchairStroll: roleplay.StartWheelchairStroll(id); break;
                case RoleplayInteractKind.WaterfrontContemplation: roleplay.SetSeatedPose(true, 24f); break;
            }
        }

        private void ApplyWorldFeedback(DialogueSessionSnapshot d, DialogueBranchOption choice,
            DialogueTurnFeedback feedback, CharacterMotionPresenter presenter)
        {
            float intensity = d.CurrentTurn == 3 ? 1f : .76f;
            Vector3 origin = entry == RoleplayInteractKind.WaterfrontContemplation && roleplay && roleplay.IsActive
                ? roleplay.PlayerPosition : presenter ? presenter.LogicalPosition :
                    roleplay && roleplay.IsActive ? roleplay.PlayerPosition : Vector3.zero;
            if (spectacle && (choice.TriggersWatercolorBloom || choice.IlluminatesLandmark))
            {
                spectacle.TriggerDialogueEmpathySpectacle(d.ResidentAgentId, origin, intensity, choice.IlluminatesLandmark);
                feedback.WatercolorRippleTriggered = true;
                feedback.LandmarkBeaconLit = choice.IlluminatesLandmark && d.HasPastLifeLandmark;
                feedback.LitLandmarkTitleZh = feedback.LandmarkBeaconLit ? d.PastLifeLandmark.TitleZh : null;
                feedback.WorldFeedbackCaptionZh = "善意水彩涟漪已漫过运河";
                if (feedback.LandmarkBeaconLit) feedback.WorldFeedbackCaptionZh += $" · 点亮「{feedback.LitLandmarkTitleZh}」";
            }
            if (choice.WritesToDreamTrail && runtime.ActiveMode != DataSourceMode.Live)
            {
                string excerpt = entry == RoleplayInteractKind.WaterfrontContemplation ?
                    $"我在河边坐了一会儿，把「{choice.TopicAnchorZh}」的光带回了今晚。" :
                    $"今天有人陪我说起「{choice.TopicAnchorZh ?? d.CueCardSoothingTopicZh ?? "往事"}」。{feedback.ResidentReplyZh}";
                var trace = (runtime as CareHomeRuntimeService)?.Dreams?.RecordRoleplayMemoryTrace(
                    d.ResidentAgentId, d.ResidentNameZh, d.RoomId, d.PlayerRole, choice.TopicAnchorZh,
                    excerpt, feedback.MoodDelta, feedback.TrustDelta, runtime.CurrentFrame?.day ?? 1);
                if (trace != null)
                {
                    feedback.WrittenToQoderDream = false;
                    feedback.DreamTrailExcerptZh = excerpt;
                    feedback.WorldFeedbackCaptionZh = feedback.WorldFeedbackCaptionZh == null ? "已记入本地回忆" :
                        feedback.WorldFeedbackCaptionZh + " · 已记入本地回忆";
                }
            }

            if (feedback.WatercolorRippleTriggered || feedback.WrittenToQoderDream)
                OnWorldEmpathyFeedbackRaised?.Invoke(new WorldEmpathyFeedbackEvent(d.ResidentAgentId, d.ResidentNameZh,
                    origin, feedback.WatercolorRippleTriggered ? intensity : 0f, feedback.LandmarkBeaconLit,
                    feedback.LandmarkBeaconLit ? d.PastLifeLandmark.LandmarkId : null, feedback.LitLandmarkTitleZh,
                    feedback.WrittenToQoderDream, feedback.DreamTrailExcerptZh));
        }

        private void ShowReaction(CharacterMotionPresenter presenter, AgentStateDto resident, string line, bool warm)
        {
            ClearBubble();
            bubbledState = resident;
            priorBubble = resident.bubble_text;
            priorChannel = resident.bubble_channel;
            priorSeverity = resident.bubble_severity;
            currentBubble = line;
            resident.bubble_text = line;
            resident.bubble_channel = warm ? BubbleChannel.person_centered : BubbleChannel.nonverbal;
            resident.bubble_severity = warm ? Severity.warm : Severity.warn;
            bubbleUntil = Time.unscaledTime + 4f;
            runtime.Events.RaiseFrameUpdated(runtime.CurrentFrame);

            ClearPosture();
            if (!presenter || presenter.IsInTransit) return;
            posedResident = presenter;
            baseFacing = appliedFacing = presenter.transform.rotation;
            var animator = presenter.GetComponentInChildren<Animator>(true);
            if (animator && animator.isHuman)
                nodBone = animator.GetBoneTransform(HumanBodyBones.Head) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
            if (!nodBone && presenter.transform.childCount > 0) nodBone = presenter.transform.GetChild(0);
            if (nodBone) baseNod = appliedNod = nodBone.localRotation;
            poseUntil = Time.unscaledTime + 1.65f;
            warmPose = warm;
        }

        private void LateUpdate()
        {
            if (selecting && session?.WaitingForResident == true && runtime is CareHomeRuntimeService bridge &&
                (bridge.Live != submittingClient || runtime.ActiveMode != DataSourceMode.Live))
                CloseSession();
            float now = Time.unscaledTime;
            if (bubbledState != null && now >= bubbleUntil)
            {
                bool wasVisible = ReferenceEquals(bubbledState, FindResident(runtime, bubbledState.agent_id));
                ClearBubble();
                if (wasVisible) runtime.Events.RaiseFrameUpdated(runtime.CurrentFrame);
            }
            if (!posedResident) return;
            if (now >= poseUntil || posedResident.IsInTransit)
            {
                ClearPosture();
                return;
            }
            float t = Mathf.Clamp01(1f - (poseUntil - now) / 1.65f);
            float weight = Mathf.Sin(t * Mathf.PI);
            if (roleplay && roleplay.IsActive && warmPose)
            {
                Vector3 toward = roleplay.PlayerPosition - posedResident.LogicalPosition;
                toward.y = 0f;
                if (toward.sqrMagnitude > .025f)
                {
                    var root = posedResident.transform;
                    if (Quaternion.Angle(root.rotation, appliedFacing) > .05f) baseFacing = root.rotation;
                    appliedFacing = Quaternion.Slerp(baseFacing, Quaternion.LookRotation(toward), weight * .85f);
                    root.rotation = appliedFacing;
                }
            }
            if (nodBone)
            {
                if (Quaternion.Angle(nodBone.localRotation, appliedNod) > .05f) baseNod = nodBone.localRotation;
                float angle = warmPose ? Mathf.Sin(t * 2f * Mathf.PI) * weight * 6f : -3.2f * weight;
                appliedNod = baseNod * Quaternion.Euler(angle, 0f, 0f);
                nodBone.localRotation = appliedNod;
            }
        }

        private void ClearPosture()
        {
            if (posedResident && Quaternion.Angle(posedResident.transform.rotation, appliedFacing) < .05f)
                posedResident.transform.rotation = baseFacing;
            if (nodBone && Quaternion.Angle(nodBone.localRotation, appliedNod) < .05f) nodBone.localRotation = baseNod;
            posedResident = null;
            nodBone = null;
        }

        private void ClearBubble()
        {
            if (bubbledState != null && ReferenceEquals(bubbledState.bubble_text, currentBubble))
            {
                bubbledState.bubble_text = priorBubble;
                bubbledState.bubble_channel = priorChannel;
                bubbledState.bubble_severity = priorSeverity;
            }
            bubbledState = null;
            currentBubble = null;
        }
    }
}
