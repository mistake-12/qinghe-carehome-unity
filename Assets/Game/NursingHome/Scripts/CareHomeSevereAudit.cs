using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public bool RunSevereAudit(List<string> report)
        {
            bool passed=true;
            Action<string,bool> check=(label,ok)=>{report.Add((ok?"PASS: ":"FAIL: ")+label);passed&=ok;};
            StartScenario(0,false,true);paused=true;
            weekShifts.Clear();
            check("An empty roster leaves all staff off duty instead of silently restoring fallback shifts",!CareStaff().Any(StaffOnDuty));

            foreach(bool displace in new[]{false,true})
            {
                StartScenario(0,false,true);paused=true;
                foreach(var a in agents)a.nextDecision=100000;
                var r=residents[0];r.hygiene=90;r.hygieneSupport=CareSupport.AssistTwo;
                var task=CreateTask(r,"Hygiene");
                bool claimed=CareStaff().Any(x=>Claim(x,task));
                for(int i=0;i<100&&task.state!=CareTaskState.Serving;i++)Advance(1);
                bool reached=claimed&&task.state==CareTaskState.Serving;
                if(reached)
                {
                    if(displace){var partner=Partner(task);partner.position=Facility("Cinema").servicePoint;partner.body.position=partner.position;}
                    else task.partnerId="missing-partner";
                    Advance(1);
                }
                check(displace?"Displaced partner cannot continue a two-person service remotely":"Lost partner is recovered instead of completing a two-person service solo",
                    reached&&(task.state!=CareTaskState.Serving||Partner(task)!=null&&ActualContact(r,Partner(task))));
            }

            StartScenario(0,false,true);paused=true;
            for(int i=0;i<6;i++){var app=CreateHousingApplication();app.acceptsShared=true;app.singleRoomRequired=false;AutoReserveHousing(app);}
            var admitted=new HousingApplication{id="AUDIT-ADMITTED",residentId=residents[0].id,state="在住",bedId=residents[0].bedId};
            housingApplications.Add(admitted);
            bool rejected=!AutoReserveHousing(admitted);
            check("Repeated automatic assignment cannot change an admitted applicant back into the waiting list",rejected&&admitted.state=="在住");

            var input=new Dictionary<string,List<HousingBedOption>>{{"P",new List<HousingBedOption>{new HousingBedOption{
                eligible=true,bedId="B",score=1,costs=new List<HousingCostItem>{new HousingCostItem{ruleId="R",cost=1}}}}}};
            var plan=CareHousingMatching.Solve(input,1);input["P"][0].costs[0].cost=99;
            check("Matching explanations are independent snapshots rather than aliases of mutable input",plan.choices[0].costs[0].cost==1);

            StartScenario(0,false,true);paused=true;
            foreach(var a in agents)a.nextDecision=100000;
            var elder=residents[0];var travelling=CreateTask(elder,"Meal");
            bool travellingClaimed=CareStaff().Any(x=>Claim(x,travelling));
            travelling.executorId="missing-executor";travelling.caregiver=0;
            check("Invalid explicit executor IDs cannot silently resolve to another caregiver by list index",Executor(travelling)==null);
            Advance(1);
            check("Travelling tasks with lost executors recover instead of remaining permanently reserved",
                travellingClaimed&&(travelling.state==CareTaskState.Waiting||TaskTeamValid(travelling,false))&&travelling.executorId!="missing-executor");

            StartScenario(0,false,true);paused=true;
            var first=PlannedCoverage(0,360,840);int builds=CoverageCalculationCount;
            for(int i=0;i<500;i++)PlannedCoverage(0,360,840);
            check("Five hundred unchanged coverage queries reuse the calculation",CoverageCalculationCount==builds);
            first[0]=999;
            check("Callers cannot modify cached coverage through returned arrays",PlannedCoverage(0,360,840)[0]!=999);
            weekShifts.Clear();
            check("Editing the roster immediately invalidates cached coverage",PlannedCoverage(0,360,840)[0]==0&&CoverageCalculationCount==builds+1);
            check("Invalid coverage intervals return zero rather than inflated coverage",PlannedCoverage(0,840,360)[0]==0);

            StartScenario(0,false,true);paused=true;
            for(int i=0;i<6;i++){var a=CreateHousingApplication();a.acceptsShared=true;a.singleRoomRequired=false;}
            var batch=PreviewHousingBatch();bool applied=ApplyHousingBatch(batch);
            var originalCost=batch.choices[0].costs.Sum(x=>x.cost);
            var reserved=housingApplications.First(x=>x.id==batch.choices[0].applicationId);
            CancelHousingReservation(reserved);
            check("Cancelling a reservation cannot erase a stored batch explanation",applied&&Mathf.Abs(batch.choices[0].costs.Sum(x=>x.cost)-originalCost)<.001f);
            return passed;
        }
    }
}
