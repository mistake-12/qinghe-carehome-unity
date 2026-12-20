using System.Collections.Generic;
using UnityEngine;

namespace CareHome
{
    // Static floor navigation. People do not act as walls; task ownership is reserved separately.
    public sealed class CareHomeNavigation
    {
        const int Width=198, Height=142;
        const float Cell=.5f;
        readonly float Radius;
        readonly Vector2 origin=new Vector2(-49.5f,-35.5f);
        readonly bool[] open=new bool[Width*Height];
        readonly int[] visited=new int[Width*Height], previous=new int[Width*Height], queue=new int[Width*Height];
        int stamp;
        public CareHomeNavigation(float radius=.36f)
        {
            Radius=radius;
            Physics2D.SyncTransforms();
            for(int i=0;i<open.Length;i++)open[i]=!Physics2D.OverlapCircle(Point(i),Radius,1<<8);
        }
        int Index(Vector2 p)
        {
            int x=Mathf.FloorToInt((p.x-origin.x)/Cell),y=Mathf.FloorToInt((p.y-origin.y)/Cell);
            return x<0||x>=Width||y<0||y>=Height?-1:y*Width+x;
        }
        Vector2 Point(int i)=>origin+new Vector2(i%Width+.5f,i/Width+.5f)*Cell;
        public bool Walkable(Vector2 point)
        { int i=Index(point);return i>=0&&open[i]&&!Physics2D.OverlapCircle(point,Radius,1<<8); }
        public bool Find(Vector2 from,Vector2 to,Queue<Vector2> route)
        {
            route.Clear();int start=Index(from),end=Index(to);
            if(start<0||end<0||!open[start]||!open[end]||!Walkable(to))return false;
            stamp++;int read=0,write=0;queue[write++]=start;visited[start]=stamp;previous[start]=-1;
            while(read<write&&visited[end]!=stamp)
            {
                int i=queue[read++],x=i%Width,y=i/Width;
                if(x>0)Visit(i-1,i,ref write);if(x+1<Width)Visit(i+1,i,ref write);
                if(y>0)Visit(i-Width,i,ref write);if(y+1<Height)Visit(i+Width,i,ref write);
            }
            if(visited[end]!=stamp)return false;
            var reverse=new List<Vector2>();
            for(int i=end;i!=start;i=previous[i])reverse.Add(Point(i));
            for(int i=reverse.Count-1;i>=0;i--)route.Enqueue(reverse[i]);
            route.Enqueue(to);return true;
        }
        public float Distance(Vector2 from,Vector2 to)
        {
            var route=new Queue<Vector2>();
            if(!Find(from,to,route))return float.PositiveInfinity;
            float distance=0;Vector2 previous=from;
            foreach(var point in route){distance+=Vector2.Distance(previous,point);previous=point;}
            return distance;
        }
        void Visit(int i,int parent,ref int write)
        { if(!open[i]||visited[i]==stamp)return;visited[i]=stamp;previous[i]=parent;queue[write++]=i; }
    }
}
