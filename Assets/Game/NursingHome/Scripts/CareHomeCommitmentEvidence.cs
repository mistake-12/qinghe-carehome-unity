using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        static bool SequenceId(string id,string prefix,int maximum)=>!string.IsNullOrEmpty(id)&&id.StartsWith(prefix,StringComparison.Ordinal)&&int.TryParse(id.Substring(prefix.Length),out int number)&&number>0&&number<=maximum;
        static bool ValidCommitments(CareSaveGame save)
        {
            var s=save.snapshot;if(s.commitments==null||s.handovers==null||s.briefTalks==null||save.commitmentSequence<0||save.handoverSequence<0||save.briefTalkSequence<0)return false;
            if(s.commitments.Any(p=>p==null)||s.handovers.Any(h=>h==null)||s.briefTalks.Any(b=>b==null)||s.commitments.Select(p=>p.id).Distinct().Count()!=s.commitments.Count||s.handovers.Select(h=>h.id).Distinct().Count()!=s.handovers.Count||s.briefTalks.Select(b=>b.id).Distinct().Count()!=s.briefTalks.Count)return false;
            var all=s.agents.Concat(save.departed).ToDictionary(a=>a.id);
            bool Staff(string id)=>id!=null&&all.TryGetValue(id,out var a)&&(a.role==CareRole.Caregiver||a.role==CareRole.Nurse||a.role==CareRole.CareLead);
            foreach(var p in s.commitments)
            {
                var t=s.tasks.FirstOrDefault(x=>x.id==p.taskId);
                if(!SequenceId(p.id,"P",save.commitmentSequence)||!all.ContainsKey(p.residentId??"")||all[p.residentId].role!=CareRole.Resident||!Staff(p.responsibleId)||!Staff(p.createdById)||!TrackedNeeds.Contains(p.kind)||!Enum.IsDefined(typeof(CareCommitmentState),p.state)||
                    t==null||t.residentId!=p.residentId||t.kind!=p.kind||t.commitmentId!=p.id||t.conversationId!=p.conversationId||new[]{p.created,p.earliest,p.latest,p.proposedEarliest,p.proposedLatest,p.overdueAt,p.closedAt,p.lastContactAttempt}.Any(x=>!Finite(x))||p.earliest<p.created||p.latest<p.earliest||p.events==null||p.receipts==null)return false;
                if((p.proposedEarliest<0)!=(p.proposedLatest<0)||p.proposedEarliest>=0&&p.proposedLatest<p.proposedEarliest)return false;
                if(p.state==CareCommitmentState.Completed&&(t.state!=CareTaskState.Completed||t.feedbackAt<0||t.feedback=="未回应"||t.feedback=="仍需帮助"||p.closedAt<0))return false;
                if(p.receipts.Any(r=>r==null||!all.ContainsKey(r.observerId??"")||r.text==null||string.IsNullOrEmpty(r.sourceId)||!Finite(r.at)||!Finite(r.earliest)||!Finite(r.latest)||!r.understood&&(r.earliest!=-1||r.latest!=-1)))return false;
                if(p.events.Any(e=>e==null||e.text==null||string.IsNullOrEmpty(e.kind)||!Finite(e.at)))return false;
            }
            if(s.commitments.Select(p=>p.taskId).Distinct().Count()!=s.commitments.Count)return false;
            foreach(var t in s.tasks)
            {
                if(!string.IsNullOrEmpty(t.commitmentId)&&!s.commitments.Any(p=>p.id==t.commitmentId&&p.taskId==t.id))return false;
                if(t.resumeServicePhase&&(!Finite(t.remaining)||t.remaining<=0||!Finite(t.workflowPhaseRemaining)||t.workflowPhaseRemaining<0||!new[]{"准备","直接照护","收尾与记录","直接服务"}.Contains(t.workflowPhase)))return false;
            }
            foreach(var h in s.handovers)
                if(!SequenceId(h.id,"H",save.handoverSequence)||!s.commitments.Any(p=>p.id==h.commitmentId)||!Staff(h.fromId)||!Staff(h.toId)||h.fromId==h.toId||!Enum.IsDefined(typeof(CareHandoverState),h.state)||h.packet==null||new[]{h.created,h.remaining,h.readAt,h.acceptedAt}.Any(x=>!Finite(x))||h.remaining<0||h.state==CareHandoverState.Accepted&&(h.readAt<0||h.acceptedAt<h.readAt))return false;
            var reserved=s.handovers.Where(h=>h.state==CareHandoverState.Preparing||h.state==CareHandoverState.Reading).Select(h=>h.state==CareHandoverState.Preparing?h.fromId:h.toId).ToArray();
            if(reserved.Distinct().Count()!=reserved.Length||reserved.Any(id=>all[id].taskId>=0||s.conversations.Any(c=>ConversationPhysical(c)&&(c.initiatorId==id||c.partnerId==id))))return false;
            foreach(var b in s.briefTalks)
            {
                if(!SequenceId(b.id,"B",save.briefTalkSequence)||!Staff(b.staffId)||!all.ContainsKey(b.residentId??"")||!s.tasks.Any(t=>t.id==b.taskId&&t.residentId==b.residentId)||b.transcript==null||b.transcript.initiatorId!=b.residentId||b.transcript.partnerId!=b.staffId||
                    new[]{b.created,b.activeMinutes,b.spokenAt,b.ended}.Any(x=>!Finite(x))||b.activeMinutes<0||b.transcript.utterances==null||b.transcript.views==null||b.transcript.utterances.Count!=b.transcript.views.Count)return false;
                if(b.transcript.views.Any(v=>v==null||!v.understood&&!string.IsNullOrEmpty(v.perceivedKind)))return false;
            }
            foreach(var c in s.conversations.Where(c=>c.purpose==CareConversationPurpose.CommitmentUpdate))if(!s.commitments.Any(p=>p.id==c.commitmentId&&p.residentId==c.initiatorId))return false;
            return save.controls.commitmentsEnabled||!s.commitments.Any(CommitmentOpen)&&!s.handovers.Any(HandoverOpen)&&!s.briefTalks.Any(b=>b.ended<0);
        }
        public string CommitmentDossier(string id,string observerId)
        {
            var p=Commitment(id);if(p==null)return "没有此责任事项。";var text=new StringBuilder();bool researcher=observerId=="RESEARCHER";
            if(researcher||observerId==p.responsibleId)
            {
                text.AppendLine(p.id+" · "+NeedConversationLabel(p.kind)+" · "+p.state+"；责任人"+p.responsibleId+"；请求人"+p.residentId);
                text.AppendLine("原时间窗"+ClockAt(p.earliest)+"—"+ClockAt(p.latest)+"；T"+p.taskId+"："+TaskStateName(Task(p.taskId).state)+"；逾期"+(p.overdueAt>=0)+"；结果"+p.outcome);
                foreach(var e in p.events.AsEnumerable().Reverse().Take(8))text.AppendLine(ClockAt(e.at)+" "+e.actorId+"："+e.text);
            }
            foreach(var receipt in p.receipts.Where(r=>researcher||r.observerId==observerId).Reverse().Take(8))text.AppendLine("实际接收["+receipt.observerId+"] "+receipt.text+"；"+ClockAt(receipt.at));
            foreach(var h in handovers.Where(h=>h.commitmentId==p.id&&(researcher||h.fromId==observerId||h.toId==observerId)))
            {text.AppendLine(h.id+"："+h.state+"；"+h.fromId+" → "+h.toId);if(researcher||h.fromId==observerId||h.toId==observerId&&h.readAt>=0)text.AppendLine(h.packet);}
            return text.Length==0?"此人没有收到相关责任安排，细节未知。":text.ToString();
        }
    }
}
