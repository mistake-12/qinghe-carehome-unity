using System;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        string selectedHousingApplicationId="";
        string previewHousingBedId="";
        string housingManualReason="";
        HousingRule housingDraft;
        HousingBatchPlan housingBatchPreview;
        string housingBatchStatus="";
        string housingEditingRuleId="";
        void DrawV2Housing()
        {
            GUILayout.Label("入住与分房 · 每张床位只能分配给一位老人",headStyle);
            GUILayout.Label(housingOperations?"动态运营：新申请按模拟时间到来；满床时留在候补。":"固定人口研究局：24 人与原有对照保持稳定。",smallStyle);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("开始动态运营（初始18人）",buttonStyle,GUILayout.Width(245)))
            {StartScenario(scenario,false,true);selectedHousingApplicationId="";housingDraft=null;housingBatchPreview=null;housingBatchStatus="";}
            if(GUILayout.Button("开始固定24人研究局",buttonStyle,GUILayout.Width(230)))
            {StartScenario(scenario,false,false);selectedHousingApplicationId="";housingDraft=null;housingBatchPreview=null;housingBatchStatus="";}
            GUILayout.Label("切换会从第1天重新开始，并保存旧局档案。",smallStyle);
            GUILayout.EndHorizontal();
            if(!housingOperations)return;

            GUILayout.Space(10);
            if(GUILayout.Button("定时新申请："+(autoAssignNewHousingApplications?"按条款自动预留":"等待人工分房"),buttonStyle,GUILayout.Width(350)))
            {autoAssignNewHousingApplications=!autoAssignNewHousingApplications;SaveSnapshot("自动分房设置变更");}
            GUILayout.Label("手动创建的申请始终留给玩家选择；自动到来的申请可切换自动预留或人工审查。",smallStyle);
            GUILayout.Label("当前 "+residents.Count+"/24 人在住 · 待分房 "+housingApplications.Count(x=>x.state=="待分房"||x.state=="候补")+
                " · 已预留/途中 "+housingApplications.Count(x=>x.state=="已预留"||x.state=="接人中"||x.state=="同行中")+
                " · 下一申请 "+ClockAt(nextHousingApplicationAt),textStyle);
            if(GUILayout.Button("手动生成一份入住申请",buttonStyle,GUILayout.Width(240)))
            {var created=CreateHousingApplication();if(created!=null)selectedHousingApplicationId=created.id;}
            if(GUILayout.Button("预览全部待入住者的整体分房",buttonStyle,GUILayout.Width(360)))
            {housingBatchPreview=PreviewHousingBatch();housingBatchStatus="";}
            if(housingBatchPreview!=null)
            {
                GUILayout.Label("整体方案：可安置 "+housingBatchPreview.choices.Count+" / "+housingBatchPreview.waiting+
                    " 人 · 政策代价 "+housingBatchPreview.totalCost.ToString("F2")+" · 先尽量安置，再比较偏好",textStyle);
                foreach(var choice in housingBatchPreview.choices)
                    GUILayout.Label(choice.applicationId+" → "+choice.bedId+" · "+choice.cost.ToString("F2"),smallStyle);
                if(GUILayout.Button("执行整体预留",buttonStyle,GUILayout.Width(180)))
                {housingBatchStatus=ApplyHousingBatch(housingBatchPreview)?"已按整体方案预留":"床位、申请或政策已变化，请重新预览";housingBatchPreview=null;}
            }
            if(housingBatchStatus.Length>0)GUILayout.Label(housingBatchStatus,textStyle);
            foreach(var application in housingApplications.Where(x=>x.state!="在住").Reverse().Concat(
                housingApplications.Where(x=>x.state=="在住").Reverse().Take(12)))
            {
                GUILayout.BeginHorizontal();
                if(GUILayout.Button((selectedHousingApplicationId==application.id?"● ":"")+application.name+" · "+application.state,
                    buttonStyle,GUILayout.Width(310)))selectedHousingApplicationId=application.id;
                GUILayout.Label("护理 "+CareTierName(application.careTier)+" · 体力 "+application.stamina.ToString("F0")+
                    " · 电影兴趣 "+application.movieInterest.ToString("F0")+
                    (application.bedId.Length>0?" · "+application.bedId:""),smallStyle);
                GUILayout.EndHorizontal();
            }
            var selected=housingApplications.FirstOrDefault(x=>x.id==selectedHousingApplicationId);
            if(selected!=null)DrawHousingApplication(selected);
            GUILayout.Space(14);DrawHousingRules();
        }
        void DrawHousingApplication(HousingApplication application)
        {
            GUILayout.Space(8);GUILayout.Label(application.name+" · "+application.state,headStyle);
            if(application.personalInformationVersion==1&&application.abilities!=null&&application.communicationProfile!=null)
                GUILayout.Label("沟通资料：听力"+application.abilities.hearing+" · 理解"+application.abilities.understanding+" · 表达"+application.abilities.speechClarity+" · 偏好渠道"+CommunicationChannelName(application.communicationProfile.preferredChannel)+" · 来源"+application.communicationProfile.sourceKind+"；与护理等级分别记录",smallStyle);
            GUILayout.Label("年龄 "+application.age+" · 护理 "+CareTierName(application.careTier)+" · 移动支持 "+application.mobilitySupport+
                " · 体力 "+application.stamina.ToString("F0")+" · 情绪 "+application.mood.ToString("F0")+
                " · 电影兴趣 "+application.movieInterest.ToString("F0")+" · 隐私需要 "+application.privacyNeed.ToString("F0"),textStyle);
            GUILayout.Label((application.singleRoomRequired?"需要单人房":"不要求单人房")+" · "+
                (application.acceptsShared?"可接受同住":"不接受同住")+" · "+application.reason,smallStyle);
            if(application.assignmentPolicyVersion>0)
            {
                GUILayout.Label("分配时记录：政策 v"+application.assignmentPolicyVersion+" · 总代价 "+application.assignmentScore.ToString("F2"),smallStyle);
                foreach(var cost in application.assignmentCosts)
                    GUILayout.Label(cost.ruleId+" "+cost.label+"："+cost.cost.ToString("F2"),smallStyle);
            }
            if(application.state=="已预留")
            {
                if(GUILayout.Button("取消预留",buttonStyle,GUILayout.Width(125)))CancelHousingReservation(application);
                return;
            }
            if(application.state!="待分房"&&application.state!="候补")return;
            bool wheel=GUILayout.Toggle(application.usesWheelchair,"本次申请使用轮椅（独立于护理等级）",toggleStyle);
            if(wheel!=application.usesWheelchair){application.usesWheelchair=wheel;HousingPolicyChanged("申请移动设备需求调整");}
            if(GUILayout.Button("按当前条款选择代价最低床位",buttonStyle,GUILayout.Width(275)))AutoReserveHousing(application);
            GUILayout.BeginHorizontal();GUILayout.Label("人工指定理由",smallStyle,GUILayout.Width(100));
            housingManualReason=GUILayout.TextField(housingManualReason,GUILayout.Width(500));GUILayout.EndHorizontal();
            GUILayout.Label("候选床位：可通行路径为地图单位；分数越低越符合条款。点击任意合格床位人工指定。",smallStyle);
            foreach(var option in HousingOptions(application))
            {
                GUILayout.BeginHorizontal();
                string title=option.roomId+" / "+option.bedId+" · "+(option.eligible?"得分 "+option.score.ToString("F2"):option.reason);
                if(option.eligible)
                {if(GUILayout.Button(title,buttonStyle,GUILayout.Width(320))&&
                    ReserveHousingBed(application,option.bedId,true,housingManualReason))housingManualReason="";}
                else GUILayout.Label(title,smallStyle,GUILayout.Width(320));
                if(GUILayout.Button(previewHousingBedId==option.bedId?"收起":"全距",buttonStyle,GUILayout.Width(60)))
                    previewHousingBedId=previewHousingBedId==option.bedId?"":option.bedId;
                GUILayout.Label("护士站 "+option.nurse.ToString("F0")+" · 餐厅 "+option.dining.ToString("F0")+
                    " · 电影 "+option.cinema.ToString("F0")+" · 舞台 "+option.stage.ToString("F0")+
                    " · 安静室 "+option.quiet.ToString("F0"),smallStyle);
                GUILayout.EndHorizontal();
                if(previewHousingBedId==option.bedId)
                {
                    foreach(var facility in option.facilities)
                        GUILayout.Label(facility.title+"："+JourneyEstimate(facility.distance,application.mobilitySupport,application.stamina),smallStyle);
                    foreach(var cost in option.costs)
                        GUILayout.Label(cost.ruleId+" · "+cost.label+"：代价 "+cost.cost.ToString("F2")+
                            (cost.reachable?"":"（不可达，不能获得远离奖励）"),smallStyle);
                    if(option.warning.Length>0)GUILayout.Label(option.warning,smallStyle);
                }
            }
        }
        void DrawHousingRules()
        {
            GUILayout.Label("分房条款 · 政策 v"+housingPolicyVersion,headStyle);
            GUILayout.Label("条款只影响新申请的建议排序；容量、单人房要求及同住意愿始终先检查。",smallStyle);
            GUILayout.Label("权重是玩家策略强度；总分表示政策代价，不能解释为心理、健康或临床效果。",smallStyle);
            foreach(var rule in housingRules.ToArray())
            {
                GUILayout.BeginHorizontal();
                if(GUILayout.Button(rule.enabled?"启用":"停用",buttonStyle,GUILayout.Width(75)))
                {rule.enabled=!rule.enabled;HousingPolicyChanged((rule.enabled?"启用":"停用")+rule.id);}
                GUILayout.Label(rule.id+" 如果 "+HousingAttributeLabel(rule.attribute)+(rule.atLeast?" ≥ ":" ≤ ")+rule.threshold+
                    " → "+HousingTargetLabel(rule.target)+(rule.near?"更近":"更远")+" · 强度 "+rule.weight+"/5",textStyle,GUILayout.Width(760));
                if(GUILayout.Button("编辑",buttonStyle,GUILayout.Width(80)))
                {housingEditingRuleId=rule.id;housingDraft=CopyHousingRule(rule);}
                if(GUILayout.Button("删除",buttonStyle,GUILayout.Width(80)))
                {RemoveHousingRule(rule.id);if(housingEditingRuleId==rule.id){housingDraft=null;housingEditingRuleId="";}}
                GUILayout.EndHorizontal();
            }
            if(housingDraft==null&&GUILayout.Button("增加新条款",buttonStyle,GUILayout.Width(150)))
            {housingEditingRuleId="";housingDraft=new HousingRule();}
            if(housingDraft==null)return;
            GUILayout.Space(8);GUILayout.Label(string.IsNullOrEmpty(housingEditingRuleId)?"新增条款":"编辑 "+housingEditingRuleId,headStyle);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("属性："+HousingAttributeLabel(housingDraft.attribute),buttonStyle,GUILayout.Width(210)))
            {
                housingDraft.attribute=NextHousingChoice(HousingRuleAttributes,housingDraft.attribute);
                housingDraft.threshold=housingDraft.attribute=="CareTier"||housingDraft.attribute=="MobilitySupport"?2:70;
            }
            if(GUILayout.Button(housingDraft.atLeast?"条件：≥":"条件：≤",buttonStyle,GUILayout.Width(105)))housingDraft.atLeast=!housingDraft.atLeast;
            int step=housingDraft.attribute=="CareTier"||housingDraft.attribute=="MobilitySupport"?1:10;
            int maximum=housingDraft.attribute=="CareTier"?2:housingDraft.attribute=="MobilitySupport"?3:100;
            if(GUILayout.Button("阈值 -"+step,buttonStyle,GUILayout.Width(105)))housingDraft.threshold=Mathf.Max(0,housingDraft.threshold-step);
            GUILayout.Label(housingDraft.threshold.ToString(),textStyle,GUILayout.Width(42));
            if(GUILayout.Button("+"+step,buttonStyle,GUILayout.Width(70)))housingDraft.threshold=Mathf.Min(maximum,housingDraft.threshold+step);
            if(GUILayout.Button("目标："+HousingTargetLabel(housingDraft.target),buttonStyle,GUILayout.Width(185)))
                housingDraft.target=NextHousingChoice(HousingRuleTargets,housingDraft.target);
            if(GUILayout.Button(housingDraft.near?"更近":"更远",buttonStyle,GUILayout.Width(85)))housingDraft.near=!housingDraft.near;
            if(GUILayout.Button("强度 -",buttonStyle,GUILayout.Width(85)))housingDraft.weight=Mathf.Max(1,housingDraft.weight-1);
            GUILayout.Label(housingDraft.weight+"/5",textStyle,GUILayout.Width(52));
            if(GUILayout.Button("+",buttonStyle,GUILayout.Width(50)))housingDraft.weight=Mathf.Min(5,housingDraft.weight+1);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("发布条款",buttonStyle,GUILayout.Width(120)))
            {
                bool done=string.IsNullOrEmpty(housingEditingRuleId)?AddHousingRule(housingDraft):UpdateHousingRule(housingDraft);
                if(done){housingDraft=null;housingEditingRuleId="";}
            }
            if(GUILayout.Button("取消编辑",buttonStyle,GUILayout.Width(120)))
            {housingDraft=null;housingEditingRuleId="";}
            GUILayout.EndHorizontal();
        }
        static HousingRule CopyHousingRule(HousingRule source)=>new HousingRule{id=source.id,attribute=source.attribute,
            target=source.target,threshold=source.threshold,weight=source.weight,atLeast=source.atLeast,
            near=source.near,enabled=source.enabled};
        static string NextHousingChoice(string[] choices,string value)=>choices[(Array.IndexOf(choices,value)+1+choices.Length)%choices.Length];
        static string HousingAttributeLabel(string value)=>value=="Stamina"?"体力":value=="CareTier"?"护理等级":
            value=="MobilitySupport"?"移动支持":value=="MovieInterest"?"电影兴趣":
            value=="PrivacyNeed"?"隐私需要":value=="CommunicationSupport"?"已评估沟通支持":"表达主动性";
        static string HousingTargetLabel(string value)=>value=="Nurse"?"护士站":value=="Dining"?"餐厅":
            value=="Cinema"?"电影院":value=="Stage"?"舞台":value=="KnownPeer"?"已知伙伴地点": "安静室";
    }
}
