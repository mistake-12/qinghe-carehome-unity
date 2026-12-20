using System;
using System.Collections.Generic;
using QingHeCareHome.Core;
using UnityEngine;

namespace QingHeCareHome.World
{
    /// <summary>长辈认知分层（映射自 AgentStaticDto.cognitive_stage 与 archetype）。</summary>
    public enum ResidentCognitiveTier
    {
        Intact = 0,     // 认知完好
        Mci = 1,        // 轻度认知障碍 (MCI)
        Dementia = 2    // 失智照护
    }

    /// <summary>漫游准星上下文可交互目标类型。</summary>
    public enum RoleplayInteractKind
    {
        None = 0,
        TalkToResident = 1,          // [E] 轻声交谈 / 床旁沟通
        InspectMemoryCard = 2,       // [R/Tab] 查阅床头记忆卡
        SitForTea = 3,               // [E] 陪坐品茶（探访家属）
        PushWheelchairStroll = 4,    // [E] 推轮椅游园（探访家属）
        WaterfrontContemplation = 5, // [E] 河畔凭栏静坐观城（轮椅共情 / 家属）
        UseElevator = 6              // [F] 乘梯跨层
    }

    /// <summary>分支对话选项的伦理/共情情感基调标签（驱动 UI 卡片色彩、徽章与世界反馈）。</summary>
    public enum DialogueChoiceTone
    {
        EmpatheticAnchor = 0,   // 以人为本 · 记忆锚点共情（DeepSage 翠青）
        WarmCompanionship = 1,  // 温情陪伴 · 品茶/游园/观城（GinkgoGold / SmokedCedar 暖金琥珀）
        GentleRespect = 2,      // 尊重自主 · 平视倾听（CeladonGlaze 青瓷）
        RushedEfficiency = 3    // 事务催促 · 效率优先张力（VermilionSeal 朱砂警示）
    }

    /// <summary>双击沙盘落点平滑切入「走进青禾」的目标描述。</summary>
    public readonly struct RoleplayDropTarget
    {
        public readonly string RoomId;
        public readonly string ResidentAgentId;
        public readonly string ZoneDisplayNameZh;
        public readonly int FloorIndex;
        public readonly Vector3 WorldPosition;
        public readonly bool IsExteriorPark;

        public RoleplayDropTarget(
            string roomId,
            string residentAgentId,
            string zoneDisplayNameZh,
            int floorIndex,
            Vector3 worldPosition,
            bool isExteriorPark)
        {
            RoomId = roomId;
            ResidentAgentId = residentAgentId;
            ZoneDisplayNameZh = zoneDisplayNameZh;
            FloorIndex = floorIndex;
            WorldPosition = worldPosition;
            IsExteriorPark = isExteriorPark;
        }
    }

    /// <summary>漫游准星与当前空间方位上下文快照（由 RoleplayController 脏标记推送，0-GC）。</summary>
    public sealed class RoleplayReticleHint
    {
        public RoleplayInteractKind PrimaryKind;
        public RoleplayInteractKind SecondaryKind;
        public string PrimaryActionLabelZh;       // 如 "轻声交谈" / "陪坐品茶" / "凭栏静坐观城" / "乘梯跨层"
        public string PrimaryKeyHint;             // 如 "E" / "F"
        public string SecondaryActionLabelZh;     // 如 "查阅床头卡" / "推轮椅游园"
        public string SecondaryKeyHint;           // 如 "C" / "G"
        public string TargetAgentId;
        public string TargetDisplayNameZh;        // 如 "张阿姨 · R105" / "运河亲水观城栈道"
        public string TargetSublineZh;            // 如 "认知完好 · 窗边小憩"
        public string CurrentZoneNameZh;          // 如 "1F 康养南廊" / "北侧荷池木拱桥" / "运河亲水观城栈道"
        public int CurrentFloorIndex;
        public float SlopePitchDeg;               // 轮椅在桥坡上的实时坡度角（供微提示或体感联动）
        public bool IsStrollingWithResident;      // 家属是否正处于“推轮椅游园”伴行状态
        public bool IsSeatedContemplating;        // 是否正处于“品茶/河畔静坐观城”姿态
        public bool HasMemoryCard;
        public float DistanceMeters;
    }

    /// <summary>单条对话分支选项数据。</summary>
    public sealed class DialogueBranchOption
    {
        public string OptionId;
        public int Index;                         // 0, 1, 2（对应键盘 1 / 2 / 3 快捷键）
        public string TitleZh;                    // 简短抉择标题（6–14 字，如 "顺着桂花糕聊起旧日学生"）
        public string LinePreviewZh;              // 角色口吻台词预览（18–48 字）
        public string EthicsTagZh;                // 伦理/共情微标签（如 "记忆卡共鸣" / "照护伦理·效率催促" / "陪坐品茶" / "推轮椅游园"）
        public DialogueChoiceTone Tone;
        public CaregiverDialogueStyle LegacyStyle;// 向底层 Simulation 兼容映射（PatientReminisce / RushedPrompt）
        public RoleplayInteractKind TriggerAction;// 若非 None，选择后同步触发伴行/品茶/观城微演出
        public string TopicAnchorZh;              // 命中的床头记忆卡线索关键词（可空）
        public bool IlluminatesLandmark;          // 选择后是否点亮远方旧日地标灯塔
        public bool TriggersWatercolorBloom;      // 选择后是否激起「善意染境」水彩涟漪
        public bool WritesToDreamTrail;           // 选择后是否写入当晚 Qoder 织梦轨迹
    }

    /// <summary>对话历史单条回放记录（供绘本式渐进台词流显示）。</summary>
    public sealed class DialogueHistoryEntry
    {
        public int TurnNumber;
        public string SpeakerNameZh;
        public bool IsPlayerSpeaker;
        public string UtteranceZh;
        public DialogueChoiceTone Tone;
    }

    /// <summary>单轮抉择产生的即时情感与世界级奇观反馈快照。</summary>
    public sealed class DialogueTurnFeedback
    {
        public string SessionId;
        public string ResidentAgentId;
        public string ResidentNameZh;
        public string RoomId;
        public int TurnIndex;
        public DialogueChoiceTone ChosenTone;
        public string ResidentReplyZh;
        public string ResidentMicroExpressionZh;  // 如 "眼角舒展，轻轻点头" / "眉头微蹙，下意识攥紧衣角"
        public float MoodBefore01;
        public float MoodAfter01;
        public float MoodDelta;
        public float LonelinessAfter01;
        public float LonelinessDelta;
        public float TrustAfter01;
        public float TrustDelta;
        public float RtcRiskDelta;
        public bool WatercolorRippleTriggered;
        public bool LandmarkBeaconLit;
        public string LitLandmarkTitleZh;         // 如 "青河第一小学教学楼"
        public bool WrittenToQoderDream, MemoryPending;
        public string DreamTrailExcerptZh;        // 写入今夜织梦的一句诗意摘录
        public string WorldFeedbackCaptionZh;     // 如 "善意水彩涟漪已漫过运河 · 点亮「青河第一小学」· 已织入今夜梦境"
    }

    /// <summary>完整情境多轮分支对话会话快照（只读绑定至 UI 绘本对话舞台）。</summary>
    public sealed class DialogueSessionSnapshot
    {
        public string SessionId;
        public bool IsActive;
        public bool IsCompleted, WaitingForResident;
        public RoleplayRole PlayerRole;
        public string PlayerRoleLabelZh;          // "一线护工" / "探访家属" / "轮椅共情长辈"

        // 长辈画像与认知分层
        public string ResidentAgentId;
        public string ResidentNameZh;
        public string RoomId;
        public string RoomDisplayNameZh;
        public ResidentCognitiveTier CognitiveTier;
        public string CognitiveLabelZh;           // "认知完好" / "轻度认知 (MCI)" / "失智照护"
        public string CurrentActivityLabelZh;     // 如 "窗边读报" / "中庭晒太阳" / "荷畔听风"

        // 床头记忆卡线索与旧日人生地标
        public bool HasCueCard;
        public string CueCardPreferredNameZh;
        public string CueCardBioHintZh;           // 单句浓缩生平（供绘本轻声提示条展示）
        public string CueCardSoothingTopicZh;     // 推荐安抚切入话题
        public string CueCardTabooHintZh;         // 沟通避忌微提示（护工视角尤为关键）
        public string CueCardCarePrefZh;
        public PastLifeLandmarkInfo PastLifeLandmark;
        public bool HasPastLifeLandmark;

        // 实时 Senses / 情绪 / 孤独 / 信任指标（0..1）
        public float Mood01;
        public float Loneliness01;
        public float Trust01;
        public float Agitation01;
        public float SensesBelonging01;
        public float SensesContinuity01;

        // 当前多轮分支节点
        public int CurrentTurn;                   // 1..TotalPlannedTurns
        public int TotalPlannedTurns;             // 3 或 4
        public string SceneContextCaptionZh;      // 场景绘本旁白（如 "午后斜阳穿过白纱帘，桌上放着半盏温茶。"）
        public string ResidentLineZh;             // 当前轮次长辈对白
        public string ResidentBodyCueZh;          // 细腻肢体动作描写（如 "她慢慢摩挲着袖口，目光落在窗外的北岸白桥上。"）
        public IReadOnlyList<DialogueBranchOption> Options;
        public IReadOnlyList<DialogueHistoryEntry> History;
        public bool AskingAboutHome;
        public DialogueTurnFeedback LastFeedback;
    }

    /// <summary>世界级情感奇观反馈事件载荷（供 UI 轻量诗意播报与 QA 断言）。</summary>
    public readonly struct WorldEmpathyFeedbackEvent
    {
        public readonly string ResidentAgentId;
        public readonly string ResidentNameZh;
        public readonly Vector3 WorldOrigin;
        public readonly float RippleIntensity01;
        public readonly bool LandmarkBeaconLit;
        public readonly string LandmarkId;
        public readonly string LandmarkTitleZh;
        public readonly bool DreamTrailRecorded;
        public readonly string DreamSummaryZh;

        public WorldEmpathyFeedbackEvent(
            string residentAgentId,
            string residentNameZh,
            Vector3 worldOrigin,
            float rippleIntensity01,
            bool landmarkBeaconLit,
            string landmarkId,
            string landmarkTitleZh,
            bool dreamTrailRecorded,
            string dreamSummaryZh)
        {
            ResidentAgentId = residentAgentId;
            ResidentNameZh = residentNameZh;
            WorldOrigin = worldOrigin;
            RippleIntensity01 = rippleIntensity01;
            LandmarkBeaconLit = landmarkBeaconLit;
            LandmarkId = landmarkId;
            LandmarkTitleZh = landmarkTitleZh;
            DreamTrailRecorded = dreamTrailRecorded;
            DreamSummaryZh = dreamSummaryZh;
        }
    }
}
