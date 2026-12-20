using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BattleCity
{
    public sealed partial class FullDemoManager
    {
        static readonly string[] FootprintPatterns={"细横纹鞋底","方格鞋底","深沟工靴","圆点鞋底","平底旧鞋"};

        string FootprintPattern(int entityId)
        {
            int value=entityId==-1?Player.identitySkinIndex+11:entityId>=0&&entityId<Bosses.Length?Bosses[entityId].characterIndex*3+Bosses[entityId].skinIndex+7:-1;
            return value<0?null:FootprintPatterns[value%FootprintPatterns.Length];
        }

        void CaptureCaseTraces(MurderCaseState murder,DemoCombatant victim,DemoCombatant killer)
        {
            if(murder==null||!victim||murder.positionX>80)return;
            Vector2 scene=victim.transform.position;
            if(killer&&murder.lethalWeapon!=DemoWeapon.Mine.ToString())
            {
                Vector2 from=(Vector2)killer.transform.position-scene;
                if(from.sqrMagnitude>.1f&&from.sqrMagnitude<144f)
                    murder.attackDirection=Mathf.Abs(from.x)>Mathf.Abs(from.y)?from.x>0?"东侧":"西侧":from.y>0?"北侧":"南侧";
                if(from.magnitude<=2.5f)murder.primaryFootprint=FootprintPattern(murder.killerId);
            }
            var passerby=combatants.Where(x=>x&&x.gameObject.activeInHierarchy&&x.Alive&&x!=victim&&x!=killer&&
                    (x.isPlayer||x.entityId>=0)&&Vector2.Distance(x.transform.position,scene)<=3.5f)
                .OrderBy(x=>Vector2.Distance(x.transform.position,scene)).FirstOrDefault();
            if(passerby)
            {
                string other=FootprintPattern(passerby.isPlayer?-1:passerby.entityId);
                if(other!=murder.primaryFootprint)murder.incidentalFootprint=other;
            }
        }

        void CaptureCaseLedger(MurderCaseState murder)
        {
            if(murder==null)return;
            murder.purchaseLedger=worldEvents.Where(x=>x.eventType=="PURCHASE"&&x.day>=murder.day-2&&x.day<=murder.day&&
                    x.actorId>=-1&&!string.IsNullOrWhiteSpace(x.itemId)&&Enum.TryParse(x.itemId,out DemoWeapon _))
                .OrderByDescending(x=>x.day).ThenByDescending(x=>x.minute)
                .GroupBy(x=>x.actorId+":"+x.itemId).Select(x=>x.First()).Take(8)
                .Select(x=>new CaseLedgerEntry{day=x.day,minute=x.minute,weapon=x.itemId,
                    buyerAppearance=x.actorId==-1?Player.identityCode.Substring(0,1):
                        x.actorId<Bosses.Length?((char)('A'+Bosses[x.actorId].characterIndex)).ToString():null})
                .ToList();
        }

        void RecordCrimeSounds(MurderCaseState murder)
        {
            if(murder==null||murder.positionX>80)return;
            bool loud=murder.lethalWeapon==DemoWeapon.Pistol.ToString()||murder.lethalWeapon==DemoWeapon.Shotgun.ToString()||murder.lethalWeapon==DemoWeapon.Mine.ToString();
            float radius=loud?27f:11f;
            Vector2 scene=new Vector2(murder.positionX,murder.positionY);
            var listeners=Bosses.Where(x=>x.alive&&x.id!=murder.victimId&&x.id!=murder.killerId)
                .Select(x=>new{state=x,actor=CombatantById(x.id)})
                .Where(x=>x.actor&&x.actor.gameObject.activeInHierarchy&&Vector2.Distance(x.actor.transform.position,scene)<=radius&&
                    !(x.state.knowledge??new List<AgentKnowledgeRecord>()).Any(k=>k.caseId==murder.id&&(k.eventType=="WITNESSED_KILL"||k.eventType=="HOME_CRY")))
                .OrderBy(x=>Vector2.Distance(x.actor.transform.position,scene)).Take(4);
            foreach(var listener in listeners)
            {
                string heard=loud?"一声枪响或爆炸":"短促的惨叫和打斗声";
                string detail="我在"+AreaName(listener.actor.transform.position)+"听见"+heard+"，声音来自"+murder.sceneArea+"方向；没有看清动手的人。";
                var record=new AgentKnowledgeRecord{day=murder.day,minute=murder.deathMinute,phase=murder.deathPhase,caseId=murder.id,
                    subjectId=-99,eventType="CRIME_SOUND",location=murder.sceneArea,detail=detail,reliability=.62f};
                if(listener.state.knowledge==null)listener.state.knowledge=new List<AgentKnowledgeRecord>();
                listener.state.knowledge.Add(record);
                AddAgentMemory(listener.state,"CRIME_SOUND",-99,murder.sceneArea,detail);
            }
        }

        bool InspectCaseScene(MurderCaseState murder)
        {
            if(murder==null||!murder.discovered||murder.sceneInspected||!PlayerCombatant||
                Vector2.Distance(PlayerCombatant.transform.position,new Vector2(murder.positionX,murder.positionY))>4.5f)return false;
            EnsurePlayerInventoryModel();murder.sceneInspected=true;
            string detail="现场勘查："+(string.IsNullOrEmpty(murder.attackDirection)?"攻击方向无法判断":"伤痕指向来自"+murder.attackDirection+"的攻击")+"；"+
                (string.IsNullOrEmpty(murder.primaryFootprint)?"没有可辨认的主要鞋印":"附近有"+murder.primaryFootprint)+
                (string.IsNullOrEmpty(murder.incidentalFootprint)?"。":"，另有"+murder.incidentalFootprint+"；鞋印未必属于凶手。");
            Player.knowledge.Add(new AgentKnowledgeRecord{day=Day,minute=Mathf.RoundToInt(ClockMinutes),phase=Phase,caseId=murder.id,
                subjectId=-99,eventType="SCENE_TRACE",location=murder.sceneArea,detail=detail,itemId=murder.primaryFootprint,reliability=.85f});
            TrimObservedKnowledge(Player.knowledge);Show(detail,8);return true;
        }

        bool ReviewCaseLedger(MurderCaseState murder)
        {
            if(murder==null||!murder.discovered||murder.ledgerChecked||Phase!=DemoPhase.Day||!PlayerCombatant||
                Vector2.Distance(PlayerCombatant.transform.position,EntrancePosition(CityLocation.Shop))>4.5f)return false;
            EnsurePlayerInventoryModel();murder.ledgerChecked=true;
            if(murder.purchaseLedger==null)murder.purchaseLedger=new List<CaseLedgerEntry>();
            string detail=murder.purchaseLedger.Count==0?"近两天的商店登记没有可辨认的武器交易；旧武器、转手和漏登仍可能存在。":
                "查到近两天的武器交易登记。账簿只记外观和货品，不记真实姓名。";
            Player.knowledge.Add(new AgentKnowledgeRecord{day=Day,minute=Mathf.RoundToInt(ClockMinutes),phase=Phase,caseId=murder.id,
                subjectId=-99,eventType="SHOP_LEDGER",location="商店",detail=detail,reliability=.9f});
            TrimObservedKnowledge(Player.knowledge);Show(detail,8);return true;
        }

        void ObserveFootwear(BossRuntimeState suspect)
        {
            if(suspect==null||!PlayerCombatant||!CombatantById(suspect.id)||
                Vector2.Distance(PlayerCombatant.transform.position,CombatantById(suspect.id).transform.position)>Database.conversationRadius+1f)return;
            EnsurePlayerInventoryModel();
            if(Player.knowledge.Any(x=>x.eventType=="FOOTWEAR"&&x.subjectId==suspect.id))return;
            string pattern=FootprintPattern(suspect.id);
            Player.knowledge.Add(new AgentKnowledgeRecord{day=Day,minute=Mathf.RoundToInt(ClockMinutes),phase=Phase,
                subjectId=suspect.id,eventType="FOOTWEAR",location=AreaName(PlayerCombatant.transform.position),
                detail="近距离看见"+PlayerKnownEntityName(suspect.id)+"穿着"+pattern+"；同款鞋可能不止一人。",itemId=pattern,reliability=1f});
            TrimObservedKnowledge(Player.knowledge);Show("记下鞋底花纹："+pattern,5);
        }

        string PublicStatementKind(WitnessStatement statement)
        {
            if(statement==null)return "线索";
            switch(statement.sourceType)
            {
                case "AUTO_KILL":return statement.directWitness?"直接目击":"听见凶案";
                case "AUTO_HOME":return "住宅听觉";
                case "AUTO_SOUND":return "附近听觉";
                case "AUTO_SCENE":return "精确时段行踪";
                case "AUTO_ROUTE":case "AUTO_FRAME":return "宽时段行踪";
                case "AUTO_PURCHASE":return "购武目击";
                case "AUTO_ALIBI":case "AUTO_FALSE_ALIBI":return "不在场证词";
                case "AUTO_LOCATION":return "事后行踪";
                case "AUTO_RUMOR":return "未经核实的猜测";
                default:return "证词";
            }
        }

#if UNITY_EDITOR
        public bool DebugInspectCaseScene(int caseId)
        {
            return InspectCaseScene(murderCases.FirstOrDefault(x=>x.id==caseId));
        }
        public bool DebugReviewCaseLedger(int caseId)
        {
            var previousPhase=Phase;Phase=DemoPhase.Day;
            try{return ReviewCaseLedger(murderCases.FirstOrDefault(x=>x.id==caseId));}
            finally{Phase=previousPhase;}
        }
        public void DebugObserveFootwear(int suspectId){ObserveFootwear(BossState(suspectId));}
#endif
    }
}
