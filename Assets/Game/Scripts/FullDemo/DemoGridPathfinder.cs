using System.Collections.Generic;
using UnityEngine;

namespace BattleCity
{
    // Small cached A* grid for the compact city. It reads only the existing map collider layer.
    public sealed class DemoGridPathfinder
    {
        const float Cell = 1f;
        const float Radius = .31f;
        const int Width = 112;
        const int Height = 80;
        static readonly Vector2 Origin = new Vector2(-56, -40);
        readonly Dictionary<int, bool> walkable = new Dictionary<int, bool>();
        readonly int wallMask;

        struct Node
        {
            public int index;
            public float f;
            public Node(int index, float f) { this.index=index; this.f=f; }
        }
        sealed class MinHeap
        {
            readonly List<Node> values=new List<Node>();
            public int Count=>values.Count;
            public void Push(Node value)
            {
                values.Add(value);int i=values.Count-1;while(i>0){int parent=(i-1)/2;if(values[parent].f<=values[i].f)break;Node swap=values[parent];values[parent]=values[i];values[i]=swap;i=parent;}
            }
            public Node Pop()
            {
                Node result=values[0];int last=values.Count-1;values[0]=values[last];values.RemoveAt(last);last--;
                int i=0;while(i<=last){int left=i*2+1,right=left+1;if(left>last)break;int child=right<=last&&values[right].f<values[left].f?right:left;if(values[i].f<=values[child].f)break;Node swap=values[i];values[i]=values[child];values[child]=swap;i=child;}return result;
            }
        }

        public DemoGridPathfinder(int wallLayer) { wallMask = 1 << wallLayer; }

        public List<Vector2> FindPath(Vector2 start, Vector2 goal)
        {
            int startIndex = NearestWalkable(ToIndex(start));
            int goalIndex = NearestWalkable(ToIndex(goal));
            var result = new List<Vector2>();
            if (startIndex < 0 || goalIndex < 0) return result;
            if (startIndex == goalIndex) { result.Add(goal); return result; }

            var open = new MinHeap();open.Push(new Node(startIndex, Heuristic(startIndex, goalIndex)));
            var closed = new HashSet<int>();
            var cameFrom = new Dictionary<int, int>();
            var cost = new Dictionary<int, float> { [startIndex] = 0 };
            int closest=startIndex;float closestDistance=Heuristic(startIndex,goalIndex);
            int examined = 0;
            while (open.Count > 0 && examined++ < 12000)
            {
                int current=open.Pop().index;
                if (!closed.Add(current)) continue;
                float remaining=Heuristic(current,goalIndex);
                if(remaining<closestDistance){closest=current;closestDistance=remaining;}
                if (current == goalIndex) return Build(cameFrom,current,goal);
                int cx=current%Width, cy=current/Width;
                for(int oy=-1;oy<=1;oy++)for(int ox=-1;ox<=1;ox++)
                {
                    if(ox==0&&oy==0)continue;int nx=cx+ox,ny=cy+oy;if(nx<0||ny<0||nx>=Width||ny>=Height)continue;
                    int next=ny*Width+nx;if(closed.Contains(next)||!IsWalkable(next))continue;
                    if(ox!=0&&oy!=0&&(!IsWalkable(cy*Width+nx)||!IsWalkable(ny*Width+cx)))continue;
                    float nextCost=cost[current]+(ox==0||oy==0?1f:1.4142f);
                    if(cost.TryGetValue(next,out float old)&&nextCost>=old)continue;
                    cost[next]=nextCost;cameFrom[next]=current;open.Push(new Node(next,nextCost+Heuristic(next,goalIndex)));
                }
            }
            // The destination can sit in a disconnected block. Stay on the reachable side
            // so the controller can report a failed plan instead of walking into a wall.
            return closest==startIndex?result:Build(cameFrom,closest,CellCenter(closest));
        }

        List<Vector2> Build(Dictionary<int,int> cameFrom,int current,Vector2 exactGoal)
        {
            var reversed=new List<Vector2>{CellCenter(current)};
            while(cameFrom.TryGetValue(current,out int previous)){current=previous;reversed.Add(CellCenter(current));}
            reversed.Reverse();var compressed=new List<Vector2>();Vector2 lastDirection=Vector2.zero;
            for(int i=1;i<reversed.Count;i++)
            {
                Vector2 direction=(reversed[i]-reversed[i-1]).normalized;
                if(i>1&&Vector2.Dot(direction,lastDirection)>.999f)compressed[compressed.Count-1]=reversed[i];else compressed.Add(reversed[i]);
                lastDirection=direction;
            }
            Vector2 last=compressed.Count>0?compressed[compressed.Count-1]:reversed[reversed.Count-1];
            Vector2 lastLeg=exactGoal-last;
            bool exactWalkable=!Physics2D.OverlapCircle(exactGoal,Radius,wallMask)&&
                (lastLeg.sqrMagnitude<.0001f||!Physics2D.CircleCast(last,Radius,lastLeg.normalized,lastLeg.magnitude,wallMask).collider);
            if(exactWalkable&&(compressed.Count==0||Vector2.Distance(compressed[compressed.Count-1],exactGoal)>.2f))compressed.Add(exactGoal);
            return compressed;
        }

        int NearestWalkable(int index)
        {
            if(index>=0&&IsWalkable(index))return index;int x=Mathf.Clamp(index%Width,0,Width-1),y=Mathf.Clamp(index/Width,0,Height-1);
            for(int radius=1;radius<8;radius++)for(int oy=-radius;oy<=radius;oy++)for(int ox=-radius;ox<=radius;ox++)
            {if(Mathf.Abs(ox)!=radius&&Mathf.Abs(oy)!=radius)continue;int nx=x+ox,ny=y+oy;if(nx<0||ny<0||nx>=Width||ny>=Height)continue;int candidate=ny*Width+nx;if(IsWalkable(candidate))return candidate;}
            return -1;
        }
        bool IsWalkable(int index)
        {
            if(walkable.TryGetValue(index,out bool value))return value;
            value=!Physics2D.OverlapCircle(CellCenter(index),Radius,wallMask);walkable[index]=value;return value;
        }
        static int ToIndex(Vector2 point){int x=Mathf.Clamp(Mathf.FloorToInt((point.x-Origin.x)/Cell),0,Width-1);int y=Mathf.Clamp(Mathf.FloorToInt((point.y-Origin.y)/Cell),0,Height-1);return y*Width+x;}
        static Vector2 CellCenter(int index)=>Origin+new Vector2(index%Width+.5f,index/Width+.5f)*Cell;
        static float Heuristic(int a,int b){int ax=a%Width,ay=a/Width,bx=b%Width,by=b/Width;int dx=Mathf.Abs(ax-bx),dy=Mathf.Abs(ay-by);return Mathf.Max(dx,dy)+.4142f*Mathf.Min(dx,dy);}
    }
}
