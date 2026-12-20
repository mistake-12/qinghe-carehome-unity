using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace CareHome
{
    [Serializable] public sealed class CareApiConfig
    {
        public string endpoint="https://api.deepseek.com/chat/completions", model="deepseek-flash", apiKey="";
        public bool enabled=true;
    }
    // Shared transport, independent role contexts. Never invents task outcomes.
    public sealed class CareHomeAI : MonoBehaviour
    {
        [Serializable] sealed class Message { public string role,content; public Message(string r,string c){role=r;content=c;} }
        [Serializable] sealed class Format { public string type="json_object"; }
        [Serializable] sealed class Thinking { public string type="disabled"; }
        [Serializable] sealed class Request
        { public string model;public Message[] messages;public Format response_format=new Format();public Thinking thinking=new Thinking();public float temperature=.4f;public int max_tokens=192;public bool stream; }
        [Serializable] sealed class ReplyMessage { public string content; }
        [Serializable] sealed class ReplyChoice { public ReplyMessage message; }
        [Serializable] sealed class Usage { public int total_tokens; }
        [Serializable] sealed class Reply { public ReplyChoice[] choices;public Usage usage; }
        sealed class Work
        { public string context,model;public List<CareOption> options;public Action<CareChoice,string> done;public Func<bool> relevant;public float queued;public int priority,reservation;public bool accounted; }
        readonly List<Work> queue=new List<Work>();
        readonly Dictionary<UnityWebRequest,Work> active=new Dictionary<UnityWebRequest,Work>();
        public CareApiConfig config=new CareApiConfig();
        public bool forceLocal;
        public int requestLimit=160, tokenLimit=80000;
        public int Requests {get;private set;}
        public int Successes {get;private set;}
        public int Failures {get;private set;}
        public int Tokens {get;private set;}
        public int UncertainTokens {get;private set;}
        public void RestoreBudgetFloor(int requests,int tokens,int uncertain)
        {Requests=Mathf.Max(Requests,Mathf.Max(0,requests));Tokens=Mathf.Max(Tokens,Mathf.Max(0,tokens));UncertainTokens=Mathf.Max(UncertainTokens,Mathf.Max(0,uncertain));}
        public int ReservedBudget=>reservedTokens;
        public int Pending=>queue.Count+active.Count;
        public string Status {get;private set;}="准备中";
        public event Action PendingCancelled;
        int reservedTokens,consecutiveFailures;
        float suspendedUntil;
        public bool Available=>!forceLocal&&config.enabled&&!string.IsNullOrWhiteSpace(config.apiKey)&&Requests<requestLimit&&Tokens+UncertainTokens+reservedTokens<tokenLimit&&Time.realtimeSinceStartup>=suspendedUntil;
        void Awake()
        {
            var text=Resources.Load<TextAsset>("CareHomeDemoApi");
            if(text)try{config=JsonUtility.FromJson<CareApiConfig>(text.text.TrimStart('\uFEFF'))??new CareApiConfig();}catch{config=new CareApiConfig();}
            Status=string.IsNullOrWhiteSpace(config.apiKey)?"未配置：本地规则运行":"AI已启用，等待请求";
        }
        public bool Configure(string endpoint,string model,string key,out string error)
        {
            error="";
            if(!Uri.TryCreate((endpoint??"").Trim(),UriKind.Absolute,out var uri)||uri.Scheme!="https"||!string.IsNullOrEmpty(uri.UserInfo)||!string.IsNullOrEmpty(uri.Query)||!string.IsNullOrEmpty(uri.Fragment))
            {error="请输入完整 HTTPS 接口地址";return false;}
            if(string.IsNullOrWhiteSpace(model)||string.IsNullOrWhiteSpace(key)||key.Any(char.IsControl)){error="模型名和 Key 不能为空或含控制字符";return false;}
            CancelPending();config=new CareApiConfig{endpoint=endpoint.Trim(),model=model.Trim(),apiKey=key.Trim(),enabled=true};
            consecutiveFailures=0;suspendedUntil=0;Status="配置已更新";return true;
        }
        public void Decide(string context,List<CareOption> options,Action<CareChoice,string> done,Func<bool> relevant=null,int priority=0)
        {
            if(options==null||options.Count==0)throw new ArgumentException("Agent needs at least one legal option.");
            if(relevant!=null&&!relevant())return;
            if(!Available)
            {
                string reason=forceLocal?"验证模式":!config.enabled?"AI已关闭":string.IsNullOrWhiteSpace(config.apiKey)?"未配置API":Requests>=requestLimit||Tokens+UncertainTokens+reservedTokens>=tokenLimit?"本轮预算用尽":"接口暂缓";
                Local(options,done,reason);return;
            }
            if(queue.Count>=64){Local(options,done,"请求队列已满");return;}
            queue.Add(new Work{context=context,options=options,done=done,relevant=relevant,queued=Time.realtimeSinceStartup,priority=priority});
        }
        public static CareChoice LocalChoice(List<CareOption> options)
        {
            var best=options.OrderByDescending(x=>x.score).ThenBy(x=>x.id,StringComparer.Ordinal).First();
            return new CareChoice{optionId=best.id,reason="依据当前需求、等待、能力和距离选择："+best.description,speech=""};
        }
        void Local(List<CareOption> options,Action<CareChoice,string> done,string reason)
        { Status=reason;done(LocalChoice(options),"规则回退 · "+reason); }
        // UTF-8 bytes plus chat framing and output allowance; deliberately conservative,
        // not an assertion that this matches the provider's billed tokenizer.
        public static int EstimateReservation(string payload)=>Encoding.UTF8.GetByteCount(payload??"")+704;
        void Update()
        {
            while(queue.Count>0&&active.Count<2)
            {
                var work=queue.OrderByDescending(x=>x.priority+(Time.realtimeSinceStartup-x.queued)*.15f).First();queue.Remove(work);
                if(work.relevant!=null&&!work.relevant())continue;
                if(!Available){Local(work.options,work.done,"预算或接口限制");continue;}
                if(Time.realtimeSinceStartup-work.queued>40){Local(work.options,work.done,"排队超时");continue;}
                StartCoroutine(Send(work));
            }
        }
        IEnumerator Send(Work work)
        {
            work.model=config.model;
            string payload=JsonUtility.ToJson(new Request{model=work.model,messages=new[]{
                new Message("system","你是养老院仿真中一个独立角色。只能依据可见事实、性格、记忆，从给定选项中自主选一个行动。允许等待和拒绝建议。不可编造结果或已知信息。多轮交流只依据本人发言和实际接收记录；未知事项不能凭候选猜出。选择CV_或CVSOC_动作时speech留空，实际话语由程序的结构化意图生成；选中动作不等于对方已理解或服务已完成。若上下文提供小愿望候选，必须同时选择wishId；其他角色wishId为空字符串。仅返回JSON：{\"optionId\":\"选项ID\",\"reason\":\"不超过35字的决策理由\",\"speech\":\"不超过30字的角色话语\",\"wishId\":\"愿望ID或空字符串\"}。"),
                new Message("user",work.context+"\n可执行选项：\n"+string.Join("\n",work.options.Select(x=>x.id+"："+x.description)))}});
            work.reservation=EstimateReservation(payload);
            if(Tokens+UncertainTokens+reservedTokens+work.reservation>tokenLimit){Local(work.options,work.done,"token预算不足");yield break;}
            UnityWebRequest web=null;UnityWebRequestAsyncOperation operation=null;
            try
            {
                web=new UnityWebRequest(config.endpoint,"POST");
                web.uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes(payload));web.downloadHandler=new DownloadHandlerBuffer();web.timeout=18;web.redirectLimit=0;
                web.SetRequestHeader("Content-Type","application/json");web.SetRequestHeader("Authorization","Bearer "+config.apiKey);
                operation=web.SendWebRequest();Requests++;reservedTokens+=work.reservation;active.Add(web,work);Status="请求 "+work.model;
            }
            catch
            {
                if(web!=null)web.Dispose();operation=null;Failures++;Local(work.options,work.done,"请求配置无效");
            }
            if(operation==null)yield break;
            CareChoice result=null;string failure="";
            try
            {
                yield return operation;
                if(web.result==UnityWebRequest.Result.Success)
                {
                    try
                    {
                        var reply=JsonUtility.FromJson<Reply>(web.downloadHandler.text);
                        if(reply!=null&&reply.usage!=null&&reply.usage.total_tokens>0){Tokens+=reply.usage.total_tokens;work.accounted=true;}
                        if(!TryParse(reply.choices[0].message.content,work.options,out result))failure="返回了无效行动";
                    }
                    catch{failure="返回格式无效";}
                }
                else failure=web.responseCode>0?"HTTP "+web.responseCode:"网络超时或不可用";
            }
            finally
            {
                if(active.Remove(web))
                {reservedTokens=Mathf.Max(0,reservedTokens-work.reservation);if(!work.accounted)UncertainTokens+=work.reservation;web.Dispose();}
            }
            // The simulation rechecks the decision ticket and current legal options before applying.
            if(result!=null)
            {Successes++;consecutiveFailures=0;Status="AI决策成功";work.done(result,"LLM · "+work.model);}
            else
            {
                Failures++;consecutiveFailures++;if(consecutiveFailures>=3)suspendedUntil=Time.realtimeSinceStartup+60;
                Local(work.options,work.done,failure);
            }
        }
        public static bool TryParse(string content,List<CareOption> options,out CareChoice choice)
        {
            choice=null;if(string.IsNullOrWhiteSpace(content)||content.Length>8000)return false;
            try
            {
                string json=content.Trim();if(json.StartsWith("```")){int start=json.IndexOf('{'),end=json.LastIndexOf('}');if(start<0||end<start)return false;json=json.Substring(start,end-start+1);}
                var parsed=JsonUtility.FromJson<CareChoice>(json);
                if(parsed==null||!options.Any(x=>x.id==parsed.optionId))return false;
                parsed.reason=Clip(parsed.reason,110);parsed.speech=Clip(parsed.speech,90);choice=parsed;return true;
            }
            catch{return false;}
        }
        static string Clip(string value,int max){value=(value??"").Replace('\n',' ');return value.Length>max?value.Substring(0,max):value;}
        public void CancelPending()
        {
            foreach(var pair in active.ToArray())
            {var work=pair.Value;if(!work.accounted)UncertainTokens+=work.reservation;pair.Key.Abort();pair.Key.Dispose();}
            active.Clear();queue.Clear();StopAllCoroutines();reservedTokens=0;PendingCancelled?.Invoke();
        }
        void OnDestroy(){CancelPending();}
    }
}

