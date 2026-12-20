using System.Linq;
using UnityEngine;

namespace BattleCity
{
    public sealed partial class FullDemoManager
    {
        enum TutorialStep
        {
            Basics,LeaveHome,Work,Shop,FateRule,TalkWorker,Dialogue,KillWrong,LootWrong,
            KillWitness,LootWitness,ReadFirstJournal,SearchHome,Mortuary,WitnessEscape,
            ReadNewEvidence,FinalVote,Finished
        }

        bool tutorialMode;
        TutorialStep tutorialStep;
        string tutorialText="";
        Vector2 tutorialStartPosition;
        float tutorialStepStarted;
        bool tutorialMoved;
        bool tutorialOpenedInventory;
        bool tutorialWitnessesSpawned;

        void BeginTutorial()
        {
            tutorialMode=true;gameStarted=true;transitionLoading=false;Time.timeScale=1;Phase=DemoPhase.Day;Day=1;ClockMinutes=Database.dayStartHour*60;NightRemaining=Database.nightSeconds;panel=Panel.None;
            RemovePlayerJobBonus(Player.job);Player.job=DemoJob.OfficeWorker;ApplyPlayerJobBonus();Player.trait=DemoTrait.Tracking;Player.money=220;Player.fate=60;Player.nextFateChange=-34;Player.hp=Player.maxHp;Player.hasWeapon=false;Player.weapon=DemoWeapon.Dagger;PlayerCombatant.weapon=DemoWeapon.Dagger;PlayerCombatant.armed=false;
            EnsurePlayerInventoryModel();Player.inventory.Clear();Player.ownedItems.Clear();Player.homeKeys.Clear();Player.knowledge.Clear();Player.quickSlots=new string[6];AddOwnedItem("武器:吹箭");AddOwnedItem("止痛剂");
            foreach(var ai in bossControllers){ai.StopForTransition();ai.enabled=false;ai.combatant.gameObject.SetActive(false);}foreach(var actor in worldActors)actor.gameObject.SetActive(false);
            SetTutorialBoss(0,4,0,"刘二",DemoJob.ConstructionWorker);SetTutorialBoss(1,4,2,"周全",DemoJob.ConstructionWorker);SetTutorialBoss(2,8,1,"孙毅",DemoJob.SecurityGuard);
            activeHomeOwnerId=-1;RebuildHomeInterior(0);EnterHomeInterior(true);tutorialStartPosition=PlayerCombatant.transform.position;tutorialMoved=false;tutorialOpenedInventory=false;tutorialWitnessesSpawned=false;
            SetTutorialStep(TutorialStep.Basics,"教程时间已经暂停。用 WASD 移动；按 I 打开背包，在物品页把吹箭和止痛剂放入快捷栏，再按对应数字装备吹箭。方向键用于向四个方向攻击。");
        }

        void SetTutorialBoss(int id,int character,int skin,string name,DemoJob job)
        {
            var state=BossState(id);var fighter=CombatantById(id);if(state==null||!fighter)return;state.characterIndex=character;state.skinIndex=skin;state.displayName=name;state.job=job;state.alive=true;state.hp=24;state.maxHp=Mathf.Max(24,state.maxHp);state.weapon=DemoWeapon.Dagger;state.hasWeapon=false;state.mask="无";fighter.hp=state.hp;fighter.maxHp=state.maxHp;fighter.weapon=DemoWeapon.Dagger;fighter.armed=false;if(characterCatalog)fighter.SetLook(characterCatalog.Find(character,skin));
        }

        void SetTutorialStep(TutorialStep step,string text)
        {
            tutorialStep=step;tutorialText=text;tutorialStepStarted=Time.unscaledTime;panel=Panel.None;
        }

        void UpdateTutorialMode()
        {
            if(Phase==DemoPhase.GameOver||tutorialStep==TutorialStep.Finished)return;
            if(panel==Panel.Inventory)tutorialOpenedInventory=true;
            if(Vector2.Distance(PlayerCombatant.transform.position,tutorialStartPosition)>.8f)tutorialMoved=true;
            if(tutorialStep==TutorialStep.Basics)
            {
                bool slotted=Player.quickSlots.Any(x=>x=="武器:吹箭")&&Player.quickSlots.Any(x=>x=="止痛剂");bool equipped=PlayerCombatant.armed&&Player.weapon==DemoWeapon.Blowdart;
                if(tutorialMoved&&tutorialOpenedInventory&&slotted&&equipped)SetTutorialStep(TutorialStep.LeaveHome,"很好。现在向下跨过门槛离开家。进入城区后，地图会标出你的工作地点。");
            }
            else if(tutorialStep==TutorialStep.LeaveHome&&!inHomeInterior)SetTutorialStep(TutorialStep.Work,"你是办公室职员。前往高光标记的办公楼，按 E 互动并完成一次本职工作。教程中游戏内时间不会流逝。");
            else if(tutorialStep==TutorialStep.Shop&&selectedEntrance&&selectedEntrance.location==CityLocation.Shop&&panel==Panel.Location)SetTutorialStep(TutorialStep.FateRule,"明天白天你的命运会扣除。为了生存，你需要在夜里获得命运；只有确认了死者身份，才能结算他的命运。你可以现场辨认，也可以拿钥匙调查住宅，再到停尸房辨认。点击继续去认识目标。 ");
            else if(tutorialStep==TutorialStep.LootWrong)
            {
                var death=deathHistory.LastOrDefault(x=>x.victimId==1);if(death!=null&&death.appearanceInspected&&death.keyTaken&&death.cashTaken)SpawnTutorialWitness();
            }
            else if(tutorialStep==TutorialStep.LootWitness)
            {
                var death=deathHistory.LastOrDefault(x=>x.victimId==2);if(death!=null&&death.keyTaken&&death.cashTaken)BeginTutorialSecondDay();
            }
            else if(tutorialStep==TutorialStep.ReadFirstJournal&&panel==Panel.Intelligence)
            {
                var key=Player.homeKeys.FirstOrDefault(x=>x.ownerId==1);if(key!=null)key.identified=true;SetTutorialStep(TutorialStep.SearchHome,"线索没有直接公布凶手。现在地图已用红光标记死者钥匙对应的 H2 住宅。离开家，前往住宅，进入后按 F 搜查身份资料。");
            }
            else if(tutorialStep==TutorialStep.SearchHome&&BossState(1).homeSearchedByPlayer)SetTutorialStep(TutorialStep.Mortuary,"你在住宅里找到了住户资料。现在去地图上的停尸房，按 E 进入、按 F 查看尸体，并确认周全的身份来结算命运。");
            else if(tutorialStep==TutorialStep.Mortuary)
            {
                var murder=murderCases.LastOrDefault(x=>x.victimId==1);if(murder!=null&&murder.mortuaryIdentified)SpawnTutorialMortuaryWitnesses();
            }
            else if(tutorialStep==TutorialStep.WitnessEscape)UpdateTutorialWitnessEscape();
            else if(tutorialStep==TutorialStep.ReadNewEvidence&&panel==Panel.Intelligence)SetTutorialStep(TutorialStep.FinalVote,"新线索已经进入日记：有人看见你进入停尸房并接触尸体。它不是杀人目击，却提高了大家对你的怀疑。点击“结束白天并查看投票”。");
        }

        void TutorialOnWorldEvent(WorldEventRecord entry)
        {
            if(entry==null||entry.actorId!=-1)return;
            if(tutorialStep==TutorialStep.Work&&entry.eventType=="WORK")SetTutorialStep(TutorialStep.Shop,"工作完成，金钱已经增加。现在前往高光标记的商店，按 E 打开商店界面。你可以查看商品，但这一步不强制购买。");
        }

        bool TutorialTryInteract()
        {
            if(tutorialStep!=TutorialStep.TalkWorker)return false;var worker=CombatantById(0);if(!worker||!worker.gameObject.activeInHierarchy||Vector2.Distance(worker.transform.position,PlayerCombatant.transform.position)>Database.conversationRadius)return false;
            var state=BossState(0);state.playerKnowsName=true;state.knowsPlayerName=true;var a=GetRelationship(-1,0);var b=GetRelationship(0,-1);if(a!=null)a.knowsName=true;if(b!=null)b.knowsName=true;SyncRelationshipFlags();
            SetTutorialStep(TutorialStep.Dialogue,"你：你好。\n刘二：你好，请问你是？\n你：套话。\n系统：因为作者很懒，所以你知道你在套话就可以；正常流程需要根据关系与怀疑值对话。\n你：所以你是？\n刘二：我是刘二，今晚要去商店附近溜达。\n\n点击继续，夜晚将立即开始。");return true;
        }

        void SpawnTutorialWorker()
        {
            panel=Panel.None;var worker=CombatantById(0);worker.gameObject.SetActive(true);worker.hp=24;BossState(0).hp=24;if(characterCatalog)worker.SetLook(characterCatalog.Find(4,0));Place(worker,FindOpen((Vector2)PlayerCombatant.transform.position+Vector2.right*2.2f));SetTutorialStep(TutorialStep.TalkWorker,"面前是白人工地工人。靠近后按 E 对话。本段使用固定对白，不调用大模型。");
        }

        void BeginTutorialNight()
        {
            panel=Panel.None;if(inHomeInterior)ExitHomeInterior();Phase=DemoPhase.Night;NightRemaining=999;ClockMinutes=Database.dayEndHour*60;foreach(var ai in bossControllers)ai.combatant.gameObject.SetActive(false);
            Vector2 shop=EntrancePosition(CityLocation.Shop);Place(PlayerCombatant,FindOpen(shop+Vector2.left*2));PlayerCombatant.SetFacing(Vector2.right);var wrong=CombatantById(1);wrong.gameObject.SetActive(true);wrong.hp=1;BossState(1).hp=1;Place(wrong,FindOpen((Vector2)PlayerCombatant.transform.position+Vector2.right*3));ApplyNightDisguises();SetTutorialStep(TutorialStep.KillWrong,"你已经在商店附近埋伏。面前出现了一个看不清肤色的工地工人。用方向键攻击并杀死他。");
        }

        void TutorialOnCombatantDied(DemoCombatant victim,DemoCombatant killer)
        {
            if(!victim||!killer||!killer.isPlayer)return;
            if(victim.entityId==1&&tutorialStep==TutorialStep.KillWrong)SetTutorialStep(TutorialStep.LootWrong,"你以为他是刘二。靠近尸体按 F，选择“仔细辨认”：你会发现他其实是黑人工地工人。取走钥匙和金钱；也可以看到现场辨认是可选动作。");
            else if(victim.entityId==2&&tutorialStep==TutorialStep.KillWitness)SetTutorialStep(TutorialStep.LootWitness,"目击者已经倒下。靠近后按 F，取走他的钥匙和金钱。完成后教程会立即进入第二天白天。");
        }

        void SpawnTutorialWitness()
        {
            if(tutorialStep!=TutorialStep.LootWrong)return;panel=Panel.None;var police=CombatantById(2);police.gameObject.SetActive(true);police.hp=1;BossState(2).hp=1;Vector2 behind=-(PlayerCombatant.facing.sqrMagnitude>.01f?PlayerCombatant.facing:Vector2.right);Place(police,FindOpen((Vector2)PlayerCombatant.transform.position+behind*2.5f));ApplyNightDisguises();
            SetTutorialStep(TutorialStep.KillWitness,"检查四周：你身后出现了一个听觉范围内的模糊人影。他目击了刚才的行动，是一名隐藏身份的巡警。转身杀死他，然后搜刮尸体。");
        }

        void BeginTutorialSecondDay()
        {
            panel=Panel.None;Phase=DemoPhase.Day;Day=2;ClockMinutes=Database.dayStartHour*60;NightRemaining=Database.nightSeconds;RestoreDayAppearances();foreach(var ai in bossControllers)ai.combatant.gameObject.SetActive(false);
            foreach(var murder in murderCases.Where(x=>x.victimId==1||x.victimId==2))
            {
                murder.discovered=true;murder.reported=true;PublishVictimIdentity(murder);murder.statements.Clear();
                if(murder.victimId==1)
                {
                    murder.statements.Add(new WitnessStatement{speakerId=5,text="我只在商店后面听见了两次短促的响声，没有看见相关人物。",reliability=.62f,sourceType="TUTORIAL"});
                    murder.statements.Add(new WitnessStatement{speakerId=6,text="我看见一名巡警往商店方向走，但不知道后来发生了什么。",reliability=.7f,sourceType="TUTORIAL"});
                    murder.statements.Add(new WitnessStatement{speakerId=7,text="我整晚都在家，对这起案件没有线索。",reliability=.2f,sourceType="TUTORIAL"});
                }
                else
                {
                    murder.statements.Add(new WitnessStatement{speakerId=3,text="我听见附近有打斗声，没有看见是谁。",reliability=.62f,sourceType="TUTORIAL"});
                    murder.statements.Add(new WitnessStatement{speakerId=4,text="我怀疑昨晚在商店附近活动的人，但没有足够证据。",isLie=true,reliability=.3f,sourceType="TUTORIAL"});
                }
            }
            Player.knowledge.Add(new AgentKnowledgeRecord{day=2,phase=DemoPhase.Day,eventType="CASE_REPORTED",location="公安通报",detail="两具尸体已经完成公报；死者资料公开，凶手尚未确认。",publicKnowledge=true,reliability=1});
            activeHomeOwnerId=-1;RebuildHomeInterior(0);EnterHomeInterior();SetTutorialStep(TutorialStep.ReadFirstJournal,"第二天开始。按 J 打开日记，再点击“查看全部情报”。比较每个人的证词：有人听见声音，有人看见巡警，也有人完全没有线索，没有任何一条系统公告直接给出凶手。");
        }

        void SpawnTutorialMortuaryWitnesses()
        {
            if(tutorialWitnessesSpawned)return;tutorialWitnessesSpawned=true;panel=Panel.None;
            for(int i=3;i<=4;i++){SetTutorialBoss(i,i==3?2:6,i==3?1:0,i==3?"程雪":"林夏",i==3?DemoJob.Unemployed:DemoJob.Nurse);var fighter=CombatantById(i);fighter.gameObject.SetActive(true);fighter.hp=30;Place(fighter,homeInteriorCenter+new Vector2(i==3?-1.5f:1.5f,1.4f));}
            SetTutorialStep(TutorialStep.WitnessEscape,"糟了，两名市民走进停尸房并开始怀疑你。你可以尝试攻击，但他们会立刻向出口逃跑；他们亲眼看到的是你接触尸体，不是杀人经过。");
        }

        void UpdateTutorialWitnessEscape()
        {
            float elapsed=Time.unscaledTime-tutorialStepStarted;for(int i=3;i<=4;i++){var fighter=CombatantById(i);if(!fighter||!fighter.gameObject.activeInHierarchy)continue;fighter.transform.position=Vector2.MoveTowards(fighter.transform.position,homeInteriorExit,Time.unscaledDeltaTime*3.3f);if(elapsed>3.2f)fighter.gameObject.SetActive(false);}
            if(elapsed<3.3f)return;var murder=murderCases.LastOrDefault(x=>x.victimId==1);if(murder!=null)
            {
                murder.mortuaryTamperingObserved=true;murder.mortuaryWitnessId=3;murder.statements.Add(new WitnessStatement{speakerId=3,accusedId=-1,directWitness=true,reliability=.9f,text="我白天在停尸房看见黄种人西装男接触周全的尸体；我没看见昨晚的杀人经过。",sourceType="TUTORIAL_MORTUARY"});
                murder.statements.Add(new WitnessStatement{speakerId=4,accusedId=-1,directWitness=true,reliability=.85f,text="我和程雪一起看见玩家从验尸台旁离开，因此开始怀疑他。",sourceType="TUTORIAL_MORTUARY"});
            }
            foreach(var observer in Bosses.Where(x=>x.alive&&x.id!=1&&x.id!=2)){var opinion=GetRelationship(observer.id,-1);if(opinion!=null)opinion.suspicion=Mathf.Min(100,opinion.suspicion+35);}
            SetTutorialStep(TutorialStep.ReadNewEvidence,"两人逃走并公开了新的行踪证据。按 J 打开日记，再点击“查看全部情报”，查看证词怎样改变其他人的怀疑。");
        }

        void FinishTutorialVerdict()
        {
            foreach(var murder in murderCases.Where(x=>x.reported&&!x.resolved)){murder.resolved=true;murder.convictedId=-1;murder.correctVerdict=murder.killerId==-1;for(int i=3;i<15;i++)murder.votes.Add(new VoteRecord{voterId=i,suspectId=-1,reason="停尸房行踪、夜间活动和相互采信的证词"});}
            tutorialStep=TutorialStep.Finished;EndPlayerRun("教程结束：多数人将怀疑与行踪证据串联后投票处决了你。单独一条线索不能证明杀人，但多人的证词、关系和持续怀疑会共同影响投票。");
        }

        void DrawTutorialOverlay(float width,float height)
        {
            if(tutorialStep==TutorialStep.Finished)return;Rect box=new Rect((width-820)*.5f,104,820,126);if(ui.tutorialPanel)GUI.DrawTexture(box,ui.tutorialPanel,ScaleMode.StretchToFill,true);else GUI.Box(box,"",ui.notice);
            GUI.Label(new Rect(box.x+38,box.y+24,650,78),tutorialText,ui.label);
            bool canContinue=tutorialStep==TutorialStep.FateRule||tutorialStep==TutorialStep.Dialogue||tutorialStep==TutorialStep.FinalVote;
            if(canContinue&&GUI.Button(new Rect(box.xMax-142,box.y+42,110,42),tutorialStep==TutorialStep.FinalVote?"结束白天":"继续",ui.compact))
            {
                if(tutorialStep==TutorialStep.FateRule)SpawnTutorialWorker();else if(tutorialStep==TutorialStep.Dialogue)BeginTutorialNight();else FinishTutorialVerdict();
            }
            DrawTutorialTarget(width,height);
        }

        void DrawTutorialTarget(float width,float height)
        {
            Vector2? target=null;string label="";
            if(tutorialStep==TutorialStep.Work){target=EntrancePosition(CityLocation.Work);label="工作地点";}
            else if(tutorialStep==TutorialStep.Shop){target=EntrancePosition(CityLocation.Shop);label="商店";}
            else if(tutorialStep==TutorialStep.TalkWorker&&CombatantById(0)){target=CombatantById(0).transform.position;label="白人工人";}
            else if(tutorialStep==TutorialStep.SearchHome&&homes.Count>1){target=homes[1];label="钥匙住宅 H2";}
            else if(tutorialStep==TutorialStep.Mortuary&&mortuaryDoor){target=mortuaryDoor.transform.position;label="停尸房";}
            if(!target.HasValue||!Camera.main||inHomeInterior)return;Vector3 screen=Camera.main.WorldToScreenPoint(target.Value);if(screen.z<0)return;float x=screen.x/Screen.width*width,y=height-screen.y/Screen.height*height;Color old=GUI.color;GUI.color=new Color(.2f,.95f,1f,.85f);GUI.DrawTexture(new Rect(x-18,y-18,36,36),overlayPixel);GUI.color=old;GUI.Label(new Rect(x+22,y-14,150,30),label,ui.notice);
        }

#if UNITY_EDITOR
        public void DebugBeginTutorialMode()=>BeginTutorial();
        public bool DebugTutorialModeActive=>tutorialMode;
        public string DebugTutorialStepName=>tutorialStep.ToString();
        public void DebugTutorialBeginNight()=>BeginTutorialNight();
        public void DebugTutorialOpenIntelligence()=>panel=Panel.Intelligence;
        public void DebugTutorialInspectCorpse(int victimId)
        {
            selectedCorpse=corpses.LastOrDefault(x=>x.state!=null&&x.state.id==victimId);if(selectedCorpse==null)return;PrepareCorpseLoot(selectedCorpse);InspectCorpseAtScene();panel=Panel.None;
        }
        public void DebugTutorialFinishVerdict()=>FinishTutorialVerdict();
#endif
    }
}
