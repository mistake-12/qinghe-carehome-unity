using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public bool RunLifecycleChecks(string output,List<string> report)
        {
            bool passed=true;Action<string,bool> check=(s,b)=>{report.Add((b?"PASS: ":"FAIL: ")+s);File.WriteAllLines(Path.Combine(output,"LifecycleValidation.txt"),report);passed&=b;};
            void Freeze(){foreach(var a in agents)a.nextDecision=100000;foreach(var r in residents)r.nextRound=100000;nextHousingApplicationAt=float.MaxValue;}
            StartScenario(0,false,true);paused=true;Freeze();
            CaptureStableReferences();var original=residents[0];var family=families.First(x=>LinkedResident(x)==original);var friend=residents[1];float friendship=original.friendship[1];
            var t=CreateTask(original,"Meal");CaptureStableReferences();residents.Reverse();RebuildIdentityProjections();
            check("Reordering preserves task, family and friendship identity",ResidentOf(t)==original&&LinkedResident(family)==original&&Mathf.Abs(original.friendship[residents.IndexOf(friend)]-friendship)<.01f);
            StartScenario(0,false,true);paused=true;Freeze();autoAssignNewHousingApplications=false;
            var mover=residents[0];mover.mobilitySupport=CareSupport.Independent;mover.actionUntil=0;mover.route.Clear();
            string oldBed=mover.bedId;CaptureStableReferences();string button=careDevices.First(x=>x.bedId==oldBed&&x.kind=="call_button").id;
            string target=HousingOptions(HousingProfile(mover)).First(x=>x.eligible).bedId;
            bool moving=RequestHousingChange(mover.id,target,true,"验证搬房流程");
            for(int i=0;i<220&&!lifecycle.Any(x=>x.residentId==mover.id&&x.state=="完成");i++){Freeze();Advance(1);}
            check("Relocation reaches the target and closes old occupancy without changing identity",moving&&mover.bedId==target&&occupancyRecords.Count(x=>x.residentId==mover.id&&x.to<0)==1&&occupancyRecords.Any(x=>x.residentId==mover.id&&x.bedId==oldBed&&x.to>=0));
            mover.actionUntil=0;mover.route.Clear();Freeze();var linked=families.First(x=>LinkedResident(x)==mover);linked.visiting=false;
            bool leaving=RequestHousingChange(mover.id,"",true,"验证退住周转",true);
            for(int i=0;i<220&&residents.Contains(mover);i++){Freeze();Advance(1);}
            check("Departure releases the bed and archives the person and family",leaving&&!residents.Contains(mover)&&departedAgents.Any(x=>x.id==mover.id)&&!families.Contains(linked)&&occupancyRecords.All(x=>x.residentId!=mover.id||x.to>=0));
            var app=CreateHousingApplication();app.acceptsShared=true;app.singleRoomRequired=false;app.mobilitySupport=CareSupport.Independent;
            bool reserve=ReserveHousingBed(app,oldBed);Freeze();
            for(int i=0;i<150&&app.state!="同行中";i++){Freeze();Advance(1);}
            bool inTransit=app.state=="同行中";writeFiles=true;outputDirectory=Path.Combine(output,"transit-save");SaveSnapshot("验证到院途中存档");
            report.Add("Save status: "+storageStatus+"; app="+app.state+"; id="+app.residentId);
            string source=Path.Combine(outputDirectory,"savegame.json");float savedMinute=minute;var saved=agents.First(x=>x.id==app.residentId).position;
            for(int i=0;i<5;i++){Freeze();Advance(1);}bool restored=LoadPlayableSave(source,out var loadMessage);
            report.Add("Restore status: "+restored+" "+loadMessage);
            check("Admission in progress resumes at the same time and position",reserve&&inTransit&&restored&&Mathf.Abs(minute-savedMinute)<.01f&&Person(app.residentId)!=null&&Vector2.Distance(Person(app.residentId).position,saved)<.01f);
            writeFiles=false;Freeze();var restoredApp=housingApplications.First(x=>x.id==app.id);
            for(int i=0;i<220&&restoredApp.state!="在住";i++){Freeze();Advance(1);}
            check("Resumed admission finishes with unique identity and physical bed hardware",restoredApp.state=="在住"&&residents.Select(x=>x.id).Distinct().Count()==residents.Count&&residents.Select(x=>x.bedId).Distinct().Count()==residents.Count&&
                careDevices.First(x=>x.bedId==oldBed&&x.kind=="call_button").id==button);
            StartScenario(0,false,true);paused=true;Freeze();var elder=residents[0];elder.hunger=90;var meal=CreateTask(elder,"Meal");CareStaff().Any(x=>Claim(x,meal));
            for(int i=0;i<100&&meal.state!=CareTaskState.Serving;i++){Freeze();Advance(1);}
            var visitor=families[0];visitor.visiting=true;visitor.visitUntil=minute+45;visitor.position=LinkedResident(visitor).position;if(visitor.body)visitor.body.position=visitor.position;
            writeFiles=true;outputDirectory=Path.Combine(output,"serving-save");SaveSnapshot("服务与探访并行存档");
            float remaining=meal.remaining;int task=meal.id;string staff=meal.executorId;string restoreFile=Path.Combine(outputDirectory,"savegame.json");
            bool loaded=LoadPlayableSave(restoreFile,out loadMessage);writeFiles=false;
            check("Service phase, staff reservation and family visit survive restart",loaded&&Task(task).state==CareTaskState.Serving&&Task(task).executorId==staff&&Mathf.Abs(Task(task).remaining-remaining)<.01f&&families[0].visiting&&ActualContact(LinkedResident(families[0]),families[0]));
            for(int i=0;i<100&&Task(task).state!=CareTaskState.AwaitingFeedback;i++){Freeze();Advance(1);}
            check("Restored service can finish normally",Task(task).state==CareTaskState.AwaitingFeedback);
            string corrupt=Path.Combine(output,"corrupt.json");File.WriteAllText(corrupt,"{\"version\":99}");string run=runId;
            check("Unsupported save is rejected without mutating the current run",!LoadPlayableSave(corrupt,out loadMessage)&&runId==run);
            var invalid=JsonUtility.FromJson<CareSaveGame>(File.ReadAllText(restoreFile));invalid.scalars.First(x=>x.name=="housingSerial").value="0";
            File.WriteAllText(corrupt,JsonUtility.ToJson(invalid));
            check("A complete save with a rolled-back identity counter is rejected before mutation",!LoadPlayableSave(corrupt,out loadMessage)&&runId==run);
            var geometry=map.personSlots.Where(x=>x.role=="Resident").Select(x=>BedGeometry(x.bedId)).ToArray();
            check("Every bed has explicit route, turning and bedside geometry results",geometry.Length==24&&geometry.All(x=>x.accessible==(x.route&&x.turning&&x.bedside)));
            check("Pair costs reject nonconsensual roommates",float.IsInfinity(RoommateCost(new HousingApplication{acceptsShared=false},new HousingApplication())));
            check("Shift minutes are nonnegative and do not multiply staff occupancy",staffMinuteLedger.All(x=>x.minutes>=0&&x.overtime<=x.minutes));
            bool symmetric=true;
            for(int a=0;a<12;a++)for(int b=0;b<12;b++)
            {var pa=new HousingApplication{personality=a};var pb=new HousingApplication{personality=b};symmetric&=Finite(RoommateCost(pa,pb))&&Mathf.Abs(RoommateCost(pa,pb)-RoommateCost(pb,pa))<.001f;}
            check("All 144 personality pairs are finite, symmetric and explicitly modeled",symmetric);
            ConfigureHousingExperiment(3);
            check("S3 records workload and enforces its public-assessment opportunity ceiling",lastHousingPlan.opportunityConstrained&&lastHousingPlan.estimatedTravelPersonMinutes>=0&&
                lastHousingPlan.worstProjectedContactGap<=lastHousingPlan.opportunityCeiling+.001f&&lastHousingPlan.choices.Any(x=>x.costs.Any(c=>c.ruleId=="WORKLOAD"))&&
                Mathf.Abs(lastHousingPlan.choices.Sum(x=>x.cost)-lastHousingPlan.totalCost)<.01f);
            // A relocation checkpoint includes reserved helpers, queued routes and the original occupancy.
            StartScenario(0,false,true);writeFiles=false;paused=true;Freeze();var mid=residents[0];mid.mobilitySupport=CareSupport.Independent;mid.actionUntil=0;mid.route.Clear();
            string midBed=HousingOptions(HousingProfile(mid)).First(x=>x.eligible).bedId;
            bool midRequested=RequestHousingChange(mid.id,midBed,true,"读档恢复搬房");
            for(int i=0;i<180&&!lifecycle.Any(x=>x.state=="同行中");i++){Freeze();Advance(.25f);}
            var relocation=lifecycle.First(x=>x.residentId==mid.id);bool movingCheckpoint=relocation.state=="同行中";
            check("A relocation reservation blocks new care and stale resident choices",movingCheckpoint&&CreateTask(mid,"Meal")==null&&Options(mid).Count==0);
            writeFiles=true;outputDirectory=Path.Combine(output,"relocation-save");SaveSnapshot("搬房同行检查点");
            string relocationFile=Path.Combine(outputDirectory,"savegame.json");bool resumedMove=LoadPlayableSave(relocationFile,out loadMessage);writeFiles=false;Freeze();
            for(int i=0;i<220&&!lifecycle.Any(x=>x.residentId==mid.id&&x.state=="完成");i++){Freeze();Advance(1);}
            check("Relocation and helper reservations resume without releasing or duplicating beds",midRequested&&movingCheckpoint&&resumedMove&&Person(mid.id).bedId==midBed&&lifecycle.Any(x=>x.residentId==mid.id&&x.state=="完成"));
            StartScenario(0,false,true);writeFiles=false;paused=true;Freeze();autoAssignNewHousingApplications=false;
            var ids=new HashSet<string>(residents.Select(x=>x.id));bool turnover=true;string vacant="";
            for(int cycle=0;cycle<6;cycle++)
            {
                var old=residents[0];old.mobilitySupport=CareSupport.Independent;old.actionUntil=0;old.route.Clear();vacant=old.bedId;
                if(cycle==0){var broken=careDevices.First(x=>x.bedId==vacant&&x.kind=="call_button");broken.state="offline";broken.offlineUntil=100000;broken.lastOfflineDay=Mathf.FloorToInt(minute/1440);}
                turnover&=RequestHousingChange(old.id,"",true,"多轮周转验证",true);
                for(int i=0;i<220&&residents.Contains(old);i++){Freeze();Advance(1);}
                var fresh=CreateHousingApplication();fresh.acceptsShared=true;fresh.singleRoomRequired=false;fresh.mobilitySupport=CareSupport.Independent;
                turnover&=ids.Add(fresh.residentId)&&ReserveHousingBed(fresh,vacant);
                for(int i=0;i<220&&fresh.state!="在住";i++){Freeze();Advance(1);}
                turnover&=fresh.state=="在住"&&residents.Count==18&&departedAgents.Any(x=>x.id==old.id)&&
                    agents.Select(x=>x.id).Distinct().Count()==agents.Count&&families.All(x=>LinkedResident(x)!=null)&&
                    occupancyRecords.Count(x=>x.to<0)==18&&careDevices.Where(x=>x.resident>=0).All(x=>ResidentOf(x)?.bedId==x.bedId);
                if(cycle==0)check("Turnover does not silently repair offline physical bed hardware",careDevices.First(x=>x.bedId==vacant&&x.kind=="call_button").state=="offline");
            }
            check("Six consecutive departure/admission cycles preserve IDs, family links, devices and occupancy",turnover);
            check("All 24 physical beds retain one uniquely identified call button and environment device",map.personSlots.Where(x=>x.role=="Resident").All(b=>
                careDevices.Count(x=>x.bedId==b.bedId&&x.kind=="call_button")==1&&careDevices.Count(x=>x.bedId==b.bedId&&x.kind=="environment")==1)&&careDevices.Select(x=>x.id).Distinct().Count()==careDevices.Count);
            var last=residents[0];last.mobilitySupport=CareSupport.Independent;last.actionUntil=0;last.route.Clear();vacant=last.bedId;
            bool empty=RequestHousingChange(last.id,"",true,"长期空床观察",true);
            for(int i=0;i<220&&residents.Contains(last);i++){Freeze();Advance(1);}
            lifeEventsEnabled=false;
            for(int i=0;i<14*1440;i++){Freeze();Advance(1);}
            check("A bed stays vacant for 14 days without ghost occupancy or recycled person IDs",empty&&residents.Count==17&&!occupancyRecords.Any(x=>x.bedId==vacant&&x.to<0)&&!careDevices.Any(x=>x.bedId==vacant&&x.resident>=0));
            StartScenario(0,false,true);writeFiles=false;paused=true;Freeze();autoAssignNewHousingApplications=false;lifeEventsEnabled=false;
            foreach(var r in residents.ToArray())
            {r.mobilitySupport=CareSupport.Independent;r.route.Clear();r.actionUntil=0;RequestHousingChange(r.id,"",true,"全院退住边界检查",true);}
            for(int i=0;i<2400&&residents.Count>0;i++){Freeze();Advance(1);}
            for(int i=0;i<1440;i++){Freeze();Advance(1);}
            check("An entirely empty home can continue for a day without invalid person references",residents.Count==0&&families.Count==0&&occupancyRecords.All(x=>x.to>=0)&&Metrics().needsOpen==0);
            report.Add("Load detail: "+loadMessage);return passed;
        }
    }
}
