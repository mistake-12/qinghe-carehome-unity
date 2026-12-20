using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public readonly List<HousingRule> housingRules=new List<HousingRule>();
        public readonly List<HousingApplication> housingApplications=new List<HousingApplication>();
        public readonly List<CareOccupancyRecord> occupancyRecords=new List<CareOccupancyRecord>();
        public bool housingOperations;
        public bool autoAssignNewHousingApplications=true;
        public int housingPolicyVersion {get;private set;}
        public float nextHousingApplicationAt {get;private set;}
        int housingSerial;
        readonly Dictionary<string,float[]> housingDistances=new Dictionary<string,float[]>();
        readonly Dictionary<string,float> housingEntryDistances=new Dictionary<string,float>();
        readonly Dictionary<string,List<CareFacilityDistance>> housingFacilityDistances=new Dictionary<string,List<CareFacilityDistance>>();
        readonly Dictionary<string,CareAgent> pendingHousingAgents=new Dictionary<string,CareAgent>();
        static readonly string[] HousingTargets={"Nurse","Dining","Cinema","Stage","Quiet"};
        static readonly string[] HousingAttributes={"Stamina","CareTier","MobilitySupport","MovieInterest","PrivacyNeed","Communication","CommunicationSupport"};
        public static string[] HousingRuleTargets=>HousingTargets.Concat(new[]{"KnownPeer"}).ToArray();
        public static string[] HousingRuleAttributes=>HousingAttributes;

        void InitializeHousing()
        {
            housingRules.Clear();housingApplications.Clear();occupancyRecords.Clear();ResetWorkIntervals();ResetNeedLedger();housingDistances.Clear();housingEntryDistances.Clear();housingFacilityDistances.Clear();pendingHousingAgents.Clear();
            housingPolicyVersion=1;housingSerial=residents.Count;
            nextHousingApplicationAt=minute+180;
            housingRules.Add(new HousingRule{id="H1",attribute="CareTier",threshold=2,target="Nurse",weight=5});
            housingRules.Add(new HousingRule{id="H2",attribute="MobilitySupport",threshold=2,target="Nurse",weight=4});
            housingRules.Add(new HousingRule{id="H3",attribute="Stamina",threshold=70,target="Cinema",weight=3});
            housingRules.Add(new HousingRule{id="H4",attribute="MovieInterest",threshold=70,target="Cinema",weight=2});
            housingRules.Add(new HousingRule{id="H5",attribute="PrivacyNeed",threshold=70,target="Quiet",weight=2});
        }
        void InitializeHousingOccupancy()
        {
            if(pilotMode)return;
            foreach(var resident in residents)
                occupancyRecords.Add(new CareOccupancyRecord{residentId=resident.id,roomId=resident.roomId,
                    bedId=resident.bedId,source="开局分配",policyVersion=housingPolicyVersion,from=minute,
                    reason=roomPlacements.First(x=>x.residentId==resident.id).reason});
        }
        void EnsureHousingDistances()
        {
            if(housingDistances.Count>0)return;
            foreach(var bed in map.personSlots.Where(x=>x.role=="Resident"))
            {
                var distances=new float[HousingTargets.Length];
                for(int i=0;i<HousingTargets.Length;i++)distances[i]=navigation.Distance(bed.position,Facility(HousingTargets[i]).servicePoint);
                housingDistances[bed.bedId]=distances;
                housingEntryDistances[bed.bedId]=navigation.Distance(map.staffArrival,bed.position);
                housingFacilityDistances[bed.bedId]=map.rooms.Where(x=>x.kind!="Resident"&&x.kind!="NightStaff"&&x.kind!="Arrival")
                    .Select(x=>new CareFacilityDistance{roomId=x.id,title=x.title,
                        distance=navigation.Distance(bed.position,x.servicePoint)}).ToList();
            }
        }
        float HousingAttributeValue(HousingApplication application,string attribute)
        {
            switch(attribute)
            {
                case "Stamina":return application.stamina;
                case "CareTier":return (int)application.careTier;
                case "MobilitySupport":return (int)application.mobilitySupport;
                case "MovieInterest":return application.movieInterest;
                case "PrivacyNeed":return application.privacyNeed;
                case "Communication":return application.communicationInitiative;
                case "CommunicationSupport":return application.personalInformationVersion>0&&application.abilities!=null?100-Mathf.Min(application.abilities.hearing,application.abilities.understanding):0;
                default:return 0;
            }
        }
        HousingApplication HousingProfile(CareAgent resident)=>new HousingApplication
        {
            residentId=resident.id,name=resident.name,personality=resident.personality,careTier=resident.careTier,mobilitySupport=resident.mobilitySupport,
            personalInformationVersion=1,abilities=resident.abilities,communicationProfile=resident.communicationProfile,
            bedtime=resident.bedtime,wakeHour=resident.wakeHour,noiseTolerance=resident.noiseTolerance,phoneVolume=resident.phoneVolume,
            stamina=resident.stamina,movieInterest=resident.movieInterest,privacyNeed=resident.privacyNeed,
            communicationInitiative=resident.communicationInitiative,singleRoomRequired=resident.singleRoomRequired,
            acceptsShared=resident.acceptsShared
            ,usesWheelchair=resident.usesWheelchair
        };
        public List<HousingBedOption> HousingOptions(HousingApplication application)
        {
            return EvaluateHousingOptions(application,map.personSlots.Where(x=>x.role=="Resident").ToList(),residents,
                housingApplications.Where(x=>x!=application&&(x.state=="已预留"||x.state=="接人中"||x.state=="同行中")).ToList());
        }
        List<HousingBedOption> EvaluateHousingOptions(HousingApplication application,List<HomePersonSlot> beds,
            IList<CareAgent> occupants,IList<HousingApplication> reservations)
        {
            EnsureHousingDistances();var result=new List<HousingBedOption>();
            if(application==null)return result;
            foreach(var bed in beds)
            {
                var room=map.rooms.First(x=>x.id==bed.roomId);
                var occupant=occupants.FirstOrDefault(x=>x.bedId==bed.bedId);
                var roommate=occupants.FirstOrDefault(x=>x.roomId==bed.roomId&&x.bedId!=bed.bedId);
                var reservation=reservations.FirstOrDefault(x=>x.bedId==bed.bedId);
                var futureRoommate=reservations.FirstOrDefault(x=>x.bedId!=bed.bedId&&
                    map.personSlots.Any(b=>b.bedId==x.bedId&&b.roomId==bed.roomId));
                string reason=occupant!=null?"已有住户":lifecycle.Any(x=>x.targetBedId==bed.bedId&&x.state!="完成"&&x.state!="取消")?"已预留搬房":reservation!=null?"已被其他申请预留":
                    application.singleRoomRequired&&room.capacity>1?"需要单人房":
                    room.capacity>1&&!application.acceptsShared?"本人不接受同住":
                    roommate!=null&&(!roommate.acceptsShared||roommate.singleRoomRequired)?"现有住户不接受同住":
                    futureRoommate!=null&&(!futureRoommate.acceptsShared||futureRoommate.singleRoomRequired)?"已预留住户不接受同住":"";
                var d=housingDistances[bed.bedId];
                if(string.IsNullOrEmpty(reason)&&(float.IsInfinity(d[0])||float.IsInfinity(d[1])))reason="必要照护或餐食路径不可达";
                if(string.IsNullOrEmpty(reason)&&float.IsInfinity(housingEntryDistances[bed.bedId]))reason="到院路径不可达";
                if(string.IsNullOrEmpty(reason)&&application.usesWheelchair&&!BedGeometry(bed.bedId).accessible)reason="轮椅通行、转弯或床边净空未通过";
                result.Add(new HousingBedOption{bedId=bed.bedId,roomId=bed.roomId,eligible=string.IsNullOrEmpty(reason),
                    reason=reason,score=string.IsNullOrEmpty(reason)?0:float.PositiveInfinity,
                    nurse=d[0],dining=d[1],cinema=d[2],stage=d[3],quiet=d[4],facilities=housingFacilityDistances[bed.bedId]});
            }
            var eligible=result.Where(x=>x.eligible).ToArray();
            foreach(var rule in housingRules.Where(x=>x.enabled))
            {
                if(rule.target=="KnownPeer"){float knownValue=HousingAttributeValue(application,rule.attribute);if(FoundationEnabled&&(rule.atLeast?knownValue>=rule.threshold:knownValue<=rule.threshold))AddKnownPeerHousingCosts(application,eligible,rule);continue;}
                int target=Array.IndexOf(HousingTargets,rule.target);if(target<0)continue;
                float value=HousingAttributeValue(application,rule.attribute);
                if(rule.atLeast?value<rule.threshold:value>rule.threshold)continue;
                var finite=eligible.Select(x=>housingDistances[x.bedId][target]).Where(x=>!float.IsInfinity(x)&&!float.IsNaN(x)).ToArray();
                float min=finite.Length==0?0:finite.Min(),max=finite.Length==0?0:finite.Max();
                foreach(var option in eligible)
                {
                    float distance=housingDistances[option.bedId][target];bool reachable=!float.IsInfinity(distance)&&!float.IsNaN(distance);
                    float normalized=max-min<.01f?.5f:Mathf.Clamp01((distance-min)/(max-min));
                    float cost=rule.weight*(reachable?(rule.near?normalized:1-normalized):1);
                    option.costs.Add(new HousingCostItem{ruleId=rule.id,label=HousingTargetLabel(rule.target)+(rule.near?"更近":"更远"),
                        distance=reachable?distance:-1,reachable=reachable,cost=cost});option.score+=cost;
                }
            }
            foreach(var option in eligible)
            {
                if(map.rooms.First(x=>x.id==option.roomId).capacity>1)
                {
                    float privacy=Mathf.Clamp01(application.privacyNeed/100f)*2;
                    option.costs.Add(new HousingCostItem{ruleId="PRIVACY",label="双人房的个人隐私偏好",cost=privacy});option.score+=privacy;
                }
                var unavailable=option.facilities.Where(x=>float.IsInfinity(x.distance)||float.IsNaN(x.distance)).Select(x=>x.title).ToArray();
                if(unavailable.Length>0)option.warning="可选场所不可达："+string.Join("、",unavailable);
            }
            if((housingPairAware||housingWorkloadAware)&&eligible.Length>0)
            {
                float min=eligible.Min(x=>PredictedTravelWork(application,x)),max=eligible.Max(x=>PredictedTravelWork(application,x));
                foreach(var option in eligible)
                {float work=PredictedTravelWork(application,option);float cost=max-min<.001f?0:3*(work-min)/(max-min);
                    option.score+=cost;option.costs.Add(new HousingCostItem{ruleId="WORKLOAD",label="公开评估预计接送/巡视工时",distance=work,cost=cost});}
            }
            if(housingRandomized)
                foreach(var option in eligible)
                {
                    int hash=17;unchecked{foreach(char c in (application.residentId??application.id??""))hash=hash*31+c;foreach(char c in option.bedId)hash=hash*31+c;}
                    option.score=Seeded(hash,917,1000000)/1000000f;option.costs.Clear();
                    option.costs.Add(new HousingCostItem{ruleId="RANDOM",label="固定种子的随机边权；非均匀匹配抽样",cost=option.score});
                }
            return result.OrderByDescending(x=>x.eligible).ThenBy(x=>x.score).ThenBy(x=>x.bedId).ToList();
        }
        public HousingBatchPlan PreviewHousingBatch()
        {
            var options=housingApplications.Where(x=>x.state=="待分房"||x.state=="候补")
                .ToDictionary(x=>x.id,x=>HousingOptions(x));
            return housingPairAware?PairAwarePlan(options):CareHousingMatching.Solve(options,housingPolicyVersion);
        }
        public bool ApplyHousingBatch(HousingBatchPlan plan)
        {
            if(!housingOperations||plan==null||plan.policyVersion!=housingPolicyVersion||plan.choices.Count==0||
                plan.choices.Select(x=>x.bedId).Distinct().Count()!=plan.choices.Count||
                plan.choices.Select(x=>x.applicationId).Distinct().Count()!=plan.choices.Count)return false;
            if(plan.signature!=CareHousingMatching.Solve(housingApplications.Where(x=>x.state=="待分房"||x.state=="候补").ToDictionary(x=>x.id,x=>HousingOptions(x)),housingPolicyVersion).signature)return false;
            foreach(var choice in plan.choices)
            {
                var app=housingApplications.FirstOrDefault(x=>x.id==choice.applicationId);
                if(app==null||(app.state!="待分房"&&app.state!="候补")||!HousingOptions(app).Any(x=>x.bedId==choice.bedId&&x.eligible))return false;
            }
            // Each accepted applicant consents to a shared room before matching;
            // independent preference costs are frozen in the preview, not renormalised mid-batch.
            foreach(var choice in plan.choices)
            {
                var app=housingApplications.First(x=>x.id==choice.applicationId);
                if(!ReserveHousingBed(app,choice.bedId,false,"批量方案"))return false;
                app.assignmentScore=choice.cost;
                app.assignmentCosts=CareHousingMatching.CopyCosts(choice.costs);
                app.assignmentReason="批量方案 · 政策 v"+housingPolicyVersion+" · "+choice.bedId+"；"+
                    string.Join("，",choice.costs.Select(x=>x.ruleId+"="+x.cost.ToString("F2")));
                app.reason=app.assignmentReason+"；批量最大可安置人数优先";
            }
            SaveSnapshot("批量分房");return true;
        }
        public HousingApplication CreateHousingApplication(bool scheduled=false)
        {
            if(!housingOperations||pilotMode)return null;
            int index=++housingSerial;
            var tier=(CareTier)(index%3);
            var app=new HousingApplication{id="A"+index.ToString("000"),residentId="E"+index.ToString("00"),
                name=new[]{"蒋阿姨","沈伯伯","潘阿姨","邱伯伯","陆阿姨","方伯伯"}[(index-19+600)%6]+index,
                familyName="家属"+index,age=68+Seeded(index,200,25),personality=Seeded(index,201,12),
                bedtime=21+Seeded(index,242,5)*.5f,wakeHour=5.5f+Seeded(index,243,4)*.5f,
                noiseTolerance=30+Seeded(index,244,61),phoneVolume=20+Seeded(index,245,71),
                careTier=tier,mobilitySupport=tier==CareTier.C?CareSupport.AssistOne:tier==CareTier.B?CareSupport.Prompt:CareSupport.Independent,
                mealSupport=tier==CareTier.C?CareSupport.AssistOne:CareSupport.Independent,
                hygieneSupport=tier==CareTier.C?CareSupport.AssistTwo:tier==CareTier.B?CareSupport.AssistOne:CareSupport.Independent,
                stamina=35+Seeded(index,202,60),mood=42+Seeded(index,203,43),movieInterest=20+Seeded(index,204,75),
                privacyNeed=20+Seeded(index,205,75),communicationInitiative=20+Seeded(index,206,75),
                singleRoomRequired=index%7==0,acceptsShared=index%5!=0,created=minute};
            PrepareApplicationInformation(app,index);
            housingApplications.Add(app);Event(manager,"新入住申请",app.name+"提交入住申请；等待评估床位与本人意愿");
            if(scheduled&&autoAssignNewHousingApplications)AutoReserveHousing(app);
            if(writeFiles)SaveSnapshot("新入住申请");
            return app;
        }
        public bool AddHousingRule(HousingRule value)
        {
            if(!ValidHousingRule(value))return false;
            value.id="H"+(housingRules.Count==0?1:housingRules.Select(x=>int.TryParse(x.id.Substring(1),out int n)?n:0).Max()+1);
            housingRules.Add(value);HousingPolicyChanged("新增条款 "+value.id);return true;
        }
        public bool UpdateHousingRule(HousingRule value)
        {
            if(!ValidHousingRule(value))return false;
            int index=housingRules.FindIndex(x=>x.id==value.id);if(index<0)return false;
            housingRules[index]=value;HousingPolicyChanged("修改条款 "+value.id);return true;
        }
        public bool RemoveHousingRule(string id)
        {
            int count=housingRules.RemoveAll(x=>x.id==id);if(count==0)return false;
            HousingPolicyChanged("删除条款 "+id);return true;
        }
        bool ValidHousingRule(HousingRule rule)=>rule!=null&&HousingAttributes.Contains(rule.attribute)&&
            HousingRuleTargets.Contains(rule.target)&&rule.weight>=1&&rule.weight<=5&&rule.threshold>=0&&
            rule.threshold<=(rule.attribute=="CareTier"?2:rule.attribute=="MobilitySupport"?3:100);
        void HousingPolicyChanged(string note)
        {housingPolicyVersion++;Event(manager,"分房政策",note+"，版本 "+housingPolicyVersion);SaveSnapshot("分房条款变更");}
        public bool ReserveHousingBed(HousingApplication application,string bedId,bool manual=true,string note="")
        {
            if(!housingOperations||application==null||!housingApplications.Contains(application)||
                application.state!="待分房"&&application.state!="候补")return false;
            var option=HousingOptions(application).FirstOrDefault(x=>x.bedId==bedId&&x.eligible);
            if(option==null||residents.Count>=24)return false;
            application.bedId=bedId;application.state="已预留";application.arrivalAt=minute+10;
            application.manualAssignment=manual;application.assignmentPolicyVersion=housingPolicyVersion;
            application.assignmentScore=option.score;application.assignmentCosts=CareHousingMatching.CopyCosts(option.costs);
            application.reason=(manual?"人工指定 ":"条款推荐 ")+bedId+"；政策 v"+housingPolicyVersion+
                (!string.IsNullOrWhiteSpace(note)?"；理由："+note.Trim():"")+"；"+
                string.Join("，",option.costs.Select(x=>x.ruleId+"="+x.cost.ToString("F2")));
            application.assignmentReason=application.reason;
            Event(manager,"预留床位",application.name+"预留"+bedId+"，准备到院");SaveSnapshot("床位预留");return true;
        }
        public bool AutoReserveHousing(HousingApplication application)
        {
            if(!housingOperations||application==null||!housingApplications.Contains(application)||
                application.state!="待分房"&&application.state!="候补")return false;
            var best=HousingOptions(application).FirstOrDefault(x=>x.eligible);
            if(best==null)
            {
                if(application!=null)
                {
                    application.state="候补";
                    application.reason=residents.Count>=map.personSlots.Count(x=>x.role=="Resident")?
                        "全部床位已满，等待空床":"没有同时满足单人房、同住意愿与可达性的空床";
                    Event(manager,"入住候补",application.name+"："+application.reason);SaveSnapshot("入住候补");
                }
                return false;
            }
            return ReserveHousingBed(application,best.bedId,false);
        }
        public bool CancelHousingReservation(HousingApplication application)
        {
            if(application==null||!housingApplications.Contains(application)||application.state!="已预留")return false;
            application.state="待分房";application.bedId="";application.arrivalAt=-1;
            application.assignmentPolicyVersion=0;application.manualAssignment=false;
            application.assignmentReason="";application.assignmentCosts=new List<HousingCostItem>();application.assignmentScore=0;
            Event(manager,"取消预留",application.name+"的床位已释放");SaveSnapshot("取消床位预留");return true;
        }
        void AdvanceHousing()
        {
            if(!housingOperations||pilotMode||research!=null)return;
            if(minute>=nextHousingApplicationAt)
            {
                if(housingApplications.Count(x=>x.state=="待分房"||x.state=="候补")<8)CreateHousingApplication(true);
                nextHousingApplicationAt=minute+600+Seeded(housingSerial+1,207,361);
            }
            foreach(var application in housingApplications.ToArray())
            {
                if(application.state=="已预留"&&minute>=application.arrivalAt)StartHousingArrival(application);
                if(application.state=="接人中")AdvanceHousingPickup(application);
                if(application.state=="同行中")AdvanceHousingTravel(application);
            }
        }
        void StartHousingArrival(HousingApplication application)
        {
            if(!HousingOptions(application).Any(x=>x.bedId==application.bedId&&x.eligible))
            {application.state="候补";application.bedId="";application.reason="原床位已不可用";return;}
            var bed=map.personSlots.First(x=>x.bedId==application.bedId);
            var newcomer=new CareAgent{id=application.residentId,name=application.name,role=CareRole.Resident,age=application.age,
                education=new[]{"小学","初中","高中","中专","大专"}[application.personality%5],
                history=new[]{"喜欢邻里交流","偏好安静生活","喜欢电影与节目","习惯规律作息"}[application.personality%4],
                personality=application.personality,careTier=application.careTier,mobilitySupport=application.mobilitySupport,
                usesWheelchair=application.usesWheelchair,
                bedtime=application.bedtime,wakeHour=application.wakeHour,noiseTolerance=application.noiseTolerance,phoneVolume=application.phoneVolume,
                mealSupport=application.mealSupport,hygieneSupport=application.hygieneSupport,
                stamina=application.stamina,mood=application.mood,movieInterest=application.movieInterest,
                privacyNeed=application.privacyNeed,communicationInitiative=application.communicationInitiative,
                singleRoomRequired=application.singleRoomRequired,acceptsShared=application.acceptsShared,
                position=map.staffArrival,roomId=bed.roomId,bedId=bed.bedId,nextDecision=float.MaxValue,
                activity="到院等待接送",hunger=40,tiredness=25,hygiene=25,loneliness=32,worry=22,discomfort=20};
            int index=int.Parse(application.id.Substring(1));
            newcomer.abilities=new CareAbilities{selfCare=50+Seeded(index,211,41),mobility=Mathf.RoundToInt(application.stamina),
                understanding=55+Seeded(index,212,41),memory=45+Seeded(index,213,45),
                hearing=45+Seeded(index,214,50),vision=45+Seeded(index,215,50),speechClarity=45+Seeded(index,216,50)};
            InitializeResidentInformation(newcomer,application.personalInformationVersion==0);
            if(application.personalInformationVersion==1)
            {
                newcomer.abilities=JsonUtility.FromJson<CareAbilities>(JsonUtility.ToJson(application.abilities));
                newcomer.communicationProfile=JsonUtility.FromJson<CareCommunicationProfile>(JsonUtility.ToJson(application.communicationProfile));
                newcomer.personalFacts=application.personalFacts.Select(x=>JsonUtility.FromJson<CarePersonalFact>(JsonUtility.ToJson(x))).ToList();
                newcomer.history=PersonalInformationEnabled?"个人生活背景来自入住资料，偏好需分别了解":newcomer.history;
            }
            for(int c=0;c<newcomer.trust.Length;c++)newcomer.trust[c]=45+Seeded(index*11+c,217,16);
            pendingHousingAgents.Add(application.id,newcomer);agents.Add(newcomer);
            Spawn(newcomer,bed);newcomer.body.position=newcomer.position;
            application.state="接人中";application.reason="已到院，等待移动与接送";
            Event(newcomer,"到院","已到院；尚未完成入住，等待前往"+bed.bedId);
        }
        void AdvanceHousingPickup(HousingApplication application)
        {
            if(!pendingHousingAgents.TryGetValue(application.id,out var newcomer))return;
            int needed=application.mobilitySupport==CareSupport.AssistTwo?2:application.mobilitySupport==CareSupport.AssistOne?1:0;
            if(needed>0&&application.staffIds.Count==0)
            {
                var helpers=CareStaff().Where(x=>StaffOnDuty(x)&&x.taskId<0&&!V2Reserved(x)&&
                    x.route.Count==0&&x.actionUntil<=minute&&x.level>=2)
                    .OrderBy(x=>navigation.Distance(x.position,newcomer.position)).Take(needed).ToArray();
                if(helpers.Length<needed){application.reason="等待"+needed+"名合格在岗人员接送";return;}
                if(helpers.Any(x=>!navigation.Find(x.position,newcomer.position,new Queue<Vector2>())))
                {application.reason="接送路线不可达";return;}
                foreach(var helper in helpers)
                {
                    if(!Walk(helper,newcomer.position,"接新住户 · "+newcomer.name,0))
                    {
                        foreach(var taken in helpers)
                        {taken.v2EscortSessionId="";taken.route.Clear();taken.arrivalAction="";taken.actionUntil=0;taken.nextDecision=minute+2;}
                        application.staffIds.Clear();application.reason="接送路线需要重新安排";return;
                    }
                    helper.v2EscortSessionId="ADMISSION-"+application.id;InvalidateDecision(helper);
                    helper.nextDecision=minute+240;application.staffIds.Add(helper.id);
                }
            }
            var assigned=application.staffIds.Select(id=>agents.First(x=>x.id==id)).ToArray();
            if(assigned.Any(x=>x.route.Count>0||Vector2.Distance(x.position,newcomer.position)>1.7f))return;
            var target=map.personSlots.First(x=>x.bedId==application.bedId).position;
            if(!(newcomer.usesWheelchair?WheelchairNavigation():navigation).Find(newcomer.position,target,new Queue<Vector2>())||
                assigned.Any(x=>!navigation.Find(x.position,target,new Queue<Vector2>())))
            {application.reason="入住路线不可达";return;}
            bool travelling=Walk(newcomer,target,"入住新房",0);
            if(travelling)foreach(var helper in assigned)
            {helper.route=new Queue<Vector2>(newcomer.route);helper.destination=target;helper.arrivalAction="陪同新住户";helper.actionMinutes=0;helper.actionUntil=0;}
            if(!travelling)
            {
                newcomer.route.Clear();newcomer.arrivalAction="";newcomer.actionUntil=0;
                foreach(var helper in assigned){helper.route.Clear();helper.arrivalAction="";helper.actionUntil=0;}
                application.reason="入住路线需要重新安排";return;
            }
            application.state="同行中";application.reason="正前往"+application.bedId;
            Event(newcomer,"入住同行",assigned.Length+"名人员陪同前往床位");
        }
        void AdvanceHousingTravel(HousingApplication application)
        {
            if(!pendingHousingAgents.TryGetValue(application.id,out var newcomer))return;
            var assigned=application.staffIds.Select(id=>agents.First(x=>x.id==id)).ToArray();
            if(newcomer.route.Count>0||assigned.Any(x=>x.route.Count>0))return;
            if(!map.rooms.First(x=>x.id==newcomer.roomId).bounds.Contains(newcomer.position))return;
            CaptureStableReferences();int index=residents.Count;residents.Add(newcomer);pendingHousingAgents.Remove(application.id);
            newcomer.nextDecision=minute+3;newcomer.nextRound=minute+RoundInterval(newcomer,IsNight);
            newcomer.activity="新入住 · 熟悉房间";newcomer.actionUntil=minute+12;
            foreach(var existing in residents.Take(index))Array.Resize(ref existing.friendship,index+1);
            for(int i=0;i<index;i++)
            {newcomer.friendship[i]=i==index-1?35:20+Seeded(index*31+i,219,16);residents[i].friendship[index]=newcomer.friendship[i];}
            var relative=new CareAgent{id="F"+application.residentId.Substring(1),name=application.familyName,role=CareRole.Family,
                age=40+Seeded(index,220,22),linkedResident=index,linkedResidentId=newcomer.id,familyStyle=(FamilyStyle)(index%4),
                familyAvailability=25+Seeded(index,221,70),familyAdvocacy=25+Seeded(index,222,70),
                familyExpectation=55+Seeded(index,223,35),satisfaction=-1,nextVisit=minute+1440,
                nextVisitPrompt=minute+1440,nextCallOpportunity=minute+120,
                nextDecision=minute+30,activity="新住户家属"};
            families.Add(relative);agents.Add(relative);
            phones.Add(new CarePhone{residentId=newcomer.id,owned=index%4!=3,skill=35+Seeded(index,224,56),battery=80,nextUse=minute+100});
            var placement=CreateHousingPlacement(newcomer);placement.reason=application.assignmentReason;
            roomPlacements.Add(placement);
            occupancyRecords.Add(new CareOccupancyRecord{residentId=newcomer.id,roomId=newcomer.roomId,
                bedId=newcomer.bedId,source=application.manualAssignment?"人工指定":"条款自动分配",
                policyVersion=application.assignmentPolicyVersion,from=minute,reason=application.assignmentReason});
            foreach(var helper in assigned)
            {helper.v2EscortSessionId="";helper.route.Clear();helper.actionUntil=0;helper.activity="入住接送完成";helper.nextDecision=minute+2;}
            application.staffIds.Clear();application.state="在住";application.arrivalAt=minute;
            application.reason="已实际到达"+application.bedId+"；使用分房政策 v"+application.assignmentPolicyVersion;
            CaptureStableReferences();RebuildIdentityProjections();BindBedDevices(newcomer);
            LearnPlace(newcomer,newcomer.roomId,application.id,"实际入住，本人经历");
            Event(newcomer,"入住完成",newcomer.name+"住进"+newcomer.bedId);SaveSnapshot("新住户入住完成");
        }
        CareRoomPlacement CreateHousingPlacement(CareAgent resident)
        {
            EnsureHousingDistances();var d=housingDistances[resident.bedId];
            var result=new CareRoomPlacement{residentId=resident.id,roomId=resident.roomId,bedId=resident.bedId,
                nurse=d[0],dining=d[1],cinema=d[2],stage=d[3],quiet=d[4],reason="动态入住；"+resident.bedId};
            result.facilities.AddRange(housingFacilityDistances[resident.bedId]);
            return result;
        }
        void PositionHousingDeviceViews(CareAgent resident)
        {
            PositionBoundDeviceViews();
        }
        CareAgent HousingCompanion(CareAgent staff)
        {
            var app=housingApplications.FirstOrDefault(x=>x.state=="同行中"&&x.staffIds.Contains(staff.id));
            if(app==null)return null;pendingHousingAgents.TryGetValue(app.id,out var resident);return resident;
        }
    }
}
