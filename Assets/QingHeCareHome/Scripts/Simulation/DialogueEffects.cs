using System;
using QingHeCareHome.Core;

namespace QingHeCareHome.Simulation
{
    public static class DialogueEffects
    {
        public static RoleplayDialogueOutcomeDto Apply(RoleplayDialogueChoiceDto choice, AgentStateDto resident, AgentStaticDto profile)
        {
            if (choice == null || resident?.role != Role.resident || resident.agent_id != choice.resident_agent_id ||
                (choice.player_role == RoleplayRole.Caregiver && !string.IsNullOrEmpty(choice.room_id) &&
                 choice.room_id != resident.room_id && !IsOutdoor(choice.room_id) && !IsOutdoor(resident.room_id)) ||
                (choice.style != CaregiverDialogueStyle.PatientReminisce && choice.style != CaregiverDialogueStyle.RushedPrompt))
                return null;

            bool patient = choice.style == CaregiverDialogueStyle.PatientReminisce;
            string topic = choice.topic_chosen;
            var topics = profile?.cue_card?.soothing_topics;
            if (string.IsNullOrWhiteSpace(topic) && topics != null && topics.Length > 0) topic = topics[0];
            double before = resident.mood, loneliness = resident.loneliness ?? 1 - before, agitation = resident.agitation ?? 1 - before;
            double calmDelta = patient ? -.15 : .18;
            double socialDelta = patient ? -.12 : .04;
            if (patient && !string.IsNullOrWhiteSpace(choice.topic_chosen))
            {
                if (choice.player_role == RoleplayRole.VisitingFamily) socialDelta = -.15;
                if (choice.player_role == RoleplayRole.ResidentWheelchair) socialDelta = -.14;
            }

            resident.agitation = OfflineResident.Clip(agitation + calmDelta);
            resident.loneliness = OfflineResident.Clip(loneliness + socialDelta);
            resident.mood = OfflineResident.Clip(1 - (resident.agitation.Value + resident.loneliness.Value) / 2);
            string reply = patient ? WarmReply(choice, topic) : "等一下，让我慢慢来。我的手还没准备好。";
            return new RoleplayDialogueOutcomeDto
            {
                resident_agent_id = resident.agent_id, resident_name = resident.name, room_id = resident.room_id,
                style = choice.style, resident_reply_zh = reply, new_mood = resident.mood, new_agitation = resident.agitation.Value,
                mood_delta = resident.mood - before, loneliness_delta = resident.loneliness.Value - loneliness,
                rtc_risk_delta = .5 * (resident.agitation.Value - agitation), log_entry_id = Guid.NewGuid().ToString("N"),
                summary_zh = resident.name + (patient ? "在倾听中逐渐放松。" : "受到催促，希望放慢节奏。")
            };
        }

        private static bool IsOutdoor(string roomId) => roomId == "@courtyard" || roomId == "@exterior_park";

        private static string WarmReply(RoleplayDialogueChoiceDto choice, string topic)
        {
            if (string.IsNullOrEmpty(topic)) return "谢谢你愿意听我说。";
            if (string.IsNullOrWhiteSpace(choice.topic_chosen)) return "你还记得" + topic + "呀，我想和你聊聊。";
            return choice.player_role switch
            {
                RoleplayRole.VisitingFamily => $"听你提起「{topic}」，像是家里的门又开了一次。再坐一会儿吧。",
                RoleplayRole.ResidentWheelchair => $"你也愿意听我说「{topic}」？咱们坐一会儿，故事可以慢慢讲。",
                _ => $"谢谢你肯等。说起「{topic}」，我手里就有了点力气。接下来那一步，让我自己试试。"
            };
        }
    }
}
