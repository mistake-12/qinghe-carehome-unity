using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BattleCity
{
    public sealed partial class FullDemoManager
    {
        sealed class AcceleratedPlan
        {
            public BossDecision decision;
            public float travelMinutesRemaining;
            public Vector2 start;
            public List<Vector2> route;
            public float routeLength;
            public float travelled;
            public bool destinationReachable;
        }

        readonly Dictionary<int,AcceleratedPlan> acceleratedPlans=new Dictionary<int,AcceleratedPlan>();
        float lastAcceleratedEnd=-999;
        int acceleratedMinutesToday;
        int acceleratedNpcActionsToday;

        public int AcceleratedMinutesToday=>acceleratedMinutesToday;
        public int AcceleratedNpcActionsToday=>acceleratedNpcActionsToday;

        void AdvanceDayTime(float minutes,string playerAction)
        {
            if(minutes<=0)return;
            if(tutorialMode){ClockMinutes=Mathf.Min(Database.dayEndHour*60,ClockMinutes+minutes);return;}
            if(Phase!=DemoPhase.Day)return;
            float start=ClockMinutes,end=Mathf.Min(Database.dayEndHour*60,start+minutes);if(end<=start)return;
            if(start>lastAcceleratedEnd+1f)acceleratedPlans.Clear();
            foreach(var ai in bossControllers.Where(x=>x&&x.state!=null&&x.state.alive))ai.StopForTransition(true);
            SimulateAcceleratedNpcTime(start,end);
            ClockMinutes=end;lastAcceleratedEnd=end;acceleratedMinutesToday+=Mathf.RoundToInt(end-start);
            foreach(var ai in bossControllers.Where(x=>x&&x.state!=null&&x.state.alive))ai.RequestReplan(AgentDecisionTrigger.ActionCompleted);
            if(!string.IsNullOrWhiteSpace(playerAction))AddAgentMemoryForNearbyWitnesses("TIME_SKIP",-1,playerAction);
        }

        void SimulateAcceleratedNpcTime(float start,float end)
        {
            var cursors=Bosses.Where(x=>x.alive&&!x.isZombie).ToDictionary(x=>x.id,x=>Mathf.Max(start,x.busyUntilGameMinute));
            PrimeAcceleratedSocialOpportunity(start,end,cursors);
            int safety=0;
            while(safety++<768)
            {
                int actorId=-1;float current=end+.001f;
                foreach(var pair in cursors)
                {
                    var scanState=BossState(pair.Key);if(scanState==null||!scanState.alive||scanState.isZombie)continue;float candidate=Mathf.Max(pair.Value,scanState.busyUntilGameMinute);
                    if(candidate<current-.001f||(Mathf.Abs(candidate-current)<.001f&&RotatedOrder(pair.Key)<RotatedOrder(actorId))){actorId=pair.Key;current=candidate;}
                }
                if(actorId<0||current>=end-.001f)break;
                var state=BossState(actorId);var actor=CombatantById(actorId);if(state==null||!actor){cursors[actorId]=end;continue;}
                ClockMinutes=current;
                if(TryUseBossHealingItem(state)){state.busyUntilGameMinute=Mathf.Max(state.busyUntilGameMinute,current+1);cursors[actorId]=state.busyUntilGameMinute;acceleratedNpcActionsToday++;continue;}
                if(!acceleratedPlans.TryGetValue(actorId,out var plan))
                {
                    var decision=ChooseAcceleratedDecision(actor,state);plan=BuildAcceleratedPlan(actor,state,decision);acceleratedPlans[actorId]=plan;
                    state.currentAction=decision.action;state.currentTargetId=decision.targetId;
                }
                float available=end-current;
                if(plan.travelMinutesRemaining>available+.001f)
                {
                    MovePartway(actor,plan,available/Mathf.Max(.01f,plan.travelMinutesRemaining));plan.travelMinutesRemaining-=available;cursors[actorId]=end;continue;
                }
                current+=plan.travelMinutesRemaining;plan.travelMinutesRemaining=0;
                if(IsSocialAction(plan.decision.action)&&plan.decision.targetId>=0)
                {
                    var targetState=BossState(plan.decision.targetId);float targetReady=targetState==null?end:Mathf.Max(cursors.TryGetValue(targetState.id,out var value)?value:start,targetState.busyUntilGameMinute);
                    if(targetReady>current+.001f){cursors[actorId]=Mathf.Min(end,targetReady);continue;}
                }
                ClockMinutes=current;CompleteAcceleratedAction(actor,state,plan,cursors);acceleratedPlans.Remove(actorId);cursors[actorId]=Mathf.Max(current,state.busyUntilGameMinute);
            }
            ClockMinutes=end;
            foreach(var state in Bosses.Where(x=>x.alive))
            {
                var actor=CombatantById(state.id);if(!actor)continue;state.positionX=actor.transform.position.x;state.positionY=actor.transform.position.y;
            }
        }

        void PrimeAcceleratedSocialOpportunity(float start,float end,Dictionary<int,float> cursors)
        {
            if(end-start<Database.conversationMinutes)return;
            float VisibleIntroductionDistance(BossRuntimeState source)
            {
                var actor=CombatantById(source.id);
                return Bosses.Where(other=>other.alive&&!other.isZombie&&other.id!=source.id&&other.busyUntilGameMinute<=start+1&&EligibleAcceleratedIntroduction(source.id,other.id)&&CanPerceive(actor,CombatantById(other.id)))
                    .Select(other=>Vector2.Distance(actor.transform.position,CombatantById(other.id).transform.position)).DefaultIfEmpty(float.MaxValue).Min();
            }
            var candidate=Bosses.Where(x=>x.alive&&!x.isZombie&&x.busyUntilGameMinute<=start+1&&!acceleratedPlans.ContainsKey(x.id))
                .Select(x=>new{state=x,distance=VisibleIntroductionDistance(x)}).Where(x=>x.distance<float.MaxValue)
                .OrderBy(x=>x.distance).ThenByDescending(x=>Database.personalities.FirstOrDefault(p=>p.personality==x.state.personality)?.sociability??.5f).FirstOrDefault();
            var initiator=candidate?.state;
            if(initiator==null)return;
            var actor=CombatantById(initiator.id);
            var target=Bosses.Where(x=>x.alive&&!x.isZombie&&x.id!=initiator.id&&x.busyUntilGameMinute<=start+1&&EligibleAcceleratedIntroduction(initiator.id,x.id)&&CanPerceive(actor,CombatantById(x.id)))
                .OrderBy(x=>Vector2.Distance(actor.transform.position,CombatantById(x.id).transform.position)).FirstOrDefault();if(target==null)return;
            var decision=BuildBossDecision(BossActionId.AskName,target.id,"",initiator,actor,AgentDecisionTuning.Default);initiator.currentAction=decision.action;initiator.currentTargetId=target.id;
            if(Vector2.Distance(actor.transform.position,CombatantById(target.id).transform.position)<=1.25f)
            {
                ClockMinutes=start;RecordWorldEvent("CONVERSATION",initiator.id,target.id,AreaName(actor.transform.position),"两名相遇的参与者停下交谈",false);
                ResolveBossDayAction(initiator,decision);acceleratedNpcActionsToday++;
                target.busyUntilGameMinute=Mathf.Max(target.busyUntilGameMinute,initiator.busyUntilGameMinute);
                cursors[initiator.id]=Mathf.Max(start,initiator.busyUntilGameMinute);cursors[target.id]=Mathf.Max(start,target.busyUntilGameMinute);
            }
            else acceleratedPlans[initiator.id]=BuildAcceleratedPlan(actor,initiator,decision);
        }

        bool EligibleAcceleratedIntroduction(int observerId,int targetId)
        {
            var forward=GetRelationship(observerId,targetId);
            var back=GetRelationship(targetId,observerId);
            return forward!=null&&back!=null&&!forward.knowsName&&forward.suspicion<55&&back.suspicion<55&&back.trust>=24;
        }

        int RotatedOrder(int id){if(id<0)return int.MaxValue;return (id+Day*7+acceleratedMinutesToday/5)%Mathf.Max(1,Bosses.Length);}

        BossDecision ChooseAcceleratedDecision(DemoCombatant actor,BossRuntimeState state)
        {
            var decision=ChooseBossDecision(actor,state);if(IsSocialAction(decision.action)&&decision.targetId==-1)return decision;
            var profile=Database.personalities.FirstOrDefault(x=>x.personality==state.personality);float sociability=profile==null?.5f:profile.sociability;
            bool flexible=decision.action==BossActionId.Wander||decision.action==BossActionId.GoHome||decision.action==BossActionId.Investigate||decision.action==BossActionId.FollowKnownPerson;
            if(!flexible||AcceleratedRoll(state.id,Mathf.FloorToInt(ClockMinutes/15f))>Mathf.Clamp01(.18f+sociability*.42f))return decision;
            var unknown=Bosses.Where(x=>x.alive&&x.id!=state.id).Select(x=>new{state=x,relation=GetRelationship(state.id,x.id)}).Where(x=>x.relation!=null&&!x.relation.knowsName&&x.relation.suspicion<58&&CanPerceive(actor,CombatantById(x.state.id))).OrderBy(x=>(x.state.id+state.id+Day)%Bosses.Length).FirstOrDefault();
            if(unknown!=null)return BuildBossDecision(BossActionId.AskName,unknown.state.id,"",state,actor,decision.tuning);
            var possibleAlly=Bosses.Where(x=>x.alive&&x.id!=state.id).Select(x=>new{state=x,relation=GetRelationship(state.id,x.id)}).Where(x=>x.relation!=null&&x.relation.knowsName&&!x.relation.allied&&x.relation.trust>=38&&x.relation.suspicion<45&&
                (CanPerceive(actor,CombatantById(x.state.id))||TryGetLastKnownPosition(state,x.state.id,out _))).OrderByDescending(x=>x.relation.trust+x.relation.affinity).FirstOrDefault();
            if(possibleAlly!=null&&AcceleratedRoll(state.id,Mathf.FloorToInt(ClockMinutes/15f)+31)<sociability*.45f)return BuildBossDecision(BossActionId.SeekCooperation,possibleAlly.state.id,"",state,actor,decision.tuning);
            return decision;
        }

        float AcceleratedRoll(int actorId,int timeBucket)
        {
            unchecked{uint value=(uint)(seed^actorId*73856093^timeBucket*19349663^Day*83492791);value^=value<<13;value^=value>>17;value^=value<<5;return (value%10000)/10000f;}
        }

        AcceleratedPlan BuildAcceleratedPlan(DemoCombatant actor,BossRuntimeState state,BossDecision decision)
        {
            Vector2 start=actor.transform.position,destination=FindOpen(ClampToCity(decision.destination)),delta=destination-start;
            var route=delta.sqrMagnitude<.01f||!Physics2D.CircleCast(start,.31f,delta.normalized,delta.magnitude,1<<8).collider?
                new List<Vector2>{destination}:FindPath(start,destination);
            float length=0;Vector2 previous=start;foreach(var point in route){length+=Vector2.Distance(previous,point);previous=point;}
            bool reachable=route.Count>0&&Vector2.Distance(previous,destination)<.75f;
            float speed=Mathf.Max(.5f,Database.enemyMoveSpeed*state.agility);float minutes=length/speed*Database.gameMinutesPerRealSecond*1.15f;
            return new AcceleratedPlan{decision=decision,start=start,route=route,routeLength=length,travelMinutesRemaining=Mathf.Max(1f,minutes),destinationReachable=reachable};
        }

        void CompleteAcceleratedAction(DemoCombatant actor,BossRuntimeState state,AcceleratedPlan plan,Dictionary<int,float> cursors)
        {
            var decision=plan.decision;var target=CombatantById(decision.targetId);
            MovePartway(actor,plan,1);state.positionX=actor.transform.position.x;state.positionY=actor.transform.position.y;
            if(!plan.destinationReachable)
            {
                state.busyUntilGameMinute=Mathf.Max(state.busyUntilGameMinute,ClockMinutes+1);
                state.consecutivePlanFailures=Mathf.Min(99,state.consecutivePlanFailures+1);
                AddAgentMemory(state,"PLAN_BLOCKED",decision.targetId,AreaName(actor.transform.position),"前往计划地点的道路不通，需要重新选择行动。");
                acceleratedNpcActionsToday++;return;
            }
            var actionRule=Database.AgentAction(decision.action);
            if(!IsSocialAction(decision.action)&&actionRule!=null&&!AgentContextBuilder.IsActionCurrentlyAvailable(this,actor,state,actionRule))
            {
                state.busyUntilGameMinute=Mathf.Max(state.busyUntilGameMinute,ClockMinutes+1);
                state.consecutivePlanFailures=Mathf.Min(99,state.consecutivePlanFailures+1);
                AddAgentMemory(state,"PLAN_BLOCKED",decision.targetId,AreaName(actor.transform.position),"途中情况发生变化，原计划已经不可执行，需要重新选择行动。");
                acceleratedNpcActionsToday++;return;
            }
            if(IsSocialAction(decision.action)&&decision.targetId==-1)
            {
                state.busyUntilGameMinute=Mathf.Max(state.busyUntilGameMinute,ClockMinutes+Database.conversationMinutes*.35f);AddAgentMemory(state,"MISSED_PLAYER_CONTACT",-1,AreaName(actor.transform.position),"我在玩家忙碌期间试图接触他，但没有替他作出回应。");RecordWorldEvent("APPROACH_PLAYER",state.id,-1,AreaName(actor.transform.position),"试图接近正在忙碌的玩家",false);acceleratedNpcActionsToday++;return;
            }
            if(IsSocialAction(decision.action)&&decision.targetId>=0)
            {
                if(!target||!target.Alive||Vector2.Distance(actor.transform.position,target.transform.position)>1.25f||Physics2D.Linecast(actor.transform.position,target.transform.position,1<<8).collider)
                {
                    state.busyUntilGameMinute=Mathf.Max(state.busyUntilGameMinute,ClockMinutes+1);
                    state.consecutivePlanFailures=Mathf.Min(99,state.consecutivePlanFailures+1);
                    AddAgentMemory(state,"MISSED_CONTACT",decision.targetId,AreaName(actor.transform.position),"按已知地点寻找对方，但到达后没有遇见，需要重新判断去向。");
                    acceleratedNpcActionsToday++;return;
                }
                actor.SetFacing((Vector2)target.transform.position-(Vector2)actor.transform.position);
                RecordWorldEvent("CONVERSATION",state.id,target.entityId,AreaName(actor.transform.position),"两名参与者停下交谈",false);
            }
            ResolveBossDayAction(state,decision);state.consecutivePlanFailures=0;acceleratedNpcActionsToday++;
            if(IsSocialAction(decision.action)&&target&&target.entityId>=0)
            {
                var targetState=BossState(target.entityId);if(targetState!=null){targetState.busyUntilGameMinute=Mathf.Max(targetState.busyUntilGameMinute,state.busyUntilGameMinute);cursors[targetState.id]=Mathf.Max(cursors.TryGetValue(targetState.id,out var value)?value:ClockMinutes,targetState.busyUntilGameMinute);targetState.positionX=target.transform.position.x;targetState.positionY=target.transform.position.y;}
            }
        }

        static bool IsSocialAction(BossActionId action)=>action==BossActionId.Talk||action==BossActionId.FindKnownPerson||action==BossActionId.AskName||action==BossActionId.SeekCooperation;

        static void MovePartway(DemoCombatant actor,AcceleratedPlan plan,float fraction)
        {
            if(!actor||plan==null||plan.route==null||plan.route.Count==0)return;
            plan.travelled=Mathf.Min(plan.routeLength,plan.travelled+Mathf.Clamp01(fraction)*(plan.routeLength-plan.travelled));
            float remaining=plan.travelled;Vector2 previous=plan.start;
            foreach(var point in plan.route)
            {
                float segment=Vector2.Distance(previous,point);
                if(remaining<=segment){Place(actor,segment<.001f?point:Vector2.Lerp(previous,point,remaining/segment));return;}
                remaining-=segment;previous=point;
            }
            Place(actor,plan.route[plan.route.Count-1]);
        }

        void AddAgentMemoryForNearbyWitnesses(string eventType,int subjectId,string text)
        {
            if(!PlayerCombatant)return;foreach(var state in Bosses.Where(x=>x.alive))
            {
                var observer=CombatantById(state.id);if(observer&&CanPerceive(observer,PlayerCombatant))AddAgentMemory(state,eventType,subjectId,AreaName(PlayerCombatant.transform.position),text);
            }
        }

        void FinalizeAcceleratedDay()
        {
            acceleratedPlans.Clear();lastAcceleratedEnd=-999;
        }

        void ResetAcceleratedDayCounters()
        {
            acceleratedPlans.Clear();lastAcceleratedEnd=-999;acceleratedMinutesToday=0;acceleratedNpcActionsToday=0;
        }

#if UNITY_EDITOR
        public void DebugAdvanceDayTime(int minutes){AdvanceDayTime(minutes,"玩家执行测试耗时行为");}
        public int DebugAcceleratedConversationCount=>worldEvents.Count(x=>x.eventType=="CONVERSATION");
#endif
    }
}
