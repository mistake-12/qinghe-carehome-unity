using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    [Serializable] public sealed class CareRelation { public string otherId,kind; public float value; }
    public sealed partial class CareHomeSimulation
    {
        public readonly List<CareAgent> departedAgents=new List<CareAgent>();
        CareAgent Person(string id)=>agents.Concat(departedAgents).FirstOrDefault(x=>x.id==id);
        string ResidentId(int index)=>index>=0&&index<residents.Count?residents[index].id:"";
        CareAgent ResolveResident(ref string id,int legacy)
        {if(string.IsNullOrEmpty(id))id=ResidentId(legacy);return Person(id);}
        CareAgent ResidentOf(CareTask t)=>ResolveResident(ref t.residentId,t.resident);
        CareAgent ResidentOf(CareDevice t)=>ResolveResident(ref t.residentId,t.resident);
        CareAgent ResidentOf(CareSignal t)=>ResolveResident(ref t.residentId,t.resident);
        CareAgent ResidentOf(CareLifeEvent t)=>ResolveResident(ref t.residentId,t.resident);
        CareAgent LinkedResident(CareAgent t)=>ResolveResident(ref t.linkedResidentId,t.linkedResident);
        CareAgent MeetingFrom(CareMeeting t)=>ResolveResident(ref t.fromId,t.from);
        CareAgent MeetingTo(CareMeeting t)=>ResolveResident(ref t.toId,t.to);
        void CaptureStableReferences()
        {
            foreach(var a in residents)
            {
                if(FoundationEnabled)
                {
                    for(int i=0;i<Math.Min(a.friendship.Length,residents.Count);i++)if(!a.relations.Any(x=>x.kind=="friend"&&x.otherId==residents[i].id))a.relations.Add(new CareRelation{otherId=residents[i].id,kind="friend",value=a.friendship[i]});
                    for(int i=0;i<Math.Min(a.trust.Length,caregivers.Count);i++)if(!a.relations.Any(x=>x.kind=="trust"&&x.otherId==caregivers[i].id))a.relations.Add(new CareRelation{otherId=caregivers[i].id,kind="trust",value=a.trust[i]});
                    continue;
                }
                a.relations.RemoveAll(x=>x.kind=="friend"&&residents.Any(r=>r.id==x.otherId)||x.kind=="trust"&&caregivers.Any(c=>c.id==x.otherId));
                for(int i=0;i<Math.Min(a.friendship.Length,residents.Count);i++)a.relations.Add(new CareRelation{otherId=residents[i].id,kind="friend",value=a.friendship[i]});
                for(int i=0;i<Math.Min(a.trust.Length,caregivers.Count);i++)a.relations.Add(new CareRelation{otherId=caregivers[i].id,kind="trust",value=a.trust[i]});
            }
            foreach(var f in families)LinkedResident(f);
            foreach(var t in tasks){ResidentOf(t);if(string.IsNullOrEmpty(t.preferredCaregiverId)&&t.preferredCaregiver>=0&&t.preferredCaregiver<caregivers.Count)t.preferredCaregiverId=caregivers[t.preferredCaregiver].id;}
            foreach(var d in careDevices){var r=ResidentOf(d);if(r!=null&&string.IsNullOrEmpty(d.bedId))d.bedId=r.bedId;}
            foreach(var s in signals)ResidentOf(s);
            foreach(var m in meetings){MeetingFrom(m);MeetingTo(m);}
            foreach(var e in lifeEvents){ResidentOf(e);e.participantIds=e.participantIds.Where(id=>!residents.Any(r=>r.id==id)).Concat(e.participants.Select(ResidentId).Where(x=>x.Length>0)).Distinct().ToList();}
        }
        void RebuildIdentityProjections()
        {
            foreach(var a in residents)
            {
                a.friendship=residents.Select(r=>a.relations.FirstOrDefault(x=>x.kind=="friend"&&x.otherId==r.id)?.value??(a==r?0:20)).ToArray();
                a.trust=caregivers.Select(c=>a.relations.FirstOrDefault(x=>x.kind=="trust"&&x.otherId==c.id)?.value??45).ToArray();
            }
            foreach(var f in families)f.linkedResident=residents.FindIndex(x=>x.id==f.linkedResidentId);
            foreach(var t in tasks){t.resident=residents.FindIndex(x=>x.id==t.residentId);t.preferredCaregiver=caregivers.FindIndex(x=>x.id==t.preferredCaregiverId);}
            foreach(var d in careDevices)d.resident=residents.FindIndex(x=>x.id==d.residentId);
            foreach(var s in signals)s.resident=residents.FindIndex(x=>x.id==s.residentId);
            foreach(var m in meetings){m.from=residents.FindIndex(x=>x.id==m.fromId);m.to=residents.FindIndex(x=>x.id==m.toId);}
            foreach(var e in lifeEvents){e.resident=residents.FindIndex(x=>x.id==e.residentId);e.participants=e.participantIds.Select(id=>residents.FindIndex(x=>x.id==id)).Where(x=>x>=0).ToList();}
        }
        public void ReorderResidentsById()
        {CaptureStableReferences();residents.Sort((a,b)=>string.CompareOrdinal(a.id,b.id));RebuildIdentityProjections();}
        float NeedStop(CareNeedEpisode n)=>n.relieved>=0?n.relieved:n.censoredAt>=0?n.censoredAt:minute;
    }
}
