using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    [Serializable] public sealed class CareRoomEnvironment
    {public string roomId;public float noiseDb=30,visibleFraction,bedVisibleFromDoor;public bool quietHours;public List<CareBedView> beds=new List<CareBedView>();}
    [Serializable] public sealed class CareBedView{public string bedId;public float visibleFraction;public bool visibleFromDoor;}
    [Serializable] public sealed class CareRoommateConflict
    {public string id,aId,bId,state="待调解",reason;public float created,sharedMinutes,mediationMinutes,agreedAt=-1;public int taskId=-1;}
    [Serializable] public sealed class CareStaffMinute
    {public string staffId,phase;public int day;public float minutes,overtime;}
    public sealed class CareBedGeometry
    {public bool route,turning,bedside,accessible;public float metresPerUnit;}
    public sealed partial class CareHomeSimulation
    {
        public readonly List<CareRoomEnvironment> roomEnvironment=new List<CareRoomEnvironment>();
        public readonly List<CareRoommateConflict> roommateConflicts=new List<CareRoommateConflict>();
        public readonly List<CareStaffMinute> staffMinuteLedger=new List<CareStaffMinute>();
        public float metresPerMapUnit=.3f,calibratedServiceScale=1;
        float nextEnvironmentMinute;
        CareHomeNavigation wheelchairNavigation;
        float wheelchairNavigationScale;
        readonly Dictionary<string,CareBedGeometry> bedGeometryCache=new Dictionary<string,CareBedGeometry>();
        CareHomeNavigation WheelchairNavigation()
        {
            if(metresPerMapUnit<.05f||metresPerMapUnit>1)throw new InvalidOperationException("地图比例需要在0.05到1米/单位内");
            if(wheelchairNavigation==null||!Mathf.Approximately(wheelchairNavigationScale,metresPerMapUnit))
            {wheelchairNavigation=new CareHomeNavigation(.915f/(2*metresPerMapUnit));wheelchairNavigationScale=metresPerMapUnit;}
            return wheelchairNavigation;
        }
        public CareBedGeometry BedGeometry(string bedId)
        {
            if(bedGeometryCache.TryGetValue(bedId,out var old)&&Mathf.Approximately(old.metresPerUnit,metresPerMapUnit))return old;
            var bed=map.personSlots.First(x=>x.bedId==bedId);var room=map.rooms.First(x=>x.id==bed.roomId);
            var g=new CareBedGeometry{metresPerUnit=metresPerMapUnit};
            g.route=WheelchairNavigation().Find(map.staffArrival,bed.position,new Queue<Vector2>());
            float radius=1.525f/(2*metresPerMapUnit);g.turning=false;g.bedside=false;
            for(float x=room.bounds.xMin+radius;x<room.bounds.xMax-radius;x+=.5f)
                for(float y=room.bounds.yMin+radius;y<room.bounds.yMax-radius;y+=.5f)
                    if(!Physics2D.OverlapCircle(new Vector2(x,y),radius,1<<8)&&WheelchairNavigation().Find(map.staffArrival,new Vector2(x,y),new Queue<Vector2>()))g.turning=true;
            foreach(var offset in new[]{Vector2.left,Vector2.right,Vector2.up,Vector2.down})
                if(!Physics2D.OverlapBox(bed.position+offset*(.76f/metresPerMapUnit),new Vector2(.76f,1.22f)/metresPerMapUnit,0,1<<8)&&WheelchairNavigation().Find(map.staffArrival,bed.position+offset*(.76f/metresPerMapUnit),new Queue<Vector2>()))g.bedside=true;
            g.accessible=g.route&&g.turning&&g.bedside;bedGeometryCache[bedId]=g;return g;
        }
        public float RoommateCost(HousingApplication a,HousingApplication b)
        {
            if(!a.acceptsShared||!b.acceptsShared||a.singleRoomRequired||b.singleRoomRequired)return float.PositiveInfinity;
            // All 12 x 12 combinations use continuous preferences; coefficients are explicit prototype assumptions.
            var pa=CarePersonality.Presets[Mathf.Clamp(a.personality,0,11)];var pb=CarePersonality.Presets[Mathf.Clamp(b.personality,0,11)];
            return Mathf.Abs(a.privacyNeed-b.privacyNeed)/100f+Mathf.Abs(a.communicationInitiative-b.communicationInitiative)/100f+
                Mathf.Abs(a.movieInterest-b.movieInterest)/200f+Mathf.Abs(pa.social-pb.social)*.5f+
                Mathf.Abs(pa.expression-pb.expression)*.25f+Mathf.Abs(pa.independence-pb.independence)*.25f+
                Mathf.Abs(pa.expectation-pb.expectation)/200f+Mathf.Abs(pa.patience-pb.patience)/200f+
                (ClockDistance(a.bedtime,b.bedtime)+ClockDistance(a.wakeHour,b.wakeHour))/4f+
                (Mathf.Max(0,a.phoneVolume-b.noiseTolerance)+Mathf.Max(0,b.phoneVolume-a.noiseTolerance))/100f;
        }
        static float ClockDistance(float a,float b){float d=Mathf.Abs(a-b)%24;return Mathf.Min(d,24-d);}
        bool PrefersSleep(CareAgent r){if(!housingOperations)return IsNight;float hour=minute%1440/60;return r.bedtime>r.wakeHour?hour>=r.bedtime||hour<r.wakeHour:hour>=r.bedtime&&hour<r.wakeHour;}
        float NextWake(CareAgent r){float at=Mathf.Floor(minute/1440)*1440+r.wakeHour*60;return at>minute?at:at+1440;}
        void AdvanceRoomEnvironment(float delta)
        {
            if(!housingOperations)return;
            foreach(var r in residents)
            {
                if(r.sleeping)r.sleepMinutes+=delta;
                if(r.sleeping&&!PrefersSleep(r)&&r.actionUntil>minute&&r.tiredness<40)
                {r.sleeping=false;r.actionUntil=0;r.arrivalAction="";r.nextDecision=minute;r.activity="按个人作息醒来";}
            }
            foreach(var c in roommateConflicts.Where(x=>x.state=="调解排队"))
            {
                var t=Task(c.taskId);var helper=t==null?null:Person(t.executorId);var a=Person(c.aId);var b=Person(c.bId);
                if(t!=null&&t.state==CareTaskState.Serving&&helper!=null&&a!=null&&b!=null&&ActualContact(helper,a)&&ActualContact(helper,b))c.mediationMinutes+=delta;
                if(t!=null&&(t.state==CareTaskState.Completed||t.state==CareTaskState.Cancelled))
                {c.state=c.mediationMinutes>=4?"待双方确认":"待调解";if(c.state=="待调解"){c.taskId=-1;c.mediationMinutes=0;}}
            }
            if(minute<nextEnvironmentMinute)return;float elapsed=nextEnvironmentMinute<=0?1:Mathf.Min(5,minute-nextEnvironmentMinute+5);nextEnvironmentMinute=minute+5;
            foreach(var room in map.rooms.Where(x=>x.kind=="Resident"))
            {
                var env=roomEnvironment.FirstOrDefault(x=>x.roomId==room.id);
                if(env==null){env=new CareRoomEnvironment{roomId=room.id};roomEnvironment.Add(env);}
                double intensity=Math.Pow(10,30/10d);
                foreach(var session in weekActivities.Where(x=>x.state=="进行中"))
                {
                    var source=map.rooms.First(x=>x.id==session.roomId).servicePoint;
                    float d=Mathf.Max(1,Vector2.Distance(source,room.servicePoint)*metresPerMapUnit);
                    int barriers=Physics2D.LinecastAll(source,room.servicePoint,1<<8).Length;
                    float db=(session.kind=="Stage"?70:65)-20*Mathf.Log10(d)-Mathf.Min(3,barriers)*12;
                    intensity+=Math.Pow(10,db/10d);
                }
                var occupants=residents.Where(x=>x.roomId==room.id&&room.bounds.Contains(x.position)).ToArray();
                foreach(var r in occupants.Where(x=>x.activity.Contains("通话")))
                    intensity+=Math.Pow(10,(env.quietHours&&IsNight?30:35+r.phoneVolume*.3f)/10d);
                if(tasks.Any(x=>x.state==CareTaskState.Serving&&ResidentOf(x)?.roomId==room.id))intensity+=Math.Pow(10,50/10d);
                env.noiseDb=(float)(10*Math.Log10(intensity));
                if(env.beds.Count==0)
                foreach(var bed in map.personSlots.Where(x=>x.roomId==room.id&&x.role=="Resident"))
                {
                    int visible=0,total=0;
                    for(float x=room.bounds.xMin+.5f;x<room.bounds.xMax;x+=1)for(float y=room.bounds.yMin+.5f;y<room.bounds.yMax;y+=1)
                    {total++;if(!Physics2D.Linecast(bed.position,new Vector2(x,y),1<<8))visible++;}
                    env.beds.Add(new CareBedView{bedId=bed.bedId,visibleFromDoor=!Physics2D.Linecast(room.door,bed.position,1<<8),visibleFraction=total==0?0:visible/(float)total});
                }
                env.visibleFraction=env.beds.Average(x=>x.visibleFraction);env.bedVisibleFromDoor=env.beds.Average(x=>x.visibleFromDoor?1f:0f);
                foreach(var r in occupants)
                    if(r.sleeping&&env.noiseDb>=50&&minute>=r.nextNoiseWake)
                    {r.sleeping=false;r.actionUntil=0;r.arrivalAction="";r.nextDecision=minute+2;r.nightAwakenings++;r.nextNoiseWake=minute+20;Event(r,"睡眠受扰","模型估计声级达到50dB，记录一次觉醒；并非实测噪声");}
                if(occupants.Length==2)
                {
                    var a=occupants[0];var b=occupants[1];
                    float cost=RoommateCost(HousingProfile(a),HousingProfile(b));
                    var conflict=roommateConflicts.LastOrDefault(c=>(c.aId==a.id&&c.bId==b.id||c.bId==a.id&&c.aId==b.id)&&c.state!="已结束");
                    if(conflict!=null&&conflict.state=="已协商"&&minute-conflict.agreedAt<10080)continue;
                    if(conflict?.state=="已协商")conflict=null;
                    if(cost>1&&(env.noiseDb>=50||a.privacyNeed>75||b.privacyNeed>75))
                    {
                        if(conflict==null){conflict=new CareRoommateConflict{id="RC"+Guid.NewGuid().ToString("N"),aId=a.id,bId=b.id,created=minute,reason="实际共同在场下的隐私/声环境分歧"};roommateConflicts.Add(conflict);}
                        conflict.sharedMinutes+=elapsed;
                        a.worry=Mathf.Min(100,a.worry+elapsed*.01f);b.worry=Mathf.Min(100,b.worry+elapsed*.01f);
                    }
                }
            }
            foreach(var c in roommateConflicts.Where(x=>x.state!="已结束"))
                if(!residents.Any(x=>x.id==c.aId)||!residents.Any(x=>x.id==c.bId)||Person(c.aId).roomId!=Person(c.bId).roomId)c.state="已结束";
        }
        public bool MediateRoommates(string id)
        {
            var c=roommateConflicts.FirstOrDefault(x=>x.id==id&&x.state=="待调解");if(c==null)return false;
            var a=residents.FirstOrDefault(x=>x.id==c.aId);var b=residents.FirstOrDefault(x=>x.id==c.bId);
            if(a==null||b==null||a.roomId!=b.roomId||!ActualContact(a,b))return false;
            var task=CreateTask(a,"Reassure");if(task==null)return false;c.taskId=task.id;c.state="调解排队";return true;
        }
        public bool ConfirmRoommateAgreement(string id,bool aConsents,bool bConsents)
        {
            var c=roommateConflicts.FirstOrDefault(x=>x.id==id&&x.state=="待双方确认");if(c==null||!aConsents||!bConsents)return false;
            var a=Person(c.aId);var b=Person(c.bId);if(a==null||b==null||a.roomId!=b.roomId)return false;
            var env=roomEnvironment.FirstOrDefault(x=>x.roomId==a.roomId);if(env==null)return false;
            env.quietHours=true;c.state="已协商";c.agreedAt=minute;SaveSnapshot("室友共同确认安静时段");return true;
        }
        void RecordShiftMinutes(float delta)
        {
            if(!housingOperations)return;
            foreach(var h in CareStaff())
            {
                var task=Task(h.taskId);bool assigned=task!=null&&(task.state==CareTaskState.Travelling||task.state==CareTaskState.Serving);
                bool escort=!string.IsNullOrEmpty(h.v2EscortSessionId),host=weekActivities.Any(x=>x.hostId==h.id&&x.state=="进行中");
                bool conversation=ConversationReserved(h),handover=HandoverReserved(h);
                bool on=StaffOnDuty(h);if(!on&&!assigned&&!escort&&!host&&!conversation&&!handover)continue;
                string phase=assigned?(task.state==CareTaskState.Travelling?"行走到场":task.workflowPhase):escort?"接送安顿":host?"活动主持":conversation?(h.route.Count>0?"交流行走":"专注交流"):handover?"交班准备/接收":h.activity.Contains("休息")?"休息":"待命/协调";
                int day=Mathf.FloorToInt(minute/1440);var row=staffMinuteLedger.FirstOrDefault(x=>x.staffId==h.id&&x.day==day&&x.phase==phase);
                if(row==null){row=new CareStaffMinute{staffId=h.id,day=day,phase=phase};staffMinuteLedger.Add(row);}row.minutes+=delta;if(!on)row.overtime+=delta;
            }
        }
    }
}
