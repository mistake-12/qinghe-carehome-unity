using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        const float SocialFamiliarStep=2,SocialCompanionStep=3,SocialCircleThreshold=50,SocialCircleEvents=3,FoundationSupportMinutes=6;
        public CareFoundationState foundation=new CareFoundationState();
        public bool FoundationEnabled=>CommitmentModelEnabled&&runControls.foundationEnabled;
        public bool ConfigureFoundation(bool enabled,out string message)
        {
            if(enabled&&!CommitmentModelEnabled){message="基础生活模型需要第1–3步机制";return false;}
            if(RunInputsFrozen||foundation.experiences.Count>0||foundation.invitations.Any(i=>i.state=="待回应")){message="请在新局切换基础生活模型";return false;}
            runControls.foundationEnabled=enabled;if(enabled){CaptureStableReferences();RebuildIdentityProjections();}message=enabled?"第4–7步基础逻辑已启用，参数未作机构校准":"保留第3步机制";return true;
        }
        void InitializeFoundation()
        {foundation=new CareFoundationState();showFoundationWindow=false;if(!FoundationEnabled)return;CaptureStableReferences();foreach(var r in residents)LearnPlace(r,r.roomId,"initial_home","合成开局：本人房间");}
        float Relation(CareAgent observer,string other,string kind,float fallback=0)=>observer.relations.FirstOrDefault(x=>x.otherId==other&&x.kind==kind)?.value??fallback;
        void SetRelation(CareAgent observer,CareAgent other,string kind,float value)
        {
            value=Mathf.Clamp(value,0,100);var row=observer.relations.FirstOrDefault(x=>x.otherId==other.id&&x.kind==kind);
            if(row==null){row=new CareRelation{otherId=other.id,kind=kind};observer.relations.Add(row);}row.value=value;
            int i=residents.IndexOf(other),j=caregivers.IndexOf(other);if(kind=="friend"&&i>=0&&i<observer.friendship.Length)observer.friendship[i]=value;if(kind=="trust"&&j>=0&&j<observer.trust.Length)observer.trust[j]=value;
        }
        void ChangeFriend(CareAgent observer,CareAgent other,float delta)
        {int i=residents.IndexOf(other);if(i<0)return;if(FoundationEnabled)SetRelation(observer,other,"friend",Relation(observer,other.id,"friend",20)+delta);else observer.friendship[i]=Mathf.Clamp(observer.friendship[i]+delta,0,100);}
        void ChangeTrust(CareAgent observer,CareAgent other,float delta)
        {int i=caregivers.IndexOf(other);if(i<0)return;if(FoundationEnabled)SetRelation(observer,other,"trust",Relation(observer,other.id,"trust",45)+delta);else observer.trust[i]=Mathf.Clamp(observer.trust[i]+delta,0,100);}
        bool UnderstandsContact(CareAgent listener,CareAgent speaker,bool digital=false)
        {return listener!=null&&speaker!=null&&listener.abilities.understanding>=InformationAbilityThreshold&&(digital?listener.abilities.vision>=InformationReadingMinimum:listener.abilities.hearing>=InformationAbilityThreshold||listener.communicationProfile.hearingAidAvailable)&&speaker.abilities.speechClarity>=InformationAbilityThreshold;}
        void SocialExperience(CareAgent observer,CareAgent other,string source,string kind,bool understood,string interpretation)
        {
            if(!FoundationEnabled||observer==null||other==null)return;string key=observer.id+"|"+source+"|"+kind;
            if(foundation.experiences.Any(e=>e.key==key))return;
            var room=map.rooms.FirstOrDefault(x=>x.bounds.Contains(observer.position));foundation.experiences.Add(new CareSocialExperience{key=key,observerId=observer.id,otherId=other.id,sourceId=source,kind=kind,understood=understood,interpretation=interpretation,roomId=room?.id??"corridor",at=minute});
            float rate=foundation.relationshipRate;SetRelation(observer,other,"familiar",Relation(observer,other.id,"familiar")+SocialFamiliarStep*rate);
            if(understood){float affinity=Mathf.Clamp(observer.Personality.social,.2f,2);if(other.role==CareRole.Resident){SetRelation(observer,other,"company",Relation(observer,other.id,"company",40)+SocialCompanionStep*affinity*rate);ChangeFriend(observer,other,affinity*rate);}else if(IsCareStaff(other))SetRelation(observer,other,"help",Relation(observer,other.id,"help",40)+(interpretation.Contains("仍需")?-3:1)*rate);}
            if(observer.role==CareRole.Resident){var adjustment=Adjustment(observer);adjustment.connection=Mathf.Clamp(adjustment.connection+(understood?1:0),0,100);adjustment.lastSource=source;}
            observer.Remember(Clock+" "+interpretation+"；只记录本人的理解");
            // Full checkpoints retain up to 2048 recent observations; current relationship facts persist separately.
            if(foundation.experiences.Count>2048)foundation.experiences.RemoveRange(0,foundation.experiences.Count-2048);
        }
        void SharedExperience(CareAgent a,CareAgent b,string source,string kind,bool digital=false)
        {if(!digital&&!ActualContact(a,b))return;SocialExperience(a,b,source,kind,UnderstandsContact(a,b,digital),"与"+b.name+"的"+kind);SocialExperience(b,a,source,kind,UnderstandsContact(b,a,digital),"与"+a.name+"的"+kind);}
        CareAdjustment Adjustment(CareAgent r)
        {var row=foundation.adjustment.FirstOrDefault(x=>x.residentId==r.id);if(row==null){row=new CareAdjustment{residentId=r.id};foundation.adjustment.Add(row);}return row;}
        void LearnPlace(CareAgent r,string room,string source,string explanation)
        {if(!FoundationEnabled||string.IsNullOrEmpty(room)||foundation.places.Any(p=>p.residentId==r.id&&p.roomId==room))return;foundation.places.Add(new CarePlaceKnowledge{residentId=r.id,roomId=room,sourceId=source,source=explanation,at=minute});var a=Adjustment(r);a.orientation=Mathf.Min(100,a.orientation+1);a.lastSource=source;}
        bool KnowsPlace(CareAgent r,string room)=>foundation.places.Any(p=>p.residentId==r.id&&p.roomId==room);
        bool FoundationDecision(CareAgent a)=>FoundationEnabled&&a.role==CareRole.Resident&&a.taskId<0&&a.route.Count==0&&!ConversationReserved(a)&&!string.IsNullOrEmpty(a.v2SessionId)&&foundation.participation.Any(p=>p.residentId==a.id&&p.sessionId==a.v2SessionId&&!p.settled);
        void AdvanceFoundation(float delta)
        {
            if(!FoundationEnabled)return;
            foreach(var r in residents)
            {
                var room=map.rooms.FirstOrDefault(x=>x.bounds.Contains(r.position));if(room!=null)LearnPlace(r,room.id,"arrival:"+room.id,"实际到达");
                if(!string.IsNullOrEmpty(r.v2SessionId)&&r.route.Count==0&&room!=null)
                {
                    var s=weekActivities.FirstOrDefault(x=>x.id==r.v2SessionId&&x.roomId==room.id&&x.attended.Contains(r.id));if(s==null)continue;
                    var p=foundation.participation.FirstOrDefault(x=>x.residentId==r.id&&x.sessionId==s.id);
                    if(p==null){p=new CareParticipation{residentId=r.id,sessionId=s.id,joined=minute};foundation.participation.Add(p);r.nextDecision=minute+1;}
                    if(!p.settled&&s.state=="进行中"&&r.taskId<0)p.activeMinutes+=delta;
                }
            }
            foreach(var invitation in foundation.invitations.Where(x=>x.state=="待回应"))if(!residents.Any(r=>r.id==invitation.fromId)||!residents.Any(r=>r.id==invitation.toId)||minute-invitation.at>1440)invitation.state="邀请结束，未加入";
            foreach(var p in foundation.participation.Where(p=>!p.settled))
            {var session=weekActivities.FirstOrDefault(s=>s.id==p.sessionId);if(session==null||session.state=="已取消"||session.state=="已结束"||!residents.Any(r=>r.id==p.residentId)){p.settled=true;p.outcome="活动或观察结束；未达到参与确认条件的部分保留";}}
        }
        bool CanInviteCircle(CareAgent a,CareAgent b)=>a!=b&&a.role==CareRole.Resident&&b.role==CareRole.Resident&&ActualContact(a,b)&&Relation(a,b.id,"company",40)>=SocialCircleThreshold&&foundation.experiences.Count(e=>e.observerId==a.id&&e.otherId==b.id&&e.understood)>=SocialCircleEvents;
        void AddFoundationOptions(CareAgent a,List<CareOption> options)
        {
            if(!FoundationEnabled)return;
            if(a.role==CareRole.Resident)
            {
                if(FoundationDecision(a))
                {
                    var p=foundation.participation.First(x=>x.residentId==a.id&&x.sessionId==a.v2SessionId&&!x.settled);
                    if(p.mode=="旁观")options.Add(new CareOption("FD_JOIN_"+p.sessionId,"决定加入当前活动，按实际参与记录体验",a.tiredness<70&&a.worry<70?80:15));
                    options.Add(new CareOption("FD_LEAVE_"+p.sessionId,"提前退出当前活动，并保留已经发生的经历",a.tiredness>70||a.worry>70?95:5));options.Add(new CareOption("FD_OBSERVE_"+p.sessionId,"继续旁观，保留选择",25));return;
                }
                if(a.taskId>=0||a.route.Count>0||a.actionUntil>minute||a.sleeping)return;
                foreach(var invite in foundation.invitations.Where(i=>i.toId==a.id&&i.state=="待回应"&&ActualContact(a,Person(i.fromId))).Take(1))
                {options.Add(new CareOption("FD_ACCEPT_"+invite.id,"回应私人小圈子的邀请并自愿加入",Relation(a,invite.fromId,"company",40)>50?65:20));options.Add(new CareOption("FD_REFUSE_"+invite.id,"婉拒这次私人邀请",25));}
                var peer=residents.FirstOrDefault(b=>CanInviteCircle(a,b)&&!foundation.invitations.Any(i=>i.fromId==a.id&&i.toId==b.id&&i.state=="待回应")&&!foundation.circles.Any(c=>c.members.Contains(a.id)&&c.members.Contains(b.id)));
                if(peer!=null)options.Add(new CareOption("FD_INVITE_"+peer.id,"邀请熟悉的伙伴形成私人小圈子，由对方决定",28));
                foreach(var circle in foundation.circles.Where(c=>c.members.Contains(a.id)))options.Add(new CareOption("FD_EXIT_"+circle.id,"退出私人小圈子，保留过往经历",a.worry>75?45:1));
                var phone=Phone(a);if(phone?.owned==true&&phone.skill<45)options.Add(new CareOption("FD_DEVICE_"+a.id,"请求一次实际手机使用协助",30));
                var next=weekActivities.FirstOrDefault(s=>s.booked.Contains(a.id)&&s.state=="已发布"&&!KnowsPlace(a,s.roomId)&&a.abilities.understanding<70);
                if(next!=null)options.Add(new CareOption("FD_ORIENT_"+next.roomId,"请人员解释已报名活动的路线；到场说明后才算获得提示",85));
            }
            if(a.role==CareRole.Family)
            {var r=LinkedResident(a);if(r!=null&&a.visiting&&ActualContact(r,a))options.Add(new CareOption("FD_FAMILY_"+r.id,"当面询问本人实际收到的安排，协助传达与跟进",!a.followupSentForContact?85:5));}
        }
        bool ApplyFoundationChoice(CareAgent a,string id)
        {
            var parts=id.Split(new[]{'_'},3);if(parts.Length!=3||!FoundationEnabled)return false;string target=parts[2];
            if(parts[1]=="INVITE")
            {var b=Person(target);if(!CanInviteCircle(a,b))return false;var circle=foundation.circles.FirstOrDefault(c=>c.members.Contains(a.id)&&c.members.Count<5);if(circle==null){circle=new CarePrivateCircle{id="SC"+(++foundation.circleSequence),title=a.name+"的伙伴圈",members=new List<string>{a.id}};foundation.circles.Add(circle);}var invite=new CareCircleInvitation{id="SI"+(++foundation.invitationSequence),circleId=circle.id,fromId=a.id,toId=b.id,at=minute};foundation.invitations.Add(invite);b.nextDecision=minute+1;return true;}
            if(parts[1]=="ACCEPT"||parts[1]=="REFUSE")
            {var invite=foundation.invitations.FirstOrDefault(i=>i.id==target&&i.toId==a.id&&i.state=="待回应");if(invite==null||!ActualContact(a,Person(invite.fromId)))return false;var circle=foundation.circles.First(c=>c.id==invite.circleId);if(parts[1]=="ACCEPT"&&circle.members.Count<5){if(!circle.members.Contains(a.id))circle.members.Add(a.id);circle.state="自愿伙伴圈";invite.state="已接受";Adjustment(a).agency=Mathf.Min(100,Adjustment(a).agency+1);}else invite.state="已拒绝";return true;}
            if(parts[1]=="EXIT"){var c=foundation.circles.FirstOrDefault(x=>x.id==target&&x.members.Contains(a.id));if(c==null)return false;c.members.Remove(a.id);c.state=c.members.Count<2?"已疏散":"自愿伙伴圈";return true;}
            if(parts[1]=="DEVICE"||parts[1]=="ORIENT")
            {if(a.role!=CareRole.Resident||a.taskId>=0)return false;var t=AddScheduledTask(a,parts[1]=="DEVICE"?"DeviceSupport":"Orientation",parts[1]=="DEVICE"?"手机使用协助":"路线说明",1,FoundationSupportMinutes);if(t==null)return false;t.source=parts[1]=="DEVICE"?"device_support":"orientation:"+target;t.target=a.position;a.taskId=t.id;return true;}
            if(parts[1]=="FAMILY"){FamilyFoundationContact(a,LinkedResident(a),"visit:"+minute.ToString("F0"));return true;}
            var participation=foundation.participation.FirstOrDefault(p=>p.residentId==a.id&&p.sessionId==target&&!p.settled);if(participation==null)return false;
            if(parts[1]=="JOIN"){participation.mode="参与";a.nextDecision=minute+5;return true;}
            if(parts[1]=="OBSERVE"){a.nextDecision=minute+5;return true;}
            if(parts[1]=="LEAVE"){participation.outcome="本人提前退出";participation.settled=true;a.v2SessionId="";a.actionUntil=0;a.activity="已退出活动";a.nextDecision=minute+1;Adjustment(a).agency=Mathf.Min(100,Adjustment(a).agency+1);return true;}return false;
        }
        string FoundationContext(CareAgent a)
        {if(!FoundationEnabled)return "";return "\n我的近期经历："+string.Join("；",foundation.experiences.Where(e=>e.observerId==a.id).Reverse().Take(4).Select(e=>e.interpretation+(e.understood?"（理解）":"（理解未知）")))+"\n我的私人圈子："+string.Join("、",foundation.circles.Where(c=>c.members.Contains(a.id)).Select(c=>c.title));}
    }
}
