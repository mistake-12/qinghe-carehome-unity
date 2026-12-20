using System;
using System.Collections.Generic;
using System.Linq;

namespace CareHome
{
    public enum ResearchPolicy { Reactive, AskDuringRounds, QuietFollowUp }
    public enum ResearchNeed { None, Glasses, Newspaper, Company, Blanket }

    [Serializable] public sealed class ResearchMemory
    {
        public string caregiver, eventText, outcome;
        public float minute;
        public int effect;
        public bool fixture;
    }

    [Serializable] public sealed class ResearchResident
    {
        public string id, name, personality, education, privateGoal, hint, gesture;
        public int age;
        public ResearchNeed need;
        public float expression, expressedAt=-1, discoveredAt=-1, fulfilledAt=-1, confirmedAt=-1;
        public string lastExpression="未表达", observed="尚未接触", belief="未知", confirmation="尚未询问", provider="";
        public bool requestPending, gestureVisible, everExpressed;
        public int contacts, retries;
        public float nextRound, lastContact, nextRetry=65;
        public List<ResearchMemory> memories=new List<ResearchMemory>();
    }

    [Serializable] public sealed class ResearchEvent
    {
        public float minute;
        public string actor, kind, source, context, action, reason, speech, result;
    }

    public sealed class ResearchDecision
    {
        public int ticket, resident;
        public string kind, actor, context;
        public List<CareOption> options;
    }

    [Serializable] public sealed class ResearchMetrics
    {
        public string policy, mode, model;
        public int seed, needs, expressed, discovered, fulfilled, confirmed, unmet, wrongServices, llmDecisions, ruleDecisions, requests, tokens;
        public bool experienceEnabled, complete;
        public float duration, staffMinutes, travelMinutes, askingMinutes, serviceMinutes, meanFulfilledWait;
    }

    // A small, explicit experimental world. Private goals never enter caregiver prompts.
    // Durations and initial histories are demonstration assumptions, not field estimates.
    public sealed class CareResearchSession
    {
        public static readonly string[] PolicyNames={"A · 常规巡视 + 响应请求","B · 巡视中主动询问","C · 额外关注少请求者"};
        public readonly List<ResearchResident> residents=new List<ResearchResident>();
        public readonly List<ResearchEvent> events=new List<ResearchEvent>();
        public readonly ResearchPolicy policy;
        public readonly int seed;
        public readonly bool experienceEnabled;
        public string caregiver="周雨", phase="准备", service="", visitReason="";
        public int caregiverLevel=2, target=-1, currentRoom=-1, llmDecisions, ruleDecisions, wrongServices;
        public float elapsed, remaining, staffMinutes, travelMinutes, askingMinutes, serviceMinutes;
        public const float Duration=240;
        public bool finished, cancelled;
        public ResearchDecision pending {get;private set;}
        public Action<int> visitStarted;
        public Func<int,int,float> travelDuration=(from,to)=>from==to?0:4;
        int initialIndex, ticketSequence, questions;
        ResearchNeed selectedService;

        public CareResearchSession(ResearchPolicy selected,int randomSeed=260930,bool experience=true)
        {
            policy=selected;seed=randomSeed;experienceEnabled=experience;
            residents.Add(new ResearchResident{id="R01",name="周爷爷",age=78,education="高中",personality="表达直接，愿意确认",expression=1,
                need=ResearchNeed.Glasses,privateGoal="拿到床头柜蓝盒里的眼镜",hint="东西放得有点远。",gesture="看向床头柜的蓝色眼镜盒"});
            residents.Add(new ResearchResident{id="R02",name="李爷爷",age=81,education="初中",personality="克制客气，习惯先用动作示意",expression=.55f,
                need=ResearchNeed.Newspaper,privateGoal="拿到桌上够不着的报纸",hint="那边还有东西。",gesture="伸手够桌上的报纸"});
            residents.Add(new ResearchResident{id="R03",name="王阿姨",age=76,education="中专",personality="表达含蓄，重视陪伴",expression=.7f,
                need=ResearchNeed.Company,privateGoal="想有人坐下陪自己聊一会儿",hint="屋里空落落的。",gesture="看向走廊，欲言又止"});
            residents[1].memories.Add(new ResearchMemory{caregiver=caregiver,minute=-60,eventText="上次请帮忙拿东西，对方说稍后回来",outcome="观察结束时尚未确认回来",effect=-1,fixture=true});
            Add("环境","开始","实验设定","相同3人、同一护工、240分钟；常规巡视每60分钟。主动询问2分钟，确认1分钟；移动计入工时。初始经历为合成案例。");
        }

        public static string NeedName(ResearchNeed need)
        {
            switch(need){case ResearchNeed.Glasses:return "取眼镜";case ResearchNeed.Newspaper:return "取报纸";case ResearchNeed.Company:return "陪伴聊天";case ResearchNeed.Blanket:return "送毯保暖";default:return "没有当前需求";}
        }
        public void Add(string actor,string kind,string source,string result)
        {events.Add(new ResearchEvent{minute=elapsed,actor=actor,kind=kind,source=source,result=result});}
        float Experience(ResearchResident r)=>experienceEnabled?r.memories.Where(m=>m.caregiver==caregiver).Sum(m=>m.effect)*12:0;
        public string ResidentContext(int index,string purpose)
        {
            var r=residents[index];
            string memory=experienceEnabled?string.Join("；",r.memories.TakeLast(5).Select(m=>m.caregiver+"："+m.eventText+" / "+m.outcome)):"本次消融不提供既往照护经历";
            return "研究角色：老人 "+r.id+" "+r.name+"，"+r.age+"岁，"+r.education+"，"+r.personality+
                "。你自己的当前需要："+(r.fulfilledAt>=0?"这次需要已被满足":r.privateGoal)+"。你自己的经历："+memory+
                "。已等待"+elapsed.ToString("F0")+"分钟。当前情境："+purpose+"。可以不说、含蓄表达或明确表达。选择必须真实影响行为，不要宣称尚未发生的照护已完成。";
        }
        public string CaregiverContext(int index)
        {
            var r=residents[index];
            return "研究角色：护工 "+caregiver+"，等级"+caregiverLevel+"。你现在已在"+r.id+" "+r.name+"的房间。"+
                "访问原因："+visitReason+"。可见事实："+r.observed+"。你的上次理解："+r.belief+"。老人上次确认："+r.confirmation+
                "。你的接触记录："+r.contacts+"次。工作方式："+PolicyNames[(int)policy]+"。剩余工作时间"+(Duration-elapsed).ToString("F0")+
                "分钟。你不知道老人未表达的想法。可以询问、暂缓，也可能理解错误；不要因为这是实验而猜隐藏的标准答案。你的选择决定实际服务。";
        }
        void Request(int index,string kind,string context,List<CareOption> options)
        {pending=new ResearchDecision{ticket=++ticketSequence,resident=index,kind=kind,actor=kind=="interpretation"?caregiver:residents[index].name,context=context,options=options};}
        public List<CareOption> ExpressionOptions(int index,bool asked)
        {
            var r=residents[index];
            if(r.need==ResearchNeed.None||r.fulfilledAt>=0)return new List<CareOption>{new CareOption("NO_NEED","明确表示目前没有需要",100),new CareOption("QUIET","暂不表达",20)};
            float memory=Experience(r);
            return new List<CareOption>{
                new CareOption("CLEAR","明确表达："+ClearSpeech(r), (asked?80:45)+r.expression*20+memory),
                new CareOption("HINT","含蓄表达："+r.hint,r.need==ResearchNeed.Company?85:35),
                new CareOption("GESTURE","用动作示意："+r.gesture,r.need==ResearchNeed.Newspaper&&!asked?85:25),
                new CareOption("QUIET","暂不表达，继续等待",Math.Max(10,30-memory))};
        }
        static string ClearSpeech(ResearchResident r)
        {
            switch(r.need){case ResearchNeed.Glasses:return "请帮我拿蓝盒里的眼镜。";case ResearchNeed.Newspaper:return "请帮我拿一下桌上的报纸。";case ResearchNeed.Company:return "想请你陪我聊一会儿。";case ResearchNeed.Blanket:return "我有点冷，想要条毯子。";default:return "现在没有需要，谢谢。";}
        }
        void RequestExpression(int i,bool asked)
        {Request(i,asked?"answer":"expression",ResidentContext(i,asked?"护工停下来问："+lastQuestion:"决定要不要通过呼叫器求助，或者用动作示意；动作只有到场护工看得见"),ExpressionOptions(i,asked));}
        string lastQuestion="现在有什么想请我帮忙的事？";
        public List<CareOption> InterpretationOptions(int index)
        {
            // Scores depend ONLY on observed communication; never on the hidden need.
            string text=residents[index].observed;
            bool settled=text.Contains("已经解决")||text.Contains("没有需要"), vague=text.Contains("空落落")||text.Contains("欲言又止");
            float ask=policy==ResearchPolicy.Reactive?40:82;
            var options=new List<CareOption>{
                new CareOption("DO_Glasses","理解为想取眼镜，花6分钟帮助",!settled&&text.Contains("眼镜")?95:5),
                new CareOption("DO_Newspaper","理解为想取报纸，花4分钟帮助",!settled&&text.Contains("报纸")?95:5),
                new CareOption("DO_Company","理解为想有人陪伴，花12分钟交流",!settled&&(text.Contains("聊")||text.Contains("陪我"))?95:10),
                new CareOption("DO_Blanket","理解为需要保暖，花5分钟送毯",!settled&&(text.Contains("冷")||text.Contains("空落落"))?60:5),
                new CareOption("DEFER","说明暂缓，之后仍按常规巡视",15),new CareOption("LEAVE","结束接触，保留常规巡视",settled?100:45)};
            if(questions<2)options.Add(new CareOption("ASK","花2分钟主动询问并等待老人回答",settled?0:vague?ask+5:ask));
            return options;
        }
        void Interpret()=>Request(target,"interpretation",CaregiverContext(target),InterpretationOptions(target));
        public bool Accept(int ticket,CareChoice choice,string source)
        {
            if(finished||cancelled||pending==null||pending.ticket!=ticket||choice==null||!pending.options.Any(o=>o.id==choice.optionId))return false;
            var request=pending;pending=null;var r=residents[request.resident];string id=choice.optionId;
            if((source??"").StartsWith("LLM",StringComparison.Ordinal))llmDecisions++;else ruleDecisions++;
            var record=new ResearchEvent{minute=elapsed,actor=request.actor,kind=request.kind,source=source,context=request.context,action=id,reason=choice.reason,speech=choice.speech};
            events.Add(record);
            if(request.kind=="expression"||request.kind=="answer")
            {
                bool inRoom=request.kind=="answer";
                if(id=="CLEAR"||id=="HINT"||id=="NO_NEED")
                {
                    string speech=string.IsNullOrWhiteSpace(choice.speech)?id=="CLEAR"?ClearSpeech(r):id=="HINT"?r.hint:"现在没有需要，谢谢。":choice.speech;
                    r.lastExpression=speech;r.observed=(inRoom?"当面说：":"呼叫器传来：")+speech;r.requestPending=!inRoom;
                    if(id!="NO_NEED"){r.everExpressed=true;if(r.expressedAt<0)r.expressedAt=elapsed;}
                    record.result="实际传达："+r.observed;
                }
                else if(id=="GESTURE")
                {r.gestureVisible=true;r.lastExpression="动作："+r.gesture;if(inRoom)r.observed="观察到："+r.gesture;record.result=inRoom?"护工看到了动作":"动作尚未被护工看见，没有自动生成工单";}
                else {r.lastExpression="暂未表达";if(inRoom)r.observed="询问后没有口头回答";record.result="未发送求助；常规巡视仍会到访";}
                if(inRoom)Interpret();else if(phase=="准备")initialIndex++;
            }
            else if(request.kind=="interpretation")
            {
                if(id=="ASK")
                {questions++;lastQuestion=string.IsNullOrWhiteSpace(choice.speech)?"现在有什么想请我帮忙的事？愿意说一说吗？":choice.speech;phase="询问";remaining=2;record.result="开始询问并等待；2分钟后老人自主回答";}
                else if(id.StartsWith("DO_",StringComparison.Ordinal))
                {
                    selectedService=(ResearchNeed)Enum.Parse(typeof(ResearchNeed),id.Substring(3));service=NeedName(selectedService);r.belief=service+"（护工判断）";
                    if(selectedService==r.need&&r.need!=ResearchNeed.None&&r.discoveredAt<0)r.discoveredAt=elapsed;
                    phase="服务";remaining=ServiceDuration(selectedService)/(.75f+caregiverLevel*.18f);
                    record.result="开始实际服务："+service+"；此时尚未完成";
                }
                else
                {
                    record.result=id=="DEFER"?"暂缓并结束本次访问；未计作解决":"结束本次接触；未计作解决";
                    if(id=="DEFER")r.memories.Add(new ResearchMemory{caregiver=caregiver,minute=elapsed,eventText="护工到场后表示暂缓",outcome="本次尚未提供帮助，后续结果待观察",effect=0});
                    EndVisit();
                }
            }
            else
            {
                r.confirmation=id=="YES"?"老人确认已经解决":id=="NO"?"老人表示仍未解决":"未获得明确确认";
                if(id=="YES"&&r.fulfilledAt>=0)r.confirmedAt=elapsed;
                r.observed=r.confirmation;
                r.memories.Add(new ResearchMemory{caregiver=caregiver,minute=elapsed,eventText="实际接受了"+service,outcome=r.confirmation,effect=id=="YES"?1:id=="NO"?-1:0});
                record.result="确认记录："+r.confirmation;EndVisit();
            }
            return true;
        }
        public static float ServiceDuration(ResearchNeed need)=>need==ResearchNeed.Company?12:need==ResearchNeed.Glasses?6:need==ResearchNeed.Newspaper?4:5;
        void EndVisit()
        {
            var r=residents[target];r.contacts++;r.lastContact=elapsed;r.requestPending=false;r.nextRound=(float)(Math.Floor(elapsed/60)+1)*60;
            phase="待命";target=-1;remaining=0;service="";
        }
        int NextVisit()
        {
            var due=residents.Select((r,i)=>i).Where(i=>residents[i].nextRound<=elapsed).OrderBy(i=>residents[i].nextRound).ThenBy(i=>i).ToArray();
            if(due.Length>0&&elapsed-residents[due[0]].nextRound>=15){visitReason="常规巡视到期";return due[0];}
            int requested=residents.FindIndex(r=>r.requestPending);
            if(requested>=0){visitReason="收到表达，前往了解";return requested;}
            if(due.Length>0){visitReason="常规巡视";return due[0];}
            if(policy==ResearchPolicy.QuietFollowUp)
            {
                int quiet=residents.FindIndex(r=>!r.everExpressed&&elapsed-r.lastContact>=30);
                if(quiet>=0){visitReason="额外接触：近期没有口头请求";return quiet;}
            }
            return -1;
        }
        public void Step(float delta)
        {
            if(finished||cancelled||pending!=null||delta<=0)return;
            if(phase=="准备")
            {if(initialIndex<residents.Count){RequestExpression(initialIndex,false);return;}phase="待命";}
            if(phase=="待命")
            {
                int retry=residents.FindIndex(r=>r.need!=ResearchNeed.None&&r.fulfilledAt<0&&r.retries<2&&elapsed>=r.nextRetry);
                if(retry>=0){residents[retry].retries++;residents[retry].nextRetry=elapsed+85;RequestExpression(retry,false);return;}
                target=NextVisit();
                if(target>=0)
                {
                    questions=0;phase="移动";remaining=travelDuration(currentRoom,target);
                    if(float.IsNaN(remaining)||float.IsInfinity(remaining)||remaining<0)throw new InvalidOperationException("Research route is unreachable.");
                    visitStarted?.Invoke(target);Add(caregiver,"出发","规则执行",visitReason+" → "+residents[target].id);
                }
            }
            float dt=Math.Min(delta,Duration-elapsed);
            if(phase!="待命")dt=Math.Min(dt,remaining);
            elapsed+=dt;
            if(phase!="待命")
            {
                staffMinutes+=dt;remaining-=dt;
                if(phase=="移动")travelMinutes+=dt;
                if(phase=="询问")askingMinutes+=dt;
                if(phase=="服务")serviceMinutes+=dt;
            }
            if(elapsed>=Duration-.0001f)
            {
                elapsed=Duration;
                // A service ending exactly at the horizon is fulfilled, but not automatically confirmed.
                if(phase=="服务"&&remaining<=.0001f)CompleteService();
                finished=true;Add("环境","结束","规则执行","四小时观察结束；未完成服务和未确认结果保留原状态");return;
            }
            if(phase=="待命"||remaining>.0001f)return;
            var person=residents[target];
            if(phase=="移动")
            {
                currentRoom=target;phase="接触";remaining=1;
                if(person.gestureVisible&&person.fulfilledAt<0)person.observed="到场观察："+person.gesture;
                Add(caregiver,"到场观察","事实",person.id+"："+person.observed);
            }
            else if(phase=="接触")Interpret();
            else if(phase=="询问")RequestExpression(target,true);
            else if(phase=="服务")
            {
                CompleteService();
                phase="确认";remaining=1;
            }
            else if(phase=="确认")
            {
                bool satisfied=person.fulfilledAt>=0;
                Request(target,"confirmation",ResidentContext(target,"护工实际提供了"+service+"，现在询问是否解决你的需要"),new List<CareOption>{
                    new CareOption(satisfied?"YES":"NO",satisfied?"确认这次需要已经满足":"说明这次需要仍未满足",90),new CareOption("UNSURE","暂不给出明确确认",20)});
            }
        }
        void CompleteService()
        {
            var person=residents[target];
            if(selectedService==person.need&&person.need!=ResearchNeed.None)
            {
                if(person.fulfilledAt<0){person.fulfilledAt=elapsed;person.provider=caregiver;}
                person.gestureVisible=false;
            }
            else wrongServices++;
            Add(caregiver,"服务实际结束","事实",person.id+"："+service+"已经执行；等待老人确认");
        }
        public void ResolveExternally(int index,string provider)
        {
            var r=residents[index];if(r.need==ResearchNeed.None||r.fulfilledAt>=0)return;
            r.fulfilledAt=elapsed;r.provider=provider;r.gestureVisible=false;
            Add(provider,"外部帮助","事实",r.id+"的需要实际得到满足；护工尚未自动获知");
        }
        public void Cancel(){cancelled=true;pending=null;Add("环境","停止","规则执行","提前结束，不能当作完整四小时结果");}
        public ResearchMetrics Metrics()
        {
            var needs=residents.Where(r=>r.need!=ResearchNeed.None).ToArray();var fulfilled=needs.Where(r=>r.fulfilledAt>=0).ToArray();
            return new ResearchMetrics{policy=PolicyNames[(int)policy],seed=seed,experienceEnabled=experienceEnabled,complete=finished,duration=elapsed,
                needs=needs.Length,expressed=needs.Count(r=>r.everExpressed),discovered=needs.Count(r=>r.discoveredAt>=0),fulfilled=fulfilled.Length,
                confirmed=needs.Count(r=>r.confirmedAt>=0),unmet=needs.Length-fulfilled.Length,wrongServices=wrongServices,
                staffMinutes=staffMinutes,travelMinutes=travelMinutes,askingMinutes=askingMinutes,serviceMinutes=serviceMinutes,
                meanFulfilledWait=fulfilled.Length==0?-1:fulfilled.Average(r=>r.fulfilledAt),llmDecisions=llmDecisions,ruleDecisions=ruleDecisions};
        }
    }
}
