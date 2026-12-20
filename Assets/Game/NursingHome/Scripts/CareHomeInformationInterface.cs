using System;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        bool showInformationDossier;
        public bool InformationDossierOpen=>showInformationDossier||showConversationWindow||showCommitmentWindow||showFoundationWindow;
        string informationResidentId="",informationObserverId="RESEARCHER";
        Vector2 informationScroll;
        public string PersonalInformationDossier(string residentId,string observerId)
        {
            var resident=residents.FirstOrDefault(x=>x.id==residentId);if(resident==null)return "住民不在当前院内，历史资料保留在离院档案。";
            bool researcher=observerId=="RESEARCHER";var observer=agents.FirstOrDefault(x=>x.id==observerId);
            if(!researcher&&observer==null)return "没有合法观察者，未展示私人资料。";
            var text=new StringBuilder();text.AppendLine(researcher?"研究者视角：含内部状态与发送者意图，不能作为角色已知资料。":"观察者："+observer.name+"；只展示其获知的资料，判断可能过时或有误。");
            if(researcher||observer==resident||IsCareStaff(observer))
            {
                var p=resident.communicationProfile;
                text.AppendLine("沟通支持："+CommunicationChannelName(p.preferredChannel)+"；短句"+p.shortSentences+"；是非支持"+p.yesNoSupport+"；额外回应时间"+p.extraResponseTime+"；偏好熟人"+p.familiarPartnerPreferred);
                text.AppendLine("可用工具：助听器"+p.hearingAidAvailable+"；眼镜"+p.glassesAvailable+"；大字"+p.largePrint+"。没有因能力较低而自动假定工具已配备。");
                text.AppendLine("支持档案来源："+p.sourceKind+" / "+p.sourceId+"；时间"+(p.assessedAt<0?"未知":ClockAt(p.assessedAt))+"；"+p.note);
                text.AppendLine("能力仍读取原字段：听力"+resident.abilities.hearing+"、理解"+resident.abilities.understanding+"、记忆"+resident.abilities.memory+"、视力"+resident.abilities.vision+"、表达"+resident.abilities.speechClarity+"；护理、行动支持和沟通支持分别记录。");
            }
            else text.AppendLine("未向此观察者开放完整护理支持档案；亲自接收的信息见下方。");
            var facts=researcher?resident.personalFacts:VisiblePersonalFacts(observer,resident);
            text.AppendLine("\n个人偏好与背景（合成资料不冒充访谈）：");
            if(facts.Count==0)text.AppendLine("尚未获知；不按人格标签替本人填偏好。");
            foreach(var fact in facts)text.AppendLine(fact.key+" = "+fact.value+"；来源"+fact.sourceKind+" / "+fact.sourceId+"；取得时间"+(fact.obtainedAt<0?"未知":ClockAt(fact.obtainedAt)));
            if(researcher||observer==resident)
            {
                text.AppendLine("\n本人最近的主观感受记录（未刷新时可过时）：");
                foreach(var feeling in resident.selfPerceptions)text.AppendLine(feeling.kind+"："+feeling.feeling+"；"+ClockAt(feeling.updatedAt));
            }
            if(researcher)text.AppendLine("\n研究者内部数值："+string.Join("；",TrackedNeeds.Select(k=>k+"="+RemainingNeed(resident,k).ToString("F0")))+"。数值不发送给其他角色。");
            else
            {
                text.AppendLine("\n此观察者的需要判断：");
                foreach(string kind in TrackedNeeds)
                {
                    var view=KnownNeed(observer,resident,kind);text.AppendLine(kind+"："+NeedViewStateName(view.state)+"；依据"+view.cue+"；来源"+view.sourceKind+" / "+view.sourceId+"；"+(view.observedAt<0?"尚无记录":ClockAt(view.observedAt)));
                }
                foreach(var receipt in observer.informationReceipts.Where(x=>x.residentId==resident.id).Reverse().Take(5))text.AppendLine("亲自收到："+receipt.text+"；渠道"+CommunicationChannelName(receipt.channel)+"；"+ClockAt(receipt.receivedAt));
            }
            return text.ToString();
        }
        void OpenInformationDossier(CareAgent selected)
        {
            showConversationWindow=showCommitmentWindow=showFoundationWindow=false;
            informationResidentId=selected.role==CareRole.Resident?selected.id:residents.FirstOrDefault()?.id??"";
            informationObserverId=selected.role==CareRole.Resident?"RESEARCHER":selected.id;informationScroll=Vector2.zero;showInformationDossier=true;
        }
        void DrawInformationDossier()
        {
            if(!showInformationDossier)return;
            GUI.ModalWindow(42710,new Rect(180,100,1240,680),DrawInformationDossierBody,"",GUIStyle.none);
        }
        void DrawInformationDossierBody(int windowId)
        {
            var resident=residents.FirstOrDefault(x=>x.id==informationResidentId);
            var rect=new Rect(0,0,1240,680);Paint(rect,paper);GUILayout.BeginArea(new Rect(20,14,1200,652));
            GUILayout.BeginHorizontal();GUILayout.Label("个人资料与信息视角",headStyle);if(GUILayout.Button("关闭",buttonStyle,GUILayout.Width(90)))showInformationDossier=false;GUILayout.EndHorizontal();
            if(resident==null){GUILayout.Label("当前没有可查看的住民。",textStyle);GUILayout.EndArea();return;}
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("住民："+resident.name+"　切换",buttonStyle))
            {informationResidentId=residents[(residents.IndexOf(resident)+1)%residents.Count].id;informationScroll=Vector2.zero;}
            var viewers=new[]{"RESEARCHER",resident.id}.Concat(agents.Where(x=>x!=resident).Select(x=>x.id)).ToArray();
            var observer=agents.FirstOrDefault(x=>x.id==informationObserverId);
            if(GUILayout.Button("视角："+(informationObserverId=="RESEARCHER"?"研究者":observer?.name??"未知")+"　切换",buttonStyle))
            {informationObserverId=viewers[(Array.IndexOf(viewers,informationObserverId)+1)%viewers.Length];informationScroll=Vector2.zero;}
            GUILayout.EndHorizontal();
            GUILayout.Label(PersonalInformationEnabled?(CommunicationModelEnabled?"第2步多轮交流启用；长期承诺与交接留待第3步。":"第1步信息机制启用；本局未启用多轮交流。 "):"第0步兼容模式；新资料不参与行为判断，旧档补充项保留未知来源。",smallStyle);
            informationScroll=GUILayout.BeginScrollView(informationScroll);
            GUILayout.Label(PersonalInformationDossier(resident.id,informationObserverId),textStyle);
            if(informationObserverId=="RESEARCHER")
            {
                GUILayout.Space(12);GUILayout.Label("研究者配置（记录为玩家干预，不是机构评估）",headStyle);
                var profile=JsonUtility.FromJson<CareCommunicationProfile>(JsonUtility.ToJson(resident.communicationProfile));
                bool changed=false;GUILayout.BeginHorizontal();
                if(GUILayout.Button("渠道："+CommunicationChannelName(profile.preferredChannel),buttonStyle)){profile.preferredChannel=(CareCommunicationChannel)(((int)profile.preferredChannel+1)%4);changed=true;}
                if(GUILayout.Button("助听器："+(profile.hearingAidAvailable?"可用":"未配置"),buttonStyle)){profile.hearingAidAvailable=!profile.hearingAidAvailable;changed=true;}
                if(GUILayout.Button("大字："+(profile.largePrint?"使用":"未配置"),buttonStyle)){profile.largePrint=!profile.largePrint;changed=true;}
                GUILayout.EndHorizontal();GUILayout.BeginHorizontal();
                if(GUILayout.Button("短句："+profile.shortSentences,buttonStyle)){profile.shortSentences=!profile.shortSentences;changed=true;}
                if(GUILayout.Button("是非支持："+profile.yesNoSupport,buttonStyle)){profile.yesNoSupport=!profile.yesNoSupport;changed=true;}
                if(GUILayout.Button("额外回应时间："+profile.extraResponseTime,buttonStyle)){profile.extraResponseTime=!profile.extraResponseTime;changed=true;}
                GUILayout.EndHorizontal();
                if(GUILayout.Button("切换个人活动偏好（保留他人已知旧版本）",buttonStyle))
                {var kinds=new[]{"Cinema","Quiet","Music","Social"};var current=resident.personalFacts.FirstOrDefault(x=>x.key=="activity")?.value;UpdatePersonalActivityPreference(resident.id,kinds[(Array.IndexOf(kinds,current)+1)%kinds.Length],out var preferenceMessage);lastEvent=preferenceMessage;}
                if(changed){UpdateCommunicationProfile(resident.id,profile,out var message);lastEvent=message;}
            }
            GUILayout.EndScrollView();GUILayout.EndArea();
        }
    }
}
