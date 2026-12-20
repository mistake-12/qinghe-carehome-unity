using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        void InterruptActorConversations(CareAgent actor,string reason)
        {if(CommunicationModelEnabled)foreach(var c in conversations.Where(c=>ConversationOpen(c)&&InConversation(c,actor)).ToArray())PauseConversation(c,reason);}
        string ConversationContext(CareAgent actor)
        {
            var c=ActorConversation(actor);if(c==null)return "";
            var text=new StringBuilder();text.AppendLine("当前交流 "+c.id+"："+ConversationStateName(c.state)+"。只依据自己实际说出、接收和确认的内容行动。听不清时不可猜出具体需要。");
            if(c.initiatorId==actor.id)
                text.AppendLine(c.purpose==CareConversationPurpose.Request?"我准备表达的是："+NeedConversationLabel(c.privateKind)+"；是否继续表达由我决定。":"我想进行一次问候、分享或安静陪伴，不能假定对方同意。");
            var lines=c.utterances.Where(u=>u.speakerId==actor.id).Select(u=>new KeyValuePair<float,string>(u.at,"我说："+u.text))
                .Concat(c.views.Where(v=>v.recipientId==actor.id).Select(v=>new KeyValuePair<float,string>(v.at,"我接收到："+v.perceivedText+(v.confirmed?"（已确认）":"")))).OrderBy(x=>x.Key).ToArray();
            foreach(var line in lines.Skip(Math.Max(0,lines.Length-6)))text.AppendLine(line.Value);
            text.AppendLine("选项仅表示现在能做的动作；确认、接受和服务完成是不同事实，不能提前声称结果。");return text.ToString();
        }
        string LastConversationSpeech(CareAgent actor)
        {return conversations.SelectMany(c=>c.utterances).Concat(briefTalks.Where(b=>b.transcript!=null).SelectMany(b=>b.transcript.utterances)).Where(u=>u.speakerId==actor.id&&Mathf.Approximately(u.at,minute)).LastOrDefault()?.text??"";}
        public string ConversationDossier(string conversationId,string observerId)
        {
            var c=conversations.FirstOrDefault(x=>x.id==conversationId);if(c==null)return "没有这次交流的当前记录。";
            bool researcher=observerId=="RESEARCHER";
            if(!researcher&&observerId!=c.initiatorId&&observerId!=c.partnerId)return "此人未参与本次交流，内容未知。";
            var text=new StringBuilder();text.AppendLine(c.id+" · "+ConversationStateName(c.state)+" · 地点"+c.roomId);
            text.AppendLine(researcher?"研究者视角：可查看发送意图、接收差异及最终处理。":"角色视角：仅显示本人发言和实际接收结果，不显示对方隐藏意图。");
            if(researcher)
            {
                text.AppendLine("发起者"+c.initiatorId+"；对方"+c.partnerId+"；原事项"+c.purpose+" / "+NeedConversationLabel(c.privateKind));
                text.AppendLine("当前共识"+(string.IsNullOrEmpty(c.confirmedKind)?"尚无明确共识":NeedConversationLabel(c.confirmedKind))+"；服务单"+(c.taskId<0?"尚无":"T"+c.taskId)+"；待续"+c.unresolved);
                foreach(var u in c.utterances)
                {
                    text.AppendLine(ClockAt(u.at)+" "+u.speakerId+" → "+u.recipientId+" ["+CommunicationChannelName(u.channel)+"]："+u.text);
                    var v=c.views.FirstOrDefault(x=>x.utteranceId==u.id);if(v!=null)text.AppendLine("    对方接收："+v.perceivedText+"；理解"+v.understood+"；确认"+v.confirmed);
                }
                text.AppendLine("结果："+c.outcome+"；中断说明："+c.pauseReason+"；实际安静同处"+c.quietMinutes.ToString("F1")+"模拟分钟");
            }
            else
            {
                foreach(var u in c.utterances)
                    if(u.speakerId==observerId)text.AppendLine(ClockAt(u.at)+" 我说："+u.text);
                    else {var v=c.views.FirstOrDefault(x=>x.utteranceId==u.id&&x.recipientId==observerId);if(v!=null)text.AppendLine(ClockAt(v.at)+" 我收到："+v.perceivedText+(v.confirmed?"（已确认）":""));}
                if(c.state==CareConversationState.Paused)text.AppendLine("本次接触已中断。原事项尚未被当成护理完成。");
            }
            return text.ToString();
        }
        void ExportConversations()
        {WriteProvenanceJson(Path.Combine(outputDirectory,"conversations.json"),JsonUtility.ToJson(new CareConversationArchive{modelVersion=ModelVersion,sequence=conversationSequence,conversations=conversations},true));}
        static bool ValidConversations(CareSaveGame save)
        {
            var all=save.snapshot.agents.Concat(save.departed).ToDictionary(x=>x.id);var active=new HashSet<string>(save.snapshot.agents.Select(x=>x.id));
            var list=save.snapshot.conversations;if(list==null||save.conversationSequence<0||list.Any(x=>x==null)||list.Select(x=>x.id).Distinct().Count()!=list.Count)return false;
            foreach(var c in list)
            {
                if(string.IsNullOrEmpty(c.id)||!c.id.StartsWith("C",StringComparison.Ordinal)||!int.TryParse(c.id.Substring(1),out int number)||number<1||number>save.conversationSequence||
                    !all.ContainsKey(c.initiatorId??"")||!all.ContainsKey(c.partnerId??"")||c.initiatorId==c.partnerId||all[c.initiatorId].role!=CareRole.Resident||
                    !Enum.IsDefined(typeof(CareConversationPurpose),c.purpose)||!Enum.IsDefined(typeof(CareConversationState),c.state)||!Enum.IsDefined(typeof(CareCommunicationChannel),c.channel)||c.channel==CareCommunicationChannel.Phone||
                    !Enum.IsDefined(typeof(CareNeedViewState),c.privateDeclaredState)||!Finite(c.location)||new[]{c.created,c.started,c.ended,c.nextTurnAt,c.lastProgressAt,c.resumeAt,c.quietMinutes}.Any(x=>!Finite(x))||
                    c.sequence<0||c.sessionTurns<0||c.repairAttempts<0||c.quietMinutes<0||c.utterances==null||c.views==null||c.utterances.Count>ConversationTranscriptLimit)return false;
                if(c.purpose==CareConversationPurpose.Request&&(!TrackedNeeds.Contains(c.privateKind)||!new[]{CareRole.Caregiver,CareRole.Nurse,CareRole.CareLead}.Contains(all[c.partnerId].role)))return false;
                if(c.purpose==CareConversationPurpose.CommitmentUpdate&&(save.version<6||save.snapshot.commitments==null||!save.snapshot.commitments.Any(p=>p.id==c.commitmentId&&p.residentId==c.initiatorId)))return false;
                if(!string.IsNullOrEmpty(c.confirmedKind)&&!TrackedNeeds.Contains(c.confirmedKind))return false;
                if(c.taskId>=0&&!save.snapshot.tasks.Any(t=>t.id==c.taskId&&t.residentId==c.initiatorId&&t.conversationId==c.id))return false;
                if(c.sourceTaskId>=0&&!save.snapshot.tasks.Any(t=>t.id==c.sourceTaskId&&t.residentId==c.initiatorId))return false;
                if(ConversationOpen(c)&&(!active.Contains(c.initiatorId)||!active.Contains(c.partnerId)))return false;
                if(ConversationPhysical(c)&&(all[c.initiatorId].taskId>=0&&!(c.purpose==CareConversationPurpose.CommitmentUpdate&&save.snapshot.tasks.Any(t=>t.id==all[c.initiatorId].taskId&&t.state==CareTaskState.Waiting))||all[c.partnerId].taskId>=0))return false;
                if(!string.IsNullOrEmpty(c.nextSpeakerId)&&c.nextSpeakerId!=c.initiatorId&&c.nextSpeakerId!=c.partnerId)return false;
                if(c.utterances.Any(u=>u==null||string.IsNullOrEmpty(u.id)||!u.id.StartsWith(c.id+":U",StringComparison.Ordinal)||!int.TryParse(u.id.Substring((c.id+":U").Length),out int n)||n<1||n>c.sequence||
                    u.speakerId!=c.initiatorId&&u.speakerId!=c.partnerId||u.recipientId!=(u.speakerId==c.initiatorId?c.partnerId:c.initiatorId)||!Enum.IsDefined(typeof(CareSpeechIntent),u.intent)||
                    !Enum.IsDefined(typeof(CareNeedViewState),u.declaredState)||!Enum.IsDefined(typeof(CareCommunicationChannel),u.channel)||u.text==null||!Finite(u.at)||u.complexity<1||u.complexity>2||!string.IsNullOrEmpty(u.intendedKind)&&!TrackedNeeds.Contains(u.intendedKind)))return false;
                if(c.utterances.Select(u=>u.id).Distinct().Count()!=c.utterances.Count||c.views.Count!=c.utterances.Count||c.views.Select(v=>v?.utteranceId).Distinct().Count()!=c.views.Count)return false;
                foreach(var view in c.views)
                {
                    var utterance=view==null?null:c.utterances.FirstOrDefault(u=>u.id==view.utteranceId);
                    if(utterance==null||view.recipientId!=utterance.recipientId||view.speakerId!=utterance.speakerId||!Finite(view.at)||view.perceivedText==null||
                        !Enum.IsDefined(typeof(CareSpeechIntent),view.perceivedIntent)||!Enum.IsDefined(typeof(CareNeedViewState),view.perceivedNeedState)||view.understood&&!view.received||view.confirmed&&!view.understood||
                        !view.understood&&(!string.IsNullOrEmpty(view.perceivedKind)||view.perceivedIntent!=CareSpeechIntent.Unclear||view.perceivedNeedState!=CareNeedViewState.Unknown)||
                        !string.IsNullOrEmpty(view.perceivedKind)&&!TrackedNeeds.Contains(view.perceivedKind))return false;
                }
                if(!string.IsNullOrEmpty(c.confirmedKind)&&!c.views.Any(v=>v.recipientId==c.partnerId&&v.understood&&v.confirmed&&v.perceivedKind==c.confirmedKind))return false;
            }
            return !list.Where(ConversationPhysical).SelectMany(c=>new[]{c.initiatorId,c.partnerId}).GroupBy(x=>x).Any(g=>g.Count()>1)&&
                !list.Where(ConversationOpen).GroupBy(c=>c.initiatorId).Any(g=>g.Count()>1);
        }
    }
}
