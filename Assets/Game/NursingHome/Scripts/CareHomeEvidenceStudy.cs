using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeStandaloneCheck
    {
        IEnumerator EvidenceStudy(CareHomeSimulation sim,string output)
        {
            // Public aggregate benchmark, not institution-level validation or per-task calibration.
            var calibration=new StringBuilder("split,seed,service_scale,direct_share,target_share,absolute_residual\n");
            float bestScale=1,bestResidual=float.MaxValue;
            foreach(float scale in new[]{.5f,1f,1.5f,2f})
            {
                sim.writeFiles=false;sim.housingPairAware=false;sim.studyPopulation=18;sim.seed=260940;sim.calibratedServiceScale=scale;sim.StartScenario(0,false,true);sim.ConfigureHousingExperiment(1);
                for(int i=0;i<480;i++){sim.Advance(1);if(i%240==0)yield return null;}
                float share=sim.DayCarerDirectShare(),residual=Mathf.Abs(share-.45f);
                calibration.AppendLine("training,260940,"+Num(scale)+","+Num(share)+",0.45,"+Num(residual));
                if(residual<bestResidual){bestResidual=residual;bestScale=scale;}
            }
            sim.seed=260941;sim.calibratedServiceScale=bestScale;sim.StartScenario(0,false,true);sim.ConfigureHousingExperiment(1);
            for(int i=0;i<480;i++){sim.Advance(1);if(i%240==0)yield return null;}
            float holdout=sim.DayCarerDirectShare();
            calibration.AppendLine("holdout,260941,"+Num(bestScale)+","+Num(holdout)+",0.45,"+Num(Mathf.Abs(holdout-.45f)));
            File.WriteAllText(Path.Combine(output,"public-benchmark-calibration.csv"),calibration.ToString(),new UTF8Encoding(true));
            File.WriteAllText(Path.Combine(output,"calibration-status.txt"),
                "Public aggregate benchmark: Qian et al. 2014, doi:10.1071/AH13161; about 45% daytime direct care in two Australian high-care facilities.\n"+
                "Exploratory service scale="+Num(bestScale)+"; training residual="+Num(bestResidual)+"; holdout residual="+Num(Mathf.Abs(holdout-.45f))+".\n"+
                "Not institution-level validation or per-task calibration. Policy comparisons and default play keep service scale=1.\n");
            var summary=new StringBuilder("seed,strategy,initial_population,occupancy,minutes,residents,open_needs,unmet_need_minutes,completed_activities,resident_travel,staff_travel,staff_moving_minutes,direct_share,roommate_conflicts,noise_awakenings,api_requests\n");
            bool original=Array.IndexOf(Environment.GetCommandLineArgs(),"--carehome-original-policies-study")>=0;
            bool refresh=Array.IndexOf(Environment.GetCommandLineArgs(),"--carehome-s3-refresh")>=0;
            int completed=0;
            string summaryPath=Path.Combine(output,"paired-housing-summary.csv");
            if(refresh&&File.Exists(summaryPath))
            {var kept=File.ReadAllLines(summaryPath).Skip(1).Where(x=>!string.IsNullOrWhiteSpace(x)&&x.Split(',')[1]!="S3").ToArray();foreach(var line in kept)summary.AppendLine(line);completed=kept.Length;}
            foreach(int days in new[]{7,28})foreach(int population in new[]{12,18,24})foreach(int studySeed in new[]{260930,260931,260932,260933})
                for(int strategy=0;strategy<4;strategy++)
                {
                    if(days==28&&(population!=18||studySeed!=260930))continue;
                    if(refresh&&strategy!=3)continue;
                    sim.writeFiles=false;sim.housingPairAware=sim.housingRandomized=sim.housingWorkloadAware=false;sim.seed=studySeed;sim.studyPopulation=population;sim.calibratedServiceScale=1;sim.StartScenario(0,false,true);sim.paused=true;
                    if(original)sim.ConfigureOriginalHousingExperiment(strategy);else sim.ConfigureHousingExperiment(strategy);
                    string folder=Path.Combine(output,"days-"+days+"-N"+population+"-seed-"+studySeed+"-S"+strategy);Directory.CreateDirectory(folder);
                    var profiles=new StringBuilder("id,care_tier,mobility,personality,stamina,interest,privacy,communication,bedtime,wake_hour,noise_tolerance,phone_volume,hunger,hygiene,loneliness\n");
                    foreach(var r in sim.residents)profiles.AppendLine(string.Join(",",new[]{r.id,r.careTier.ToString(),r.mobilitySupport.ToString(),r.personality.ToString(),
                        Num(r.stamina),Num(r.movieInterest),Num(r.privacyNeed),Num(r.communicationInitiative),Num(r.bedtime),Num(r.wakeHour),Num(r.noiseTolerance),Num(r.phoneVolume),
                        r.hunger.ToString("R",CultureInfo.InvariantCulture),r.hygiene.ToString("R",CultureInfo.InvariantCulture),r.loneliness.ToString("R",CultureInfo.InvariantCulture)}));
                    File.WriteAllText(Path.Combine(folder,"initial-profiles.csv"),profiles.ToString(),new UTF8Encoding(true));
                    File.WriteAllText(Path.Combine(folder,"initial-shifts.json"),JsonUtility.ToJson(new ShiftManifest{shifts=sim.weekShifts}),Encoding.UTF8);
                    int duration=days*1440;
                    for(int i=0;i<duration;i++)
                    {sim.Advance(1);if(i%240==0)yield return null;}
                    sim.outputDirectory=folder;sim.writeFiles=true;sim.SaveSnapshot(days+"日配对分房实验结束");sim.writeFiles=false;
                    var m=sim.Metrics();
                    summary.AppendLine(string.Join(",",new[]{studySeed.ToString(),"S"+strategy,population.ToString(),Num(population/24f),duration.ToString(),sim.residents.Count.ToString(),m.needsOpen.ToString(),
                        m.unmetNeedMinutes.ToString("F3",CultureInfo.InvariantCulture),m.activitiesCompleted.ToString(),
                        sim.residents.Sum(x=>x.travelledDistance).ToString("F3",CultureInfo.InvariantCulture),
                        sim.agents.Where(x=>x.role==CareRole.Caregiver||x.role==CareRole.Nurse||x.role==CareRole.CareLead).Sum(x=>x.travelledDistance).ToString("F3",CultureInfo.InvariantCulture),
                        sim.agents.Where(x=>x.role==CareRole.Caregiver||x.role==CareRole.Nurse||x.role==CareRole.CareLead).Sum(x=>x.movingMinutes).ToString("F3",CultureInfo.InvariantCulture),
                        Num(sim.DayCarerDirectShare()),sim.roommateConflicts.Count.ToString(),Num(sim.residents.Sum(x=>x.nightAwakenings)),sim.ai.Requests.ToString()}));
                    File.WriteAllText(Path.Combine(output,"paired-housing-summary.csv"),summary.ToString(),new UTF8Encoding(true));
                    File.WriteAllText(Path.Combine(output,"progress.txt"),"Completed "+(++completed)+" / 52: days="+days+" population="+population+" seed="+studySeed+" S"+strategy);
                }
            sim.studyPopulation=18;sim.calibratedServiceScale=1;sim.housingRandomized=sim.housingWorkloadAware=false;
            File.WriteAllText(Path.Combine(output,"policy-definitions.txt"),original?
                "Original 2026-10-21 family. S0=current canonical layout; S1=seeded random edge-cost feasible matching (not uniform sampling); S2=assessed travel workload plus stated privacy; S3=workload, roommate preferences, and a public-assessment opportunity ceiling.\n":
                "Incremental family. S0=privacy-only; S1=care proximity; S2=care + cinema preference; S3=workload, roommate preferences, opportunity ceiling.\n");
            File.WriteAllText(Path.Combine(output,"StudyValidation.txt"),"Completed "+completed+" paired runs: 4 policies, 50/75/100% initial occupancy, 4 seeds x 7 days; central 28-day checks.\nPolicy family: "+(original?"original":"incremental")+"\nRuntime errors: "+errors.Count+"\nAPI requests: "+sim.ai.Requests+"\n");
        }
        static string Num(float n)=>n.ToString("F5",CultureInfo.InvariantCulture);
        [System.Serializable] sealed class ShiftManifest{public System.Collections.Generic.List<CareShift> shifts;}
    }
    public sealed partial class CareHomeSimulation
    {
        public float DayCarerDirectShare()
        {
            var ids=caregivers.Where(x=>!x.nightShift).Select(x=>x.id).ToArray();var rows=staffMinuteLedger.Where(x=>ids.Contains(x.staffId)).ToArray();
            float total=rows.Sum(x=>x.minutes);return total<=0?0:rows.Where(x=>x.phase=="直接照护").Sum(x=>x.minutes)/total;
        }
    }
}
