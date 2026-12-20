using System;
using System.Collections.Generic;
using UnityEngine;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Presentation DTOs and Swiss x Washi Paper-Craft design tokens for QingHe CareHome V3.0 & V4.0.
    /// Keeps all UI Toolkit controllers cleanly decoupled from simulation and 3D world internals,
    /// while preserving full compatibility with existing V2.x palette constants and callers.
    /// </summary>
    public static class SwissPaperPalette
    {
        // Warm Washi / Cotton Rice-Paper Surfaces (Synced 1:1 with QingHe V3.5 Theme)
        public static readonly Color PaperSurface = new Color(0.980f, 0.969f, 0.941f, 0.94f);      // WashiPaper #FAF7F0 @ 94%
        public static readonly Color PaperCard = new Color(0.957f, 0.941f, 0.910f, 0.97f);         // AlabasterPlaster #F4F0E8
        public static readonly Color PaperCardElevated = new Color(0.996f, 0.990f, 0.974f, 0.99f); // Sunlit Washi Lift
        public static readonly Color PaperWell = new Color(0.922f, 0.902f, 0.863f, 0.93f);         // PorcelainWhite #EBE6DC
        public static readonly Color StrokeHairline = new Color(0.847f, 0.816f, 0.761f, 0.96f);    // WarmLimestone #D8D0C2
        public static readonly Color StrokeStrong = new Color(0.635f, 0.584f, 0.518f, 0.94f);

        // Editorial Sumi Graphite Ink (WCAG AA+ contrast on WashiPaper)
        public static readonly Color InkPrimary = new Color(0.129f, 0.165f, 0.157f, 1.0f);         // #212A28
        public static readonly Color InkSecondary = new Color(0.298f, 0.345f, 0.333f, 1.0f);       // #4C5855
        public static readonly Color InkMuted = new Color(0.412f, 0.459f, 0.443f, 1.0f);           // #697571

        // Restrained Oriental-Ceramic Semantic Accents (Art Bible DeepSage / VermilionSeal / CeladonGlaze / SmokedCedar)
        public static readonly Color AccentSage = new Color(0.275f, 0.459f, 0.376f, 1.0f);         // DeepSage #467560
        public static readonly Color AccentSageFill = new Color(0.275f, 0.459f, 0.376f, 0.14f);
        public static readonly Color AccentCeladon = new Color(0.620f, 0.722f, 0.667f, 1.0f);      // CeladonGlaze #9EB8AA
        public static readonly Color AccentTerracotta = new Color(0.722f, 0.278f, 0.208f, 1.0f);   // VermilionSeal #B84735
        public static readonly Color AccentKiln = new Color(0.776f, 0.431f, 0.286f, 1.0f);         // KilnTerracotta #C66E49
        public static readonly Color AccentSlate = new Color(0.325f, 0.376f, 0.588f, 1.0f);        // Cobalt Blue Hour #536096
        public static readonly Color AccentAmber = new Color(0.639f, 0.455f, 0.286f, 1.0f);        // SmokedCedar #A37449
        public static readonly Color AccentGinkgo = new Color(0.890f, 0.698f, 0.298f, 1.0f);       // GinkgoGold #E3B24C
        public static readonly Color NeutralStone = new Color(0.847f, 0.816f, 0.761f, 1.0f);

        // V3.0 Chronology Sky-to-Lantern Ribbon Stops (Exact Art Bible A.2 Stops!)
        public static readonly Color SkyMidnight = new Color(0.086f, 0.118f, 0.212f, 1.0f);        // 00:00 #161E36
        public static readonly Color SkyPreDawn = new Color(0.118f, 0.157f, 0.278f, 1.0f);         // 05:00 #1E2847
        public static readonly Color SkyDawn = new Color(0.965f, 0.871f, 0.784f, 1.0f);            // 06:15 #F6DEC8 Dawn Peach
        public static readonly Color SkyMorning = new Color(1.000f, 0.906f, 0.729f, 1.0f);         // 08:00 #FFE7BA Morning Pale Gold
        public static readonly Color SkyNoon = new Color(0.953f, 0.933f, 0.894f, 1.0f);            // 12:30 #F3EEE4 Alabaster Noon
        public static readonly Color SkyGoldenDusk = new Color(1.000f, 0.714f, 0.431f, 1.0f);      // 17:45 #FFB66E Honey-Amber Dusk
        public static readonly Color SkyBlueHour = new Color(0.325f, 0.376f, 0.588f, 1.0f);        // 19:45 #536096 Cobalt Blue Hour
        public static readonly Color SkyNightLantern = new Color(0.133f, 0.188f, 0.322f, 1.0f);    // 21:30 #223052 2700K Night Lantern
        public static readonly Color LanternGold = new Color(1.000f, 0.792f, 0.439f, 1.0f);        // #FFCA70 2700K Pin Glow

        // V4.0 Qoder Dreamscape Translucent Indigo-Paper Tokens (Exact Art Bible A.3 Row 9)
        public static readonly Color DreamSurface = new Color(0.055f, 0.086f, 0.188f, 0.90f);      // #0E1630 Starry Cobalt
        public static readonly Color DreamBorder = new Color(0.969f, 0.788f, 0.416f, 0.48f);       // #F7C96A Gold Ribbon Rim
        public static readonly Color DreamGold = new Color(0.969f, 0.788f, 0.416f, 1.0f);          // #F7C96A Gold Trust Ribbon
        public static readonly Color DreamCoolBlue = new Color(0.416f, 0.659f, 0.933f, 1.0f);      // #6AA8EE Cool-Blue Ripple
    }

    public enum ConnectionState
    {
        Replay = 0,
        LiveConnected = 1,
        LiveReconnecting = 2,
        OfflineFallback = 3
    }

    public enum KpiChartMetric
    {
        Deadheading = 0,
        CallBells = 1,
        EffectiveComm = 2,
        Loneliness = 3
    }

    public enum HudLightingPreset
    {
        Auto = 0,
        Morning = 1,
        BrightDay = 2,
        GoldenDusk = 3,
        BlueHour = 4,
        WarmNight = 5
    }

    public enum HudWeatherPreset
    {
        Sunny = 0,
        GentleRain = 1,
        MorningMist = 2,
        GinkgoAutumn = 3
    }

    public enum HudExperienceMode
    {
        Diorama = 0,
        EmbodiedRoleplay = 1,
        QoderDreamscape = 2,
        CinemaTour = 3
    }

    public enum HudRoleplayRole
    {
        Caregiver = 0,
        VisitingFamily = 1,
        ResidentWheelchair = 2
    }

    public enum HudDialogueStyle
    {
        RushedPrompt = 0,
        PatientReminisce = 1
    }

    public enum HudTimelineAnchorCategory
    {
        MealPeak = 0,
        CallBell = 1,
        WarmCommunication = 2,
        RtcDeescalation = 3,
        QoderDream = 4,
        ShiftHandoff = 5
    }

    public enum HudFloorViewMode
    {
        FullBuilding = 0,
        SoloFloor = 1,
        StackedCutaway = 2,
        ExplodedDeck = 3
    }

    public enum HudCameraPreset
    {
        OverviewPanorama = 0,
        CourtyardGarden = 1,
        DiningLounge = 2,
        CareSuite = 3,
        NightGlow = 4,
        AtriumNurseHub = 5,
        CampusSouthPlaza = 6,
        RehabTherapyHall = 7,
        GrandActivityHall = 8,
        KitchenDining = 9,
        ConservatorySkyGarden = 10
    }

    public enum WorldOverlayMode
    {
        AutoProgressive = 0,
        CleanOverview = 1
    }

    public enum HudEmpathyBloomMode
    {
        AutoSimulation = 0,
        ShowcaseWarmBloom = 1,
        ShowcaseCoolBaseline = 2
    }

    [Serializable]
    public class PastLifeLandmarkViewModel
    {
        public string LandmarkId;
        public string TitleZh;
        public string EchoLineZh;
        public string CategoryZh;
        public Vector3 WorldPosition;
        public bool HasWorldPosition;
    }

    [Serializable]
    public struct FloorSummaryEntry
    {
        public int FloorIndex;
        public string FloorCode;
        public string LabelZh;
        public float ElevationMeters;
        public int BedCapacity;
        public int ResidentCount;
        public int StaffCount;
        public bool HasAlert;
    }

    [Serializable]
    public struct ConservationSnapshot
    {
        public double ShiftElapsedMin;
        public double ShiftTargetMin;
        public double WalkMin;
        public double CareMin;
        public double DedicatedCommMin;
        public double IdleMin;
        public double ConcurrentCommMin;
        public double ConservationErrorMin;
    }

    [Serializable]
    public struct KpiDeltasSnapshot
    {
        public float DeadheadingPct;
        public float CallBellsPct;
        public float EffectiveCommPct;
        public float LonelinessDelta;
        public float BurnoutDelta;
        public float RtcDeltaPct;
    }

    [Serializable]
    public struct KpiSnapshot
    {
        public float DeadheadingDistanceMPerShift;
        public int RandomCallBellsToday;
        public float RandomCallBellsPerDay;
        public float EffectiveCommMinPerResidentDay;
        public float MeanLoneliness;
        public float CaregiverBurnoutIndex;
        public float SilenceBurnoutIndex;
        public float RtcIncidenceRate;
        public KpiDeltasSnapshot DeltasVsBaseline;
    }

    [Serializable]
    public struct KpiSeriesPoint
    {
        public int Tick;
        public float BaselineValue;
        public float ActiveValue;
    }

    [Serializable]
    public struct EventStreamEntry
    {
        public string EventId;
        public string Type;
        public string RoomId;
        public int FloorIndex;
        public string Summary;
        public string Severity;
        public string Timestamp;
        public int Tick;
    }

    [Serializable]
    public struct TimelineAnchorViewModel
    {
        public string AnchorId;
        public int Tick;
        public int Day;
        public int MinuteOfDay;
        public string ClockStr;
        public HudTimelineAnchorCategory Category;
        public string TitleZh;
        public string SummaryZh;
        public string RoomId;
        public int FloorIndex;
        public string PrimaryAgentId;
        public string Severity;
    }

    [Serializable]
    public struct TimelineRangeViewModel
    {
        public int MinTick;
        public int MaxTick;
        public int CurrentTick;
    }

    [Serializable]
    public class SpatialContextTarget
    {
        public bool IsAgent;
        public string TargetId;
        public string DisplayName;
        public string SubtitleZh;
        public string RoomId;
        public int FloorIndex;
        public bool HasCueCard;
        public bool IsSentinel;
        public Vector3 WorldPosition;
        public Transform FollowTransform;
        public float HeightOffset = 2.0f;
        public PastLifeLandmarkViewModel PastLifeLandmark;
    }

    [Serializable]
    public class RoleplayPromptViewModel
    {
        public string ResidentAgentId;
        public string ResidentName;
        public string RoomId;
        public string RoomDisplayName;
        public float Mood;
        public float Agitation;
        public BedsideCueCardData CueCard;
        public string RushedOptionTextZh;
        public string WarmOptionTextZh;
        public string WarmTopicAnchor;
    }

    [Serializable]
    public class RoleplayOutcomeViewModel
    {
        public string ResidentAgentId;
        public string ResidentName;
        public string RoomId;
        public HudDialogueStyle Style;
        public string ResidentReplyZh;
        public float MoodDelta;
        public float LonelinessDelta;
        public float RtcRiskDelta;
        public float NewMood;
        public float NewAgitation;
        public string LogEntryId;
        public string SummaryZh;
    }

    [Serializable]
    public class DreamRibbonViewModel
    {
        public string AgentId;
        public string AgentName;
        public string RoomId;
        public int FloorIndex;
        public float TrustGain01;
        public float LonelinessIntensity01;
        public int? BaselineUcla3;
        public int? DirectionAUcla3;
        public string BaselineQuoteZh;
        public string DirectionAQuoteZh;
        public string DiffSummaryZh;
        public string NarrativeDivergenceZh;
        public PastLifeLandmarkViewModel PastLifeLandmark;
    }

    [Serializable]
    public class HudFrameSnapshot
    {
        public int Tick;
        public int MinTick = 360;
        public int MaxTick = 4320;
        public int Day;
        public int MinuteOfDay;
        public string ClockStr;
        public string Shift;
        public string PeriodLabelZh;
        public string ArmId;
        public string RegimeId;
        public bool IsPlaying;
        public float Speed;
        public ConnectionState Connection;
        public string InferenceMode;
        public int AvailableFloorCount = 4;
        public int ActiveFloorIndex = -1;
        public int SelectedFloorIndex;
        public bool AutoFrontWallHalfDrop;
        public HudFloorViewMode ActiveFloorViewMode = HudFloorViewMode.FullBuilding;
        public HudLightingPreset ActiveLightingPreset = HudLightingPreset.Auto;
        public HudWeatherPreset ActiveWeatherPreset = HudWeatherPreset.Sunny;
        public HudExperienceMode ActiveExperienceMode = HudExperienceMode.Diorama;
        public HudRoleplayRole ActiveRoleplayRole = HudRoleplayRole.Caregiver;
        public HudCameraPreset ActiveCameraPreset = HudCameraPreset.OverviewPanorama;
        public bool TiltShiftEnabled = true;
        public HudEmpathyBloomMode EmpathyBloomMode = HudEmpathyBloomMode.AutoSimulation;
        public bool UrbanPulseEnabled = true;
        public ConservationSnapshot Conservation;
        public KpiSnapshot Kpis;
        public List<FloorSummaryEntry> FloorSummaries = new List<FloorSummaryEntry>(4);
        public List<EventStreamEntry> RecentEvents = new List<EventStreamEntry>();
    }

    [Serializable]
    public class BedsideCueCardData
    {
        public string MemoryCardId;
        public string PreferredName;
        public string[] BiographicalAnchors;
        public string[] SoothingTopics;
        public string[] CommunicationTaboos;
        public string CarePreferences;
        public bool IsCurrentlyLit;
        public PastLifeLandmarkViewModel PastLifeLandmark;
    }

    [Serializable]
    public struct DialogueEntryData
    {
        public int Tick;
        public string Timestamp;
        public string SpeakerName;
        public string Channel;
        public string Severity;
        public string Text;
    }

    [Serializable]
    public class AgentProfileSnapshot
    {
        public string AgentId;
        public string Name;
        public string Role;
        public string RoleLabelZh;
        public int FloorIndex;
        public string FloorLabelZh;
        public string RoomId;
        public string RoomDisplayName;
        public string ActionLabelZh;
        public float Mood;
        public float? Loneliness;
        public float? Agitation;
        public float? Burnout;
        public float? SilenceBurnout;
        public float? Fatigue;
        public bool IsSentinel;
        public BedsideCueCardData CueCard;
        public PastLifeLandmarkViewModel PastLifeLandmark;
        public List<DialogueEntryData> DialogueHistory = new List<DialogueEntryData>();
    }

    [Serializable]
    public struct Senses6DData
    {
        public float Security;
        public float Belonging;
        public float Continuity;
        public float Purpose;
        public float Achievement;
        public float Significance;
    }

    [Serializable]
    public class DreamDiffHunkData
    {
        public string FilePath;
        public string[] RemovedLines;
        public string[] AddedLines;
    }

    [Serializable]
    public class DreamConsolidationData
    {
        public string DreamId;
        public string AgentId;
        public int Day;
        public string Branch;
        public string ParentMemoryStoreId;
        public string NewMemoryStoreId;
        public string[] FilesTouched;
        public string DiffSummary;
        public string BeforeExcerpt;
        public string AfterExcerpt;
        public List<DreamDiffHunkData> DiffHunks = new List<DreamDiffHunkData>();
    }

    [Serializable]
    public class AgentDreamBundle
    {
        public string AgentId;
        public string Name;
        public bool IsSentinel;
        public bool CowLineageVerified;
        public string BaseMemoryStoreId;
        public string BaselineMemoryStoreId;
        public string DirectionAMemoryStoreId;
        public float Day7Ucla3;
        public float Day14BaselineUcla3;
        public float Day14DirectionAUcla3;
        public bool HasUcla3;
        public Senses6DData Day7Senses;
        public Senses6DData Day14BaselineSenses;
        public Senses6DData Day14DirectionASenses;
        public string BaselineQuote;
        public string DirectionAQuote;
        public string NarrativeDivergenceSummary;
        public DreamConsolidationData Day3Base;
        public DreamConsolidationData Day7Base;
        public DreamConsolidationData Day14Baseline;
        public DreamConsolidationData Day14DirectionA;
        public DreamConsolidationData LatestVisit;
        public string VisitSource, VisitStatus, VisitExcerpt;
    }

    public enum WorldMarkerKind
    {
        RoomPlaque = 0,
        CallBell = 1,
        ProactiveRound = 2,
        DialogueBubble = 3,
        RtcAlert = 4,
        ZoneAnchor = 5
    }

    public enum WorldMarkerCameraSide
    {
        Any = 0,
        SouthSideOnly = 1,
        NorthSideOnly = 2
    }

    [Serializable]
    public struct WorldMarkerData
    {
        public string Key;
        public WorldMarkerKind Kind;
        public Vector3 WorldPosition;
        public Transform FollowTransform;
        public float FollowHeightOffset;
        public int FloorIndex;
        public string Title;
        public string Body;
        public string Severity;
        public bool IsHighlighted;
        public bool IsPriority;
        public bool IsSelectedAgent;
        public bool IsDeckLabel;
        public WorldMarkerCameraSide CameraSide;
        public int Priority;
    }
}
