using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    // The first parameter pass lives beside the original floor and character assets.
    public sealed partial class CareHomeSimulation
    {
        public readonly List<CareAgent> nurses=new List<CareAgent>();
        public CareHomeTuning tuning=new CareHomeTuning();
        public bool loadedPartOneParameters;
        public CareAgent careLead;
        public readonly List<CareDevice> careDevices=new List<CareDevice>();
        public readonly List<CareSignal> signals=new List<CareSignal>();
        readonly List<CareDeviceVisual> deviceViews=new List<CareDeviceVisual>();
        readonly Dictionary<string,CareDevice> visualDeviceLookup=new Dictionary<string,CareDevice>(StringComparer.Ordinal);
        readonly HashSet<string> openSignalDevices=new HashSet<string>(StringComparer.Ordinal);
        public int roundsCompleted,visitsCompleted,signalsVerified;
        int signalSequence,requestsThisPeriod;
        float lastPartOneMinute,nextAssessment,nextHandover;

        float RoundInterval(CareAgent r,bool night)
        {
            if(r.careTier==CareTier.C)return (night?tuning.roundNightC:tuning.roundDayC)*roundScale;
            if(r.careTier==CareTier.B)return (night?tuning.roundNightB:tuning.roundDayB)*roundScale;
            return (night?tuning.roundNightA:tuning.roundDayA)*roundScale;
        }
        bool StaffOnDuty(CareAgent a)
        {
            if(a==null||!a.recruited)return false;
            return ScheduledNow(a);
        }
        bool IsCareStaff(CareAgent a)=>a!=null&&(a.role==CareRole.Caregiver||a.role==CareRole.Nurse||a.role==CareRole.CareLead);
        IEnumerable<CareAgent> CareStaff()=>caregivers.Concat(nurses).Concat(careLead==null?Enumerable.Empty<CareAgent>():new[]{careLead});
        bool MayServe(CareAgent a,CareTask t,bool partner=false)
        {
            if(t==null||LifecycleReserved(ResidentOf(t))||ConversationReserved(ResidentOf(t)))return false;
            if(!IsCareStaff(a)||!StaffOnDuty(a)||a.taskId>=0||V2Reserved(a)||a.route.Count>0||a.actionUntil>minute||a.level<t.difficulty)return false;
            if(t.kind=="AssessSupport")return a.role==CareRole.Nurse||a.role==CareRole.CareLead&&a.clinicalQualified;
            if(t.kind=="ClarifyNeed")return CommunicationModelEnabled?a.communicationSkill>=40:a.clinicalQualified&&(a.role==CareRole.Nurse||a.role==CareRole.CareLead);
            if(t.kind=="Coordinate")return a.role==CareRole.CareLead||a.role==CareRole.Nurse&&a.nightShift;
            if(a.role==CareRole.CareLead&&!a.clinicalQualified&&t.kind=="Check")return false;
            if(a.fatigue>=tuning.staffFatigueStop&&t.kind!="VerifySignal"&&t.kind!="Check")return false;
            if(!partner&&t.requiredStaff==2&&!CareStaff().Any(x=>x!=a&&MayServe(x,t,true)))return false;
            return partner||CanServePreference(t,a);
        }
        void ProposeSupportAdvice(CareAgent resident,CareAgent nurse,CareTask assessment)
        {
            CareSupport suggested=resident.hygieneSupport;
            if(resident.abilities.selfCare<55&&resident.abilities.mobility<55)suggested=CareSupport.AssistTwo;
            else if(resident.abilities.selfCare<65&&suggested<CareSupport.AssistOne)suggested=CareSupport.AssistOne;
            if(suggested<=resident.hygieneSupport)
            {Event(nurse,"支持评估","已到场复核"+resident.name+"；现有清洁支持安排暂不需调整",assessment.id);return;}
            resident.hygieneAdvice=suggested;resident.hygieneAdvicePending=true;
            resident.hygieneAdviceAt=minute;resident.hygieneAdviceBy=nurse.id;
            InvalidateDecision(careLead);
            careLead.nextDecision=Mathf.Min(careLead.nextDecision,minute+1);
            careLead.decisionTrigger="护士支持建议";
            Event(nurse,"支持建议","实际接触"+resident.name+"后，建议清洁支持调整为"+suggested+"；须由护理主管审核，当前计划尚未改变",assessment.id);
        }
        CareAgent Executor(CareTask t)=>t==null?null:!string.IsNullOrEmpty(t.executorId)?
            agents.FirstOrDefault(x=>x.id==t.executorId):(t.caregiver>=0&&t.caregiver<caregivers.Count?caregivers[t.caregiver]:null);
        CareAgent Partner(CareTask t)=>t==null?null:agents.FirstOrDefault(x=>x.id==t.partnerId);

        void InitializePartOne(HomePersonSlot[] staffSlots)
        {
            var parameterAsset=Resources.Load<TextAsset>("CareHomePartOneParameters");
            loadedPartOneParameters=parameterAsset!=null;
            provenanceTuningSource=loadedPartOneParameters?"资源参数（原型假设）":"脚本默认值（原型假设）";
            tuning=loadedPartOneParameters?JsonUtility.FromJson<CareHomeTuning>(parameterAsset.text):new CareHomeTuning();
            if(tuning==null||tuning.tierA<1||tuning.tierB<1||tuning.tierA+tuning.tierB>=24||tuning.roundDayC<=0||tuning.modelRequestsPer4h<1)
                throw new InvalidOperationException("Care-home parameter asset is invalid.");
            nurses.Clear();careLead=null;careDevices.Clear();signals.Clear();signalSequence=roundsCompleted=visitsCompleted=signalsVerified=requestsThisPeriod=0;
            lastPartOneMinute=minute;nextAssessment=minute+180;nextHandover=1190;
            int[] levels={2,3,4,1,3,5,2,3,4};
            for(int i=0;i<caregivers.Count;i++)caregivers[i].level=levels[i];
            for(int i=0;i<residents.Count;i++)
            {
                var r=residents[i];int mixed=(i*5)%24;
                r.careTier=mixed<tuning.tierA?CareTier.A:mixed<tuning.tierA+tuning.tierB?CareTier.B:CareTier.C;
                r.abilities=new CareAbilities{
                    selfCare=52+Seeded(i,40,44),mobility=45+Seeded(i,41,50),understanding=60+Seeded(i,42,38),
                    memory=48+Seeded(i,43,50),hearing=45+Seeded(i,44,54),vision=42+Seeded(i,45,55),speechClarity=53+Seeded(i,46,45)};
                // These are preset care-plan decisions; they do not change at an ability cutoff.
                r.mealSupport=r.careTier==CareTier.C?CareSupport.AssistOne:r.careTier==CareTier.B?CareSupport.Prompt:CareSupport.Independent;
                r.hygieneSupport=r.careTier==CareTier.C?CareSupport.AssistTwo:r.careTier==CareTier.B?CareSupport.AssistOne:CareSupport.Independent;
                r.mobilitySupport=r.careTier==CareTier.C?CareSupport.AssistTwo:r.careTier==CareTier.B?CareSupport.Prompt:CareSupport.Independent;
                r.nextRound=minute+RoundInterval(r,false)+(i%8)*2;
                for(int c=0;c<r.trust.Length;c++)r.trust[c]=c==i%caregivers.Count?65:45+Seeded(i*11+c,47,11);
            }
            AssignV2Beds();
            string[] names={"沈宁","何洁"};
            for(int i=0;i<2;i++)
            {
                var slot=staffSlots[i+3];var n=new CareAgent{id="N"+(i+1).ToString("00"),name=names[i],role=CareRole.Nurse,age=31+i*6,
                    education="护理本科",history=i==0?"负责日间评估、核实与照护支持":"负责夜间评估，并代理交接协调",personality=i+1,
                    level=3+i,nightShift=i==1,recruited=true,clinicalQualified=true,roomId=slot.roomId,position=slot.position,
                    nextDecision=minute+4+i,activity=i==0?"日班巡视":"夜班待命"};
                nurses.Add(n);agents.Add(n);Spawn(n,new HomePersonSlot{id=n.id,role="Nurse",roomId=n.roomId,position=n.position,characterIndex=slot.characterIndex,skinIndex=slot.skinIndex});
            }
            var leadSlot=staffSlots[5];careLead=new CareAgent{id="L01",name="许岚",role=CareRole.CareLead,age=42,education="护理本科",
                history="负责排班协调、交接审核与照护计划复核",personality=6,level=4,recruited=true,clinicalQualified=true,
                position=leadSlot.position,roomId=leadSlot.roomId,nextDecision=minute+6,activity="核对交接"};
            agents.Add(careLead);Spawn(careLead,new HomePersonSlot{id=careLead.id,role="CareLead",roomId=careLead.roomId,position=careLead.position,characterIndex=leadSlot.characterIndex,skinIndex=leadSlot.skinIndex});
            for(int i=0;i<families.Count;i++)
            {
                var f=families[i];f.satisfaction=-1;
                int delay=f.familyStyle==FamilyStyle.Caller?3:f.familyStyle==FamilyStyle.Reserved?6:0;
                f.nextVisit=840+((i%7)+delay)*1440+(i%2)*20;f.nextVisitPrompt=f.nextVisit;f.nextDecision=minute+30+i*3;
            }
            for(int i=0;i<residents.Count;i++)
            {
                var r=residents[i];careDevices.Add(new CareDevice{id="B"+r.id,kind="call_button",roomId=r.roomId,resident=i,nextSample=minute});
                careDevices.Add(new CareDevice{id="E"+r.id,kind="environment",roomId=r.roomId,resident=i,
                    state=scenario==0?"inactive":"online",nextSample=minute+5});
                if(i<10)careDevices.Add(new CareDevice{id="S"+r.id,kind="bed_door",roomId=r.roomId,resident=i,
                    state=scenario==0?"inactive":"online",nextSample=minute+.5f});
            }
            deviceViews.Clear();deviceViews.AddRange(FindObjectsOfType<CareDeviceVisual>());RefreshDeviceVisuals();
        }

        void RefreshDeviceVisuals()
        {
            visualDeviceLookup.Clear();
            foreach(var entity in careDevices)visualDeviceLookup[entity.id]=entity;
            openSignalDevices.Clear();
            foreach(var signal in signals)if(signal.state!="verified")openSignalDevices.Add(signal.deviceId);
            foreach(var view in deviceViews)
            {
                if(!view)continue;
                visualDeviceLookup.TryGetValue(view.deviceId,out var entity);
                view.Show(entity,devicesEnabled,openSignalDevices.Contains(view.deviceId));
            }
        }

        void AdvancePartOne()
        {
            if(minute-lastPartOneMinute<.5f)return;
            lastPartOneMinute=minute;
            if(minute>=nextAssessment&&residents.Count>0)
            {
                var r=residents[(Mathf.FloorToInt(minute/240)*7)%residents.Count];
                if(!tasks.Any(t=>t.resident==residents.IndexOf(r)&&t.kind=="AssessSupport"&&t.state<=CareTaskState.Serving))
                    AddScheduledTask(r,"AssessSupport","护士复核照护支持",2,8);
                nextAssessment=minute+240;
            }
            if(minute>=nextHandover)
            {
                if(scenario==2)
                {
                    var lead=minute%1440<1200?careLead:nurses[1];
                    lead.nextDecision=Mathf.Min(lead.nextDecision,minute+1);
                    lead.decisionTrigger="交接窗口";
                    Event(lead,"结构化交接","待接任务"+tasks.Count(x=>x.state==CareTaskState.Waiting)+"项、未核实线索"+signals.Count(x=>x.state!="verified")+"项；需选择交接行动");
                }
                else Event(manager,"基础交接","班次交接时复核待办，未增加结构化提醒");
                nextHandover=minute%1440<1200?Mathf.Floor(minute/1440)*1440+1310:Mathf.Floor(minute/1440)*1440+2630;
            }
            foreach(var r in residents)
            {
                if(minute<r.nextRound)continue;
                if(!tasks.Any(t=>t.resident==residents.IndexOf(r)&&t.kind=="Round"&&t.state<=CareTaskState.Serving))
                    AddScheduledTask(r,"Round","定时巡视",1,2);
                r.nextRound=minute+RoundInterval(r,IsNight);
            }
            foreach(var f in families)
            {
                if(!IsNight&&!f.visiting&&minute>=f.nextVisit&&minute>=f.nextVisitPrompt&&families.Count(x=>x.visiting)<2)
                {f.nextVisitPrompt=minute+240;f.nextDecision=Mathf.Min(f.nextDecision,minute+1);f.decisionTrigger="探访预约";}
                if(f.visiting&&f.route.Count==0&&f.visitUntil<0)
                {
                    f.visitUntil=minute+tuning.familyVisitMinutes;f.activity="探访中 · "+LinkedResident(f).name;
                    f.nextDecision=minute+2;f.decisionTrigger="实际到院探访";
                    Event(f,"到院探访","已实际到达老人房间，预计停留"+tuning.familyVisitMinutes+"分钟");
                }
                if(f.visiting&&f.visitUntil>0&&minute>=f.visitUntil&&f.taskId<0)FinishVisit(f);
            }
            foreach(var d in careDevices)
            {
                if(d.resident<0||ResidentOf(d)==null||!residents.Contains(ResidentOf(d)))continue;
                if(!devicesEnabled)continue;
                if(d.state=="inactive")continue;
                int day=Mathf.FloorToInt(minute/1440);
                if(d.lastOfflineDay!=day)
                {
                    d.lastOfflineDay=day;
                    int salt=d.kind=="call_button"?70:d.kind=="bed_door"?71:72;
                    if(Seeded(d.resident+day*97,salt,1000)<20)
                    {d.state="offline";d.offlineReported=false;d.offlineUntil=minute+30+Seeded(d.resident+day*97,73,61);
                        InvalidateDecision(device);
                        device.nextDecision=Mathf.Min(device.nextDecision,minute+1);device.decisionTrigger="设备离线";
                        Event(device,"设备离线",d.id+" 离线；观测结果未知，不记为无事发生");}
                }
                if(d.state=="offline")
                {
                    if(minute<d.offlineUntil)continue;
                    d.state="online";d.absenceSince=d.deviationSince=-1;
                    Event(device,"设备恢复",d.id+" 恢复在线，离线期间情况保持未知");
                }
                if(d.kind=="call_button"||minute<d.nextSample)continue;
                d.nextSample=minute+(d.kind=="bed_door"?.5f:5);
                if(d.lastFalseDay!=day&&minute%1440>=600)
                {
                    d.lastFalseDay=day;
                    int rate=d.kind=="bed_door"?80:20;
                    if(Seeded(d.resident+day*89,d.kind=="bed_door"?74:75,1000)<rate)
                        RegisterSignal(d,"unconfirmed_sensor_event",-1);
                }
                if(d.kind=="environment")
                {
                    if(scenario==0)continue;
                    bool syntheticDeviation=(d.resident==3||d.resident==14)&&minute%1440>=720&&minute%1440<780;
                    float noise=(Seeded(d.resident+Mathf.FloorToInt(minute/5),76,601)-300)/1000f;
                    float temperature=24+(syntheticDeviation?2.5f:0)+noise;
                    if(Mathf.Abs(temperature-24)>=tuning.environmentDeviationC)
                    {
                        if(d.deviationSince<0)d.deviationSince=minute;
                        if(!d.episodeReported&&minute-d.deviationSince>=tuning.environmentSustainMinutes)
                        {d.episodeReported=true;RegisterSignal(d,"temperature_deviation",-1);}
                    }
                    else{d.deviationSince=-1;d.episodeReported=false;}
                    continue;
                }
                if(scenario==0)continue;
                var r=ResidentOf(d);bool outside=!Home(r).bounds.Contains(r.position)&&IsNight;
                if(outside)
                {
                    if(d.absenceSince<0)d.absenceSince=minute;
                    if(!d.episodeReported&&minute-d.absenceSince>=2&&Seeded(d.resident+(int)(minute/1440)*31,61,100)<90)
                    {d.episodeReported=true;RegisterSignal(d,"night_exit",-1);}
                }
                else {d.absenceSince=-1;d.episodeReported=false;}
            }
            foreach(var s in signals.Where(x=>x.state=="observed"||x.state=="acknowledged").ToArray())
            {
                if(minute<s.nextReminder)continue;
                s.reminders++;s.nextReminder=minute+10;
                if(s.reminders>=2)
                {
                    s.state="escalated";careLead.nextDecision=Mathf.Min(careLead.nextDecision,minute+1);manager.nextDecision=Mathf.Min(manager.nextDecision,minute+1);
                    careLead.decisionTrigger=manager.decisionTrigger="设备升级";
                    var linked=Task(s.taskId);
                    if(linked==null||linked.state==CareTaskState.Cancelled||linked.state==CareTaskState.Completed)
                    {var t=AddScheduledTask(ResidentOf(s),"VerifySignal","升级线索人工核实",1,5);t.signalId=s.id;s.taskId=t.id;}
                }
                Event(device,s.reminders>=2?"设备升级":"设备催办","S"+s.id+" 尚未核实；已提醒"+s.reminders+"次，确认提醒不等于完成服务",s.taskId);
            }
            RefreshDeviceVisuals();
        }

        CareTask AddScheduledTask(CareAgent resident,string kind,string title,int difficulty,float duration)
        {
            var t=new CareTask{id=++taskSequence,resident=residents.IndexOf(resident),residentId=resident.id,kind=kind,title=title,difficulty=difficulty,duration=duration,remaining=duration,
                created=minute,firstCreated=minute,target=Home(resident).servicePoint,state=CareTaskState.Waiting,source="schedule"};
            RegisterTask(t);WakeAvailableStaff(t);Event(resident,"计划任务","T"+t.id+" "+title+"到期，等待有权限的在岗人员",t.id);return t;
        }
        void WakeAvailableStaff(CareTask t)
        {
            foreach(var s in CareStaff())if(StaffOnDuty(s)&&s.taskId<0&&!V2Reserved(s)&&s.level>=t.difficulty)
            {InvalidateDecision(s);s.actionUntil=0;s.route.Clear();s.arrivalAction="";s.nextDecision=Mathf.Min(s.nextDecision,minute+1);s.decisionTrigger="新任务";}
        }
        CareSignal RegisterSignal(CareDevice d,string kind,int taskId)
        {
            if(d.state!="online"||minute-d.lastEvent<3)return null;
            d.lastEvent=minute;d.lastSignal=kind;
            var s=new CareSignal{id=++signalSequence,resident=d.resident,residentId=ResidentOf(d)?.id,deviceId=d.id,kind=kind,taskId=taskId,detected=minute,nextReminder=minute+5};
            signals.Add(s);InvalidateDecision(device);device.nextDecision=Mathf.Min(device.nextDecision,minute+1);device.decisionTrigger="设备线索";
            Event(device,"设备线索","S"+s.id+" "+kind+"，仅为观测，待人工核实",taskId);return s;
        }
        List<CareOption> StaffOptions(CareAgent a)
        {
            var options=new List<CareOption>();if(!StaffOnDuty(a)||a.taskId>=0||V2Reserved(a)||a.route.Count>0||a.actionUntil>minute)return options;
            foreach(var t in tasks.Where(x=>x.state==CareTaskState.Waiting&&MayServe(a,x)).OrderByDescending(x=>TaskPriority(x,a)).Take(5))
                options.Add(new CareOption("TASK_"+t.id,"T"+t.id+" "+ResidentOf(t).name+" / "+t.title+" / 难度"+t.difficulty+" / 已等"+Mathf.RoundToInt(minute-t.created)+"分钟",TaskPriority(t,a),t.id));
            if(a.role==CareRole.CareLead)
                foreach(var resident in residents.Where(x=>x.hygieneAdvicePending).Take(2))
                    options.Add(new CareOption("REVIEW_PLAN_"+residents.IndexOf(resident),"审核"+resident.name+"的清洁支持建议；审核前不改变授权",86));
            if(a.role==CareRole.CareLead||a.role==CareRole.Nurse&&a.nightShift)
                foreach(var task in tasks.Where(x=>x.state==CareTaskState.Waiting&&x.managerReviewRequested&&!x.staffCoordinationCompleted).OrderBy(x=>x.created).Take(2))
                    options.Add(new CareOption("COORDINATE_STAFF_"+task.id,"协调"+ResidentOf(task).name+"的T"+task.id+" / "+task.title+"，需要"+task.requiredStaff+"人；仍须人员实际接单到场",90,task.id));
            if(scenario==2&&(a.role==CareRole.CareLead||a.role==CareRole.Nurse&&a.nightShift))
            {
                bool window=minute%1440>=1180&&minute%1440<=1200||minute%1440>=1300&&minute%1440<=1320;
                options.Add(new CareOption("HANDOVER","按任务、信号与接班人员逐项审核交接，发出协调提醒",window?90:tasks.Count(x=>x.state==CareTaskState.Waiting)>2?55:9));
            }
            options.Add(new CareOption("STAFF_REST","短暂休息恢复体力",a.fatigue>70?a.fatigue:3));
            if(options.Count==1)options.Add(new CareOption("STATION","到护士站待命",20));
            return options;
        }
        bool TryPartOneChoice(CareAgent a,string id)
        {
            if(id.StartsWith("REVIEW_PLAN_")&&a==careLead&&StaffOnDuty(a))
            {
                int index;if(!int.TryParse(id.Substring(12),out index)||index<0||index>=residents.Count)return false;
                var resident=residents[index];if(!resident.hygieneAdvicePending)return false;
                var previous=resident.hygieneSupport;
                resident.hygieneSupport=resident.hygieneAdvice;resident.hygieneAdvicePending=false;
                a.activity="审核照护支持";a.actionUntil=minute+6;a.nextDecision=minute+6;
                Event(a,"支持计划审核",resident.name+"清洁支持从"+previous+"调整为"+resident.hygieneSupport+"；依据"+resident.hygieneAdviceBy+"的到场建议");
                resident.Remember(Clock+" 护理主管审核了清洁支持安排");return true;
            }
            if(id.StartsWith("COORDINATE_STAFF_")&&(a==careLead||a.role==CareRole.Nurse&&a.nightShift)&&StaffOnDuty(a))
            {
                int taskId;if(!int.TryParse(id.Substring(17),out taskId))return false;
                var task=Task(taskId);if(task==null||task.state!=CareTaskState.Waiting||!task.managerReviewRequested||task.staffCoordinationCompleted)return false;
                task.staffCoordinationCompleted=true;task.alerted=true;
                a.activity="协调岗位与协作人员";a.actionUntil=minute+6;a.nextDecision=minute+6;
                WakeAvailableStaff(task);
                Event(a,"人员协调","T"+task.id+"已复核岗位与协作要求，提醒合格在岗人员；服务仍待接单",task.id);return true;
            }
            if(id=="HANDOVER"&&(a.role==CareRole.CareLead||a.role==CareRole.Nurse&&a.nightShift))
            {var owned=CommitmentModelEnabled?commitments.FirstOrDefault(p=>CommitmentOpen(p)&&p.responsibleId==a.id&&!handovers.Any(h=>h.commitmentId==p.id&&HandoverOpen(h))):null;
                if(owned!=null)return OfferHandover(owned.id,a.id)!=null;
                a.activity="交接审核";a.actionUntil=minute+6;a.nextDecision=minute+60;handoverReviews++;
                foreach(var t in tasks.Where(x=>x.state==CareTaskState.Waiting).Take(5))WakeAvailableStaff(t);
                Event(a,"交接审核","复核待办"+tasks.Count(x=>x.state==CareTaskState.Waiting)+"项并提醒在岗人员");return true;}
            if(id=="VISIT"&&a.role==CareRole.Family)
            {
                if(a.visiting||minute<a.nextVisit||families.Count(x=>x.visiting)>=2||LifecycleReserved(LinkedResident(a)))return false;
                var priorPosition=a.position;
                var r=LinkedResident(a);a.position=map.staffArrival;
                if(!a.body){var slot=map.personSlots.First(x=>x.role=="RecruitableCaregiver");Spawn(a,new HomePersonSlot{id=a.id,role="Family",roomId=r.roomId,position=a.position,characterIndex=slot.characterIndex,skinIndex=slot.skinIndex});}
                else {a.body.gameObject.SetActive(true);a.body.position=a.position;}
                a.visiting=true;a.visitUntil=-1;a.v2VisitTogether=0;
                Vector2 meetingPoint=r.route.Count==0&&map.rooms.Any(x=>x.kind=="Visiting"&&x.bounds.Contains(r.position))?r.position:Home(r).servicePoint;
                if(!Walk(a,meetingPoint,"探访中",45))
                {a.visiting=false;a.position=priorPosition;a.body.gameObject.SetActive(false);return false;}
                a.nextVisit=minute+10080;a.nextVisitPrompt=a.nextVisit;
                Event(a,"家属入院","开始前往"+r.name+"的房间；到达后才计为探访");return true;
            }
            if(id=="DEFER_VISIT"&&a.role==CareRole.Family)
            {
                if(a.visiting||minute<a.nextVisit)return false;
                int days=a.familyStyle==FamilyStyle.Reserved?7:a.familyStyle==FamilyStyle.Caller?3:1;
                a.nextVisit=minute+days*1440;a.nextVisitPrompt=a.nextVisit;
                a.activity="调整探访时间";a.nextDecision=minute+240;
                Event(a,"调整探访", "计划"+days+"天后再考虑到院探访；电话联系仍可独立安排");return true;
            }
            if(id.StartsWith("ACK_SIGNAL_")&&a.role==CareRole.Device)
            {
                int signalId;if(!int.TryParse(id.Substring(11),out signalId))return false;
                var s=signals.FirstOrDefault(x=>x.id==signalId&&x.state=="observed");if(s==null)return false;
                s.state="acknowledged";s.acknowledged=minute;s.nextReminder=minute+10;
                var r=ResidentOf(s);var t=Task(s.taskId);
                if(t==null||t.state==CareTaskState.Completed||t.state==CareTaskState.Cancelled)
                {t=AddScheduledTask(r,"VerifySignal","设备线索人工核实",1,5);t.signalId=s.id;s.taskId=t.id;}
                a.nextDecision=minute+30;a.activity="已派核实 S"+s.id;
                Event(a,"设备派单","S"+s.id+" 对应T"+t.id+"，等待人员到场；线索尚未证实",t.id);return true;
            }
            return false;
        }
        void FinishVisit(CareAgent f)
        {
            if(!f.visiting)return;
            f.visiting=false;f.visitUntil=-1;visitsCompleted++;
            var r=LinkedResident(f);bool met=f.v2VisitTogether>=10;
            if(met&&(!FoundationEnabled||f.visitObserved))
            {
                r.loneliness=Mathf.Max(0,r.loneliness-20);r.worry=Mathf.Max(0,r.worry-6);
                CloseNeedIfRelieved(r,"Social","家属现场探访");
                CloseNeedIfRelieved(r,"Reassure","家属现场探访");
            }
            if(FoundationEnabled){met=met&&f.visitObserved;f.activity="探访结束";f.nextDecision=minute+5;f.body.gameObject.SetActive(false);Event(f,"家属探访完成",met?"按实际接收内容保留探访记录":"未形成可确认的交流结果");return;}
            f.visitObserved=met;f.followupSentForContact=false;f.v2LastContact=met?minute:f.v2LastContact;
            var waiting=Task(r.taskId);float waitingPenalty=met&&waiting!=null&&waiting.state==CareTaskState.Waiting&&minute-waiting.created>30?
                Mathf.Min(24,(minute-waiting.created-30)*.18f):0;
            f.familyConcernTaskId=waitingPenalty>0?waiting.id:-1;
            f.observedRating=met?Mathf.Clamp(88-r.worry*.16f-r.loneliness*.12f-(f.familyExpectation-70)*.2f-waitingPenalty,0,100):-1;
            f.observedServiceId=tasks.Where(x=>x.resident==f.linkedResident&&x.state==CareTaskState.Completed&&x.completed>=minute-tuning.familyVisitMinutes).OrderByDescending(x=>x.completed).Select(x=>x.id).DefaultIfEmpty(-1).First();
            f.activity="探访结束";f.nextDecision=minute+5;f.body.gameObject.SetActive(false);
            Event(f,"家属探访完成",met?"与"+r.name+"实际同处"+Mathf.FloorToInt(f.v2VisitTogether)+"分钟；未知事项保持未知":"到院后未与"+r.name+"实际同处足够时间，本次不结算陪伴效果");
            if(met)Event(r,"家属探访",f.name+"到院陪伴，孤独感有所缓解");
        }
    }
}
