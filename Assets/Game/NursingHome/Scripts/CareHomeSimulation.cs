using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation : MonoBehaviour
    {
        public NursingHomeMap map;
        public CareHomeAI ai;
        public List<CareAgent> agents=new List<CareAgent>();
        public List<CareTask> tasks=new List<CareTask>();
        readonly Dictionary<int,CareTask> taskById=new Dictionary<int,CareTask>();
        public List<CareDecisionRecord> records=new List<CareDecisionRecord>();
        public List<CareAgent> residents=new List<CareAgent>(), caregivers=new List<CareAgent>(), families=new List<CareAgent>();
        public CareAgent manager,device;
        public float minute=480,speed=1;
        public bool paused,devicesEnabled,initialized,writeFiles=true;
        public int seed=260930,scenario,policy,selectedAgent;
        public int studyPopulation=18;
        public string runId,outputDirectory,outputRootOverride,storageStatus="",lastEvent="养老院开始运行";
        public int llmDecisions,localDecisions,staleDecisions,planDecisions,handoverReviews;
        public float busyMinutes,availableMinutes;
        public int ScenarioRequests=>ai.Requests-requestBaseline;
        public int ScenarioTokens=>ai.Tokens-tokenBaseline;
        public static readonly string[] ScenarioNames={"A · 巡视与呼叫","B · 加入被动传感","C · 传感与结构化交接"};
        CareHomeNavigation navigation;
        Transform actorRoot;
        BattleCity.CharacterCatalog catalog;
        int generation,taskSequence,lastPeriod,requestBaseline,tokenBaseline;
        float accumulator,nextMetric,observedMinute;
        bool wasNight;
        bool exitSaved;
        public bool IsNight=>minute%1440>=1320||minute%1440<360;
        public float EffectiveSpeed=>ai&&ai.Pending>0?Mathf.Min(speed,1):speed;
        public string Clock=>ClockAt(minute);
        public static string ClockAt(float time)=>"第"+(Mathf.FloorToInt(time/1440)+1)+"天 "+(Mathf.FloorToInt(time)%1440/60).ToString("00")+":"+(Mathf.FloorToInt(time)%60).ToString("00");
        public bool IsOnDuty(CareAgent person)=>person!=null&&person.recruited&&ScheduledNow(person);
        void Start()
        {
            bool review=Array.IndexOf(Environment.GetCommandLineArgs(),"--carehome-ui-review")>=0;
            bool checking=Application.isBatchMode||CareHomeStandaloneCheck.Enabled||review;
            if(!initialized){ReadExperimentControlsFromCommandLine();Initialize(GetComponent<NursingHomeMap>(),0,checking,!checking,!checking||review);}
            if(review){paused=true;diaryExpanded=true;panel=6;Screen.SetResolution(1600,900,false);}
            if(CareHomeStandaloneCheck.Enabled&&!GetComponent<CareHomeStandaloneCheck>())gameObject.AddComponent<CareHomeStandaloneCheck>();
        }
        public void Initialize(NursingHomeMap floor,int scenarioIndex=0,bool local=false,bool save=true,bool operations=false)
        {
            map=floor;if(!map)throw new InvalidOperationException("Nursing home map is required.");
            writeFiles=save;ai=GetComponent<CareHomeAI>();if(!ai)ai=gameObject.AddComponent<CareHomeAI>();ai.forceLocal=local||Array.IndexOf(Environment.GetCommandLineArgs(),"--carehome-local")>=0;
            ai.PendingCancelled-=InvalidateAllDecisions;ai.PendingCancelled+=InvalidateAllDecisions;
            map.simulationInterface=true;map.showInterface=false;map.peopleRoot.SetActive(false);
            catalog=Resources.Load<BattleCity.CharacterCatalog>("CharacterCatalog");
            if(!catalog)throw new InvalidOperationException("Character catalog is missing.");
            navigation=new CareHomeNavigation();initialized=true;StartScenario(scenarioIndex,false,operations);map.FitMap();
        }
        public void StartScenario(int index,bool deferInitialSnapshot=false,bool? operationsMode=null)
        {
            if(!initialized)return;
            bool requestedOperations=deferInitialSnapshot?false:operationsMode??housingOperations;
            bool leavingResearch=research!=null;CloseResearch();
            if(!leavingResearch&&!string.IsNullOrEmpty(runId))SaveSnapshot("切换情境前保存");
            housingOperations=requestedOperations;
            pilotMode=deferInitialSnapshot;
            researchSuspendedMain=false;
            generation++;ai.CancelPending();provenanceParentRunId="";
            if(actorRoot){actorRoot.gameObject.SetActive(false);Destroy(actorRoot.gameObject);}
            actorRoot=new GameObject("养老院智能体").transform;actorRoot.SetParent(transform);
            agents.Clear();residents.Clear();departedAgents.Clear();lifecycle.Clear();roomEnvironment.Clear();roommateConflicts.Clear();staffMinuteLedger.Clear();nextEnvironmentMinute=0;caregivers.Clear();families.Clear();nurses.Clear();tasks.Clear();taskById.Clear();records.Clear();weekShifts.Clear();
            ResetConversations();
            ResetCommitments();
            scenario=Mathf.Clamp(index,0,2);devicesEnabled=true;minute=480;observedMinute=480;
            accumulator=0;taskSequence=0;lastPeriod=2;nextMetric=720;wasNight=false;policy=0;managerHoldUntil=0;
            llmDecisions=localDecisions=staleDecisions=planDecisions=handoverReviews=0;busyMinutes=availableMinutes=0;requestBaseline=ai.Requests;tokenBaseline=ai.Tokens;
            roundScale=1;interventions=0;loungeCapacity=6;bathCapacity=2;
            selectedAgent=roleFilter=0;paused=false;runId=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6);
            string[] names={"陈秀兰","王建国","李桂芳","张志远","刘淑珍","赵德明","周月华","吴绍成","徐玉琴","孙文华","胡春梅","朱敬安","高淑芬","林世昌","何素云","郭明礼","马玉兰","罗振华","梁惠珍","宋怀德","郑秋霞","谢长青","韩丽萍","唐国良"};
            string[] education={"小学","初中","高中","中专","大专","本科"};
            string[] background={"退休教师，喜欢读书","退休职工，喜欢散步","曾经营小店，熟悉邻里","退休会计，习惯安排日程","退休技工，喜欢整理物品","曾从事农业，重视规律作息"};
            var elderSlots=map.personSlots.Where(x=>x.role=="Resident").ToArray();
            for(int i=0;i<(housingOperations?Mathf.Clamp(studyPopulation,2,24):24);i++)
            {
                var slot=elderSlots[i];var a=new CareAgent{id=slot.id,name=names[i],role=CareRole.Resident,age=68+i*7%23,education=education[i%6],history=background[i%6],
                    personality=i%12,roomId=slot.roomId,bedId=slot.bedId,position=slot.position,hunger=45+Seeded(i,1,35),tiredness=18+i%18,hygiene=22+Seeded(i,2,45),
                    loneliness=30+Seeded(i,3,48),worry=12+Seeded(i,4,42),discomfort=15+Seeded(i,5,35),nextDecision=480+i*.7f,activity="房间休息",
                    stamina=42+Seeded(i,130,51),mood=45+Seeded(i,131,40),movieInterest=20+Seeded(i,132,76),
                    privacyNeed=20+Seeded(i,133,76),communicationInitiative=22+Seeded(i,134,75),
                    bedtime=21+Seeded(i,242,5)*.5f,wakeHour=5.5f+Seeded(i,243,4)*.5f,
                    noiseTolerance=30+Seeded(i,244,61),phoneVolume=20+Seeded(i,245,71)};
                for(int c=0;c<9;c++)a.trust[c]=45+(i+c*3)%12;
                residents.Add(a);agents.Add(a);Spawn(a,slot);
            }
            string[] staffNames={"周雨","李晨","王静","赵宁","孙悦","陈安","刘晓","张敏","吴凡"};
            var staffSlots=map.personSlots.Where(x=>x.role=="RecruitableCaregiver").ToArray();
            for(int i=0;i<9;i++)
            {
                var slot=staffSlots[i];bool night=i>=6;var a=new CareAgent{id=slot.id,name=staffNames[i],role=CareRole.Caregiver,age=25+i*3,education=i%2==0?"护理中专":"护理大专",
                    history=i%3==0?"善于沟通和陪伴":i%3==1?"熟悉日常生活照料":"擅长处理设备提醒",personality=(i*3)%12,level=slot.level,nightShift=night,
                    recruited=night||i<3,position=slot.position,roomId=slot.roomId,nextDecision=485+i*.6f,activity=night?"夜班休息":"等待任务",
                    careSkill=45+Seeded(i,135,50),communicationSkill=40+Seeded(i,136,55)};
                caregivers.Add(a);agents.Add(a);Spawn(a,slot);
                if(night){a.position=map.rooms.First(x=>x.id=="N0"+(i-5)).servicePoint;a.body.position=a.position;}
                if(!a.recruited)a.activity="可招募";
            }
            manager=new CareAgent{id="M01",name="林院长",role=CareRole.Manager,age=46,education="本科",history="关注等待时间与人员负担",personality=6,nextDecision=492,activity="巡视任务看板"};
            device=new CareAgent{id="D01",name="护理设备助手",role=CareRole.Device,history="只读取已发生的呼叫、等待与夜间移动事件",education="设备系统",nextDecision=500,activity=devicesEnabled?"监测呼叫":"设备辅助关闭"};
            agents.Add(manager);agents.Add(device);
            for(int i=0;i<residents.Count;i++)
            {
                var a=new CareAgent{id="F"+(i+1).ToString("00"),name=names[i].Substring(0,1)+"家属",role=CareRole.Family,age=38+i%20,education=education[(i+2)%6],history="关心"+names[i]+"的生活体验",
                    personality=(i+3)%12,linkedResident=i,familyStyle=(FamilyStyle)(i%4),familyExpectation=60+(i%4)*7,
                    familyAvailability=28+Seeded(i,137,65),familyAdvocacy=25+Seeded(i,138,70),
                    nextDecision=540+i*15,activity="等待联系时段"};families.Add(a);agents.Add(a);
            }
            InitializeHousing();InitializePartOne(staffSlots);InitializeLife();InitializeV2();InitializeHousingOccupancy();InitializePhysicalBedDevices();
            InitializePersonalInformation();
            InitializeFoundation();
            if(!deferInitialSnapshot)ObserveResidentNeeds();
            OpenRun();lastEvent=ScenarioNames[scenario]+"：模拟开始，所有角色自动运行";
            if(!deferInitialSnapshot)SaveSnapshot("初始人物与配置");
        }
        void Spawn(CareAgent person,HomePersonSlot slot)
        {
            var look=catalog.Find(slot.characterIndex,slot.skinIndex);person.look=look;
            var go=new GameObject(person.id+" "+person.name);go.transform.SetParent(actorRoot);go.transform.position=person.position;
            person.body=go.transform;person.renderer=go.AddComponent<SpriteRenderer>();person.artFrames=CareHomeVisuals.Frames(person.id);
            person.renderer.sprite=person.artFrames!=null?person.artFrames[0]:look.down;
            person.renderer.sortingLayerName="World";person.renderer.sortingOrder=6000;
            go.transform.localScale=person.artFrames!=null?Vector3.one:Vector3.one*(1.65f/look.down.bounds.size.y);
        }
        int Seeded(int index,int salt,int maximum)
        {unchecked{uint x=(uint)(seed+index*374761393+salt*668265263);x=(x^(x>>13))*1274126177;return (int)((x^(x>>16))%(uint)maximum);}}
        void Update()
        {
            if(!initialized)return;
            if(research!=null)
            {
                if(Input.GetKeyDown(KeyCode.Space))paused=!paused;
                if(Input.GetKeyDown(KeyCode.Tab))SetDiary(!diaryOpen,diaryExpanded);
                if(paused)return;
                // Do not accumulate a catch-up burst while the model is thinking.
                if(research.pending!=null){DispatchResearchDecision();return;}
                accumulator+=Mathf.Min(Time.unscaledDeltaTime,.2f)*CareModelConstants.MinutesPerRealSecond*speed;
                while(accumulator>=CareModelConstants.SimulationStep&&research!=null&&!research.finished)
                {AdvanceResearch(CareModelConstants.SimulationStep);accumulator-=CareModelConstants.SimulationStep;if(research.pending!=null){accumulator=0;break;}}
                return;
            }
            if(Input.GetKeyDown(KeyCode.Escape)){showInformationDossier=false;showConversationWindow=false;showCommitmentWindow=false;showFoundationWindow=false;}
            if(Input.GetKeyDown(KeyCode.Space)&&!editingApi&&!InformationDossierOpen)paused=!paused;
            if(Input.GetKeyDown(KeyCode.Tab)&&!editingApi&&!InformationDossierOpen)SetDiary(!diaryOpen,diaryExpanded);
            foreach(var agent in agents)
                if(agent.pendingDecision&&Time.realtimeSinceStartup-agent.decisionStartedReal>65)
                {InvalidateDecision(agent);agent.nextDecision=minute+2;Event(agent,"决策超时","请求未及时完成，释放等待状态并重新观察");}
            if(!InformationDossierOpen&&Input.GetMouseButtonDown(0)&&map.mapCamera.pixelRect.Contains(Input.mousePosition))
            {
                Vector2 point=map.mapCamera.ScreenToWorldPoint(Input.mousePosition);float best=2;
                for(int i=0;i<agents.Count;i++)if(agents[i].body){float d=Vector2.Distance(point,agents[i].position);if(d<best){best=d;selectedAgent=i;roleFilter=(int)agents[i].role;OpenPerson();}}
            }
            if(paused)return;
            // Keep facts within the four-hour horizon while asynchronous decisions return.
            accumulator+=Mathf.Min(Time.unscaledDeltaTime,.2f)*CareModelConstants.MinutesPerRealSecond*EffectiveSpeed;
            while(accumulator>=CareModelConstants.SimulationStep){Advance(CareModelConstants.SimulationStep);accumulator-=CareModelConstants.SimulationStep;}
        }
        public void Advance(float delta)
        {
            if(research!=null){AdvanceResearch(delta);return;}
            if(!initialized||delta<=0)return;FreezeRunInputsBeforeAdvance();minute+=delta;
            foreach(var a in residents)
            {
                bool resting=a.sleeping;
                a.hunger=Mathf.Clamp(a.hunger+delta*CareModelConstants.HungerRate,0,100);
                a.tiredness=Mathf.Clamp(a.tiredness+delta*(resting?CareModelConstants.SleepFatigueRate:a.activity=="安静休息"?CareModelConstants.RestFatigueRate:CareModelConstants.AwakeFatigueRate),0,100);
                a.hygiene=Mathf.Clamp(a.hygiene+delta*(a.Personality.name=="讲究整洁"?CareModelConstants.NeatHygieneRate:CareModelConstants.HygieneRate),0,100);
                a.loneliness=Mathf.Clamp(a.loneliness+delta*CareModelConstants.LonelinessRate*a.Personality.social*(resting?.25f:1),0,100);
                a.discomfort=Mathf.Clamp(a.discomfort+delta*CareModelConstants.DiscomfortRate,0,100);
                if(housingOperations)
                {
                    a.stamina=Mathf.Clamp(a.stamina+delta*(resting?.12f:a.activity=="安静休息"?.055f:-.018f),12,100);
                    float pressure=(a.worry+a.loneliness+a.discomfort)/3f;
                    a.mood=Mathf.Clamp(a.mood+delta*(pressure>60?-.020f:resting?.010f:.004f),0,100);
                    var roommate=residents.FirstOrDefault(x=>x!=a&&x.roomId==a.roomId&&
                        Home(a).bounds.Contains(a.position)&&Home(x).bounds.Contains(x.position));
                    if(roommate!=null&&!resting)
                    {
                        float friendship=a.friendship[residents.IndexOf(roommate)];
                        a.loneliness=Mathf.Max(0,a.loneliness-delta*(friendship>=60?.025f:.004f));
                        if(a.privacyNeed>70&&friendship<40)
                            a.discomfort=Mathf.Min(100,a.discomfort+delta*.022f);
                    }
                }
                if(a.taskId>=0)
                {
                    var task=Task(a.taskId);
                    if(task!=null&&task.state==CareTaskState.Waiting&&minute-task.created>a.Personality.patience)
                    {a.worry=Mathf.Min(100,a.worry+delta*.11f);a.satisfaction=Mathf.Max(0,a.satisfaction-delta*.018f);}
                }
            }
            foreach(var a in CareStaff())
            {
                bool busy=a.taskId>=0||ConversationReserved(a)||HandoverReserved(a)||(housingOperations&&(!string.IsNullOrEmpty(a.v2EscortSessionId)||
                    weekActivities.Any(x=>x.hostId==a.id&&x.state=="进行中")));
                a.fatigue=Mathf.Clamp(a.fatigue+delta*(busy?.085f:-.07f),0,100);
                if(StaffOnDuty(a)||busy){availableMinutes+=delta;if(busy)busyMinutes+=delta;}
                if(a.renderer)a.renderer.color=!a.recruited?new Color(.65f,.65f,.65f):StaffOnDuty(a)||busy?Color.white:new Color(.78f,.83f,.87f);
                if(a.role==CareRole.Caregiver&&a.recruited&&!StaffOnDuty(a)&&!busy&&string.IsNullOrEmpty(a.v2EscortSessionId)&&a.route.Count==0&&a.actionUntil<=0)
                {
                    // Any recruited caregiver may be reassigned to nights; map all indices to an existing room.
                    Vector2 rest=a.nightShift?map.rooms.First(x=>x.id=="N0"+(caregivers.IndexOf(a)%3+1)).servicePoint:map.staffArrival;
                    Walk(a,rest,"下班休息",120);
                }
            }
            RecoverInvalidTaskTeams();
            foreach(var a in agents)if(a.body)Move(a,delta);
            AdvanceConversations(delta);
            ApplyPendingShifts();
            AdvanceHousing();AdvanceLifecycle();AdvanceRoomEnvironment(delta);RecordShiftMinutes(delta);
            AdvanceConcurrentTalks(delta);
            foreach(var task in tasks.Where(x=>x.state==CareTaskState.Serving).ToArray())
            {
                if(!TaskTeamValid(task,true))
                {
                    RecoverTaskTeam(task);
                    continue;
                }
                var executor=task.source=="family_visit"?Executor(task):null;
                if(executor!=null&&task.source=="family_visit"&&
                    (!executor.visiting||executor.visitUntil<minute||!ActualContact(ResidentOf(task),executor)))
                {EndWorkIntervals(task);MissedResidentContact(task,ResidentOf(task),executor,null);continue;}
                AdvanceWorkService(task,delta);if(task.remaining<=0)CompleteTask(task);
            }
            ReconcileWorkIntervals();
            AdvanceCommitments(delta);
            foreach(var task in tasks.Where(x=>x.state==CareTaskState.AwaitingFeedback&&minute-x.completed>=90).ToArray())
                ResolveFeedback(task,"未回应",false);
            AdvanceV2();
            AdvanceFoundation(delta);
            foreach(var a in residents.Concat(CareStaff()))
            {
                if(!ConversationReserved(a)&&!HandoverReserved(a)&&a.taskId<0&&a.meetingId<0&&a.route.Count==0&&a.actionUntil>0&&minute>=a.actionUntil)FinishActivity(a);
            }
            AdvancePartOne();AdvanceLife();ObserveResidentNeeds();
            int period=Mathf.FloorToInt(minute/240);
            if(period!=lastPeriod)
            {
                lastPeriod=period;
                requestsThisPeriod=0;
                foreach(var a in residents.Concat(CareStaff()).Concat(new[]{manager,device}))
                    if(!a.sleeping||!IsNight)a.nextDecision=Mathf.Min(a.nextDecision,minute+agents.IndexOf(a)*.3f);
                lastEvent=Clock+"：四小时计划更新";SaveSnapshot("四小时规划边界");
            }
            if(wasNight!=IsNight)
            {
                wasNight=IsNight;foreach(var a in CareStaff())if(a.taskId<0&&!V2Reserved(a)){InvalidateDecision(a);a.nextDecision=minute;a.actionUntil=0;a.route.Clear();a.arrivalAction="";a.activity=StaffOnDuty(a)?"进入值班":"下班休息";}
                foreach(var a in residents)
                {
                    if(a.pendingDecision)InvalidateDecision(a);
                    if((a.sleeping||a.arrivalAction=="睡眠")&&!PrefersSleep(a)){a.sleeping=false;a.route.Clear();a.actionUntil=0;a.arrivalAction="";a.activity="晨间醒来";a.nextDecision=minute;}
                }
                if(IsNight)foreach(var a in families)InvalidateDecision(a);
                lastEvent=IsNight?"进入夜班：普通活动减少，值班护工接续任务":"进入日班：日班护工开始接单";
            }
            if(minute>=observedMinute+1)
            {
                observedMinute=minute;
                foreach(var a in agents.ToArray())
                {
                    if(a.pendingDecision&&minute-a.decisionStarted>240)
                    {InvalidateDecision(a);staleDecisions++;a.nextDecision=minute+2;Event(a,"决策过期","事实已跨过一轮规划，旧请求作废");}
                    if(IsCareStaff(a)&&StaffOnDuty(a)&&a.taskId<0&&tasks.Any(x=>x.state==CareTaskState.Waiting&&MayServe(a,x)))WakeCaregiver(a);
                    if(a.pendingDecision||minute<a.nextDecision)continue;
                    if(IsCareStaff(a)&&(!StaffOnDuty(a)||a.taskId>=0||V2Reserved(a)||a.route.Count>0||a.actionUntil>minute)&&!ConversationDecision(a)&&!CommitmentDecision(a)&&!ConcurrentTalkDecision(a))continue;
                    if(a.role==CareRole.Resident&&(a.route.Count>0||a.actionUntil>minute)&&!FoundationDecision(a))continue;
                    if(a.role==CareRole.Device&&!devicesEnabled){a.nextDecision=minute+60;continue;}
                    if(a.role==CareRole.Family&&IsNight){a.nextDecision=minute+120;continue;}
                    if(a.role==CareRole.Family&&a.visiting&&(a.route.Count>0||a.visitUntil<0)){a.nextDecision=minute+5;continue;}
                    string trigger=a.decisionTrigger;
                    a.decisionTrigger="状态变化或计划到期";
                    RequestDecision(a,trigger);
                }
            }
            if(minute>=nextMetric){nextMetric=minute+240;SaveSnapshot("阶段统计");}
        }
        public CareTask Task(int id)
        {if(id<0)return null;taskById.TryGetValue(id,out var task);return task;}
        void RegisterTask(CareTask task){tasks.Add(task);taskById.Add(task.id,task);}
        HomeRoom Home(CareAgent a)=>map.rooms.First(x=>x.id==a.roomId);
        Vector2 BedPoint(CareAgent a)
        {
            var room=Home(a);
            if(room.bedPoints==null||room.bedPoints.Length==0)return room.bedsidePoint;
            int index=a.bedId!=null&&a.bedId.EndsWith("B2",StringComparison.Ordinal)?1:0;
            return room.bedPoints[Mathf.Min(index,room.bedPoints.Length-1)];
        }
        HomeRoom Facility(string kind)=>map.rooms.First(x=>x.kind==kind);
        bool Walk(CareAgent a,Vector2 target,string action,float duration)
        {
            var route=new Queue<Vector2>();if(!(a.usesWheelchair?WheelchairNavigation():navigation).Find(a.position,target,route))return false;
            a.route=route;
            a.destination=target;a.arrivalAction=action;a.actionMinutes=duration;a.actionUntil=0;a.sleeping=false;a.activity="前往 · "+action;return true;
        }
        void Move(CareAgent a,float delta)
        {
            if(a.route.Count==0){CareHomeVisuals.Show(a,false);return;}
            Vector2 start=a.position;float pace=MovementPace(a);
            float distance=delta*pace,travelled=0;
            while(distance>0&&a.route.Count>0)
            {Vector2 target=a.route.Peek();float d=Vector2.Distance(a.position,target);if(d<=distance){a.position=target;a.route.Dequeue();distance-=d;travelled+=d;}else{a.position=Vector2.MoveTowards(a.position,target,distance);travelled+=distance;distance=0;}}
            a.travelledDistance+=travelled;a.movingMinutes+=travelled/pace;
            a.body.position=a.position;a.renderer.sortingOrder=6000-Mathf.RoundToInt(a.position.y*10);
            if(housingOperations&&a.role==CareRole.Resident)
                a.stamina=Mathf.Max(12,a.stamina-travelled*.09f);
            var look=a.look;var v=a.position-start;
            if(v.sqrMagnitude>.0001f)
            {
                CareHomeVisuals.SetDirection(a,v);
                if(a.artFrames!=null)CareHomeVisuals.Show(a,true);
                else a.renderer.sprite=Mathf.Abs(v.x)>Mathf.Abs(v.y)?(v.x>0?look.right:look.left):(v.y>0?look.up:look.down);
            }
            if(a.route.Count==0)CareHomeVisuals.Show(a,false);
            if(a.route.Count>0)return;
            if(IsCareStaff(a)&&a.taskId>=0)
            {
                var t=Task(a.taskId);if(t==null||t.state!=CareTaskState.Travelling)return;
                if(t.requiredStaff==2)
                {
                    CareAgent partner=Partner(t),primary=Executor(t);
                    if(partner==null||primary==null||partner.route.Count>0||primary.route.Count>0)return;
                    if(!TaskTeamValid(t,true)){RecoverTaskTeam(t);return;}
                }
                t.state=CareTaskState.Serving;t.arrived=minute;a.activity="服务中 · "+t.title;
                var other=Partner(t);if(other!=null)other.activity="协作服务中 · "+t.title;
                StartWorkService(t);
                Event(a,"到达服务位置", "开始服务 T"+t.id+"，预计 "+Mathf.CeilToInt(t.remaining)+" 分钟",t.id);
            }
            else {a.activity=a.arrivalAction;a.actionUntil=a.meetingId>=0?0:minute+a.actionMinutes;a.sleeping=a.arrivalAction=="睡眠";}
        }
        void FinishActivity(CareAgent a)
        {
            string activity=a.activity;a.actionUntil=0;a.arrivalAction="";a.sleeping=false;
            if(a.role==CareRole.Resident)
            {
                if(activity=="自主用餐")a.hunger=Mathf.Max(0,a.hunger-65);
                if(activity=="自主清洁")a.hygiene=Mathf.Max(0,a.hygiene-55);
                if(activity=="娱乐活动")a.loneliness=Mathf.Max(0,a.loneliness-45);
                if(activity=="安静休息")a.discomfort=Mathf.Max(0,a.discomfort-30);
                if(activity=="自主用餐")CloseNeedIfRelieved(a,"Meal","本人自主用餐");
                if(activity=="自主清洁")CloseNeedIfRelieved(a,"Hygiene","本人自主清洁");
                if(activity=="娱乐活动")CloseNeedIfRelieved(a,"Social","本人参加娱乐活动");
                if(activity=="安静休息")CloseNeedIfRelieved(a,"Comfort","本人休息");
                CompleteLifeActivity(a,activity);CompleteV2Activity(a,activity);
                Event(a,"活动结束",activity+"已完成，状态已更新");
            }
            else if(IsCareStaff(a)&&(activity=="护工休息"||activity=="护士站待命"))a.fatigue=Mathf.Max(0,a.fatigue-15);
            a.activity="观察下一步";a.nextDecision=minute+3;
        }
        public CareTask CreateTask(CareAgent resident,string kind)
        {
            if(resident==null||LifecycleReserved(resident))return null;
            int index=residents.IndexOf(resident);
            if(index<0||resident.taskId>=0||tasks.Any(x=>x.resident==index&&x.state==CareTaskState.AwaitingFeedback))return null;
            string title;int difficulty;float duration;
            switch(kind)
            {
                case "Meal":title="送餐协助";difficulty=1;duration=CareModelConstants.MealMinutes;break;
                case "Hygiene":title="清洁协助";difficulty=2;duration=CareModelConstants.HygieneMinutes;break;
                case "Social":title="陪伴交流";difficulty=1;duration=CareModelConstants.SocialMinutes;break;
                case "Reassure":title="解释与安抚";difficulty=resident.worry>80?3:2;duration=CareModelConstants.ReassureMinutes;break;
                case "Comfort":title="房间整理";difficulty=2;duration=CareModelConstants.ComfortMinutes;break;
                case "Check":title="设备提醒核实";difficulty=2;duration=CareModelConstants.CheckMinutes;break;
                default:return null;
            }
            LeaveMeeting(resident,"需要照护，先结束伙伴会面");
            InvalidateDecision(resident);
            InterruptActorConversations(resident,"出现明确的公开服务请求，原交流保留待续");
            resident.route.Clear();resident.actionUntil=0;resident.arrivalAction="";resident.sleeping=false;resident.activity="等待 · "+title;
            duration*=calibratedServiceScale;
            var task=new CareTask{id=++taskSequence,resident=index,residentId=resident.id,kind=kind,title=title,difficulty=difficulty,duration=duration,remaining=duration,created=minute,firstCreated=minute,target=resident.position,state=CareTaskState.Waiting,
                requiredStaff=(kind=="Hygiene"&&resident.hygieneSupport==CareSupport.AssistTwo||kind=="Meal"&&resident.mealSupport==CareSupport.AssistTwo)?2:1};
            resident.taskId=task.id;RegisterTask(task);ReportNeed(resident,task);resident.nextDecision=minute+resident.Personality.patience;
            WakeAvailableStaff(task);
            if(devicesEnabled)
            {
                var button=careDevices.FirstOrDefault(x=>x.kind=="call_button"&&x.resident==index);
                if(button!=null&&button.state=="online"&&Seeded(task.id,77,100)<99)
                {var signal=RegisterSignal(button,"resident_call",task.id);if(signal!=null)task.signalId=signal.id;}
                else Event(resident,"呼叫未送达","设备通道未知或暂不可用；服务需求仍在人工任务队列",task.id);
            }
            Event(resident,"提出需求",title+" · 难度"+difficulty+" · T"+task.id,task.id);return task;
        }
        public bool Claim(CareAgent carer,CareTask task)
        {
            if(carer==null||task==null||Task(task.id)!=task||task.state!=CareTaskState.Waiting||!MayServe(carer,task))return false;
            CareAgent partner=null;
            if(task.requiredStaff==2)
            {
                partner=CareStaff().FirstOrDefault(x=>x!=carer&&MayServe(x,task,true));
                if(partner==null)return false;
                if(!Walk(partner,task.target,"协作 · "+task.title,0))return false;
            }
            if(!Walk(carer,task.target,task.title,0))
            {if(partner!=null){partner.route.Clear();partner.arrivalAction="";partner.activity="等待下一项";}return false;}
            task.state=CareTaskState.Travelling;task.caregiver=caregivers.IndexOf(carer);task.executorId=carer.id;task.partnerId=partner==null?"":partner.id;task.claimed=minute;
            float efficiency=.75f+Mathf.Min(carer.level,partner==null?carer.level:partner.level)*.18f;
            if(!CommitmentModelEnabled||!task.resumeServicePhase)task.remaining=task.duration/efficiency*(1+Mathf.Max(carer.fatigue,partner==null?0:partner.fatigue)/180);
            StartWorkTravel(task,carer,partner);
            carer.taskId=task.id;InvalidateDecision(carer);carer.nextDecision=minute+240;
            if(partner!=null){partner.taskId=task.id;InvalidateDecision(partner);partner.nextDecision=minute+240;Event(partner,"协作预约","与"+carer.name+"共同处理T"+task.id,task.id);}
            return true;
        }
        void CompleteTask(CareTask task)
        {
            if(task.state!=CareTaskState.Serving)return;
            if(!TaskTeamValid(task,true)){RecoverTaskTeam(task);return;}
            EndWorkIntervals(task);task.workflowPhase=housingOperations?"完成":task.workflowPhase;
            var r=ResidentOf(task);CareAgent c=Executor(task),partner=Partner(task);if(c==null)return;
            bool residentService=task.kind=="Meal"||task.kind=="Hygiene"||task.kind=="Social"||
                task.kind=="Reassure"||task.kind=="Comfort"||task.kind=="Check"||
                task.kind=="ClarifyNeed"||task.kind=="AssessSupport"||task.kind=="DeviceSupport"||task.kind=="Orientation";
            if(residentService&&!ActualContact(r,c))
            {MissedResidentContact(task,r,c,partner);return;}
            task.state=CareTaskState.Completed;task.completed=minute;
            if(task.signalId>=0)
            {
                var signal=signals.FirstOrDefault(x=>x.id==task.signalId);
                if(signal!=null&&signal.state!="verified")
                {signal.state="verified";signal.verified=minute;signal.verifiedBy=c.id;signal.outcome=task.kind=="VerifySignal"?SignalFinding(signal,c):"呼叫来源已到场";signalsVerified++;}
            }
            if(task.kind=="Round")
            {
                roundsCompleted++;r.lastRound=minute;r.nextRound=Mathf.Max(r.nextRound,minute+RoundInterval(r,IsNight));
                c.taskId=-1;c.activity="巡视完成";c.nextDecision=minute+2;
                bool met=ActualContact(r,c);
                Event(c,"定时巡视",met?"实际接触"+r.name+"并完成巡视":"到达房间但未见"+r.name+"；只记到访，不推断其需要",task.id);
                if(partner!=null){partner.taskId=-1;partner.activity="等待下一项";partner.nextDecision=minute+2;}
                if(met){RecordNeedContact(r,c);ObserveRound(r,c,task);}
                return;
            }
            if(task.kind=="VerifySignal")
            {
                var s=signals.FirstOrDefault(x=>x.id==task.signalId);
                c.taskId=-1;c.activity="信号核实完成";c.nextDecision=minute+2;
                string finding=s!=null?s.outcome:task.source=="device_observation"?
                    (Home(r).bounds.Contains(r.position)?"到场时老人已在房间":"到场时老人仍不在房间，继续人工询问"):"线索已失效";
                Event(c,"设备核实","已到达"+r.name+"房间；"+finding,task.id);
                return;
            }
            if(task.kind=="ClarifyNeed")
            {
                c.taskId=-1;c.activity="沟通澄清完成";c.nextDecision=minute+2;
                RecordNeedContact(r,c);
                CompleteClarification(r,c,task);return;
            }
            if(task.kind=="AssessSupport")
            {
                c.taskId=-1;c.activity="照护计划复核完成";c.nextDecision=minute+2;
                RecordNeedContact(r,c);
                ProposeSupportAdvice(r,c,task);return;
            }
            RecordNeedContact(r,c);
            if(CompleteFoundationSupport(task,r,c))return;
            float wait=task.arrived-task.created;
            float oldTrust=task.caregiver>=0?r.trust[task.caregiver]:50;
            task.score=Mathf.Clamp(80+(c.level-task.difficulty)*5-(Mathf.Max(0,wait-r.Personality.patience)*.22f)-(r.Personality.expectation-65)*.45f+(oldTrust-50)*.12f,10,100);
            if(housingOperations)task.score=Mathf.Clamp(task.score+(c.careSkill-55)*.12f+
                ((task.kind=="Social"||task.kind=="Reassure")?(c.communicationSkill-55)*.15f:0),10,100);
            float effect=task.score<60?.45f:1f;
            if(task.kind=="Meal")r.hunger=Mathf.Max(0,r.hunger-70*effect);
            if(task.kind=="Hygiene")r.hygiene=Mathf.Max(0,r.hygiene-65*effect);
            if(task.kind=="Social")r.loneliness=Mathf.Max(0,r.loneliness-60*effect);
            if(task.kind=="Reassure"||task.kind=="Check")r.worry=Mathf.Max(0,r.worry-50*effect);
            if(task.kind=="Comfort")r.discomfort=Mathf.Max(0,r.discomfort-60*effect);
            RecordNeedService(r,task);
            if(housingOperations)r.mood=Mathf.Clamp(r.mood+Mathf.Lerp(1,5,task.score/100f),0,100);
            task.attempts++;task.state=CareTaskState.AwaitingFeedback;
            task.outcome=effect<1?"服务已到场但效果有限":"服务已到场，等待老人确认";
            r.taskId=c.taskId=-1;r.activity="服务后反馈";c.activity="等待下一项";r.nextDecision=minute+2;c.nextDecision=minute+2;
            if(partner!=null){partner.taskId=-1;partner.activity="等待下一项";partner.nextDecision=minute+2;InvalidateDecision(partner);}
            InvalidateDecision(r);InvalidateDecision(c);c.arrivalAction="";c.actionUntil=0;
            string summary=c.name+"已提供"+task.title+"，等待"+Mathf.RoundToInt(wait)+"分钟，初步体验"+Mathf.RoundToInt(task.score)+"分；待老人确认";
            Event(r,"服务后待确认",summary,task.id);Event(c,"服务已实施",r.name+"："+summary,task.id);
            if(task.caregiver>=0)CompleteLifeService(r,c,task);
        }
        void CancelTask(CareAgent r)
        {
            var task=Task(r.taskId);if(task==null||task.state!=CareTaskState.Waiting)return;
            task.state=CareTaskState.Cancelled;task.completed=minute;r.taskId=-1;InvalidateDecision(r);r.nextDecision=minute+15;r.activity="已取消等待";
        }
        public void Recruit(int index)
        {
            if(index<0||index>=caregivers.Count)return;
            var a=caregivers[index];if(a.recruited)return;InvalidateDecision(a);a.recruited=true;a.nextDecision=minute+1;a.activity="已招募，等待值班";
            Event(manager,"玩家招募",a.name+" Lv."+a.level+"加入，情境参数发生人工变更");SaveSnapshot("人工招募");
            Intervention("招募",a.name+" Lv."+a.level+"加入；新的人员配置从此刻起计入干预运行");
        }
        public bool AllPositionsWalkable()=>agents.Where(x=>x.body).All(x=>navigation.Walkable(x.position));
        void SaveOnExit(string note)
        {
            if(exitSaved)return;
            exitSaved=true;
            if(research!=null)CloseResearch();else if(initialized)SaveSnapshot(note);
        }
        void OnDestroy()
        {
            if(ai)ai.PendingCancelled-=InvalidateAllDecisions;
            SaveOnExit("运行结束");
            foreach(var texture in new[]{uiPixel,buttonIdle,buttonHover,buttonActive,fieldPaper})if(texture)Destroy(texture);
        }
        void OnApplicationQuit(){SaveOnExit("退出前保存");}
    }
}
