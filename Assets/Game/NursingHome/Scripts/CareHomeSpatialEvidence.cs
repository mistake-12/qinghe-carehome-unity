using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        // Existing prototype speeds, shared by estimates and execution. Map units/min,
        // not metres or clinically calibrated walking speeds.
        public float ResidentPace(CareSupport support,float stamina)
        {
            float pace=support==CareSupport.AssistTwo?CareModelConstants.AssistTwoPace:support==CareSupport.AssistOne?CareModelConstants.AssistOnePace:
                support==CareSupport.Prompt?CareModelConstants.PromptPace:CareModelConstants.IndependentPace;
            return pace*(housingOperations?Mathf.Lerp(.85f,1.08f,Mathf.Clamp01(stamina/100f)):1);
        }
        float MovementPace(CareAgent agent)
        {
            if(agent.role==CareRole.Resident)return ResidentPace(agent.mobilitySupport,agent.stamina);
            if(!IsCareStaff(agent))return CareModelConstants.IndependentPace;
            if(!string.IsNullOrEmpty(agent.v2EscortSessionId))
            {
                var escort=escorts.FirstOrDefault(x=>x.staffIds.Contains(agent.id)&&(x.state=="同行中"||x.state=="返房同行中"));
                var companion=escort==null?HousingCompanion(agent)??LifecycleCompanion(agent):residents.FirstOrDefault(x=>x.id==escort.residentId);
                if(companion!=null)return ResidentPace(companion.mobilitySupport,companion.stamina);
            }
            return CareModelConstants.StaffPace;
        }
        public string JourneyEstimate(float distance,CareSupport support,float stamina)
        {
            if(float.IsInfinity(distance)||float.IsNaN(distance))return "不可达";
            float time=distance/ResidentPace(support,stamina);
            int helpers=support==CareSupport.AssistTwo?2:support==CareSupport.AssistOne?1:0;
            return distance.ToString("F1")+" 地图单位 / 约"+time.ToString("F1")+" 模拟分钟"+
                (helpers>0?" / 同行下限 "+(time*helpers).ToString("F1")+" 模拟人分钟":" / 可自行移动");
        }
        public string NeedQueueReason(CareNeedEpisode need)
        {
            if(need.relieved>=0)return "已缓解";
            if(need.firstReported<0)return "尚未公开；员工没有此需要信息";
            var resident=residents.FirstOrDefault(x=>x.id==need.residentId);
            if(resident==null)return "本人不在院";
            var task=need.taskIds.Select(Task).LastOrDefault(x=>x!=null&&x.state!=CareTaskState.Completed&&x.state!=CareTaskState.Cancelled);
            if(task==null)return need.awaitingResolution?"本人要求复查，尚无后续工单":"已公开但尚无有效工单";
            if(task.state==CareTaskState.AwaitingFeedback)return "等待本人反馈";
            if(task.state==CareTaskState.Serving)return "正在实际服务";
            if(task.state==CareTaskState.Travelling)return "人员正在前往现场";
            var onDuty=CareStaff().Where(StaffOnDuty).ToArray();
            if(onDuty.Length==0)return "当前无在岗照护人员";
            int free=onDuty.Count(x=>MayServe(x,task,true));
            if(free<task.requiredStaff)return "等待合格空闲人员 "+free+"/"+task.requiredStaff+"（含资格、疲劳及预约限制）";
            if(!onDuty.Any(x=>MayServe(x,task)))return "等待符合本人照护偏好的执行者";
            return "等待分配；有合格人员可接单";
        }
        public bool RequestKnownNeedFollowup(int needId)
        {
            var need=needEpisodes.FirstOrDefault(x=>x.id==needId&&x.relieved<0&&x.firstReported>=0);
            if(need==null)return false;
            var resident=residents.FirstOrDefault(x=>x.id==need.residentId);if(resident==null)return false;
            var task=CreateTask(resident,need.kind);if(task==null)return false;
            task.source="player_known_need_followup";
            Intervention("公开需要复查","N"+need.id+" → T"+task.id);
            Event(manager,"安排后续复查","N"+need.id+"保留原始需要时间；T"+task.id+"进入正常人员队列",task.id);
            SaveSnapshot("安排公开需要复查");return true;
        }
        void DrawSpatialQueue()
        {
            GUILayout.Space(10);GUILayout.Label("公开需要处理队列 · 持续最久优先",headStyle);
            foreach(var need in needEpisodes.Where(x=>x.relieved<0&&x.firstReported>=0).OrderBy(x=>x.emerged).Take(12).ToArray())
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("N"+need.id+" "+need.residentId+" · "+NeedName(need.kind)+" · "+
                    (minute-need.emerged).ToString("F0")+" 分钟 · "+NeedQueueReason(need),textStyle,GUILayout.Width(1120));
                bool noActive=!need.taskIds.Select(Task).Any(x=>x!=null&&x.state!=CareTaskState.Completed&&x.state!=CareTaskState.Cancelled);
                if(noActive&&GUILayout.Button("安排后续复查",buttonStyle,GUILayout.Width(160)))RequestKnownNeedFollowup(need.id);
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("仅公开需要可安排；复查仍占用真实班次和人员，不自动视为已解决。",smallStyle);
        }
    }
}
