using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        void FamilyFoundationContact(CareAgent family,CareAgent resident,string source)
        {
            bool understood=UnderstandsContact(family,resident)&&UnderstandsContact(resident,family);
            SocialExperience(resident,family,source,"家属联系",UnderstandsContact(resident,family),"与家属的实际联系");SocialExperience(family,resident,source,"家属联系",UnderstandsContact(family,resident),"与本人实际联系");
            family.followupSentForContact=true;
            if(!understood){family.visitObserved=false;family.Remember(Clock+" 本次未能弄清本人表达，不能据此给出体验结论");return;}
            family.visitObserved=true;family.v2LastContact=minute;
            var statement=MakeResidentExpression(resident,family,true);
            bool expressed=statement.declaredState==CareNeedViewState.Unmet;
            family.observedRating=expressed?60:80;family.familyConcernTaskId=-1;
            foreach(var p in commitments.Where(p=>p.residentId==resident.id&&CommitmentOpen(p)))
            {
                var receipt=p.receipts.LastOrDefault(x=>x.observerId==resident.id&&x.understood);if(receipt==null)continue;
                CommitmentReceipt(p,family,"resident_relay",source,"本人实际转述："+receipt.text,true,receipt.earliest,receipt.latest);
                family.familyConcernTaskId=p.taskId;if(minute>receipt.latest&&receipt.latest>=0)family.observedRating=55;
            }
            // A relative learns the resident's expressed issue, not every hidden need value.
            family.Remember(Clock+" 本人当面/通话表达："+(expressed?NeedConversationLabel(statement.intendedKind):"暂无明确求助表达")+"；未表达部分未知");
        }
        bool CompleteFoundationSupport(CareTask task,CareAgent resident,CareAgent staff)
        {
            if(!FoundationEnabled||(task.kind!="DeviceSupport"&&task.kind!="Orientation"))return false;
            bool understood=ActualContact(resident,staff)&&UnderstandsContact(resident,staff);
            if(understood)
            {
                if(task.kind=="DeviceSupport"){var phone=Phone(resident);if(phone!=null)phone.skill=Mathf.Min(100,phone.skill+10);}
                else if(task.source.StartsWith("orientation:",StringComparison.Ordinal))LearnPlace(resident,task.source.Substring(12),"T"+task.id,"实际到场解释路线，本人理解");
            }
            task.outcome=understood?"已实际协助且本人理解；不保证以后每次独立成功":"实际尝试过协助，理解尚未确认";staff.taskId=-1;staff.nextDecision=minute+2;resident.taskId=-1;resident.nextDecision=minute+2;
            SocialExperience(resident,staff,"T"+task.id,task.kind,understood,task.outcome);return true;
        }
        void FoundationParticipation(CareAgent resident,CareWeekActivity session)
        {
            var p=foundation.participation.FirstOrDefault(x=>x.residentId==resident.id&&x.sessionId==session.id);
            if(p==null){p=new CareParticipation{residentId=resident.id,sessionId=session.id,joined=minute,mode="旁观"};foundation.participation.Add(p);}
            if(p.settled)return;p.settled=true;
            bool engaged=p.mode=="参与"&&p.activeMinutes>=20&&resident.abilities.understanding>=InformationReadingMinimum;
            p.outcome=engaged?"实际参与；当次体验按本人兴趣记录":"到场旁观或参与不足；未认定有效参与";
            if(engaged)
            {
                float preference=PersonalActivityPreference(resident,session.kind);float relief=preference>0?6:2;
                resident.loneliness=Mathf.Max(0,resident.loneliness-relief);Adjustment(resident).agency=Mathf.Min(100,Adjustment(resident).agency+1);
                foreach(var peer in residents.Where(x=>x!=resident&&session.attended.Contains(x.id)&&ActualContact(resident,x)))SharedExperience(resident,peer,session.id,"活动接触");
            }
            Event(resident,"活动体验",p.outcome);
        }
        public string SpatialFoundationDossier(string residentId)
        {
            var r=residents.FirstOrDefault(x=>x.id==residentId);if(r==null)return "人物不在院内";var text=new System.Text.StringBuilder();
            foreach(var room in map.rooms.Where(x=>x.kind!="Resident"&&x.kind!="NightStaff"&&x.kind!="Arrival"))
            {
                float d=(r.usesWheelchair?WheelchairNavigation():navigation).Distance(r.position,room.servicePoint);
                text.AppendLine(room.title+"：路径"+(float.IsInfinity(d)?"不可达":(d*metresPerMapUnit).ToString("F1")+"假定米")+"；"+(KnowsPlace(r,room.id)?"已有实际到达/提示记录":"路线尚未熟悉")+"；"+(r.mobilitySupport>CareSupport.Prompt?"仍需接送人员":"依本人移动能力出行"));
            }
            return text.ToString();
        }
        void AddKnownPeerHousingCosts(HousingApplication application,HousingBedOption[] options,HousingRule rule)
        {
            var person=Person(application.residentId);var known=foundation.experiences.Where(e=>e.observerId==application.residentId&&e.understood&&residents.Any(r=>r.id==e.otherId)&&map.rooms.Any(room=>room.id==e.roomId))
                .GroupBy(e=>e.otherId).Where(g=>g.Count()>=SocialCircleEvents&&person!=null&&Relation(person,g.Key,"company",40)>=SocialCircleThreshold).Select(g=>g.OrderByDescending(e=>e.at).First()).ToArray();
            var distance=options.ToDictionary(o=>o.bedId,o=>known.Select(e=>navigation.Distance(map.personSlots.First(b=>b.bedId==o.bedId).position,map.rooms.First(room=>room.id==e.roomId).servicePoint)).DefaultIfEmpty(-1).Min());
            var finite=distance.Values.Where(d=>d>=0&&!float.IsInfinity(d)).ToArray();float min=finite.Length==0?0:finite.Min(),max=finite.Length==0?0:finite.Max();
            foreach(var o in options){float d=distance[o.bedId],cost=d<0?0:float.IsInfinity(d)?rule.weight*2:max-min<.001f?0:rule.weight*(rule.near?(d-min)/(max-min):(max-d)/(max-min));o.costs.Add(new HousingCostItem{ruleId=rule.id,label=d<0?"无本人已知伙伴地点记录，不计关系位置代价":"本人已知伙伴接触地点（来源：实际经历；不读取对方当前隐藏位置）",distance=d,cost=cost,reachable=d>=0&&!float.IsInfinity(d)});o.score+=cost;}
        }
    }
}
