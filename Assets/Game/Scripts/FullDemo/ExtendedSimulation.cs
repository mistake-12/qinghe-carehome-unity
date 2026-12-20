using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BattleCity
{
    public sealed class ParticipantHomeDoor : MonoBehaviour
    {
        public FullDemoManager manager;
        public int ownerId;
    }

    public sealed class MortuaryDoor : MonoBehaviour
    {
        public FullDemoManager manager;
    }

    public sealed partial class FullDemoManager
    {
        float nextPerceptionScan;
        float nextSightingScan;
        readonly Dictionary<int,float> lastSightingAt=new Dictionary<int,float>();
        readonly HashSet<string> observedEventKeys=new HashSet<string>();

        void PrepareParticipantHomes()
        {
            homes.Clear();
            string[] excluded={"01 HOME","02 WORK","03 SUPPLY","04 RESTAURANT","05 ARCADE","06 BLACK","07 CAMPUS","08 INTERNET","boundary","Tree","Car","Truck","Bus","Lamp"};
            var candidates=FindObjectsOfType<BoxCollider2D>().Where(x=>x.gameObject.layer==8&&x.name.EndsWith(" footprint",StringComparison.Ordinal)&&x.size.x>=4.5f&&!excluded.Any(e=>x.name.IndexOf(e,StringComparison.OrdinalIgnoreCase)>=0)).OrderBy(x=>x.transform.position.y).ThenBy(x=>x.transform.position.x).ToList();
            for(int i=0;i<Mathf.Min(23,candidates.Count);i++)
            {
                Vector2 door=(Vector2)candidates[i].transform.position+Vector2.down*.95f;homes.Add(door);
                var go=new GameObject("住宅入口 H"+(i+1)+" • "+candidates[i].name.Replace(" footprint",""));go.transform.position=door;go.layer=10;
                var collider=go.AddComponent<BoxCollider2D>();collider.isTrigger=true;collider.size=new Vector2(1.8f,1.15f);
                var component=go.AddComponent<ParticipantHomeDoor>();component.manager=this;component.ownerId=i;
                var label=new GameObject("门牌");label.transform.SetParent(go.transform,false);label.transform.localPosition=Vector3.down*.75f;var text=label.AddComponent<TextMesh>();text.text="H"+(i+1);text.fontSize=40;text.characterSize=.055f;text.anchor=TextAnchor.MiddleCenter;text.color=new Color(.9f,.78f,.42f);var renderer=text.GetComponent<MeshRenderer>();renderer.sortingLayerName="Foreground";renderer.sortingOrder=40;
            }
            while(homes.Count<23)homes.Add(new Vector2(-48+(homes.Count%8)*13,-32+(homes.Count/8)*25));
            var mortuaryCandidate=candidates.Skip(23).FirstOrDefault();
            Vector2 mortuaryPosition=mortuaryCandidate?(Vector2)mortuaryCandidate.transform.position+Vector2.down*.95f:new Vector2(47,-31);
            var mortuaryObject=new GameObject("停尸房入口");mortuaryObject.transform.position=mortuaryPosition;mortuaryObject.layer=10;
            var mortuaryCollider=mortuaryObject.AddComponent<BoxCollider2D>();mortuaryCollider.isTrigger=true;mortuaryCollider.size=new Vector2(1.9f,1.2f);
            mortuaryDoor=mortuaryObject.AddComponent<MortuaryDoor>();mortuaryDoor.manager=this;
            var mortuaryLabel=new GameObject("停尸房门牌");mortuaryLabel.transform.SetParent(mortuaryObject.transform,false);mortuaryLabel.transform.localPosition=Vector3.down*.75f;var mortuaryText=mortuaryLabel.AddComponent<TextMesh>();mortuaryText.text="停尸房";mortuaryText.fontSize=38;mortuaryText.characterSize=.052f;mortuaryText.anchor=TextAnchor.MiddleCenter;mortuaryText.color=new Color(.65f,.9f,1f);var mortuaryRenderer=mortuaryText.GetComponent<MeshRenderer>();mortuaryRenderer.sortingLayerName="Foreground";mortuaryRenderer.sortingOrder=40;
        }

        List<Vector2Int> GenerateParticipantAppearances()
        {
            var all=new List<Vector2Int>();for(int group=0;group<11;group++)for(int skin=0;skin<3;skin++)if(group!=0||skin!=1)all.Add(new Vector2Int(group,skin));
            for(int i=all.Count-1;i>0;i--){int j=UnityEngine.Random.Range(0,i+1);var temp=all[i];all[i]=all[j];all[j]=temp;}
            var result=new List<Vector2Int>();var fullGroups=Enumerable.Range(1,10).OrderBy(_=>UnityEngine.Random.value).Take(3).ToArray();
            foreach(int group in fullGroups)for(int skin=0;skin<3;skin++)result.Add(new Vector2Int(group,skin));
            foreach(var look in all)if(result.Count<23&&!result.Contains(look))result.Add(look);
            return result;
        }

        void EnsurePlayerInventoryModel()
        {
            if(Player.inventory==null)Player.inventory=new List<string>();
            if(Player.quickSlots==null||Player.quickSlots.Length!=6)Player.quickSlots=new string[6];
            if(Player.ownedItems==null)Player.ownedItems=new List<InventoryStack>();
            if(Player.homeKeys==null)Player.homeKeys=new List<HomeKeyState>();
            if(Player.knowledge==null)Player.knowledge=new List<AgentKnowledgeRecord>();
            if(Player.sightings==null)Player.sightings=new List<AgentKnowledgeRecord>();
        }

        void AssignMayor()
        {
            if(Bosses==null)return;foreach(var state in Bosses){state.isMayor=false;state.mayorSurveillanceUses=3;}
            bool playerMayor=Player!=null&&(Player.mayorMode==DemoMayorMode.EasyMayor||Player.mayorMode==DemoMayorMode.MayorOnly||(Player.mayorMode==DemoMayorMode.Random&&UnityEngine.Random.value<.35f));
            Player.isMayor=playerMayor;Player.mayorSurveillanceUses=3;
            if(Player.mayorMode==DemoMayorMode.EasyMayor)
            {
                if(Player.job!=DemoJob.OfficeWorker){RemovePlayerJobBonus(Player.job);Player.job=DemoJob.OfficeWorker;ApplyPlayerJobBonus();}
                Player.money=Mathf.Max(Player.money,Database.initialMoney+180);
                if(PlayerCombatant){PlayerCombatant.hp=Player.hp;PlayerCombatant.maxHp=Player.maxHp;PlayerCombatant.strength=Player.strength;PlayerCombatant.agility=Player.agility;}
            }
            if(!playerMayor)Bosses[UnityEngine.Random.Range(0,Bosses.Length)].isMayor=true;
        }

        void CreateOpeningGroups()
        {
            if(Bosses==null)return;var free=Bosses.Select(x=>x.id).OrderBy(_=>UnityEngine.Random.value).ToList();int groupCount=UnityEngine.Random.Range(2,4);
            for(int g=0;g<groupCount&&free.Count>=2;g++)
            {
                int size=Mathf.Min(UnityEngine.Random.Range(2,4),free.Count);var members=free.Take(size).ToArray();free.RemoveRange(0,size);
                foreach(int a in members)foreach(int b in members)if(a!=b){var relation=GetRelationship(a,b);relation.knowsName=true;relation.allied=true;relation.affinity=UnityEngine.Random.Range(38,66);relation.trust=UnityEngine.Random.Range(55,81);relation.suspicion=UnityEngine.Random.Range(4,24);if(!Bosses[a].groupMembers.Contains(b))Bosses[a].groupMembers.Add(b);}
            }
        }

        public void BeginNewGame(DemoMayorMode mode)
        {
            tutorialMode=false;Player.mayorMode=mode;AssignMayor();gameStarted=true;EnterHomeInterior(true);SnapshotKnowledge("开局计划");readyLlmDecisions.Clear();foreach(var ai in bossControllers.Where(x=>x&&x.state.alive))ai.RequestReplan(AgentDecisionTrigger.InitialPlan);QueueDecisionBatch(AgentDecisionTrigger.InitialPlan);BeginDecisionPause("正在生成 23 名角色的开局计划……");
        }

        void QueueDecisionBatch(AgentDecisionTrigger trigger)
        {
            foreach(var ai in bossControllers.Where(x=>x&&x.state!=null&&x.state.alive&&x.combatant))RequestLlmDecision(ai.combatant,ai.state,trigger,true);
        }

        void BeginDecisionPause(string text)
        {
            if(Application.isBatchMode)return;transitionLoading=true;transitionLoadingText=text;Time.timeScale=0;StartCoroutine(WaitForDecisionBatch());
        }

        IEnumerator WaitForDecisionBatch()
        {
            float deadline=Time.realtimeSinceStartup+25f;while(!AgentRequestsIdle&&Time.realtimeSinceStartup<deadline)yield return null;bool timedOut=!AgentRequestsIdle;if(timedOut){CancelAgentRequests();foreach(var state in Bosses.Where(x=>x.alive&&!readyLlmDecisions.ContainsKey(x.id)))state.lastProviderStatus="API 等待超时，使用 Local";}transitionLoading=false;transitionLoadingText="";Time.timeScale=1;if(timedOut)Show("部分角色计划等待超时，已切换本地策略继续游戏。",6);
        }

        public void RecordWorldEvent(string eventType,int actorId,int targetId,string location,string detail,bool secret,int caseId=-1,string itemId=null)
        {
            var actor=CombatantById(actorId);var position=actor?(Vector2)actor.transform.position:Vector2.zero;
            var entry=new WorldEventRecord{id=nextWorldEventId++,day=Day,phase=Phase,minute=Phase==DemoPhase.Day?Mathf.RoundToInt(ClockMinutes):Mathf.RoundToInt(Database.dayEndHour*60+Database.nightSeconds-NightRemaining),caseId=caseId,eventType=eventType,actorId=actorId,targetId=targetId,location=location,detail=detail,itemId=itemId,positionX=position.x,positionY=position.y,hasPosition=actor,secret=secret};worldEvents.Add(entry);
            if(worldEvents.Count>640)
            {
                int excess=worldEvents.Count-512;
                for(int i=0;i<worldEvents.Count&&excess>0;)
                {if(worldEvents[i].eventType=="STORY"){i++;continue;}worldEvents.RemoveAt(i);excess--;}
            }
            DistributeObservation(entry);
            if(tutorialMode)TutorialOnWorldEvent(entry);
        }

        void DistributeObservation(WorldEventRecord entry)
        {
            var actor=CombatantById(entry.actorId);if(!actor)return;
            foreach(var observer in combatants.Where(x=>x&&x.gameObject.activeInHierarchy&&x.Alive&&(x.isPlayer||x.entityId>=0)))
            {
                if(observer==actor)continue;Vector2 delta=actor.transform.position-observer.transform.position;float distance=delta.magnitude;bool hears=distance<=3.2f;bool actorInvisible=entry.phase==DemoPhase.Night&&!observer.isPlayer&&actor.isPlayer&&Player.mask=="隐身面具";bool sees=!actorInvisible&&distance<=8.5f&&Vector2.Angle(observer.facing,delta)<=60&&!Physics2D.Linecast(observer.transform.position,actor.transform.position,1<<8).collider;if(!sees&&!hears)continue;
                int perceivedActor=PerceivedEventEntity(observer,entry.actorId,sees,entry.phase);var eventTarget=CombatantById(entry.targetId);bool targetInvisible=entry.phase==DemoPhase.Night&&!observer.isPlayer&&eventTarget&&eventTarget.isPlayer&&Player.mask=="隐身面具";bool seesTarget=eventTarget&&!targetInvisible&&Vector2.Distance(observer.transform.position,eventTarget.transform.position)<=8.5f&&Vector2.Angle(observer.facing,(Vector2)eventTarget.transform.position-(Vector2)observer.transform.position)<=60&&!Physics2D.Linecast(observer.transform.position,eventTarget.transform.position,1<<8).collider;int perceivedTarget=PerceivedEventEntity(observer,entry.targetId,seesTarget,entry.phase);
                bool sawMurder=entry.eventType!="WITNESSED_KILL"||(sees&&seesTarget);
                string detail=sees?ObservedEventDetail(observer,entry,perceivedActor,perceivedTarget):(entry.eventType=="CONVERSATION"?"听见附近有人交谈，但无法确认双方身份":"听见附近有动静，无法确认相关人物");
                string observedGroup=null;
                if(entry.phase==DemoPhase.Night&&entry.actorId>=-1)
                {
                    bool fullyKnown=perceivedActor==entry.actorId;
                    bool anonymous=entry.actorId==-1?Player.mask=="匿名面具":BossState(entry.actorId).mask=="匿名面具";
                    if(!fullyKnown)
                    {
                        perceivedActor=-99;
                        if(sees)
                        {
                            string group=anonymous?"一个面部完全被遮住的人":"一个"+CharacterRoleName(entry.actorId==-1?0:BossState(entry.actorId).characterIndex)+"（肤色未知，姓名未知）";
                            if(entry.eventType=="WITNESSED_KILL"&&!anonymous)observedGroup=entry.actorId==-1?Player.identityCode.Substring(0,1):((char)('A'+BossState(entry.actorId).characterIndex)).ToString();
                            detail=entry.eventType=="WITNESSED_KILL"?"我在"+entry.location+"看见"+group+"实施了致命袭击，但无法确认具体身份。":group+"在"+entry.location+"有行动，但无法确认具体身份。";
                        }
                        else detail=entry.eventType=="WITNESSED_KILL"?"我只在"+entry.location+"听见了打斗声，没有看见相关人物。":"夜色中"+detail;
                    }
                }
                if(!sawMurder){detail="我在"+entry.location+"附近"+(sees?"看见有人活动，":"")+"听见打斗声，但没有看见杀人过程。";observedGroup=null;}
                string observedType=sawMurder?entry.eventType:"HEARD_KILL";
                var record=new AgentKnowledgeRecord{day=entry.day,minute=entry.minute,phase=entry.phase,caseId=entry.caseId,subjectId=perceivedActor,otherId=perceivedTarget,eventType=observedType,location=entry.location,detail=detail,itemId=sees?(observedGroup??entry.itemId):null,positionX=entry.positionX,positionY=entry.positionY,hasPosition=sees&&entry.hasPosition,reliability=sawMurder&&sees?1f:.62f};
                if(observer.isPlayer){EnsurePlayerInventoryModel();Player.knowledge.Add(record);TrimObservedKnowledge(Player.knowledge);}
                else {var state=BossState(observer.entityId);if(state.knowledge==null)state.knowledge=new List<AgentKnowledgeRecord>();state.knowledge.Add(record);TrimObservedKnowledge(state.knowledge);AddAgentMemory(state,observedType,perceivedActor,entry.location,detail);}
            }
            if(entry.phase==DemoPhase.Day)
            {
                var mayor=Bosses.FirstOrDefault(x=>x.alive&&x.isMayor);if(mayor!=null)foreach(var patrol in worldActors.Where(x=>x&&x.law&&x.combatant&&x.combatant.Alive))
                {
                    Vector2 delta=actor.transform.position-patrol.transform.position;if(delta.magnitude>8.5f||Vector2.Angle(patrol.combatant.facing,delta)>60||Physics2D.Linecast(patrol.transform.position,actor.transform.position,1<<8).collider)continue;
                    if(mayor.knowledge==null)mayor.knowledge=new List<AgentKnowledgeRecord>();mayor.knowledge.Add(new AgentKnowledgeRecord{day=entry.day,phase=entry.phase,subjectId=entry.actorId,otherId=entry.targetId,eventType="PATROL_"+entry.eventType,location=entry.location,detail="治安巡逻者记录："+entry.detail,reliability=1});while(mayor.knowledge.Count>120)mayor.knowledge.RemoveAt(0);AddAgentMemory(mayor,"PATROL_"+entry.eventType,entry.actorId,entry.location,"治安巡逻者向我汇报："+entry.detail);
                }
            }
        }

        void TrimObservedKnowledge(List<AgentKnowledgeRecord> knowledge)
        {
            while(knowledge.Count>120)
            {
                int oldest=knowledge.FindIndex(x=>(x==null||x.caseId<0||!murderCases.Any(m=>m.id==x.caseId&&!m.resolved))&&
                    (x==null||x.eventType!="PURCHASE"));
                if(oldest<0)oldest=knowledge.FindIndex(x=>x==null||x.caseId<0||!murderCases.Any(m=>m.id==x.caseId&&!m.resolved));
                knowledge.RemoveAt(oldest>=0?oldest:0);
            }
        }

        string ObservedEventDetail(DemoCombatant observer,WorldEventRecord entry,int perceivedActor,int perceivedTarget)
        {
            if(entry==null)return "观察到一件无法确认细节的事件";
            string actor=ObserverEntityLabel(observer,perceivedActor),target=ObserverEntityLabel(observer,perceivedTarget);
            switch(entry.eventType)
            {
                case "CONVERSATION":return actor+"与"+target+"停下交谈，他们可能已经认识。";
                case "WITNESSED_KILL":return actor+"袭击并杀死了"+target+"。";
                case "CASE_REPORTED":return actor+"公报了"+target+"的死亡案件。";
                default:return entry.detail;
            }
        }

        string ObserverEntityLabel(DemoCombatant observer,int id)
        {
            if(id==-99)return "身份不明的人";
            if(observer&&observer.isPlayer)return PlayerKnownEntityName(id);
            return KnownEntityName(observer?observer.entityId:-99,id);
        }

        string PlayerKnownEntityName(int id)
        {
            if(id==-99)return "不知道是谁";if(id==-1)return "你";var state=BossState(id);if(state==null)return "未知对象";return state.playerKnowsName?state.displayName:CharacterRoleName(state.characterIndex)+"（"+SkinToneName(state.skinIndex)+"，姓名未知）";
        }

        string CharacterRoleName(int characterIndex)
        {
            var look=characterCatalog?characterCatalog.Find(Mathf.Clamp(characterIndex,0,10),0):null;return look!=null&&!string.IsNullOrWhiteSpace(look.displayName)?look.displayName:"未知角色";
        }

        string AppearanceGroupLabel(string group)
        {
            if(string.IsNullOrWhiteSpace(group)||group=="完全未知")return "完全未知";char value=char.ToUpperInvariant(group[0]);return value>='A'&&value<='K'?CharacterRoleName(value-'A')+"（肤色不明）":"完全未知";
        }

        int PerceivedEventEntity(DemoCombatant observer,int actualId,bool sees,DemoPhase phase)
        {
            if(actualId<-1||!observer)return -99;var subject=CombatantById(actualId);if(!subject)return -99;if(subject==observer)return actualId;int observerId=observer.isPlayer?-1:observer.entityId;var relation=GetRelationship(observerId,actualId);
            if(phase==DemoPhase.Night)
            {
                string observerMask=observer.isPlayer?Player.mask:BossState(observer.entityId).mask;string subjectMask=actualId==-1?Player.mask:BossState(actualId).mask;
                return relation!=null&&relation.allied&&observerMask=="合作面具"&&subjectMask=="合作面具"?actualId:-99;
            }
            if(sees)return actualId;
            return relation!=null&&(relation.knowsName||relation.allied)?actualId:-99;
        }

        void SnapshotKnowledge(string reason)
        {
            foreach(var state in Bosses.Where(x=>x.alive))
            {
                if(state.knowledge==null)state.knowledge=new List<AgentKnowledgeRecord>();var recent=state.knowledge.Where(x=>x.day==Day&&x.phase==Phase).TakeLast(12).ToArray();
                var combatant=CombatantById(state.id);string area=combatant?AreaName(combatant.transform.position):string.IsNullOrWhiteSpace(state.lastArea)?"未知":state.lastArea;
                AddAgentMemory(state,"KNOWLEDGE_SNAPSHOT",-99,area,reason+"：本阶段记录 "+recent.Length+" 条亲历情报。");state.lastSnapshotDay=Day;
            }
        }

        void UpdateExtendedSimulation()
        {
            if(!gameStarted||Time.time<nextPerceptionScan)return;nextPerceptionScan=Time.time+.55f;
            DiscoverNearbyCorpses();
            if(!Player.awaitingMurderVerdict&&(Phase==DemoPhase.Day||Phase==DemoPhase.Night)&&Time.time>=nextSightingScan)
            {nextSightingScan=Time.time+2.5f;ScanSightings();}
        }

        void ScanSightings()
        {
            var present=combatants.Where(x=>x&&x.Alive&&x.gameObject.activeInHierarchy&&(x.isPlayer||x.entityId>=0)).ToArray();
            int minute=Phase==DemoPhase.Day?Mathf.RoundToInt(ClockMinutes):Mathf.RoundToInt(Database.dayEndHour*60+Database.nightSeconds-NightRemaining);
            foreach(var observer in present)
            {
                if(observer.isPlayer&&inHomeInterior)continue;
                int observerId=observer.isPlayer?-1:observer.entityId;
                var sightings=observer.isPlayer?Player.sightings:BossState(observerId).sightings;
                if(sightings==null){sightings=new List<AgentKnowledgeRecord>();if(observer.isPlayer)Player.sightings=sightings;else BossState(observerId).sightings=sightings;}
                foreach(var subject in present)
                {
                    if(subject==observer||!CanPerceive(observer,subject))continue;
                    int subjectId=subject.isPlayer?-1:subject.entityId;
                    int pair=(observerId+1)*32+subjectId+1;
                    if(lastSightingAt.TryGetValue(pair,out var last)&&Time.time-last<10f)continue;
                    lastSightingAt[pair]=Time.time;
                    int perceived=PerceivedEventEntity(observer,subjectId,true,Phase);
                    bool masked=subject.isPlayer?Player.mask=="匿名面具":BossState(subjectId).mask=="匿名面具";
                    string group=masked?null:subject.isPlayer?(string.IsNullOrEmpty(Player.identityCode)?null:Player.identityCode.Substring(0,1)):((char)('A'+BossState(subjectId).characterIndex)).ToString();
                    string area=AreaName(subject.transform.position);
                    string label=perceived>=-1?(observer.isPlayer?PlayerKnownEntityName(perceived):KnownEntityName(observerId,perceived)):
                        (group==null?"一名遮住外观的人":AppearanceGroupLabel(group));
                    sightings.Add(new AgentKnowledgeRecord{day=Day,minute=minute,phase=Phase,subjectId=perceived,eventType="SIGHTING",location=area,
                        detail="我看见"+label+"在"+area+"活动。",itemId=group,positionX=subject.transform.position.x,positionY=subject.transform.position.y,hasPosition=true,reliability=1f});
                    if(sightings.Count>100)
                    {
                        int remove=sightings.FindIndex(x=>!murderCases.Any(m=>!m.resolved&&x.day==m.day&&x.phase==m.deathPhase&&Mathf.Abs(x.minute-m.deathMinute)<=5));
                        sightings.RemoveAt(remove>=0?remove:0);
                    }
                }
            }
        }

        void DiscoverNearbyCorpses()
        {
            foreach(var murder in murderCases.Where(x=>!x.discovered))
            {
                var body=CaseBodyObject(murder);if(!body||!body.activeInHierarchy)continue;
                var finder=combatants.Where(x=>x&&x.gameObject.activeInHierarchy&&x.Alive&&(x.isPlayer||x.entityId>=0)&&x.entityId!=murder.victimId&&Vector2.Distance(x.transform.position,body.transform.position)<2.2f).FirstOrDefault();if(!finder)continue;
                murder.discovered=true;murder.discoveredById=finder.isPlayer?-1:finder.entityId;
                string victimName=finder.isPlayer?PlayerKnownEntityName(murder.victimId):KnownEntityName(finder.entityId,murder.victimId);var record=new AgentKnowledgeRecord{day=Day,phase=Phase,subjectId=murder.victimId,eventType="FOUND_BODY",location=AreaName(body.transform.position),detail="发现了"+victimName+"的尸体",reliability=1};
                if(finder.isPlayer){EnsurePlayerInventoryModel();Player.knowledge.Add(record);Show("发现尸体，按 K 公报案件",6);}else{var state=BossState(finder.entityId);state.knowledge.Add(record);ReportCase(murder,state.id);}
            }
        }

        void CreateMurderCase(DemoCombatant victim,DemoCombatant killer)
        {
            if(!victim||(victim.entityId<0&&!victim.isPlayer))return;int killerId=killer?(killer.isPlayer?-1:killer.entityId):-99;string group="未知";bool anonymous=false;
            if(killer)
            {
                if(killer.isPlayer){anonymous=Player.mask=="匿名面具";group=Player.identityCode.Substring(0,1);}
                else if(killer.entityId>=0){var state=BossState(killer.entityId);anonymous=state.mask=="匿名面具";group=((char)('A'+state.characterIndex)).ToString();}
            }
            string crimeArea=victim.transform.position.x>80?(activeHomeOwnerId==-2?"停尸房室内":activeHomeOwnerId>=0?"H"+(activeHomeOwnerId+1)+"住宅室内":"室内现场"):AreaName(victim.transform.position);
            var murder=new MurderCaseState{id=murderCases.Count,victimId=victim.isPlayer?-1:victim.entityId,killerId=killerId,day=Day,deathPhase=Phase,deathMinute=Phase==DemoPhase.Day?Mathf.RoundToInt(ClockMinutes):Mathf.RoundToInt(Database.dayEndHour*60+Database.nightSeconds-NightRemaining),lethalWeapon=victim.LastLethalWeapon,positionX=victim.transform.position.x,positionY=victim.transform.position.y,sceneArea=crimeArea,visibleKillerGroup=anonymous?"完全未知":group,killerAnonymous=anonymous};
            CaptureCaseTraces(murder,victim,killer);CaptureCaseLedger(murder);murderCases.Add(murder);
            if(killer)RecordWorldEvent("WITNESSED_KILL",killerId,victim.isPlayer?-1:victim.entityId,AreaName(victim.transform.position),"发生了一起致命袭击",false,murder.id);
            RecordHomeWitnesses(murder);RecordCrimeSounds(murder);
        }

        void RecordHomeWitnesses(MurderCaseState murder)
        {
            if(murder==null)return;
            Vector2 scene=murder.positionX>80&&activeHomeOwnerId>=0?HomeOf(activeHomeOwnerId):
                murder.positionX>80&&activeHomeOwnerId==-1?homeExteriorPosition:new Vector2(murder.positionX,murder.positionY);
            bool loud=murder.lethalWeapon==DemoWeapon.Pistol.ToString()||murder.lethalWeapon==DemoWeapon.Shotgun.ToString()||murder.lethalWeapon==DemoWeapon.Mine.ToString();
            var residents=Bosses.Where(x=>x.alive&&x.id!=murder.victimId&&x.id!=murder.killerId&&
                ((Phase==DemoPhase.Night&&x.staysHomeTonight)||Vector2.Distance(new Vector2(x.positionX,x.positionY),HomeOf(x.id))<3.5f))
                .Select(x=>new{state=x,distance=Vector2.Distance(HomeOf(x.id),scene)})
                .Where(x=>x.distance<=(loud?32f:23f)).OrderBy(x=>x.distance).Take(3).ToArray();
            foreach(var resident in residents)
            {
                // A resident can hear through the house wall. A nearby one may step to the door
                // and identify clothing, but cannot identify a masked person's real identity.
                var killer=CombatantById(murder.killerId);
                Vector2 doorway=HomeOf(resident.state.id);
                bool sawDeparture=resident.distance<=10f&&!murder.killerAnonymous&&killer&&killer.gameObject.activeInHierarchy&&
                    Vector2.Distance(doorway,killer.transform.position)<=Database.visibleCombatRadius&&
                    !Physics2D.Linecast(doorway,killer.transform.position,1<<8).collider;
                string group=sawDeparture?murder.visibleKillerGroup:null;
                string detail="我在 H"+(resident.state.id+1)+" 家听见"+(loud?"案发方向的枪声或爆炸声":"案发方向的惨叫或打斗声")+
                    (group!=null?"，出门时看见一个"+AppearanceGroupLabel(group)+"在附近，但没看见杀人过程。":"，没有看清附近的人。 ");
                var record=new AgentKnowledgeRecord{day=murder.day,minute=murder.deathMinute,phase=Phase,caseId=murder.id,
                    subjectId=-99,eventType="HOME_CRY",location="H"+(resident.state.id+1)+"住宅",detail=detail,itemId=group,reliability=group!=null?.72f:.57f};
                resident.state.knowledge.Add(record);
                AddAgentMemory(resident.state,"HOME_CRY",-99,record.location,detail);
            }
        }

        void ReportNearestCase()
        {
            var available=murderCases.Where(x=>x.discovered&&!x.reported).OrderBy(x=>Vector2.Distance(PlayerCombatant.transform.position,new Vector2(x.positionX,x.positionY))).FirstOrDefault();
            if(available==null){Show("没有可公报的新案件");return;}ReportCase(available,-1);
        }

        void ReportCase(MurderCaseState murder,int reporterId)
        {
            murder.discovered=true;if(murder.discoveredById==-99)murder.discoveredById=reporterId;
            murder.reported=true;PublishVictimIdentity(murder);BuildCaseStatements(murder);RecordWorldEvent("CASE_REPORTED",reporterId,murder.victimId,"公共频道","公报了死亡案件",false,murder.id);
            var mayor=Bosses.FirstOrDefault(x=>x.alive&&x.isMayor&&x.mayorSurveillanceUses>0);if(mayor!=null&&UnityEngine.Random.value<.55f){mayor.mayorSurveillanceUses--;mayor.knowledge.Add(new AgentKnowledgeRecord{day=Day,phase=Phase,caseId=murder.id,subjectId=murder.killerId,otherId=murder.victimId,eventType="SURVEILLANCE",location="治安监控",detail="监控确认该案凶手是 "+DebugEntityName(murder.killerId),reliability=1});AddAgentMemory(mayor,"SURVEILLANCE",murder.killerId,"治安监控","我动用一次市长监控，确认该案凶手身份。");}
            Show("案件已公报：白天结束时所有存活角色将投票",7);
        }

        void PublishVictimIdentity(MurderCaseState murder)
        {
            if(murder==null||murder.victimIdentityPublic)return;murder.victimIdentityPublic=true;
            if(murder.victimId==-1){murder.publicVictimName=Player.displayName;murder.publicVictimRole=JobName(Player.job);murder.publicVictimSkin=SkinToneName(Player.identitySkinIndex);return;}
            var victim=BossState(murder.victimId);if(victim==null)return;murder.publicVictimName=victim.displayName;murder.publicVictimRole=JobName(victim.job);murder.publicVictimSkin=SkinToneName(victim.skinIndex);victim.playerKnowsName=true;victim.playerKnowsJob=true;victim.playerKnowsDead=true;
            foreach(var observer in Bosses.Where(x=>x.id!=victim.id)){var relation=GetRelationship(observer.id,victim.id);if(relation!=null)relation.knowsName=true;}
            var playerRelation=GetRelationship(-1,victim.id);if(playerRelation!=null)playerRelation.knowsName=true;SyncRelationshipFlags();
        }

        void BuildCaseStatements(MurderCaseState murder)
        {
            EnsureMurderCaseCollections(murder);murder.statements.RemoveAll(x=>x==null||string.IsNullOrWhiteSpace(x.sourceType)||x.sourceType.StartsWith("AUTO",StringComparison.Ordinal));
            foreach(var state in Bosses.Where(x=>x.alive&&x.id!=murder.victimId))
            {
                var knowledge=state.knowledge??new List<AgentKnowledgeRecord>();
                bool suppress=state.id==murder.killerId||(state.groupMembers.Contains(murder.killerId)&&GetRelationship(state.id,murder.killerId)?.allied==true);
                int before=murder.statements.Count;
                if(!suppress)
                {
                    foreach(var seen in knowledge.Where(x=>x.caseId==murder.id&&x.eventType=="WITNESSED_KILL").Take(1))
                        murder.statements.Add(new WitnessStatement{speakerId=state.id,accusedId=seen.reliability>=.9f&&seen.subjectId>=-1?seen.subjectId:-99,
                            directWitness=seen.reliability>=.9f&&seen.subjectId>=-1,reliability=seen.reliability,text=seen.detail,appearanceGroup=seen.reliability>=.9f?seen.itemId:null,sourceType="AUTO_KILL"});
                    foreach(var heard in knowledge.Where(x=>x.caseId==murder.id&&x.eventType=="HOME_CRY").Take(1))
                        murder.statements.Add(new WitnessStatement{speakerId=state.id,accusedId=-99,reliability=heard.reliability,text=heard.detail,appearanceGroup=heard.itemId,sourceType="AUTO_HOME"});
                    foreach(var heard in knowledge.Where(x=>x.caseId==murder.id&&x.eventType=="CRIME_SOUND").Take(1))
                        murder.statements.Add(new WitnessStatement{speakerId=state.id,accusedId=-99,reliability=heard.reliability,text=heard.detail,sourceType="AUTO_SOUND"});
                    if(murder.forensicIdentified&&!string.IsNullOrEmpty(murder.lethalWeapon))
                    {
                        foreach(var purchase in knowledge.Where(x=>x.eventType=="PURCHASE"&&x.subjectId>=-1&&x.day<=murder.day&&
                            (x.day<murder.day||x.minute<=murder.deathMinute)&&
                            (x.itemId==murder.lethalWeapon||(string.IsNullOrEmpty(x.itemId)&&x.detail!=null&&x.detail.Contains(WeaponEvidenceName(murder.lethalWeapon)))))
                            .GroupBy(x=>x.subjectId).Select(x=>x.OrderByDescending(y=>y.day).ThenByDescending(y=>y.minute).First()).Take(3))
                        {
                            bool knowsBuyer=GetRelationship(state.id,purchase.subjectId)?.knowsName??false;
                            string buyerGroup=purchase.subjectId==-1?Player.identityCode.Substring(0,1):((char)('A'+Bosses[purchase.subjectId].characterIndex)).ToString();
                            murder.statements.Add(new WitnessStatement{speakerId=state.id,accusedId=knowsBuyer?purchase.subjectId:-99,observedSubjectId=purchase.subjectId,reliability=.75f,
                                appearanceGroup=knowsBuyer?null:buyerGroup,
                                text="案发前在商店看见"+KnownEntityName(state.id,purchase.subjectId)+"购买"+WeaponEvidenceName(murder.lethalWeapon)+"。",sourceType="AUTO_PURCHASE"});
                        }
                    }
                    {
                        foreach(var sighting in (state.sightings??new List<AgentKnowledgeRecord>())
                            .Where(x=>IsBroadNearSceneSighting(x,murder)&&x.subjectId!=state.id&&x.subjectId!=murder.victimId&&
                                (x.subjectId>=-1||!string.IsNullOrEmpty(x.itemId)))
                            .GroupBy(x=>x.subjectId>=-1?"ID:"+x.subjectId:"LOOK:"+x.itemId)
                            .Select(x=>x.OrderByDescending(y=>IsNearSceneSighting(y,murder)).ThenBy(y=>Mathf.Abs(y.minute-murder.deathMinute)).First()).Take(2))
                        {
                            bool precise=IsNearSceneSighting(sighting,murder);
                            bool identified=sighting.subjectId>=-1&&(GetRelationship(state.id,sighting.subjectId)?.knowsName??false);
                            string who=identified?KnownEntityName(state.id,sighting.subjectId):AppearanceGroupLabel(sighting.itemId);
                            murder.statements.Add(new WitnessStatement{speakerId=state.id,accusedId=identified?sighting.subjectId:-99,
                                appearanceGroup=identified?null:sighting.itemId,reliability=precise?.82f:.55f,
                                text=(precise?"法医估计的案发前后":murder.deathPhase==DemoPhase.Day?"案发当日较宽的时段内":"案发当晚较宽的时段内")+"，我在现场附近看见"+who+"；我没有看见杀人过程。",sourceType=precise?"AUTO_SCENE":"AUTO_ROUTE"});
                        }
                    }
                    var circumstantial=knowledge.LastOrDefault(x=>x.day>=murder.day&&x.subjectId>=-1&&(x.eventType=="ENTER_MORTUARY"||(x.eventType=="ENTER_HOME"&&x.otherId==murder.victimId)));
                    if(circumstantial!=null)murder.statements.Add(new WitnessStatement{speakerId=state.id,accusedId=circumstantial.subjectId,reliability=.55f,
                        text="我看见"+KnownEntityName(state.id,circumstantial.subjectId)+(circumstantial.eventType=="ENTER_MORTUARY"?"进入停尸房":"进入死者住宅")+"；这只能证明行踪。",sourceType="AUTO_LOCATION"});
                    foreach(var alibi in knowledge.Concat(state.sightings??new List<AgentKnowledgeRecord>()).Where(x=>x.subjectId>=-1&&x.subjectId!=state.id&&x.subjectId!=murder.victimId&&
                        (GetRelationship(state.id,x.subjectId)?.knowsName??false)&&IsCredibleAlibi(x,murder))
                        .GroupBy(x=>x.subjectId).Select(x=>x.OrderBy(y=>Mathf.Abs(y.minute-murder.deathMinute)).First()).Take(2))
                        murder.statements.Add(new WitnessStatement{speakerId=state.id,accusedId=alibi.subjectId,exculpatory=true,reliability=.85f,
                            text="案发前后我在"+alibi.location+"看见"+KnownEntityName(state.id,alibi.subjectId)+"；按路程估计很难同时到达现场。",sourceType="AUTO_ALIBI"});
                    if(state.personality==DemoPersonality.Evil&&((state.id*37+murder.id*19+seed)&1023)/1023f<.35f)
                    {
                        var oldSighting=(state.sightings??new List<AgentKnowledgeRecord>()).Where(x=>x.day==murder.day&&x.phase==murder.deathPhase&&
                                x.subjectId>=-1&&x.subjectId!=state.id&&x.subjectId!=murder.victimId&&x.subjectId!=murder.killerId&&
                                Mathf.Abs(x.minute-murder.deathMinute)>20&&Mathf.Abs(x.minute-murder.deathMinute)<120&&
                                (GetRelationship(state.id,x.subjectId)?.knowsName??false)&&
                                (GetRelationship(state.id,x.subjectId)?.suspicion??0)>=40)
                            .OrderByDescending(x=>GetRelationship(state.id,x.subjectId).suspicion).FirstOrDefault();
                        if(oldSighting!=null)murder.statements.Add(new WitnessStatement{speakerId=state.id,accusedId=oldSighting.subjectId,
                            isLie=true,reliability=.32f,text="我记得在案发前后见过"+KnownEntityName(state.id,oldSighting.subjectId)+"；但说不准具体时刻。",sourceType="AUTO_FRAME"});
                    }
                }
                else if(state.id!=murder.killerId&&state.groupMembers.Contains(murder.killerId)&&
                    ((state.id*29+murder.id*13+seed)&1023)/1023f<.5f&&GetRelationship(state.id,murder.killerId)?.knowsName==true)
                    murder.statements.Add(new WitnessStatement{speakerId=state.id,accusedId=murder.killerId,isLie=true,exculpatory=true,
                        reliability=.4f,text="案发时我和"+KnownEntityName(state.id,murder.killerId)+"待在一起；你们可以相信我。",sourceType="AUTO_FALSE_ALIBI"});
                if(murder.statements.Count==before&&!suppress&&state.personality==DemoPersonality.Evil&&((state.id*37+murder.id*19+seed)&1023)/1023f<.22f)
                {
                    var suspect=relationships.Where(x=>x.observerId==state.id&&x.subjectId>=-1&&x.subjectId!=state.id&&x.subjectId!=murder.victimId&&x.knowsName&&x.suspicion>=45).OrderByDescending(x=>x.suspicion).FirstOrDefault();
                    if(suspect!=null)murder.statements.Add(new WitnessStatement{speakerId=state.id,accusedId=suspect.subjectId,isLie=true,reliability=.2f,text="我怀疑"+KnownEntityName(state.id,suspect.subjectId)+"，但没有亲眼看见，也拿不出证据。",sourceType="AUTO_RUMOR"});
                }
                state.publicStatement=murder.statements.Count>before?murder.statements.Skip(before).OrderByDescending(x=>x.directWitness?3:x.sourceType=="AUTO_SCENE"?2:x.sourceType=="AUTO_ALIBI"?1:0).First().text:"没有能核实的线索";
            }
            ApplyStatementSuspicion(murder);
        }

        bool IsCredibleAlibi(AgentKnowledgeRecord sighting,MurderCaseState murder)
        {
            if(sighting==null||murder==null||!murder.forensicIdentified||!sighting.hasPosition||sighting.reliability<.9f||sighting.day!=murder.day||
                sighting.phase!=murder.deathPhase||
                sighting.eventType=="WITNESSED_KILL"||sighting.eventType=="CASE_REPORTED")return false;
            int elapsed=Mathf.Abs(sighting.minute-murder.deathMinute);if(elapsed>5||Mathf.Abs(murder.positionX)>80||Mathf.Abs(sighting.positionX)>80)return false;
            float lungeSpeed=Database.weapons==null?0:Database.weapons.Max(x=>x.lungeDistance/Mathf.Max(.02f,x.lungeDuration));
            float fastest=Mathf.Max(lungeSpeed,Database.playerMoveSpeed*2.5f*1.1f,Database.enemyMoveSpeed*2f*1.15f);
            float travelSeconds=sighting.phase==DemoPhase.Night?elapsed+2f:(elapsed+2f)/Mathf.Max(.1f,Database.gameMinutesPerRealSecond);
            return Vector2.Distance(new Vector2(sighting.positionX,sighting.positionY),new Vector2(murder.positionX,murder.positionY))>6+fastest*travelSeconds;
        }

        bool IsNearSceneSighting(AgentKnowledgeRecord sighting,MurderCaseState murder)
        {
            if(sighting==null||murder==null||!murder.forensicIdentified||sighting.eventType!="SIGHTING"||!sighting.hasPosition||
                sighting.day!=murder.day||sighting.phase!=murder.deathPhase||Mathf.Abs(sighting.minute-murder.deathMinute)>5)return false;
            return Vector2.Distance(new Vector2(sighting.positionX,sighting.positionY),new Vector2(murder.positionX,murder.positionY))<=9f;
        }

        bool IsBroadNearSceneSighting(AgentKnowledgeRecord sighting,MurderCaseState murder)
        {
            if(sighting==null||murder==null||sighting.eventType!="SIGHTING"||!sighting.hasPosition||
                sighting.day!=murder.day||sighting.phase!=murder.deathPhase||
                Mathf.Abs(sighting.minute-murder.deathMinute)>(murder.deathPhase==DemoPhase.Night?20:30))return false;
            return Vector2.Distance(new Vector2(sighting.positionX,sighting.positionY),new Vector2(murder.positionX,murder.positionY))<=12f;
        }

        public int CaseInvestigativeLeadId(BossRuntimeState investigator)
        {
            if(investigator==null)return -99;
            foreach(var murder in murderCases.Where(x=>x.reported&&!x.resolved&&x.forensicIdentified).OrderByDescending(x=>x.day))
            {
                var near=(investigator.sightings??new List<AgentKnowledgeRecord>()).Where(x=>IsNearSceneSighting(x,murder));
                var purchases=(investigator.knowledge??new List<AgentKnowledgeRecord>()).Where(x=>x.eventType=="PURCHASE"&&
                    x.itemId==murder.lethalWeapon&&x.day<=murder.day&&(x.day<murder.day||x.minute<=murder.deathMinute));
                foreach(int id in near.Concat(purchases).Select(x=>x.subjectId).Where(x=>x>=-1&&x!=investigator.id&&x!=murder.victimId).Distinct())
                {
                    var target=CombatantById(id);var relation=GetRelationship(investigator.id,id);
                    if(target&&target.Alive&&relation!=null&&!relation.knowsName)return id;
                }
            }
            return -99;
        }

        public AgentOpenCaseContext BuildAgentOpenCaseContext(BossRuntimeState investigator)
        {
            var murder=murderCases.Where(x=>x.reported&&!x.resolved).OrderByDescending(x=>x.day).ThenByDescending(x=>x.id).FirstOrDefault();
            if(investigator==null||murder==null)return null;
            var sightings=investigator.sightings??new List<AgentKnowledgeRecord>();
            var knowledge=investigator.knowledge??new List<AgentKnowledgeRecord>();
            bool named(int id)=>id>=-1&&(GetRelationship(investigator.id,id)?.knowsName??false);
            var near=murder.forensicIdentified?sightings.Where(x=>IsNearSceneSighting(x,murder)&&x.subjectId!=murder.victimId&&x.subjectId!=investigator.id).ToArray():Array.Empty<AgentKnowledgeRecord>();
            var purchases=murder.forensicIdentified?knowledge.Where(x=>x.eventType=="PURCHASE"&&x.itemId==murder.lethalWeapon&&
                x.day<=murder.day&&(x.day<murder.day||x.minute<=murder.deathMinute)).ToArray():Array.Empty<AgentKnowledgeRecord>();
            var publicNotes=(murder.statements??new List<WitnessStatement>()).Where(x=>x!=null&&x.sourceType!="AUTO_RUMOR"&&
                    (x.accusedId>=-1||(!string.IsNullOrEmpty(x.appearanceGroup)&&x.appearanceGroup!="完全未知")))
                .OrderByDescending(x=>x.sourceType=="AUTO_KILL"&&x.directWitness?4:x.exculpatory?3:x.sourceType=="AUTO_SCENE"?2:x.sourceType=="AUTO_PURCHASE"?1:0)
                .Take(3).Select(x=>"speaker="+x.speakerId+",kind="+(x.sourceType=="AUTO_FALSE_ALIBI"?"ALIBI":x.sourceType=="AUTO_FRAME"?"SIGHTING":x.sourceType)+",subject="+
                    (named(x.accusedId)?x.accusedId.ToString():"unknown")+",appearance="+(x.appearanceGroup??"none")+
                    ",trust="+(GetRelationship(investigator.id,x.speakerId)?.trust??0)).ToArray();
            return new AgentOpenCaseContext{caseId=murder.id,victimId=murder.victimId,sceneArea=murder.sceneArea,forensicIdentified=murder.forensicIdentified,
                lethalWeapon=murder.forensicIdentified?murder.lethalWeapon:null,
                estimatedDeathWindow=murder.forensicIdentified?ForensicTimeWindow(murder):null,
                knownNearSceneIds=near.Select(x=>x.subjectId).Where(named).Distinct().Take(4).ToArray(),
                knownMatchingPurchaseIds=purchases.Select(x=>x.subjectId).Where(x=>x!=murder.victimId&&named(x)).Distinct().Take(4).ToArray(),
                knownAlibiIds=knowledge.Concat(sightings).Where(x=>x.subjectId!=murder.victimId&&named(x.subjectId)&&IsCredibleAlibi(x,murder)).Select(x=>x.subjectId).Distinct().Take(4).ToArray(),
                unidentifiedVisualLeadCount=near.Count(x=>(x.subjectId==-99||!named(x.subjectId))&&!string.IsNullOrEmpty(x.itemId)),publicLeadNotes=publicNotes};
        }

        void EnsureMurderCaseCollections(MurderCaseState murder)
        {
            if(murder==null)return;if(murder.reported)murder.discovered=true;if(string.IsNullOrWhiteSpace(murder.sceneArea))murder.sceneArea=murder.positionX>80?"室内现场":AreaName(new Vector2(murder.positionX,murder.positionY));if(murder.purchaseLedger==null)murder.purchaseLedger=new List<CaseLedgerEntry>();if(murder.statements==null)murder.statements=new List<WitnessStatement>();if(murder.votes==null)murder.votes=new List<VoteRecord>();if(murder.appliedStatementKeys==null)murder.appliedStatementKeys=new List<string>();
        }

        void ApplyStatementSuspicion(MurderCaseState murder)
        {
            EnsureMurderCaseCollections(murder);foreach(var statement in murder.statements.Where(x=>x.accusedId>=-1&&!x.exculpatory))
            {
                string key=statement.speakerId+":"+statement.accusedId+":"+statement.directWitness+":"+(statement.sourceType??"AUTO");if(murder.appliedStatementKeys.Contains(key))continue;murder.appliedStatementKeys.Add(key);
                foreach(var listener in Bosses.Where(x=>x.alive&&x.id!=statement.accusedId&&x.id!=statement.speakerId))
                {
                    var source=GetRelationship(listener.id,statement.speakerId);if(source==null||source.trust<35)continue;var opinion=GetRelationship(listener.id,statement.accusedId);if(opinion==null)continue;bool sawMurder=statement.directWitness&&statement.sourceType=="AUTO_KILL";int weight=sawMurder?18:statement.sourceType=="AUTO_PURCHASE"?3:statement.sourceType=="AUTO_RUMOR"?1:5;float credibility=Mathf.Clamp(statement.reliability,.2f,1f);opinion.suspicion=Mathf.Min(100,opinion.suspicion+Mathf.RoundToInt(weight*credibility*Mathf.Lerp(.45f,1f,source.trust/100f)));opinion.trust=Mathf.Max(0,opinion.trust-(sawMurder?7:1));
                }
            }
        }

        void ResolveReportedCases()
        {
            foreach(var murder in murderCases.Where(x=>x.reported&&!x.resolved&&(x.day<Day||Phase==DemoPhase.Day)).ToArray()){BuildCaseStatements(murder);ResolveCaseVote(murder);}
        }

        void ResolveCaseVote(MurderCaseState murder)
        {
            EnsureMurderCaseCollections(murder);murder.votes.Clear();var living=Bosses.Where(x=>x.alive).Select(x=>x.id).Concat(PlayerCombatant&&PlayerCombatant.Alive?new[]{-1}:Array.Empty<int>()).ToArray();if(murder.playerVoteId!=-99)murder.votes.Add(new VoteRecord{voterId=-1,suspectId=murder.playerVoteId,reason="玩家投票"});
            foreach(int voter in living)
            {
                if(voter==-1)continue;
                int suspect=-99;string reason="证据不足，弃权";float best=float.NegativeInfinity,runnerUp=float.NegativeInfinity;
                foreach(int candidate in living.Where(x=>x!=voter&&x!=murder.victimId))
                {
                    string evidence;float score=CaseEvidenceScore(murder,voter,candidate,out evidence);
                    if(score>best){runnerUp=best;suspect=candidate;best=score;reason=evidence;}
                    else if(score>runnerUp)runnerUp=score;
                }
                if(best<=4.5f){suspect=-99;reason="证据不足，弃权";}
                else if(best-runnerUp<1.25f){suspect=-99;reason="线索无法区分嫌疑人，弃权";}
                murder.votes.Add(new VoteRecord{voterId=voter,suspectId=suspect,reason=reason});
                if(suspect>=-1){var opinion=GetRelationship(voter,suspect);if(opinion!=null){opinion.suspicion=Mathf.Min(100,opinion.suspicion+12);opinion.trust=Mathf.Max(0,opinion.trust-5);}}
            }
            var result=murder.votes.Where(x=>x.suspectId!=-99).GroupBy(x=>x.suspectId).OrderByDescending(x=>x.Count()).FirstOrDefault();
            int electorate=living.Length+(murder.playerVoteId!=-99&&!(PlayerCombatant&&PlayerCombatant.Alive)?1:0);int needed=electorate/2+1;
            if(result!=null&&result.Count()>=needed){murder.convictedId=result.Key;murder.correctVerdict=result.Key==murder.killerId;var convicted=CombatantById(result.Key);if(convicted&&convicted.Alive){convicted.ResetTransientCombatState();systemExecution=true;convicted.TakeDamage(9999,null,Vector2.zero,++volleySequence);systemExecution=false;}if(murder.correctVerdict)ResolveCorrectVerdict(murder);}
            murder.resolved=true;
            RemoveCaseBodyMarker(murder.id);
            bool slainMayor=murder.victimId==-1?Player.isMayor:(BossState(murder.victimId)?.isMayor??false);if(!murder.correctVerdict&&slainMayor){foreach(var x in Bosses)x.isMayor=false;Player.isMayor=false;if(murder.killerId==-1){Player.isMayor=true;Player.mayorSurveillanceUses=3;}else if(murder.killerId>=0){var killer=BossState(murder.killerId);if(killer!=null){killer.isMayor=true;killer.mayorSurveillanceUses=3;}}}
            if(murder.victimId==-1&&!murder.correctVerdict){Player.awaitingMurderVerdict=false;Player.skipNextNight=true;Player.pendingRevenant=true;}
        }

        float CaseEvidenceScore(MurderCaseState murder,int voter,int suspect,out string reason)
        {
            var state=BossState(voter);float score=0;bool linkedToCrime=false,decisiveDirect=false,credibleAlibi=false;var reasons=new List<string>();
            var knowledge=state.knowledge??new List<AgentKnowledgeRecord>();var sightings=state.sightings??new List<AgentKnowledgeRecord>();
            var direct=knowledge.FirstOrDefault(x=>x.caseId==murder.id&&x.eventType=="WITNESSED_KILL"&&x.subjectId==suspect&&x.reliability>=.9f);
            var surveillance=knowledge.FirstOrDefault(x=>x.eventType=="SURVEILLANCE"&&x.caseId==murder.id&&x.subjectId==suspect&&x.otherId==murder.victimId);
            if(direct!=null){score+=14;linkedToCrime=decisiveDirect=true;reasons.Add("亲眼目击杀人");}
            if(surveillance!=null){score+=16;linkedToCrime=decisiveDirect=true;reasons.Add("监控");}
            bool knowsSuspect=GetRelationship(voter,suspect)?.knowsName??false;
            string suspectGroup=suspect==-1?(string.IsNullOrEmpty(Player.identityCode)?null:Player.identityCode.Substring(0,1)):
                ((char)('A'+Bosses[suspect].characterIndex)).ToString();
            if(sightings.Any(x=>IsNearSceneSighting(x,murder)&&x.subjectId==suspect&&knowsSuspect))
            {score+=2.7f;linkedToCrime=true;reasons.Add("本人见其在现场附近");}
            else if(knowsSuspect&&sightings.Any(x=>IsNearSceneSighting(x,murder)&&x.subjectId==-99&&x.itemId==suspectGroup))
            {score+=1.2f;linkedToCrime=true;reasons.Add("本人目击外观吻合");}
            if(knowsSuspect&&knowledge.Concat(sightings).Any(x=>x.subjectId==suspect&&IsCredibleAlibi(x,murder)))
            {score-=7;credibleAlibi=true;reasons.Add("本人掌握异地目击");}
            var independent=new HashSet<string>();
            foreach(var statement in murder.statements.Where(x=>x!=null&&x.speakerId!=voter))
            {
                int trust=GetRelationship(voter,statement.speakerId)?.trust??0;if(trust<35)continue;
                if(statement.accusedId==suspect)
                {
                    string source=statement.speakerId+":"+statement.sourceType;if(!independent.Add(source))continue;
                    float factor=Mathf.Lerp(.65f,1.15f,trust/100f)*Mathf.Clamp(statement.reliability,.2f,1f);
                    if(statement.exculpatory){score-=5*factor;credibleAlibi=true;reasons.Add("异地目击排除");}
                    else if(statement.directWitness&&statement.sourceType=="AUTO_KILL"){score+=10*factor;linkedToCrime=decisiveDirect=true;reasons.Add("目击杀人证词");}
                    else if(statement.sourceType=="AUTO_SCENE"){score+=2.7f*factor;linkedToCrime=true;reasons.Add("现场附近行踪");}
                    else if(statement.sourceType=="AUTO_ROUTE"){score+=1.2f*factor;linkedToCrime=true;reasons.Add("宽时段附近行踪");}
                    else if(statement.sourceType=="AUTO_PURCHASE"&&murder.forensicIdentified){score+=2.4f*factor;reasons.Add("购武与法医报告吻合");}
                    else if(statement.sourceType=="AUTO_FRAME"){score+=.3f*factor;reasons.Add("未经核实的时间说法");}
                    else if(statement.sourceType=="AUTO_LOCATION"||statement.sourceType=="MORTUARY"||statement.sourceType=="TUTORIAL_MORTUARY"){score+=1.25f*factor;reasons.Add("事后行踪");}
                    else if(statement.sourceType=="AUTO_RUMOR")score+=.25f*factor;
                    else {score+=.8f*factor;reasons.Add("间接证词");}
                }
                if(statement.accusedId!=suspect&&knowsSuspect&&!string.IsNullOrEmpty(statement.appearanceGroup)&&
                    statement.appearanceGroup==suspectGroup)
                {
                    string source=statement.speakerId+":GROUP:"+statement.sourceType;
                    if(independent.Add(source))
                    {
                        bool purchase=statement.sourceType=="AUTO_PURCHASE";
                        score+=(purchase?1.15f:statement.sourceType=="AUTO_KILL"?2.2f:1.4f)*Mathf.Clamp(statement.reliability,.2f,1f);
                        if(!purchase)linkedToCrime=true;
                        reasons.Add(purchase?"购武者外观吻合":statement.sourceType=="AUTO_KILL"?"凶案目击外观吻合":"现场外观吻合");
                    }
                }
            }
            if(murder.mortuaryTamperingObserved&&suspect==-1&&
                !murder.statements.Any(x=>x!=null&&x.speakerId==murder.mortuaryWitnessId&&x.sourceType!=null&&x.sourceType.EndsWith("MORTUARY",StringComparison.Ordinal))&&
                (GetRelationship(voter,murder.mortuaryWitnessId)?.trust??0)>=25){score+=1.25f;reasons.Add("停尸房行踪");}
            if(!linkedToCrime||(credibleAlibi&&!decisiveDirect))score=Mathf.Min(score,4.4f);
            reason=reasons.Count==0?"证据不足":string.Join("、",reasons.Distinct().Take(3).ToArray());
            return score;
        }

        void ResolveCorrectVerdict(MurderCaseState murder)
        {
            if(murder.victimId==-1){RevivePlayerAfterCorrectVerdict();}
            else if(murder.victimId>=0){var victim=BossState(murder.victimId);if(victim!=null&&victim.isRevenant)CompleteRevenge(victim);}
        }

        void PreparePlayerVerdictDay()
        {
            var murder=murderCases.LastOrDefault(x=>x.victimId==-1&&x.day==Player.deathDay&&!x.resolved);if(murder!=null){murder.discovered=true;murder.discoveredById=-1;if(!murder.reported)ReportCase(murder,-1);}panel=Panel.Intelligence;if(cityPlayer)cityPlayer.enabled=false;Show("你以遗言参与审判。查看证词、选择嫌疑人，然后提交指认。",999);
        }

        void PreparePublicMayorCases()
        {
            foreach(var murder in murderCases.Where(x=>!x.resolved&&!x.reported&&x.victimId>=0&&BossState(x.victimId)!=null&&!BossState(x.victimId).alive&&BossState(x.victimId).isMayor).ToArray())
            {
                int reporter=Bosses.Where(x=>x.alive&&x.id!=murder.victimId).Select(x=>x.id).DefaultIfEmpty(-1).First();murder.discovered=true;murder.discoveredById=reporter;ReportCase(murder,reporter);
            }
        }

        GameObject CaseBodyObject(MurderCaseState murder)
        {
            if(murder==null)return null;if(caseBodyMarkers.TryGetValue(murder.id,out var marker)&&marker)return marker;var victim=CombatantById(murder.victimId);return victim&&!victim.Alive?victim.gameObject:null;
        }

        void EnsurePersistentCaseBodies()
        {
            foreach(var murder in murderCases.Where(x=>!x.resolved&&x.victimId>=0))
            {
                if(caseBodyMarkers.TryGetValue(murder.id,out var existing)&&existing)continue;var source=CombatantById(murder.victimId);if(!source||!source.display)continue;
                if(Mathf.Approximately(murder.positionX,0)&&Mathf.Approximately(murder.positionY,0)){var death=deathHistory.LastOrDefault(x=>x.victimId==murder.victimId&&x.day==murder.day);if(death!=null){murder.positionX=death.positionX;murder.positionY=death.positionY;}}
                var body=new GameObject("案件尸体 #"+(murder.id+1)+" • "+DebugEntityName(murder.victimId));body.layer=9;body.transform.position=new Vector2(murder.positionX,murder.positionY);var display=body.AddComponent<SpriteRenderer>();display.sprite=source.display.sprite;display.sortingLayerName=source.display.sortingLayerName;display.sortingOrder=1;display.color=new Color(.42f,.32f,.34f,.9f);body.AddComponent<CityDepthSort>();caseBodyMarkers[murder.id]=body;
            }
        }

        void RemoveCaseBodyMarker(int murderId)
        {
            if(!caseBodyMarkers.TryGetValue(murderId,out var marker))return;caseBodyMarkers.Remove(murderId);if(marker)Destroy(marker);
        }

        void ClearCaseBodyMarkers()
        {
            foreach(var marker in caseBodyMarkers.Values)if(marker)Destroy(marker);caseBodyMarkers.Clear();
        }

        void RevivePlayerAfterCorrectVerdict()
        {
            Player.pendingRevenant=false;Player.awaitingMurderVerdict=false;Player.skipNextNight=false;Player.isRevenant=false;Player.isZombie=false;Player.revengeTargetId=-99;Player.revenantUntilDay=0;Player.fate=Mathf.Max(20,Player.fate);Player.hp=Mathf.Max(40,Player.maxHp/2);PlayerCombatant.hp=Player.hp;PlayerCombatant.maxHp=Player.maxHp;PlayerCombatant.ResetTransientCombatState();var collider=PlayerCombatant.GetComponent<Collider2D>();if(collider)collider.enabled=true;if(PlayerCombatant.display)PlayerCombatant.display.color=Color.white;if(cityPlayer)cityPlayer.enabled=true;var home=CityEntrances.FirstOrDefault(e=>e.location==CityLocation.Home);Place(PlayerCombatant,FindOpen(home?home.transform.position:Vector2.zero));Show("票中真凶。你从孽种状态复活，审判当夜可以继续行动。",9);
        }

        public bool TryBeginStreetEncounter(DemoBossController source)
        {
            if(Phase!=DemoPhase.Day||source==null||source.state==null||source.state.busyUntilGameMinute>ClockMinutes)return false;var action=source.CurrentAction;if(action!=BossActionId.Talk&&action!=BossActionId.AskName&&action!=BossActionId.SeekCooperation)return false;
            var target=CombatantById(source.state.currentTargetId);if(!target||!target.Alive||Vector2.Distance(source.transform.position,target.transform.position)>1.25f||Physics2D.Linecast(source.transform.position,target.transform.position,1<<8).collider)return false;
            if(target.entityId>=0&&BossState(target.entityId).busyUntilGameMinute>ClockMinutes)return false;
            source.combatant.SetFacing((Vector2)target.transform.position-(Vector2)source.transform.position);
            int otherId=target.isPlayer?-1:target.entityId;var a=GetRelationship(source.state.id,otherId);var b=GetRelationship(otherId,source.state.id);if(a==null||b==null)return false;
            if(target.isPlayer)
            {
                source.state.busyUntilGameMinute=ClockMinutes+Mathf.Max(1,Database.conversationMinutes*.35f);
                AddAgentMemory(source.state,"APPROACH_PLAYER",-1,AreaName(source.transform.position),"我主动接近玩家，但尚未获得回答或姓名。");
                RecordWorldEvent("APPROACH_PLAYER",source.state.id,-1,AreaName(source.transform.position),"试图与玩家搭话",false);
                source.RequestReplan(AgentDecisionTrigger.ActionCompleted);return true;
            }
            float trustA=Mathf.Clamp01(a.trust/100f),trustB=Mathf.Clamp01(b.trust/100f),socialA=Database.personalities[(int)source.state.personality].sociability,socialB=otherId>=0?Database.personalities[(int)Bosses[otherId].personality].sociability:.5f;float suspicionPenalty=Mathf.Clamp01((a.suspicion+b.suspicion)/140f);float connect=(trustA*trustB*.35f+socialA*socialB*.35f)*(1-suspicionPenalty);
            source.state.busyUntilGameMinute=ClockMinutes+Database.conversationMinutes;if(otherId>=0)Bosses[otherId].busyUntilGameMinute=ClockMinutes+Database.conversationMinutes;
            if(UnityEngine.Random.value<connect){bool aNew=!a.knowsName,bNew=!b.knowsName;a.knowsName=b.knowsName=true;a.trust=Mathf.Min(100,a.trust+8);b.trust=Mathf.Min(100,b.trust+8);if(aNew){AddAgentMemory(source.state,"LEARNED_NAME",otherId,AreaName(source.transform.position),"刚认识了"+KnownEntityName(source.state.id,otherId));NotifyNpcKnowledgeChanged(source.state.id);}if(bNew&&otherId>=0){AddAgentMemory(Bosses[otherId],"LEARNED_NAME",source.state.id,AreaName(source.transform.position),"刚认识了"+KnownEntityName(otherId,source.state.id));NotifyNpcKnowledgeChanged(otherId);}}
            if(action==BossActionId.SeekCooperation&&a.suspicion<45&&b.suspicion<45&&UnityEngine.Random.value<trustA*trustB){a.allied=b.allied=true;source.state.mask="合作面具";if(otherId>=0)Bosses[otherId].mask="合作面具";}
            RecordWorldEvent("CONVERSATION",source.state.id,otherId,AreaName(source.transform.position),"两名参与者停下交谈",false);
            source.RequestReplan(AgentDecisionTrigger.ActionCompleted);return true;
        }

        void AddOwnedItem(string item)
        {
            EnsurePlayerInventoryModel();var stack=Player.ownedItems.FirstOrDefault(x=>x.itemId==item);if(stack==null)Player.ownedItems.Add(new InventoryStack(item));else stack.count++;if(!Player.inventory.Contains(item))Player.inventory.Add(item);
        }

        void UseQuickSlot(int index)
        {
            EnsurePlayerInventoryModel();if(index<0||index>=6||string.IsNullOrWhiteSpace(Player.quickSlots[index]))return;string item=Player.quickSlots[index];
            if(item.StartsWith("武器:")){var config=Database.weapons.FirstOrDefault(x=>"武器:"+x.displayName==item);if(config!=null)EquipOwned(config.weapon);return;}
            var stack=Player.ownedItems.FirstOrDefault(x=>x.itemId==item);if(stack==null||stack.count<=0)return;UseConsumable(item);
        }

        void ConsumeOwnedItem(string item)
        {
            EnsurePlayerInventoryModel();var stack=Player.ownedItems.FirstOrDefault(x=>x.itemId==item);if(stack!=null&&--stack.count<=0){Player.ownedItems.Remove(stack);Player.inventory.Remove(item);for(int i=0;i<Player.quickSlots.Length;i++)if(Player.quickSlots[i]==item)Player.quickSlots[i]=null;}else if(stack==null)Player.inventory.Remove(item);
        }

        public void DebugSubmitPlayerVerdict(int murderId,int suspectId)
        {
            var murder=murderCases.FirstOrDefault(x=>x.id==murderId&&!x.resolved);if(murder==null)return;murder.playerVoteId=suspectId;Player.awaitingMurderVerdict=false;StartNight();
        }

#if UNITY_EDITOR
        public float DebugCaseEvidenceScore(MurderCaseState murder,int voter,int suspect)
        {
            string unused;return CaseEvidenceScore(murder,voter,suspect,out unused);
        }
        public void DebugRefreshCaseStatements(int murderId)
        {
            var murder=murderCases.FirstOrDefault(x=>x.id==murderId);if(murder!=null)BuildCaseStatements(murder);
        }
        public void DebugApplyCaseSuspicion(int murderId)
        {
            var murder=murderCases.FirstOrDefault(x=>x.id==murderId);if(murder!=null)ApplyStatementSuspicion(murder);
        }
#endif

        void AssignToFirstFreeQuickSlot(string item)
        {
            EnsurePlayerInventoryModel();int slot=Array.FindIndex(Player.quickSlots,string.IsNullOrWhiteSpace);if(slot<0){Show("六个快捷栏已满，请先覆盖一个栏位");return;}Player.quickSlots[slot]=item;Show(item+" 已放入快捷栏 "+(slot+1));
        }

        Sprite UnknownSprite(int characterIndex,string pose)
        {
            string group=((char)('A'+Mathf.Clamp(characterIndex,0,10))).ToString();return Resources.Load<Sprite>("UnknownCharacters/"+group+"/"+pose);
        }

        void ApplyNightDisguises()
        {
            foreach(var combatant in combatants.Where(x=>x&&(x.isPlayer||x.entityId>=0)))
            {
                combatant.useUnknownLook=false;if(!combatant.isPlayer){var state=Bosses[combatant.entityId];if(state.allied&&state.mask=="合作面具"&&Player.mask=="合作面具")continue;}
                int character=combatant.isPlayer?0:Bosses[combatant.entityId].characterIndex;bool anonymous=combatant.isPlayer?Player.mask=="匿名面具":Bosses[combatant.entityId].mask=="匿名面具";string group=anonymous?"X":((char)('A'+character)).ToString();
                combatant.unknownDown=Resources.Load<Sprite>("UnknownCharacters/"+group+"/Down");combatant.unknownUp=Resources.Load<Sprite>("UnknownCharacters/"+group+"/Up");combatant.unknownLeft=Resources.Load<Sprite>("UnknownCharacters/"+group+"/Left");combatant.unknownRight=Resources.Load<Sprite>("UnknownCharacters/"+group+"/Right");combatant.unknownReady1=Resources.Load<Sprite>("UnknownCharacters/"+group+"/Ready1");combatant.unknownReady2=Resources.Load<Sprite>("UnknownCharacters/"+group+"/Ready2");combatant.unknownReady3=Resources.Load<Sprite>("UnknownCharacters/"+group+"/Ready3");combatant.useUnknownLook=combatant.unknownDown!=null;combatant.SetFacing(combatant.facing);
            }
        }

        void RestoreDayAppearances()
        {
            PlayerCombatant.useUnknownLook=false;if(PlayerCombatant.display)PlayerCombatant.display.enabled=true;if(characterCatalog)PlayerCombatant.SetLook(characterCatalog.Find(0,Player.identitySkinIndex));foreach(var state in Bosses){var fighter=CombatantById(state.id);if(fighter){fighter.useUnknownLook=false;if(fighter.display)fighter.display.enabled=true;if(characterCatalog)fighter.SetLook(characterCatalog.Find(state.characterIndex,state.skinIndex));}}
        }

        bool TryUseMayorSurveillance(MurderCaseState murder)
        {
            if(!Player.isMayor||Player.mayorSurveillanceUses<=0||murder==null||!murder.discovered)return false;Player.mayorSurveillanceUses--;Player.knowledge.Add(new AgentKnowledgeRecord{day=Day,phase=Phase,caseId=murder.id,subjectId=murder.killerId,eventType="SURVEILLANCE",location="监控",detail="监控确认凶手是"+DebugEntityName(murder.killerId),reliability=1});Show("监控确认：凶手是 "+DebugEntityName(murder.killerId)+"，剩余 "+Player.mayorSurveillanceUses+" 次",8);return true;
        }

        void DrawStatus()
        {
            GUILayout.Label(Player.displayName+" · "+JobName(Player.job)+" · "+TraitName(Player.trait),ui.heading);GUILayout.Label(Player.isMayor?"隐藏身份：市长（监控剩余 "+Player.mayorSurveillanceUses+" 次）":"隐藏身份：普通参与者",ui.muted);GUILayout.Space(12);
            string[] cards={"生命  "+Player.hp+" / "+Player.maxHp,"力量  "+Player.strength.ToString("0.00"),"敏捷  "+Player.agility.ToString("0.00"),"魅力  "+Player.charm.ToString("0.00"),"理智  "+Player.sanity+" / 100","命运  "+Player.fate+"（明日 "+Signed(Player.nextFateChange)+"）","护甲  "+Player.armor,"金钱  "+Player.money};
            for(int i=0;i<cards.Length;i+=2){GUILayout.BeginHorizontal();GUI.enabled=false;GUILayout.Button(cards[i],ui.disabledButton,GUILayout.Width(390),GUILayout.Height(58));if(i+1<cards.Length)GUILayout.Button(cards[i+1],ui.disabledButton,GUILayout.Width(390),GUILayout.Height(58));GUI.enabled=true;GUILayout.EndHorizontal();}
            if(Player.mayorKillerDebt)GUILayout.Label("市长弑杀债：必须在第 "+(Player.mayorKilledDay+1)+" 天杀死一名你认识的人，才能重新获得命运。",ui.notice);
            GUILayout.Space(12);GUILayout.Label("当前版本没有体力条；移动与攻击不会消耗独立耐力。",ui.muted);
        }

        void DrawIntelligence()
        {
            EnsurePlayerInventoryModel();GUILayout.Label("这里只显示玩家通过视觉、听觉、调查或公开证词获得的信息。",ui.muted);if(Player.awaitingMurderVerdict)GUILayout.Label("遗言："+(string.IsNullOrWhiteSpace(Player.lastWords)?"我没有看清袭击者。":Player.lastWords),ui.notice);GUILayout.Space(8);
            IEnumerable<AgentKnowledgeRecord> query=Player.knowledge.OrderByDescending(x=>x.day).ThenByDescending(x=>(int)x.phase);if(selectedJournalId!=-99)query=query.Where(x=>x.subjectId==selectedJournalId||x.otherId==selectedJournalId);
            foreach(var record in query.Take(80))GUILayout.Label("第"+record.day+"天 "+(record.phase==DemoPhase.Day?"白天":"夜晚")+" · "+record.location+" · "+record.detail+(record.reliability<.8f?"（听闻）":""));
            var relatedCases=murderCases.Where(x=>x.discovered&&(selectedJournalId==-99||x.victimId==selectedJournalId||
                x.statements.Any(s=>s!=null&&(s.accusedId==selectedJournalId||
                    (selectedJournalId>=0&&s.appearanceGroup==((char)('A'+Bosses[selectedJournalId].characterIndex)).ToString()))))).ToArray();
            foreach(var murder in relatedCases)
            {
                GUILayout.Space(10);string victim=murder.victimIdentityPublic?murder.publicVictimName+"（"+murder.publicVictimSkin+"，"+murder.publicVictimRole+"）":PlayerKnownEntityName(murder.victimId);
                GUILayout.Label("案件 #"+(murder.id+1)+" · 死者 "+victim+" · 案发地 "+murder.sceneArea+" · 凶手尚未确认",ui.heading);
                if(murder.forensicIdentified)GUILayout.Label("法医：致命武器为 "+WeaponEvidenceName(murder.lethalWeapon)+"；死亡时间约 "+ForensicTimeWindow(murder),ui.notice);
                DrawCaseEvidenceBoard(murder);
                foreach(var statement in murder.statements.Where(x=>x!=null).OrderByDescending(x=>x.sourceType=="AUTO_KILL"&&x.directWitness?5:
                    x.sourceType=="AUTO_SCENE"?4:x.exculpatory?3:x.sourceType=="AUTO_PURCHASE"?2:!string.IsNullOrEmpty(x.appearanceGroup)?1:0))
                {
                    if(statement.sourceType=="AUTO_PURCHASE")continue;
                    GUILayout.Label("["+PublicStatementKind(statement)+"] "+PlayerKnownEntityName(statement.speakerId)+"："+statement.text);
                }
                var purchaseGroups=murder.statements.Where(x=>x!=null&&x.sourceType=="AUTO_PURCHASE")
                    .GroupBy(x=>x.observedSubjectId>=-1?"ID:"+x.observedSubjectId:"TEXT:"+x.text).ToArray();
                if(purchaseGroups.Length>0)
                {
                    bool expanded=expandedPurchaseCases.Contains(murder.id);
                    GUILayout.Label("购武目击："+purchaseGroups.Length+" 名买家，"+
                        purchaseGroups.SelectMany(x=>x.Select(y=>y.speakerId)).Distinct().Count()+" 名证人。",ui.heading);
                    foreach(var group in purchaseGroups.Take(expanded?purchaseGroups.Length:4))
                    {
                        var statement=group.OrderByDescending(x=>x.accusedId>=-1).First();
                        var witnesses=group.Select(x=>PlayerKnownEntityName(x.speakerId)).Distinct().ToArray();
                        GUILayout.Label("[购武目击] "+statement.text+" 证人："+
                            string.Join("、",witnesses.Take(3).ToArray())+
                            (witnesses.Length>3?"等 "+witnesses.Length+" 人":""));
                    }
                    if(purchaseGroups.Length>4&&GUILayout.Button(expanded?"收起购武目击":"展开全部购武目击（另 "+(purchaseGroups.Length-4)+" 条）",ui.compact))
                    {if(expanded)expandedPurchaseCases.Remove(murder.id);else expandedPurchaseCases.Add(murder.id);}
                }
                int silent=Bosses.Count(x=>x.alive&&x.id!=murder.victimId&&!murder.statements.Any(s=>s!=null&&s.speakerId==x.id));
                if(silent>0)GUILayout.Label("其余 "+silent+" 人没有可核实的线索。",ui.muted);
                if(Player.isMayor&&Player.mayorSurveillanceUses>0&&GUILayout.Button("调取监控（剩余 "+Player.mayorSurveillanceUses+" 次）",ui.compact))TryUseMayorSurveillance(murder);
                if(!murder.resolved&&murder.reported)
                {
                    GUILayout.Label("你的投票："+(murder.playerVoteId==-99?"尚未投票":PlayerKnownEntityName(murder.playerVoteId)),ui.muted);
                    foreach(var suspect in Bosses.Where(x=>x.alive&&x.id!=murder.victimId))if(GUILayout.Button("投票给 "+PlayerKnownEntityName(suspect.id),ui.compact))murder.playerVoteId=suspect.id;
                    if(Player.awaitingMurderVerdict&&murder.victimId==-1){GUI.enabled=murder.playerVoteId!=-99;if(GUILayout.Button("提交遗言指认并进入审判",ui.button,GUILayout.Height(48))){Player.awaitingMurderVerdict=false;StartNight();}GUI.enabled=true;}
                }
                if(murder.resolved)
                {
                    GUILayout.Label("投票结果："+(murder.convictedId==-99?"无人过半":PlayerKnownEntityName(murder.convictedId))+(murder.correctVerdict?"，票中真凶":""),ui.muted);
                    foreach(var vote in murder.votes.Where(x=>x.voterId>=0&&x.suspectId>=-1))GUILayout.Label(PlayerKnownEntityName(vote.voterId)+"指证"+PlayerKnownEntityName(vote.suspectId)+"："+vote.reason,ui.muted);
                }
            }
        }

        void DrawCaseEvidenceBoard(MurderCaseState murder)
        {
            var statements=murder.statements.Where(x=>x!=null&&x.sourceType!="AUTO_RUMOR").ToArray();
            GUILayout.Label("证据梳理：购武只是线索，需与死亡时间、现场行踪和不在场证明交叉核对；同一外观可能对应多人。",ui.muted);
            if(!murder.sceneInspected)
            {
                GUILayout.Label("现场物证尚未勘查。靠近案发位置，可检查伤痕方向与鞋印；鞋印可能属于路人。",ui.muted);
                GUI.enabled=PlayerCombatant&&Vector2.Distance(PlayerCombatant.transform.position,new Vector2(murder.positionX,murder.positionY))<=4.5f;
                if(GUILayout.Button("勘查案发现场",ui.compact))InspectCaseScene(murder);
                GUI.enabled=true;
            }
            else
            {
                GUILayout.Label("现场物证："+(string.IsNullOrEmpty(murder.attackDirection)?"攻击方向不明":"攻击来自"+murder.attackDirection)+"；"+
                    (string.IsNullOrEmpty(murder.primaryFootprint)?"未提取到主要鞋印":"主要鞋印为"+murder.primaryFootprint)+
                    (string.IsNullOrEmpty(murder.incidentalFootprint)?"":"，另有"+murder.incidentalFootprint+"，可能属于路人")+"。",ui.notice);
                foreach(var observed in Player.knowledge.Where(x=>x.eventType=="FOOTWEAR"&&x.itemId==murder.primaryFootprint&&x.subjectId>=0)
                    .GroupBy(x=>x.subjectId).Select(x=>x.First()).Take(5))
                    GUILayout.Label("鞋印外观吻合："+PlayerKnownEntityName(observed.subjectId)+"；同款鞋不能证明到过现场。",ui.muted);
            }
            if(!murder.ledgerChecked)
            {
                GUILayout.Label("商店交易记录尚未核对。白天到商店查看近两天的武器登记。",ui.muted);
                GUI.enabled=Phase==DemoPhase.Day&&PlayerCombatant&&Vector2.Distance(PlayerCombatant.transform.position,EntrancePosition(CityLocation.Shop))<=4.5f;
                if(GUILayout.Button("核对商店账簿",ui.compact))ReviewCaseLedger(murder);
                GUI.enabled=true;
            }
            else if(murder.purchaseLedger==null||murder.purchaseLedger.Count==0)GUILayout.Label("商店账簿：未查到近两天的武器登记；旧武器和转手仍可能存在。",ui.muted);
            else foreach(var entry in murder.purchaseLedger)
                GUILayout.Label("商店账簿：第"+entry.day+"天 "+(entry.minute/60).ToString("00")+":"+(entry.minute%60).ToString("00")+"，"+
                    AppearanceGroupLabel(entry.buyerAppearance)+"购买"+WeaponEvidenceName(entry.weapon)+
                    (murder.forensicIdentified?(entry.weapon==murder.lethalWeapon?"（与法医武器类别吻合）":"（武器类别不同）"):"（待法医比对）")+"；登记未记姓名。",ui.muted);
            if(!murder.forensicIdentified)GUILayout.Label("精确死亡时间与致命武器仍需到停尸房做法医鉴定。",ui.muted);
            foreach(var group in statements.Where(x=>x.accusedId>=-1).GroupBy(x=>x.accusedId)
                .OrderByDescending(x=>x.Count(y=>y.sourceType=="AUTO_KILL"&&y.directWitness))
                .ThenByDescending(x=>x.Count(y=>y.sourceType=="AUTO_SCENE")).Take(8))
            {
                int direct=group.Count(x=>x.sourceType=="AUTO_KILL"&&x.directWitness);
                int scene=group.Count(x=>x.sourceType=="AUTO_SCENE");
                int broad=group.Count(x=>x.sourceType=="AUTO_ROUTE"||x.sourceType=="AUTO_FRAME");
                int purchase=group.Count(x=>x.sourceType=="AUTO_PURCHASE");
                int alibi=group.Count(x=>x.exculpatory);
                int later=group.Count(x=>x.sourceType=="AUTO_LOCATION"||x.sourceType=="MORTUARY"||x.sourceType=="TUTORIAL_MORTUARY");
                int sources=group.Where(x=>!x.exculpatory).Select(x=>x.speakerId).Distinct().Count();
                GUILayout.Label(PlayerKnownEntityName(group.Key)+"：目击杀人 "+direct+"，精确时段 "+scene+"，宽时段 "+broad+"，购武 "+purchase+"，异地目击 "+alibi+"，事后行踪 "+later+"，指向线索来源 "+sources,ui.muted);
                if(alibi>0&&(direct>0||scene>0))GUILayout.Label("证词存在冲突：核对目击时间、证人可信度和可能行进路线，不能仅按数量定罪。",ui.notice);
            }
            foreach(var group in statements.Where(x=>!string.IsNullOrEmpty(x.appearanceGroup)).GroupBy(x=>x.appearanceGroup).Take(5))
                GUILayout.Label(AppearanceGroupLabel(group.Key)+"：案发方向/现场外观 "+group.Count(x=>x.sourceType!="AUTO_PURCHASE")+"，购武外观 "+group.Count(x=>x.sourceType=="AUTO_PURCHASE")+"。外观不能单独确定姓名。",ui.muted);
            if(!murder.forensicIdentified)return;
            var personal=Player.sightings.Where(x=>IsNearSceneSighting(x,murder)&&x.subjectId!=murder.victimId)
                .OrderBy(x=>Mathf.Abs(x.minute-murder.deathMinute)).Take(4).ToArray();
            foreach(var sighting in personal)GUILayout.Label("你的案发时段目击："+sighting.detail,ui.notice);
        }

        void DrawFateTraining()
        {
            const int fateCost=8;GUILayout.Label("学校训练消耗命运。保留足够命运即可生存，也可以投资属性。",ui.muted);
            if(GUILayout.Button("力量 +0.08　命运 -"+fateCost)&&SpendFateTraining(fateCost)){Player.strength=Mathf.Min(2.5f,Player.strength+.08f);PlayerCombatant.strength=Player.strength;}
            if(GUILayout.Button("敏捷 +0.08　命运 -"+fateCost)&&SpendFateTraining(fateCost)){Player.agility=Mathf.Min(2.5f,Player.agility+.08f);PlayerCombatant.agility=Player.agility;}
            if(GUILayout.Button("魅力 +0.08　命运 -"+fateCost)&&SpendFateTraining(fateCost))Player.charm=Mathf.Min(2.5f,Player.charm+.08f);
            if(GUILayout.Button("体质：最大生命 +5　命运 -"+fateCost)&&SpendFateTraining(fateCost)){Player.maxHp+=5;Player.hp+=5;PlayerCombatant.maxHp=Player.maxHp;PlayerCombatant.hp=Player.hp;}
            if(GUILayout.Button("心智：理智 +12　命运 -"+fateCost)&&SpendFateTraining(fateCost))Player.sanity=Mathf.Min(100,Player.sanity+12);
        }

        bool SpendFateTraining(int cost)
        {
            if(Phase!=DemoPhase.Day||ClockMinutes+Database.trainingMinutes>Database.dayEndHour*60){Show("今天没有足够时间训练");return false;}if(Player.fate<cost){Show("命运不足");return false;}Player.fate-=cost;AdvanceDayTime(Database.trainingMinutes,"玩家在学校训练能力");RecordWorldEvent("TRAIN",-1,-99,"学校","使用命运训练能力",false);return true;
        }

        void ConfigureNightHomeStayers()
        {
            foreach(var state in Bosses.Where(x=>x.alive))
            {
                var profile=Database.personalities.FirstOrDefault(x=>x.personality==state.personality);float safety=profile==null?.45f:(profile.caution+profile.survivalPriority)*.5f;float projected=state.fate+state.nextFateChange;state.staysHomeTonight=projected>=20&&UnityEngine.Random.value<Mathf.Lerp(.18f,.72f,safety);
                if(state.trait==DemoTrait.Escape)state.staysHomeTonight=false;if(state.trait==DemoTrait.Gatekeeper&&projected>=0)state.staysHomeTonight=true;
                if(state.staysHomeTonight){var fighter=CombatantById(state.id);if(fighter)fighter.gameObject.SetActive(false);state.currentAction=BossActionId.HideAtHome;AddAgentMemory(state,"STAYED_HOME",-99,"住宅","命运尚可，今晚选择留在家中降低暴露。");}
            }
        }

        void RestoreHomeStayersForDay()
        {
            foreach(var state in Bosses)
            {
                if(!state.staysHomeTonight)continue;state.staysHomeTonight=false;var fighter=CombatantById(state.id);if(fighter&&state.alive){fighter.gameObject.SetActive(true);fighter.GetComponent<Collider2D>().enabled=true;var controller=fighter.GetComponent<DemoBossController>();if(controller)controller.enabled=true;Place(fighter,FindOpen(HomeOf(state.id)));}
            }
        }

        void SimulateHomeInvasions()
        {
            foreach(var hunter in bossControllers.Where(x=>x&&x.state.alive&&!x.state.staysHomeTonight&&(x.CurrentAction==BossActionId.Hunt||x.CurrentAction==BossActionId.Revenge)))
            {
                var target=BossState(hunter.state.currentTargetId);if(target==null||!target.alive||!target.staysHomeTonight)continue;var relation=GetRelationship(hunter.state.id,target.id);if(relation==null||!relation.knowsName)continue;var victim=CombatantById(target.id);if(!victim)continue;int baseDamage=hunter.combatant.armed?Database.Weapon(hunter.state.weapon).damage:6;int damage=Mathf.Max(2,Mathf.RoundToInt(baseDamage*hunter.state.strength*.32f));victim.TakeDamage(damage,hunter.combatant,Vector2.zero,++volleySequence);AddAgentMemory(hunter.state,"HOME_INVASION",target.id,"住宅","我进入已知目标的住宅发动袭击。");
            }
        }

        void GenerateStoryEvents()
        {
            if(Bosses==null)return;int count=UnityEngine.Random.Range(1,3);for(int i=0;i<count;i++)
            {
                var living=Bosses.Where(x=>x.alive).OrderBy(_=>UnityEngine.Random.value).Take(2).ToArray();if(living.Length<2)return;var a=living[0];var b=living[1];var ab=GetRelationship(a.id,b.id);var ba=GetRelationship(b.id,a.id);string detail;
                string kind;if(UnityEngine.Random.value<.5f){kind="SUDDEN_ALLIANCE";ab.trust=Mathf.Min(100,ab.trust+25);ba.trust=Mathf.Min(100,ba.trust+25);ab.affinity=Mathf.Min(100,ab.affinity+20);ba.affinity=Mathf.Min(100,ba.affinity+20);ab.allied=ba.allied=true;if(!a.groupMembers.Contains(b.id))a.groupMembers.Add(b.id);if(!b.groupMembers.Contains(a.id))b.groupMembers.Add(a.id);detail="{ACTOR} 与 {TARGET} 突然宣布暂时联合。";}
                else {kind="DEVOTION";ab.trust=Mathf.Min(100,ab.trust+32);ab.suspicion=Mathf.Max(0,ab.suspicion-18);detail="{ACTOR} 对 {TARGET} 产生强烈偏爱，并决定在公开场合维护对方。";}
                var story=new WorldEventRecord{id=nextWorldEventId++,day=Day,phase=DemoPhase.Day,minute=480,eventType="STORY",actorId=a.id,targetId=b.id,location="城市传闻",detail=detail,secret=false};worldEvents.Add(story);AddAgentMemory(a,"STORY",b.id,"城市传闻",detail.Replace("{ACTOR}","我").Replace("{TARGET}",b.displayName));AddAgentMemory(b,"STORY",a.id,"城市传闻",detail.Replace("{ACTOR}",a.displayName).Replace("{TARGET}","我"));
                if(agentDecisionService!=null)agentDecisionService.RequestStoryTwist(this,a,b,kind,result=>{if(result==null||story==null)return;story.detail=NormalizeStoryDetail(result.summary,a,b);if(!string.IsNullOrWhiteSpace(result.hiddenMotive))AddAgentMemory(a,"HIDDEN_MOTIVE",b.id,"内心",result.hiddenMotive);});
            }
        }

        static string NormalizeStoryDetail(string detail,BossRuntimeState actor,BossRuntimeState target)
        {
            if(string.IsNullOrWhiteSpace(detail))return "{ACTOR} 与 {TARGET} 的关系突然发生了变化。";return detail.Replace(actor.identityCode,"{ACTOR}").Replace(target.identityCode,"{TARGET}").Replace(actor.displayName,"{ACTOR}").Replace(target.displayName,"{TARGET}").Replace("角色一","{ACTOR}").Replace("角色二","{TARGET}");
        }

        string PlayerStoryDetail(WorldEventRecord story)
        {
            string detail=story.detail??"";var actor=BossState(story.actorId);var target=BossState(story.targetId);if(actor!=null)detail=detail.Replace(actor.identityCode,"{ACTOR}").Replace(actor.displayName,"{ACTOR}");if(target!=null)detail=detail.Replace(target.identityCode,"{TARGET}").Replace(target.displayName,"{TARGET}");return detail.Replace("{ACTOR}",PlayerKnownEntityName(story.actorId)).Replace("{TARGET}",PlayerKnownEntityName(story.targetId));
        }

        void DrawStory()
        {
            GUILayout.Label("每天最多出现两件突发关系事件。它们会改变角色后续行为，但不会改写已经发生的案件事实。",ui.muted);foreach(var story in worldEvents.Where(x=>x.eventType=="STORY"&&!x.secret).OrderByDescending(x=>x.day)){GUILayout.BeginVertical(ui.itemRow);GUILayout.Label("第 "+story.day+" 天",ui.heading);GUILayout.Label(PlayerStoryDetail(story));GUILayout.EndVertical();}
        }
    }
}
