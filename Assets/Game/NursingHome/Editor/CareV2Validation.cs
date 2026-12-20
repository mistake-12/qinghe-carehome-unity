using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CareHome.Editor
{
    [InitializeOnLoad]
    public static class CareV2Validation
    {
        const string ReportPath="Assets/Game/NursingHome/Documentation/V2Validation.txt";
        static readonly List<string> report=new List<string>();
        static CareV2Validation(){EditorApplication.playModeStateChanged+=OnState;}
        public static void RunBatch()
        {
            EditorSceneManager.OpenScene(NursingHomeBuilder.ScenePath,OpenSceneMode.Single);
            UnityEngine.Object.FindObjectOfType<NursingHomeMap>().enableSimulation=false;
            SessionState.SetBool("CareHome.V2QA",true);
            EditorApplication.isPlaying=true;
        }
        static void OnState(PlayModeStateChange state)
        {
            if(state!=PlayModeStateChange.EnteredPlayMode||!SessionState.GetBool("CareHome.V2QA",false))return;
            EditorApplication.delayCall+=Run;
        }
        static void Need(bool condition,string text)
        {if(!condition)throw new Exception("V2 CHECK FAILED: "+text);report.Add("PASS: "+text);}
        static void Run()
        {
            report.Clear();report.Add("CARE HOME V2 OFFLINE VERIFICATION "+DateTime.Now.ToString("s"));
            try
            {
                var map=UnityEngine.Object.FindObjectOfType<NursingHomeMap>();
                var sim=map.GetComponent<CareHomeSimulation>()??map.gameObject.AddComponent<CareHomeSimulation>();
                sim.Initialize(map,0,true,false);sim.paused=true;
                Need(map.rooms.Count(x=>x.kind=="Resident"&&x.capacity==1)==12&&map.rooms.Count(x=>x.kind=="Resident"&&x.capacity==2)==6,
                    "12 single and 6 double rooms appear in the running scene");
                Need(sim.residents.Count==24&&sim.residents.Select(x=>x.bedId).Distinct().Count()==24&&
                    sim.residents.GroupBy(x=>x.roomId).All(g=>g.Count()<=map.rooms.First(r=>r.id==g.Key).capacity),
                    "24 residents each occupy a unique bed within room capacity");
                Need(sim.roomPlacements.Count==24&&sim.roomPlacements.All(x=>x.facilities.Count>=14&&
                    x.facilities.All(d=>!float.IsInfinity(d.distance)&&d.distance>0)),
                    "Each placement records reachable path distance to every public room");
                Need(sim.AllPositionsWalkable(),"Reassigned residents and staff start at clear points");
                Need(sim.caregivers.Where(x=>x.recruited).All(x=>sim.weekShifts.Count(s=>s.staffId==x.id)==5),
                    "Every recruited caregiver starts with five eight-hour shifts per week");
                Need(sim.caregivers.Count(sim.IsOnDuty)==2,"Monday morning uses two actual early-shift caregivers");
                sim.minute=900;Need(sim.caregivers.Count(sim.IsOnDuty)==1,"Monday afternoon has one caregiver and reports two-person coverage as scarce");
                sim.minute=1400;Need(sim.caregivers.Count(sim.IsOnDuty)==2,"Night roster covers the crossing-midnight period");
                sim.minute=1801;Need(sim.caregivers.Count(sim.IsOnDuty)>=1,"Tuesday morning uses the new day's published roster");
                sim.StartScenario(0);sim.paused=true;
                Need(sim.UncoveredShiftCount()>0,"Weekly roster exposes intervals without two-person assistance coverage");

                var activity=sim.weekActivities.First(x=>x.id=="W0-D0-S0");activity.start=525;activity.duration=50;
                var participant=sim.residents.First(x=>x.mobilitySupport==CareSupport.Independent);
                Need(sim.TryApplyChoice(participant,"V2_BOOK_"+activity.id)&&activity.booked.Contains(participant.id)&&activity.attended.Count==0,
                    "Activity booking reserves a seat but does not claim attendance");
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                for(int i=0;i<115;i++)sim.Advance(1);
                Need(activity.attended.Contains(participant.id)&&activity.completed.Contains(participant.id),
                    "Independent resident travels to the scheduled event and completes real participation");
                Need(sim.socialGroups.Any(x=>x.members.Contains(participant.id)),"Shared interest group membership follows completed activity");

                sim.StartScenario(0);sim.paused=true;
                activity=sim.weekActivities.First(x=>x.id=="W0-D0-S0");activity.start=525;activity.duration=135;
                var assisted=sim.residents.Where(x=>x.mobilitySupport==CareSupport.Prompt)
                    .OrderBy(x=>sim.roomPlacements.First(p=>p.residentId==x.id).facilities.First(d=>d.roomId==activity.roomId).distance).First();
                assisted.mobilitySupport=CareSupport.AssistOne;
                Need(sim.TryApplyChoice(assisted,"V2_BOOK_"+activity.id),"One-person-assisted resident can book an activity");
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                float maxEscortGap=0;bool sawCompanionTravel=false;
                for(int i=0;i<300;i++)
                {
                    sim.Advance(1);
                    foreach(var escort in sim.escorts.Where(x=>x.residentId==assisted.id&&
                        (x.state=="同行中"||x.state=="返房同行中")))
                    {
                        sawCompanionTravel=true;
                        foreach(var staffId in escort.staffIds)
                            maxEscortGap=Mathf.Max(maxEscortGap,Vector2.Distance(assisted.position,sim.agents.First(x=>x.id==staffId).position));
                    }
                    if(activity.completed.Contains(assisted.id)&&
                        map.rooms.First(x=>x.id==assisted.roomId).bounds.Contains(assisted.position)&&
                        !sim.escorts.Any(x=>x.residentId==assisted.id))break;
                }
                Need(activity.attended.Contains(assisted.id)&&activity.completed.Contains(assisted.id),
                    "Assisted resident is actually escorted to and completes the scheduled event");
                Need(sawCompanionTravel&&maxEscortGap<3.5f,"Activity escort travels near the assisted resident; max gap "+maxEscortGap.ToString("F1"));
                Need(map.rooms.First(x=>x.id==assisted.roomId).bounds.Contains(assisted.position)&&
                    !sim.escorts.Any(x=>x.residentId==assisted.id),
                    "Assisted resident is escorted back to their own room before helpers are released; position="+assisted.position+
                    " escort="+(sim.escorts.FirstOrDefault(x=>x.residentId==assisted.id)?.state??"none"));

                sim.StartScenario(0);sim.paused=true;
                assisted=sim.residents.First(x=>x.mobilitySupport==CareSupport.Prompt);
                assisted.mobilitySupport=CareSupport.AssistOne;
                assisted.position=map.rooms.First(x=>x.kind=="Cinema").servicePoint;
                assisted.body.position=assisted.position;
                Need(sim.Options(assisted).Any(x=>x.id=="RETURN_HOME")&&sim.TryApplyChoice(assisted,"RETURN_HOME"),
                    "An assisted resident outside their room requests an escort instead of walking home alone");
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                for(int i=0;i<120&&!map.rooms.First(x=>x.id==assisted.roomId).bounds.Contains(assisted.position);i++)sim.Advance(1);
                Need(map.rooms.First(x=>x.id==assisted.roomId).bounds.Contains(assisted.position),
                    "An interrupted or stranded assisted resident reaches their own room with a new escort");

                sim.StartScenario(0);sim.paused=true;sim.minute=1320;
                assisted=sim.residents.First(x=>x.mobilitySupport==CareSupport.Prompt);
                assisted.mobilitySupport=CareSupport.AssistOne;
                assisted.position=map.rooms.First(x=>x.kind=="Cinema").servicePoint;
                assisted.body.position=assisted.position;
                Need(sim.TryApplyChoice(assisted,"RETURN_HOME"),"Night-shift staff can accept a return-home escort");
                var crossingEscort=sim.escorts.First(x=>x.residentId==assisted.id);
                var changingStaff=sim.caregivers.First(x=>x.id==crossingEscort.staffIds[0]);
                changingStaff.pendingShift=0;changingStaff.pendingShiftAt=1321;
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                sim.Advance(1);
                Need(sim.escorts.Contains(crossingEscort)&&changingStaff.v2EscortSessionId==crossingEscort.sessionId&&changingStaff.pendingShift==0,
                    "Day-night handover and a queued shift edit preserve an active escort");
                for(int i=0;i<150&&sim.escorts.Contains(crossingEscort);i++)sim.Advance(1);
                Need(map.rooms.First(x=>x.id==assisted.roomId).bounds.Contains(assisted.position)&&
                    !sim.escorts.Contains(crossingEscort),"An escort crossing a shift boundary still brings the resident home");
                sim.Advance(1);
                Need(changingStaff.pendingShift<0,"Queued caregiver shift change applies after escort handoff");

                sim.StartScenario(0);sim.paused=true;
                activity=sim.weekActivities.First(x=>x.id=="W0-D0-S0");activity.start=492;
                sim.Advance(1);activity.booked.Clear();
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                for(int i=0;i<12;i++)sim.Advance(1);
                Need(activity.state=="无人报名"&&string.IsNullOrEmpty(activity.hostId),
                    "An empty session does not occupy a caregiver or count as an attended event");

                sim.StartScenario(0);sim.paused=true;
                activity=sim.weekActivities.First(x=>x.id=="W0-D0-S0");activity.start=525;activity.duration=100;
                Need(sim.TryApplyChoice(sim.residents[0],"V2_BOOK_"+activity.id),"Host-reservation fixture includes a real booking");
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                for(int i=0;i<20;i++)sim.Advance(1);
                var host=sim.agents.First(x=>x.id==activity.hostId);
                Need(host.route.Count>0&&host.arrivalAction=="主持 · "+activity.title,
                    "A host is travelling to prepare the activity before it begins");
                var competingTask=sim.CreateTask(sim.residents[12],"Social");
                Need(competingTask!=null&&host.route.Count>0&&host.arrivalAction=="主持 · "+activity.title,
                    "A new ordinary care request does not silently cancel a reserved activity host");

                sim.StartScenario(0);sim.paused=true;
                activity=sim.weekActivities.First(x=>x.id=="W0-D0-S0");activity.start=525;activity.duration=100;
                participant=sim.residents.Where(x=>x.mobilitySupport==CareSupport.Independent)
                    .OrderBy(x=>sim.roomPlacements.First(p=>p.residentId==x.id).facilities.First(d=>d.roomId==activity.roomId).distance).First();
                Need(sim.TryApplyChoice(participant,"V2_BOOK_"+activity.id),"Resident can book a hosted activity before cancellation check");
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                for(int i=0;i<110&&activity.attended.Count==0;i++)sim.Advance(1);
                Need(activity.state=="进行中"&&activity.attended.Contains(participant.id),
                    "Resident reaches an activity whose host actually arrived");
                host=sim.agents.First(x=>x.id==activity.hostId);host.recruited=false;
                sim.Advance(1);
                Need(activity.state=="已取消"&&activity.completed.Count==0&&activity.missed.Any(x=>x.StartsWith(participant.id+":")),
                    "An activity is cancelled when its host leaves, without awarding attendance as completion");
                for(int i=0;i<110;i++)sim.Advance(1);
                Need(activity.completed.Count==0,"Cancellation cannot later grant a delayed participation reward");

                sim.StartScenario(0);sim.paused=true;
                var resident=sim.residents.First(x=>sim.phones.Any(p=>p.residentId==x.id&&p.owned));
                var family=sim.families.First(x=>x.linkedResident==sim.residents.IndexOf(resident));
                var phone=sim.phones.First(x=>x.residentId==resident.id);phone.nextUse=sim.minute;phone.battery=100;
                float loneliness=resident.loneliness;
                Need(sim.TryApplyChoice(resident,"V2_PHONE")&&Mathf.Approximately(loneliness,resident.loneliness),
                    "Phone call connection does not award companionship before twelve minutes of talk");
                for(int i=0;i<13;i++)sim.Advance(1);
                Need(sim.contacts.Any(x=>x.residentId==resident.id&&x.state=="已完成")&&resident.loneliness<loneliness&&family.v2LastContact>=sim.minute-2,
                    "Completed phone call updates resident contact and family knowledge");

                sim.StartScenario(0);sim.paused=true;
                resident=sim.residents.First(x=>sim.phones.Any(p=>p.residentId==x.id&&p.owned));
                phone=sim.phones.First(x=>x.residentId==resident.id);phone.nextUse=sim.minute;
                var send=sim.Options(resident).FirstOrDefault(x=>x.id.StartsWith("V2_MESSAGE_",StringComparison.Ordinal));
                Need(send!=null&&sim.TryApplyChoice(resident,send.id),"Owned phone can initiate a message to a known friend");
                for(int i=0;i<4;i++)sim.Advance(1);
                var message=sim.messages.Last();
                Need(message.state=="已送达"||message.state=="正在回复"||message.state=="已回复",
                    "Message delivery is distinct from sending");
                if(message.state=="已送达")
                {
                    var recipient=sim.residents.First(x=>x.id==message.toId);
                    Need(sim.TryApplyChoice(recipient,"V2_REPLY_"+message.id),"Recipient can choose to reply after delivery");
                }
                for(int i=0;i<5;i++)sim.Advance(1);
                Need(message.state=="已回复","A reply completes after time is spent writing it");

                sim.StartScenario(0);sim.paused=true;
                family=sim.families[0];family.visitObserved=true;family.observedRating=40;family.v2LastContact=sim.minute;
                var complaint=sim.FileComplaint(family);
                Need(complaint!=null&&complaint.state=="待受理"&&sim.reputation==80,
                    "A private complaint records observed evidence without instantly changing public reputation");
                Need(sim.TryApplyChoice(sim.manager,"V2_INVESTIGATE_"+complaint.id),"Manager explicitly accepts a complaint investigation");
                for(int i=0;i<27;i++)sim.Advance(1);
                Need(complaint.state=="待整改"||complaint.state=="整改中","Investigation consumes time before remediation");
                if(complaint.state=="待整改")Need(sim.TryApplyChoice(sim.manager,"V2_REMEDIATE_"+complaint.id),"Manager schedules an actual remediation period");
                for(int i=0;i<50;i++)sim.Advance(1);
                Need(complaint.state=="待回访","A remediation with no unresolved linked task awaits family follow-up");
                family.visitObserved=true;family.v2LastContact=sim.minute;family.observedRating=45;
                Need(sim.TryApplyChoice(family,"V2_REVIEW_"+complaint.id)&&complaint.state=="仍不满意",
                    "Family may remain dissatisfied after a follow-up contact");
                Need(sim.TryApplyChoice(family,"V2_PUBLIC_"+complaint.id)&&sim.reputation==72,
                    "One public review lowers reputation exactly once");
                Need(!sim.TryApplyChoice(family,"V2_PUBLIC_"+complaint.id),"Repeated posting of the same complaint cannot multiply the penalty");
                Need(sim.TryApplyChoice(sim.manager,"V2_REOPEN_"+complaint.id)&&complaint.state=="待整改",
                    "An unresolved complaint can re-enter remediation");

                sim.StartScenario(0);sim.paused=true;
                family=sim.families[0];resident=sim.residents[0];family.nextVisit=sim.minute;
                resident.nextDecision=100000;
                Need(sim.TryApplyChoice(family,"VISIT"),"Family can begin a real visit on an available date");
                for(int i=0;i<90;i++)sim.Advance(1);
                Need(family.v2VisitTogether>=10&&sim.visitsCompleted>=1,"Family visit counts actual co-presence before companionship effects");

                sim.minute=10079;sim.Advance(2);
                Need(sim.weekActivities.Count(x=>x.week==1)==21,"A new weekly activity plan is created across the week boundary");
                sim.StartScenario(2);sim.paused=true;
                for(int i=0;i<455;i++)sim.Advance(1);
                Need(sim.tasks.Any(x=>x.kind=="AssessSupport"&&x.state==CareTaskState.Completed),
                    "A nurse completes a scheduled support assessment within the day scenario");
                for(int i=0;i<575;i++)sim.Advance(1);
                Need(sim.weekActivities.Sum(x=>x.completed.Count)>0,
                    "Autonomous day-and-night operation produces completed activity participation");
                sim.StartPilotScenario();sim.paused=true;
                Need(sim.residents.Count==6&&sim.phones.Count==6&&sim.roomPlacements.Count==6&&
                    sim.weekShifts.All(x=>sim.agents.Any(a=>a.id==x.staffId)),
                    "Six-resident pilot removes V2 state for actors outside the smaller scenario");
                for(int i=0;i<240;i++)sim.Advance(1);
                Need(sim.visitsCompleted>0,"Six-resident pilot still completes a family visit with V2 enabled");
                Need(sim.ai.Requests==0,"All V2 checks run offline without model requests");
                File.WriteAllLines(ReportPath,report);
                SessionState.SetBool("CareHome.V2QA",false);EditorApplication.Exit(0);
            }
            catch(Exception e)
            {
                report.Add("FAIL: "+e.Message);File.WriteAllLines(ReportPath,report);Debug.LogException(e);
                SessionState.SetBool("CareHome.V2QA",false);EditorApplication.Exit(1);
            }
        }
    }
}
