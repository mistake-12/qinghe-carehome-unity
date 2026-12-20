using System;
using System.Linq;
using UnityEngine;

namespace CareHome.Editor
{
    public static class CareLifeRegression
    {
        static void Fixture(CareHomeSimulation sim)
        {sim.StartScenario(2);sim.paused=true;sim.ai.forceLocal=true;sim.lifeEventsEnabled=false;foreach(var a in sim.agents)a.nextDecision=100000;}
        static void Step(CareHomeSimulation sim,int minutes)
        {for(int i=0;i<minutes;i++){foreach(var a in sim.agents)a.nextDecision=100000;sim.Advance(1);}}
        static void Wish(CareHomeSimulation sim,CareAgent a,string kind)
        {a.wish=new CareWish{kind=kind,title=CareHomeSimulation.WishTitle(kind),created=sim.minute,expires=sim.minute+240,source="测试夹具"};}
        public static void Run(CareHomeSimulation sim,Action<bool,string> need)
        {
            Fixture(sim);var r=sim.residents[0];r.hunger=90;
            need(sim.TryApplyChoice(r,"FAMILIAR_Meal"),"Resident can explicitly request a familiar caregiver");
            var t=sim.Task(r.taskId);int chosen=t.preferredCaregiver;
            var other=sim.caregivers.First(x=>sim.IsOnDuty(x)&&sim.caregivers.IndexOf(x)!=chosen);
            need(!sim.Claim(other,t)&&sim.PrefersOnly(t),"Other staff cannot bypass the resident's temporary familiar-care preference");
            var waitingState=t.state;t.state=CareTaskState.Serving;
            need(!sim.PrefersOnly(t),"In-progress service is not misreported to the family or UI as waiting for a familiar caregiver");t.state=waitingState;
            r.worry=100;r.loneliness=100;
            need(sim.TryApplyChoice(sim.families[0],"CALL"),"Family receives a direct account before giving feedback");
            Step(sim,20);
            need(sim.TryApplyChoice(sim.families[0],"FOLLOWUP")&&t.coordinationRequested,"Family feedback is grounded in observed distress and an actual waiting request");
            need(sim.TryApplyChoice(sim.manager,"COORDINATE_"+t.id)&&t.alternativeOffered&&sim.PrefersOnly(t),"Manager proposes an alternative without forcing resident consent");
            need(sim.TryApplyChoice(r,"ACCEPT_ANY")&&!sim.PrefersOnly(t)&&sim.Claim(other,t),"Resident independently accepts another caregiver and changes actual ownership");
            float trust=r.trust[sim.caregivers.IndexOf(other)];Step(sim,100);
            need(t.state==CareTaskState.AwaitingFeedback&&r.trust[sim.caregivers.IndexOf(other)]==trust,
                "Delivered service waits for the resident before changing caregiver trust");
            need(sim.TryApplyChoice(r,"CONFIRM_"+t.id)&&t.state==CareTaskState.Completed&&t.feedback=="认可"
                &&r.trust[sim.caregivers.IndexOf(other)]!=trust,
                "Resident feedback changes trust and closes the delivered service");
            Fixture(sim);r=sim.residents[0];r.loneliness=90;
            var family=sim.families[0];family.visiting=true;family.position=sim.map.rooms.First(x=>x.id==r.roomId).servicePoint;
            family.visitUntil=sim.minute+40;family.route.Clear();
            t=sim.CreateTask(r,"Social");
            need(sim.TryApplyChoice(family,"HELP_"+t.id)&&t.executorId==family.id&&t.state==CareTaskState.Serving,
                "A family member who actually reached the room can choose a nonclinical companionship task");
            Step(sim,13);
            need(t.state==CareTaskState.AwaitingFeedback&&t.arrived>=t.claimed&&sim.records.Any(x=>x.agentId==family.id&&x.trigger=="家属实际帮助"),
                "Family help consumes real time and waits for resident feedback instead of closing on selection");
            Fixture(sim);r=sim.residents[0];r.hunger=90;sim.TryApplyChoice(r,"FAMILIAR_Meal");t=sim.Task(r.taskId);Step(sim,61);
            need(t.preferenceReleased&&!sim.PrefersOnly(t),"Familiar-care wait is bounded and releases automatically");
            Fixture(sim);var a=sim.residents[0];var b=sim.residents[1];Wish(sim,a,"FRIEND");Wish(sim,b,"FRIEND");float relation=a.friendship[1];
            need(sim.Invite(a,b)&&sim.LoungeReservations()==2,"Invitation reserves two lounge places without moving the invited resident");
            var m=sim.meetings.Last();
            need(b.meetingId<0&&a.friendship[1]==relation&&a.wish.state=="进行中","Invitation alone neither establishes attendance nor fulfils a wish");
            need(sim.TryApplyChoice(b,"ACCEPT_INVITE_"+m.id),"Invited resident can accept through the same legal action path as the model");
            need(a.friendship[1]==relation,"Acceptance alone does not award friendship");
            Step(sim,95);
            need(m.state=="已完成"&&a.friendship[1]==relation+7&&b.friendship[0]==relation+7,"Both agents arrive and converse for 20 minutes before mutual friendship increases");
            need(a.wish.state=="已完成"&&b.wish.state=="已完成"&&sim.wishesCompleted==2&&sim.LoungeReservations()==0,"Completed shared activity fulfils both wishes once and releases reservations");
            Step(sim,15);need(sim.wishesCompleted==2,"Completed wishes are not awarded repeatedly");
            Fixture(sim);a=sim.residents[0];b=sim.residents[1];relation=a.friendship[1];sim.Invite(a,b);m=sim.meetings.Last();
            need(sim.TryApplyChoice(b,"DECLINE_INVITE_"+m.id)&&m.state=="已婉拒"&&sim.LoungeReservations()==0&&a.friendship[1]==relation,"Declining an invitation releases places without imaginary relationship gains");
            need(!sim.TryApplyChoice(b,"ACCEPT_INVITE_"+m.id),"Late acceptance cannot revive a declined invitation");
            Fixture(sim);a=sim.residents[0];b=sim.residents[1];sim.Invite(a,b);m=sim.meetings.Last();Step(sim,91);
            need(!m.Active&&sim.LoungeReservations()==0&&sim.meetingsCompleted==0,"Unanswered invitation times out without trapping either person");
            Fixture(sim);a=sim.residents[0];b=sim.residents[1];sim.Invite(a,b);sim.AnswerInvitation(b,sim.meetings.Last().id,true);sim.CreateTask(b,"Meal");
            need(sim.meetings.All(x=>!x.Active)&&a.meetingId<0&&b.meetingId<0&&sim.LoungeReservations()==0,"New care need interrupts a meeting and releases both reservations");
            Fixture(sim);
            var mobile=sim.residents.Where(x=>x.mobilitySupport<=CareSupport.Prompt).Take(9).ToArray();
            need(sim.Invite(mobile[0],mobile[1])&&sim.Invite(mobile[2],mobile[3])&&sim.Invite(mobile[4],mobile[5])&&!sim.Invite(mobile[6],mobile[7]),"Three invitations fill six lounge places; fourth pair is rejected");
            need(!sim.TryApplyChoice(mobile[8],"READ"),"Reading respects places reserved for accepted or pending meetings");
            Fixture(sim);r=sim.residents[0];Wish(sim,r,"READ");
            need(sim.StartLifeEvent("READING")&&sim.TryApplyChoice(r,"READ"),"Reading event offers an actual reachable activity");Step(sim,80);
            need(r.wish.state=="已完成"&&sim.lifeEvents[0].participants.Contains(0),"Reading wish requires actual travel and a completed reading duration");Step(sim,11);
            need(sim.lifeEvents[0].state=="已回应","Reading event reports actual participant completion");
            Fixture(sim);r=sim.residents[0];Wish(sim,r,"CALL");sim.StartLifeEvent("PHONE",0);r.sleeping=true;
            need(!sim.TryApplyChoice(sim.families[0],"CALL")&&sim.TryApplyChoice(sim.families[0],"CALL_LATER")&&r.wish.state=="进行中","Family defers a call while resident sleeps; no false wish completion");
            r.sleeping=false;need(sim.TryApplyChoice(sim.families[0],"CALL")&&r.wish.state=="进行中","A connected call has not yet fulfilled a social wish");
            Step(sim,13);need(r.wish.state=="已完成"&&sim.lifeEvents[0].state=="已回应","A completed family call fulfils the wish and resolves the phone event");
            Fixture(sim);r=sim.residents[0];Wish(sim,r,"QUIET");sim.minute=1330;
            need(!sim.StartLifeEvent("READING")&&sim.StartLifeEvent("INSOMNIA",0),"Night has a distinct wakeful event and does not open reading sessions");
            need(sim.TryApplyChoice(r,"REST"),"Wakeful resident can choose quiet rest");Step(sim,60);
            need(r.wish.state=="已完成"&&sim.lifeEvents[0].state=="已回应","Night event resolves through completed rest");
            Fixture(sim);r=sim.residents[0];
            need(sim.AcceptDecision(r,r.revision,sim.minute,new CareChoice{optionId="REST",wishId="invented"},"测试夹具")&&r.wish!=null&&r.wish.source.StartsWith("规则愿望"),"Invalid or absent model wish is transparently replaced by a legal rule wish");
            need(sim.ai.Requests==0,"Life-system regression makes zero API calls");
            Fixture(sim);sim.lifeEventsEnabled=true;
            for(int i=0;i<2880;i++)
            {
                sim.Advance(1);
                if(sim.LoungeReservations()>6)throw new Exception("Lounge overbooked in autonomous run");
                foreach(var person in sim.residents)
                    if(person.meetingId>=0&&!sim.meetings.Any(x=>x.id==person.meetingId&&x.Active))throw new Exception("Resident left attached to an ended meeting");
            }
            need(sim.wishesCompleted>10&&sim.meetingsCompleted>0&&sim.lifeEvents.Any(x=>x.kind=="PHONE")&&sim.lifeEvents.Any(x=>x.kind=="INSOMNIA"),"48-hour life run: "+sim.wishesCompleted+" fulfilled wishes, "+sim.meetingsCompleted+" completed meetings, day and night events");
            sim.outputDirectory=System.IO.Path.GetFullPath("Assets/Game/NursingHome/Documentation/QA-Life");sim.writeFiles=true;sim.SaveSnapshot("Life systems autonomous regression");sim.writeFiles=false;
            var json=System.IO.File.ReadAllText(System.IO.Path.Combine(sim.outputDirectory,"snapshot.json"));
            need(json.Contains("friendship")&&json.Contains("meetings")&&json.Contains("lifeEvents")&&json.Contains("wish")&&!json.Contains("apiKey"),"Relationships, wishes, invitation states and events persist without API secrets");
        }
    }
}
