using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BattleCity
{
    public sealed partial class FullDemoManager
    {
        const float PlayerNightSightRadius=8.5f;
        const float PlayerNightSightHalfAngle=60f;
        const float PlayerNightHearingRadius=3.4f;

        bool HasIdentifiedHomeKey(int ownerId)
        {
            EnsurePlayerInventoryModel();return Player.homeKeys.Any(x=>x.ownerId==ownerId&&x.identified);
        }

        void PrepareCorpseLoot(CorpseRecord corpse)
        {
            if(corpse==null||corpse.saved==null||corpse.state==null)return;
            if(corpse.saved.lootMoney<=0&&!corpse.saved.cashTaken)
                corpse.saved.lootMoney=Mathf.Min(corpse.state.money,UnityEngine.Random.Range(12,Mathf.Max(13,Mathf.Min(61,corpse.state.money+1))));
            corpse.looted=corpse.saved.cashTaken&&corpse.saved.keyTaken;
        }

        void TakeCorpseCash()
        {
            if(selectedCorpse==null||selectedCorpse.saved==null||selectedCorpse.saved.cashTaken)return;PrepareCorpseLoot(selectedCorpse);
            int amount=Mathf.Min(selectedCorpse.saved.lootMoney,selectedCorpse.state==null?0:selectedCorpse.state.money);selectedCorpse.saved.cashTaken=true;
            if(selectedCorpse.state!=null)selectedCorpse.state.money=Mathf.Max(0,selectedCorpse.state.money-amount);Player.money+=amount;FinishCorpseLoot();Show("从死者背包取走 $"+amount,5);
        }

        void TakeCorpseKey()
        {
            if(selectedCorpse==null||selectedCorpse.saved==null||selectedCorpse.saved.keyTaken||selectedCorpse.state==null)return;EnsurePlayerInventoryModel();selectedCorpse.saved.keyTaken=true;
            if(!Player.homeKeys.Any(x=>x.ownerId==selectedCorpse.state.id))Player.homeKeys.Add(new HomeKeyState(selectedCorpse.state.id));FinishCorpseLoot();Show("取得一把未辨认的住宅钥匙。可在背包物品页检查。",6);
        }

        void FinishCorpseLoot()
        {
            if(selectedCorpse==null||selectedCorpse.saved==null)return;selectedCorpse.looted=selectedCorpse.saved.cashTaken&&selectedCorpse.saved.keyTaken;selectedCorpse.saved.looted=selectedCorpse.looted;
            if(selectedCorpse.looted)selectedCorpse.lootedAt=Time.time;if(selectedCorpse.state!=null)selectedCorpse.state.playerKnowsDead=true;
        }

        static string SkinToneName(int skinIndex)
        {
            switch(skinIndex){case 0:return "白种人";case 1:return "黄种人";case 2:return "黑人";default:return "肤色未知";}
        }

        int ClaimPlayerKillFate(DeathRecordState death,BossRuntimeState victim)
        {
            if(death==null||victim==null||death.fateClaimed||death.killerId!=-1||death.witnessedByLaw||death.victimWasLaw)return 0;
            death.fateClaimed=true;int gain=Mathf.Max(0,victim.fate);Player.fate=Mathf.Clamp(Player.fate+gain,0,999);return gain;
        }

        void InspectCorpseAtScene()
        {
            if(selectedCorpse==null||selectedCorpse.saved==null||selectedCorpse.state==null)return;
            var saved=selectedCorpse.saved;var victim=selectedCorpse.state;saved.appearanceInspected=true;
            string appearance=SkinToneName(victim.skinIndex)+"的"+CharacterRoleName(victim.characterIndex);
            bool knows=PlayerKnowsVictimName(victim.id);int gain=knows?ClaimPlayerKillFate(saved,victim):0;
            string identity=knows?"，你确认他是"+victim.displayName:"，但你仍不知道他的姓名";
            string reward=gain>0?"。命运 +"+gain:knows&&saved.fateClaimed?"。这具尸体的命运已经结算":"；可带走钥匙、搜查住宅后再去停尸房确认";
            Show("仔细辨别后，你发现死者是一个"+appearance+identity+reward+"。",10);
        }

        void IdentifyHomeKey(HomeKeyState key)
        {
            if(key==null||key.ownerId<0||key.ownerId>=Bosses.Length)return;key.identified=true;Show("钥匙编号对应 H"+(key.ownerId+1)+" 住宅，地图已用红光标记。",7);
        }

        void SearchCurrentHome()
        {
            if(activeHomeOwnerId<0||activeHomeOwnerId>=Bosses.Length)return;if(Phase!=DemoPhase.Day){Show("夜里只能藏身或袭击，无法安静搜查身份资料");return;}
            var owner=BossState(activeHomeOwnerId);if(owner==null)return;if(owner.homeSearchedByPlayer){Show("这栋住宅已经搜查过了");return;}
            owner.homeSearchedByPlayer=true;int stolen=Mathf.Min(owner.money,UnityEngine.Random.Range(8,31));owner.money-=stolen;Player.money+=stolen;
            owner.playerKnowsName=true;var relation=GetRelationship(-1,owner.id);if(relation!=null)relation.knowsName=true;var key=Player.homeKeys.FirstOrDefault(x=>x.ownerId==owner.id);if(key!=null){key.identified=true;key.homeSearched=true;}
            SyncRelationshipFlags();RecordWorldEvent("HOME_SEARCH",-1,owner.id,"H"+(owner.id+1)+"住宅","搜查住宅并取得房主姓名与 $"+stolen,true);Show("找到住户资料：房主是 "+owner.displayName+"；同时取得 $"+stolen+"。",8);
        }

        bool PlayerKnowsVictimName(int victimId)
        {
            if(victimId<0)return victimId==-1;var victim=BossState(victimId);var relation=GetRelationship(-1,victimId);return victim!=null&&(victim.playerKnowsName||(relation!=null&&relation.knowsName));
        }

        DeathRecordState DeathForCase(MurderCaseState murder)=>murder==null?null:deathHistory.LastOrDefault(x=>x.victimId==murder.victimId&&x.day==murder.day);

        void IdentifyMortuaryBody(MurderCaseState murder)
        {
            if(murder==null||!murder.reported||murder.mortuaryIdentified)return;if(Phase!=DemoPhase.Day||activeHomeOwnerId!=-2){Show("只能在白天的停尸房辨认");return;}
            if(!PlayerKnowsVictimName(murder.victimId)){Show("你还不知道死者姓名。先根据钥匙搜查其住宅。",6);return;}
            murder.mortuaryIdentified=true;var death=DeathForCase(murder);if(death!=null)death.mortuaryIdentified=true;var identifiedVictim=BossState(murder.victimId);int gain=ClaimPlayerKillFate(death,identifiedVictim);
            if(murder.killerId==-1)
            {
                var witness=Bosses.Where(x=>x.alive&&x.id!=murder.victimId&&(x.knowledge??new System.Collections.Generic.List<AgentKnowledgeRecord>()).Any(k=>k.day==Day&&k.eventType=="ENTER_MORTUARY"&&k.subjectId==-1&&k.reliability>=.9f)).OrderByDescending(x=>GetRelationship(x.id,-1)?.suspicion??0).FirstOrDefault();
                if(witness!=null){EnsureMurderCaseCollections(murder);murder.mortuaryTamperingObserved=true;murder.mortuaryWitnessId=witness.id;var statement=new WitnessStatement{speakerId=witness.id,accusedId=-1,isLie=false,directWitness=true,reliability=.8f,text="我亲眼看见玩家在白天进入停尸房；我不知道他在里面做了什么，但认为值得调查。",sourceType="MORTUARY"};murder.statements.Add(statement);ApplyStatementSuspicion(murder);var opinion=GetRelationship(witness.id,-1);if(opinion!=null){opinion.suspicion=Mathf.Min(100,opinion.suspicion+24);opinion.trust=Mathf.Max(0,opinion.trust-8);}AddAgentMemory(witness,"MORTUARY_VISIT",-1,"停尸房","我看见玩家进入停尸房，无法确认他在里面做了什么。");}
            }
            string risk=murder.mortuaryTamperingObserved?"有人看见了你的行为，这会成为白天投票的新证据。":"这次没有发现明确目击者。";Show((gain>0?"确认死者身份，命运 +"+gain+"。":"完成身份确认，但该案件没有可领取的命运。")+risk,10);
        }

        void DrawCorpseBackpack()
        {
            if(selectedCorpse==null||selectedCorpse.saved==null){GUILayout.Label("尸体已经无法搜刮。");return;}PrepareCorpseLoot(selectedCorpse);var saved=selectedCorpse.saved;
            GUILayout.Label("你可以先仔细辨认死者外观，也可以放弃辨认，只取走钱和住宅钥匙，之后通过住宅资料与停尸房确认身份。",ui.muted);GUILayout.Space(12);
            GUILayout.BeginVertical(ui.itemRow);GUILayout.Label(saved.appearanceInspected?"死者外观："+SkinToneName(selectedCorpse.state.skinIndex)+"的"+CharacterRoleName(selectedCorpse.state.characterIndex):"死者外观：尚未仔细辨认",ui.heading);GUI.enabled=!saved.appearanceInspected;if(GUILayout.Button("仔细辨认",ui.compact))InspectCorpseAtScene();GUI.enabled=true;GUILayout.EndVertical();
            GUILayout.BeginVertical(ui.itemRow);GUILayout.Label(saved.cashTaken?"现金：已取走":"现金：$"+saved.lootMoney,ui.heading);GUI.enabled=!saved.cashTaken;if(GUILayout.Button("取走现金",ui.compact))TakeCorpseCash();GUI.enabled=true;GUILayout.EndVertical();
            GUILayout.BeginVertical(ui.itemRow);GUILayout.Label(saved.keyTaken?"住宅钥匙：已取走":"住宅钥匙：尚未辨认",ui.heading);GUI.enabled=!saved.keyTaken;if(GUILayout.Button("取走钥匙",ui.compact))TakeCorpseKey();GUI.enabled=true;GUILayout.EndVertical();
            if(GUILayout.Button("关闭",ui.compact))panel=Panel.None;
        }

        void DrawMortuary()
        {
            GUILayout.Label("已公报的尸体会被送来。掌握死者姓名后可以确认身份并领取符合规则的命运，但接触尸体有 65% 概率被目击，目击记录会影响投票。",ui.muted);GUILayout.Space(10);
            var available=murderCases.Where(x=>x.reported).OrderByDescending(x=>x.day).ToArray();if(available.Length==0){GUILayout.Label("当前没有已公报尸体。");return;}
            foreach(var murder in available)
            {
                bool knows=PlayerKnowsVictimName(murder.victimId);
                GUILayout.BeginHorizontal(ui.itemRow);
                GUILayout.Label("案件 #"+(murder.id+1)+" · "+(knows?PlayerKnownEntityName(murder.victimId):"身份未知的尸体")+(murder.mortuaryIdentified?" · 已辨认":""),GUILayout.Width(390));
                GUI.enabled=knows&&!murder.mortuaryIdentified;if(GUILayout.Button(knows?"确认身份":"姓名未知",ui.compact,GUILayout.Width(130)))IdentifyMortuaryBody(murder);GUI.enabled=true;
                GUI.enabled=!murder.forensicIdentified;if(GUILayout.Button("法医鉴定",ui.compact,GUILayout.Width(120)))IdentifyForensicWeapon(murder);GUI.enabled=true;
                GUILayout.EndHorizontal();
                if(murder.forensicIdentified)GUILayout.Label("法医报告：致命伤来自 "+WeaponEvidenceName(murder.lethalWeapon)+"；死亡时间约 "+ForensicTimeWindow(murder)+"。",ui.muted);
            }
        }

        string WeaponEvidenceName(string weapon)
        {
            DemoWeapon parsed;var config=Enum.TryParse(weapon,out parsed)?Database.Weapon(parsed):null;
            return config!=null?config.displayName:string.IsNullOrWhiteSpace(weapon)?"无法确定":weapon;
        }

        string ForensicTimeWindow(MurderCaseState murder)
        {
            if(murder==null)return "未知";
            if(murder.deathPhase==DemoPhase.Day)
            {
                int from=Mathf.Max(0,murder.deathMinute-2),to=Mathf.Min(Mathf.RoundToInt(Database.dayEndHour*60),murder.deathMinute+2);
                return (from/60).ToString("00")+":"+(from%60).ToString("00")+"—"+(to/60).ToString("00")+":"+(to%60).ToString("00");
            }
            int elapsed=murder.deathMinute-Mathf.RoundToInt(Database.dayEndHour*60);
            return "入夜第 "+Mathf.Max(0,elapsed-2)+"—"+Mathf.Min(Mathf.RoundToInt(Database.nightSeconds),elapsed+2)+" 秒";
        }

        void IdentifyForensicWeapon(MurderCaseState murder)
        {
            if(murder==null||!murder.reported||Phase!=DemoPhase.Day||activeHomeOwnerId!=-2)return;
            murder.forensicIdentified=true;
            string detail="法医确认案件 #"+(murder.id+1)+" 的致命伤来自 "+WeaponEvidenceName(murder.lethalWeapon)+"，死亡时间约 "+ForensicTimeWindow(murder)+"。";
            var record=new AgentKnowledgeRecord{day=Day,minute=Mathf.RoundToInt(ClockMinutes),phase=Phase,caseId=murder.id,subjectId=-99,eventType="FORENSIC",location="停尸房",detail=detail,itemId=murder.lethalWeapon,reliability=1f,publicKnowledge=true};
            EnsurePlayerInventoryModel();
            Player.knowledge.Add(record);
            foreach(var state in Bosses.Where(x=>x.alive)){if(state.knowledge==null)state.knowledge=new List<AgentKnowledgeRecord>();state.knowledge.Add(record);AddAgentMemory(state,"FORENSIC",-99,"停尸房",detail);}
            BuildCaseStatements(murder);Show(detail,8);
        }

        bool IsInPlayerNightSight(DemoCombatant target)
        {
            if(!PlayerCombatant||!target||target==PlayerCombatant)return true;Vector2 delta=(Vector2)target.transform.position-(Vector2)PlayerCombatant.transform.position;if(delta.sqrMagnitude>PlayerNightSightRadius*PlayerNightSightRadius||Vector2.Angle(PlayerCombatant.facing,delta)>PlayerNightSightHalfAngle)return false;return !Physics2D.Linecast(PlayerCombatant.transform.position,target.transform.position,1<<8).collider;
        }

        void UpdateNightVisibility()
        {
            bool night=gameStarted&&Phase==DemoPhase.Night&&!inHomeInterior;foreach(var target in combatants.Where(x=>x&&!x.isPlayer&&x.entityId>=0))
            {
                if(!target.display)continue;if(!night){target.display.enabled=true;if(target.Alive)target.display.color=Color.white;continue;}if(!target.gameObject.activeInHierarchy)continue;
                bool visible=IsInPlayerNightSight(target);target.display.enabled=visible;if(visible)target.display.color=Color.white;
            }
        }

        void BuildNightVisionMask(float logicalWidth,float logicalHeight)
        {
            if(Time.unscaledTime<nextNightMaskRefresh&&nightVisionMask)return;nextNightMaskRefresh=Time.unscaledTime+.08f;const int w=256,h=144;if(!nightVisionMask){nightVisionMask=new Texture2D(w,h,TextureFormat.RGBA32,false){name="Player night vision mask",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};}
            if(nightVisionPixels==null||nightVisionPixels.Length!=w*h)nightVisionPixels=new Color32[w*h];var camera=Camera.main;if(!camera||!PlayerCombatant){for(int i=0;i<nightVisionPixels.Length;i++)nightVisionPixels[i]=new Color32(3,6,18,235);nightVisionMask.SetPixels32(nightVisionPixels);nightVisionMask.Apply(false);return;}
            Vector3 screen=camera.WorldToScreenPoint(PlayerCombatant.transform.position);Vector2 center=new Vector2(screen.x/Screen.width*w,screen.y/Screen.height*h);Vector2 facing=new Vector2(PlayerCombatant.facing.x,PlayerCombatant.facing.y).normalized;float pixelsPerWorld=h/(camera.orthographicSize*2f);float radius=PlayerNightSightRadius*pixelsPerWorld;float radiusSquared=radius*radius,cosHalfAngle=Mathf.Cos(PlayerNightSightHalfAngle*Mathf.Deg2Rad);
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            {
                Vector2 delta=new Vector2(x+.5f,y+.5f)-center;float distanceSquared=delta.sqrMagnitude;bool withinRadius=distanceSquared<=radiusSquared;float distance=withinRadius?Mathf.Sqrt(distanceSquared):0;
                bool inCone=withinRadius&&(distance<.01f||Vector2.Dot(facing,delta)>=cosHalfAngle*distance);byte alpha=inCone?(byte)Mathf.RoundToInt(Mathf.Lerp(0,18,Mathf.Clamp01(distance/radius))):(byte)168;nightVisionPixels[y*w+x]=new Color32(3,7,19,alpha);
            }
            nightVisionMask.SetPixels32(nightVisionPixels);nightVisionMask.Apply(false);
        }

        void DrawNightVision(float logicalWidth,float logicalHeight)
        {
            if(Phase!=DemoPhase.Night||inHomeInterior)return;BuildNightVisionMask(logicalWidth,logicalHeight);if(nightVisionMask)GUI.DrawTexture(new Rect(0,0,logicalWidth,logicalHeight),nightVisionMask,ScaleMode.StretchToFill,true);
            var camera=Camera.main;if(!camera)return;Color old=GUI.color;foreach(var target in combatants.Where(x=>x&&!x.isPlayer&&x.entityId>=0&&x.gameObject.activeInHierarchy&&x.Alive))
            {
                float distance=Vector2.Distance(PlayerCombatant.transform.position,target.transform.position);if(distance>PlayerNightHearingRadius||IsInPlayerNightSight(target))continue;Vector3 screen=camera.WorldToScreenPoint(target.transform.position);if(screen.z<0)continue;float x=screen.x/Screen.width*logicalWidth,y=logicalHeight-screen.y/Screen.height*logicalHeight;GUI.color=new Color(.55f,.68f,.78f,.18f*(1-distance/PlayerNightHearingRadius));GUI.DrawTexture(new Rect(x-13,y-22,26,36),overlayPixel);GUI.color=old;
            }
        }

#if UNITY_EDITOR
        public void DebugLootCorpse(int victimId)
        {
            selectedCorpse=corpses.LastOrDefault(x=>x.state!=null&&x.state.id==victimId&&!x.looted);if(selectedCorpse==null)return;PrepareCorpseLoot(selectedCorpse);TakeCorpseCash();TakeCorpseKey();panel=Panel.None;
        }
        public bool DebugIdentifyHomeKey(int ownerId){EnsurePlayerInventoryModel();var key=Player.homeKeys.FirstOrDefault(x=>x.ownerId==ownerId);if(key==null)return false;IdentifyHomeKey(key);return key.identified;}
        public void DebugSearchHome(int ownerId){activeHomeOwnerId=ownerId;var before=Phase;Phase=DemoPhase.Day;SearchCurrentHome();Phase=before;}
        public int DebugIdentifyAtMortuary(int victimId)
        {
            var murder=murderCases.LastOrDefault(x=>x.victimId==victimId);if(murder==null)return 0;if(!murder.reported)ReportCase(murder,-1);int beforeFate=Player.fate;var beforePhase=Phase;int beforeOwner=activeHomeOwnerId;Phase=DemoPhase.Day;activeHomeOwnerId=-2;IdentifyMortuaryBody(murder);activeHomeOwnerId=beforeOwner;Phase=beforePhase;return Player.fate-beforeFate;
        }
        public bool DebugForensicWeapon(int victimId)
        {
            var murder=murderCases.LastOrDefault(x=>x.victimId==victimId);if(murder==null)return false;
            if(!murder.reported)ReportCase(murder,-1);
            var beforePhase=Phase;int beforeOwner=activeHomeOwnerId;Phase=DemoPhase.Day;activeHomeOwnerId=-2;
            IdentifyForensicWeapon(murder);activeHomeOwnerId=beforeOwner;Phase=beforePhase;return murder.forensicIdentified;
        }
        public bool DebugNightTargetVisible(int id)=>IsInPlayerNightSight(CombatantById(id));
        public bool DebugSnapshotSurvivesMissingCombatant(int id)
        {
            combatants.RemoveAll(x=>x&&x.entityId==id);try{SnapshotKnowledge("热重载恢复测试");EnsureRuntimeServices();var missing=FindObjectsOfType<DemoCombatant>(true).FirstOrDefault(x=>x&&x.entityId==id);if(missing&&!combatants.Contains(missing))combatants.Add(missing);return true;}catch(Exception exception){Debug.LogException(exception);return false;}
        }
#endif
    }
}
