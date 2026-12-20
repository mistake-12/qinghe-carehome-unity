using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace CareHome
{
    // The same probe is compiled against frozen v8 and the candidate; normal play never calls it.
    public sealed partial class CareHomeSimulation
    {
        public bool RunBaselineProbe(string output,List<string> report)
        {
            Directory.CreateDirectory(output);writeFiles=false;ai.forceLocal=true;
            var cases=new[]{"day","night","operations","pilot"};
            foreach(var name in cases)
            {
                seed=name=="night"?260931:260930;studyPopulation=18;
                StartScenario(2,false,name=="operations");
                if(name=="pilot")StartPilotScenario();
                paused=true;
                int steps=name=="day"?455:name=="night"?1030:name=="operations"?2880:240;
                for(int i=0;i<steps;i++)Advance(1);
                string canonical=BaselineState();
                File.WriteAllText(Path.Combine(output,name+"-state.txt"),canonical,new UTF8Encoding(false));
                string digest;
                using(var hash=SHA256.Create())digest=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(canonical))).Replace("-","").ToLowerInvariant();
                report.Add(name+" "+digest);
                if(CommunicationModelEnabled)
                {
                    File.WriteAllText(Path.Combine(output,name+"-conversations.json"),JsonUtility.ToJson(new CareConversationArchive{modelVersion=ModelVersion,sequence=conversationSequence,conversations=conversations},true),new UTF8Encoding(false));
                    report.Add("Conversations "+name+": "+conversations.Count+"; paused="+conversations.Count(c=>c.state==CareConversationState.Paused)+"; closed="+conversations.Count(c=>c.state==CareConversationState.Closed));
                }
                if(CommitmentModelEnabled)
                {File.WriteAllText(Path.Combine(output,name+"-commitments.json"),JsonUtility.ToJson(new CareCommitmentArchive{modelVersion=ModelVersion,commitmentSequence=commitmentSequence,handoverSequence=handoverSequence,briefTalkSequence=briefTalkSequence,commitments=commitments,handovers=handovers,briefTalks=briefTalks},true));report.Add("Commitments "+name+": "+commitments.Count+"; handovers="+handovers.Count+"; briefTalks="+briefTalks.Count);}
            }
            report.Add("API requests: "+ai.Requests);
            return ai.Requests==0;
        }
        string BaselineState()
        {
            var text=new StringBuilder();
            Action<string,object[]> row=(kind,values)=>text.AppendLine(kind+"|"+string.Join("|",values.Select(BaselineValue)));
            row("run",new object[]{seed,scenario,minute,housingOperations,pilotMode,policy,residents.Count,interventions});
            foreach(var a in agents.OrderBy(x=>x.id,StringComparer.Ordinal))
            {
                row("agent",new object[]{a.id,a.role,a.roomId,a.bedId,a.position.x,a.position.y,a.careTier,a.mobilitySupport,a.mealSupport,a.hygieneSupport,
                    a.hunger,a.tiredness,a.hygiene,a.loneliness,a.worry,a.discomfort,a.satisfaction,a.fatigue,a.stamina,a.mood,a.travelledDistance,a.movingMinutes,
                    a.taskId,a.activity,a.sleeping,a.sleepMinutes,a.nightAwakenings,a.actionUntil,a.nextDecision,a.wish?.kind,a.wish?.state,
                    a.wish?.created,a.wish?.expires,a.wish?.completed});
                row("friendship",new object[]{a.id,string.Join(",",a.friendship.Select(x=>x.ToString("R",CultureInfo.InvariantCulture)))});
                row("trust",new object[]{a.id,string.Join(",",a.trust.Select(x=>x.ToString("R",CultureInfo.InvariantCulture)))});
            }
            foreach(var t in tasks.OrderBy(x=>x.id))row("task",new object[]{t.id,t.residentId,t.executorId,t.partnerId,t.kind,t.state,t.created,t.claimed,t.arrived,t.completed,t.remaining,t.duration,t.requiredStaff,t.workflowPhase,t.workflowPhaseRemaining,t.feedback,t.feedbackAt,t.attempts});
            foreach(var n in needEpisodes.OrderBy(x=>x.id))row("need",new object[]{n.id,n.residentId,n.kind,n.emerged,n.firstContact,n.firstReported,n.firstService,n.lastService,n.relieved,n.confirmed,n.censoredAt,n.serviceAttempts,n.awaitingResolution});
            foreach(var w in staffMinuteLedger.OrderBy(x=>x.staffId,StringComparer.Ordinal).ThenBy(x=>x.day).ThenBy(x=>x.phase,StringComparer.Ordinal))row("staff",new object[]{w.staffId,w.day,w.phase,w.minutes,w.overtime});
            foreach(var a in weekActivities.OrderBy(x=>x.id,StringComparer.Ordinal))row("activity",new object[]{a.id,a.state,a.actualStart,string.Join(",",a.booked),string.Join(",",a.attended),string.Join(",",a.completed),string.Join(",",a.missed)});
            foreach(var p in phones.OrderBy(x=>x.residentId,StringComparer.Ordinal))row("phone",new object[]{p.residentId,p.owned,p.online,p.battery,p.skill,p.calls,p.messages});
            foreach(var g in socialGroups.OrderBy(x=>x.id,StringComparer.Ordinal))row("group",new object[]{g.id,string.Join(",",g.members)});
            row("counts",new object[]{roundsCompleted,visitsCompleted,signalsVerified,wishesCompleted,meetingsCompleted,lifeEvents.Count,meetings.Count,contacts.Count,messages.Count,complaints.Count,roommateConflicts.Count});
            var metric=Metrics();metric.runId="";row("metrics",new object[]{JsonUtility.ToJson(metric)});
            return text.ToString();
        }
        static string BaselineValue(object value)
        {
            if(value==null)return "";
            if(value is float f)return f.ToString("R",CultureInfo.InvariantCulture);
            if(value is double d)return d.ToString("R",CultureInfo.InvariantCulture);
            return Convert.ToString(value,CultureInfo.InvariantCulture).Replace("\r","\\r").Replace("\n","\\n");
        }
    }
}
