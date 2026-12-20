using System;
using System.Linq;
using UnityEngine;

namespace CareHome.Editor
{
    public static class CareAgentRegression
    {
        public static void Run(CareHomeSimulation sim,Action<bool,string> need)
        {
            foreach(var size in new[]{new Vector2(1600,900),new Vector2(1920,1080),new Vector2(1280,720),new Vector2(2560,1080),new Vector2(1080,1920)})
            foreach(int mode in new[]{0,1,2})
            {
                var canvas=CareHomeLayout.Canvas(size.x,size.y);bool open=mode>0,expanded=mode==2;
                var map=CareHomeLayout.MapViewport(size.x,size.y,open,expanded);float dockY=900-CareHomeLayout.DockHeight(open,expanded);
                need(Mathf.Abs(canvas.width/canvas.height-16f/9)<.001f&&canvas.x>=0&&canvas.y>=0&&canvas.xMax<=size.x+.01f&&canvas.yMax<=size.y+.01f,"16:9 canvas inside "+size+" dock mode "+mode);
                need(map.xMin>=0&&map.yMin>=0&&map.xMax<=1.001f&&map.yMax<=1.001f&&map.width>0&&map.height>0,"Map viewport remains inside landscape canvas");
                if(open)for(int i=0;i<4;i++)
                {var col=CareHomeLayout.Column(i,4,dockY+49,900-dockY-61);need(col.xMin>=0&&col.xMax<=1600&&col.yMin>dockY&&col.yMax<=900&&col.width>350,"Horizontal diary column stays within bounds");}
            }
            sim.StartScenario(2);sim.paused=true;
            var r=sim.residents[0];var c=sim.caregivers[1];
            need(sim.CreateTask(r,"made-up-task")==null,"Unknown task kinds cannot silently become device checks");
            need(!sim.Claim(r,new CareTask()),"Only authorized on-duty care staff can claim institution tasks");
            need(!sim.ai.Configure(null,"x","x",out var error)&&!string.IsNullOrEmpty(error),"Null API endpoint is rejected without crashing");
            need(!sim.ai.Configure("https://api.deepseek.com/chat/completions#secret","x","x",out error),"API endpoint fragments are rejected");
            need(CareHomeAI.EstimateReservation(new string('汉',1200))>3600,"Request budget scales with payload bytes instead of a fixed token guess");
            var task=sim.CreateTask(r,"Meal");sim.minute+=35;
            int ticket=++sim.device.revision;sim.device.pendingDecision=true;
            sim.SetDevices(false);
            need(!sim.AcceptDecision(sim.device,ticket,sim.minute,new CareChoice{optionId="ALERT_"+task.id},"fixture")&&!task.alerted&&sim.Options(sim.device).Count==0,"Disabling device rejects an in-flight alert and prevents future choices");
            ticket=++sim.manager.revision;sim.manager.pendingDecision=true;sim.SetPolicy(2);
            need(!sim.AcceptDecision(sim.manager,ticket,sim.minute,new CareChoice{optionId="POLICY_WAIT"},"fixture")&&sim.policy==2&&sim.Options(sim.manager).Count==0,"Manual policy wins over stale manager response until the next planning boundary");
            sim.residents[1].pendingDecision=true;sim.caregivers[2].pendingDecision=true;sim.ai.CancelPending();
            need(sim.agents.All(x=>!x.pendingDecision),"Cancelling transport releases every agent's pending state");
            ticket=++c.revision;c.pendingDecision=true;
            need(sim.Claim(c,task)&&!c.pendingDecision,"Task reservation invalidates an older pending caregiver request");
            var other=sim.CreateTask(sim.residents[2],"Meal");
            need(!sim.AcceptDecision(c,ticket,sim.minute,new CareChoice{optionId="TASK_"+other.id},"fixture")&&c.taskId==task.id&&other.caregiver<0,"Late response cannot steal or duplicate a reserved job");
            var originalTarget=other.target;other.target=new Vector2(500,500);
            need(!sim.Claim(sim.caregivers[0],other)&&other.state==CareTaskState.Waiting&&sim.caregivers[0].taskId<0,"Unreachable target leaves ownership available and does not strand the caregiver");other.target=originalTarget;
            sim.StartScenario(2);sim.paused=true;c=sim.caregivers[1];
            need(sim.TryApplyChoice(c,"STATION"),"Idle caregiver can choose the nurses station");
            task=sim.CreateTask(sim.residents[0],"Meal");
            need(c.route.Count==0&&c.actionUntil==0&&sim.TryApplyChoice(c,"TASK_"+task.id),"A new job interrupts station travel or waiting immediately");
            sim.StartScenario(2);sim.paused=true;
            foreach(int i in new[]{0,1,5})sim.residents[i].hygiene=90;
            need(sim.TryApplyChoice(sim.residents[0],"WASH")&&sim.TryApplyChoice(sim.residents[1],"WASH")&&!sim.TryApplyChoice(sim.residents[5],"WASH"),"Bathroom reserves two slots while walking and rejects a third independent resident");
            sim.CreateTask(sim.residents[0],"Hygiene");
            need(sim.TryApplyChoice(sim.residents[5],"WASH"),"Replacing an activity with a service request releases its facility reservation");
            sim.StartScenario(2);sim.paused=true;
            r=sim.residents[0];task=sim.CreateTask(r,"Meal");float trustBeforeFeedback=r.trust[1];float satisfactionBeforeFeedback=r.satisfaction;
            need(sim.Claim(sim.caregivers[1],task),"Caregiver can start feedback lifecycle fixture");
            for(int i=0;i<150&&task.state!=CareTaskState.AwaitingFeedback;i++)
            {foreach(var agent in sim.agents)agent.nextDecision=100000;sim.Advance(1);}
            need(task.state==CareTaskState.AwaitingFeedback&&sim.CreateTask(r,"Social")==null&&r.taskId<0
                &&r.trust[1]==trustBeforeFeedback&&r.satisfaction==satisfactionBeforeFeedback,
                "A resident awaiting feedback cannot receive a second personal request that a recheck would overwrite");
            need(sim.TryApplyChoice(r,"RECHECK_"+task.id)&&task.state==CareTaskState.Waiting&&r.taskId==task.id
                &&task.feedback==""&&task.feedbackAt<0&&r.trust[1]<trustBeforeFeedback,
                "Recheck preserves sole task ownership and clears stale feedback from the previous attempt");
            sim.StartScenario(2);sim.paused=true;
            r=sim.residents[0];task=sim.CreateTask(r,"Meal");
            trustBeforeFeedback=r.trust[1];satisfactionBeforeFeedback=r.satisfaction;
            need(sim.Claim(sim.caregivers[1],task),"Caregiver can start a no-response service fixture");
            for(int i=0;i<250&&task.state!=CareTaskState.Completed;i++)
            {foreach(var agent in sim.agents)agent.nextDecision=100000;sim.Advance(1);}
            need(task.state==CareTaskState.Completed&&task.feedback=="未回应"
                &&r.trust[1]==trustBeforeFeedback&&r.satisfaction==satisfactionBeforeFeedback,
                "No resident response closes as unknown without awarding satisfaction or caregiver trust");
            sim.StartScenario(0);sim.paused=true;
            var reassigned=sim.caregivers[0];sim.ScheduleCaregiverShift(0,true);
            sim.minute=1320;sim.Advance(1);
            need(reassigned.nightShift&&reassigned.pendingShift<0,"An early-index caregiver can enter a newly assigned night shift");
            sim.minute=1800;sim.Advance(1);
            need(sim.AllPositionsWalkable()&&reassigned.route.Count>0,
                "Reassigned night caregiver finds an existing rest room after the morning handover");
            sim.StartScenario(2);sim.paused=true;r=sim.residents[0];
            foreach(var a in sim.agents)a.nextDecision=100000;
            r.tiredness=60;need(sim.TryApplyChoice(r,"REST"),"Resident chooses a quiet rest");
            for(int i=0;i<20;i++)sim.Advance(1);
            need(r.tiredness<60,"Quiet rest actually reduces tiredness");
            sim.StartScenario(2);sim.paused=true;r=sim.residents[0];
            ticket=++r.revision;r.pendingDecision=true;
            need(!sim.AcceptDecision(r,ticket,sim.minute-241,new CareChoice{optionId="REST"},"fixture")&&!r.pendingDecision,"Expired decision is rejected and pending state is released");
            // An explicitly seeded accepted plan tests reuse without spending API credit.
            r.aiAction="REST";r.aiReason="本轮先安静休息";r.lastAI=sim.minute;r.lastAIRequest=sim.minute;
            sim.RequestDecision(r,"Plan-reuse fixture");
            need(sim.planDecisions==1&&sim.ai.Requests==0&&r.lastSource.StartsWith("AI计划执行"),"Accepted AI plan is executed with current facts and no repeated API call");
            sim.StartScenario(2);sim.paused=true;
            var priorityTask=sim.CreateTask(sim.residents[0],"Meal");sim.minute+=80;
            c=sim.caregivers[1];
            float balancedScore=sim.Options(c).First(x=>x.task==priorityTask.id).score;
            sim.SetPolicy(1);
            float waitingScore=sim.Options(c).First(x=>x.task==priorityTask.id).score;
            need(waitingScore>balancedScore+20,"Waiting-first policy measurably raises an old task's priority");
            sim.StartScenario(2);sim.paused=true;r=sim.residents[0];
            task=sim.CreateTask(r,"Meal");
            var call=sim.signals.FirstOrDefault(x=>x.id==task.signalId);
            if(call==null)
            {
                call=new CareSignal{id=sim.signals.Count+1,resident=0,taskId=task.id,
                    deviceId=sim.careDevices[0].id,kind="resident_call",detected=sim.minute,nextReminder=sim.minute+1};
                sim.signals.Add(call);task.signalId=call.id;
            }
            sim.minute+=r.Personality.patience*1.5f+2;
            need(sim.TryApplyChoice(r,"CANCEL")&&task.state==CareTaskState.Cancelled,
                "Resident can withdraw a pending request while its device observation remains unverified");
            foreach(var agent in sim.agents)agent.nextDecision=100000;
            call.nextReminder=sim.minute+.5f;
            sim.Advance(1);sim.Advance(11);
            need(call.state=="escalated"&&call.taskId!=task.id&&sim.tasks.Any(x=>x.id==call.taskId&&x.kind=="VerifySignal"&&x.signalId==call.id),
                "Escalated device observation replaces a cancelled linked task with a reachable human verification task");
            sim.StartScenario(2);sim.paused=true;
            need(sim.families.Select(x=>x.familyStyle).Distinct().Count()==4&&sim.families[1].nextVisit>sim.families[0].nextVisit,
                "Family profiles have four contact patterns with different visit opportunities");
            var offline=sim.careDevices.First(x=>x.state=="online");offline.state="offline";offline.offlineUntil=sim.minute+60;
            need(sim.TryApplyChoice(sim.device,"REPORT_OFFLINE_"+offline.id)&&offline.offlineReported
                &&sim.manager.memories.Any(x=>x.Contains(offline.id)),
                "Device agent reports an offline sensor without treating missing observations as normal");
            var reserved=sim.families[3];reserved.visitObserved=true;reserved.observedRating=50;
            need(sim.TryApplyChoice(reserved,"NO_RATE")&&!reserved.visitObserved&&reserved.satisfaction<0,
                "A cautious family member may leave a direct contact unrated");
            var concerned=sim.families[0];concerned.visitObserved=true;concerned.observedRating=50;
            need(sim.TryApplyChoice(concerned,"FOLLOWUP")&&concerned.familyConcernOpen
                &&sim.TryApplyChoice(sim.manager,"REPLY_FAMILY_0")&&!concerned.familyConcernOpen,
                "Manager explicitly answers a family concern using observed facts");
            need(concerned.followupSentForContact&&!sim.Options(concerned).Any(x=>x.id=="FOLLOWUP")
                &&!sim.TryApplyChoice(concerned,"FOLLOWUP"),
                "One direct contact cannot repeatedly submit the same concern after the manager replies");
            sim.residents[concerned.linkedResident].sleeping=false;
            need(sim.TryApplyChoice(concerned,"CALL")&&concerned.followupSentForContact,
                "A newly connected call does not reset the follow-up limit before actual conversation");
            for(int i=0;i<13;i++)sim.Advance(1);
            need(!concerned.followupSentForContact&&sim.contacts.Any(x=>x.familyId==concerned.id&&x.state=="已完成"),
                "A completed twelve-minute call creates new direct contact and resets the one-follow-up limit");
            sim.StartScenario(2);sim.paused=true;
            var caller=sim.families[1];caller.nextVisit=sim.minute;caller.nextVisitPrompt=sim.minute;
            need(sim.Options(caller).First(x=>x.id=="DEFER_VISIT").score>sim.Options(caller).First(x=>x.id=="VISIT").score,
                "A phone-preferring family can autonomously defer an in-person visit");
            foreach(var agent in sim.agents)agent.nextDecision=100000;
            sim.Advance(1);
            need(caller.nextVisitPrompt>=sim.minute+239,"A due visit creates one decision opportunity per four-hour window");
            caller.nextDecision=sim.minute+500;
            for(int i=0;i<5;i++)sim.Advance(1);
            need(caller.nextDecision>sim.minute+400,
                "An overdue visit does not wake the family agent every simulated minute");
            need(sim.TryApplyChoice(caller,"DEFER_VISIT")&&caller.nextVisit>sim.minute+4000
                &&caller.nextVisitPrompt==caller.nextVisit,
                "Deferring a visit moves the next opportunity without disabling phone contact");
            sim.StartScenario(2);sim.paused=true;
            caller=sim.families[1];caller.nextVisit=sim.minute;caller.nextVisitPrompt=sim.minute;
            var originalEntrance=sim.map.staffArrival;sim.map.staffArrival=new Vector2(500,500);
            need(!sim.TryApplyChoice(caller,"VISIT")&&!caller.visiting&&caller.nextVisit==sim.minute
                &&(caller.body==null||!caller.body.gameObject.activeSelf),
                "An unreachable family visit does not consume the weekly opportunity or strand a visible character");
            sim.map.staffArrival=originalEntrance;
            sim.StartScenario(2);sim.paused=true;
            task=sim.CreateTask(sim.residents[0],"Hygiene");sim.minute+=46;
            sim.careLead.fatigue=50;
            need(sim.TryApplyChoice(sim.manager,"REVIEW_BACKLOG_"+task.id)&&task.managerReviewRequested
                &&sim.TryApplyChoice(sim.careLead,"COORDINATE_STAFF_"+task.id)&&task.staffCoordinationCompleted&&task.alerted
                &&task.state==CareTaskState.Waiting,
                "Manager requests and senior nurse performs coordination without pretending the service finished");
            for(int i=0;i<7;i++)
            {foreach(var agent in sim.agents)agent.nextDecision=100000;sim.Advance(1);}
            need(sim.careLead.fatigue>45,"Senior nurse coordination time does not count as restorative staff rest");
            sim.StartScenario(2);sim.paused=true;
            r=sim.residents[0];r.hunger=100;r.abilities.hearing=30;r.nextRound=sim.minute;
            foreach(var agent in sim.agents)agent.nextDecision=100000;
            sim.Advance(1);
            var round=sim.tasks.First(x=>x.kind=="Round"&&x.resident==0&&x.state==CareTaskState.Waiting);
            need(sim.Claim(sim.caregivers[0],round),"Caregiver can perform a scheduled room contact");
            for(int i=0;i<90&&round.state!=CareTaskState.Completed;i++)
            {foreach(var agent in sim.agents)agent.nextDecision=100000;sim.Advance(1);}
            var clarify=sim.tasks.FirstOrDefault(x=>x.kind=="ClarifyNeed"&&x.resident==0&&x.state==CareTaskState.Waiting);
            need(clarify!=null&&clarify.source=="round_ambiguous:T"+round.id
                &&!sim.Claim(sim.caregivers[0],clarify)&&sim.Claim(sim.nurses[0],clarify),
                "Low-hearing resident creates a real nurse clarification job rather than an invented request");
            for(int i=0;i<90&&clarify.state!=CareTaskState.Completed;i++)
            {foreach(var agent in sim.agents)agent.nextDecision=100000;sim.Advance(1);}
            need(clarify.state==CareTaskState.Completed&&sim.tasks.Any(x=>x.source=="clarified_contact:T"+clarify.id&&x.resident==0),
                "Nurse must arrive and spend time clarifying before a concrete care request is recorded");
            sim.StartScenario(2);sim.paused=true;
            r=sim.residents[14];r.abilities.selfCare=40;r.abilities.mobility=40;r.hygieneSupport=CareSupport.Independent;
            for(int i=0;i<181;i++)
            {foreach(var agent in sim.agents)agent.nextDecision=100000;sim.Advance(1);}
            var assessment=sim.tasks.First(x=>x.kind=="AssessSupport"&&x.resident==14&&x.state==CareTaskState.Waiting);
            need(sim.Claim(sim.nurses[0],assessment),"Nurse can accept an in-person support assessment");
            for(int i=0;i<90&&assessment.state!=CareTaskState.Completed;i++)
            {foreach(var agent in sim.agents)agent.nextDecision=100000;sim.Advance(1);}
            need(r.hygieneAdvicePending&&r.hygieneSupport==CareSupport.Independent
                &&sim.Options(sim.nurses[0]).All(x=>!x.id.StartsWith("REVIEW_PLAN_"))
                &&sim.TryApplyChoice(sim.careLead,"REVIEW_PLAN_14")&&r.hygieneSupport==CareSupport.AssistTwo,
                "Nurse observes and proposes a change; senior nurse alone authorizes the support-plan update");
            for(int scenario=0;scenario<3;scenario++)
            {
                sim.StartScenario(scenario);sim.paused=true;
                for(int i=0;i<2880;i++)
                {
                    sim.Advance(1);
                    if(i%30!=0)continue;
                    if(!sim.AllPositionsWalkable())throw new Exception("Character entered a wall in scenario "+scenario+" minute "+i);
                    foreach(var t in sim.tasks.Where(x=>x.state==CareTaskState.Travelling||x.state==CareTaskState.Serving))
                    {
                        var executor=sim.agents.FirstOrDefault(x=>x.id==t.executorId);
                        var partner=sim.agents.FirstOrDefault(x=>x.id==t.partnerId);
                        if(executor==null||executor.taskId!=t.id||t.requiredStaff==2&&(partner==null||partner.taskId!=t.id)||
                            t.source=="resident"&&sim.residents[t.resident].taskId!=t.id)throw new Exception("Task ownership diverged");
                        if(t.state==CareTaskState.Travelling&&sim.minute-t.claimed>120)
                            throw new Exception("Travel stalled T"+t.id+" "+t.kind+" resident="+sim.residents[t.resident].id+
                                " executor="+t.executorId+" route="+executor.route.Count+" position="+executor.position+
                                " partner="+t.partnerId+" partnerRoute="+(partner==null?-1:partner.route.Count)+" since="+(sim.minute-t.claimed));
                    }
                    if(sim.tasks.Where(x=>x.source=="resident"&&(x.state==CareTaskState.Waiting||x.state==CareTaskState.Travelling||x.state==CareTaskState.Serving)).GroupBy(x=>x.resident).Any(x=>x.Count()>1))throw new Exception("Duplicate resident request");
                    if(sim.agents.Any(x=>x.pendingDecision))throw new Exception("Offline agent stuck awaiting a response");
                }
                int count=sim.tasks.Count(x=>x.state==CareTaskState.Completed);
                if(scenario==0)need(sim.signals.All(x=>sim.careDevices.Any(d=>d.id==x.deviceId&&d.kind=="call_button"))
                    &&sim.records.Where(x=>x.agentId==sim.device.id).All(x=>!x.action.StartsWith("CHECK_")),
                    "Scenario A never creates passive-sensor signals or omniscient device position checks");
                else need(sim.signals.Any(x=>sim.careDevices.Any(d=>d.id==x.deviceId&&d.kind!="call_button")),
                    "Passive observations enter only sensor-enabled scenarios B and C");
                need(count>40,"48-hour autonomous scenario "+scenario+": "+count+" services completed; no duplicate ownership, stuck travel or blocked pending state");
            }
            need(sim.ai.Requests==0,"Regression and six simulated days spent zero API requests");
        }
    }
}
