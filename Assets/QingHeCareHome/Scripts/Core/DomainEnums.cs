namespace QingHeCareHome.Core
{
    public enum DataSourceMode { Auto, Live, Replay, Offline }
    public enum ConnectionState { Disconnected, Connecting, Connected, Reconnecting, Fallback }

    public static class ArmId
    {
        public static bool IsKnown(string value) => value == Baseline || value == DirectionA_Full || value == Ablation_NoBatching ||
            value == Ablation_NoRounding || value == Ablation_NoCueCard || value == R2_FieldStratified || value == Int_CrossFloorRotation ||
            value == Int_MicroHybridCohort || value == Int_RoleBridge || value == Int_SociallyAwareAI;

        public const string Baseline = "Baseline";
        public const string DirectionA_Full = "DirectionA_Full";
        public const string Ablation_NoBatching = "Ablation_NoBatching";
        public const string Ablation_NoRounding = "Ablation_NoRounding";
        public const string Ablation_NoCueCard = "Ablation_NoCueCard";
        public const string R2_FieldStratified = "R2_FieldStratified";
        public const string Int_CrossFloorRotation = "Int_CrossFloorRotation";
        public const string Int_MicroHybridCohort = "Int_MicroHybridCohort";
        public const string Int_RoleBridge = "Int_RoleBridge";
        public const string Int_SociallyAwareAI = "Int_SociallyAwareAI";
    }

    public static class RegimeId
    {
        public const string regime_1_scarcity = "regime_1_scarcity";
        public const string regime_2_stratified = "regime_2_stratified";
    }

    public static class Shift
    {
        public const string Day = "Day";
        public const string Evening = "Evening";
        public const string Night = "Night";
    }

    public static class DoorLight
    {
        public const string off = "off";
        public const string call_bell = "call_bell";
        public const string critical_bell = "critical_bell";
        public const string proactive_round = "proactive_round";
        public const string care_in_progress = "care_in_progress";
    }

    public static class Role
    {
        public const string resident = "resident";
        public const string caregiver = "caregiver";
        public const string nurse = "nurse";
        public const string supervisor = "supervisor";
        public const string visitor = "visitor";
    }

    public static class Archetype
    {
        public const string res_intact_elder_f = "res_intact_elder_f";
        public const string res_intact_elder_m = "res_intact_elder_m";
        public const string res_intact_cane = "res_intact_cane";
        public const string res_mci_walker = "res_mci_walker";
        public const string res_dementia_wheelchair = "res_dementia_wheelchair";
        public const string res_high_dep_bed = "res_high_dep_bed";
        public const string staff_caregiver = "staff_caregiver";
        public const string staff_caregiver_novice = "staff_caregiver_novice";
        public const string staff_nurse = "staff_nurse";
        public const string staff_supervisor = "staff_supervisor";
        public const string visitor_family = "visitor_family";
    }

    public static class Pose
    {
        public const string idle = "idle";
        public const string walk = "walk";
        public const string sit = "sit";
        public const string walk_cane = "walk_cane", walk_walker = "walk_walker", sit_chair = "sit_chair", sit_sofa = "sit_sofa";
        public const string lying = "lying";
        public const string bedside_care = "bedside_care";
        public const string conversation = "conversation";
        public const string wheelchair_sit = "wheelchair_sit";
        public const string agitated = "agitated";
    }

    public static class BubbleChannel
    {
        public const string none = "none";
        public const string person_centered = "person_centered";
        public const string task_only = "task_only";
        public const string elderspeak = "elderspeak";
        public const string nonverbal = "nonverbal";
        public const string rtc_alert = "rtc_alert";
        public const string call_bell = "call_bell";
        public const string proactive_round = "proactive_round";
        public const string supervisor_chat = "supervisor_chat";
    }

    public static class Severity
    {
        public const string info = "info";
        public const string warm = "warm";
        public const string warn = "warn";
        public const string alert = "alert";
    }

    public static class EventType
    {
        public const string call_bell_triggered = "call_bell_triggered";
        public const string call_bell_answered = "call_bell_answered";
        public const string proactive_round = "proactive_round";
        public const string cue_card_used = "cue_card_used";
        public const string rtc_triggered = "rtc_triggered";
        public const string rtc_resolved = "rtc_resolved";
        public const string elderspeak_detected = "elderspeak_detected";
        public const string preemption = "preemption";
        public const string shift_handoff = "shift_handoff";
        public const string dream_consolidated = "dream_consolidated";
        public const string peer_session = "peer_session";
        public const string turnover_shock = "turnover_shock";
    }

    public enum WeatherPreset { Sunny = 0, GentleRain = 1, MorningMist = 2, GinkgoAutumn = 3 }
    public enum ExperienceMode { Diorama = 0, EmbodiedRoleplay = 1, QoderDreamscape = 2, CinemaTour = 3 }
    public enum RoleplayRole { Caregiver = 0, VisitingFamily = 1, ResidentWheelchair = 2 }
    public enum CaregiverDialogueStyle { RushedPrompt = 0, PatientReminisce = 1 }
    public enum TimelineAnchorCategory { MealPeak = 0, CallBell = 1, WarmCommunication = 2, RtcDeescalation = 3, QoderDream = 4, ShiftHandoff = 5 }
}
