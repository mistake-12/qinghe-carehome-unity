using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace CareHome
{
    [Serializable] public sealed class CareScalar {public string name,value;}
    [Serializable] public sealed class CareRouteState
    {public string id,action;public Vector2 destination;public float actionMinutes;public bool visible;public List<Vector2> points;}
    [Serializable] public sealed class CareSaveGame
    {
        public int version=7;public int foundationSchemaVersion;public string mapSignature;public CareSnapshot snapshot;
        public int commitmentSchemaVersion,commitmentSequence,handoverSequence,briefTalkSequence;
        public int communicationSchemaVersion,conversationSequence;
        public int personalInformationSchemaVersion;
        public int provenanceSchemaVersion;
        public string modelVersion;
        public CareExperimentControls controls;
        public CareHomeTuning savedTuning;
        public int aiRequests,aiTokens,aiUncertainTokens;
        public HousingBatchPlan initialPlan;
        public List<string> residents=new List<string>();
        public List<CareAgent> departed;public List<CareLifecycleEvent> lifecycle;
        public List<CareEscort> escorts;public List<CareRouteState> routes=new List<CareRouteState>();
        public List<CareScalar> scalars=new List<CareScalar>();
        public List<CareRoomEnvironment> environment;public List<CareRoommateConflict> conflicts;public List<CareStaffMinute> staffMinutes;
    }
    public sealed partial class CareHomeSimulation
    {
        static readonly string[] SaveScalarNames={"minute","seed","scenario","policy","housingSerial","taskSequence","signalSequence","meetingSequence","lifeSequence",
            "nextLifeEvent","lastReading","lastPartOneMinute","nextAssessment","nextHandover","nextMetric","observedMinute","lastPeriod","wasNight","lastV2Minute",
            "wishesCompleted","meetingsCompleted","roundsCompleted","visitsCompleted","signalsVerified","llmDecisions","localDecisions","staleDecisions","planDecisions","handoverReviews",
            "busyMinutes","availableMinutes","workArchiveBatch","complaintSerial","messageSerial","requestsThisPeriod","roundScale","interventions","loungeCapacity","bathCapacity",
            "reputation","lifeEventsEnabled","housingOperations","housingPairAware","housingWorkloadAware","housingRandomized","autoAssignNewHousingApplications","pilotMode","nextEnvironmentMinute","calibratedServiceScale","metresPerMapUnit","managerHoldUntil",
            "<housingPolicyVersion>k__BackingField","<nextHousingApplicationAt>k__BackingField"};
        static string Exact(float v)=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
        static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
        static bool Finite(Vector2 v)=>Finite(v.x)&&Finite(v.y);
        string MapSignature()=>string.Join("|",map.rooms.Select(x=>x.id+":"+Exact(x.bounds.x)+","+Exact(x.bounds.y)+","+Exact(x.bounds.width)+","+Exact(x.bounds.height)))+
            string.Join("|",map.personSlots.Select(x=>x.id+":"+x.bedId+":"+Exact(x.position.x)+","+Exact(x.position.y)));
        void WritePlayableSave(CareSnapshot snapshot)
        {
            var save=new CareSaveGame{foundationSchemaVersion=1,snapshot=snapshot,mapSignature=MapSignature(),provenanceSchemaVersion=1,personalInformationSchemaVersion=1,communicationSchemaVersion=1,conversationSequence=conversationSequence,commitmentSchemaVersion=1,commitmentSequence=commitmentSequence,handoverSequence=handoverSequence,briefTalkSequence=briefTalkSequence,modelVersion=ModelVersion,controls=new CareExperimentControls{legacyWishesEnabled=LegacyWishesEnabled,personalInformationEnabled=PersonalInformationEnabled,communicationModelEnabled=CommunicationModelEnabled,commitmentsEnabled=CommitmentModelEnabled,foundationEnabled=FoundationEnabled},savedTuning=tuning,residents=residents.Select(x=>x.id).ToList(),departed=departedAgents,
                lifecycle=lifecycle,escorts=escorts,environment=roomEnvironment,conflicts=roommateConflicts,staffMinutes=staffMinuteLedger,
                aiRequests=ai.Requests,aiTokens=ai.Tokens,aiUncertainTokens=ai.UncertainTokens,initialPlan=lastHousingPlan};
            foreach(string name in SaveScalarNames)
            {
                var f=GetType().GetField(name,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);if(f==null)continue;
                save.scalars.Add(new CareScalar{name=name,value=Convert.ToString(f.GetValue(this),System.Globalization.CultureInfo.InvariantCulture)});
            }
            foreach(var a in agents)save.routes.Add(new CareRouteState{id=a.id,destination=a.destination,action=a.arrivalAction,
                actionMinutes=a.actionMinutes,points=a.route.ToList(),visible=a.body&&a.body.gameObject.activeSelf});
            string file=Path.Combine(outputDirectory,"savegame.json"),temp=file+".tmp";
            File.WriteAllText(temp,JsonUtility.ToJson(save,true),Encoding.UTF8);
            if(File.Exists(file))File.Replace(temp,file,file+".previous");else File.Move(temp,file);
        }
        public bool LoadPlayableSave(string path,out string result)
        {
            CareSaveGame save;CareHomeTuning restoredTuning=null;var scalarValues=new Dictionary<FieldInfo,object>();
            try
            {
                save=JsonUtility.FromJson<CareSaveGame>(File.ReadAllText(path,Encoding.UTF8));
                if(save==null||save.version<3||save.version>7||save.snapshot==null)throw new InvalidDataException("需要第三至第七版可恢复存档，旧 snapshot 是运行档案");
                if(save.version>=4&&save.personalInformationSchemaVersion!=1||save.version==3&&save.personalInformationSchemaVersion!=0)throw new InvalidDataException("个人信息档案版本与核心存档不一致");
                if(save.version>=5&&save.communicationSchemaVersion!=1||save.version<5&&save.communicationSchemaVersion!=0)throw new InvalidDataException("交流档案版本与核心存档不一致");
                if(save.version==7&&save.foundationSchemaVersion!=1||save.version<7&&save.foundationSchemaVersion!=0)throw new InvalidDataException("生活模型档案版本不一致");
                if(save.version>=6&&save.commitmentSchemaVersion!=1||save.version<6&&save.commitmentSchemaVersion!=0)throw new InvalidDataException("责任档案版本与核心存档不一致");
                // JsonUtility can materialize absent nested classes with zero-valued fields.
                // A root marker, rather than null checks, distinguishes genuine legacy v3 files.
                if(save.provenanceSchemaVersion<0||save.provenanceSchemaVersion>1)throw new InvalidDataException("未知参数档案版本");
                bool hasProvenance=save.provenanceSchemaVersion==1;
                if(hasProvenance&&(save.controls==null||save.controls.schemaVersion!=1||save.version>=5&&save.controls.communicationModelEnabled&&!save.controls.personalInformationEnabled||save.version>=6&&save.controls.commitmentsEnabled&&!save.controls.communicationModelEnabled))throw new InvalidDataException("存档要求不兼容的交流机制或未知实验控制版本");
                if(hasProvenance&&!ValidSavedTuning(save.savedTuning))throw new InvalidDataException("存档中的照护参数无效");
                if(hasProvenance)restoredTuning=save.savedTuning;
                else {var resource=Resources.Load<TextAsset>("CareHomePartOneParameters");restoredTuning=resource?JsonUtility.FromJson<CareHomeTuning>(resource.text):new CareHomeTuning();if(!ValidSavedTuning(restoredTuning))throw new InvalidDataException("旧档没有参数副本，当前资源参数无效");}
                if(save.mapSignature!=MapSignature())throw new InvalidDataException("地图结构不同，拒绝恢复");
                var people=save.snapshot.agents;
                if(people==null||people.Any(x=>x==null||string.IsNullOrEmpty(x.id)||!Finite(x.position))||people.Select(x=>x.id).Distinct().Count()!=people.Count)throw new InvalidDataException("人物ID或坐标无效");
                foreach(var role in new[]{CareRole.Manager,CareRole.Device,CareRole.CareLead})if(people.Count(x=>x.role==role)!=1)throw new InvalidDataException("缺少唯一管理角色");
                if(save.residents==null||save.departed==null||save.lifecycle==null||save.escorts==null||save.environment==null||save.conflicts==null||save.staffMinutes==null||save.scalars==null)throw new InvalidDataException("存档未完整写入");
                if(people.Concat(save.departed).Select(x=>x.id).Distinct().Count()!=people.Count+save.departed.Count)throw new InvalidDataException("在住与历史人物ID冲突");
                if(save.residents.Distinct().Count()!=save.residents.Count||save.residents.Any(id=>!people.Any(x=>x.id==id)))throw new InvalidDataException("住民引用无效");
                var occupied=people.Where(x=>save.residents.Contains(x.id)).ToArray();
                if(occupied.Select(x=>x.bedId).Distinct().Count()!=occupied.Length||occupied.Any(x=>!map.personSlots.Any(b=>b.bedId==x.bedId)))throw new InvalidDataException("床位重复或未知");
                if(save.routes==null||save.routes.Count!=people.Count||save.routes.Select(x=>x.id).Distinct().Count()!=people.Count||people.Any(x=>!save.routes.Any(r=>r.id==x.id)))throw new InvalidDataException("缺少或重复人物路线");
                if(save.routes.Any(x=>x.points==null||!Finite(x.destination)||!Finite(x.actionMinutes)||x.points.Any(p=>!Finite(p))))throw new InvalidDataException("无效路线");
                var s=save.snapshot;
                if(s.tasks==null||s.meetings==null||s.lifeEvents==null||s.devices==null||s.signals==null||s.weekShifts==null||s.weekActivities==null||s.housingRules==null||s.housingApplications==null||s.needEpisodes==null||s.workIntervals==null||s.occupancyRecords==null)throw new InvalidDataException("缺少运行状态表");
                if(s.tasks.Select(x=>x.id).Distinct().Count()!=s.tasks.Count||s.housingApplications.Select(x=>x.id).Distinct().Count()!=s.housingApplications.Count)throw new InvalidDataException("工单或申请ID重复");
                var known=new HashSet<string>(people.Concat(save.departed).Select(x=>x.id));
                if(s.tasks.Any(x=>!known.Contains(x.residentId))||people.Where(x=>x.role==CareRole.Family).Any(x=>!known.Contains(x.linkedResidentId)))throw new InvalidDataException("人物稳定引用不存在");
                if(s.devices.Select(x=>x.id).Distinct().Count()!=s.devices.Count||s.devices.Any(x=>!map.personSlots.Any(b=>b.bedId==x.bedId)||!string.IsNullOrEmpty(x.residentId)&&!save.residents.Contains(x.residentId)))throw new InvalidDataException("设备引用无效");
                var reserved=s.housingApplications.Where(x=>x.state=="已预留"||x.state=="接人中"||x.state=="同行中").Select(x=>x.bedId)
                    .Concat(save.lifecycle.Where(x=>x.kind=="搬房"&&x.state!="完成"&&x.state!="取消").Select(x=>x.targetBedId)).ToArray();
                if(reserved.Distinct().Count()!=reserved.Length||reserved.Any(b=>occupied.Any(x=>x.bedId==b)||!map.personSlots.Any(x=>x.bedId==b)))throw new InvalidDataException("床位预留冲突");
                if(s.housingApplications.Any(x=>(x.state=="接人中"||x.state=="同行中")&&!people.Any(p=>p.id==x.residentId)))throw new InvalidDataException("缺少到院人员");
                if(people.Any(x=>x.taskId>=0&&!s.tasks.Any(t=>t.id==x.taskId)))throw new InvalidDataException("人物工单引用失效");
                foreach(var item in save.scalars)
                {
                    if(!SaveScalarNames.Contains(item.name)||scalarValues.Keys.Any(f=>f.Name==item.name))throw new InvalidDataException("未知或重复运行参数");
                    var f=GetType().GetField(item.name,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);if(f==null)throw new InvalidDataException("参数不存在");
                    object value=Convert.ChangeType(item.value,f.FieldType,System.Globalization.CultureInfo.InvariantCulture);
                    if(value is float number&&!Finite(number))throw new InvalidDataException("参数非有限数");scalarValues.Add(f,value);
                }
                if(SaveScalarNames.Any(n=>!scalarValues.Keys.Any(f=>f.Name==n)))throw new InvalidDataException("缺少运行参数");
                float scale=Convert.ToSingle(scalarValues.First(x=>x.Key.Name=="metresPerMapUnit").Value);
                if(scale<.05f||scale>1)throw new InvalidDataException("无效建筑比例");
                int Counter(string name)=>Convert.ToInt32(scalarValues.First(x=>x.Key.Name==name).Value);
                int highest=people.Concat(save.departed).Where(x=>x.id.StartsWith("E",StringComparison.Ordinal)).Select(x=>int.TryParse(x.id.Substring(1),out int n)?n:0).DefaultIfEmpty(0).Max();
                if(Counter("housingSerial")<highest||Counter("taskSequence")<s.tasks.Select(x=>x.id).DefaultIfEmpty(0).Max()||Counter("signalSequence")<s.signals.Select(x=>x.id).DefaultIfEmpty(0).Max())throw new InvalidDataException("ID计数器回退，可能复用历史身份");
                if(save.snapshot.tasks.Any(x=>x.state<=CareTaskState.Serving&&!save.residents.Contains(x.residentId)))throw new InvalidDataException("有效工单指向离院人员");
                if(save.version>=4&&!ValidPersonalInformation(save))throw new InvalidDataException("个人资料、信息视角或来源记录无效");
                if(save.version>=5&&(!ValidConversations(save)||!save.controls.communicationModelEnabled&&save.snapshot.conversations.Any(ConversationOpen)))throw new InvalidDataException("交流状态、视角、身份或资源预留无效");
                if(save.version==7&&(!ValidFoundation(save)||save.controls.foundationEnabled&&!save.controls.commitmentsEnabled))throw new InvalidDataException("关系、参与、调查或基础模型依赖无效");
                if(save.version>=6&&!ValidCommitments(save))throw new InvalidDataException("承诺、交班、并发交流或剩余阶段无效");
            }
            catch(Exception e){result="读档未改变当前局："+e.Message;return false;}
            try
            {
                string previousOutput=outputDirectory;
                if(writeFiles&&!string.IsNullOrEmpty(previousOutput))
                {outputDirectory=Path.Combine(previousOutput,"preload-backup-"+Guid.NewGuid().ToString("N").Substring(0,6));SaveSnapshot("读档前独立备份");outputDirectory=previousOutput;}
                ai.CancelPending();ai.RestoreBudgetFloor(save.aiRequests,save.aiTokens,save.aiUncertainTokens);ai.forceLocal=true;research=null;researchSuspendedMain=false;
                if(actorRoot){actorRoot.gameObject.SetActive(false);Destroy(actorRoot.gameObject);}
                actorRoot=new GameObject("读档智能体").transform;actorRoot.SetParent(transform);
                var s=save.snapshot;agents=s.agents;residents=agents.Where(x=>save.residents.Contains(x.id)).ToList();
                caregivers=agents.Where(x=>x.role==CareRole.Caregiver).ToList();nurses.Clear();nurses.AddRange(agents.Where(x=>x.role==CareRole.Nurse));
                families=agents.Where(x=>x.role==CareRole.Family).ToList();manager=agents.First(x=>x.role==CareRole.Manager);device=agents.First(x=>x.role==CareRole.Device);careLead=agents.First(x=>x.role==CareRole.CareLead);
                departedAgents.Clear();departedAgents.AddRange(save.departed??new List<CareAgent>());lastHousingPlan=save.initialPlan;
                tasks=s.tasks;taskById.Clear();foreach(var t in tasks)taskById.Add(t.id,t);meetings=s.meetings;lifeEvents=s.lifeEvents;
                careDevices.Clear();careDevices.AddRange(s.devices);signals.Clear();signals.AddRange(s.signals);
                ReplaceList(roomPlacements,s.roomPlacements);ReplaceList(weekShifts,s.weekShifts);ReplaceList(weekActivities,s.weekActivities);ReplaceList(socialGroups,s.socialGroups);
                ReplaceList(phones,s.phones);ReplaceList(messages,s.messages);ReplaceList(contacts,s.contacts);ReplaceList(complaints,s.complaints);
                ReplaceList(housingRules,s.housingRules);ReplaceList(housingApplications,s.housingApplications);ReplaceList(occupancyRecords,s.occupancyRecords);
                ReplaceList(workIntervals,s.workIntervals);ReplaceList(needEpisodes,s.needEpisodes);ReplaceList(escorts,save.escorts);ReplaceList(lifecycle,save.lifecycle);
                ReplaceList(roomEnvironment,save.environment);ReplaceList(roommateConflicts,save.conflicts);ReplaceList(staffMinuteLedger,save.staffMinutes);
                foreach(var item in scalarValues)item.Key.SetValue(this,item.Value);
                runControls=save.provenanceSchemaVersion==1?save.controls:new CareExperimentControls();
                ResetConversations();if(save.version>=5){ReplaceList(conversations,s.conversations);conversationSequence=save.conversationSequence;}else runControls.communicationModelEnabled=false;
                ResetCommitments();if(save.version>=6){ReplaceList(commitments,s.commitments);ReplaceList(handovers,s.handovers);ReplaceList(briefTalks,s.briefTalks);commitmentSequence=save.commitmentSequence;handoverSequence=save.handoverSequence;briefTalkSequence=save.briefTalkSequence;}else runControls.commitmentsEnabled=false;
                foundation=save.version==7?s.foundation:new CareFoundationState();if(save.version<7)runControls.foundationEnabled=false;
                if(save.version==3){runControls.personalInformationEnabled=false;MigrateLegacyPersonalInformation();foreach(var app in housingApplications){app.personalInformationVersion=0;app.abilities=null;app.communicationProfile=null;app.personalFacts=new List<CarePersonalFact>();}}
                tuning=restoredTuning;provenanceTuningSource=save.provenanceSchemaVersion==1?"存档参数副本（未作机构校准）":"旧档缺少参数副本；沿用当前资源，原参数未核实";
                RebuildIdentityProjections();pendingHousingAgents.Clear();
                foreach(var app in housingApplications.Where(x=>x.state=="接人中"||x.state=="同行中"))pendingHousingAgents.Add(app.id,Person(app.residentId));
                activeWorkIntervals.Clear();activeWorkIntervals.AddRange(workIntervals.Where(x=>x.to<0));openNeeds.Clear();needSequence=needEpisodes.Select(x=>x.id).DefaultIfEmpty(0).Max();
                foreach(var n in needEpisodes.Where(x=>x.relieved<0&&x.censoredAt<0))openNeeds[n.residentId+":"+n.kind]=n;
                foreach(var a in agents)
                {
                    var slot=map.personSlots.FirstOrDefault(x=>x.id==a.id)??map.personSlots.FirstOrDefault(x=>x.bedId==a.bedId)??map.personSlots[0];
                    Spawn(a,slot);var state=save.routes.First(x=>x.id==a.id);a.route=new Queue<Vector2>(state.points);a.destination=state.destination;a.arrivalAction=state.action;a.actionMinutes=state.actionMinutes;
                    a.pendingDecision=false;a.pendingIdle=false;a.body.gameObject.SetActive(state.visible);
                }
                records.Clear();accumulator=0;paused=true;generation++;housingDistances.Clear();housingEntryDistances.Clear();housingFacilityDistances.Clear();
                requestBaseline=ai.Requests;tokenBaseline=ai.Tokens;
                runId=s.runId+"-resume-"+Guid.NewGuid().ToString("N").Substring(0,6);provenanceParentRunId=s.runId;OpenRun();PositionBoundDeviceViews();RefreshDeviceVisuals();result="恢复成功，已暂停并使用本地决策；原局档案保留，继续后写入新目录";return true;
            }
            catch(Exception e){paused=true;result="恢复中止并保持暂停："+e.Message;return false;}
        }
        static void ReplaceList<T>(List<T> target,List<T> source){target.Clear();if(source!=null)target.AddRange(source);}
    }
}
