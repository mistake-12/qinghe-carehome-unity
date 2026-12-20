using System.Collections.Generic;
using System;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        readonly Dictionary<string,int[]> coverageCache=new Dictionary<string,int[]>();
        string coverageSourceSignature="";
        public int CoverageCalculationCount {get;private set;}
        bool ScheduledAt(CareAgent staff,int day,int clock)
        {
            day=(day%7+7)%7;int previous=(day+6)%7;
            return staff!=null&&staff.recruited&&weekShifts.Any(s=>s.published&&s.staffId==staff.id&&
                ((s.day==day&&clock>=s.start&&clock<s.end)||(s.day==previous&&s.end>1440&&clock<s.end-1440)));
        }
        public int[] PlannedCoverage(int day,int start,int end)
        {
            if(start<0||start>=1440||end<=start||end-start>1440)return new[]{0,0};
            day=(day%7+7)%7;
            string signature=string.Join(";",weekShifts.Select(x=>x.staffId+","+x.day+","+x.start+","+x.end+","+x.published))+"|"+
                string.Join(";",CareStaff().Select(x=>x.id+","+x.recruited+","+x.level+","+x.clinicalQualified+","+x.role));
            if(!string.Equals(signature,coverageSourceSignature,StringComparison.Ordinal))
            {coverageSourceSignature=signature;coverageCache.Clear();}
            string key=day+":"+start+":"+end;
            if(coverageCache.TryGetValue(key,out var cached))return (int[])cached.Clone();
            CoverageCalculationCount++;
            int origin=day*1440+start,finish=day*1440+end;
            var points=new HashSet<int>{origin};
            foreach(var shift in weekShifts.Where(x=>x.published))
                foreach(int boundary in new[]{shift.day*1440+shift.start,shift.day*1440+shift.end})
                    foreach(int offset in new[]{-10080,0,10080})
                        if(boundary+offset>origin&&boundary+offset<finish)points.Add(boundary+offset);
            int support=int.MaxValue,clinical=int.MaxValue;
            foreach(int point in points)
            {
                int d=(point/1440)%7,clock=point%1440;
                var scheduled=CareStaff().Where(x=>ScheduledAt(x,d,clock)).ToArray();
                support=Mathf.Min(support,scheduled.Count(x=>x.level>=2));
                clinical=Mathf.Min(clinical,scheduled.Count(x=>x.clinicalQualified&&(x.role==CareRole.Nurse||x.role==CareRole.CareLead)));
            }
            var counts=new[]{support,clinical};coverageCache[key]=counts;return (int[])counts.Clone();
        }
        void DrawCoverageDetails()
        {
            GUILayout.Label("各时段最低计划覆盖：协助级别≥2的照护人员 / 临床资格人员",headStyle);
            foreach(int start in new[]{360,840,1320})
            {
                GUILayout.BeginHorizontal();GUILayout.Label((start/60).ToString("00")+"时起8小时",textStyle,GUILayout.Width(185));
                for(int day=0;day<7;day++)
                {
                    var counts=PlannedCoverage(day,start,start+480);
                    GUILayout.Label(counts[0]+" / "+counts[1]+(counts[0]<2?" 协助缺口":"")+(counts[1]==0?" 临床空窗":""),smallStyle,GUILayout.Width(185));
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("按班次所有起止边界核对，含跨午夜和周日到周一；同一员工只计一次。计划覆盖未扣除活动、接送、疲劳和当前任务，实际可接单人数可能更低。两人是本游戏双人协助需求，不是法定配比。",smallStyle);
        }
    }
}
