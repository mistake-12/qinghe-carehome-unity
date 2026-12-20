using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        static string CsvCell(string text)=>"\""+(text??"").Replace("\"","\"\"")+"\"";
        static string SpatialNumber(float value)=>value.ToString("F3",CultureInfo.InvariantCulture);
        void WriteSpatialReports()
        {
            if(!housingOperations)return;
            if(lastHousingPlan!=null)File.WriteAllText(Path.Combine(outputDirectory,"initial-assignment-plan.json"),JsonUtility.ToJson(lastHousingPlan,true),new UTF8Encoding(true));
            var csv=new StringBuilder("resident_id,care_tier,mobility_support,bed_id,travel_map_units,moving_minutes,need_episodes,open_needs,rechecks,observed_unmet_minutes,completed_activities\n");
            foreach(var resident in residents)
            {
                var needs=needEpisodes.Where(x=>x.residentId==resident.id).ToArray();
                float unmet=needs.Sum(x=>Math.Max(0,NeedStop(x)-x.emerged));
                csv.AppendLine(string.Join(",",new[]{CsvCell(resident.id),resident.careTier.ToString(),resident.mobilitySupport.ToString(),
                    CsvCell(resident.bedId),SpatialNumber(resident.travelledDistance),SpatialNumber(resident.movingMinutes),needs.Length.ToString(),
                    needs.Count(x=>x.relieved<0&&x.censoredAt<0).ToString(),needs.Count(x=>x.awaitingResolution).ToString(),SpatialNumber(unmet),
                    weekActivities.Count(x=>x.completed.Contains(resident.id)).ToString()}));
            }
            File.WriteAllText(Path.Combine(outputDirectory,"resident-spatial-outcomes.csv"),csv.ToString(),new UTF8Encoding(true));
            csv=new StringBuilder("dimension,group,residents,travel_map_units,moving_minutes,need_episodes,open_needs,observed_unmet_minutes,worst_person_unmet_minutes\n");
            foreach(string dimension in new[]{"care_tier","mobility_support"})
                foreach(var group in residents.GroupBy(x=>dimension=="care_tier"?x.careTier.ToString():x.mobilitySupport.ToString()))
                {
                    var times=group.Select(r=>needEpisodes.Where(x=>x.residentId==r.id).Sum(x=>Math.Max(0,NeedStop(x)-x.emerged))).ToArray();
                    var ids=group.Select(x=>x.id).ToArray();var needs=needEpisodes.Where(x=>ids.Contains(x.residentId)).ToArray();
                    csv.AppendLine(string.Join(",",new[]{dimension,CsvCell(group.Key),group.Count().ToString(),SpatialNumber(group.Sum(x=>x.travelledDistance)),
                        SpatialNumber(group.Sum(x=>x.movingMinutes)),needs.Length.ToString(),needs.Count(x=>x.relieved<0&&x.censoredAt<0).ToString(),SpatialNumber(times.Sum()),SpatialNumber(times.Max())}));
                }
            File.WriteAllText(Path.Combine(outputDirectory,"spatial-groups.csv"),csv.ToString(),new UTF8Encoding(true));
            csv=new StringBuilder("staff_id,role,travel_map_units,moving_minutes\n");
            foreach(var staff in CareStaff())csv.AppendLine(string.Join(",",new[]{CsvCell(staff.id),staff.role.ToString(),SpatialNumber(staff.travelledDistance),SpatialNumber(staff.movingMinutes)}));
            File.WriteAllText(Path.Combine(outputDirectory,"staff-travel.csv"),csv.ToString(),new UTF8Encoding(true));
            csv=new StringBuilder("staff_id,day,phase,person_minutes,overtime_subset_minutes\n");
            foreach(var row in staffMinuteLedger)csv.AppendLine(string.Join(",",new[]{CsvCell(row.staffId),row.day.ToString(),CsvCell(row.phase),SpatialNumber(row.minutes),SpatialNumber(row.overtime)}));
            File.WriteAllText(Path.Combine(outputDirectory,"staff-all-shift-minutes.csv"),csv.ToString(),new UTF8Encoding(true));
            csv=new StringBuilder("bed_id,metres_per_map_unit,route,turning,bedside,accessible,real_dimensions_verified\n");
            foreach(var bed in map.personSlots.Where(x=>x.role=="Resident"))
            {var g=BedGeometry(bed.bedId);csv.AppendLine(string.Join(",",new[]{CsvCell(bed.bedId),SpatialNumber(metresPerMapUnit),g.route.ToString(),g.turning.ToString(),g.bedside.ToString(),g.accessible.ToString(),"false"}));}
            File.WriteAllText(Path.Combine(outputDirectory,"bed-geometry.csv"),csv.ToString(),new UTF8Encoding(true));
            File.WriteAllText(Path.Combine(outputDirectory,"environment.json"),JsonUtility.ToJson(new EnvironmentExport{rooms=roomEnvironment,conflicts=roommateConflicts},true),new UTF8Encoding(true));
        }
        [Serializable] sealed class EnvironmentExport{public System.Collections.Generic.List<CareRoomEnvironment> rooms;public System.Collections.Generic.List<CareRoommateConflict> conflicts;}
    }
}
