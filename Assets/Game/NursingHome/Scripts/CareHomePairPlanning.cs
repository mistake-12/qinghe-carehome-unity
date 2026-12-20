using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public bool housingPairAware;
        public bool housingWorkloadAware,housingRandomized;
        public HousingBatchPlan lastHousingPlan;
        // Predictors use only posted schedules, assessed support and stated preferences.
        // Frequencies, weights and prototype time units remain assumptions requiring calibration.
        float PredictedTravelWork(HousingApplication a,HousingBedOption o)
        {
            float day=a.careTier==CareTier.C?tuning.roundDayC:a.careTier==CareTier.B?tuning.roundDayB:tuning.roundDayA;
            float night=a.careTier==CareTier.C?tuning.roundNightC:a.careTier==CareTier.B?tuning.roundNightB:tuning.roundNightA;
            int helpers=a.mobilitySupport==CareSupport.AssistTwo?2:a.mobilitySupport==CareSupport.AssistOne?1:0;
            return (960/day+480/night)*2*o.nurse/CareModelConstants.StaffPace+
                helpers*2*(o.dining+(Finite(o.cinema)?o.cinema*a.movieInterest/100f:0))/ResidentPace(a.mobilitySupport,a.stamina);
        }
        float PredictedContactGap(HousingApplication a,HousingBedOption o)
        {
            float round=a.careTier==CareTier.C?tuning.roundDayC:a.careTier==CareTier.B?tuning.roundDayB:tuning.roundDayA;
            bool gap=Enumerable.Range(0,7).Any(d=>new[]{360,840,1320}.Any(start=>PlannedCoverage(d,start,start+480)[0]==0));
            return round+2*o.nurse/CareModelConstants.StaffPace+(gap?1440:0);
        }
        HousingBatchPlan PairAwarePlan(Dictionary<string,List<HousingBedOption>> options)
        {
            var baseline=CareHousingMatching.Solve(options,housingPolicyVersion);
            var profiles=housingApplications.Where(x=>options.ContainsKey(x.id)).ToDictionary(x=>x.id,x=>x);
            foreach(var r in residents)if(options.ContainsKey(r.id))profiles[r.id]=HousingProfile(r);
            var rooms=map.personSlots.Where(x=>!string.IsNullOrEmpty(x.bedId)).ToDictionary(x=>x.bedId,x=>x.roomId);
            var pairs=new Dictionary<string,float>();
            foreach(var a in profiles)foreach(var b in profiles)pairs[a.Key+"|"+b.Key]=RoommateCost(a.Value,b.Value)*2;
            var existingCosts=new Dictionary<string,float>();
            foreach(var p in profiles)foreach(var room in rooms.Values.Distinct())
            {var occupant=residents.FirstOrDefault(x=>x.roomId==room&&!options.ContainsKey(x.id));existingCosts[p.Key+"|"+room]=occupant==null?0:RoommateCost(p.Value,HousingProfile(occupant))*2;}
            var work=new Dictionary<string,float>();var gaps=new Dictionary<string,float>();
            var protectedIds=new HashSet<string>(profiles.Where(p=>p.Value.communicationInitiative<45||p.Value.mobilitySupport>=CareSupport.AssistOne||p.Value.careTier==CareTier.C).Select(p=>p.Key));
            foreach(var p in options)foreach(var o in p.Value.Where(x=>x.eligible))
            {work[p.Key+"|"+o.bedId]=PredictedTravelWork(profiles[p.Key],o);gaps[p.Key+"|"+o.bedId]=PredictedContactGap(profiles[p.Key],o);}
            float Worst(List<HousingBatchChoice> choices)=>choices.Where(x=>protectedIds.Contains(x.applicationId)).Select(x=>gaps[x.applicationId+"|"+x.bedId]).DefaultIfEmpty(0).Max();
            float ceiling=Worst(baseline.choices);
            float Cost(List<HousingBatchChoice> choices,bool attach)
            {
                float worst=Worst(choices);if(worst>ceiling+.0001f)return float.PositiveInfinity;
                float total=choices.Sum(x=>x.cost);
                for(int i=0;i<choices.Count;i++)
                {
                    var c=choices[i];string room=rooms[c.bedId];float pair=existingCosts[c.applicationId+"|"+room];
                    for(int j=0;j<i;j++)if(rooms[choices[j].bedId]==room)pair+=pairs[c.applicationId+"|"+choices[j].applicationId];
                    total+=pair;
                    if(attach&&pair>0){c.cost+=pair;c.costs.Add(new HousingCostItem{ruleId="ROOMMATE",label="室友组合偏好代价",cost=pair});}
                }
                float opportunity=2*worst/120f;total+=opportunity;
                if(attach&&opportunity>0)
                {var c=choices.Where(x=>protectedIds.Contains(x.applicationId)).OrderByDescending(x=>gaps[x.applicationId+"|"+x.bedId]).First();c.cost+=opportunity;c.costs.Add(new HousingCostItem{ruleId="OPPORTUNITY",label="最不利评估组预计接触间隔",cost=opportunity});}
                return total;
            }
            var best=baseline.choices.Select(CopyChoice).ToList();float bestCost=Cost(best,false);int target=best.Count,nodes=0;
            // Start near the known feasible full matching. A raw DFS can exhaust its budget far from it.
            var legal=options.SelectMany(p=>p.Value.Where(o=>o.eligible).Select(o=>new{key=p.Key+"|"+o.bedId,option=o})).ToDictionary(x=>x.key,x=>x.option);
            for(int pass=0;pass<12;pass++)
            {
                bool improved=false;
                for(int i=0;i<best.Count;i++)
                    foreach(var option in options[best[i].applicationId].Where(o=>o.eligible))
                    {
                        if(option.bedId==best[i].bedId)continue;
                        int j=best.FindIndex(c=>c.bedId==option.bedId);
                        if(j>=0&&!legal.ContainsKey(best[j].applicationId+"|"+best[i].bedId))continue;
                        var proposal=best.Select(CopyChoice).ToList();string freed=proposal[i].bedId;
                        proposal[i].bedId=option.bedId;proposal[i].cost=option.score;proposal[i].costs=CareHousingMatching.CopyCosts(option.costs);
                        if(j>=0){var other=legal[proposal[j].applicationId+"|"+freed];proposal[j].bedId=freed;proposal[j].cost=other.score;proposal[j].costs=CareHousingMatching.CopyCosts(other.costs);}
                        float candidate=Cost(proposal,false);
                        if(candidate<bestCost-.0001f){bestCost=candidate;best=proposal;improved=true;}
                    }
                if(!improved)break;
            }
            var order=options.Keys.OrderBy(x=>options[x].Count(o=>o.eligible)).ThenBy(x=>x,StringComparer.Ordinal).ToArray();
            var current=new List<HousingBatchChoice>();var used=new HashSet<string>();bool complete=true;
            Action<int,float> visit=null;visit=(index,cost)=>
            {
                if(++nodes>50000){complete=false;return;}
                if(current.Count+order.Length-index<target)return;
                if(index==order.Length)
                {if(current.Count==target){float final=Cost(current,false);if(final<bestCost-.0001f){bestCost=final;best=current.Select(CopyChoice).ToList();}}return;}
                foreach(var o in options[order[index]].Where(x=>x.eligible).OrderBy(x=>x.score).ThenBy(x=>x.bedId))
                {
                    if(!used.Add(o.bedId))continue;
                    float added=o.score+existingCosts[order[index]+"|"+rooms[o.bedId]];
                    foreach(var c in current)if(rooms[c.bedId]==rooms[o.bedId])added+=pairs[order[index]+"|"+c.applicationId];
                    current.Add(new HousingBatchChoice{applicationId=order[index],bedId=o.bedId,cost=o.score,costs=CareHousingMatching.CopyCosts(o.costs)});
                    if(cost+added<bestCost+.0001f&&Worst(current)<=ceiling+.0001f)visit(index+1,cost+added);
                    current.RemoveAt(current.Count-1);used.Remove(o.bedId);if(!complete)break;
                }
                if(current.Count+order.Length-index-1>=target&&complete)visit(index+1,cost);
            };
            visit(0,0);baseline.choices=best;baseline.estimatedTravelPersonMinutes=best.Sum(x=>work[x.applicationId+"|"+x.bedId]);
            baseline.worstProjectedContactGap=Worst(best);baseline.opportunityCeiling=ceiling;baseline.opportunityConstrained=true;
            baseline.totalCost=Cost(best,true);baseline.pairAware=true;baseline.searchedNodes=nodes;baseline.searchComplete=complete;return baseline;
        }
        static HousingBatchChoice CopyChoice(HousingBatchChoice x)=>new HousingBatchChoice{applicationId=x.applicationId,bedId=x.bedId,cost=x.cost,costs=CareHousingMatching.CopyCosts(x.costs)};
    }
}
