using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        string housingChangePerson="",housingChangeReason="本人希望调整居住安排",loadSavePath="",lifecycleStatus="",selectedConflict="",archivedSelectedId="";
        bool housingChangeConsent,conflictConsentA,conflictConsentB;
        void DrawLifecycleInterface()
        {
            GUILayout.Label("住宅管理、恢复存档与环境复核",headStyle);
            GUILayout.Label("搬房/退住需要本人明确同意；当前照护、探访与同行不会被瞬间清除。离院需要按观察截止记录，不冒充需求已缓解。",smallStyle);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("保存可恢复存档",buttonStyle,GUILayout.Width(230)))
            {SaveSnapshot("手动可恢复存档");loadSavePath=Path.Combine(outputDirectory,"savegame.json");lifecycleStatus=storageStatus;}
            if(GUILayout.Button("填入本局存档路径",buttonStyle,GUILayout.Width(220)))loadSavePath=Path.Combine(outputDirectory,"savegame.json");
            GUILayout.EndHorizontal();
            loadSavePath=GUILayout.TextField(loadSavePath);
            if(GUILayout.Button("查找最近的可恢复存档",buttonStyle,GUILayout.Width(280)))
            {
                string root=Path.Combine(string.IsNullOrEmpty(outputRootOverride)?Application.persistentDataPath:outputRootOverride,"CareHomeRuns");
                if(Directory.Exists(root))loadSavePath=Directory.GetFiles(root,"savegame.json",SearchOption.AllDirectories)
                    .Where(x=>!string.Equals(x,Path.Combine(outputDirectory,"savegame.json"),StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()??"";
            }
            if(GUILayout.Button("读取指定存档（成功后暂停）",buttonStyle,GUILayout.Width(300)))LoadPlayableSave(loadSavePath,out lifecycleStatus);
            GUILayout.Label(lifecycleStatus,smallStyle);
            if(!housingOperations){GUILayout.Label("请先在“入住与条款”开启动态运营。",textStyle);return;}
            if(GUILayout.Button("室友组合分房："+(housingPairAware?"启用":"关闭"),buttonStyle,GUILayout.Width(300)))
            {housingPairAware=!housingPairAware;HousingPolicyChanged("切换室友组合偏好");}
            GUILayout.Label("组合搜索在独立匹配基线上改进，最多5万节点；到限保留当前最好合法方案，不声称全局最优。",smallStyle);
            GUILayout.Label("S3 同时考虑预计巡视/接送工时，并约束协助需要较高或表达较少者的最差预计接触间隔不超过可行基线；预测只用公开评估与班表。",smallStyle);
            if(!residents.Any(x=>x.id==housingChangePerson))housingChangePerson=residents.FirstOrDefault()?.id??"";
            for(int row=0;row<residents.Count;row+=3)
            {
                GUILayout.BeginHorizontal();
                foreach(var r in residents.Skip(row).Take(3))
                    if(GUILayout.Button((housingChangePerson==r.id?"● ":"")+r.id+" "+r.name+" · "+r.bedId,buttonStyle,GUILayout.Width(360)))
                    {housingChangePerson=r.id;housingChangeConsent=false;}
                GUILayout.EndHorizontal();
            }
            var selected=residents.FirstOrDefault(x=>x.id==housingChangePerson);
            if(selected!=null)
            {
                GUILayout.Label("选择后逐人设置（护理等级与轮椅使用分别记录）",headStyle);
                bool wheel=GUILayout.Toggle(selected.usesWheelchair,"使用轮椅：分房须通过额外净空检查",toggleStyle);
                if(wheel!=selected.usesWheelchair){selected.usesWheelchair=wheel;HousingPolicyChanged("更新轮椅通行需求");}
                GUILayout.BeginHorizontal();
                GUILayout.Label("个人作息 "+selected.bedtime.ToString("F1")+" 时睡 / "+selected.wakeHour.ToString("F1")+" 时醒",textStyle,GUILayout.Width(390));
                if(GUILayout.Button("提前半小时",buttonStyle,GUILayout.Width(150)))selected.bedtime=Mathf.Max(18,selected.bedtime-.5f);
                if(GUILayout.Button("推迟半小时",buttonStyle,GUILayout.Width(150)))selected.bedtime=Mathf.Min(23.5f,selected.bedtime+.5f);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.Label("比例假设："+metresPerMapUnit.ToString("F3")+" 米/地图单位；暂停后可调整",textStyle,GUILayout.Width(580));
                bool enabled=GUI.enabled;GUI.enabled=paused;
                if(GUILayout.Button("比例 -0.025",buttonStyle,GUILayout.Width(160)))metresPerMapUnit=Mathf.Max(.05f,metresPerMapUnit-.025f);
                if(GUILayout.Button("比例 +0.025",buttonStyle,GUILayout.Width(160)))metresPerMapUnit=Mathf.Min(1,metresPerMapUnit+.025f);
                GUI.enabled=enabled;GUILayout.EndHorizontal();
                housingChangeReason=GUILayout.TextField(housingChangeReason);
                housingChangeConsent=GUILayout.Toggle(housingChangeConsent,"本人已明确同意本次搬房或退住",toggleStyle);
                if(GUILayout.Button("申请退住/转出",buttonStyle,GUILayout.Width(220)))
                    lifecycleStatus=RequestHousingChange(selected.id,"",housingChangeConsent,housingChangeReason,true)?"已进入退住流程":"未满足同意、原因或状态条件";
                foreach(var bed in HousingOptions(HousingProfile(selected)).Where(x=>x.eligible))
                    if(GUILayout.Button("申请搬到 "+bed.bedId+" · 代价 "+bed.score.ToString("F2"),buttonStyle,GUILayout.Width(360)))
                        lifecycleStatus=RequestHousingChange(selected.id,bed.bedId,housingChangeConsent,housingChangeReason)?"已预留搬房目标":"申请未通过";
                var geo=BedGeometry(selected.bedId);
                GUILayout.Label("场景比例假设 1 地图单位="+metresPerMapUnit+"米；轮椅路线 "+geo.route+" / 1.525米转弯 "+geo.turning+" / 0.76×1.22米床边空间 "+geo.bedside,textStyle);
                GUILayout.Label("仅二维碰撞与净空筛查，未核验门扇、坡度、三维高度或真实建筑；未通过不会显示为合规。",smallStyle);
                var env=roomEnvironment.FirstOrDefault(x=>x.roomId==selected.roomId);
                if(env!=null)GUILayout.Label("估计声级 "+env.noiseDb.ToString("F1")+"dB · 房内采样可见率 "+(env.beds.FirstOrDefault(x=>x.bedId==selected.bedId)?.visibleFraction??0).ToString("P0")+
                    " · 累计睡眠 "+selected.sleepMinutes.ToString("F0")+"分钟 · 噪声觉醒 "+selected.nightAwakenings,textStyle);
            }
            foreach(var e in lifecycle.AsEnumerable().Reverse().Take(15))GUILayout.Label(e.residentId+" · "+e.kind+" · "+e.state+" · "+e.detail,smallStyle);
            GUILayout.Label("室友共同协商",headStyle);
            foreach(var c in roommateConflicts.Where(x=>x.state!="已协商"&&x.state!="已结束").Take(12).ToArray())
            {
                GUILayout.Label(c.aId+" / "+c.bId+" · "+c.state+" · 共同暴露 "+c.sharedMinutes.ToString("F0")+"分钟",textStyle);
                if(c.state=="待调解"&&GUILayout.Button("安排到场调解",buttonStyle,GUILayout.Width(200)))MediateRoommates(c.id);
                if(c.state=="待双方确认")
                {
                    if(GUILayout.Button("选择此项协商结果",buttonStyle,GUILayout.Width(240))){selectedConflict=c.id;conflictConsentA=conflictConsentB=false;}
                    if(selectedConflict==c.id)
                    {
                        conflictConsentA=GUILayout.Toggle(conflictConsentA,c.aId+" 同意安静时段",toggleStyle);
                        conflictConsentB=GUILayout.Toggle(conflictConsentB,c.bId+" 同意安静时段",toggleStyle);
                        if(GUILayout.Button("记录双方协商结果",buttonStyle,GUILayout.Width(240)))
                        {if(ConfirmRoommateAgreement(c.id,conflictConsentA,conflictConsentB)){selectedConflict="";conflictConsentA=conflictConsentB=false;}}
                    }
                }
            }
            GUILayout.Label("已离院档案（只读）",headStyle);
            foreach(var r in departedAgents.Where(x=>x.role==CareRole.Resident).Reverse().Take(24))
                if(GUILayout.Button(r.id+" "+r.name+" · 历史档案",buttonStyle,GUILayout.Width(360)))archivedSelectedId=r.id;
            var archived=departedAgents.FirstOrDefault(x=>x.id==archivedSelectedId);
            if(archived!=null)
            {
                GUILayout.Label(archived.id+" "+archived.name+" · 已离院；历史需要和关系仍属于此人",textStyle);
                foreach(var o in occupancyRecords.Where(x=>x.residentId==archived.id))
                    GUILayout.Label(o.bedId+" · "+ClockAt(o.from)+" → "+(o.to>=0?ClockAt(o.to):"记录未闭合")+" · "+o.reason,smallStyle);
                var history=needEpisodes.Where(x=>x.residentId==archived.id).ToArray();
                GUILayout.Label("需要记录 "+history.Length+" · 观察截止 "+history.Count(x=>x.censoredAt>=0)+" · 未缓解观察时间 "+history.Sum(x=>Mathf.Max(0,NeedStop(x)-x.emerged)).ToString("F0")+" 分钟",smallStyle);
            }
        }
    }
}
