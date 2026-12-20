using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    [Serializable] public sealed class CareLifecycleEvent
    {
        public string id,residentId,kind,targetBedId="",state="等待安排",reason,detail="";
        public bool consent;
        public float created,completed=-1,reviewAt=-1;
        public List<string> staffIds=new List<string>();
    }
    public sealed partial class CareHomeSimulation
    {
        public readonly List<CareLifecycleEvent> lifecycle=new List<CareLifecycleEvent>();
        bool LifecycleReserved(CareAgent r)=>r!=null&&lifecycle.Any(x=>x.residentId==r.id&&(x.state=="接人中"||x.state=="同行中"));
        public bool RequestHousingChange(string residentId,string targetBedId,bool consent,string reason,bool discharge=false)
        {
            var r=residents.FirstOrDefault(x=>x.id==residentId);
            if(!housingOperations||r==null||!consent||string.IsNullOrWhiteSpace(reason)||
                lifecycle.Any(x=>x.residentId==residentId&&x.state!="完成"&&x.state!="取消"))return false;
            if(!discharge&&!HousingOptions(HousingProfile(r)).Any(x=>x.bedId==targetBedId&&x.eligible))return false;
            CaptureStableReferences();
            var e=new CareLifecycleEvent{id="L"+Guid.NewGuid().ToString("N"),residentId=residentId,
                kind=discharge?"退住/转出":"搬房",targetBedId=discharge?"":targetBedId,consent=true,reason=reason,created=minute};
            lifecycle.Add(e);
            foreach(var f in families.Where(x=>LinkedResident(x)==r)){f.Remember(Clock+" 收到住宅变更告知："+e.kind+"；原因："+reason);Event(f,"住宅变更告知",r.name+"已表达同意，已告知安排与后续复核");}
            Event(r,e.kind+"申请","本人已同意；已向关联家属记录告知："+reason+"；等待现有照护/探访结束");
            Intervention(e.kind,residentId+" → "+(discharge?"离院":targetBedId));SaveSnapshot("住宅变更申请");return true;
        }
        bool LifecycleBusy(CareAgent r)=>ConversationReserved(r)||r.taskId>=0||r.route.Count>0||r.actionUntil>minute||
            tasks.Any(x=>x.residentId==r.id&&x.state==CareTaskState.AwaitingFeedback)||
            families.Any(x=>LinkedResident(x)==r&&x.visiting)||contacts.Any(x=>x.residentId==r.id&&x.state=="进行中");
        void ReleaseLifecycleStaff(CareLifecycleEvent e)
        {
            foreach(var h in agents.Where(x=>e.staffIds.Contains(x.id)))
                if(h.v2EscortSessionId==e.id){h.v2EscortSessionId="";h.route.Clear();h.actionUntil=0;h.arrivalAction="";h.nextDecision=minute+2;}
            e.staffIds.Clear();
        }
        void AdvanceLifecycle()
        {
            foreach(var e in lifecycle.Where(x=>x.state!="完成"&&x.state!="取消").ToArray())
            {
                var r=residents.FirstOrDefault(x=>x.id==e.residentId);if(r==null){ReleaseLifecycleStaff(e);e.state="取消";continue;}
                if(e.state=="等待安排")
                {
                    if(LifecycleBusy(r)){e.detail="等待本人现有任务、休息或探访结束";continue;}
                    LeaveMeeting(r,"准备住宅变更");int count=r.mobilitySupport==CareSupport.AssistTwo?2:1;
                    var staff=CareStaff().Where(x=>StaffOnDuty(x)&&x.level>=2&&x.taskId<0&&!V2Reserved(x)&&x.route.Count==0&&x.actionUntil<=minute)
                        .OrderBy(x=>navigation.Distance(x.position,r.position)).Take(count).ToArray();
                    if(staff.Length<count){e.detail="等待"+count+"名合格人员安顿";continue;}
                    if(staff.Any(x=>!navigation.Find(x.position,r.position,new Queue<Vector2>())))continue;
                    foreach(var h in staff){Walk(h,r.position,"住宅变更接人",0);h.v2EscortSessionId=e.id;InvalidateDecision(h);e.staffIds.Add(h.id);}
                    r.nextDecision=float.MaxValue;e.state="接人中";
                }
                var helpers=e.staffIds.Select(Person).Where(x=>x!=null).ToArray();
                if(helpers.Length!=e.staffIds.Count||helpers.Any(x=>x.v2EscortSessionId!=e.id))
                {ReleaseLifecycleStaff(e);r.route.Clear();r.actionUntil=0;r.nextDecision=minute+2;e.state="等待安排";continue;}
                Vector2 destination=e.kind=="搬房"?map.personSlots.First(x=>x.bedId==e.targetBedId).position:map.staffArrival;
                if(e.state=="接人中"&&helpers.All(x=>x.route.Count==0&&Vector2.Distance(x.position,r.position)<1.7f))
                {
                    if(!(r.usesWheelchair?WheelchairNavigation():navigation).Find(r.position,destination,new Queue<Vector2>())){e.detail="目标路线不可达";ReleaseLifecycleStaff(e);e.state="等待安排";continue;}
                    if(!Walk(r,destination,e.kind+"同行",0)){ReleaseLifecycleStaff(e);r.nextDecision=minute+2;e.state="等待安排";continue;}
                    foreach(var h in helpers){h.route=new Queue<Vector2>(r.route);h.destination=destination;h.arrivalAction=e.kind+"同行";h.actionMinutes=0;h.actionUntil=0;}e.state="同行中";
                }
                if(e.state=="同行中"&&r.route.Count==0&&helpers.All(x=>x.route.Count==0)&&Vector2.Distance(r.position,destination)<1)
                {
                    if(e.kind=="搬房")FinishRelocation(e,r);else FinishDeparture(e,r);
                    ReleaseLifecycleStaff(e);e.state="完成";e.completed=minute;SaveSnapshot(e.kind+"完成");
                    if(e.kind!="搬房"&&autoAssignNewHousingApplications)ApplyHousingBatch(PreviewHousingBatch());
                }
            }
            foreach(var e in lifecycle.Where(x=>x.kind=="搬房"&&x.state=="完成"&&x.reviewAt>=0&&minute>=x.reviewAt).ToArray())
            {e.reviewAt=-1;var r=Person(e.residentId);if(r!=null){r.worry=Mathf.Min(100,r.worry+2);Event(r,"搬后复核","已安排复核新房、室友与熟悉环境；不自动视为满意");}}
        }
        void FinishRelocation(CareLifecycleEvent e,CareAgent r)
        {
            foreach(var o in occupancyRecords.Where(x=>x.residentId==r.id&&x.to<0))o.to=minute;
            var bed=map.personSlots.First(x=>x.bedId==e.targetBedId);r.roomId=bed.roomId;r.bedId=bed.bedId;
            occupancyRecords.Add(new CareOccupancyRecord{residentId=r.id,roomId=r.roomId,bedId=r.bedId,from=minute,source="本人同意搬房",reason=e.reason,policyVersion=housingPolicyVersion});
            roomPlacements.RemoveAll(x=>x.residentId==r.id);roomPlacements.Add(CreateHousingPlacement(r));BindBedDevices(r);
            r.activity="搬房安顿与熟悉环境";r.actionUntil=minute+30;r.nextDecision=minute+32;e.reviewAt=minute+1440;
            Event(r,"搬房完成",e.reason+"；原入住历史保留，次日复核");
            LearnPlace(r,r.roomId,e.id,"实际搬入，本人经历");
        }
        void FinishDeparture(CareLifecycleEvent e,CareAgent r)
        {
            CaptureStableReferences();LeaveMeeting(r,"本人退住");
            foreach(var t in tasks.Where(x=>x.residentId==r.id&&x.state!=CareTaskState.Completed&&x.state!=CareTaskState.Cancelled))
            {EndWorkIntervals(t);t.state=CareTaskState.Cancelled;t.outcome="本人退住/转出；未记作需要缓解";t.completed=minute;}
            foreach(var n in needEpisodes.Where(x=>x.residentId==r.id&&x.relieved<0&&x.censoredAt<0)){n.censoredAt=minute;openNeeds.Remove(r.id+":"+n.kind);}
            foreach(var o in occupancyRecords.Where(x=>x.residentId==r.id&&x.to<0))o.to=minute;
            foreach(var app in housingApplications.Where(x=>x.residentId==r.id))app.state="已离院";
            foreach(var a in families.Where(x=>x.linkedResidentId==r.id).Concat(new[]{r}).ToArray())
            {agents.Remove(a);families.Remove(a);a.route.Clear();if(a.body)a.body.gameObject.SetActive(false);departedAgents.Add(a);}
            residents.Remove(r);roomPlacements.RemoveAll(x=>x.residentId==r.id);phones.RemoveAll(x=>x.residentId==r.id);
            foreach(var group in socialGroups)group.members.Remove(r.id);
            foreach(var circle in foundation.circles.Where(c=>c.members.Contains(r.id))){circle.members.Remove(r.id);if(circle.members.Count<2)circle.state="已疏散";}
            foreach(var d in careDevices.Where(x=>x.residentId==r.id)){d.residentId="";d.resident=-1;if(d.state!="offline")d.state="inactive";}
            foreach(var s in signals.Where(x=>x.residentId==r.id&&x.state!="verified")){s.state="verified";s.outcome="本人离院，线索关闭而非证实无需求";s.verified=minute;}
            foreach(var a in weekActivities.Where(x=>x.state=="已发布"))a.booked.Remove(r.id);
            foreach(var ev in lifeEvents.Where(x=>x.residentId==r.id&&x.state=="进行中")){ev.state="已结束";ev.outcome="本人离院，观察截止";}
            selectedAgent=Mathf.Clamp(selectedAgent,0,agents.Count-1);
            RebuildIdentityProjections();Event(manager,"退住完成",r.name+"已实际到出口；床位释放，人物及需要历史保留");
        }
        CareAgent LifecycleCompanion(CareAgent h)
        {var e=lifecycle.FirstOrDefault(x=>x.state=="同行中"&&x.staffIds.Contains(h.id));return e==null?null:Person(e.residentId);}
        void BindBedDevices(CareAgent r)
        {
            foreach(var d in careDevices.Where(x=>x.residentId==r.id&&x.bedId!=r.bedId)){d.residentId="";d.resident=-1;if(d.state!="offline")d.state="inactive";}
            foreach(string kind in new[]{"call_button","environment"})
            {
                var matches=careDevices.Where(x=>x.bedId==r.bedId&&x.kind==kind).ToArray();
                var d=matches.FirstOrDefault();if(d==null){d=new CareDevice{id="BED-"+r.bedId+"-"+kind,bedId=r.bedId,kind=kind};careDevices.Add(d);}
                foreach(var duplicate in matches.Skip(1))careDevices.Remove(duplicate);
                d.residentId=r.id;d.resident=residents.IndexOf(r);d.roomId=r.roomId;d.nextSample=minute;
                if(d.state=="inactive")d.state=kind=="environment"&&scenario==0?"inactive":"online";
            }
            foreach(var d in careDevices.Where(x=>x.bedId==r.bedId&&x.kind=="bed_door"))
            {d.residentId=r.id;d.resident=residents.IndexOf(r);d.roomId=r.roomId;if(d.state=="inactive"&&scenario>0)d.state="online";}
            PositionBoundDeviceViews();RefreshDeviceVisuals();
        }
        void InitializePhysicalBedDevices()
        {
            CaptureStableReferences();
            foreach(var bed in map.personSlots.Where(x=>x.role=="Resident"))foreach(string kind in new[]{"call_button","environment"})
            {
                if(careDevices.Any(x=>x.bedId==bed.bedId&&x.kind==kind))continue;
                string prefix=kind=="call_button"?"BE":"EE";
                string id=deviceViews.Where(v=>v&&v.deviceId.StartsWith(prefix,StringComparison.Ordinal)&&!careDevices.Any(d=>d.id==v.deviceId)).Select(v=>v.deviceId).OrderBy(x=>x,StringComparer.Ordinal).FirstOrDefault()??("BED-"+bed.bedId+"-"+kind);
                careDevices.Add(new CareDevice{id=id,bedId=bed.bedId,roomId=bed.roomId,kind=kind,resident=-1,residentId="",state="inactive",nextSample=minute});
            }
            RebindPhysicalBedDevices();
        }
        void RebindPhysicalBedDevices()
        {
            foreach(var d in careDevices)
            {
                var r=residents.FirstOrDefault(x=>x.bedId==d.bedId);d.residentId=r?.id??"";d.resident=r==null?-1:residents.IndexOf(r);
                d.roomId=map.personSlots.First(x=>x.bedId==d.bedId).roomId;
                if(r==null){if(d.state!="offline")d.state="inactive";}else if(d.state=="inactive"&&(d.kind=="call_button"||scenario>0))d.state="online";
            }
            PositionBoundDeviceViews();RefreshDeviceVisuals();
        }
        void PositionBoundDeviceViews()
        {
            foreach(var view in deviceViews.Where(x=>x))
            {
                var d=careDevices.FirstOrDefault(x=>x.id==view.deviceId);if(d==null||string.IsNullOrEmpty(d.bedId))continue;
                var bed=map.personSlots.First(x=>x.bedId==d.bedId);var room=map.rooms.First(x=>x.id==bed.roomId);bool second=bed.bedId.EndsWith("B2",StringComparison.Ordinal);
                view.transform.position=d.kind=="environment"?new Vector2(room.bounds.xMax-.7f,room.bounds.yMax-.65f):
                    bed.position+new Vector2(second?1.25f:-1.25f,d.kind=="bed_door"?-1.1f:1.25f);
            }
        }
    }
}
