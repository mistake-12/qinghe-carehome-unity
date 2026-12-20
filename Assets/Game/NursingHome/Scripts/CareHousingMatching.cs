using System;
using System.Collections.Generic;
using System.Linq;

namespace CareHome
{
    // Maximum-cardinality, minimum-cost bipartite matching. Scores are policy costs,
    // not measured health effects. Consent is checked before edges are constructed.
    public static class CareHousingMatching
    {
        public static List<HousingCostItem> CopyCosts(IEnumerable<HousingCostItem> costs)=>costs.Select(x=>new HousingCostItem{
            ruleId=x.ruleId,label=x.label,cost=x.cost,distance=x.distance,reachable=x.reachable}).ToList();
        sealed class Edge
        {
            public int to,reverse,capacity;
            public double cost;
            public string application,bed;
        }
        public static HousingBatchPlan Solve(IDictionary<string,List<HousingBedOption>> options,int version)
        {
            var result=new HousingBatchPlan{policyVersion=version,waiting=options.Count,
                signature=string.Join("|",options.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>x.Key+":"+
                    string.Join(",",x.Value.Where(v=>v.eligible).OrderBy(v=>v.bedId,StringComparer.Ordinal)
                        .Select(v=>v.bedId+"="+v.score.ToString("R",System.Globalization.CultureInfo.InvariantCulture)))))};
            var people=options.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            var beds=options.Values.SelectMany(x=>x).Where(x=>x.eligible).Select(x=>x.bedId)
                .Distinct().OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            int sink=1+people.Length+beds.Length,n=sink+1;
            var graph=Enumerable.Range(0,n).Select(_=>new List<Edge>()).ToArray();
            Action<int,int,double,string,string> add=(from,to,cost,person,bed)=>
            {
                var forward=new Edge{to=to,reverse=graph[to].Count,capacity=1,cost=cost,application=person,bed=bed};
                var reverse=new Edge{to=from,reverse=graph[from].Count,capacity=0,cost=-cost};
                graph[from].Add(forward);graph[to].Add(reverse);
            };
            for(int i=0;i<people.Length;i++)
            {
                add(0,1+i,0,null,null);
                foreach(var option in options[people[i]].Where(x=>x.eligible).OrderBy(x=>x.bedId,StringComparer.Ordinal))
                {
                    if(float.IsNaN(option.score)||float.IsInfinity(option.score))continue;
                    add(1+i,1+people.Length+Array.IndexOf(beds,option.bedId),option.score,people[i],option.bedId);
                }
            }
            for(int i=0;i<beds.Length;i++)add(1+people.Length+i,sink,0,null,null);
            while(true)
            {
                var distance=Enumerable.Repeat(double.PositiveInfinity,n).ToArray();
                var parent=Enumerable.Repeat(-1,n).ToArray();var edgeIndex=new int[n];distance[0]=0;
                for(int pass=0;pass<n-1;pass++)
                {
                    bool changed=false;
                    for(int from=0;from<n;from++)
                        for(int j=0;j<graph[from].Count;j++)
                        {
                            var edge=graph[from][j];double next=distance[from]+edge.cost;
                            if(edge.capacity==0||next>=distance[edge.to]-1e-9)continue;
                            distance[edge.to]=next;parent[edge.to]=from;edgeIndex[edge.to]=j;changed=true;
                        }
                    if(!changed)break;
                }
                if(parent[sink]<0)break;
                for(int to=sink;to!=0;to=parent[to])
                {var edge=graph[parent[to]][edgeIndex[to]];edge.capacity--;graph[to][edge.reverse].capacity++;}
            }
            foreach(var row in graph)
                foreach(var edge in row.Where(x=>x.application!=null&&x.capacity==0))
                {result.choices.Add(new HousingBatchChoice{applicationId=edge.application,bedId=edge.bed,cost=(float)edge.cost,
                    costs=CopyCosts(options[edge.application].First(x=>x.bedId==edge.bed).costs)});result.totalCost+=(float)edge.cost;}
            return result;
        }
    }
}
