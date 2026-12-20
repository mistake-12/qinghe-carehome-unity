using System;
using System.Collections.Generic;
using System.Linq;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        void WakeBriefTalk(CareTask task)
        {if(CommitmentModelEnabled){var actor=Executor(task);if(actor!=null)actor.nextDecision=Math.Min(actor.nextDecision,minute+1);}}
        bool ConcurrentTalkDecision(CareAgent a)
        {
            if(!CommitmentModelEnabled)return false;
            var task=Task(a.taskId);
            if(IsCareStaff(a))return task!=null&&task.state==CareTaskState.Serving&&Executor(task)==a&&ActualContact(ResidentOf(task),a)&&!briefTalks.Any(b=>b.taskId==task.id&&b.attempt==task.attempts);
            return a.role==CareRole.Resident&&briefTalks.Any(b=>b.residentId==a.id&&b.state=="等待回应");
        }
        bool ConcurrentTalkOptions(CareAgent a,List<CareOption> options)
        {
            if(!ConcurrentTalkDecision(a))return false;
            if(IsCareStaff(a))options.Add(new CareOption("BR_SAY_"+a.taskId,"在当前照护中作一句简短说明，照护继续进行",a.communicationSkill>=60?45:15));
            else
            {
                var b=briefTalks.First(x=>x.residentId==a.id&&x.state=="等待回应");var v=b.transcript.views.LastOrDefault();
                options.Add(new CareOption("BR_REPLY_"+b.id,v?.understood==true?"回应刚刚听到的照护说明":"说明没有听清，保留以后进一步解释",70));
            }
            return true;
        }
        bool ApplyConcurrentTalk(CareAgent a,string id)
        {
            var parts=id.Split('_');if(parts.Length!=3)return false;
            if(parts[1]=="SAY"&&int.TryParse(parts[2],out int taskId)&&a.taskId==taskId&&ConcurrentTalkDecision(a))
            {
                var task=Task(taskId);var r=ResidentOf(task);var b=new CareConcurrentTalk{id="B"+(++briefTalkSequence).ToString("D6"),taskId=task.id,attempt=task.attempts,residentId=r.id,staffId=a.id,created=minute,
                    transcript=new CareConversation{initiatorId=r.id,partnerId=a.id,purpose=CareConversationPurpose.CommitmentUpdate,privateDeclaredState=CareNeedViewState.Unknown,channel=CareCommunicationChannel.FaceToFace}};
                b.transcript.id=b.id;briefTalks.Add(b);a.nextDecision=minute+30;return true;
            }
            var talk=briefTalks.FirstOrDefault(b=>b.id==parts[2]&&b.residentId==a.id&&b.state=="等待回应");
            if(talk==null||!ActualContact(a,Person(talk.staffId)))return false;
            var received=talk.transcript.views.LastOrDefault();EmitConversation(talk.transcript,a,CareSpeechIntent.Greeting,received?.understood==true?"我听到了，谢谢您说明。":"刚才没有听清，希望以后再解释。");talk.state=received?.understood==true?"已回应":"需进一步解释";talk.ended=minute;return true;
        }
        void AdvanceConcurrentTalks(float delta)
        {
            if(!CommitmentModelEnabled)return;
            foreach(var b in briefTalks.Where(b=>b.state=="发言中"||b.state=="等待回应").ToArray())
            {
                var task=Task(b.taskId);var staff=Person(b.staffId);var resident=Person(b.residentId);
                if(task==null||task.state!=CareTaskState.Serving||Executor(task)!=staff||!TaskTeamValid(task,true)||!ActualContact(resident,staff))
                {b.state="中断，未确认部分保留";b.ended=minute;continue;}
                if(b.state=="发言中")
                {b.activeMinutes+=delta;if(b.activeMinutes<BriefTalkMinutes)continue;
                    EmitConversation(b.transcript,staff,CareSpeechIntent.Greeting,"我正在进行"+task.title+"，当前是"+task.workflowPhase+"；如有不清楚的地方可以告诉我。 ");b.state="等待回应";b.spokenAt=minute;resident.nextDecision=minute+1;}
                else if(minute-b.spokenAt>=BriefReplyTimeout){b.state="未获回应，理解未知";b.ended=minute;}
            }
        }
    }
}
