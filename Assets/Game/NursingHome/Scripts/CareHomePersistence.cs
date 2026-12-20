using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        void OpenRun()
        {
            BeginRunProvenance();
            outputDirectory=Path.Combine(string.IsNullOrEmpty(outputRootOverride)?Application.persistentDataPath:outputRootOverride,"CareHomeRuns",runId);
            if(!writeFiles){storageStatus="验证模式：未写入运行档案";return;}
            try{Directory.CreateDirectory(outputDirectory);storageStatus="运行记录自动保存中";}
            catch(Exception e){storageStatus="保存失败："+e.GetType().Name;}
        }
        void Record(CareDecisionRecord record)
        {
            records.Add(record);if(records.Count>1500)records.RemoveAt(0);
            if(!writeFiles)return;
            try{File.AppendAllText(Path.Combine(outputDirectory,"decisions.jsonl"),JsonUtility.ToJson(record)+"\n",Encoding.UTF8);}
            catch(Exception e){storageStatus="记录保存失败："+e.GetType().Name;}
        }
        public CareMetrics Metrics()
        {
            var done=tasks.Where(x=>x.state==CareTaskState.Completed).ToArray();
            return new CareMetrics{runId=runId,scenario=ScenarioLabel,seed=seed,time=Clock,
                observationWindowComplete=minute>=(pilotMode?960:1920),completed=done.Length,
                waiting=tasks.Count(x=>x.state==CareTaskState.Waiting),overdue=tasks.Count(x=>x.state!=CareTaskState.Completed&&x.state!=CareTaskState.Cancelled&&minute-x.created>90),
                meanWait=done.Length==0?0:done.Average(x=>x.arrived-x.created),meanSatisfaction=residents.Count==0?0:residents.Average(x=>x.satisfaction),
                busyRatio=availableMinutes>0?busyMinutes/availableMinutes:0,llmDecisions=llmDecisions,localDecisions=localDecisions,planDecisions=planDecisions,requests=ScenarioRequests,tokens=ScenarioTokens,
                wishesCompleted=wishesCompleted,meetingsCompleted=meetingsCompleted,lifeEventsResolved=lifeEvents.Count(x=>x.state=="已回应"),
                roundsCompleted=roundsCompleted,visitsCompleted=visitsCompleted,signalsObserved=signals.Count,signalsVerified=signalsVerified,
                awaitingFeedback=tasks.Count(x=>x.state==CareTaskState.AwaitingFeedback),
                unresolvedServices=tasks.Count(x=>x.state==CareTaskState.Completed&&(x.outcome.Contains("未得到")||x.outcome.Contains("仍未满足"))),
                interventions=interventions,handoverReviews=handoverReviews,roundScale=roundScale,loungeCapacity=loungeCapacity,bathCapacity=bathCapacity,
                suspectedFalseSignals=signals.Count(x=>x.state=="verified"&&x.outcome.StartsWith("到场未见")),
                meanHunger=residents.Count==0?0:residents.Average(x=>x.hunger),
                meanHygiene=residents.Count==0?0:residents.Average(x=>x.hygiene),meanLoneliness=residents.Count==0?0:residents.Average(x=>x.loneliness),
                reputation=reputation,activitiesCompleted=weekActivities.Sum(x=>x.completed.Count),
                complaintsOpen=complaints.Count(x=>x.state!="已结案"),complaintsClosed=complaints.Count(x=>x.state=="已结案"),
                publicReviews=complaints.Count(x=>x.publicReview),phoneCalls=contacts.Count(x=>x.state=="已完成"),groupMembers=socialGroups.Sum(x=>x.members.Count),
                needsOpen=needEpisodes.Count(x=>x.relieved<0&&x.censoredAt<0),needsRelieved=needEpisodes.Count(x=>x.relieved>=0),
                needsUnreported=needEpisodes.Count(x=>x.relieved<0&&x.censoredAt<0&&x.firstReported<0),
                needsAwaitingRecheck=needEpisodes.Count(x=>x.awaitingResolution&&x.censoredAt<0),
                unmetNeedMinutes=needEpisodes.Sum(x=>Mathf.Max(0,NeedStop(x)-x.emerged))};
        }
        public void SaveSnapshot(string note)
        {
            if(researchSuspendedMain)return;
            if(!writeFiles||string.IsNullOrEmpty(outputDirectory))return;
            try
            {
                Directory.CreateDirectory(outputDirectory);
                EnsureProvenanceOutputOwner();
                CaptureStableReferences();
                var snapshot=new CareSnapshot{runId=runId,scenario=ScenarioLabel,seed=seed,minute=minute,note=note,agents=agents,tasks=tasks,meetings=meetings,lifeEvents=lifeEvents,
                    devices=careDevices,signals=signals,lifeEventsEnabled=lifeEventsEnabled,roundScale=roundScale,interventions=interventions,
                    loungeCapacity=loungeCapacity,bathCapacity=bathCapacity,reputation=reputation,roomPlacements=roomPlacements,
                    weekShifts=weekShifts,weekActivities=weekActivities,socialGroups=socialGroups,phones=phones,messages=messages,contacts=contacts,complaints=complaints,
                    housingOperations=housingOperations,autoAssignNewHousingApplications=autoAssignNewHousingApplications,
                    housingPolicyVersion=housingPolicyVersion,
                    nextHousingApplicationAt=nextHousingApplicationAt,housingRules=housingRules,housingApplications=housingApplications,
                    occupancyRecords=occupancyRecords,workIntervals=workIntervals,needEpisodes=needEpisodes,conversations=conversations,commitments=commitments,handovers=handovers,briefTalks=briefTalks,foundation=foundation};
                // Write a complete new snapshot before replacing the last recoverable state.
                // A crash or full disk during serialization must not truncate snapshot.json.
                string current=Path.Combine(outputDirectory,"snapshot.json"),temporary=current+".tmp";
                File.WriteAllText(temporary,JsonUtility.ToJson(snapshot,true),Encoding.UTF8);
                if(File.Exists(current))File.Replace(temporary,current,Path.Combine(outputDirectory,"snapshot.previous.json"));
                else File.Move(temporary,current);
                string needs=Path.Combine(outputDirectory,"needs.jsonl"),needsTemporary=needs+".tmp";
                File.WriteAllText(needsTemporary,string.Join("\n",needEpisodes.Select(JsonUtility.ToJson).ToArray())+
                    (needEpisodes.Count>0?"\n":""),Encoding.UTF8);
                if(File.Exists(needs))File.Replace(needsTemporary,needs,null);
                else File.Move(needsTemporary,needs);
                var metric=Metrics();
                File.AppendAllText(Path.Combine(outputDirectory,"metrics.jsonl"),JsonUtility.ToJson(metric)+"\n",Encoding.UTF8);
                string csv=Path.Combine(outputDirectory,"metrics.csv");
                const string header="time,scenario,observation_window_complete,completed,waiting,overdue,mean_wait_minutes,satisfaction,busy_ratio,llm_decisions,local_decisions,requests,tokens,plan_decisions,wishes_completed,meetings_completed,life_events_resolved,rounds_completed,visits_completed,signals_observed,signals_verified,awaiting_feedback,unresolved_services,interventions,handover_reviews,suspected_false_signals,round_scale,lounge_capacity,bath_capacity,mean_hunger,mean_hygiene,mean_loneliness,reputation,activities_completed,complaints_open,complaints_closed,public_reviews,phone_calls,group_members,needs_open,needs_relieved,needs_unreported,needs_awaiting_recheck,unmet_need_minutes\n";
                if(File.Exists(csv)&&File.ReadLines(csv).FirstOrDefault()!=header.TrimEnd('\n'))
                {
                    int version=2;
                    do{csv=Path.Combine(outputDirectory,"metrics-v"+(version++)+".csv");}
                    while(File.Exists(csv)&&File.ReadLines(csv).FirstOrDefault()!=header.TrimEnd('\n'));
                }
                if(!File.Exists(csv))File.WriteAllText(csv,header,new UTF8Encoding(true));
                var ci=System.Globalization.CultureInfo.InvariantCulture;
                File.AppendAllText(csv,string.Join(",",new[]{Clock,ScenarioLabel,metric.observationWindowComplete?"true":"false",metric.completed.ToString(),metric.waiting.ToString(),metric.overdue.ToString(),metric.meanWait.ToString("F2",ci),metric.meanSatisfaction.ToString("F2",ci),metric.busyRatio.ToString("F3",ci),llmDecisions.ToString(),localDecisions.ToString(),metric.requests.ToString(),metric.tokens.ToString(),planDecisions.ToString(),wishesCompleted.ToString(),meetingsCompleted.ToString(),metric.lifeEventsResolved.ToString(),metric.roundsCompleted.ToString(),metric.visitsCompleted.ToString(),metric.signalsObserved.ToString(),metric.signalsVerified.ToString(),metric.awaitingFeedback.ToString(),metric.unresolvedServices.ToString(),metric.interventions.ToString(),metric.handoverReviews.ToString(),metric.suspectedFalseSignals.ToString(),metric.roundScale.ToString("F2",ci),metric.loungeCapacity.ToString(),metric.bathCapacity.ToString(),metric.meanHunger.ToString("F2",ci),metric.meanHygiene.ToString("F2",ci),metric.meanLoneliness.ToString("F2",ci),metric.reputation.ToString("F2",ci),metric.activitiesCompleted.ToString(),metric.complaintsOpen.ToString(),metric.complaintsClosed.ToString(),metric.publicReviews.ToString(),metric.phoneCalls.ToString(),metric.groupMembers.ToString(),metric.needsOpen.ToString(),metric.needsRelieved.ToString(),metric.needsUnreported.ToString(),metric.needsAwaitingRecheck.ToString(),metric.unmetNeedMinutes.ToString("F2",ci)})+"\n",Encoding.UTF8);
                storageStatus="已保存 · "+Clock;
                WriteSpatialReports();
                WritePlayableSave(snapshot);
                ExportConversations();
                ExportFoundation();
                ExportCommitments();
                WriteRunProvenance(note);
            }
            catch(Exception e){storageStatus="保存失败："+e.GetType().Name;}
        }
    }
}
