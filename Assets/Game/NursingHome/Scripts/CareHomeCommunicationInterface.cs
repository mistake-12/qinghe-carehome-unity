using System;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        bool showConversationWindow;
        string selectedConversationId="",conversationObserverId="RESEARCHER",conversationResidentId="";
        Vector2 conversationScroll;
        void OpenConversationWindow(CareAgent actor)
        {
            showInformationDossier=showCommitmentWindow=showFoundationWindow=false;showConversationWindow=true;
            var c=conversations.LastOrDefault(x=>InConversation(x,actor))??conversations.LastOrDefault();selectedConversationId=c?.id??"";
            conversationResidentId=actor.role==CareRole.Resident?actor.id:residents.FirstOrDefault()?.id??"";conversationObserverId="RESEARCHER";conversationScroll=Vector2.zero;
        }
        void DrawConversationWindow()
        {if(showConversationWindow)GUI.ModalWindow(42711,new Rect(140,100,1320,690),DrawConversationWindowBody,"",GUIStyle.none);}
        void DrawConversationWindowBody(int window)
        {
            Paint(new Rect(0,0,1320,690),paper);GUILayout.BeginArea(new Rect(20,14,1280,662));
            GUILayout.BeginHorizontal();GUILayout.Label("交流记录 · 表达、理解与处理",headStyle);if(GUILayout.Button("关闭",buttonStyle,GUILayout.Width(90)))showConversationWindow=false;GUILayout.EndHorizontal();
            GUILayout.Label(CommunicationModelEnabled?"多轮交流已启用。专注交谈占用双方时间；提交服务队列不代表护理完成。":"当前为兼容机制，历史交流可以查看；另开新局启用第2步。",smallStyle);
            var current=conversations.FirstOrDefault(x=>x.id==selectedConversationId)??conversations.LastOrDefault();
            if(current!=null)
            {
                selectedConversationId=current.id;var rows=conversations.OrderByDescending(x=>x.created).ToArray();
                GUILayout.BeginHorizontal();
                if(GUILayout.Button("交流："+current.id+"　切换",buttonStyle)){selectedConversationId=rows[(Array.IndexOf(rows,current)+1)%rows.Length].id;conversationScroll=Vector2.zero;}
                var viewers=new[]{"RESEARCHER",current.initiatorId,current.partnerId}.Concat(agents.Select(x=>x.id)).Distinct().ToArray();
                var observer=agents.FirstOrDefault(x=>x.id==conversationObserverId);
                if(GUILayout.Button("视角："+(conversationObserverId=="RESEARCHER"?"研究者":observer?.name??conversationObserverId)+"　切换",buttonStyle))
                {conversationObserverId=viewers[(Array.IndexOf(viewers,conversationObserverId)+1)%viewers.Length];conversationScroll=Vector2.zero;}
                GUILayout.EndHorizontal();
                conversationScroll=GUILayout.BeginScrollView(conversationScroll);GUILayout.Label(ConversationDossier(current.id,conversationObserverId),textStyle);
                if(current.state==CareConversationState.Paused&&CommunicationModelEnabled&&GUILayout.Button("建议本人重新联系（玩家干预）",buttonStyle))
                {bool resumed=ResumeCareConversation(current.id,current.initiatorId);Intervention("重新联系建议",current.id+(resumed?" 已重新发出邀请":" 当前尚不能重新联系，事项保持待续"));}
                GUILayout.EndScrollView();
            }
            else GUILayout.Label("目前还没有多轮交流记录。让角色发起请求，或观察实际到场后的巡视接触。",textStyle);
            var resident=residents.FirstOrDefault(x=>x.id==conversationResidentId)??residents.FirstOrDefault();
            if(resident!=null&&CommunicationModelEnabled)
            {
                GUILayout.Label("可选的人工观察入口（自动角色也有这些合法候选）：",smallStyle);
                var peer=residents.FirstOrDefault(x=>x!=resident&&FreeForConversation(x)&&ActualContact(resident,x));GUILayout.BeginHorizontal();
                if(GUILayout.Button("住民："+resident.name+"　切换",buttonStyle))conversationResidentId=residents[(residents.IndexOf(resident)+1)%residents.Count].id;
                foreach(var purpose in new[]{CareConversationPurpose.Greeting,CareConversationPurpose.SharePreference,CareConversationPurpose.QuietCompany})
                    if(GUILayout.Button(purpose==CareConversationPurpose.Greeting?"向身边的人问候":purpose==CareConversationPurpose.SharePreference?"分享活动偏好":"邀请安静陪伴",buttonStyle))
                    {var c=peer==null?null:BeginSocialConversation(resident.id,peer.id,purpose);Intervention("交流观察",c==null?"当前没有可实际接触且空闲的对象":c.id+" 已发起，仍由对方决定回应");if(c!=null)selectedConversationId=c.id;}
                GUILayout.EndHorizontal();
            }
            GUILayout.EndArea();
        }
    }
}
