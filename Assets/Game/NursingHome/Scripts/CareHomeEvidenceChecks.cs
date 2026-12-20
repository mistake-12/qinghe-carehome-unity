using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public bool RunHousingEvidenceChecks(List<string> report)
        {
            bool originalAuto=autoAssignNewHousingApplications;
            bool all=true;
            Action<string,bool> check=(name,passed)=>{report.Add((passed?"PASS: ":"FAIL: ")+name);all&=passed;};
            var random=new System.Random(20261030);bool matches=true;
            for(int sample=0;sample<120;sample++)
            {
                int people=1+random.Next(5),beds=1+random.Next(5);
                var options=new Dictionary<string,List<HousingBedOption>>();
                for(int i=0;i<people;i++)
                {
                    var row=new List<HousingBedOption>();
                    for(int j=0;j<beds;j++)if(random.Next(4)>0)row.Add(new HousingBedOption{bedId="B"+j,eligible=true,score=random.Next(30)/10f});
                    options.Add("P"+i,row);
                }
                int bestCount=-1;float bestCost=float.PositiveInfinity;
                var names=options.Keys.ToArray();var used=new HashSet<string>();
                Action<int,int,float> enumerate=null;
                enumerate=(index,count,cost)=>
                {
                    if(index==names.Length)
                    {if(count>bestCount||count==bestCount&&cost<bestCost){bestCount=count;bestCost=cost;}return;}
                    enumerate(index+1,count,cost);
                    foreach(var option in options[names[index]])if(used.Add(option.bedId))
                    {enumerate(index+1,count+1,cost+option.score);used.Remove(option.bedId);}
                };
                enumerate(0,0,0);var plan=CareHousingMatching.Solve(options,1);
                matches&=plan.choices.Count==bestCount&&Mathf.Abs(plan.totalCost-bestCost)<.001f&&
                    plan.choices.Select(x=>x.bedId).Distinct().Count()==plan.choices.Count;
            }
            check("Matching equals independent exhaustive search on 120 random small instances",matches);
            var scarce=new Dictionary<string,List<HousingBedOption>>{
                {"flexible",new List<HousingBedOption>{new HousingBedOption{bedId="only",eligible=true,score=0},new HousingBedOption{bedId="other",eligible=true,score=2}}},
                {"restricted",new List<HousingBedOption>{new HousingBedOption{bedId="only",eligible=true,score=1}}}};
            var scarcePlan=CareHousingMatching.Solve(scarce,1);
            check("Flexible applicant cannot consume the only bed for a restricted applicant",scarcePlan.choices.Count==2&&scarcePlan.choices.First(x=>x.applicationId=="restricted").bedId=="only");
            StartScenario(0,false,true);paused=true;
            for(int i=0;i<3;i++){residents[i].singleRoomRequired=true;residents[i].acceptsShared=false;}
            AssignV2Beds();
            check("Initial allocation honours the same single-room and consent conditions",residents.Take(3).All(x=>map.rooms.First(r=>r.id==x.roomId).capacity==1)&&residents.Select(x=>x.bedId).Distinct().Count()==18);
            StartScenario(0,false,true);paused=true;
            var app=CreateHousingApplication();housingRules.Clear();housingRules.Add(new HousingRule{id="TEST",attribute="Stamina",threshold=0,target="Cinema",weight=4});
            var before=HousingOptions(app).Where(x=>x.eligible).ToDictionary(x=>x.bedId,x=>x.score);
            foreach(var resident in residents)housingDistances[resident.bedId][2]=100000;
            var after=HousingOptions(app).Where(x=>x.eligible).ToArray();
            check("Occupied beds cannot change feasible-candidate normalisation",before.Count>0&&after.All(x=>Mathf.Abs(before[x.bedId]-x.score)<.001f));
            foreach(var row in housingDistances.Values)row[2]=float.PositiveInfinity;
            var optional=HousingOptions(app).Where(x=>x.eligible).ToArray();
            check("Unavailable optional destination is a finite penalty, never a hard bed rejection",optional.Length==before.Count&&optional.All(x=>!float.IsNaN(x.score)&&!float.IsInfinity(x.score)&&x.costs.First(c=>c.ruleId=="TEST").cost==4));
            housingRules[0].near=false;
            check("An unreachable destination never earns an away-from bonus",HousingOptions(app).Where(x=>x.eligible).All(x=>x.costs.First(c=>c.ruleId=="TEST").cost==4));
            foreach(var row in housingDistances.Values)row[0]=float.PositiveInfinity;
            check("Unavailable necessary care destination rejects all candidate beds",!HousingOptions(app).Any(x=>x.eligible));
            StartScenario(0,false,true);paused=true;autoAssignNewHousingApplications=false;
            for(int i=0;i<6;i++){var candidate=CreateHousingApplication();candidate.acceptsShared=true;candidate.singleRoomRequired=false;}
            var batch=PreviewHousingBatch();
            check("Batch plans six distinct free beds",batch.choices.Count==6&&batch.choices.Select(x=>x.bedId).Distinct().Count()==6);
            var conflict=CreateHousingApplication();conflict.acceptsShared=true;conflict.singleRoomRequired=false;
            bool locked=ReserveHousingBed(conflict,batch.choices[0].bedId);
            check("Stale batch cannot override a new reservation",locked&&!ApplyHousingBatch(batch));
            CancelHousingReservation(conflict);housingApplications.Remove(conflict);batch=PreviewHousingBatch();
            check("Batch applies with recorded preview costs",ApplyHousingBatch(batch)&&batch.choices.All(x=>housingApplications.Any(a=>a.id==x.applicationId&&a.bedId==x.bedId&&Mathf.Abs(a.assignmentCosts.Sum(c=>c.cost)-a.assignmentScore)<.001f)));
            StartScenario(0,false,true);paused=true;
            var elder=residents[0];elder.hunger=90;ObserveResidentNeeds();
            var hidden=needEpisodes.First(x=>x.residentId==elder.id&&x.kind=="Meal");
            check("Hidden needs cannot be converted into staff follow-up by the player queue",!RequestKnownNeedFollowup(hidden.id));
            var known=CreateTask(elder,"Meal");known.state=CareTaskState.Completed;elder.taskId=-1;
            hidden.awaitingResolution=true;
            check("Known unresolved need reuses original onset and blocks duplicate work",RequestKnownNeedFollowup(hidden.id)&&hidden.taskIds.Count==2&&!RequestKnownNeedFollowup(hidden.id));
            float route=navigation.Distance(elder.position,Facility("Cinema").servicePoint);
            check("Journey estimate uses executed movement pace and support staffing",ResidentPace(CareSupport.AssistTwo,elder.stamina)<ResidentPace(CareSupport.Independent,elder.stamina)&&
                JourneyEstimate(route,CareSupport.AssistTwo,elder.stamina).Contains("人分钟"));
            weekShifts.Clear();var helper=caregivers.First(x=>x.recruited&&x.level>=2);
            weekShifts.Add(new CareShift{staffId=helper.id,day=6,start=1320,end=1800});
            weekShifts.Add(new CareShift{staffId=helper.id,day=6,start=1320,end=1800});
            check("Coverage includes week-boundary night shifts without counting duplicate staff",ScheduledAt(helper,0,120)&&PlannedCoverage(6,1320,1800)[0]==1);
            weekShifts.Add(new CareShift{staffId=nurses[0].id,day=6,start=1380,end=1500});
            check("Coverage uses the minimum over all shift boundaries, not a start-time headcount",PlannedCoverage(6,1320,1800)[0]==1&&PlannedCoverage(6,1320,1800)[1]==0);
            autoAssignNewHousingApplications=originalAuto;
            return all;
        }
        public void ConfigureHousingExperiment(int strategy)
        {
            housingRules.Clear();
            housingRandomized=housingWorkloadAware=false;
            housingPairAware=strategy>=3;
            if(strategy>=1)housingRules.Add(new HousingRule{id="CARE",attribute="CareTier",threshold=1,target="Nurse",weight=5});
            if(strategy>=2)housingRules.Add(new HousingRule{id="INTEREST",attribute="MovieInterest",threshold=60,target="Cinema",weight=3});
            housingPolicyVersion=100+strategy;AssignV2Beds();occupancyRecords.Clear();InitializeHousingOccupancy();
            RebindPhysicalBedDevices();
            // Fixed population for paired position comparisons; no endogenous admissions.
            nextHousingApplicationAt=float.MaxValue;
        }
        public void ConfigureOriginalHousingExperiment(int strategy)
        {
            housingRandomized=strategy==1;housingWorkloadAware=strategy>=2;housingPairAware=strategy>=3;
            housingPolicyVersion=200+strategy;
            if(strategy>0){housingRules.Clear();AssignV2Beds();occupancyRecords.Clear();InitializeHousingOccupancy();RebindPhysicalBedDevices();}
            else {if(lastHousingPlan!=null)lastHousingPlan.policyVersion=housingPolicyVersion;foreach(var o in occupancyRecords)o.policyVersion=housingPolicyVersion;}
            nextHousingApplicationAt=float.MaxValue;
        }
    }
}
