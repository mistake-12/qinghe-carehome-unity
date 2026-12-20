using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    // Art is keyed by the stable agent ID, never by personality or job grade.
    public static class CareHomeVisuals
    {
        static readonly Dictionary<string,Sprite[]> cache=new Dictionary<string,Sprite[]>();
        public static void Invalidate(){cache.Clear();}
        public static Sprite[] Frames(string agentId)
        {
            if(string.IsNullOrEmpty(agentId))return null;
            if(cache.TryGetValue(agentId,out var frames))return frames;
            frames=Resources.LoadAll<Sprite>("CareHomeArt/Characters/"+agentId)
                .Where(x=>x.name.StartsWith(agentId+"_",StringComparison.Ordinal))
                .OrderBy(x=>x.name,StringComparer.Ordinal).ToArray();
            if(frames.Length!=20)frames=null;
            cache[agentId]=frames;
            return frames;
        }
        public static Sprite Portrait(string agentId)=>agentId=="D01"?Resources.Load<Sprite>("CareHomeArt/Icons/D01"):Frames(agentId)?[0];
        public static void SetDirection(CareAgent agent,Vector2 movement)
        {
            if(Mathf.Abs(movement.x)>Mathf.Abs(movement.y))agent.facingRow=movement.x<0?1:2;
            else if(movement.sqrMagnitude>.0001f)agent.facingRow=movement.y<0?0:3;
        }
        public static void Show(CareAgent agent,bool moving)
        {
            if(agent.artFrames==null||agent.renderer==null)return;
            int frame=moving?1+Mathf.FloorToInt(Time.realtimeSinceStartup*7)%4:0;
            var next=agent.artFrames[agent.facingRow*5+frame];
            if(agent.renderer.sprite!=next)agent.renderer.sprite=next;
        }
    }
}
