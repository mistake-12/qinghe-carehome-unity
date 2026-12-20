using System;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        int v2Page;
        string v2SelectedResidentId="";
        Vector2 v2Scroll;
        void DrawV2(float top,float height)
        {
            GUILayout.BeginArea(new Rect(16,top,1568,height));
            GUILayout.BeginHorizontal();
            string[] pages={"房间与位置","员工周班表","活动周历","家属与风评","朋友与手机","需要过程","入住与条款","住宅管理/读档"};
            for(int i=0;i<pages.Length;i++)if(GUILayout.Button((v2Page==i?"● ":"")+pages[i],buttonStyle,GUILayout.Width(178)))
            {v2Page=i;v2Scroll=Vector2.zero;}
            GUILayout.EndHorizontal();
            GUILayout.Label("本周第"+(Mathf.FloorToInt(minute/10080)+1)+"周 · 周"+Weekdays[Mathf.FloorToInt(minute/1440)%7]+" · "+Clock,smallStyle);
            v2Scroll=GUILayout.BeginScrollView(v2Scroll);
            if(v2Page==0)DrawV2Rooms();
            else if(v2Page==1)DrawV2Roster();
            else if(v2Page==2)DrawV2Activities();
            else if(v2Page==3)DrawV2Families();
            else if(v2Page==4)DrawV2Social();
            else if(v2Page==5)DrawV2Needs();
            else if(v2Page==6)DrawV2Housing();else DrawLifecycleInterface();
            GUILayout.EndScrollView();GUILayout.EndArea();
        }
        void DrawV2Rooms()
        {
            GUILayout.Label(residents.Count+" 位在住老人 · "+(24-residents.Count)+" 张空床 · 12 间单人房＋6 间双人房",headStyle);
            GUILayout.Label("距离按当前可通行路径计算；分房参考照护响应、活动距离和本人偏好。点击“全部场所”查看逐处距离。",smallStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label("老人 / 护理",GUILayout.Width(185));GUILayout.Label("房间 / 床位",GUILayout.Width(185));
            GUILayout.Label("移动支持",GUILayout.Width(145));GUILayout.Label("护士站",GUILayout.Width(110));
            GUILayout.Label("餐厅",GUILayout.Width(110));GUILayout.Label("电影",GUILayout.Width(110));
            GUILayout.Label("舞台",GUILayout.Width(110));GUILayout.Label("位置解释");GUILayout.EndHorizontal();
            foreach(var r in residents)
            {
                var p=roomPlacements.FirstOrDefault(x=>x.residentId==r.id);if(p==null)continue;
                GUILayout.BeginHorizontal();
                if(GUILayout.Button(r.name+" · "+CareTierName(r.careTier),buttonStyle,GUILayout.Width(185)))
                {selectedAgent=agents.IndexOf(r);roleFilter=0;OpenPerson();}
                if(GUILayout.Button(p.roomId+" / "+p.bedId.Substring(p.bedId.Length-2),buttonStyle,GUILayout.Width(185)))
                    map.FocusRoom(Array.FindIndex(map.rooms,x=>x.id==p.roomId));
                GUILayout.Label(r.mobilitySupport.ToString(),textStyle,GUILayout.Width(145));
                GUILayout.Label(p.nurse.ToString("F0"),textStyle,GUILayout.Width(110));
                GUILayout.Label(p.dining.ToString("F0"),textStyle,GUILayout.Width(110));
                GUILayout.Label(p.cinema.ToString("F0"),textStyle,GUILayout.Width(110));
                GUILayout.Label(p.stage.ToString("F0"),textStyle,GUILayout.Width(110));
                if(GUILayout.Button("全部场所",buttonStyle,GUILayout.Width(100)))v2SelectedResidentId=r.id;
                GUILayout.Label(p.reason,smallStyle);GUILayout.EndHorizontal();
            }
            var selected=roomPlacements.FirstOrDefault(x=>x.residentId==v2SelectedResidentId);
            if(selected!=null)
            {
                GUILayout.Space(10);GUILayout.Label(selected.residentId+" · "+selected.bedId+" 到每个公共场所的实际路径距离",headStyle);
                foreach(var facility in selected.facilities)
                {
                    var resident=Person(selected.residentId);
                    GUILayout.Label(facility.roomId+" "+facility.title+"："+JourneyEstimate(facility.distance,resident.mobilitySupport,resident.stamina),textStyle);
                }
                var person=Person(selected.residentId);
                GUILayout.Label("本局实走 "+person.travelledDistance.ToString("F1")+" 地图单位 · 移动 "+person.movingMinutes.ToString("F1")+" 分钟",textStyle);
                GUILayout.Label("估计按当前体力计算；同行下限只含单程，不含接人、等待与返程。支持等级并不代表轮椅尺寸通行验证。",smallStyle);
            }
        }
        static string NeedName(string kind)=>kind=="Meal"?"用餐":kind=="Hygiene"?"清洁":
            kind=="Social"?"陪伴":kind=="Reassure"?"安心解释":"舒适整理";
        void DrawV2Needs()
        {
            var metrics=Metrics();
            GUILayout.Label("需要过程 · 研究者视角",headStyle);
            GUILayout.Label("状态达到 58 开始一段需要，降至 45 以下结束；较低状态下主动求助需下降至少 10 才结束。本人反馈仍需帮助时持续计时，直到再次服务获得确认或由其他实际照护缓解。阈值是游戏假设，未公开的需要不会进入员工决策。",smallStyle);
            GUILayout.Label("未缓解 "+metrics.needsOpen+" · 等待复查 "+metrics.needsAwaitingRecheck+
                " · 已缓解 "+metrics.needsRelieved+" · 未公开 "+metrics.needsUnreported+
                " · 累计未满足 "+metrics.unmetNeedMinutes.ToString("F0")+" 需要分钟",textStyle);
            GUILayout.Label("需要分钟可重叠累计；接触、公开工单、实际服务、缓解和本人反馈是不同节点。",smallStyle);
            DrawSpatialQueue();
            var pendingByResident=needEpisodes.Where(x=>x.awaitingResolution)
                .GroupBy(x=>x.residentId).ToDictionary(x=>x.Key,x=>x.Count());
            for(int i=0;i<residents.Count;i+=8)
            {
                GUILayout.BeginHorizontal();
                for(int j=i;j<Math.Min(i+8,residents.Count);j++)
                {
                    var resident=residents[j];
                    int pending;pendingByResident.TryGetValue(resident.id,out pending);
                    if(GUILayout.Button((v2SelectedResidentId==resident.id?"● ":"")+resident.name+
                        (pending>0?" 复查"+pending:""),buttonStyle,GUILayout.Width(180)))
                        v2SelectedResidentId=resident.id;
                }
                GUILayout.EndHorizontal();
            }
            var selected=residents.FirstOrDefault(x=>x.id==v2SelectedResidentId)??residents.FirstOrDefault();
            if(selected==null)return;
            GUILayout.Space(10);GUILayout.Label(selected.name+" · "+selected.roomId+" 的需要链",headStyle);
            foreach(var episode in needEpisodes.Where(x=>x.residentId==selected.id).Reverse().Take(20))
            {
                GUILayout.Label("N"+episode.id+" "+NeedName(episode.kind)+" · "+
                    (episode.awaitingResolution?"本人要求复查":episode.relieved<0?"仍未缓解":"已缓解")+" · 已持续 "+
                    Mathf.RoundToInt(NeedStop(episode)-episode.emerged)+" 分钟",textStyle);
                GUILayout.Label("发生 "+ClockAt(episode.emerged)+" · 首次接触 "+
                    (episode.firstContact<0?"未发生":ClockAt(episode.firstContact)+" / "+episode.firstContactWith)+" · 公开 "+
                    (episode.firstReported<0?"未发生":ClockAt(episode.firstReported))+" · 服务 "+
                    (episode.firstService<0?"未发生":ClockAt(episode.firstService))+" · 本人确认 "+
                    (episode.confirmed<0?"未确认":ClockAt(episode.confirmed)),smallStyle);
                if(episode.relieved>=0||!string.IsNullOrEmpty(episode.feedback))
                    GUILayout.Label("缓解来源："+(episode.relieved>=0?episode.reliefSource:"待确定")+"；反馈："+
                        (string.IsNullOrEmpty(episode.feedback)?"未知":episode.feedback),smallStyle);
            }
        }
        void DrawV2Roster()
        {
            GUILayout.Label("每周排班 · 点击护工单元格依次切换早班、晚班、夜班和休息",headStyle);
            GUILayout.Label("早 06–14 · 晚 14–22 · 夜 22–次日 06。护士和护理主管按下方显示的专业班次值守；未招募人员不计入覆盖。",smallStyle);
            GUILayout.Label("双人协助计划覆盖缺口 "+UncoveredShiftCount()+" / 21 个时段。主持活动、照护任务和接送共享人员；不足时活动可能取消。",textStyle);
            GUILayout.BeginHorizontal();GUILayout.Label("姓名 / 岗位",GUILayout.Width(185));
            for(int day=0;day<7;day++)GUILayout.Label("周"+Weekdays[day],textStyle,GUILayout.Width(185));GUILayout.EndHorizontal();
            foreach(var staff in CareStaff())
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(staff.name+" · "+RoleName(staff.role)+(staff.recruited?" Lv."+staff.level:" 未招募"),textStyle,GUILayout.Width(185));
                for(int day=0;day<7;day++)
                {
                    int selectedDay=day;
                    if(staff.role==CareRole.Caregiver&&staff.recruited)
                    {if(GUILayout.Button(ShiftLabel(staff,day),buttonStyle,GUILayout.Width(185)))CycleShift(staff,selectedDay);}
                    else GUILayout.Label(ShiftLabel(staff,day),textStyle,GUILayout.Width(185));
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("班表按模拟周循环；跨午夜夜班计入下一日凌晨。正在执行的任务不会因下班瞬间消失。",smallStyle);
            DrawCoverageDetails();
        }
        void DrawV2Activities()
        {
            int week=Mathf.FloorToInt(minute/10080);
            GUILayout.Label("第"+(week+1)+"周活动计划 · 报名、到场、实际完成分别记录",headStyle);
            GUILayout.Label("活动需要在岗主持人员；需要搀扶或推行的老人还要预约接送。未参加会留下原因，不自动扣满意度。",smallStyle);
            GUILayout.BeginHorizontal();
            for(int day=0;day<7;day++)
            {
                GUILayout.BeginVertical(GUILayout.Width(214));GUILayout.Label("周"+Weekdays[day],headStyle);
                foreach(var s in weekActivities.Where(x=>x.week==week&&x.day==day).OrderBy(x=>x.start))
                {
                    GUILayout.Label((s.start/60).ToString("00")+":"+(s.start%60).ToString("00")+"  "+s.title,textStyle);
                    GUILayout.Label(s.state+" · 名额 "+s.booked.Count+"/"+s.capacity+" · 到场 "+s.attended.Count+" · 完成 "+s.completed.Count,smallStyle);
                    if(s.state=="已发布"&&s.booked.Count==0&&ActivityAt(s)>minute+60)
                    {if(GUILayout.Button("换活动类型",buttonStyle))CycleActivity(s);}
                    else GUILayout.Label("活动已锁定",smallStyle);
                    if(GUILayout.Button("查看场地",buttonStyle))map.FocusRoom(Array.FindIndex(map.rooms,x=>x.id==s.roomId));
                    GUILayout.Space(8);
                }
                GUILayout.EndVertical();
            }
            GUILayout.EndHorizontal();
            foreach(var s in weekActivities.Where(x=>x.week==week&&x.missed.Count>0).Take(8))
                GUILayout.Label(s.title+"："+string.Join("；",s.missed.Take(4)),smallStyle);
        }
        void DrawV2Families()
        {
            GUILayout.Label("家属探访、投诉与公开风评",headStyle);
            GUILayout.Label("养老院风评 "+reputation.ToString("F0")+" / 100 · 私下投诉先调查；家属决定公开评价后才改变公开风评。",textStyle);
            GUILayout.Label("探访只在家属和老人在同一位置实际相处时产生陪伴效果；电话须完成通话。",smallStyle);
            foreach(var c in complaints.AsEnumerable().Reverse().Take(14))
            {
                var family=Person(c.familyId);
                GUILayout.BeginHorizontal();
                GUILayout.Label(c.id+" · "+family.name+" · "+c.state+(c.publicReview?" · 已公开":""),textStyle,GUILayout.Width(400));
                GUILayout.Label(c.detail+" / "+(string.IsNullOrEmpty(c.outcome)?"等待后续":c.outcome),smallStyle,GUILayout.Width(700));
                if(c.state=="待受理"&&GUILayout.Button("受理",buttonStyle,GUILayout.Width(90)))TryApplyChoice(manager,"V2_INVESTIGATE_"+c.id);
                if(c.state=="待整改"&&GUILayout.Button("整改",buttonStyle,GUILayout.Width(90)))TryApplyChoice(manager,"V2_REMEDIATE_"+c.id);
                if(c.state=="仍不满意"&&GUILayout.Button("再整改",buttonStyle,GUILayout.Width(90)))TryApplyChoice(manager,"V2_REOPEN_"+c.id);
                if(c.state=="待回访"&&family.visitObserved&&family.v2LastContact>=c.remediated&&
                    GUILayout.Button("家属回访",buttonStyle,GUILayout.Width(100)))TryApplyChoice(family,"V2_REVIEW_"+c.id);
                if(c.state=="仍不满意"&&!c.publicReview&&GUILayout.Button("公开评价",buttonStyle,GUILayout.Width(100)))
                    TryApplyChoice(family,"V2_PUBLIC_"+c.id);
                GUILayout.EndHorizontal();
            }
            if(complaints.Count==0)GUILayout.Label("尚无正式投诉。家属会依据接触到的信息选择跟进、投诉或暂不评价。",smallStyle);
            GUILayout.Space(8);GUILayout.Label("近期家属",headStyle);
            foreach(var f in families.Where(x=>x.visiting||x.visitObserved||x.familyConcernOpen).Take(12))
            {
                GUILayout.BeginHorizontal();GUILayout.Label(f.name+" → "+LinkedResident(f).name+" · "+(f.visiting?"探访中":"下次探访 "+ClockAt(f.nextVisit)),textStyle,GUILayout.Width(470));
                GUILayout.Label("实际同处 "+f.v2VisitTogether.ToString("F0")+" 分 · 接触印象 "+(f.observedRating<0?"未知":f.observedRating.ToString("F0")),smallStyle,GUILayout.Width(500));
                if(f.visitObserved&&f.observedRating<65&&!complaints.Any(x=>x.familyId==f.id&&x.state!="已结案")&&
                    GUILayout.Button("登记投诉",buttonStyle,GUILayout.Width(120)))FileComplaint(f);
                GUILayout.EndHorizontal();
            }
        }
        void DrawV2Social()
        {
            GUILayout.Label("朋友、小团体与个人手机",headStyle);
            GUILayout.Label("关系来自实际聊天、共同活动或双方回复消息；同住和报名本身不增加亲近度。",smallStyle);
            foreach(var g in socialGroups)
                GUILayout.Label(g.title+" · "+g.members.Count+"/"+g.limit+"人 · "+(g.members.Count==0?"尚未形成":string.Join("、",g.members.Select(id=>Person(id).name))),textStyle);
            GUILayout.Space(8);
            GUILayout.Label("设备与通信",headStyle);
            GUILayout.BeginHorizontal();GUILayout.Label("老人",GUILayout.Width(185));GUILayout.Label("手机",GUILayout.Width(100));
            GUILayout.Label("电量",GUILayout.Width(100));GUILayout.Label("操作熟练度",GUILayout.Width(150));GUILayout.Label("通话/消息",GUILayout.Width(140));
            GUILayout.Label("最熟悉的朋友",GUILayout.Width(250));GUILayout.EndHorizontal();
            foreach(var r in residents)
            {
                var phone=Phone(r);
                int friend=Enumerable.Range(0,Mathf.Min(residents.Count,r.friendship.Length))
                    .Where(i=>residents[i]!=r&&r.friendship[i]>0).OrderByDescending(i=>r.friendship[i]).DefaultIfEmpty(-1).First();
                GUILayout.BeginHorizontal();GUILayout.Label(r.name+" · "+r.bedId,textStyle,GUILayout.Width(185));
                GUILayout.Label(phone.owned?(phone.online?"在线":"离线"):"未持有",textStyle,GUILayout.Width(100));
                GUILayout.Label(phone.owned?phone.battery.ToString("F0")+"%":"—",textStyle,GUILayout.Width(100));
                GUILayout.Label(phone.owned?phone.skill.ToString("F0")+" / 100":"—",textStyle,GUILayout.Width(150));
                GUILayout.Label(phone.calls+" / "+phone.messages,smallStyle,GUILayout.Width(140));
                GUILayout.Label(friend<0?"暂无":residents[friend].name+" · "+r.friendship[friend].ToString("F0"),smallStyle,GUILayout.Width(250));
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("最近消息",headStyle);
            foreach(var m in messages.AsEnumerable().Reverse().Take(12))
                GUILayout.Label(m.id+" · "+m.fromId+" → "+m.toId+" · "+m.state,smallStyle);
        }
    }
}
