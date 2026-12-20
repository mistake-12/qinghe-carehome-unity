using System;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        bool showFoundationWindow;
        string foundationPersonId="",surveyImportPath="",foundationUiStatus="";
        Vector2 foundationScroll;
        void OpenFoundationWindow(CareAgent actor){showInformationDossier=showConversationWindow=showCommitmentWindow=false;showFoundationWindow=true;foundationPersonId=actor.role==CareRole.Resident?actor.id:residents.FirstOrDefault()?.id??"";}
        void DrawFoundationWindow(){if(showFoundationWindow)GUI.ModalWindow(42713,new Rect(150,95,1300,700),DrawFoundationBody,"",GUIStyle.none);}
        void DrawFoundationBody(int id)
        {
            Paint(new Rect(0,0,1300,700),paper);GUILayout.BeginArea(new Rect(20,12,1260,674));GUILayout.BeginHorizontal();GUILayout.Label("生活经历、关系与空间 · 基础模型",headStyle);if(GUILayout.Button("关闭",buttonStyle,GUILayout.Width(90)))showFoundationWindow=false;GUILayout.EndHorizontal();
            GUILayout.Label("关系、适应指标与耗时均为假设。这里只展示所选老人的视角；公共活动组织和私人伙伴圈分别保存。",smallStyle);
            var resident=residents.FirstOrDefault(r=>r.id==foundationPersonId)??residents.FirstOrDefault();if(resident==null){GUILayout.EndArea();return;}foundationPersonId=resident.id;
            if(GUILayout.Button("当前人物："+resident.name+"　切换",buttonStyle))foundationPersonId=residents[(residents.IndexOf(resident)+1)%residents.Count].id;
            foundationScroll=GUILayout.BeginScrollView(foundationScroll);
            GUILayout.Label(FoundationContext(resident),textStyle);var adjustment=foundation.adjustment.FirstOrDefault(a=>a.residentId==resident.id);
            if(adjustment!=null)GUILayout.Label("实际经历计数指标：环境熟悉"+adjustment.orientation.ToString("F0")+" / 联系"+adjustment.connection.ToString("F0")+" / 自主选择"+adjustment.agency.ToString("F0")+"；最近来源"+adjustment.lastSource,smallStyle);
            foreach(var relation in resident.relations.Where(r=>r.kind=="company"||r.kind=="familiar").OrderByDescending(r=>r.value).Take(8))GUILayout.Label((Person(relation.otherId)?.name??relation.otherId)+" · "+(relation.kind=="company"?"愿意结伴":"熟悉")+" "+relation.value.ToString("F1"),textStyle);
            foreach(var option in Options(resident).Where(o=>o.id.StartsWith("FD_",StringComparison.Ordinal)))if(GUILayout.Button(option.description+"（玩家干预）",buttonStyle)){TryApplyChoice(resident,option.id);Intervention("生活操作",option.description);}
            foreach(var p in foundation.participation.Where(p=>p.residentId==resident.id).Reverse().Take(4))GUILayout.Label(p.sessionId+" · "+p.mode+" · 现场"+p.activeMinutes.ToString("F1")+"分钟 · "+p.outcome,smallStyle);
            GUILayout.Space(10);GUILayout.Label("每个公共场所：能到达 / 熟悉路线 / 所需支持",headStyle);GUILayout.Label(SpatialFoundationDossier(resident.id),textStyle);
            GUILayout.Space(10);GUILayout.Label("调查资料（研究者操作）",headStyle);GUILayout.Label(SurveySummary(),smallStyle);surveyImportPath=GUILayout.TextField(surveyImportPath??"",fieldStyle);
            if(GUILayout.Button("导入上述路径的匿名调查 JSON",buttonStyle))ImportSurveyDataset(surveyImportPath,out foundationUiStatus);GUILayout.Label(foundationUiStatus,smallStyle);
            GUILayout.EndScrollView();GUILayout.EndArea();
        }
    }
}
