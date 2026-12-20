using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BattleCity
{
    public interface IDemoDecisionProvider
    {
        string Name { get; }
        BossActionRequest Choose(FullDemoManager manager, DemoCombatant self, BossRuntimeState state, bool daytime);
    }

    public sealed class DemoOfflineDecisionProvider : IDemoDecisionProvider
    {
        public string Name => "本地加权AI";
        public BossActionRequest Choose(FullDemoManager manager, DemoCombatant self, BossRuntimeState state, bool daytime)
        {
            BossDecision local=daytime?DemoLocalDecisionPlanner.ChooseDay(manager,self,state):DemoLocalDecisionPlanner.ChooseNight(manager,self,state);
            state.strategicGoal=GoalFor(local.action);
            state.decisionConfidence=Mathf.Clamp01(.56f-state.consecutivePlanFailures*.06f);
            state.plannedRecheckSeconds=local.holdSeconds;
            if(state.lastChosenAction==local.action)state.repeatedActionCount++;else{state.lastChosenAction=local.action;state.repeatedActionCount=1;}
            return new BossActionRequest(local.action,local.targetId,BuildLocalTuning(manager,state,local.action));
        }

        static string GoalFor(BossActionId action)
        {
            switch(action)
            {
                case BossActionId.Work:case BossActionId.Shop:return "GAIN_RESOURCES";
                case BossActionId.Heal:case BossActionId.HealOrAvoidCombat:return "RECOVER";
                case BossActionId.Talk:case BossActionId.AskName:case BossActionId.Investigate:case BossActionId.Observe:return "GATHER_INTEL";
                case BossActionId.SeekCooperation:return "BUILD_ALLIANCE";
                case BossActionId.TrainStrength:case BossActionId.TrainAgility:case BossActionId.Ambush:return "PREPARE_COMBAT";
                case BossActionId.Revenge:return "REVENGE";
                case BossActionId.HelpAlly:return "PROTECT_ALLY";
                case BossActionId.Hunt:return "SECURE_FATE";
                case BossActionId.Wander:case BossActionId.Patrol:case BossActionId.GoToKnownLocation:return "EXPLORE";
                default:return "SURVIVE";
            }
        }

        static AgentDecisionTuning BuildLocalTuning(FullDemoManager manager,BossRuntimeState state,BossActionId action)
        {
            var profile=manager.Database.personalities.FirstOrDefault(x=>x.personality==state.personality);
            float caution=profile==null?.5f:profile.caution;float survival=profile==null?.5f:profile.survivalPriority;float aggression=profile==null?.5f:profile.aggression;
            float health=state.maxHp<=0?0:Mathf.Clamp01((float)state.hp/state.maxHp);float pressure=Mathf.InverseLerp(70,-10,state.fate+state.nextFateChange);
            bool dangerous=action==BossActionId.Hunt||action==BossActionId.Revenge||action==BossActionId.Ambush;
            return new AgentDecisionTuning
            {
                commitment=Mathf.Clamp01(.42f+pressure*.3f+(dangerous?aggression*.2f:caution*.08f)),urgency=Mathf.Clamp01(.3f+pressure*.35f+(1-health)*.35f),
                riskTolerance=Mathf.Clamp01(aggression*.62f+(1-caution)*.24f+health*.14f),resourceBudget=Mathf.Clamp(.35f+survival*.25f+pressure*.2f,.1f,1f),
                approach=caution>.68f?"CAUTIOUS":aggression>.7f?"BOLD":"BALANCED",resourceFocus=health<.55f?"RECOVERY":state.weapon==DemoWeapon.Dagger?"RANGE":"NONE"
            };
        }
    }

    [Serializable]
    public struct BossActionRequest
    {
        public BossActionId action;
        public int targetId;
        public AgentDecisionTuning tuning;
        public BossActionRequest(BossActionId action,int targetId=-99,AgentDecisionTuning tuning=null){this.action=action;this.targetId=targetId;this.tuning=tuning;}
    }

    [Serializable]
    public struct BossDecision
    {
        public BossActionId action;
        public int targetId;
        public Vector2 destination;
        public float holdSeconds;
        public AgentDecisionTuning tuning;

        public BossDecision(BossActionId action, Vector2 destination, int targetId = -99, float holdSeconds = 8,AgentDecisionTuning tuning=null)
        {
            this.action = action;
            this.destination = destination;
            this.targetId = targetId;
            this.holdSeconds = holdSeconds;
            this.tuning = tuning??AgentDecisionTuning.Default;
        }
    }

    // Data-driven offline fallback brain. It evaluates every legal high-level option so the
    // simulation remains coherent when the network is unavailable. Unity still validates and
    // executes the chosen action; this planner never controls coordinates, damage or economy.
    public static class DemoLocalDecisionPlanner
    {
        sealed class Candidate
        {
            public BossActionId action;
            public int targetId;
            public float score;
            public Vector2 destination;
            public Candidate(BossActionId action,float score,int targetId=-99,Vector2 destination=default(Vector2)){this.action=action;this.score=score;this.targetId=targetId;this.destination=destination;}
        }

        public static BossDecision ChooseDay(FullDemoManager manager, DemoCombatant self, BossRuntimeState state)
        {
            if (state.isZombie) return ChooseNight(manager, self, state);
            var profile=Profile(manager,state);float health=Health(state),injury=1-health,pressure=FatePressure(state),moneyNeed=Mathf.InverseLerp(180,0,state.money),sanityNeed=Mathf.InverseLerp(80,10,state.sanity);
            float minutesLeft=Mathf.Max(0,manager.Database.dayEndHour*60-manager.ClockMinutes);float late=Mathf.InverseLerp(300,0,minutesLeft);
            int freeSlots=Mathf.Max(0,manager.Database.inventorySlots-(state.inventory==null?0:state.inventory.Count));
            var known=BestKnown(manager,self,state,false);var unknown=BestUnknownVisible(manager,self,state);var ally=BestKnown(manager,self,state,true);
            int unknownNames=manager.Relationships.Count(x=>x.observerId==state.id&&x.subjectId>=-1&&!x.knowsName);
            var list=new List<Candidate>();
            if(state.job!=DemoJob.Unemployed)Add(list,state,BossActionId.Work,30+moneyNeed*52+(state.trait==DemoTrait.Laundering?28:0)+pressure*14-late*24);
            if(state.money>=CheapestShop(manager)&&freeSlots>0)Add(list,state,BossActionId.Shop,18+pressure*25+profile.survivalPriority*18+(state.weapon==DemoWeapon.Dagger?14:0)+moneyNeed*-18);
            int healCost=state.job==DemoJob.Chef?Mathf.CeilToInt(manager.Database.treatmentCost*.9f):manager.Database.treatmentCost;
            if(state.money>=healCost&&injury>.04f)Add(list,state,BossActionId.Heal,8+injury*105+pressure*15+profile.caution*12);
            if(state.money>=manager.Database.entertainmentCost&&state.sanity<92)Add(list,state,BossActionId.Entertainment,8+sanityNeed*72+(state.personality==DemoPersonality.Mad?16:0)-pressure*14);
            if(state.money>=manager.Database.trainingCost&&minutesLeft>70)
            {
                Add(list,state,BossActionId.TrainStrength,12+profile.aggression*29+pressure*12+(IsMelee(state.weapon)?18:0)-injury*24);
                Add(list,state,BossActionId.TrainAgility,12+profile.caution*27+profile.survivalPriority*19+(IsRanged(state.weapon)?12:0)-injury*15);
            }
            if(state.money>=manager.Database.investigationCost&&unknownNames>0)Add(list,state,BossActionId.Investigate,12+Mathf.Min(32,unknownNames*5)+profile.opportunism*16+(state.trait==DemoTrait.Tracking||state.trait==DemoTrait.Informant?20:0)+(manager.CaseInvestigativeLeadId(state)>=-1?32:0)-late*16);
            if(known)
            {
                var relation=manager.GetRelationship(state.id,known.entityId);float affinity=relation==null?0:relation.affinity;int suspicion=relation==null?100:relation.suspicion;
                if(suspicion<62)AddPerceived(list,manager,self,state,BossActionId.Talk,18+profile.sociability*42+Mathf.Max(0,affinity)*.18f+(state.trait==DemoTrait.Thief?12:0)-suspicion*.45f,known);
                AddPerceived(list,manager,self,state,BossActionId.FollowKnownPerson,10+profile.opportunism*27+(state.trait==DemoTrait.Tracking?24:0)+pressure*9+suspicion*.28f,known);
                if(relation!=null&&!relation.allied&&affinity>-25&&relation.trust>=38&&suspicion<45)AddPerceived(list,manager,self,state,BossActionId.SeekCooperation,5+profile.sociability*25+profile.altruism*18+pressure*24+Mathf.Max(0,affinity)*.3f,known);
            }
            if(unknown)AddPerceived(list,manager,self,state,BossActionId.AskName,22+profile.sociability*32+(state.trait==DemoTrait.Tracking||state.trait==DemoTrait.Thief?13:0),unknown);
            if(ally)AddPerceived(list,manager,self,state,BossActionId.Talk,26+profile.altruism*24,ally);
            if(state.isRevenant&&state.revengeTargetId!=-99){var revenge=manager.CombatantById(state.revengeTargetId);if(revenge&&revenge.Alive)AddPerceived(list,manager,self,state,BossActionId.FollowKnownPerson,95,revenge);}
            var freshLead=(state.recentEvents??new List<AgentMemoryEvent>()).LastOrDefault(x=>x.eventType=="LEARNED_NAME"&&x.day==manager.Day&&manager.ClockMinutes-x.minute<25&&x.subjectId>=-1);
            if(freshLead!=null){var lead=manager.CombatantById(freshLead.subjectId);if(lead&&lead.Alive&&lead!=self&&manager.GetRelationship(state.id,lead.entityId)?.knowsName==true)AddPerceived(list,manager,self,state,BossActionId.FollowKnownPerson,95+profile.opportunism*15,lead);}
            Add(list,state,BossActionId.GoHome,5+late*62+injury*18+(state.trait==DemoTrait.Gatekeeper?10:0),-99,manager.HomeOf(state.id));
            Add(list,state,BossActionId.Wander,18+profile.unpredictability*28+(known?0:20)-late*12);
            return Pick(list,manager,state,pressure,health,true);
        }

        public static BossDecision ChooseNight(FullDemoManager manager, DemoCombatant self, BossRuntimeState state)
        {
            var profile=Profile(manager,state);float health=Health(state),injury=1-health,pressure=FatePressure(state);var target=manager.FindNightTarget(self,state);var ally=manager.FindAlliedCombatant(state.id);
            float nightUrgency=manager.Database.nightSeconds<=0?0:Mathf.Clamp01(1-manager.NightRemaining/manager.Database.nightSeconds);var list=new List<Candidate>();
            if(target)
            {
                var relation=manager.GetRelationship(state.id,target.entityId);float hostility=relation==null?0:Mathf.Clamp01(-relation.affinity/60f);
                Vector2 perceivedPosition;bool locatable=manager.CanPerceive(self,target);
                if(locatable)perceivedPosition=target.transform.position;
                else locatable=manager.TryGetLastKnownPosition(state,target.entityId,out perceivedPosition);
                float close=locatable?Mathf.InverseLerp(18,1,Vector2.Distance(self.transform.position,perceivedPosition)):0;
                AddPerceived(list,manager,self,state,BossActionId.Hunt,12+profile.aggression*58+pressure*47+profile.opportunism*18+hostility*24+close*10-injury*(38+profile.caution*38),target);
                AddPerceived(list,manager,self,state,BossActionId.FollowTarget,15+profile.opportunism*34+profile.caution*17+(state.trait==DemoTrait.Tracking?25:0)+pressure*16-injury*10,target);
                AddPerceived(list,manager,self,state,BossActionId.Flee,4+injury*(62+profile.survivalPriority*32)+profile.caution*25+(close*24)-pressure*14,target);
            }
            if(state.isRevenant&&state.revengeTargetId!=-99)
            {
                var revenge=manager.CombatantById(state.revengeTargetId);if(revenge&&revenge.Alive)AddPerceived(list,manager,self,state,BossActionId.Revenge,health<.25f?58:130,revenge);
            }
            if(ally)AddPerceived(list,manager,self,state,BossActionId.HelpAlly,12+profile.altruism*74+(manager.CanPerceive(self,ally)?Mathf.InverseLerp(100,20,ally.hp)*25:0)-injury*25,ally);
            Add(list,state,BossActionId.Hide,12+profile.caution*52+profile.survivalPriority*28+injury*62-pressure*34,-99,manager.HomeOf(state.id));
            Add(list,state,BossActionId.HealOrAvoidCombat,6+injury*100+profile.survivalPriority*22-pressure*18,-99,manager.HomeOf(state.id));
            Add(list,state,BossActionId.Patrol,18+profile.aggression*22+profile.sociability*12+nightUrgency*10-injury*32);
            Add(list,state,BossActionId.Ambush,20+profile.opportunism*45+pressure*28+profile.caution*10+(IsMelee(state.weapon)?10:0)-injury*25);
            Add(list,state,BossActionId.Observe,13+profile.caution*35+(state.trait==DemoTrait.Peeping?46:0)+(state.trait==DemoTrait.Informant?18:0)-pressure*15);
            Add(list,state,BossActionId.GoToKnownLocation,10+profile.unpredictability*22+(target?0:18));
            if(manager.CanPlaceMine(self))Add(list,state,BossActionId.PlaceMine,37+profile.opportunism*26+pressure*20);
            if(state.trait==DemoTrait.Gatekeeper)Add(list,state,BossActionId.Hide,30+profile.caution*48+injury*48-pressure*20,-99,manager.HomeOf(state.id));
            return Pick(list,manager,state,pressure,health,false);
        }

        static void AddPerceived(List<Candidate> list,FullDemoManager manager,DemoCombatant self,BossRuntimeState state,BossActionId action,float score,DemoCombatant target)
        {
            if(!target)return;
            Vector2 destination;
            if(manager.CanPerceive(self,target))destination=target.transform.position;
            else if(!manager.TryGetLastKnownPosition(state,target.entityId,out destination))return;
            Add(list,state,action,score,target.entityId,destination);
        }
        static void Add(List<Candidate> list,BossRuntimeState state,BossActionId action,float score)
        {Add(list,state,action,score,-99,Vector2.zero);}
        static void Add(List<Candidate> list,BossRuntimeState state,BossActionId action,float score,int targetId,Vector2 destination)
        {
            if(state.lastChosenAction==action&&action!=BossActionId.Hunt&&action!=BossActionId.Revenge&&action!=BossActionId.Flee)score-=Mathf.Min(38,state.repeatedActionCount*8);score-=state.consecutivePlanFailures*Mathf.Min(5,action==state.lastChosenAction?5:1);list.Add(new Candidate(action,score,targetId,destination));
        }
        static BossDecision Pick(List<Candidate> list,FullDemoManager manager,BossRuntimeState state,float pressure,float health,bool day)
        {
            if(list.Count==0)return new BossDecision(day?BossActionId.Wander:BossActionId.Hide,day?manager.RandomDayDestination(state):manager.HomeOf(state.id),-99,7);
            var profile=Profile(manager,state);foreach(var candidate in list)candidate.score+=UnityEngine.Random.Range(-5f,5f)*(.2f+profile.unpredictability);
            var best=list.OrderByDescending(x=>x.score).First();var rule=manager.Database.AgentAction(best.action);float min=rule==null?4:rule.minHoldSeconds,max=rule==null?12:rule.maxHoldSeconds;
            float commitment=Mathf.Clamp01(.38f+pressure*.26f+(1-health)*.1f+Mathf.InverseLerp(20,85,best.score)*.25f);float hold=Mathf.Lerp(min,max,commitment);
            return new BossDecision(best.action,best.destination,best.targetId,hold);
        }
        static PersonalityConfig Profile(FullDemoManager manager,BossRuntimeState state)
        {
            return manager.Database.personalities.FirstOrDefault(x=>x.personality==state.personality)??new PersonalityConfig{aggression=.5f,caution=.5f,sociability=.5f,altruism=.5f,opportunism=.5f,unpredictability=.2f,survivalPriority=.5f};
        }
        static DemoCombatant BestKnown(FullDemoManager manager,DemoCombatant self,BossRuntimeState state,bool allyOnly)
        {
            return manager.Relationships.Where(x=>x.observerId==state.id&&x.subjectId>=-1&&(x.knowsName||x.allied||x.revengeTarget)&&(!allyOnly||x.allied)).Select(x=>new{relation=x,target=manager.CombatantById(x.subjectId)}).Where(x=>x.target&&x.target.Alive&&x.target!=self&&
                (manager.CanPerceive(self,x.target)||manager.TryGetLastKnownPosition(state,x.target.entityId,out _))).OrderByDescending(x=>KnownScore(manager,self,state,x.relation,x.target,allyOnly)).Select(x=>x.target).FirstOrDefault();
        }
        static float KnownScore(FullDemoManager manager,DemoCombatant self,BossRuntimeState state,RelationshipState relation,DemoCombatant target,bool allyOnly)
        {
            float score=allyOnly?relation.affinity:-Mathf.Abs(relation.affinity-20);Vector2 knownPosition;
            if(manager.CanPerceive(self,target))knownPosition=target.transform.position;
            else if(!manager.TryGetLastKnownPosition(state,target.entityId,out knownPosition))return score-6;
            return score-Vector2.Distance(self.transform.position,knownPosition)*.35f;
        }
        static DemoCombatant BestUnknownVisible(FullDemoManager manager,DemoCombatant self,BossRuntimeState state)
        {
            return manager.Combatants.Where(x=>x&&x!=self&&x.Alive&&(x.isPlayer||x.entityId>=0)).Where(x=>{var r=manager.GetRelationship(state.id,x.entityId);return r!=null&&!r.knowsName&&r.suspicion<65&&manager.CanPerceive(self,x);}).OrderBy(x=>Vector2.Distance(self.transform.position,x.transform.position)).FirstOrDefault();
        }
        static int CheapestShop(FullDemoManager manager)
        {int weapon=manager.Database.weapons==null?9999:manager.Database.weapons.Min(x=>x.price);int item=manager.Database.items==null?9999:manager.Database.items.Min(x=>x.price);return Mathf.Min(weapon,item);}
        static bool IsRanged(DemoWeapon weapon)=>weapon==DemoWeapon.Pistol||weapon==DemoWeapon.Blowdart||weapon==DemoWeapon.Shotgun||weapon==DemoWeapon.Baton;
        static bool IsMelee(DemoWeapon weapon)=>!IsRanged(weapon)&&weapon!=DemoWeapon.Mine;
        static float Health(BossRuntimeState state)=>state.maxHp<=0?0:Mathf.Clamp01((float)state.hp/state.maxHp);
        static float FatePressure(BossRuntimeState state)=>Mathf.InverseLerp(75,-15,state.fate+state.nextFateChange);
    }
}
