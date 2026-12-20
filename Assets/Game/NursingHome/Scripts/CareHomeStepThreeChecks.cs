using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public bool RunStepThreeChecks(string output,List<string> report)
        {
            bool passed=true;Action<string,bool> check=(label,ok)=>{report.Add((ok?"PASS: ":"FAIL: ")+label);passed&=ok;};
            outputRootOverride=Path.Combine(output,"runs");ai.forceLocal=true;
            void Freeze(){foreach(var a in agents)a.nextDecision=1000000;}
            void Tick(float delta=1){Freeze();lastPeriod=Mathf.FloorToInt((minute+delta)/240);Advance(delta);Freeze();}
            void Ready(CareConversation c){for(int i=0;i<12&&minute<c.nextTurnAt;i++)Tick();}
            bool Act(CareAgent a,CareConversation c,string action){Ready(c);return TryApplyChoice(a,"CV_"+c.id+"_"+action);}
            void NewCase()
            {
                writeFiles=false;studyPopulation=18;seed=260930;StartScenario(0,false,true);ConfigurePersonalInformation(true,out _);ConfigureExperimentControls(false,true,out _);ConfigureCommitmentModel(true,out _);paused=true;
                ConfigureFoundation(false,out _);nextLifeEvent=nextAssessment=nextHandover=nextMetric=nextEnvironmentMinute=1000000;autoAssignNewHousingApplications=false;
                foreach(var r in residents){r.nextRound=1000000;r.hunger=r.hygiene=r.loneliness=r.worry=r.discomfort=10;}
                ResetNeedLedger();Freeze();
            }
            void Together(CareAgent r,CareAgent s){r.position=Home(r).servicePoint;s.position=r.position;r.body.position=r.position;s.body.position=s.position;r.abilities=new CareAbilities();s.abilities=new CareAbilities();r.actionUntil=s.actionUntil=0;r.route.Clear();s.route.Clear();r.mealSupport=CareSupport.Prompt;}
            CareCommitment Promise(CareAgent r,CareAgent s,bool later=true)
            {Together(r,s);r.hunger=90;var c=CreateConversation(r,s,CareConversationPurpose.Request,"Meal",false,-1,true,CareNeedViewState.Unmet);Act(r,c,"SAY");Act(s,c,later?"PROMISE":"ACCEPT");return commitments.Last();}
            CareConversation Contact(CareCommitment p,string action)
            {
                var s=Person(p.responsibleId);var r=Person(p.residentId);s.actionUntil=r.actionUntil=0;s.route.Clear();r.route.Clear();
                var c=StartCommitmentContact(p,action);if(c==null)throw new Exception("Expected actual contact invitation: "+action);
                Act(s,c,"JOIN");for(int i=0;i<200&&c.state==CareConversationState.Approaching;i++)Tick();return c;
            }
            string Save(string label)
            {writeFiles=true;outputDirectory=Path.Combine(output,label);SaveSnapshot(label);writeFiles=false;return Path.Combine(outputDirectory,"savegame.json");}

            NewCase();var r=residents[0];var s=caregivers[0];var other=caregivers[1];var p=Promise(r,s);var t=Task(p.taskId);
            check("A clear request creates one linked promise and one unfinished work order",CommitmentModelEnabled&&p.responsibleId==s.id&&p.conversationId==t.conversationId&&t.commitmentId==p.id&&t.state==CareTaskState.Waiting&&r.hunger>80);
            check("A return window is recorded separately from actual service",p.earliest>minute&&p.latest>=p.earliest&&p.closedAt<0&&p.receipts.Single().understood&&t.arrived<0);
            check("A waiting resident can ask again or request cancellation without creating another order",Options(r).Any(o=>o.id=="PC_ASK_"+p.id)&&Options(r).Any(o=>o.id=="PC_CANCEL_"+p.id)&&tasks.Count==1);
            check("A stranger does not learn responsibility details",CommitmentDossier(p.id,other.id)=="此人没有收到相关责任安排，细节未知。"&&!Context(other).Contains("我负责的承诺"+p.id));
            check("A promised future return cannot be replayed early",!TryApplyChoice(s,"PC_RETURN_"+p.id)&&!TryApplyChoice(s,"CV_"+p.conversationId+"_PROMISE")&&tasks.Count==1);
            float original=p.latest;Tick(p.latest-minute+1);
            check("Expiry preserves responsibility and does not claim completion",p.overdueAt>=0&&p.responsibleId==s.id&&CommitmentOpen(p)&&t.state==CareTaskState.Waiting&&p.latest==original);
            check("A due return still claims the existing real task",TryApplyChoice(s,"PC_RETURN_"+p.id)&&t.state==CareTaskState.Travelling&&tasks.Count==1&&r.hunger>80);
            for(int i=0;i<200&&t.state!=CareTaskState.AwaitingFeedback;i++)Tick();
            check("Actual service precedes the commitment feedback state",t.state==CareTaskState.AwaitingFeedback&&p.state==CareCommitmentState.AwaitingFeedback&&p.closedAt<0);
            ResolveFeedback(t,"认可",false);Tick();
            check("Completion requires real service and an actual positive resident response",p.state==CareCommitmentState.Completed&&p.closedAt>=0&&t.attempts==1);

            NewCase();r=residents[0];s=caregivers[0];p=Promise(r,s);float oldFrom=p.earliest,oldTo=p.latest;
            r.sleeping=true;bool proposed=TryApplyChoice(s,"PC_DELAY_"+p.id);r.sleeping=false;
            check("Creating an uncommunicated delay proposal cannot overwrite the original window",proposed&&p.proposedEarliest>=0&&p.earliest==oldFrom&&p.latest==oldTo&&p.noticePending);
            var c=Contact(p,"delay");Act(s,c,"NOTICE");
            check("Sending a proposal is not agreement",p.earliest==oldFrom&&p.latest==oldTo&&c.views.Last().understood);
            Act(r,c,"NOTICE_NO");
            check("A refusal keeps the old window and responsibility",p.proposedEarliest<0&&p.earliest==oldFrom&&p.latest==oldTo&&p.responsibleId==s.id);
            Tick();TryApplyChoice(s,"PC_DELAY_"+p.id);c=conversations.Last();Act(s,c,"JOIN");for(int i=0;i<20&&c.state==CareConversationState.Approaching;i++)Tick();
            Act(s,c,"NOTICE");float proposedTo=p.proposedLatest;Act(r,c,"NOTICE_YES");
            check("Only a received mutual agreement changes the return window",p.proposedEarliest<0&&p.latest==proposedTo&&p.latest>oldTo&&p.events.Any(e=>e.kind=="delay_accepted"));

            NewCase();r=residents[0];s=caregivers[0];p=Promise(r,s);r.abilities.hearing=20;oldTo=p.latest;
            TryApplyChoice(s,"PC_DELAY_"+p.id);c=conversations.Last();Act(s,c,"JOIN");for(int i=0;i<20&&c.state==CareConversationState.Approaching;i++)Tick();Act(s,c,"NOTICE");
            check("An unheard proposal reveals no exact new window and cannot be confirmed",!p.receipts.Last().understood&&p.receipts.Last().earliest==-1&&!Options(r).Any(o=>o.id.EndsWith("NOTICE_YES"))&&!TryApplyChoice(r,"CV_"+c.id+"_NOTICE_YES")&&p.latest==oldTo);
            Act(r,c,"NOTICE_REPEAT");Act(s,c,"NOTICE_WRITTEN");Act(r,c,"NOTICE_YES");
            check("Channel repair can make a delay agreement real",p.events.Any(e=>e.kind=="delay_accepted")&&p.receipts.Last().understood);

            NewCase();r=residents[0];s=caregivers[0];p=Promise(r,s);t=Task(p.taskId);
            TryApplyChoice(r,"PC_CANCEL_"+p.id);
            check("A cancellation request is not silent deletion of work",p.cancelRequested&&t.state==CareTaskState.Waiting&&CommitmentOpen(p));
            c=Contact(p,"cancel");Act(s,c,"NOTICE");Act(r,c,"NOTICE_CANCEL");
            check("Actual mutual cancellation closes the promise without completing care",p.state==CareCommitmentState.Cancelled&&t.state==CareTaskState.Cancelled&&t.arrived<0&&r.hunger>80);

            NewCase();r=residents[0];s=caregivers[0];other=caregivers.First(x=>x!=s&&StaffOnDuty(x));p=Promise(r,s);
            var h=OfferHandover(p.id,s.id,other.id);
            check("Offering a handover reserves real preparation time but keeps the original owner",h!=null&&HandoverReserved(s)&&p.responsibleId==s.id&&!TryApplyChoice(other,"HO_ACCEPT_"+h.id));
            float ledgerBefore=staffMinuteLedger.Where(x=>x.staffId==s.id).Sum(x=>x.minutes);Tick(HandoverPrepareMinutes);
            check("Preparation consumes a single staff-minute category",h.state==CareHandoverState.Offered&&!HandoverReserved(s)&&Mathf.Approximately(staffMinuteLedger.Where(x=>x.staffId==s.id).Sum(x=>x.minutes)-ledgerBefore,HandoverPrepareMinutes));
            check("Unread packet detail is excluded from recipient context",!Context(other).Contains(h.packet)&&!CommitmentDossier(p.id,other.id).Contains(h.packet));
            check("Reading starts without transferring responsibility",TryApplyChoice(other,"HO_READ_"+h.id)&&h.state==CareHandoverState.Reading&&p.responsibleId==s.id);
            string readFile=Save("handover-reading");string hid=h.id,pid=p.id,fromId=s.id,toId=other.id,rid=r.id;
            bool loaded=LoadPlayableSave(readFile,out var result);writeFiles=false;p=Commitment(pid);h=handovers.First(x=>x.id==hid);s=Person(fromId);other=Person(toId);r=Person(rid);
            check("A version 6 restart restores an unfinished handover and original responsibility",loaded&&CommitmentModelEnabled&&h.state==CareHandoverState.Reading&&HandoverReserved(other)&&p.responsibleId==s.id);
            Tick(HandoverReadMinutes);
            check("Read completion exposes the packet but still needs acceptance",h.state==CareHandoverState.AwaitingDecision&&h.readAt>=0&&Context(other).Contains(h.packet)&&p.responsibleId==s.id);
            check("Explicit refusal retains the original owner",TryApplyChoice(other,"HO_DECLINE_"+h.id)&&h.state==CareHandoverState.Declined&&p.responsibleId==s.id);
            h=OfferHandover(p.id,s.id,other.id);Tick(HandoverPrepareMinutes);TryApplyChoice(other,"HO_READ_"+h.id);Tick(HandoverReadMinutes);bool accepted=TryApplyChoice(other,"HO_ACCEPT_"+h.id);
            check("Only explicit acceptance transfers responsibility once",accepted&&p.responsibleId==other.id&&h.state==CareHandoverState.Accepted&&!TryApplyChoice(other,"HO_ACCEPT_"+h.id));
            check("Handover does not silently inform the resident or former owner of future backend updates",p.noticePending&&p.receipts.All(x=>x.observerId!=r.id||x.kind!="handover")&&!CommitmentDossier(p.id,s.id).Contains("原时间窗"));
            c=Contact(p,"handover");Act(other,c,"NOTICE");Act(r,c,"NOTICE_ACK");
            check("A new owner actually contacts the resident and acknowledgment is not service",!p.noticePending&&p.receipts.Any(x=>x.observerId==r.id&&x.kind=="handover"&&x.understood)&&Task(p.taskId).state==CareTaskState.Waiting);

            NewCase();r=residents[0];s=caregivers[0];p=Promise(r,s,false);t=Task(p.taskId);TryApplyChoice(s,"PC_RETURN_"+p.id);
            for(int i=0;i<100&&t.state==CareTaskState.Travelling;i++)Tick();
            check("Care has an eligible concurrent brief explanation",t.state==CareTaskState.Serving&&Options(s).Any(o=>o.id=="BR_SAY_"+t.id));
            float remaining=t.remaining;ledgerBefore=staffMinuteLedger.Where(x=>x.staffId==s.id).Sum(x=>x.minutes);bool brief=TryApplyChoice(s,"BR_SAY_"+t.id);Tick(BriefTalkMinutes);var b=briefTalks.Last();
            check("A brief explanation overlaps care progress and adds no duplicate staff minutes",brief&&b.state=="等待回应"&&t.remaining<remaining&&Mathf.Approximately(staffMinuteLedger.Where(x=>x.staffId==s.id).Sum(x=>x.minutes)-ledgerBefore,BriefTalkMinutes)&&!ConversationReserved(s));
            check("An actual brief reply changes no service completion",TryApplyChoice(r,"BR_REPLY_"+b.id)&&b.ended>=0&&t.state==CareTaskState.Serving&&r.hunger>80);
            check("The same service attempt cannot replay a new brief-talk slot",!TryApplyChoice(s,"BR_SAY_"+t.id)&&briefTalks.Count==1);
            remaining=t.remaining;string phase=t.workflowPhase;float phaseLeft=t.workflowPhaseRemaining;RecoverTaskTeam(t);
            check("Interrupted care preserves remaining work and phase without applying benefits",t.resumeServicePhase&&t.remaining==remaining&&t.workflowPhase==phase&&t.workflowPhaseRemaining==phaseLeft&&r.hunger>80);
            s.actionUntil=0;s.route.Clear();bool reclaimed=Claim(s,t);for(int i=0;i<100&&t.state==CareTaskState.Travelling;i++)Tick();
            check("Reclaiming interrupted care continues the saved phase without charging the full duration",reclaimed&&t.state==CareTaskState.Serving&&!t.resumeServicePhase&&t.remaining<=remaining);
            string serviceFile=Save("partial-service");pid=p.id;int tid=t.id;remaining=t.remaining;
            loaded=LoadPlayableSave(serviceFile,out result);writeFiles=false;p=Commitment(pid);t=Task(tid);s=Executor(t);r=ResidentOf(t);
            check("A restart restores partial care and its responsibility identity",loaded&&t.state==CareTaskState.Serving&&t.remaining==remaining&&t.commitmentId==pid&&CommitmentOpen(p));
            for(int i=0;i<100&&t.state==CareTaskState.Serving;i++)Tick();float hunger=r.hunger;CompleteTask(t);
            check("Repeated completion cannot apply the same service benefit twice",t.state==CareTaskState.AwaitingFeedback&&r.hunger==hunger);
            ResolveFeedback(t,"未回应",false);Tick();
            check("No response preserves an unresolved responsibility rather than positive closure",p.state==CareCommitmentState.Unresolved&&p.noticePending&&CommitmentOpen(p));
            c=Contact(p,"feedback");Act(s,c,"NOTICE");Act(r,c,"NOTICE_MET");Tick();
            check("Actual follow-up feedback can close an unknown outcome without repeating care",p.state==CareCommitmentState.Completed&&t.feedback=="认可"&&t.attempts==1);

            var good=File.ReadAllText(readFile);string invalid=Path.Combine(output,"invalid-commitment.json"),currentRun=runId;
            bool Reject(Action<CareSaveGame> mutate)
            {var data=JsonUtility.FromJson<CareSaveGame>(good);mutate(data);File.WriteAllText(invalid,JsonUtility.ToJson(data));bool rejected=!LoadPlayableSave(invalid,out result)&&runId==currentRun;writeFiles=false;return rejected;}
            check("A rolled-back promise sequence is rejected before mutation",Reject(x=>x.commitmentSequence=0));
            check("An unknown responsible identity is rejected before mutation",Reject(x=>x.snapshot.commitments[0].responsibleId="MISSING"));
            check("Duplicate task responsibility is rejected before mutation",Reject(x=>{var copy=JsonUtility.FromJson<CareCommitment>(JsonUtility.ToJson(x.snapshot.commitments[0]));copy.id="P000002";x.commitmentSequence=2;x.snapshot.commitments.Add(copy);}));
            check("False completion without service is rejected before mutation",Reject(x=>{x.snapshot.commitments[0].state=CareCommitmentState.Completed;x.snapshot.commitments[0].closedAt=1;}));
            check("A handover cannot restore simultaneous task work",Reject(x=>x.snapshot.agents.First(a=>a.id==x.snapshot.handovers[0].toId).taskId=x.snapshot.commitments[0].taskId));
            check("Unknown receipt details cannot smuggle a precise window",Reject(x=>x.snapshot.commitments[0].receipts[0].understood=false));
            check("Disabling commitments cannot orphan open responsibility in a save",Reject(x=>x.controls.commitmentsEnabled=false));
            check("Unknown commitment schemas are rejected before mutation",Reject(x=>x.commitmentSchemaVersion=99));
            var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"--carehome-step2-save");string legacy=index>=0&&index+1<args.Length?args[index+1]:"";
            loaded=File.Exists(legacy)&&LoadPlayableSave(legacy,out result);writeFiles=false;
            check("A real v5 save preserves step2 behavior without inventing historical promises",loaded&&CommunicationModelEnabled&&!CommitmentModelEnabled&&commitments.Count==0);

            NewCase();r=residents[0];s=caregivers[0];Together(r,s);r.hunger=90;c=CreateConversation(r,s,CareConversationPurpose.Request,"Meal",false,-1,true,CareNeedViewState.Unmet);
            for(int i=0;i<180&&!commitments.Any(x=>x.state==CareCommitmentState.Completed);i++)Advance(1);
            check("The autonomous local decision loop can promise, actually serve and collect feedback",commitments.Any(x=>x.residentId==r.id&&x.state==CareCommitmentState.Completed)&&tasks.Any(x=>x.residentId==r.id&&x.feedbackAt>=0));
            check("New timings are registered as assumptions rather than calibrated facts",ParameterEvidence().Count(x=>x.id.StartsWith("commitment.")&&x.calibrationStatus=="not_calibrated")==7);
            Save("autonomous-final");report.Add("API requests: "+ai.Requests);return passed&&ai.Requests==0;
        }
    }
}
