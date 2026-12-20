using System;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        bool showCommitmentWindow;
        string selectedCommitmentId="",commitmentObserverId="RESEARCHER";
        Vector2 commitmentScroll;
        void OpenCommitmentWindow(CareAgent a){showInformationDossier=showConversationWindow=showFoundationWindow=false;showCommitmentWindow=true;selectedCommitmentId=commitments.LastOrDefault(p=>p.residentId==a.id||p.responsibleId==a.id)?.id??commitments.LastOrDefault()?.id??"";commitmentObserverId="RESEARCHER";}
        void DrawCommitmentWindow(){if(showCommitmentWindow)GUI.ModalWindow(42712,new Rect(150,100,1300,690),DrawCommitmentBody,"",GUIStyle.none);}
        void DrawCommitmentBody(int window)
        {
            Paint(new Rect(0,0,1300,690),paper);GUILayout.BeginArea(new Rect(20,14,1260,662));GUILayout.BeginHorizontal();GUILayout.Label("承诺、返回与责任交接",headStyle);if(GUILayout.Button("关闭",buttonStyle,GUILayout.Width(90)))showCommitmentWindow=false;GUILayout.EndHorizontal();
            GUILayout.Label("时间窗为模拟假设；过期不会自动完成。交班资料须实际读取并接下，才变更责任人。",smallStyle);
            var p=Commitment(selectedCommitmentId)??commitments.LastOrDefault();
            if(p==null){GUILayout.Label("尚无承诺记录。观察角色听清请求后明确答应或约定稍后返回。",textStyle);GUILayout.EndArea();return;}
            selectedCommitmentId=p.id;GUILayout.BeginHorizontal();
            if(GUILayout.Button("事项："+p.id+"　切换",buttonStyle))selectedCommitmentId=commitments[(commitments.IndexOf(p)+1)%commitments.Count].id;
            var people=new[]{"RESEARCHER"}.Concat(agents.Select(a=>a.id)).ToArray();var viewer=Person(commitmentObserverId);
            if(GUILayout.Button("视角："+(commitmentObserverId=="RESEARCHER"?"研究者":viewer?.name??commitmentObserverId)+"　切换",buttonStyle))commitmentObserverId=people[(Array.IndexOf(people,commitmentObserverId)+1)%people.Length];GUILayout.EndHorizontal();
            commitmentScroll=GUILayout.BeginScrollView(commitmentScroll);GUILayout.Label(CommitmentDossier(p.id,commitmentObserverId),textStyle);
            if(CommitmentModelEnabled&&commitmentObserverId!="RESEARCHER"&&viewer!=null)
                foreach(var option in Options(viewer).Where(o=>o.id.StartsWith("PC_",StringComparison.Ordinal)||o.id.StartsWith("HO_",StringComparison.Ordinal)))
                    if(GUILayout.Button(option.description+"（玩家干预）",buttonStyle)){bool done=TryApplyChoice(viewer,option.id);Intervention("责任事项操作",done?option.description:"条件变化，未执行");}
            GUILayout.Space(12);GUILayout.Label("护理中短谈（与服务时间重合，不额外累加人员分钟）",headStyle);
            foreach(var b in briefTalks.Where(b=>b.residentId==p.residentId&&(commitmentObserverId=="RESEARCHER"||b.residentId==commitmentObserverId||b.staffId==commitmentObserverId)).Reverse().Take(5))GUILayout.Label(b.id+" / T"+b.taskId+" · "+b.state+" · 重合"+b.activeMinutes.ToString("F1")+"模拟分钟",smallStyle);
            GUILayout.EndScrollView();GUILayout.EndArea();
        }
    }
}
