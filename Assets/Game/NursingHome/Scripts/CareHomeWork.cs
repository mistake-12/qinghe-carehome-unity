using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public readonly List<CareWorkInterval> workIntervals=new List<CareWorkInterval>();
        public readonly List<CareNeedEpisode> needEpisodes=new List<CareNeedEpisode>();
        readonly Dictionary<string,CareNeedEpisode> openNeeds=new Dictionary<string,CareNeedEpisode>();
        static readonly string[] TrackedNeeds={"Meal","Hygiene","Social","Reassure","Comfort"};
        int needSequence;
        void ResetNeedLedger(){needEpisodes.Clear();openNeeds.Clear();needSequence=0;}
        string NeedKey(CareAgent resident,string kind)=>resident.id+":"+(kind=="Check"?"Reassure":kind);
        CareNeedEpisode OpenNeed(CareAgent resident,string kind,string origin)
        {
            if(kind=="Check")kind="Reassure";
            if(!TrackedNeeds.Contains(kind))return null;
            string key=NeedKey(resident,kind);
            if(openNeeds.TryGetValue(key,out var existing))return existing;
            var episode=new CareNeedEpisode{id=++needSequence,residentId=resident.id,kind=kind,origin=origin,emerged=minute,
                exitThreshold=origin=="本人提出请求"?Mathf.Min(45,Mathf.Max(0,RemainingNeed(resident,kind)-10)):45};
            openNeeds.Add(key,episode);needEpisodes.Add(episode);return episode;
        }
        void CloseNeedIfRelieved(CareAgent resident,string kind,string source)
        {
            string key=NeedKey(resident,kind);
            if(!openNeeds.TryGetValue(key,out var episode)||RemainingNeed(resident,kind)>episode.exitThreshold)return;
            if(episode.awaitingResolution&&(source=="状态下降；来源未归因"||source=="员工到场服务"))return;
            episode.awaitingResolution=false;
            episode.relieved=minute;episode.reliefSource=source;openNeeds.Remove(key);
        }
        void ObserveResidentNeeds()
        {
            foreach(var resident in residents)
                foreach(string kind in TrackedNeeds)
                {
                    float level=RemainingNeed(resident,kind);
                    string key=NeedKey(resident,kind);
                    if(openNeeds.ContainsKey(key))CloseNeedIfRelieved(resident,kind,"状态下降；来源未归因");
                    else if(level>=58)OpenNeed(resident,kind,"状态达到预设阈值");
                }
        }
        void ReportNeed(CareAgent resident,CareTask task)
        {
            PublishTaskInformation(resident,task);
            var episode=OpenNeed(resident,task.kind,"本人提出请求");if(episode==null)return;
            if(episode.firstReported<0)episode.firstReported=minute;
            if(!episode.taskIds.Contains(task.id))episode.taskIds.Add(task.id);
        }
        void RecordNeedContact(CareAgent resident,CareAgent visitor)
        {
            foreach(string kind in TrackedNeeds)
            {
                if(RemainingNeed(resident,kind)>=58)OpenNeed(resident,kind,"状态达到预设阈值");
                if(openNeeds.TryGetValue(NeedKey(resident,kind),out var episode)&&episode.firstContact<0)
                {episode.firstContact=minute;episode.firstContactWith=visitor==null?"":visitor.id;}
            }
        }
        void RecordNeedService(CareAgent resident,CareTask task)
        {
            if(!openNeeds.TryGetValue(NeedKey(resident,task.kind),out var episode))return;
            if(episode.firstService<0)episode.firstService=minute;
            episode.lastService=minute;episode.serviceAttempts++;
            CloseNeedIfRelieved(resident,task.kind,task.source=="family_visit"?"家属现场帮助":"员工到场服务");
        }
        void RecordNeedFeedback(CareTask task,string response,bool wantsRecheck)
        {
            RecordPersonalFeedback(task,response,wantsRecheck);
            var episode=needEpisodes.LastOrDefault(x=>x.residentId==ResidentOf(task).id&&x.taskIds.Contains(task.id));
            if(episode==null)return;
            episode.feedback=response;
            string key=NeedKey(ResidentOf(task),task.kind);
            if(wantsRecheck)
            {
                if(openNeeds.TryGetValue(key,out var newer)&&newer!=episode)
                {
                    if(episode.firstContact<0)episode.firstContact=newer.firstContact;
                    if(episode.firstReported<0)episode.firstReported=newer.firstReported;
                    foreach(int taskId in newer.taskIds)if(!episode.taskIds.Contains(taskId))episode.taskIds.Add(taskId);
                    needEpisodes.Remove(newer);
                }
                episode.awaitingResolution=true;episode.relieved=-1;episode.reliefSource="";episode.confirmed=-1;
                openNeeds[key]=episode;
            }
            else if(response!="未回应")
            {
                if(episode.confirmed<0)episode.confirmed=minute;
                if(episode.awaitingResolution)
                {
                    episode.awaitingResolution=false;
                    CloseNeedIfRelieved(ResidentOf(task),task.kind,
                        task.source=="family_visit"?"家属现场帮助":"员工到场服务");
                }
            }
        }
        bool ActualContact(CareAgent resident,CareAgent visitor)
        {
            if(resident==null||visitor==null||Vector2.Distance(resident.position,visitor.position)>5.5f)return false;
            var residentRoom=map.rooms.FirstOrDefault(x=>x.bounds.Contains(resident.position));
            var visitorRoom=map.rooms.FirstOrDefault(x=>x.bounds.Contains(visitor.position));
            if(residentRoom!=visitorRoom)return false;
            if(residentRoom==null&&Vector2.Distance(resident.position,visitor.position)>=2.5f)return false;
            return navigation.Distance(resident.position,visitor.position)<=5.5f;
        }
        void MissedResidentContact(CareTask task,CareAgent resident,CareAgent primary,CareAgent partner)
        {
            task.missedContacts++;
            if(task.source=="family_visit")task.source="family_visit_interrupted";
            primary.taskId=-1;primary.activity="到场未见本人";primary.nextDecision=minute+2;
            if(partner!=null){partner.taskId=-1;partner.activity="到场未见本人";partner.nextDecision=minute+2;}
            if(task.missedContacts>=3)
            {
                task.state=CareTaskState.Cancelled;task.completed=minute;
                task.outcome="多次到场未见本人；未提供服务，需重新评估";
                if(resident.taskId==task.id){resident.taskId=-1;resident.nextDecision=minute+2;}
            }
            else
            {
                bool preserve=CommitmentModelEnabled&&task.state==CareTaskState.Serving&&task.remaining>0&&!string.IsNullOrEmpty(task.workflowPhase)&&task.workflowPhase!="完成";
                task.resumeServicePhase=preserve;task.state=CareTaskState.Waiting;task.target=resident.position;if(!preserve)task.remaining=task.duration;
                task.claimed=task.arrived=-1;task.executorId=task.partnerId="";task.caregiver=-1;
                WakeAvailableStaff(task);
            }
            Event(primary,"到场未见",resident.name+"不在实际接触范围；T"+task.id+
                (task.state==CareTaskState.Waiting?"重新安排到其当前位置":"停止重复追访"),task.id);
        }
        readonly List<CareWorkInterval> activeWorkIntervals=new List<CareWorkInterval>();
        bool TaskTeamValid(CareTask task,bool requirePartnerContact)
        {
            var primary=Executor(task);
            if(primary==null||primary.taskId!=task.id)return false;
            if(task.requiredStaff<2)return true;
            var partner=Partner(task);
            return partner!=null&&partner!=primary&&IsCareStaff(partner)&&partner.taskId==task.id&&
                (!requirePartnerContact||ActualContact(ResidentOf(task),partner));
        }
        void RecoverTaskTeam(CareTask task)
        {
            EndWorkIntervals(task);
            if(task.source=="family_visit")task.source="family_visit_interrupted";
            foreach(var staff in agents.Where(x=>x.role!=CareRole.Resident&&x.taskId==task.id))
            {
                staff.taskId=-1;staff.route.Clear();staff.arrivalAction="";staff.actionUntil=0;
                staff.activity="工单重新安排";InvalidateDecision(staff);staff.nextDecision=minute+2;
            }
            bool preserve=CommitmentModelEnabled&&task.state==CareTaskState.Serving&&task.remaining>0&&!string.IsNullOrEmpty(task.workflowPhase)&&task.workflowPhase!="完成";
            task.resumeServicePhase=preserve;task.state=CareTaskState.Waiting;if(!preserve)task.remaining=task.duration;
            task.claimed=task.arrived=-1;task.caregiver=-1;task.executorId=task.partnerId="";
            if(!preserve){task.workflowPhase="";task.workflowPhaseRemaining=task.workflowDirectDuration=task.workflowClosingDuration=0;}
            WakeAvailableStaff(task);
            Event(ResidentOf(task),"工单恢复","T"+task.id+"人员记录或双人到场条件失效，重新排队；未记作服务完成",task.id);
        }
        void RecoverInvalidTaskTeams()
        {
            foreach(var task in tasks.Where(x=>x.state==CareTaskState.Travelling||x.state==CareTaskState.Serving).ToArray())
                if(!TaskTeamValid(task,task.state==CareTaskState.Serving))RecoverTaskTeam(task);
        }
        int workArchiveBatch;
        void ResetWorkIntervals(){workIntervals.Clear();activeWorkIntervals.Clear();workArchiveBatch=0;}
        void CloseWorkInterval(CareWorkInterval interval)
        {
            interval.to=minute;activeWorkIntervals.Remove(interval);
            if(workIntervals.Count>1200)ArchiveWorkIntervals();
        }
        void ArchiveWorkIntervals()
        {
            var completed=workIntervals.Where(x=>x.to>=0).Take(400).ToArray();
            if(completed.Length<200)return;
            if(writeFiles)
            {
                if(string.IsNullOrEmpty(outputDirectory))return;
                try
                {
                    Directory.CreateDirectory(outputDirectory);
                    string path=Path.Combine(outputDirectory,"work-intervals-"+workArchiveBatch.ToString("D4")+".jsonl");
                    string temporary=path+".tmp";
                    File.WriteAllText(temporary,string.Join("\n",completed.Select(JsonUtility.ToJson).ToArray())+"\n",Encoding.UTF8);
                    File.Move(temporary,path);
                    workArchiveBatch++;
                }
                catch(Exception e){storageStatus="工作记录归档失败："+e.GetType().Name;return;}
            }
            foreach(var interval in completed)workIntervals.Remove(interval);
        }
        bool PhasedService(CareTask task)=>task.kind=="Meal"||task.kind=="Hygiene"||task.kind=="Comfort";
        void BeginWorkInterval(CareTask task,CareAgent staff,string phase,float distance=0)
        {
            if(!housingOperations||staff==null)return;
            foreach(var open in activeWorkIntervals.Where(x=>x.staffId==staff.id).ToArray())CloseWorkInterval(open);
            var interval=new CareWorkInterval{taskId=task.id,staffId=staff.id,
                residentId=ResidentOf(task).id,phase=phase,from=minute,
                routeDistance=distance,source="游戏流程假设；SONAR仅参考动作分类"};
            workIntervals.Add(interval);activeWorkIntervals.Add(interval);
        }
        void EndWorkIntervals(CareTask task)
        {
            if(!housingOperations)return;
            foreach(var interval in activeWorkIntervals.Where(x=>x.taskId==task.id).ToArray())CloseWorkInterval(interval);
        }
        void StartWorkTravel(CareTask task,CareAgent primary,CareAgent partner)
        {
            if(!housingOperations)return;
            BeginWorkInterval(task,primary,"行走到场",navigation.Distance(primary.position,task.target));
            if(partner!=null)BeginWorkInterval(task,partner,"行走到场",navigation.Distance(partner.position,task.target));
        }
        void SetWorkPhase(CareTask task,string phase,float duration)
        {
            task.workflowPhase=phase;task.workflowPhaseRemaining=duration;
            EndWorkIntervals(task);
            BeginWorkInterval(task,Executor(task),phase);
            BeginWorkInterval(task,Partner(task),phase);
            Event(Executor(task),"照护步骤",task.title+" · "+phase+"，预计 "+Mathf.CeilToInt(duration)+" 分钟",task.id);
        }
        void StartWorkService(CareTask task)
        {
            if(!housingOperations){WakeBriefTalk(task);return;}
            if(CommitmentModelEnabled&&task.resumeServicePhase){task.resumeServicePhase=false;SetWorkPhase(task,task.workflowPhase,task.workflowPhaseRemaining);WakeBriefTalk(task);return;}
            if(PhasedService(task))
            {
                float original=task.remaining;
                var primary=Executor(task);var partner=Partner(task);
                float skill=Mathf.Min(primary.careSkill,partner==null?primary.careSkill:partner.careSkill);
                float factor=Mathf.Lerp(.9f,1.12f,skill/100f);
                task.workflowDirectDuration=original*.6f/factor;
                task.workflowClosingDuration=original*.2f;
                task.remaining=original*.2f+task.workflowDirectDuration+task.workflowClosingDuration;
                SetWorkPhase(task,"准备",original*.2f);
            }
            else SetWorkPhase(task,"直接服务",task.remaining);
            WakeBriefTalk(task);
        }
        void AdvanceWorkService(CareTask task,float delta)
        {
            if(!housingOperations){task.remaining=Mathf.Max(0,task.remaining-delta);return;}
            float unused=delta;
            while(unused>.0001f&&task.workflowPhase!="完成")
            {
                float used=Mathf.Min(unused,task.workflowPhaseRemaining);
                task.workflowPhaseRemaining-=used;unused-=used;
                if(task.workflowPhaseRemaining>.0001f)break;
                if(task.workflowPhase=="准备")SetWorkPhase(task,"直接照护",task.workflowDirectDuration);
                else if(task.workflowPhase=="直接照护")SetWorkPhase(task,"收尾与记录",task.workflowClosingDuration);
                else {EndWorkIntervals(task);task.workflowPhase="完成";}
            }
            task.remaining=Mathf.Max(0,task.remaining-delta);
        }
        void ReconcileWorkIntervals()
        {
            if(!housingOperations)return;
            foreach(var interval in activeWorkIntervals.ToArray())
            {
                var task=Task(interval.taskId);
                if(task==null||task.state!=CareTaskState.Travelling&&task.state!=CareTaskState.Serving)
                    CloseWorkInterval(interval);
            }
        }
    }
}
