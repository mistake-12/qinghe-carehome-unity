using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public CareResearchSession research {get;private set;}
        public bool researchUseAI=true, researchExperience=true;
        public int researchRequestLimit=8;
        public string researchOutput="", researchSaveStatus="尚未导出";
        int researchRequestStart,researchTokenStart,researchTicket=-1,researchSelection;
        float researchPendingSince;
        bool researchSaved, researchAiForRun, researchSuspendedMain;
        readonly List<ResearchMetrics> researchComparisons=new List<ResearchMetrics>();
        [Serializable] sealed class ResearchExport
        {
            public string version="need-visibility-pilot-v1", note="合成案例的机制试验；不代表真实机构效果。研究者全知状态不发送给护工。";
            public ResearchMetrics metrics;
            public List<ResearchResident> residents;
            public List<ResearchEvent> events;
        }
        public void BeginResearch(ResearchPolicy selected,bool useAI=true,bool experience=true)
        {
            if(!initialized)throw new InvalidOperationException("Initialize the nursing-home map first.");
            CloseResearch();SaveSnapshot("进入研究模式前保存");researchSuspendedMain=true;ai.CancelPending();
            research=new CareResearchSession(selected,seed,experience){caregiver=caregivers[0].name,caregiverLevel=caregivers[0].level};
            researchAiForRun=useAI;researchUseAI=useAI;researchExperience=experience;
            researchRequestStart=ai.Requests;researchTokenStart=ai.Tokens;researchTicket=-1;researchSaved=false;researchSelection=0;
            researchOutput=Path.Combine(Application.persistentDataPath,"CareHomeResearch",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
            researchSaveStatus="运行结束自动导出";
            foreach(var a in agents)if(a.body){a.route.Clear();a.actionUntil=0;a.taskId=-1;a.body.gameObject.SetActive(false);}
            for(int i=0;i<3;i++)
            {
                var a=residents[i];a.body.gameObject.SetActive(true);a.position=Home(a).servicePoint;a.body.position=a.position;
                // Names are mapped to the existing profiles; case goals remain synthetic.
                var r=research.residents[i];r.id=a.id;r.name=a.name;r.age=a.age;r.education=a.education;
                foreach(var memory in r.memories)memory.caregiver=research.caregiver;
            }
            var carer=caregivers[0];carer.body.gameObject.SetActive(true);carer.position=Facility("Nurse").servicePoint;carer.body.position=carer.position;
            carer.renderer.color=Color.white;
            Vector2 startingPoint=carer.position;
            research.travelDuration=(from,to)=>
            {
                Vector2 start=from<0?startingPoint:residents[from].position;
                var route=new Queue<Vector2>();if(!navigation.Find(start,residents[to].position,route))return float.PositiveInfinity;
                float length=0;foreach(var point in route){length+=Vector2.Distance(start,point);start=point;}
                return length/3.1f;
            };
            research.visitStarted=i=>{if(!Walk(carer,residents[i].position,"研究访问",0))throw new InvalidOperationException("Research caregiver cannot reach the room.");};
            paused=false;accumulator=0;SetDiary(true,true);panel=5;map.FitMap();
        }
        void CloseResearch()
        {
            if(research==null)return;
            if(!research.finished&&!research.cancelled)research.Cancel();
            ExportResearch();research=null;researchTicket=-1;if(ai)ai.CancelPending();
        }
        public void AdvanceResearch(float delta)
        {
            if(research==null||research.cancelled)return;
            if(research.finished){if(!researchSaved)ExportResearch();return;}
            if(research.pending!=null)
            {
                DispatchResearchDecision();return;
            }
            // Use the same path and speed as the real map. Never advance movement while an AI response is pending.
            float travelBefore=research.travelMinutes;
            research.Step(delta);
            if(research.travelMinutes>travelBefore)Move(caregivers[0],research.travelMinutes-travelBefore);
            minute=480+research.elapsed;
            DispatchResearchDecision();
            if(research.finished&&!researchSaved)ExportResearch();
        }
        void DispatchResearchDecision()
        {
            var session=research;var request=session?.pending;if(request==null)return;
            if(researchTicket==request.ticket)
            {
                if(Time.realtimeSinceStartup-researchPendingSince>50)
                {
                    ai.CancelPending();researchTicket=-1;
                    session.Accept(request.ticket,CareHomeAI.LocalChoice(request.options),"规则回退 · 研究请求超时");
                }
                return;
            }
            researchTicket=request.ticket;researchPendingSince=Time.realtimeSinceStartup;
            if(!researchAiForRun||ai.Requests-researchRequestStart>=researchRequestLimit)
            {
                session.Accept(request.ticket,CareHomeAI.LocalChoice(request.options),researchAiForRun?"规则回退 · 研究模式调用上限":"规则基线 · 未调用API");return;
            }
            ai.Decide(request.context,request.options,(answer,source)=>
            {
                if(research!=session||session.cancelled||session.finished)return;
                session.Accept(request.ticket,answer,source);
            },()=>research==session&&!session.cancelled&&!session.finished&&session.pending?.ticket==request.ticket,10);
        }
        ResearchMetrics ResearchMetrics()
        {
            var metric=research.Metrics();metric.requests=ai.Requests-researchRequestStart;metric.tokens=ai.Tokens-researchTokenStart;
            metric.mode=researchAiForRun?"混合：关键决策AI，上限后明确回退":"纯规则基线";metric.model=researchAiForRun?ai.config.model:"none";return metric;
        }
        public void ExportResearch()
        {
            if(research==null||string.IsNullOrEmpty(researchOutput))return;
            try
            {
                Directory.CreateDirectory(researchOutput);var metrics=ResearchMetrics();
                File.WriteAllText(Path.Combine(researchOutput,"research.json"),JsonUtility.ToJson(new ResearchExport{metrics=metrics,residents=research.residents,events=research.events},true),new UTF8Encoding(false));
                File.WriteAllLines(Path.Combine(researchOutput,"decisions.jsonl"),research.events.Select(e=>JsonUtility.ToJson(e)),new UTF8Encoding(false));
                const string header="policy,mode,seed,experience,complete,minutes,needs,expressed,discovered,fulfilled,confirmed,unmet,wrong_services,staff_minutes,travel_minutes,asking_minutes,service_minutes,mean_fulfilled_wait,llm_decisions,rule_decisions,requests,tokens\n";
                var c=CultureInfo.InvariantCulture;
                string row=string.Join(",",new[]{metrics.policy,metrics.mode,metrics.seed.ToString(),metrics.experienceEnabled.ToString(),metrics.complete.ToString(),metrics.duration.ToString("F2",c),metrics.needs.ToString(),metrics.expressed.ToString(),metrics.discovered.ToString(),metrics.fulfilled.ToString(),metrics.confirmed.ToString(),metrics.unmet.ToString(),metrics.wrongServices.ToString(),metrics.staffMinutes.ToString("F2",c),metrics.travelMinutes.ToString("F2",c),metrics.askingMinutes.ToString("F2",c),metrics.serviceMinutes.ToString("F2",c),metrics.meanFulfilledWait.ToString("F2",c),metrics.llmDecisions.ToString(),metrics.ruleDecisions.ToString(),metrics.requests.ToString(),metrics.tokens.ToString()});
                File.WriteAllText(Path.Combine(researchOutput,"metrics.csv"),header+row+"\n",new UTF8Encoding(true));
                if(research.finished&&!researchSaved)researchComparisons.Add(metrics);
                researchSaved=research.finished;researchSaveStatus="已导出："+researchOutput;
            }
            catch(Exception e){researchSaveStatus="导出失败："+e.GetType().Name;}
        }
        void ResearchControls()
        {
            GUILayout.Label("需求可见性 · 最小研究场景",headStyle);
            GUILayout.Label("3名老人 / 1名护工 / 4小时。复用当前地图。每次从相同合成案例开始。",textStyle);
            researchUseAI=GUILayout.Toggle(researchUseAI,"关键决策使用真实AI（每轮最多8次）",toggleStyle);
            researchExperience=GUILayout.Toggle(researchExperience,"既往照护经历影响表达",toggleStyle);
            GUILayout.Label("实际接口仍受实验设置中的开关、Key与总预算约束。未成功请求会明确显示规则回退。",smallStyle);
            for(int i=0;i<3;i++)if(GUILayout.Button(CareResearchSession.PolicyNames[i],buttonStyle))BeginResearch((ResearchPolicy)i,researchUseAI,researchExperience);
        }
        void DrawResearchLauncher(float top,float height)
        {
            BeginColumn(0,3,top,height);ResearchControls();
            GUILayout.Space(12);GUILayout.Label("第一部分 · 六人协作情境",headStyle);
            if(GUILayout.Button("开始6人 / 2护工 / 1护士研究情境",buttonStyle))
            {EndColumn();StartPilotScenario();return;}
            GUILayout.Label("同一层地图与自动决策引擎；保留三人需求可见性研究。",smallStyle);
            EndColumn();
            BeginColumn(1,3,top,height);GUILayout.Label("可以观察什么",headStyle);
            GUILayout.Label("① 明确请求取眼镜\n② 不说话，用动作示意取报纸\n③ 含蓄表达想有人陪伴\n\n护工可追问、暂缓、理解或误解；送毯不等于满足陪伴需要。",textStyle);
            GUILayout.Label("这些是合成案例；AI可以选择不同表达和行动。研究者看见的私有需求不会传给护工。",smallStyle);EndColumn();
            BeginColumn(2,3,top,height);GUILayout.Label("对照与记录",headStyle);
            GUILayout.Label("相同人手、相同四小时预算、保留常规巡视。询问和移动均消耗时间。比较发现、实际解决、老人确认及未满足需要。",textStyle);
            GUILayout.Label("记录会自动导出为 JSON / JSONL / CSV；规则测试与真实模型决策分别计数。",textStyle);
            GUILayout.Label("六人协作情境含明确标记的14:00家属探访和15:00家属电话机会。进入旧三人研究会保存当前主场景。",smallStyle);EndColumn();
        }
        void DrawResearchInterface()
        {
            Rect canvas=CareHomeLayout.Canvas(Screen.width,Screen.height);float scale=canvas.width/1600;
            Paint(new Rect(0,0,Screen.width,Screen.height),new Color(0,0,0,0));
            Paint(new Rect(0,0,Screen.width,canvas.y),Color.black);Paint(new Rect(0,canvas.yMax,Screen.width,Screen.height-canvas.yMax),Color.black);
            Paint(new Rect(0,canvas.y,canvas.x,canvas.height),Color.black);Paint(new Rect(canvas.xMax,canvas.y,Screen.width-canvas.xMax,canvas.height),Color.black);
            var matrix=GUI.matrix;GUI.matrix=Matrix4x4.TRS(new Vector3(canvas.x,canvas.y,0),Quaternion.identity,Vector3.one*scale);
            float dockY=900-CareHomeLayout.DockHeight(diaryOpen,diaryExpanded);
            Paint(new Rect(0,0,1600,92),paper);Paint(new Rect(0,dockY,1600,900-dockY),paper);
            var session=research;var metrics=ResearchMetrics();
            GUI.Label(new Rect(18,10,600,33),"需求可见性研究 / 3位老人 · 1名护工",titleStyle);
            GUI.Label(new Rect(18,49,750,30),CareResearchSession.PolicyNames[(int)session.policy]+" · "+ClockAt(480+session.elapsed)+" / 12:00",textStyle);
            GUI.Label(new Rect(780,10,800,30),"发现 "+metrics.discovered+" / 解决 "+metrics.fulfilled+" / 确认 "+metrics.confirmed+" / 未满足 "+metrics.unmet,headStyle);
            GUI.Label(new Rect(780,49,800,30),"真实AI决策 "+session.llmDecisions+" · 规则 "+session.ruleDecisions+" · 请求 "+metrics.requests+" · token "+metrics.tokens+" · "+(session.finished?"本轮已结束":session.pending!=null?"等待决策，模拟时钟暂停":session.phase),smallStyle);
            if(GUI.Button(new Rect(16,dockY+8,80,30),paused?"继续":"暂停",buttonStyle))paused=!paused;
            for(int i=0;i<3;i++)if(GUI.Button(new Rect(106+i*60,dockY+8,54,30),new[]{"1×","3×","10×"}[i],buttonStyle))speed=new[]{1f,3f,10f}[i];
            if(GUI.Button(new Rect(300,dockY+8,120,30),"导出研究记录",buttonStyle))ExportResearch();
            if(GUI.Button(new Rect(430,dockY+8,125,30),"回到24人模式",buttonStyle)){StartScenario(scenario);GUI.matrix=matrix;return;}
            if(GUI.Button(new Rect(565,dockY+8,100,30),"整层视图",buttonStyle))map.FitMap();
            GUI.Label(new Rect(680,dockY+10,620,28),"研究者视角：私有需求与护工所知并排显示",smallStyle);
            if(GUI.Button(new Rect(1310,dockY+8,125,30),diaryExpanded?"缩小日记栏":"展开日记栏",buttonStyle))SetDiary(true,!diaryExpanded);
            if(GUI.Button(new Rect(1445,dockY+8,139,30),diaryOpen?"收起 · Tab":"展开 · Tab",buttonStyle))SetDiary(!diaryOpen,diaryExpanded);
            if(diaryOpen)
            {
                float top=dockY+49,height=900-top-12;
                BeginColumn(0,4,top,height);ResearchControls();
                GUILayout.Label("本轮护工工时 "+metrics.staffMinutes.ToString("F1")+" / 240分钟",smallStyle);
                GUILayout.Label(researchSaveStatus,smallStyle);EndColumn();
                // Clicking a policy can replace the session while IMGUI is drawing.
                session=research;researchSelection=Mathf.Clamp(researchSelection,0,2);var person=session.residents[researchSelection];
                BeginColumn(1,4,top,height);GUILayout.Label("老人实际状态 · 研究者可见",headStyle);
                GUILayout.BeginHorizontal();for(int i=0;i<3;i++)if(GUILayout.Button(session.residents[i].name,buttonStyle))researchSelection=i;GUILayout.EndHorizontal();
                GUILayout.Label(person.name+" · "+person.personality,textStyle);GUILayout.Label("私有需要："+person.privateGoal,textStyle);
                GUILayout.Label("实际解决："+(person.fulfilledAt>=0?person.provider+" / "+person.fulfilledAt.ToString("F1")+"分":"尚未解决"),textStyle);
                GUILayout.Label("最近表达："+person.lastExpression,textStyle);
                foreach(var memory in person.memories.TakeLast(3))GUILayout.Label((memory.fixture?"[合成初始经历] ":"[本轮经历] ")+memory.eventText+" / "+memory.outcome,smallStyle);EndColumn();
                BeginColumn(2,4,top,height);GUILayout.Label("护工实际获得的信息",headStyle);
                GUILayout.Label("观察 / 听到："+person.observed,textStyle);GUILayout.Label("护工理解："+person.belief,textStyle);
                GUILayout.Label("确认："+person.confirmation,textStyle);GUILayout.Label("接触次数："+person.contacts,smallStyle);
                GUILayout.Label("已完成的本机试验",headStyle);
                foreach(var result in researchComparisons.TakeLast(4))GUILayout.Label(result.policy+" / "+result.mode+"\n解决"+result.fulfilled+"，未满足"+result.unmet+"，工时"+result.staffMinutes.ToString("F1"),smallStyle);EndColumn();
                BeginColumn(3,4,top,height);GUILayout.Label("决策与事实日记",headStyle);
                foreach(var entry in session.events.AsEnumerable().Reverse().Take(35))
                {GUILayout.Label(entry.minute.ToString("F1")+"分 · "+entry.actor+" · "+entry.source,smallStyle);GUILayout.Label((entry.action??entry.kind)+" · "+entry.result,textStyle);if(!string.IsNullOrEmpty(entry.reason))GUILayout.Label(entry.reason,smallStyle);GUILayout.Space(6);}
                EndColumn();
            }
            GUI.matrix=matrix;
        }
    }
}
