using System;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        GUIStyle textStyle,smallStyle,headStyle,titleStyle,buttonStyle,tagStyle,toggleStyle,fieldStyle;
        Texture2D uiPixel,buttonIdle,buttonHover,buttonActive,fieldPaper;
        readonly Vector2[] columnScroll=new Vector2[4];
        Vector2 sideScroll,logScroll;
        int panel,roleFilter,taskFilter;
        bool showRoster,onlySelectedLogs=true,diaryOpen=true,diaryExpanded;
        string endpointInput="",modelInput="",keyInput="",apiMessage="";
        bool editingApi=>research==null&&diaryOpen&&panel==3;
        public bool EditingApi=>editingApi;
        public int RenderedGuiFrames {get;private set;}
        public bool DiaryOpen=>diaryOpen;
        public bool DiaryExpanded=>diaryExpanded;
        readonly Color paper=new Color(.96f,.965f,.94f),ink=new Color(.19f,.29f,.27f),green=new Color(.25f,.49f,.39f),amber=new Color(.66f,.40f,.16f);
        void UiStyles()
        {
            if(textStyle!=null)return;
            textStyle=new GUIStyle(GUI.skin.label){font=map.uiFont,fontSize=16,wordWrap=true,richText=false,normal={textColor=ink}};
            smallStyle=new GUIStyle(textStyle){fontSize=14,normal={textColor=new Color(.43f,.49f,.46f)}};
            headStyle=new GUIStyle(textStyle){fontSize=20,fontStyle=FontStyle.Bold};
            titleStyle=new GUIStyle(headStyle){fontSize=25};
            buttonStyle=new GUIStyle(GUI.skin.button){font=map.uiFont,fontSize=15,fixedHeight=30,wordWrap=true,
                border=new RectOffset(0,0,0,0),padding=new RectOffset(8,8,3,3)};
            toggleStyle=new GUIStyle(GUI.skin.toggle){font=map.uiFont,fontSize=15,wordWrap=true};
            fieldStyle=new GUIStyle(GUI.skin.textField){font=map.uiFont,fontSize=15,fixedHeight=28,
                border=new RectOffset(0,0,0,0),padding=new RectOffset(7,7,3,3)};
            tagStyle=new GUIStyle(smallStyle){alignment=TextAnchor.MiddleCenter,normal={textColor=Color.white}};
            uiPixel=SolidTexture(Color.white);
            buttonIdle=SolidTexture(new Color(.80f,.86f,.79f));
            buttonHover=SolidTexture(new Color(.69f,.79f,.70f));
            buttonActive=SolidTexture(new Color(.54f,.70f,.60f));
            fieldPaper=SolidTexture(new Color(.995f,.988f,.955f));
            buttonStyle.normal.background=buttonStyle.onNormal.background=buttonIdle;
            buttonStyle.hover.background=buttonStyle.onHover.background=buttonHover;
            buttonStyle.active.background=buttonStyle.onActive.background=buttonActive;
            buttonStyle.focused.background=buttonStyle.onFocused.background=buttonHover;
            buttonStyle.normal.textColor=buttonStyle.hover.textColor=buttonStyle.active.textColor=ink;
            buttonStyle.onNormal.textColor=buttonStyle.onHover.textColor=buttonStyle.onActive.textColor=ink;
            toggleStyle.normal.textColor=toggleStyle.onNormal.textColor=ink;
            fieldStyle.normal.background=fieldStyle.focused.background=fieldPaper;
            fieldStyle.normal.textColor=fieldStyle.focused.textColor=ink;
        }
        static Texture2D SolidTexture(Color color)
        {var texture=new Texture2D(1,1);texture.SetPixel(0,0,color);texture.Apply();return texture;}
        void Paint(Rect rect,Color color){Color previous=GUI.color;GUI.color=color;GUI.DrawTexture(rect,uiPixel);GUI.color=previous;}
        public void SetDiary(bool open,bool expanded=false)
        {diaryOpen=open;diaryExpanded=expanded;map.RefreshViewport();}
        void OpenPerson()
        {panel=0;showRoster=false;SetDiary(true,diaryExpanded);}
        void OnGUI()
        {
            if(!initialized)return;UiStyles();
            if(UnityEngine.Event.current.type==EventType.Repaint)RenderedGuiFrames++;
            if(research!=null){DrawResearchInterface();return;}
            Rect canvas=CareHomeLayout.Canvas(Screen.width,Screen.height);float scale=canvas.width/CareHomeLayout.Width;
            Paint(new Rect(0,0,Screen.width,canvas.y),Color.black);
            Paint(new Rect(0,canvas.yMax,Screen.width,Screen.height-canvas.yMax),Color.black);
            Paint(new Rect(0,canvas.y,canvas.x,canvas.height),Color.black);
            Paint(new Rect(canvas.xMax,canvas.y,Screen.width-canvas.xMax,canvas.height),Color.black);
            var previous=GUI.matrix;GUI.matrix=Matrix4x4.TRS(new Vector3(canvas.x,canvas.y,0),Quaternion.identity,Vector3.one*scale);
            float dockY=900-CareHomeLayout.DockHeight(diaryOpen,diaryExpanded);
            Paint(new Rect(0,0,1600,92),paper);Paint(new Rect(0,dockY,1600,900-dockY),paper);
            if(IsNight)Paint(new Rect(0,92,1600,dockY-92),new Color(.11f,.17f,.29f,.16f));
            GUI.Label(new Rect(20,12,460,34),"青禾养老院 / 自主照护模拟",titleStyle);
            GUI.Label(new Rect(20,51,460,28),ScenarioLabel+" · "+(IsNight?"夜班 · 安静时段":"日班 · 日常服务"),smallStyle);
            GUI.Label(new Rect(495,15,218,30),Clock,headStyle);
            if(GUI.Button(new Rect(716,12,65,32),paused?"继续":"暂停",buttonStyle))paused=!paused;
            for(int i=0;i<3;i++)if(GUI.Button(new Rect(790+i*57,12,51,32),new[]{"1×","3×","10×"}[i],buttonStyle))speed=new[]{1f,3f,10f}[i];
            if(GUI.Button(new Rect(971,12,95,32),"整层视图",buttonStyle))map.FitMap();
            GUI.Label(new Rect(495,53,580,26),(EffectiveSpeed<speed?"AI同步 1×":"速度 "+speed+"×")+" · AI "+llmDecisions+" / 计划 "+planDecisions+" / 回退 "+localDecisions+" · 排队 "+ai.Pending,smallStyle);
            var metrics=Metrics();
            GUI.Label(new Rect(1090,12,490,30),"待接 "+metrics.waiting+"  完成 "+metrics.completed+"  风评 "+reputation.ToString("F0"),headStyle);
            GUI.Label(new Rect(1090,51,490,28),"平均等待 "+metrics.meanWait.ToString("F0")+" 分 · "+ai.Status,smallStyle);
            DrawWorldLabels(canvas,scale);
            string[] tabs={"人物档案","任务看板","决策日记","实验设置","生活故事","研究模式","新版运营"};
            for(int i=0;i<tabs.Length;i++)if(GUI.Button(new Rect(16+i*106,dockY+8,100,30),(panel==i&&diaryOpen?"● ":"")+tabs[i],buttonStyle))
            {panel=i;showRoster=false;sideScroll=Vector2.zero;SetDiary(true,diaryExpanded);}
            GUI.Label(new Rect(770,dockY+11,510,27),lastEvent,smallStyle);
            if(GUI.Button(new Rect(1300,dockY+8,136,30),diaryExpanded?"标准日记栏":"展开日记栏",buttonStyle))SetDiary(true,!diaryExpanded);
            if(GUI.Button(new Rect(1446,dockY+8,138,30),diaryOpen?"收起 · Tab":"日记 · Tab",buttonStyle))SetDiary(!diaryOpen,diaryExpanded);
            if(diaryOpen)
            {
                float top=dockY+49,height=900-top-12;
                if(panel==0)DrawPerson(top,height);else if(panel==1)DrawTasks(top,height);else if(panel==2)DrawRecords(top,height);else if(panel==3)DrawSettings(top,height);else if(panel==4)DrawLife(top,height);else if(panel==5)DrawResearchLauncher(top,height);else DrawV2(top,height);
            }
            DrawInformationDossier();
            DrawConversationWindow();
            DrawCommitmentWindow();
            DrawFoundationWindow();
            GUI.matrix=previous;
        }
        void DrawWorldLabels(Rect canvas,float scale)
        {
            var a=agents[Mathf.Clamp(selectedAgent,0,agents.Count-1)];
            if(!a.body||!a.body.gameObject.activeInHierarchy)return;
            var p=map.mapCamera.WorldToScreenPoint(a.position+Vector2.up*1.2f);
            if(!map.mapCamera.pixelRect.Contains(p))return;
            float y=(Screen.height-p.y-canvas.y)/scale;
            Rect r=new Rect(Mathf.Clamp((p.x-canvas.x)/scale-55,0,1490),Mathf.Clamp(y-24,92,900-CareHomeLayout.DockHeight(diaryOpen,diaryExpanded)-25),110,24);
            Paint(r,green);GUI.Label(r,a.name,tagStyle);
        }
        void BeginColumn(int index,int count,float top,float height)
        {
            var area=CareHomeLayout.Column(index,count,top,height);Paint(area,new Color(.91f,.935f,.90f));
            area.x+=10;area.width-=20;area.y+=5;area.height-=10;GUILayout.BeginArea(area);
            columnScroll[index]=GUILayout.BeginScrollView(columnScroll[index]);
        }
        void EndColumn(){GUILayout.EndScrollView();GUILayout.EndArea();}
        void DrawPerson(float top,float height)
        {
            if(showRoster){DrawRoster(top,height);return;}
            var a=agents[Mathf.Clamp(selectedAgent,0,agents.Count-1)];
            BeginColumn(0,4,top,height);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("‹",buttonStyle,GUILayout.Width(30)))SelectRelative(-1);
            if(GUILayout.Button(RoleTabLabel(roleFilter),buttonStyle))
            {roleFilter=(roleFilter+1)%7;selectedAgent=agents.FindIndex(x=>(int)x.role==roleFilter);}
            if(GUILayout.Button("›",buttonStyle,GUILayout.Width(30)))SelectRelative(1);
            GUILayout.EndHorizontal();
            GUILayout.Label(a.name+"  "+a.id,headStyle);
            var portrait=CareHomeVisuals.Portrait(a.id);
            if(portrait!=null)
            {
                var imageRect=GUILayoutUtility.GetRect(100,105,GUILayout.Width(100),GUILayout.Height(105));
                Paint(imageRect,new Color(.89f,.92f,.86f));
                var spriteRect=portrait.textureRect;
                GUI.DrawTextureWithTexCoords(imageRect,portrait.texture,new Rect(spriteRect.x/portrait.texture.width,spriteRect.y/portrait.texture.height,
                    spriteRect.width/portrait.texture.width,spriteRect.height/portrait.texture.height),true);
            }
            GUILayout.Label(RoleName(a.role)+(a.role==CareRole.Device?"":" · "+a.age+"岁 · "+a.education),smallStyle);
            if(a.role!=CareRole.Device)GUILayout.Label(a.Personality.name+" · "+a.Personality.preference,textStyle);
            GUILayout.Label(a.history,smallStyle);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("所有角色",buttonStyle))showRoster=true;
            if(GUILayout.Button("资料/信息视角",buttonStyle))OpenInformationDossier(a);
            if(a.body&&GUILayout.Button("跟到此人",buttonStyle)){map.mapCamera.transform.position=new Vector3(a.position.x,a.position.y,-20);map.mapCamera.orthographicSize=13;}
            GUILayout.EndHorizontal();if(GUILayout.Button("交流记录与理解视角",buttonStyle))OpenConversationWindow(a);if(GUILayout.Button("承诺、返回与责任交接",buttonStyle))OpenCommitmentWindow(a);if(GUILayout.Button("生活经历、关系与空间",buttonStyle))OpenFoundationWindow(a);EndColumn();
            BeginColumn(1,4,top,height);GUILayout.Label("这个人知道什么",headStyle);
            if(a.role==CareRole.Resident)
            {
                GUILayout.Label("以下需求数值是研究者视角，不传给其他角色。",smallStyle);
                GUILayout.Label("照护档 "+CareTierName(a.careTier)+" · 下次巡视 "+ClockAt(a.nextRound),textStyle);
                GUILayout.Label("能力 自理"+a.abilities.selfCare+" 移动"+a.abilities.mobility+" 理解"+a.abilities.understanding+" 记忆"+a.abilities.memory,smallStyle);
                GUILayout.Label("听力"+a.abilities.hearing+" 视力"+a.abilities.vision+" 表达"+a.abilities.speechClarity,smallStyle);
                GUILayout.Label("支持计划 用餐"+a.mealSupport+" · 清洁"+a.hygieneSupport+" · 移动"+a.mobilitySupport,smallStyle);
                GUILayout.Label("房间/床位 "+a.roomId+" / "+a.bedId+" · "+(Home(a).capacity==2?"双人房":"单人房"),smallStyle);
                if(housingOperations)
                {
                    GUILayout.Label("体力 "+a.stamina.ToString("F0")+" · 情绪 "+a.mood.ToString("F0")+
                        " · 电影兴趣 "+a.movieInterest.ToString("F0"),smallStyle);
                    GUILayout.Label("隐私需要 "+a.privacyNeed.ToString("F0")+" · 表达主动性 "+a.communicationInitiative.ToString("F0")+
                        " · "+(a.acceptsShared?"接受同住":"不接受同住"),smallStyle);
                    var roommate=residents.FirstOrDefault(x=>x!=a&&x.roomId==a.roomId);
                    if(roommate!=null)GUILayout.Label("室友 "+roommate.name+" · 实际同房才产生互动",smallStyle);
                }
                if(a.hygieneAdvicePending)GUILayout.Label("护士建议：清洁支持"+a.hygieneAdvice+" · 待高级护士审核",smallStyle);
                Bar("饥饿",a.hunger);Bar("疲惫",a.tiredness);Bar("清洁需求",a.hygiene);Bar("孤独",a.loneliness);Bar("担忧",a.worry);Bar("不舒适",a.discomfort);
                GUILayout.Label("满意度 "+a.satisfaction.ToString("F0")+" / 100",textStyle);
            }
            if(a.role==CareRole.Caregiver)
            {
                GUILayout.Label("Lv."+a.level+" · 今日班次 "+ShiftLabel(a,Mathf.FloorToInt(minute/1440)%7),textStyle);
                GUILayout.Label("责任区："+ZoneName(a.workZone)+" · 工作倾向："+FocusName(a.workFocus),smallStyle);
                if(housingOperations)GUILayout.Label("照护技能 "+a.careSkill.ToString("F0")+" · 沟通技能 "+a.communicationSkill.ToString("F0"),smallStyle);
                GUILayout.Label(a.recruited?(IsOnDuty(a)?"在岗":"下班，已接任务会完成"):"可招募",textStyle);Bar("疲劳",a.fatigue);
                GUILayout.Label("岗位权限与等级影响可接任务及服务耗时；移动速度按行动方式。",smallStyle);
                if(!a.recruited&&GUILayout.Button("招募这位护工",buttonStyle))Recruit(caregivers.IndexOf(a));
            }
            if(a.role==CareRole.Nurse||a.role==CareRole.CareLead)
            {
                GUILayout.Label("Lv."+a.level+" · 今日班次 "+ShiftLabel(a,Mathf.FloorToInt(minute/1440)%7),textStyle);
                GUILayout.Label(StaffOnDuty(a)?"在岗":"非值班时段",smallStyle);Bar("疲劳",a.fatigue);
                GUILayout.Label(a.role==CareRole.CareLead?"协调交接、复核计划；专业任务需资格":"可执行日常照护、设备核实与支持评估",smallStyle);
            }
            if(a.role==CareRole.Manager)GUILayout.Label("调度策略："+PolicyName+" · 家属待回应"+families.Count(x=>x.familyConcernOpen),textStyle);
            if(a.role==CareRole.Device)GUILayout.Label(devicesEnabled?"设备已启用："+careDevices.Count+"条逻辑通道 · "+signals.Count+"条线索 · "+signalsVerified+"条已人工核实 · 离线"+careDevices.Count(x=>x.state=="offline"):"设备已关闭",textStyle);
            if(a.role==CareRole.Family)
            {
                GUILayout.Label("关联老人："+LinkedResident(a).name+" · "+FamilyStyleName(a.familyStyle)+"\n最近评分："+
                    (a.satisfaction<0?"未知":a.satisfaction.ToString("F0"))+" · 下次探访 "+ClockAt(a.nextVisit),textStyle);
                if(housingOperations)GUILayout.Label("可探访程度 "+a.familyAvailability.ToString("F0")+
                    " · 主动追问倾向 "+a.familyAdvocacy.ToString("F0"),smallStyle);
            }
            GUILayout.Space(8);GUILayout.Label("最近亲自接收的事实",textStyle);
            foreach(var known in a.memories.Skip(Math.Max(0,a.memories.Count-3)).Reverse())GUILayout.Label(known,smallStyle);
            EndColumn();BeginColumn(2,4,top,height);
            GUILayout.Label("这个人选择什么",headStyle);
            GUILayout.Label(a.pendingDecision?"正在请求 AI 决策…":a.activity,textStyle);
            GUILayout.Label("计划："+a.plan,textStyle);GUILayout.Label("来源："+a.lastSource,smallStyle);
            GUILayout.Label("理由："+a.lastReason,textStyle);
            if(a.wish!=null){GUILayout.Label("小愿望："+a.wish.title+" · "+a.wish.state,textStyle);GUILayout.Label(a.wish.source+" / "+a.wish.outcome,smallStyle);}
            if(!string.IsNullOrEmpty(a.speech))GUILayout.Label("“"+a.speech+"”",textStyle);
            if(a.taskId>=0){var t=Task(a.taskId);if(t!=null)GUILayout.Label("调试 T"+t.id+" · "+t.title+" · 难度 "+t.difficulty+" · "+TaskStateName(t.state),smallStyle);}
            EndColumn();BeginColumn(3,4,top,height);GUILayout.Label("实际发生什么",headStyle);
            if(a.role==CareRole.Resident&&residents.Contains(a))
            {
                int favorite=Array.IndexOf(a.trust,a.trust.Max());GUILayout.Label("最熟悉："+caregivers[favorite].name+" · 信任 "+a.trust[favorite].ToString("F0"),smallStyle);
                int friend=Array.IndexOf(a.friendship,a.friendship.Max());GUILayout.Label("聊天伙伴："+residents[friend].name+" · 熟悉度 "+a.friendship[friend].ToString("F0"),smallStyle);
                foreach(var need in needEpisodes.Where(x=>x.residentId==a.id).Reverse().Take(3))
                    GUILayout.Label("研究需要 N"+need.id+" "+NeedName(need.kind)+" · "+
                        (need.awaitingResolution?"等待复查":need.relieved<0?"未缓解":"已缓解")+" · "+
                        (need.firstReported<0?"未公开":"已公开"),smallStyle);
            }
            else if(a.role==CareRole.Resident)GUILayout.Label("正在到院与安顿，完成入住房间后才建立在院朋友记录。",smallStyle);
            foreach(var result in records.Where(x=>x.agentId==a.id&&x.source=="事实记录").Reverse().Take(3))
                GUILayout.Label(result.time+" · "+result.result,smallStyle);
            if(GUILayout.Button("查看此人的决策日记",buttonStyle)){panel=2;onlySelectedLogs=true;logScroll=Vector2.zero;}
            EndColumn();
        }
        void DrawRoster(float top,float height)
        {
            GUILayout.BeginArea(new Rect(16,top,1568,height));GUILayout.BeginHorizontal();
            for(int i=0;i<7;i++)if(GUILayout.Button(RoleTabLabel(i),buttonStyle))roleFilter=i;
            if(GUILayout.Button("返回档案",buttonStyle))showRoster=false;GUILayout.EndHorizontal();
            var pool=agents.Where(x=>(int)x.role==roleFilter).ToArray();
            sideScroll=GUILayout.BeginScrollView(sideScroll);
            for(int i=0;i<pool.Length;i+=8)
            {
                GUILayout.BeginHorizontal();for(int j=i;j<Math.Min(i+8,pool.Length);j++)
                {var a=pool[j];if(GUILayout.Button(a.id+" "+a.name+(IsCareStaff(a)?" Lv."+a.level:""),buttonStyle,GUILayout.Width(183))){selectedAgent=agents.IndexOf(a);showRoster=false;}}
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();GUILayout.EndArea();
        }
        void SelectRelative(int direction)
        {
            var pool=agents.Where(x=>(int)x.role==roleFilter).ToArray();int current=Array.IndexOf(pool,agents[selectedAgent]);
            selectedAgent=agents.IndexOf(pool[(Mathf.Max(0,current)+direction+pool.Length)%pool.Length]);
        }
        string RoleTabLabel(int role)=>role==0?"老人 "+residents.Count:role==1?"护工 "+caregivers.Count:role==2?"管理者":role==3?"设备":role==4?"家属 "+families.Count:role==5?"护士 "+nurses.Count:"护理主管";
        void Bar(string label,float value)
        {
            var r=GUILayoutUtility.GetRect(100,22);GUI.Label(new Rect(r.x,r.y,86,22),label,smallStyle);
            float width=Mathf.Max(1,r.width-124);Paint(new Rect(r.x+88,r.y+7,width,7),new Color(.80f,.85f,.80f));
            Paint(new Rect(r.x+88,r.y+7,width*Mathf.Clamp01(value/100),7),value>75?amber:green);
            GUI.Label(new Rect(r.x+r.width-32,r.y,32,22),value.ToString("F0"),smallStyle);
        }
        void DrawTasks(float top,float height)
        {
            GUILayout.BeginArea(new Rect(16,top,1568,height));
            GUILayout.Label("任务、线索与反馈  /  "+PolicyName+"  /  服务须到场并由老人反馈",headStyle);
            GUILayout.BeginHorizontal();
            for(int i=0;i<4;i++)if(GUILayout.Button(new[]{"全部工单","待处理","待反馈","设备线索"}[i],buttonStyle,GUILayout.Width(125)))taskFilter=i;
            GUILayout.Label("人工建议只生成核实任务，不直接判定线索真假",smallStyle);GUILayout.EndHorizontal();
            if(taskFilter==3)
            {
                sideScroll=GUILayout.BeginScrollView(sideScroll);
                foreach(var signal in signals.AsEnumerable().Reverse().Take(60))
                {
                    GUILayout.BeginHorizontal();RowCell("S"+signal.id+" · "+signal.kind+"\n"+ResidentOf(signal).name,250);
                    RowCell(signal.state+" · "+ClockAt(signal.detected)+"\n"+signal.deviceId,270);
                    RowCell("关联 T"+signal.taskId+"\n核实人 "+(string.IsNullOrEmpty(signal.verifiedBy)?"待定":signal.verifiedBy),290);
                    RowCell(signal.outcome,520);
                    if(signal.state!="verified"&&GUILayout.Button("建议核实",buttonStyle,GUILayout.Width(112)))SuggestSignalVerification(signal.id);
                    GUILayout.EndHorizontal();GUILayout.Space(5);
                }
                GUILayout.EndScrollView();GUILayout.EndArea();return;
            }
            GUILayout.BeginHorizontal();RowCell("任务 / 老人",280);RowCell("状态 / 执行人",280);RowCell("难度 / 等待",240);RowCell("服务结果",500);GUILayout.EndHorizontal();
            sideScroll=GUILayout.BeginScrollView(sideScroll);
            foreach(var t in tasks.Where(x=>taskFilter==0||taskFilter==1&&(x.state==CareTaskState.Waiting||x.state==CareTaskState.Travelling||x.state==CareTaskState.Serving)||taskFilter==2&&x.state==CareTaskState.AwaitingFeedback)
                .OrderBy(x=>x.state==CareTaskState.Completed||x.state==CareTaskState.Cancelled?1:0).ThenByDescending(x=>x.id).Take(60))
            {
                GUILayout.BeginHorizontal();RowCell("T"+t.id+" "+ResidentOf(t).name+" · "+t.title,280);
                RowCell(TaskStateName(t.state)+" / "+(Executor(t)!=null?Executor(t).name+(Partner(t)!=null?" + "+Partner(t).name:""):"未分配"),280);
                RowCell("难度 "+t.difficulty+" · 本次 "+Mathf.Max(0,(t.arrived>=0?t.arrived:t.completed>=0?t.completed:minute)-t.created).ToString("F0")+" 分"+
                    (t.firstCreated>=0&&t.created>t.firstCreated?"\n原始请求 "+ClockAt(t.firstCreated):""),240);
                RowCell((t.state==CareTaskState.Completed||t.state==CareTaskState.AwaitingFeedback?t.outcome+" · "+t.feedback:
                    t.state==CareTaskState.Serving?(housingOperations?t.workflowPhase+" · ":"")+"剩余 "+Mathf.CeilToInt(t.remaining)+" 分钟":"来源 "+t.source)+
                    (t.alerted?" · 设备已提醒":"")+(PrefersOnly(t)?" · 等待熟悉的"+caregivers[t.preferredCaregiver].name:""),500);
                if(GUILayout.Button("档案",buttonStyle,GUILayout.Width(75)))
                {
                    var person=ResidentOf(t);int active=agents.IndexOf(person);
                    if(active>=0){selectedAgent=active;roleFilter=0;OpenPerson();}
                    else{archivedSelectedId=person.id;panel=6;v2Page=7;v2Scroll=new Vector2(0,100000);SetDiary(true,true);}
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();GUILayout.EndArea();
        }
        void RowCell(string value,float width){GUILayout.Label(value,textStyle,GUILayout.Width(width),GUILayout.MinHeight(30));}
        void DrawRecords(float top,float height)
        {
            GUILayout.BeginArea(new Rect(16,top,1568,height));GUILayout.BeginHorizontal();
            GUILayout.Label("决策与事实日记",headStyle,GUILayout.Width(250));
            onlySelectedLogs=GUILayout.Toggle(onlySelectedLogs,"只看 "+agents[selectedAgent].name,toggleStyle,GUILayout.Width(290));
            GUILayout.Label("模型选择 / 计划执行 / 规则回退 / 实际结果均单独记录",smallStyle,GUILayout.Width(660));
            if(GUILayout.Button("保存档案与统计",buttonStyle))SaveSnapshot("手动导出");GUILayout.EndHorizontal();
            logScroll=GUILayout.BeginScrollView(logScroll);
            foreach(var r in records.Where(x=>!onlySelectedLogs||x.agentId==agents[selectedAgent].id).Reverse().Take(100))
            {
                GUILayout.BeginHorizontal();RowCell(r.time+"\n"+r.name+" · "+r.source,285);
                RowCell(r.action+"\n"+(r.reason??"")+(string.IsNullOrEmpty(r.candidates)?"":"\n候选："+(r.candidates.Length>115?r.candidates.Substring(0,115)+"…":r.candidates)),410);RowCell(r.speech??"",310);RowCell(r.result??"",480);GUILayout.EndHorizontal();
                GUILayout.Space(7);
            }
            GUILayout.EndScrollView();GUILayout.EndArea();
        }
        void DrawSettings(float top,float height)
        {
            BeginColumn(0,4,top,height);GUILayout.Label("对照情境",headStyle);
            GUILayout.Label("切换会保存本轮并从第1天08:00开始，预算跨情境累计。",smallStyle);
            for(int i=0;i<3;i++)if(GUILayout.Button(ScenarioNames[i],buttonStyle))StartScenario(i);
            GUILayout.Label(RunMechanismLabel+(CommunicationModelEnabled?"；第2步多轮交流启用":"；多轮交流关闭"),smallStyle);
            if(GUILayout.Button("第4–7步基础生活模型："+(FoundationEnabled?"开启":"关闭")+"（新局切换）",buttonStyle))
            {bool next=!FoundationEnabled;StartScenario(scenario,false,housingOperations);if(next){ConfigurePersonalInformation(true,out _);ConfigureExperimentControls(false,true,out _);ConfigureCommitmentModel(true,out _);}ConfigureFoundation(next,out var foundationMessage);lastEvent=foundationMessage;SaveSnapshot("新局基础模型配置");}
            if(GUILayout.Button(CommunicationModelEnabled?"新局：仅用第1步接触机制":"新局：启用第2步多轮交流",buttonStyle))
            {bool next=!CommunicationModelEnabled;StartScenario(scenario,false,housingOperations);if(next)ConfigurePersonalInformation(true,out _);ConfigureExperimentControls(LegacyWishesEnabled,next,out var conversationMessage);lastEvent=conversationMessage;SaveSnapshot("新局交流机制配置");}
            if(GUILayout.Button("承诺与交接："+(CommitmentModelEnabled?"开启":"关闭")+"（另开新局切换）",buttonStyle))
            {bool next=!CommitmentModelEnabled;StartScenario(scenario,false,housingOperations);if(next){ConfigurePersonalInformation(true,out _);ConfigureExperimentControls(LegacyWishesEnabled,true,out _);}ConfigureCommitmentModel(next,out var commitmentMessage);lastEvent=commitmentMessage;SaveSnapshot("新局承诺机制配置");}
            GUILayout.Label(PersonalInformationEnabled?"第1步：个人资料与独立信息视角启用":"兼容旧信息模式；旧档不自动改变机制",smallStyle);
            if(GUILayout.Button(PersonalInformationEnabled?"新局：使用旧信息模式":"新局：启用个人信息机制",buttonStyle))
            {bool next=!PersonalInformationEnabled;StartScenario(scenario,false,housingOperations);ConfigurePersonalInformation(next,out var informationMessage);lastEvent=informationMessage;SaveSnapshot("新局个人信息配置");}
            if(!FoundationEnabled&&GUILayout.Button(LegacyWishesEnabled?"新局：停用旧心愿":"新局：恢复旧心愿",buttonStyle))
            {bool next=!LegacyWishesEnabled;bool communication=CommunicationModelEnabled;StartScenario(scenario,false,housingOperations);ConfigureExperimentControls(next,communication,out var modeMessage);lastEvent=modeMessage;SaveSnapshot("新局机制配置");}
            bool enabled=GUILayout.Toggle(devicesEnabled,"启用设备 Agent",toggleStyle);if(enabled!=devicesEnabled)SetDevices(enabled);
            GUILayout.Label("巡视间隔 · 当前 "+Mathf.RoundToInt(roundScale*100)+"%",textStyle);
            GUILayout.BeginHorizontal();
            foreach(var value in new[]{.75f,1f,1.25f})if(GUILayout.Button(Mathf.RoundToInt(value*100)+"%",buttonStyle))SetRoundScale(value);
            GUILayout.EndHorizontal();
            GUILayout.Label("调短会增加巡视工作量；已有待办不撤销。",smallStyle);
            GUILayout.Label("设施开放量 · 不移动已有使用者",textStyle);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("娱乐室 "+loungeCapacity+" / 6",buttonStyle))SetFacilityCapacity("Lounge",loungeCapacity==6?4:6);
            if(GUILayout.Button("浴室 "+bathCapacity+" / 2",buttonStyle))SetFacilityCapacity("Bath",bathCapacity==2?1:2);
            GUILayout.EndHorizontal();EndColumn();
            BeginColumn(1,4,top,height);GUILayout.Label("调度与运行",headStyle);
            GUILayout.Label("当前策略："+PolicyName,textStyle);
            GUILayout.Label("手动策略保持到下一次四小时规划。旧AI请求不会覆盖设置。",smallStyle);
            GUILayout.BeginHorizontal();for(int i=0;i<3;i++)if(GUILayout.Button(new[]{"均衡","等待","能力"}[i],buttonStyle))SetPolicy(i);GUILayout.EndHorizontal();
            GUILayout.Label("护工排班 · 下个交接窗口生效",textStyle);
            for(int i=0;i<caregivers.Count;i++)
            {
                var carer=caregivers[i];GUILayout.BeginHorizontal();
                GUILayout.Label(carer.name+" Lv."+carer.level+" "+(carer.pendingShift>=0?"待切换":carer.nightShift?"夜班":"日班"),smallStyle,GUILayout.Width(190));
                if(GUILayout.Button(carer.nightShift?"改日班":"改夜班",buttonStyle,GUILayout.Width(105)))ScheduleCaregiverShift(i,!carer.nightShift);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                if(GUILayout.Button("责任区："+ZoneName(carer.workZone),buttonStyle,GUILayout.Width(150)))SetCaregiverZone(i,(carer.workZone+1)%3);
                if(GUILayout.Button("倾向："+FocusName(carer.workFocus),buttonStyle,GUILayout.Width(145)))SetCaregiverFocus(i,(carer.workFocus+1)%5);
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("点击人物查看档案 · Tab 日记栏\n滚轮缩放 / 中键平移 · Home 全景\n空格暂停 · H 房间标识",smallStyle);EndColumn();
            BeginColumn(2,4,top,height);GUILayout.Label("AI 接入",headStyle);
            bool apiEnabled=GUILayout.Toggle(ai.config.enabled,"启用真实模型决策",toggleStyle);if(apiEnabled!=ai.config.enabled)SetAIEnabled(apiEnabled);
            if(string.IsNullOrEmpty(endpointInput))endpointInput=ai.config.endpoint;if(string.IsNullOrEmpty(modelInput))modelInput=ai.config.model;
            GUILayout.Label("HTTPS 接口 / 模型 / 替换 Key（留空沿用）",smallStyle);
            endpointInput=GUILayout.TextField(endpointInput,fieldStyle);modelInput=GUILayout.TextField(modelInput,fieldStyle);keyInput=GUILayout.PasswordField(keyInput,'•',fieldStyle);
            if(GUILayout.Button("应用接口配置",buttonStyle))
            {if(ai.Configure(endpointInput,modelInput,string.IsNullOrWhiteSpace(keyInput)?ai.config.apiKey:keyInput,out apiMessage)){InvalidateAllDecisions();apiMessage="已应用；旧请求已作废";keyInput="";}}
            GUILayout.Label(apiMessage,smallStyle);EndColumn();
            BeginColumn(3,4,top,height);GUILayout.Label("预算与记录",headStyle);
            GUILayout.Label("照护参数 "+tuning.version+" · "+provenanceTuningSource,smallStyle);
            GUILayout.Label(ModelVersion+"\n距离：地图单位；1单位≈"+metresPerMapUnit.ToString("F3")+"米（假设）\n时间：模拟分钟；1倍理论每秒推进2模拟分钟，未作真实机构校准",smallStyle);
            var state=Metrics();GUILayout.Label("人工干预 "+interventions+" · 待反馈 "+state.awaitingFeedback+" · 未解决 "+state.unresolvedServices,textStyle);
            GUILayout.Label("本轮模型请求 "+requestsThisPeriod+" / "+tuning.modelRequestsPer4h+" · 留给事件 "+tuning.eventRequestReserve,smallStyle);
            GUILayout.Label("请求 "+ai.Requests+" / "+ai.requestLimit+" · 成功 "+ai.Successes+" · 失败 "+ai.Failures,textStyle);
            GUILayout.Label("报告 token "+ai.Tokens+" / "+ai.tokenLimit+"\n预算预留 "+ai.ReservedBudget+" · 未知用量保留 "+ai.UncertainTokens,smallStyle);
            GUILayout.Label("四小时规划 + 事实变化调整；稳定期间执行最近计划。超额明确标记规则回退。",smallStyle);
            if(GUILayout.Button("保存档案 / 日记 / CSV",buttonStyle))SaveSnapshot("手动导出");
            GUILayout.Label(storageStatus,smallStyle);GUILayout.Label(outputDirectory,smallStyle);EndColumn();
        }
        void DrawLife(float top,float height)
        {
            BeginColumn(0,3,top,height);GUILayout.Label("生活事件",headStyle);
            GUILayout.Label("愿望实现 "+wishesCompleted+" 次 · 伙伴会面 "+meetingsCompleted+" 次",smallStyle);
            bool automatic=GUILayout.Toggle(lifeEventsEnabled,"自动安排后续生活事件",toggleStyle);
            if(automatic!=lifeEventsEnabled){lifeEventsEnabled=automatic;Event(manager,"院长安排",automatic?"继续自动安排生活事件":"暂停新的自动生活事件，已发生的继续处理");Intervention("生活事件配置",automatic?"继续自动生成生活机会":"停止生成新的生活机会，已发生事件继续运行");}
            bool enabled=GUI.enabled;GUI.enabled=!IsNight&&ActiveLife("READING")==null&&minute-lastReading>=180;
            if(GUILayout.Button("院长安排一次读报时段",buttonStyle))StartLifeEvent("READING",manual:true);GUI.enabled=enabled;
            foreach(var e in lifeEvents.AsEnumerable().Reverse().Take(8))
            {GUILayout.Label(e.title+" · "+e.state,textStyle);GUILayout.Label(ClockAt(e.created)+" / "+e.description+"\n"+e.outcome,smallStyle);GUILayout.Space(5);}
            if(lifeEvents.Count==0)GUILayout.Label("生活事件会自动发生；第一次在开局45个模拟分钟后。",smallStyle);EndColumn();
            BeginColumn(1,3,top,height);GUILayout.Label("这一轮的小愿望",headStyle);
            foreach(var a in residents.Where(x=>x.wish!=null))
            {
                GUILayout.BeginHorizontal();GUILayout.Label(a.name+" · "+a.wish.state,textStyle);
                if(GUILayout.Button("档案",buttonStyle,GUILayout.Width(65))){selectedAgent=agents.IndexOf(a);roleFilter=0;OpenPerson();}GUILayout.EndHorizontal();
                GUILayout.Label(a.wish.title+"\n"+a.wish.source+" · "+a.wish.outcome,smallStyle);
            }
            EndColumn();BeginColumn(2,3,top,height);GUILayout.Label("关系与会面",headStyle);
            GUILayout.Label("娱乐室已预约 "+LoungeReservations()+" / "+loungeCapacity+" 位；接受邀请、双方到场并交流后才增加熟悉度。",smallStyle);
            foreach(var m in meetings.AsEnumerable().Reverse().Take(10))
            {GUILayout.Label(MeetingFrom(m).name+" ↔ "+MeetingTo(m).name+" · "+m.state,textStyle);GUILayout.Label(string.IsNullOrEmpty(m.outcome)?"等待真实行动结果":m.outcome,smallStyle);}
            foreach(var t in tasks.Where(x=>x.state==CareTaskState.Waiting&&PrefersOnly(x)).Take(5))
                GUILayout.Label(ResidentOf(t).name+"在等"+caregivers[t.preferredCaregiver].name+"；可继续等候、联系家属或接受其他护工。",smallStyle);
            EndColumn();
        }
    }
}
