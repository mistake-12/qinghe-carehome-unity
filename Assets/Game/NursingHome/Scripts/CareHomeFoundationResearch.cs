using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public bool ImportSurveyDataset(string path,out string result)
        {
            try
            {
                var data=JsonUtility.FromJson<CareSurveyDataset>(File.ReadAllText(path));
                if(!FoundationEnabled||data==null||data.schemaVersion!=1||string.IsNullOrWhiteSpace(data.source)||string.IsNullOrWhiteSpace(data.population)||data.unit!="simulated_minute"&&data.unit!="observed_minute"||data.events==null||data.events.Count>10000)throw new InvalidDataException("资料版本、出处、观察人群、时间单位或条数无效");
                if(data.events.Any(e=>e==null||string.IsNullOrWhiteSpace(e.id)||string.IsNullOrWhiteSpace(e.anonymousId)||string.IsNullOrWhiteSpace(e.kind)||string.IsNullOrWhiteSpace(e.source)||!new[]{"train","holdout"}.Contains(e.split)||!Finite(e.started)||!Finite(e.ended)||e.started<0||!e.censored&&e.ended<e.started||!string.IsNullOrEmpty(e.modelId)&&Person(e.modelId)==null)||data.events.Select(e=>e.id).Distinct().Count()!=data.events.Count)throw new InvalidDataException("事件身份、来源、时间或训练/留出标记无效");
                var mappings=data.events.Where(e=>!string.IsNullOrEmpty(e.modelId)).GroupBy(e=>e.anonymousId);if(mappings.Any(g=>g.Select(e=>e.modelId).Distinct().Count()>1))throw new InvalidDataException("匿名身份映射冲突");
                if(foundation.datasets.Any(d=>d.source==data.source))throw new InvalidDataException("此来源已导入，避免重复计入");
                foundation.datasets.Add(data);result="已导入"+data.events.Count+"条；"+(data.synthetic?"合成资料，只用于流程检查":"观察资料，尚未校准模型")+"；保留训练/留出、缺失与截止，不自动套用参数";Intervention("调查资料导入",data.source);return true;
            }
            catch(Exception e){result="未导入："+e.Message;return false;}
        }
        public string SurveySummary()
        {
            var text=new StringBuilder("资料用于流程对齐和描述；没有独立观察资料时不能声称现实校准。\n");
            foreach(var dataset in foundation.datasets)
            {
                text.AppendLine(dataset.source+" · "+dataset.population+" · "+(dataset.synthetic?"合成":"观察")+" · "+dataset.unit);
                foreach(var group in dataset.events.GroupBy(e=>e.kind+" / "+e.group+" / "+e.split))
                {var completed=group.Where(e=>!e.censored&&e.ended>=e.started).Select(e=>e.ended-e.started).OrderBy(x=>x).ToArray();float median=completed.Length==0?0:(completed[(completed.Length-1)/2]+completed[completed.Length/2])/2;text.AppendLine(group.Key+"：n="+group.Count()+"；截止="+group.Count(e=>e.censored)+"；有完整时长="+completed.Length+(completed.Length==0?"": "；中位数="+median.ToString("F1")+"；范围="+completed.First().ToString("F1")+"–"+completed.Last().ToString("F1")));}
            }
            return text.ToString();
        }
        bool ValidFoundation(CareSaveGame save)
        {
            var f=save.snapshot.foundation;if(f==null||f.schemaVersion!=1||f.experiences==null||f.circles==null||f.invitations==null||f.places==null||f.participation==null||f.adjustment==null||f.datasets==null||!Finite(f.relationshipRate)||f.relationshipRate<0||f.relationshipRate>2)return false;
            var known=new HashSet<string>(save.snapshot.agents.Concat(save.departed).Select(a=>a.id));
            if(f.experiences.Any(e=>e==null||!known.Contains(e.observerId)||!known.Contains(e.otherId)||string.IsNullOrEmpty(e.sourceId)||string.IsNullOrEmpty(e.key)||!Finite(e.at))||f.experiences.Select(e=>e.key).Distinct().Count()!=f.experiences.Count)return false;
            if(f.circles.Any(c=>c==null||!SequenceId(c.id,"SC",f.circleSequence)||c.members==null||c.members.Distinct().Count()!=c.members.Count||c.members.Any(id=>!known.Contains(id))||c.members.Count>5)||f.circles.Select(c=>c.id).Distinct().Count()!=f.circles.Count)return false;
            if(f.invitations.Any(i=>i==null||!SequenceId(i.id,"SI",f.invitationSequence)||!known.Contains(i.fromId)||!known.Contains(i.toId)||i.fromId==i.toId||!Finite(i.at)||!f.circles.Any(c=>c.id==i.circleId))||f.invitations.Select(i=>i.id).Distinct().Count()!=f.invitations.Count)return false;
            if(f.places.Any(p=>p==null||!known.Contains(p.residentId)||!map.rooms.Any(room=>room.id==p.roomId)||string.IsNullOrEmpty(p.sourceId)||!Finite(p.at))||f.places.GroupBy(p=>p.residentId+"|"+p.roomId).Any(g=>g.Count()>1))return false;
            if(f.participation.Any(p=>p==null||!known.Contains(p.residentId)||!save.snapshot.weekActivities.Any(s=>s.id==p.sessionId)||!Finite(p.activeMinutes)||p.activeMinutes<0||!Finite(p.joined)||!new[]{"参与","旁观"}.Contains(p.mode)))return false;
            if(f.participation.GroupBy(p=>p.residentId+"|"+p.sessionId).Any(g=>g.Count()>1)||f.adjustment.Any(a=>a==null||!known.Contains(a.residentId)||new[]{a.orientation,a.connection,a.agency}.Any(v=>!Finite(v)||v<0||v>100))||f.adjustment.GroupBy(a=>a.residentId).Any(g=>g.Count()>1))return false;
            if(f.datasets.Any(d=>d==null||d.schemaVersion!=1||string.IsNullOrEmpty(d.source)||string.IsNullOrEmpty(d.population)||d.unit!="simulated_minute"&&d.unit!="observed_minute"||d.events==null||d.events.Count>10000||d.events.Any(e=>e==null||string.IsNullOrEmpty(e.id)||string.IsNullOrEmpty(e.anonymousId)||string.IsNullOrEmpty(e.source)||!new[]{"train","holdout"}.Contains(e.split)||!Finite(e.started)||!Finite(e.ended)||e.started<0||!e.censored&&e.ended<e.started||!string.IsNullOrEmpty(e.modelId)&&!known.Contains(e.modelId))||d.events.Select(e=>e.id).Distinct().Count()!=d.events.Count)||f.datasets.GroupBy(d=>d.source).Any(g=>g.Count()>1))return false;
            if(save.controls.foundationEnabled&&save.snapshot.agents.Concat(save.departed).Any(a=>a.relations==null||a.relations.Any(r=>r==null||!known.Contains(r.otherId)||!Finite(r.value)||r.value<0||r.value>100)||a.relations.GroupBy(r=>r.kind+"|"+r.otherId).Any(g=>g.Count()>1)))return false;
            return true;
        }
        void ExportFoundation()
        {WriteProvenanceJson(Path.Combine(outputDirectory,"foundation.json"),JsonUtility.ToJson(foundation,true));WriteProvenanceJson(Path.Combine(outputDirectory,"survey-summary.json"),JsonUtility.ToJson(new CareSurveySummary{summary=SurveySummary()},true));}
    }
    [Serializable] public sealed class CareSurveySummary{public string summary;}
}
