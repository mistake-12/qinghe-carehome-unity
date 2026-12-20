using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BattleCity
{
    public sealed class DemoBossController : MonoBehaviour
    {
        public FullDemoManager manager;
        public DemoCombatant combatant;
        public BossRuntimeState state;
        public Vector2 home;
        public bool IsPreparing { get; private set; }
        public int PreparationSequence { get; private set; }
        public BossActionId CurrentAction => hasDecision?decision.action:BossActionId.Wander;

        BossDecision decision;
        bool hasDecision;
        float decideAt;
        float repathAt;
        Vector2 lastPathGoal;
        List<Vector2> path = new List<Vector2>();
        int waypoint;
        Coroutine attackRoutine;
        GameObject warning;
        Vector2 lungeVelocity;
        float lungeUntil;
        Vector2 progressPosition;
        float progressAt;
        int consecutiveStalls;
        int trackedId=-99;
        Vector2 lastSeenPosition, lastSeenVelocity;
        float lastSeenAt=-999, recoveryUntil, retreatUntil;
        float nextValidityCheck;
        float nextConsumableAt;
        bool hasSightMemory;
        bool IsEngagement => decision.action==BossActionId.Hunt||decision.action==BossActionId.Revenge;
        AgentDecisionTrigger nextTrigger = AgentDecisionTrigger.InitialPlan;

        void Update()
        {
            if (!manager || !manager.GameplayActive || !combatant || !combatant.Alive || combatant.IsStunned || manager.Phase == DemoPhase.GameOver || manager.Phase == DemoPhase.Complete) { StopMoving(); return; }
            if(manager.DecisionTransitionLoading){StopMoving();return;}
            if(Time.time<lungeUntil){combatant.GetComponent<Rigidbody2D>().velocity=lungeVelocity;return;}
            state.positionX=transform.position.x;state.positionY=transform.position.y;
            if (IsPreparing) { StopMoving(); return; }
            if(Time.time<recoveryUntil){StopMoving();return;}
            if(Time.time>=nextConsumableAt&&manager.TryUseBossHealingItem(state)){nextConsumableAt=Time.time+2f;StopMoving();return;}
            if(manager.TryBeginStreetEncounter(this)){StopMoving();return;}
            if(hasDecision&&Time.time>=nextValidityCheck)
            {
                nextValidityCheck=Time.time+.5f;
                var rule=manager.Database.AgentAction(decision.action);
                if(rule!=null&&!AgentContextBuilder.IsActionCurrentlyAvailable(manager,combatant,state,rule))RequestReplan(AgentDecisionTrigger.PlanFailed);
                else if(rule!=null&&rule.requiresTarget)
                {
                    var currentTarget=manager.CombatantById(decision.targetId);var relation=manager.GetRelationship(state.id,decision.targetId);
                    if(!currentTarget||!currentTarget.Alive||(rule.targetMustBeAlly&&(relation==null||!relation.allied))||
                        (rule.targetMustBeRevenge&&state.revengeTargetId!=decision.targetId))RequestReplan(AgentDecisionTrigger.PlanFailed);
                }
            }
            var engagedTarget=hasDecision&&IsEngagement?manager.CombatantById(decision.targetId):null;
            bool committedCombat=engagedTarget&&engagedTarget.Alive&&manager.CanPerceive(combatant,engagedTarget)&&state.hp>=state.maxHp*.24f;
            if(hasDecision&&manager.HasReadyLlmDecision(state.id)&&!committedCombat)ChooseDecision();
            if(manager.Phase==DemoPhase.Day&&!state.isZombie)
            {
                if(manager.ClockMinutes<state.busyUntilGameMinute){StopMoving();return;}
                var zombie=manager.FindNearbyZombie(combatant,7);
                if(zombie){decision=new BossDecision(BossActionId.Hunt,zombie.transform.position,zombie.entityId,3);hasDecision=true;decideAt=Time.time+3;state.currentAction=decision.action;state.currentTargetId=decision.targetId;RunNightDecision();return;}
            }
            if(hasDecision&&IsEngagement&&state.hp<state.maxHp*.24f&&!state.isZombie)
            {
                Vector2 threat=hasSightMemory?lastSeenPosition:decision.destination;
                Vector2 away=(Vector2)transform.position-threat;if(away.sqrMagnitude<.01f)away=-combatant.facing;
                decision.destination=manager.ClampToCity((Vector2)transform.position+away.normalized*7);
                decision.action=BossActionId.Flee;state.currentAction=decision.action;retreatUntil=Time.time+5;decideAt=retreatUntil;
                state.lastDecisionReason="生命危急，持续撤离当前威胁。";
            }
            if (!hasDecision || (Time.time >= decideAt&&!IsEngagement)) ChooseDecision();
            if (manager.Phase == DemoPhase.Day && !state.isZombie && decision.action!=BossActionId.Hunt) RunDayDecision(); else RunNightDecision();
        }

        void ChooseDecision()
        {
            BossDecision proposed;
            AgentDecisionProposal llm;
            if(manager.TryConsumeLlmDecision(state.id,out llm))
            {
                proposed=manager.ValidateAgentDecision(combatant,state,llm);
            }
            else
            {
                proposed=manager.ChooseBossDecision(combatant,state);
                state.lastDecisionSource=state.lastProviderStatus.StartsWith("LLM 失败")?"Local fallback":"Local";
                if(string.IsNullOrWhiteSpace(state.lastDecisionReason)||state.lastDecisionReason=="尚未规划")state.lastDecisionReason="等待 LLM 时由本地规划器保证角色持续行动。";
                state.lastDecisionTarget=proposed.targetId==-99?manager.AreaName(proposed.destination):manager.DebugEntityName(proposed.targetId);
                state.lastDecisionParameters=(proposed.tuning??AgentDecisionTuning.Default).DebugSummary;
                manager.RequestLlmDecision(combatant,state,nextTrigger);
            }
            decision=manager.ValidateDecision(combatant,state,proposed);hasDecision=true;decideAt=Time.time+Mathf.Max(2,decision.holdSeconds);
            if(trackedId!=decision.targetId){trackedId=decision.targetId;hasSightMemory=false;lastSeenVelocity=Vector2.zero;}
            if(decision.action==BossActionId.Flee)retreatUntil=Time.time+5;
            state.currentAction=decision.action;state.currentTargetId=decision.targetId;path.Clear();waypoint=0;repathAt=0;progressPosition=transform.position;progressAt=Time.time;consecutiveStalls=0;
            nextTrigger=AgentDecisionTrigger.ActionCompleted;
        }

        void RunDayDecision()
        {
            Vector2 goal=DynamicGoal(decision);
            if(Vector2.Distance(transform.position,goal)<.85f)
            {
                if(decision.targetId!=-99){var socialTarget=manager.CombatantById(decision.targetId);if(socialTarget&&Vector2.Distance(transform.position,socialTarget.transform.position)<1.25f)combatant.SetFacing((Vector2)socialTarget.transform.position-(Vector2)transform.position);bool needsConversation=decision.action==BossActionId.Talk||decision.action==BossActionId.FindKnownPerson||decision.action==BossActionId.AskName||decision.action==BossActionId.SeekCooperation;var otherState=decision.targetId>=0?manager.BossState(decision.targetId):null;if(!manager.CanPerceive(combatant,socialTarget)||needsConversation&&(socialTarget==null||Vector2.Distance(transform.position,socialTarget.transform.position)>1.25f||otherState!=null&&otherState.busyUntilGameMinute>manager.ClockMinutes)){StopMoving();RequestReplan(AgentDecisionTrigger.ReachedDestination);return;}}
                StopMoving();nextTrigger=AgentDecisionTrigger.ActionCompleted;manager.ResolveBossDayAction(state,decision);state.consecutivePlanFailures=0;hasDecision=false;decideAt=Time.time+Random.Range(.65f,1.45f);return;
            }
            Move(goal,DecisionMoveSpeed(.58f));manager.ReportBossArea(state,manager.AreaName(transform.position));
        }

        void RunNightDecision()
        {
            if(decision.action==BossActionId.PlaceMine)
            {
                if(Vector2.Distance(transform.position,decision.destination)>=.8f)Move(decision.destination,DecisionMoveSpeed(.72f));
                else {StopMoving();if(Time.time-combatant.LastAttackTime>=manager.Database.Weapon(state.weapon).cooldown){manager.PerformAttack(combatant,combatant.facing);hasDecision=false;}}
                return;
            }
            if(decision.action==BossActionId.HideAtHome||decision.action==BossActionId.Hide||decision.action==BossActionId.Ambush||decision.action==BossActionId.Patrol||decision.action==BossActionId.Observe||decision.action==BossActionId.GoToKnownLocation||decision.action==BossActionId.HealOrAvoidCombat||decision.action==BossActionId.WatchFight)
            {if(Vector2.Distance(transform.position,decision.destination)>.7f)Move(decision.destination,DecisionMoveSpeed(.72f));else StopMoving();return;}
            var target=manager.CombatantById(decision.targetId);
            bool visible=target&&target.Alive&&manager.CanPerceive(combatant,target);
            if(visible)
            {
                Vector2 observed=target.transform.position;float elapsed=Time.time-lastSeenAt;
                if(hasSightMemory&&elapsed>.001f)lastSeenVelocity=Vector2.ClampMagnitude((observed-lastSeenPosition)/elapsed,6);
                else lastSeenVelocity=Vector2.zero;
                lastSeenPosition=observed;lastSeenAt=Time.time;hasSightMemory=true;decision.destination=observed;
            }
            // Retreat uses remembered threat position even after turning away from it.
            if(decision.action==BossActionId.Flee)
            {
                if(!hasSightMemory)
                {
                    if(Time.time>=retreatUntil||Vector2.Distance(transform.position,decision.destination)<.7f){StopMoving();hasDecision=false;return;}
                    Move(decision.destination,DecisionMoveSpeed(1));return;
                }
                Vector2 threat=lastSeenPosition;
                Vector2 away=(Vector2)transform.position-threat;if(away.sqrMagnitude<.01f)away=-combatant.facing;
                if(Time.time>=retreatUntil&&(!visible||away.magnitude>9)){StopMoving();hasDecision=false;return;}
                Move(manager.ClampToCity((Vector2)transform.position+away.normalized*7),DecisionMoveSpeed(1));return;
            }
            if(target&&!visible)
            {
                // Extrapolate only the observed movement, never the hidden target's transform.
                float lostFor=Time.time-lastSeenAt;
                if(hasSightMemory&&lostFor<8)
                {
                    Vector2 predicted=manager.ClampToCity(lastSeenPosition+lastSeenVelocity*Mathf.Min(1.1f,lostFor));
                    if(Vector2.Distance(transform.position,predicted)>.65f)Move(predicted,DecisionMoveSpeed(.95f));
                    else {StopMoving();combatant.SetFacing(Quaternion.Euler(0,0,Mathf.Sin(lostFor*3)*65)*(lastSeenVelocity.sqrMagnitude>.1f?(Vector3)lastSeenVelocity.normalized:Vector3.up));}
                    state.lastDecisionReason="沿最后目击位置和离开方向追踪；丢失 "+lostFor.ToString("0.0")+" 秒。";
                }
                else if(!hasSightMemory&&Time.time<decideAt&&Vector2.Distance(transform.position,decision.destination)>.75f)Move(decision.destination,DecisionMoveSpeed(.88f));
                else {StopMoving();hasSightMemory=false;RequestReplan(AgentDecisionTrigger.ReachedDestination);}
                return;
            }
            if(decision.action==BossActionId.HelpAlly&&target&&target.Alive)
            {
                if(Vector2.Distance(transform.position,target.transform.position)>3){Move(target.transform.position,DecisionMoveSpeed(1));return;}
                var threat=manager.FindThreatTo(target,combatant);if(!threat){StopMoving();return;}target=threat;
            }
            if(!target||!target.Alive||((decision.action==BossActionId.Hunt||decision.action==BossActionId.Revenge||decision.action==BossActionId.HelpAlly)&&!manager.CanDamage(combatant,target))){RequestReplan(AgentDecisionTrigger.PlanFailed);return;}
            Vector2 delta=target.transform.position-transform.position;
            var tuning=decision.tuning??AgentDecisionTuning.Default;
            if(decision.action==BossActionId.FollowTarget)
            {
                float followDistance=Mathf.Lerp(5.5f,2.4f,tuning.riskTolerance);if(tuning.approach=="CAUTIOUS")followDistance+=1.2f;else if(tuning.approach=="BOLD")followDistance-=.5f;
                if(delta.magnitude>followDistance)Move(target.transform.position,DecisionMoveSpeed(.82f));else StopMoving();return;
            }
            var config=manager.Database.Weapon(state.weapon);bool ranged=state.weapon==DemoWeapon.Pistol||state.weapon==DemoWeapon.Blowdart||state.weapon==DemoWeapon.Shotgun||state.weapon==DemoWeapon.Baton;
            float rangeFactor=ranged?Mathf.Lerp(.9f,.58f,tuning.riskTolerance):Mathf.Lerp(.88f,.7f,tuning.riskTolerance);if(tuning.approach=="CAUTIOUS")rangeFactor+=.06f;else if(tuning.approach=="BOLD")rangeFactor-=.05f;float desired=(combatant.armed?config.range:.82f)*Mathf.Clamp(rangeFactor,.52f,.96f);
            if(ranged&&combatant.armed&&delta.magnitude<desired*.5f&&Time.time-combatant.LastAttackTime<config.cooldown)
            {Move(manager.ClampToCity((Vector2)transform.position-delta.normalized*1.5f),DecisionMoveSpeed(.65f));combatant.SetFacing(delta);return;}
            if(delta.magnitude>desired)Move(target.transform.position,DecisionMoveSpeed(1));
            else
            {
                StopMoving();
                if(manager.IsLiveCombat(combatant,target)&&Time.time-combatant.LastAttackTime>=config.cooldown)attackRoutine=StartCoroutine(PrepareAttack(target,config));
            }
        }

        float DecisionMoveSpeed(float actionScale)
        {
            var tuning=decision.tuning??AgentDecisionTuning.Default;return state.agility*manager.Database.enemyMoveSpeed*actionScale*Mathf.Lerp(.82f,1.15f,tuning.urgency);
        }

        Vector2 DynamicGoal(BossDecision value)
        {
            var target=manager.CombatantById(value.targetId);return target&&target.Alive&&manager.CanPerceive(combatant,target)?manager.KnownTargetDestination(combatant,state,target):value.destination;
        }

        IEnumerator PrepareAttack(DemoCombatant target,WeaponConfig config)
        {
            IsPreparing=true;PreparationSequence=0;StopMoving();
            Vector2 locked=((Vector2)target.transform.position-(Vector2)transform.position).normalized;
            combatant.facing=locked;warning=manager.CreateWarning(transform.position,locked,config);
            float frameTime=Mathf.Max(.03f,config.enemyPrepare/3f);
            for(int i=0;i<3;i++){PreparationSequence|=1<<i;combatant.ShowPreparation(i,locked);yield return new WaitForSeconds(frameTime);}
            if(combatant.Alive&&(manager.Phase==DemoPhase.Night||manager.IsZombie(combatant)||manager.IsZombie(target))&&target&&target.Alive)manager.PerformAttack(combatant,locked);
            if(warning)Destroy(warning);combatant.SetFacing(locked);IsPreparing=false;attackRoutine=null;state.consecutivePlanFailures=0;recoveryUntil=Time.time+.2f;nextTrigger=AgentDecisionTrigger.CombatEnded;
        }

        void Move(Vector2 point,float speed)
        {
            var body=combatant.GetComponent<Rigidbody2D>();
            if(progressAt<=0){progressAt=Time.time;progressPosition=body.position;}
            if(Vector2.Distance(body.position,progressPosition)>.24f){progressPosition=body.position;progressAt=Time.time;consecutiveStalls=0;}
            else if(Time.time-progressAt>1.35f)
            {
                progressPosition=body.position;progressAt=Time.time;consecutiveStalls++;path.Clear();waypoint=0;repathAt=0;
                if(consecutiveStalls>=2){StopMoving();RequestReplan(AgentDecisionTrigger.PlanFailed);return;}
            }
            if(Time.time>=repathAt||Vector2.Distance(point,lastPathGoal)>1.25f||path.Count==0)
            {path=manager.FindPath(body.position,point);waypoint=0;lastPathGoal=point;repathAt=Time.time+.75f;}
            while(waypoint<path.Count&&Vector2.Distance(body.position,path[waypoint])<.35f)waypoint++;
            if((path.Count==0||waypoint>=path.Count)&&Vector2.Distance(body.position,point)>.7f)
            {StopMoving();RequestReplan(AgentDecisionTrigger.PlanFailed);return;}
            Vector2 next=waypoint<path.Count?path[waypoint]:point;Vector2 direction=(next-body.position).normalized;
            if(Physics2D.CircleCast(body.position,.3f,direction,.45f,1<<8).collider)
            {repathAt=0;Vector2 side=new Vector2(-direction.y,direction.x);if(Physics2D.CircleCast(body.position,.3f,side,.45f,1<<8).collider)side=-side;direction=side;}
            body.velocity=direction*speed;if(direction.sqrMagnitude>.01f)combatant.SetFacing(direction);
        }
        void StopMoving(){if(combatant){var body=combatant.GetComponent<Rigidbody2D>();if(body)body.velocity=Vector2.zero;}}
        public void BeginLunge(Vector2 direction,float distance,float duration)
        {
            duration=Mathf.Max(.02f,duration);lungeVelocity=direction.normalized*(distance/duration);lungeUntil=Time.time+duration;
        }
        public void StopForTransition(bool preserveFacing=false)
        {
            if(attackRoutine!=null)StopCoroutine(attackRoutine);attackRoutine=null;IsPreparing=false;hasDecision=false;lungeUntil=0;path.Clear();progressAt=0;consecutiveStalls=0;
            hasSightMemory=false;trackedId=-99;recoveryUntil=0;retreatUntil=0;
            if(warning)Destroy(warning);StopMoving();if(!preserveFacing)combatant.SetFacing(Vector2.down);
        }
        public void RequestReplan(AgentDecisionTrigger trigger,int triggeringEntityId=-99)
        {
            if(hasDecision&&IsEngagement&&(trigger==AgentDecisionTrigger.Attacked||trigger==AgentDecisionTrigger.SeriousInjury)&&
                (triggeringEntityId==-99||decision.targetId==triggeringEntityId))return;
            if(trigger==AgentDecisionTrigger.ActionCompleted&&nextTrigger==AgentDecisionTrigger.LearnedName)trigger=nextTrigger;
            if(state!=null)
            {
                if(trigger==AgentDecisionTrigger.PlanFailed)state.consecutivePlanFailures=Mathf.Min(99,state.consecutivePlanFailures+1);
                if(manager)manager.InvalidateLlmDecision(state);
            }
            nextTrigger=trigger;hasDecision=false;decideAt=0;
        }
#if UNITY_EDITOR
        public void DebugPrepareAttack(DemoCombatant target)
        {
            if(attackRoutine!=null)StopCoroutine(attackRoutine);attackRoutine=StartCoroutine(PrepareAttack(target,manager.Database.Weapon(state.weapon)));
        }
        public void DebugSetDecision(BossActionId action,DemoCombatant target)
        {
            decision=new BossDecision(action,target?target.transform.position:transform.position,target?target.entityId:-99,10);hasDecision=true;decideAt=Time.time+10;state.currentAction=action;state.currentTargetId=target?target.entityId:-99;
        }
#endif
    }
}
