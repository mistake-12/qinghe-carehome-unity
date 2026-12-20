using System.Collections.Generic;

namespace QingHeCareHome.Core
{
    public static class RegimeDefaults
    {
        public static Regime2ParamsDto Create(string armId = ArmId.DirectionA_Full) => new Regime2ParamsDto
        {
            enabled = armId == ArmId.R2_FieldStratified || armId.StartsWith("Int_", System.StringComparison.Ordinal), stratified_floors = 3, day_caregivers = 7, floor_supervisors = 1,
            floor_acuity_map = new Dictionary<string, string> { ["0"] = "independent", ["1"] = "semi_dependent", ["2"] = "high_dependent_dementia" },
            initial_familiarity = 0.90, peer_talk_restricted = true, rotation_period_days = armId == ArmId.Int_CrossFloorRotation ? 3 : 0,
            familiarity_switch_decay = 0.18, supervisor_matthew_beta = 1.60, resident_hierarchy_exclusion = 0.35,
            resident_face_defense_threshold = 0.55, safety_redline_autonomy_decay = 0.0020, socially_aware_ai_routing = armId == ArmId.Int_SociallyAwareAI,
            silence_burnout = new SilenceBurnoutParamsDto
            {
                alpha_mono = 0.0045, beta_recip = 0.025, beta_peer = 0.030, theta_sil = 0.35, gamma_acc = 0.012, gamma_rec = 0.080
            }
        };
    }
}
