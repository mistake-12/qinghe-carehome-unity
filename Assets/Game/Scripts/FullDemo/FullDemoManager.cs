using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace BattleCity
{
    public sealed partial class FullDemoManager : MonoBehaviour
    {
        static readonly string[] RealNamePool=
        {
            "顾川","许知远","周临","陆明哲","程野","江叙","陈屿","秦朗","宋言","唐越","贺闻","季衡",
            "苏晚","林夏","沈清禾","叶宁","温岚","夏遥","乔安","姜禾","陆昭","许棠","周晴","程雪",
            "韩峥","罗启","方砚","杜衡","梁森","魏然","陶钧","谢宁","白露","黎音","钟晴","莫雨",
            "安然","顾念","秦月","宋遥","唐宁","贺兰","季秋","苏澄","林溪","沈瑜","叶舟","温言"
        };
        enum Panel { None, Location, Conversation, Inquiry, Journal, Intelligence, Story, Inventory, Status, Map, Corpse, Mortuary, Help, Debug, Result }
        sealed class CorpseRecord
        {
            public DemoCombatant victim, killer;
            public BossRuntimeState state;
            public bool looted, blockedByLaw;
            public float diedAt;
            public float lootedAt;
            public DeathRecordState saved;
        }

        public FullDemoDatabase Database { get; private set; }
        public PlayerRuntimeState Player { get; private set; }
        public BossRuntimeState[] Bosses { get; private set; }
        public DemoPhase Phase { get; private set; } = DemoPhase.Day;
        public int Day { get; private set; } = 1;
        public float ClockMinutes { get; private set; } = 480;
        public float NightRemaining { get; private set; }
        public DemoCombatant PlayerCombatant { get; private set; }
        public IReadOnlyList<DemoCombatant> Combatants => combatants;
        public int LivingBossCount => Bosses == null ? 0 : Bosses.Count(b=>b.alive);
        public int AttacksResolved { get; private set; }
        public int DaysCompleted { get; private set; }
        public int LlmSuccessfulRequests => agentDecisionService==null?0:agentDecisionService.SuccessfulRequests;
        public int LlmFailedRequests => agentDecisionService==null?0:agentDecisionService.FailedRequests;
        public int LlmTotalTokens => agentDecisionService==null?0:agentDecisionService.TotalTokens;
        public float LlmLastLatencyMs => agentDecisionService==null?0:agentDecisionService.LastLatencyMilliseconds;
        public float LlmAverageLatencyMs => agentDecisionService==null?0:agentDecisionService.AverageLatencyMilliseconds;
        public bool SalaryBlockedNextDay { get; private set; }
        public bool SalaryBlockedToday { get; private set; }
        public IReadOnlyList<RelationshipState> Relationships => relationships;
        public IReadOnlyList<MurderCaseState> MurderCases => murderCases;
        public IReadOnlyList<DeathRecordState> DeathHistory => deathHistory;

        CharacterCatalog characterCatalog;
        CityPlayer cityPlayer;
        CityEntrance[] cityEntrances;
        CityEntrance[] CityEntrances
        {
            get
            {
                if(cityEntrances==null||cityEntrances.Length==0||!cityEntrances[0])cityEntrances=FindObjectsOfType<CityEntrance>();
                return cityEntrances;
            }
        }
        readonly List<DemoCombatant> combatants=new List<DemoCombatant>();
        readonly List<DemoBossController> bossControllers=new List<DemoBossController>();
        readonly List<DemoWorldActor> worldActors=new List<DemoWorldActor>();
        readonly List<CorpseRecord> corpses=new List<CorpseRecord>();
        readonly List<DemoMine> mines=new List<DemoMine>();
        readonly List<RelationshipState> relationships=new List<RelationshipState>();
        readonly RelationshipState[,] relationshipIndex=new RelationshipState[24,24];
        readonly List<DeathRecordState> deathHistory=new List<DeathRecordState>();
        struct VolleyHitCounter { public int count; public float firstHitAt; }
        readonly Dictionary<long,VolleyHitCounter> volleyHits=new Dictionary<long,VolleyHitCounter>();
        readonly List<Vector2> homes=new List<Vector2>();
        Sprite bullet,dart,slash,hammer,electric,mine,explosion,debugSprite;
        Sprite interactionMarkerSprite;
        Panel panel;
        Panel previousPanel;
        Vector2 panelScroll;
        CityEntrance selectedEntrance;
        BossRuntimeState selectedBoss;
        BossRuntimeState inquiryBoss;
        CorpseRecord selectedCorpse;
        string message="欢迎来到大逃杀都市。白天先工作、购物并认识参与者。";
        float messageUntil;
        readonly List<string> dialogueHistory=new List<string>();
        readonly List<string> shopDialogueHistory=new List<string>();
        string dialogueInput="";
        string dialogueStatus="输入你想说的话。";
        string shopDialogueInput="";
        string shopDialogueStatus="可以向店员描述需求，交易仍由下方按钮确认。";
        string shopRecommendedItem="";
        bool dialogueRequestPending;
        bool shopRequestPending;
        int seed;
        int volleySequence;
        float remoteCombatAt;
        DemoGridPathfinder pathfinder;
        IDemoDecisionProvider decisionProvider;
        AgentDecisionService agentDecisionService;
        AgentDecisionValidator agentDecisionValidator;
        readonly Dictionary<int,AgentDecisionProposal> readyLlmDecisions=new Dictionary<int,AgentDecisionProposal>();
        int decisionEpoch;
        Camera mapCamera;
        RenderTexture mapTexture;
        string SavePath => Path.Combine(Application.persistentDataPath,"BattleCityDemoSave.json");
        DemoUiArt ui;
        CityCamera cityCamera;
        GameObject homeInteriorRoot;
        DemoHomeInterior homeRoom;
        Vector2 homeInteriorCenter=new Vector2(100,100);
        Vector2 homeInteriorExit=new Vector2(100,95.7f);
        Vector2 homeExteriorPosition;
        bool inHomeInterior;
        bool gameStarted;
        bool inventoryOwnedPage=true;
        bool systemExecution;
        bool transitionLoading;
        string transitionLoadingText="";
        int activeHomeOwnerId=-1;
        int selectedJournalId=-99;
        readonly List<MurderCaseState> murderCases=new List<MurderCaseState>();
        readonly HashSet<int> expandedPurchaseCases=new HashSet<int>();
        readonly Dictionary<int,GameObject> caseBodyMarkers=new Dictionary<int,GameObject>();
        readonly List<WorldEventRecord> worldEvents=new List<WorldEventRecord>();
        int nextWorldEventId;
        bool titleHelp;
        bool titleAiSettings;
        string titleApiKey="";
        string titleEndpoint="";
        string titleModel="";
        string titleSettingsMessage="";
        float nightOverlayAlpha;
        Texture2D overlayPixel;
        Texture2D nightVisionMask;
        Color32[] nightVisionPixels;
        float nextNightMaskRefresh;
        bool nightSettlementRunning;
        MortuaryDoor mortuaryDoor;
        GUIStyle oldButtonStyle,oldBoxStyle,oldLabelStyle,oldTextFieldStyle;
        public bool GameplayActive => gameStarted&&!tutorialMode&&Phase!=DemoPhase.GameOver&&Phase!=DemoPhase.Complete;
        public bool DecisionTransitionLoading => transitionLoading;

        void Start()
        {
            Database=Resources.Load<FullDemoDatabase>("FullDemoDatabase");
            if(!Database) Database=FullDemoDatabase.CreateDefaults();
            else if(Database.jobs==null||Database.items==null||Database.traits==null||Database.personalities==null||Database.agentActionRules==null||Database.agentActionRules.Length==0||Database.schemaVersion<5)
            {
                var defaults=FullDemoDatabase.CreateDefaults();Database.jobs=defaults.jobs;Database.items=defaults.items;Database.traits=defaults.traits;Database.personalities=defaults.personalities;Database.agentActionRules=defaults.agentActionRules;Database.schemaVersion=5;Destroy(defaults);
            }
            characterCatalog=Resources.Load<CharacterCatalog>("CharacterCatalog");
            seed=unchecked((int)DateTime.UtcNow.Ticks);UnityEngine.Random.InitState(seed);
            CachePrototypeEffects();
            CreateDebugSprite();
            ui=new DemoUiArt();
            overlayPixel=new Texture2D(1,1,TextureFormat.RGBA32,false);overlayPixel.name="Night overlay";overlayPixel.SetPixel(0,0,Color.white);overlayPixel.Apply();
            pathfinder=new DemoGridPathfinder(8);
            decisionProvider=new DemoOfflineDecisionProvider();
            agentDecisionService=gameObject.AddComponent<AgentDecisionService>();
            agentDecisionValidator=new AgentDecisionValidator(this);
            InitializeNewGame();
        }

        void CachePrototypeEffects()
        {
            var prototype=FindObjectOfType<EnemyAttackDemo>();
            if(prototype)
            {
                bullet=prototype.bullet;dart=prototype.dart;slash=prototype.slash;hammer=prototype.hammer;electric=prototype.electric;mine=prototype.mine;explosion=prototype.explosion;
                prototype.gameObject.SetActive(false);
            }
        }
        void CreateDebugSprite()
        {
            var texture=new Texture2D(1,1,TextureFormat.RGBA32,false);texture.name="Runtime debug pixel";texture.SetPixel(0,0,Color.white);texture.Apply();
            debugSprite=Sprite.Create(texture,new Rect(0,0,1,1),new Vector2(.5f,.5f),1);debugSprite.name="Runtime debug sprite";
        }

        void InitializeNewGame()
        {
            ResetAcceleratedDayCounters();lastSightingAt.Clear();nextSightingScan=0;
            cityPlayer=FindObjectOfType<CityPlayer>();
            if(!cityPlayer){enabled=false;Debug.LogError("Full Demo requires the existing CityPlayer.");return;}
            PrepareParticipantHomes();
            Player=new PlayerRuntimeState{displayName="沈砚",hp=Database.initialHealth,maxHp=Database.initialHealth,money=Database.initialMoney,fate=Database.initialFate,identitySkinIndex=1,identityCode="A-2"};
            Player.job=(DemoJob)UnityEngine.Random.Range(0,12);Player.trait=(DemoTrait)UnityEngine.Random.Range(0,12);Player.nextFateChange=RollFateChange();
            ApplyPlayerJobBonus();
            EnsurePlayerInventoryModel();
            SetupPlayer();
            GenerateBossStates();
            InitializeRelationships();
            SyncRelationshipFlags();
            SpawnBosses();
            SpawnWorldActors();
            SetupMapCamera();
            SetupPresentationWorld();
            NightRemaining=Database.nightSeconds;
            Show("开局身份："+JobName(Player.job)+"；命格："+TraitName(Player.trait)+"；明日命运 "+Signed(Player.nextFateChange),8);
        }

        void SetupPlayer()
        {
            cityPlayer.SetRuntimeMoveSpeed(Database.playerMoveSpeed*Player.agility);
            foreach(var renderer in cityPlayer.GetComponentsInChildren<SpriteRenderer>()) renderer.enabled=false;
            var visual=new GameObject("Full Demo Player Visual");visual.transform.SetParent(cityPlayer.transform,false);
            var display=visual.AddComponent<SpriteRenderer>(); display.sortingOrder=2;
            var look=characterCatalog?characterCatalog.Find(0,Player.identitySkinIndex):null;
            display.sprite=look!=null?look.down:debugSprite;
            cityPlayer.visual=visual.transform;
            PlayerCombatant=cityPlayer.GetComponent<DemoCombatant>();if(!PlayerCombatant)PlayerCombatant=cityPlayer.gameObject.AddComponent<DemoCombatant>();
            PlayerCombatant.Manager=this;PlayerCombatant.isPlayer=true;PlayerCombatant.entityId=-1;PlayerCombatant.display=display;PlayerCombatant.SetLook(look);
            PlayerCombatant.armed=false;
            PlayerCombatant.hp=Player.hp;PlayerCombatant.maxHp=Player.maxHp;PlayerCombatant.strength=Player.strength;PlayerCombatant.agility=Player.agility;PlayerCombatant.weapon=Player.weapon;PlayerCombatant.armor=Player.armor;
            combatants.Add(PlayerCombatant);
        }

        void GenerateBossStates()
        {
            var appearances=GenerateParticipantAppearances();
            var realNames=BuildRealNameDeck(seed);
            Bosses=new BossRuntimeState[23];
            for(int i=0;i<Bosses.Length;i++)
            {
                int maxHp=UnityEngine.Random.Range(80,141);
                int character=appearances[i].x,skin=appearances[i].y;string code=((char)('A'+character))+"-"+(skin+1);
                var personality=(DemoPersonality)(i%8);var state=new BossRuntimeState{id=i,identityCode=code,displayName=realNames[i],characterIndex=character,skinIndex=skin,homeIndex=i,homeLayout=UnityEngine.Random.Range(0,3),personality=personality,trait=(DemoTrait)(i%12),job=(DemoJob)((i+1)%12),weapon=DemoWeapon.Dagger,hp=maxHp,maxHp=maxHp,baseMaxHp=maxHp,strength=UnityEngine.Random.Range(.85f,1.3f),agility=UnityEngine.Random.Range(.85f,1.25f),charm=UnityEngine.Random.Range(.8f,1.3f),sanity=UnityEngine.Random.Range(40,101),fate=UnityEngine.Random.Range(25,101),nextFateChange=RollFateChange(),money=UnityEngine.Random.Range(30,181)};
                ApplyBossJobBonus(state);state.baseMaxHp=state.maxHp;Bosses[i]=state;
            }
            AssignMayor();
        }

        static List<string> BuildRealNameDeck(int gameSeed)
        {
            var result=RealNamePool.ToList();var random=new System.Random(gameSeed^unchecked((int)0x6D2B79F5));
            for(int i=result.Count-1;i>0;i--){int swap=random.Next(i+1);string value=result[i];result[i]=result[swap];result[swap]=value;}
            return result;
        }

        static bool IsInternalIdentityCode(string value)
        {
            if(string.IsNullOrWhiteSpace(value)||value.Length!=3)return false;
            char group=char.ToUpperInvariant(value[0]);return group>='A'&&group<='K'&&value[1]=='-'&&value[2]>='1'&&value[2]<='3';
        }

        void EnsureRealNames()
        {
            if(Player==null||Bosses==null)return;
            if(string.IsNullOrWhiteSpace(Player.displayName)||Player.displayName=="玩家"||IsInternalIdentityCode(Player.displayName))Player.displayName="沈砚";
            var used=new HashSet<string>{Player.displayName};var deck=BuildRealNameDeck(seed);int cursor=0;
            foreach(var state in Bosses)
            {
                if(state==null)continue;
                bool invalid=string.IsNullOrWhiteSpace(state.displayName)||IsInternalIdentityCode(state.displayName)||state.displayName.StartsWith("Boss ",StringComparison.OrdinalIgnoreCase)||used.Contains(state.displayName);
                if(invalid){while(cursor<deck.Count&&used.Contains(deck[cursor]))cursor++;state.displayName=cursor<deck.Count?deck[cursor++]:"参与者"+(state.id+1);}
                used.Add(state.displayName);
            }
        }

        void InitializeRelationships()
        {
            relationships.Clear();
            for(int observer=-1;observer<Bosses.Length;observer++)for(int subject=-1;subject<Bosses.Length;subject++)
            {
                if(observer==subject)continue;
                bool knows=observer>=0&&subject>=0&&UnityEngine.Random.value<.32f;
                int affinity=UnityEngine.Random.Range(-10,21);relationships.Add(new RelationshipState{observerId=observer,subjectId=subject,knowsName=knows,affinity=affinity,trust=Mathf.Clamp(35+affinity,0,100),suspicion=Mathf.Clamp(30-affinity,0,100)});
            }
            RebuildRelationshipIndex();
            CreateOpeningGroups();
        }
        bool RebuildRelationshipIndex()
        {
            Array.Clear(relationshipIndex,0,relationshipIndex.Length);
            if(Bosses==null||relationships.Count!=Bosses.Length*(Bosses.Length+1))return false;
            foreach(var relation in relationships)
            {
                if(relation==null||relation.observerId< -1||relation.subjectId< -1||relation.observerId>=Bosses.Length||relation.subjectId>=Bosses.Length||relation.observerId==relation.subjectId)return false;
                int observer=relation.observerId+1,subject=relation.subjectId+1;
                if(relationshipIndex[observer,subject]!=null)return false;
                relationshipIndex[observer,subject]=relation;
            }
            return true;
        }

        void SpawnBosses()
        {
            for(int i=0;i<Bosses.Length;i++)
            {
                var state=Bosses[i];var go=new GameObject("Boss "+(i+1)+" • "+state.identityCode+" • "+state.displayName+(state.isMayor?" • 市长":""));go.layer=9;go.transform.position=FindOpen(homes[i]);state.positionX=go.transform.position.x;state.positionY=go.transform.position.y;
                var rb=go.AddComponent<Rigidbody2D>();rb.gravityScale=0;rb.constraints=RigidbodyConstraints2D.FreezeRotation;rb.collisionDetectionMode=CollisionDetectionMode2D.Continuous;rb.interpolation=RigidbodyInterpolation2D.Interpolate;
                var col=go.AddComponent<CircleCollider2D>();col.radius=.3f;
                go.AddComponent<CityDepthSort>();var art=new GameObject("Character");art.layer=9;art.transform.SetParent(go.transform,false);var display=art.AddComponent<SpriteRenderer>();display.sortingOrder=2;
                var fighter=go.AddComponent<DemoCombatant>();fighter.Manager=this;fighter.entityId=i;fighter.display=display;fighter.weapon=state.weapon;fighter.hp=state.hp;fighter.maxHp=state.maxHp;fighter.armor=state.armor;fighter.strength=state.strength;fighter.agility=state.agility;fighter.SetLook(characterCatalog?characterCatalog.Find(state.characterIndex,state.skinIndex):null);
                fighter.armed=false;
                var ai=go.AddComponent<DemoBossController>();ai.manager=this;ai.combatant=fighter;ai.state=state;ai.home=homes[i];
                combatants.Add(fighter);bossControllers.Add(ai);
            }
        }

        void SpawnWorldActors()
        {
            for(int i=0;i<5;i++) SpawnWorldActor("市民 "+(i+1),-100-i,false,new Color(.72f,.78f,.84f),new[]{new Vector2(-36+i*14,-4),new Vector2(-28+i*12,8)});
            SpawnWorldActor("治安巡逻",-200,true,new Color(.2f,.45f,.9f),new[]{new Vector2(-15,-4),new Vector2(12,-4),new Vector2(28,14),new Vector2(4,25)});
        }
        void SpawnWorldActor(string name,int id,bool law,Color color,Vector2[] route)
        {
            var go=new GameObject(name);go.layer=9;go.transform.position=FindOpen(route[0]);
            var rb=go.AddComponent<Rigidbody2D>();rb.gravityScale=0;rb.constraints=RigidbodyConstraints2D.FreezeRotation;
            var col=go.AddComponent<CircleCollider2D>();col.radius=.25f;go.AddComponent<CityDepthSort>();
            var art=new GameObject("Marker");art.layer=9;art.transform.SetParent(go.transform,false);art.transform.localScale=new Vector3(.55f,.8f,1);var display=art.AddComponent<SpriteRenderer>();display.sprite=debugSprite;display.color=color;
            var fighter=go.AddComponent<DemoCombatant>();fighter.Manager=this;fighter.entityId=id;fighter.isLaw=law;fighter.display=display;fighter.hp=law?120:40;fighter.maxHp=fighter.hp;
            fighter.CaptureDisplayColor();
            var actor=go.AddComponent<DemoWorldActor>();actor.manager=this;actor.combatant=fighter;actor.law=law;actor.route=route;
            combatants.Add(fighter);worldActors.Add(actor);
        }

        void SetupMapCamera()
        {
            mapTexture=new RenderTexture(768,512,16,RenderTextureFormat.ARGB32){name="City overview map"};
            var go=new GameObject("Overview Map Camera");mapCamera=go.AddComponent<Camera>();mapCamera.orthographic=true;mapCamera.orthographicSize=40;mapCamera.transform.position=new Vector3(0,0,-20);mapCamera.clearFlags=CameraClearFlags.SolidColor;mapCamera.backgroundColor=new Color(.045f,.055f,.075f);mapCamera.cullingMask=~(1<<9);mapCamera.targetTexture=mapTexture;mapCamera.enabled=false;
        }

        void SetupPresentationWorld()
        {
            cityCamera=Camera.main?Camera.main.GetComponent<CityCamera>():FindObjectOfType<CityCamera>();
            var home=CityEntrances.FirstOrDefault(x=>x.location==CityLocation.Home);
            homeExteriorPosition=home?FindOpen(home.transform.position):Vector2.zero;
            interactionMarkerSprite=markerSpriteForRoom();
            if(interactionMarkerSprite)
            {
                foreach(var entrance in CityEntrances)AttachInteractionMarker(entrance.transform,"互动标记 • "+entrance.displayName,interactionMarkerSprite);
                foreach(var homeDoor in FindObjectsOfType<ParticipantHomeDoor>())AttachInteractionMarker(homeDoor.transform,"住宅互动标记 H"+(homeDoor.ownerId+1),interactionMarkerSprite);
                if(mortuaryDoor)AttachInteractionMarker(mortuaryDoor.transform,"停尸房互动标记",interactionMarkerSprite);
            }
            BuildHomeInterior();
        }

        static void AttachInteractionMarker(Transform parent,string name,Sprite sprite)
        {
            if(!parent||!sprite)return;var marker=new GameObject(name);marker.transform.SetParent(parent,false);marker.transform.localPosition=new Vector3(0,.55f,0);marker.transform.localScale=Vector3.one*.18f;
            var renderer=marker.AddComponent<SpriteRenderer>();renderer.sprite=sprite;renderer.sortingLayerName="Foreground";renderer.sortingOrder=90;marker.AddComponent<DemoInteractionMarker>();
        }

        void BuildHomeInterior()
        {
            homeInteriorRoot=new GameObject("玩家住宅室内");
            homeRoom=homeInteriorRoot.AddComponent<DemoHomeInterior>();homeRoom.Build(homeInteriorCenter,0);homeInteriorExit=homeRoom.Exit;
            CreateHomeExitMarker();
            homeInteriorRoot.SetActive(false);
        }

        void CreateHomeExitMarker()
        {
            var roomMarkerSprite=markerSpriteForRoom();
            if(roomMarkerSprite!=null)
            {
                var marker=new GameObject("住宅出口标记");marker.transform.SetParent(homeInteriorRoot.transform,false);marker.transform.position=(Vector3)homeInteriorExit+Vector3.up*.15f;marker.transform.localScale=Vector3.one*.2f;var sr=marker.AddComponent<SpriteRenderer>();sr.sprite=roomMarkerSprite;sr.sortingLayerName="Foreground";sr.sortingOrder=80;marker.AddComponent<DemoInteractionMarker>();
            }
        }

        void RebuildHomeInterior(int layout)
        {
            if(!homeRoom)return;homeRoom.Build(homeInteriorCenter,layout==3?3:Mathf.Abs(layout)%3);homeInteriorExit=homeRoom.Exit;CreateHomeExitMarker();
        }

        Sprite markerSpriteForRoom()
        {
            if(ui==null||!ui.interactionMarker)return null;
            if(!interactionMarkerSprite)interactionMarkerSprite=Sprite.Create(ui.interactionMarker,new Rect(0,0,ui.interactionMarker.width,ui.interactionMarker.height),new Vector2(.5f,.08f),220);
            return interactionMarkerSprite;
        }

        void EnterHomeInterior(bool startingDay=false)
        {
            if(!homeInteriorRoot)return;if(startingDay)activeHomeOwnerId=-1;panel=Panel.None;inHomeInterior=true;homeInteriorRoot.SetActive(true);Place(PlayerCombatant,homeInteriorCenter+Vector2.down*.8f);
            if(cityCamera)cityCamera.SetRoomView(homeInteriorCenter,6.25f);
            if(startingDay)Show("从家中出发。走到下方门口即可进入城区，也可以按 E 离开。",6);
        }

        void ExitHomeInterior()
        {
            int visited=activeHomeOwnerId;Vector2 exterior=visited>=0&&visited<homes.Count?homes[visited]:visited==-2&&mortuaryDoor?(Vector2)mortuaryDoor.transform.position:homeExteriorPosition;inHomeInterior=false;if(homeInteriorRoot)homeInteriorRoot.SetActive(false);Place(PlayerCombatant,FindOpen(exterior));if(visited>=0){var owner=BossState(visited);var resident=CombatantById(visited);if(owner!=null&&owner.staysHomeTonight&&resident&&resident.Alive)resident.gameObject.SetActive(false);}activeHomeOwnerId=-1;if(cityCamera)cityCamera.ClearRoomView();Show(visited==-2?"已离开停尸房":"已离开住宅");
        }
        void OnDestroy(){Time.timeScale=1;if(agentDecisionService)agentDecisionService.CancelPendingRequests(true);if(mapTexture){mapTexture.Release();Destroy(mapTexture);}if(nightVisionMask)Destroy(nightVisionMask);if(overlayPixel)Destroy(overlayPixel);if(interactionMarkerSprite)Destroy(interactionMarkerSprite);if(debugSprite){var texture=debugSprite.texture;Destroy(debugSprite);if(texture)Destroy(texture);}ui?.Dispose();}

        void RestartToMainMenu()
        {
            transitionLoading=false;transitionLoadingText="";Time.timeScale=1;CancelAgentRequests();StopAllCoroutines();UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        }

        void Update()
        {
            EnsureRuntimeServices();
            if(!PlayerCombatant)return;
            float targetNight=gameStarted&&Phase==DemoPhase.Night?.48f:0f;nightOverlayAlpha=Mathf.MoveTowards(nightOverlayAlpha,targetNight,Time.unscaledDeltaTime*.45f);
            if(cityPlayer)cityPlayer.InputBlocked=!gameStarted||transitionLoading||panel!=Panel.None||Phase==DemoPhase.GameOver||Phase==DemoPhase.Complete;
            if(!gameStarted)return;
            if(transitionLoading)return;
            if(tutorialMode)UpdateTutorialMode();else UpdateExtendedSimulation();
            if(!tutorialMode&&Phase==DemoPhase.Day&&!Player.awaitingMurderVerdict){ClockMinutes+=Time.deltaTime*Database.gameMinutesPerRealSecond;if(ClockMinutes>=Database.dayEndHour*60)StartNight();}
            else if(!tutorialMode&&Phase==DemoPhase.Night)
            {
                NightRemaining=Mathf.Max(0,NightRemaining-Time.deltaTime);
                if(Time.time>=remoteCombatAt){remoteCombatAt=Time.time+Database.remoteCombatStepSeconds;SimulateRemoteCombat();}
                if(NightRemaining<=0)StartNextDay();
            }
            if(!PlayerCombatant.Alive){HandleHotkeys();return;}
            if(inHomeInterior&&homeRoom)
            {
                Vector2 position=PlayerCombatant.transform.position;
                if(homeRoom.AtExit(position)&&panel==Panel.None)ExitHomeInterior();
                else if(!homeRoom.WalkBounds.Contains(position)){var bounds=homeRoom.WalkBounds;Place(PlayerCombatant,new Vector2(Mathf.Clamp(position.x,bounds.xMin,bounds.xMax),Mathf.Clamp(position.y,bounds.yMin,bounds.yMax)));}
            }
            if(!inHomeInterior){Player.positionX=PlayerCombatant.transform.position.x;Player.positionY=PlayerCombatant.transform.position.y;}
            if(Phase==DemoPhase.Day)foreach(var state in Bosses)if(!string.IsNullOrEmpty(state.pendingTrackedArea)&&ClockMinutes>=state.trackedAreaRevealAt){state.playerKnownArea=state.pendingTrackedArea;state.pendingTrackedArea="";}
            if(Player.painkillerUntil>0)Player.painkillerUntil=Mathf.Max(0,Player.painkillerUntil-Time.deltaTime);
            cityPlayer.SetRuntimeMoveSpeed(Database.playerMoveSpeed*Player.agility*(Player.painkillerUntil>0?1.1f:1f));
            foreach(var corpse in corpses.Where(x=>x.looted&&x.victim&&Time.time-x.lootedAt>Database.corpseAfterLootSeconds).ToArray())corpse.victim.gameObject.SetActive(false);
            if(cityPlayer.InputDirection.sqrMagnitude>.01f)PlayerCombatant.SetFacing(cityPlayer.InputDirection);
            UpdateNightVisibility();
            HandleHotkeys();
        }

        void EnsureRuntimeServices()
        {
            if(!cityPlayer)cityPlayer=FindObjectOfType<CityPlayer>();
            if(!PlayerCombatant||combatants.Count<(Bosses==null?1:Bosses.Length+1))
            {
                combatants.Clear();combatants.AddRange(FindObjectsOfType<DemoCombatant>(true));PlayerCombatant=combatants.FirstOrDefault(x=>x&&x.isPlayer);
                bossControllers.Clear();bossControllers.AddRange(FindObjectsOfType<DemoBossController>(true).Where(x=>x&&x.state!=null).OrderBy(x=>x.state.id));
                worldActors.Clear();worldActors.AddRange(FindObjectsOfType<DemoWorldActor>(true));
            }
            if(pathfinder==null)pathfinder=new DemoGridPathfinder(8);if(decisionProvider==null)decisionProvider=new DemoOfflineDecisionProvider();if(agentDecisionService==null){agentDecisionService=GetComponent<AgentDecisionService>();if(agentDecisionService==null)agentDecisionService=gameObject.AddComponent<AgentDecisionService>();}if(agentDecisionValidator==null)agentDecisionValidator=new AgentDecisionValidator(this);
        }

        void HandleHotkeys()
        {
            if((panel==Panel.Conversation||panel==Panel.Location)&&GUIUtility.keyboardControl!=0){if(Input.GetKeyDown(KeyCode.Escape))panel=Panel.None;return;}
            if(Input.GetKeyDown(KeyCode.UpArrow))PlayerAttack(Vector2.up);
            if(Input.GetKeyDown(KeyCode.DownArrow))PlayerAttack(Vector2.down);
            if(Input.GetKeyDown(KeyCode.LeftArrow))PlayerAttack(Vector2.left);
            if(Input.GetKeyDown(KeyCode.RightArrow))PlayerAttack(Vector2.right);
            if(Input.GetKeyDown(KeyCode.E))TryInteract();
            if(Input.GetKeyDown(KeyCode.F))TryLoot();
            if(Input.GetKeyDown(KeyCode.I))panel=panel==Panel.Inventory?Panel.None:Panel.Inventory;
            if(Input.GetKeyDown(KeyCode.J))panel=panel==Panel.Journal?Panel.None:Panel.Journal;
            if(Input.GetKeyDown(KeyCode.M))panel=panel==Panel.Map?Panel.None:Panel.Map;
            if(Input.GetKeyDown(KeyCode.H))panel=panel==Panel.Help?Panel.None:Panel.Help;
            if(Input.GetKeyDown(KeyCode.B))panel=panel==Panel.Status?Panel.None:Panel.Status;
            if(Input.GetKeyDown(KeyCode.K))ReportNearestCase();
            if(Input.GetKeyDown(KeyCode.BackQuote))panel=panel==Panel.Debug?Panel.None:Panel.Debug;
            if(Input.GetKeyDown(KeyCode.Escape))panel=Panel.None;
            if(!tutorialMode&&Input.GetKeyDown(KeyCode.F5))SaveGame();
            if(!tutorialMode&&Input.GetKeyDown(KeyCode.F9))LoadGame();
            for(int i=0;i<6;i++)if(Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1+i)))UseQuickSlot(i);
        }

        void PlayerAttack(Vector2 direction)
        {
            if(panel!=Panel.None||Phase==DemoPhase.GameOver||Phase==DemoPhase.Complete)return;
            if(Player.mask=="隐身面具"){Player.mask="无";Player.invisibilitySpentTonight=true;if(PlayerCombatant.display)PlayerCombatant.display.color=Color.white;}
            PlayerCombatant.SetFacing(direction);PerformAttack(PlayerCombatant,direction);
        }

        public void PerformAttack(DemoCombatant source,Vector2 direction)
        {
            var config=Database.Weapon(source.weapon);if(config==null||!source.Alive)return;
            if(!source.armed){PerformUnarmedAttack(source,direction);return;}
            if(Time.time-source.LastAttackTime<config.cooldown)return;
            source.LastAttackTime=Time.time;direction=direction.normalized;source.facing=direction;AttacksResolved++;int attackGroup=++volleySequence;
            int damage=Mathf.RoundToInt(config.damage*source.strength);
            if(config.weapon==DemoWeapon.Pistol||config.weapon==DemoWeapon.Blowdart||config.weapon==DemoWeapon.Shotgun)
            {
                int count=config.projectileCount;float start=count==1?0:-config.spread*.5f;float step=count<=1?0:config.spread/(count-1);
                for(int i=0;i<count;i++)SpawnProjectile(source,Quaternion.Euler(0,0,start+step*i)*direction,config,damage,attackGroup);
            }
            else if(config.weapon==DemoWeapon.Mine)PlaceMine(source,config,damage,attackGroup);
            else
            {
                if(config.weapon==DemoWeapon.Dagger)
                {
                    var playerController=source.GetComponent<CityPlayer>();var bossController=source.GetComponent<DemoBossController>();
                    if(playerController)playerController.BeginLunge(direction,config.lungeDistance,config.lungeDuration);
                    else if(bossController)bossController.BeginLunge(direction,config.lungeDistance,config.lungeDuration);
                }
                foreach(var hit in Physics2D.OverlapCircleAll(source.transform.position,config.range))
                {
                    var target=hit.GetComponent<DemoCombatant>();if(!target||target==source||!target.Alive||!CanDamage(source,target))continue;
                    Vector2 toward=((Vector2)target.transform.position-(Vector2)source.transform.position);if(toward.sqrMagnitude<.001f)continue;
                    if(Vector2.Angle(direction,toward)>config.angle*.5f)continue;
                    if(Physics2D.Linecast(source.transform.position,target.transform.position,1<<8).collider)continue;
                    target.TakeDamage(damage,source,toward,attackGroup,config.weapon);
                    if(config.weapon==DemoWeapon.Baton&&UnityEngine.Random.value<.3f)target.Stun(.65f);
                }
                SpawnFlash(config.weapon,source.transform.position,direction,config);
            }
        }

        void PerformUnarmedAttack(DemoCombatant source,Vector2 direction)
        {
            const float cooldown=.7f,range=.82f;if(Time.time-source.LastAttackTime<cooldown)return;source.LastAttackTime=Time.time;direction=direction.normalized;source.SetFacing(direction);AttacksResolved++;int group=++volleySequence;
            foreach(var hit in Physics2D.OverlapCircleAll(source.transform.position,range))
            {var target=hit.GetComponent<DemoCombatant>();if(!target||target==source||!target.Alive||!CanDamage(source,target))continue;Vector2 toward=(Vector2)target.transform.position-(Vector2)source.transform.position;if(toward.sqrMagnitude<.001f||Vector2.Angle(direction,toward)>55||Physics2D.Linecast(source.transform.position,target.transform.position,1<<8).collider)continue;target.TakeDamage(Mathf.Max(3,Mathf.RoundToInt(6*source.strength)),source,toward,group);}
        }

        void SpawnProjectile(DemoCombatant source,Vector2 direction,WeaponConfig config,int damage,int volley)
        {
            var go=new GameObject(config.displayName+"弹体");go.transform.position=source.transform.position+(Vector3)(direction*.55f);
            float angle=Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg;go.transform.rotation=Quaternion.Euler(0,0,angle+(config.weapon==DemoWeapon.Pistol||config.weapon==DemoWeapon.Shotgun?180:0));
            var sr=go.AddComponent<SpriteRenderer>();sr.sprite=config.weapon==DemoWeapon.Blowdart?(dart?dart:debugSprite):(bullet?bullet:debugSprite);sr.color=(bullet||dart)?Color.white:new Color(1,.15f,.1f);sr.sortingLayerName="Foreground";sr.sortingOrder=7;
            go.transform.localScale=config.weapon==DemoWeapon.Blowdart?new Vector3(.7f,.25f,1):new Vector3(.55f,.22f,1);
            var rb=go.AddComponent<Rigidbody2D>();rb.bodyType=RigidbodyType2D.Kinematic;rb.gravityScale=0;
            var projectile=go.AddComponent<DemoProjectile>();projectile.owner=source;projectile.velocity=direction*config.projectileSpeed;projectile.damage=damage;projectile.volleyId=volley;projectile.weapon=config.weapon;projectile.life=config.range/config.projectileSpeed;
        }

        void PlaceMine(DemoCombatant source,WeaponConfig config,int damage,int attackGroup)
        {
            if(source.isPlayer&&Player.mines<=0){Show("没有可用地雷");return;}
            if(mines.Count(x=>x&&x.owner==source)>=3){Show("每人最多同时布置3枚地雷");return;}
            SpawnMine(source,(Vector2)source.transform.position+source.facing.normalized*.75f,damage,attackGroup,1,config.range);
            if(source.isPlayer&&Player.mines>0)Player.mines--;
        }
        public bool CanPlaceMine(DemoCombatant source)=>source&&source.armed&&source.weapon==DemoWeapon.Mine&&(!source.isPlayer||Player.mines>0)&&mines.Count(x=>x&&x.owner==source)<3;
        DemoMine SpawnMine(DemoCombatant source,Vector2 position,int damage,int attackGroup,float armDelay,float radius)
        {
            var go=new GameObject("地雷");go.transform.position=position;var sr=go.AddComponent<SpriteRenderer>();sr.sprite=mine?mine:debugSprite;sr.color=mine?Color.white:Color.red;sr.sortingLayerName="Props";sr.sortingOrder=5;go.transform.localScale=new Vector3(.8f,.55f,1);
            var placed=go.AddComponent<DemoMine>();placed.owner=source;placed.damage=damage;placed.attackGroup=attackGroup;placed.armAt=Time.time+Mathf.Max(0,armDelay);placed.radius=radius;mines.Add(placed);return placed;
        }

        public void ExplodeMine(DemoMine placed,DemoCombatant trigger)
        {
            foreach(var hit in Physics2D.OverlapCircleAll(placed.transform.position,placed.radius))
            {var target=hit.GetComponent<DemoCombatant>();if(target&&target.Alive&&CanDamage(placed.owner,target)&&!Physics2D.Linecast(placed.transform.position,target.transform.position,1<<8).collider)target.TakeDamage(placed.damage,placed.owner,(Vector2)target.transform.position-(Vector2)placed.transform.position,placed.attackGroup,DemoWeapon.Mine);}
            var fx=EnemyAttackEffect.Spawn(explosion?explosion:debugSprite,placed.transform.position,0,new Vector2(3,3),EnemyAttackEffect.Kind.Flash,.55f);fx.preserveFootprint=true;mines.Remove(placed);Destroy(placed.gameObject);
        }

        void SpawnFlash(DemoWeapon weapon,Vector2 origin,Vector2 direction,WeaponConfig config)
        {
            Sprite sprite=weapon==DemoWeapon.Baton?electric:weapon==DemoWeapon.Hammer?hammer:slash;if(!sprite)sprite=debugSprite;
            float width=2*config.range*Mathf.Sin(config.angle*.5f*Mathf.Deg2Rad);float angle=Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg+(weapon==DemoWeapon.Baton?180:0);
            Vector2 size=(weapon==DemoWeapon.Dagger||weapon==DemoWeapon.Machete)?Vector2.one*config.range*2:new Vector2(config.range,Mathf.Max(.35f,width));
            var fx=EnemyAttackEffect.Spawn(sprite,origin+direction*(config.range*.5f),angle,size,EnemyAttackEffect.Kind.Flash,.35f);fx.preserveFootprint=true;
        }

        public bool CanDamage(DemoCombatant source,DemoCombatant target)
        {
            if(!source||!target||source==target)return false;
            if(IsZombie(target))return true;
            if(source.isPlayer&&target.entityId>=0&&Bosses[target.entityId].allied&&Player.mask=="合作面具"&&Bosses[target.entityId].mask=="合作面具")return false;
            if(target.isPlayer&&source.entityId>=0&&Bosses[source.entityId].allied&&Player.mask=="合作面具"&&Bosses[source.entityId].mask=="合作面具")return false;
            if(source.entityId>=0&&target.entityId>=0)
            {var relation=GetRelationship(source.entityId,target.entityId);if(relation!=null&&relation.allied&&Bosses[source.entityId].mask=="合作面具"&&Bosses[target.entityId].mask=="合作面具")return false;}
            return true;
        }
        public bool RegisterVolleyHit(int volley,DemoCombatant target)
        {
            if(volleyHits.Count>512)
            {
                foreach(var old in volleyHits.Where(x=>Time.time-x.Value.firstHitAt>10f).Select(x=>x.Key).ToArray())volleyHits.Remove(old);
            }
            long key=((long)volley<<32)|(uint)target.GetInstanceID();var counter=volleyHits.TryGetValue(key,out var previous)?previous:new VolleyHitCounter{firstHitAt=Time.time};
            if(counter.count>=3)return false;counter.count++;volleyHits[key]=counter;return true;
        }

        public void SpawnDamageNumber(Vector2 point,int amount)
        {
            var go=new GameObject("Damage "+amount);go.transform.position=point+Vector2.up*.8f;var text=go.AddComponent<TextMesh>();text.text="-"+amount;text.fontSize=48;text.characterSize=.08f;text.anchor=TextAnchor.MiddleCenter;text.color=new Color(1,.25f,.2f);var renderer=text.GetComponent<MeshRenderer>();renderer.sortingLayerName="Foreground";renderer.sortingOrder=20;go.AddComponent<DemoFloatingText>();
        }

        public void OnDamageApplied(DemoCombatant victim,DemoCombatant source,int amount)
        {
            if(!victim||!source||amount<=0)return;
            if(source.entityId>=0&&Bosses[source.entityId].isZombie)
            {
                if(victim.isPlayer)Player.fate-=5;else if(victim.entityId>=0)Bosses[victim.entityId].fate-=5;
            }
            else if(source.isPlayer&&Player.isZombie&&victim.entityId>=0)Bosses[victim.entityId].fate-=5;
            bool betrayal=false;
            if(source.entityId>=0&&victim.entityId>=-1)
            {
                var relation=GetRelationship(victim.entityId,source.entityId);betrayal=relation!=null&&relation.allied;
                if(relation!=null){relation.affinity=Mathf.Max(-100,relation.affinity-(betrayal?55:12));relation.trust=Mathf.Max(0,relation.trust-(betrayal?60:22));relation.suspicion=Mathf.Min(100,relation.suspicion+(betrayal?65:28));relation.allied=false;relation.revengeTarget=betrayal;}
                var reverse=GetRelationship(source.entityId,victim.entityId);if(reverse!=null&&betrayal){reverse.allied=false;reverse.affinity=Mathf.Min(reverse.affinity,-35);reverse.trust=Mathf.Max(0,reverse.trust-35);reverse.suspicion=Mathf.Min(100,reverse.suspicion+25);}
            }
            if(victim.entityId>=0)
            {
                if(victim.Alive)
                {
                    Vector2 impactDirection=(Vector2)source.transform.position-(Vector2)victim.transform.position;
                    if(impactDirection.sqrMagnitude>.001f)victim.SetFacing(impactDirection);
                }
                var state=BossState(victim.entityId);int attackerId=source.isPlayer?-1:source.entityId;string eventType=betrayal?"BETRAYAL":"ATTACKED";
                int perceivedAttacker=PerceivedEventEntity(victim,attackerId,CanPerceive(victim,source),Phase);string attackerName=perceivedAttacker==-99?"一名无法确认身份的人":KnownEntityName(state.id,perceivedAttacker);
                AddAgentMemory(state,eventType,perceivedAttacker,AreaName(victim.transform.position),betrayal?attackerName+"背叛合作并攻击了我。":attackerName+"攻击了我，造成 "+amount+" 点伤害。");
                if(betrayal){state.revengeTargetId=attackerId;var revenge=GetRelationship(state.id,attackerId);if(revenge!=null)revenge.revengeTarget=true;}
                var controller=bossControllers.FirstOrDefault(x=>x&&x.state==state);if(controller)controller.RequestReplan(betrayal?AgentDecisionTrigger.Betrayed:state.hp<=state.maxHp*.4f?AgentDecisionTrigger.SeriousInjury:AgentDecisionTrigger.Attacked,attackerId);
            }
            if(source.entityId>=0){int subjectId=victim.isPlayer?-1:victim.entityId;AddAgentMemory(BossState(source.entityId),betrayal?"BETRAYAL":"ATTACKED_OTHER",subjectId,AreaName(source.transform.position),betrayal?"我主动撕毁合作并攻击了"+KnownEntityName(source.entityId,subjectId)+"。":"我攻击了"+KnownEntityName(source.entityId,subjectId)+"。");}
            if(betrayal)SyncRelationshipFlags();
        }

        public void OnCombatantDied(DemoCombatant victim,DemoCombatant killer)
        {
            if(!systemExecution)CreateMurderCase(victim,killer);
            victim.GetComponent<Rigidbody2D>().velocity=Vector2.zero;var col=victim.GetComponent<Collider2D>();if(col)col.enabled=false;if(victim.display)victim.display.color=new Color(.45f,.45f,.48f,.85f);
            var bossAI=victim.GetComponent<DemoBossController>();if(bossAI)bossAI.enabled=false;var actor=victim.GetComponent<DemoWorldActor>();if(actor){actor.CancelAlarm();actor.enabled=false;}
            RememberDeath(victim,killer);
            if(victim.isPlayer)
            {
                if(killer&&killer.entityId>=0)
                {
                    var killerState=BossState(killer.entityId);
                    if(killerState!=null&&killerState.isRevenant&&killerState.revengeTargetId==-1)CompleteRevenge(killerState);
                }
                if(Phase==DemoPhase.Night&&!Player.isZombie&&!Player.isRevenant)
                {
                    Player.pendingRevenant=true;Player.awaitingMurderVerdict=true;Player.skipNextNight=false;Player.deathDay=Day;Player.revengeTargetId=killer?(killer.entityId>=0?killer.entityId:-99):-99;
                    var playerCase=murderCases.LastOrDefault(x=>x.victimId==-1&&x.day==Day&&!x.resolved);
                    bool sawKiller=killer&&CanPerceive(victim,killer);
                    Player.lastWords=!sawKiller?"我没有看清袭击者。":playerCase!=null&&playerCase.killerAnonymous?"我只看见一个完全无法辨认的人。":playerCase!=null?"我只看清凶手像是"+AppearanceGroupLabel(playerCase.visibleKillerGroup)+"。":"我没有看清袭击者。";
                    deathHistory.Add(new DeathRecordState{victimId=-1,killerId=Player.revengeTargetId,day=Day,atNight=true,positionX=victim.transform.position.x,positionY=victim.transform.position.y});
                    panel=Panel.None;if(cityPlayer)cityPlayer.enabled=false;Show("你在夜晚死亡。明天将跳过行动阶段，在审判中留下遗言并指认真凶。",999);return;
                }
                EndPlayerRun(Player.isRevenant?"孽种再次死亡，本轮结束。":"你已死亡。本轮结束，可读取存档或重新开始。");return;
            }
            bool killedLaw=victim.isLaw||(victim.entityId>=0&&Bosses[victim.entityId].isMayor);
            if(killedLaw&&killer)
            {if(killer.isPlayer){Player.fate=0;Player.mayorKillerDebt=true;Player.mayorKilledDay=Day;}else if(killer.entityId>=0){Bosses[killer.entityId].fate=0;Bosses[killer.entityId].mayorKillerDebt=true;Bosses[killer.entityId].mayorKilledDay=Day;}}
            if(Phase==DemoPhase.Day&&killer&&killer.isPlayer)
            {
                Player.fate=Mathf.Max(0,Player.fate-Database.dayMurderFatePenalty);int callers=StartCivilianAlarms(victim.transform.position,killer);Show("白天杀人：命运-"+Database.dayMurderFatePenalty+(callers>0?"，有市民开始8秒报警":"，暂时没有市民目击"),8);
            }
            if(victim.entityId>=0)
            {
                var state=Bosses[victim.entityId];state.alive=false;state.hp=0;state.deathDay=Day;state.diedAtNight=Phase==DemoPhase.Night;
                if(killer&&killer.isPlayer)state.playerKnowsDead=true;else if(PlayerCombatant&&PlayerCombatant.Alive&&Vector2.Distance(PlayerCombatant.transform.position,victim.transform.position)<Database.visibleCombatRadius&&!Physics2D.Linecast(PlayerCombatant.transform.position,victim.transform.position,1<<8).collider)state.playerKnowsDead=true;
                int resolvedBossGain=0;
                bool violent=killer&&(killer.isPlayer?Player.trait==DemoTrait.Violence:killer.entityId>=0&&Bosses[killer.entityId].trait==DemoTrait.Violence);
                bool blocked=Phase==DemoPhase.Night&&WitnessedByLaw(victim.transform.position)&&!violent;
                int killerId=killer?(killer.isPlayer?-1:killer.entityId):-99;
                var saved=new DeathRecordState{victimId=state.id,killerId=killerId,day=Day,atNight=Phase==DemoPhase.Night,witnessedByLaw=blocked,victimWasLaw=killedLaw,playerKnewName=state.playerKnowsName,victimKnewPlayer=state.knowsPlayerName,positionX=victim.transform.position.x,positionY=victim.transform.position.y};
                deathHistory.Add(saved);var record=new CorpseRecord{victim=victim,killer=killer,state=state,diedAt=Time.time,blockedByLaw=blocked,saved=saved};corpses.Add(record);
                if(killer&&killer.isPlayer&&Player.trait!=DemoTrait.Killer)Player.sanity=Mathf.Max(0,Player.sanity-Database.murderSanityPenalty);
                // Seeing the player's face or clothes does not reveal the player's real name.
                // Exact visual evidence is already stored by the murder observation pipeline.
                if(killer&&killer.entityId>=0)
                {
                    var ks=Bosses[killer.entityId];var knows=GetRelationship(ks.id,state.id);var mutual=GetRelationship(state.id,ks.id);int gain=!killedLaw&&knows!=null&&knows.knowsName?Mathf.RoundToInt(state.fate*(mutual!=null&&mutual.knowsName?1f:.5f)):0;if(blocked)gain=0;resolvedBossGain=gain;ks.fate=Mathf.Min(999,ks.fate+gain);if(ks.trait!=DemoTrait.Killer)ks.sanity=Mathf.Max(0,ks.sanity-20);
                    if(ks.isRevenant&&ks.revengeTargetId==state.id)CompleteRevenge(ks);
                    if(ks.mayorKillerDebt&&Day>ks.mayorKilledDay&&knows!=null&&knows.knowsName){ks.mayorKillerDebt=false;ks.fate=Mathf.Max(20,ks.fate);}
                }
                if(killer&&killer.isPlayer&&Player.mayorKillerDebt&&Day>Player.mayorKilledDay&&state.playerKnowsName){Player.mayorKillerDebt=false;Player.fate=Mathf.Max(20,Player.fate);}
                if(killer&&killer.isPlayer&&Player.isRevenant&&Player.revengeTargetId==state.id)CompletePlayerRevenge();
                if(Phase==DemoPhase.Night&&resolvedBossGain>0&&Player.trait==DemoTrait.Peeping&&killer!=PlayerCombatant&&PlayerCombatant.Alive&&Vector2.Distance(PlayerCombatant.transform.position,victim.transform.position)<Database.lawWitnessRadius&&!Physics2D.Linecast(PlayerCombatant.transform.position,victim.transform.position,1<<8).collider)
                {Player.fate=Mathf.Min(999,Player.fate+Mathf.RoundToInt(resolvedBossGain*.1f));saved.peeperId=-1;}
            }
            if(tutorialMode)TutorialOnCombatantDied(victim,killer);
        }

        void EndPlayerRun(string reason)
        {
            Phase=DemoPhase.GameOver;transitionLoading=false;transitionLoadingText="";Time.timeScale=1;readyLlmDecisions.Clear();CancelAgentRequests();panel=Panel.None;if(cityPlayer)cityPlayer.enabled=false;if(PlayerCombatant){var body=PlayerCombatant.GetComponent<Rigidbody2D>();if(body)body.velocity=Vector2.zero;}Show(reason,999);
        }

        int StartCivilianAlarms(Vector2 point,DemoCombatant killer)
        {
            float radius=Player.job==DemoJob.Cleaner?Database.cleanerWitnessRadius:Database.civilianWitnessRadius;int count=0;
            foreach(var actor in worldActors.Where(a=>a&&a.combatant.Alive&&!a.law))if(Vector2.Distance(actor.transform.position,point)<radius&&!Physics2D.Linecast(actor.transform.position,point,1<<8).collider){actor.BeginAlarm(killer);count++;}
            return count;
        }
        public void CompleteAlarm(DemoCombatant killer,DemoWorldActor caller)
        {
            if(killer&&killer.isPlayer){SalaryBlockedNextDay=true;Show("市民报警成功：下一天工作收入为0",8);}
        }
        bool WitnessedByLaw(Vector2 point)
        {
            if(worldActors.Any(a=>a&&a.gameObject.activeInHierarchy&&a.combatant.Alive&&a.law&&Vector2.Distance(a.transform.position,point)<Database.lawWitnessRadius&&!Physics2D.Linecast(a.transform.position,point,1<<8).collider))return true;
            return Bosses.Any(b=>b.alive&&b.isMayor&&CombatantById(b.id)&&CombatantById(b.id).gameObject.activeInHierarchy&&Vector2.Distance(CombatantById(b.id).transform.position,point)<Database.lawWitnessRadius&&!Physics2D.Linecast(CombatantById(b.id).transform.position,point,1<<8).collider);
        }
        public BossRuntimeState BossState(int id)=>Bosses!=null&&id>=0&&id<Bosses.Length?Bosses[id]:null;
        public void SyncBossHealth(int id,int hp){var state=BossState(id);if(state!=null)state.hp=hp;}
        public void SyncBossArmor(int id,int armor){var state=BossState(id);if(state!=null)state.armor=armor;}
        public void AddAgentMemory(BossRuntimeState state,string eventType,int subjectId,string location,string text)
        {
            if(state==null||string.IsNullOrWhiteSpace(text))return;AgentContextBuilder.EnsureMemory(state);
            int minute=Phase==DemoPhase.Day?Mathf.RoundToInt(ClockMinutes):Mathf.RoundToInt(Database.dayEndHour*60+Database.nightSeconds-NightRemaining);
            float importance=AgentContextBuilder.MemoryImportance(eventType);var duplicate=state.recentEvents.LastOrDefault(x=>x.eventType==eventType&&x.subjectId==subjectId&&x.location==location&&x.day==Day&&Mathf.Abs(x.minute-minute)<=20);
            if(duplicate!=null){duplicate.minute=minute;duplicate.text=text;duplicate.importance=Mathf.Max(duplicate.importance,importance);duplicate.occurrences=Mathf.Max(1,duplicate.occurrences)+1;}
            else state.recentEvents.Add(new AgentMemoryEvent(Day,minute,eventType,subjectId,location,text,importance));
            while(state.recentEvents.Count>30)
            {
                var disposable=state.recentEvents.OrderBy(x=>x.importance*100+x.day*3+x.minute/480f).First();state.recentEvents.Remove(disposable);
            }
        }

        string KnownEntityName(int observerId,int subjectId)
        {
            if(subjectId==-99)return "不知道是谁";
            if(subjectId==-1){var relation=GetRelationship(observerId,-1);return relation!=null&&relation.knowsName?Player.displayName:"陌生玩家";}
            var state=BossState(subjectId);if(state==null)return subjectId<=-100?"城市人员":"不知道是谁";var known=GetRelationship(observerId,subjectId);return known!=null&&known.knowsName?state.displayName:CharacterRoleName(state.characterIndex)+"（"+SkinToneName(state.skinIndex)+"，姓名未知）";
        }

        public bool AgentCanIdentifyVisible(DemoCombatant observer,DemoCombatant subject)
        {
            if(!observer||!subject||!CanPerceive(observer,subject))return false;
            if(Phase!=DemoPhase.Night)return true;
            int observerId=observer.isPlayer?-1:observer.entityId,subjectId=subject.isPlayer?-1:subject.entityId;var relation=GetRelationship(observerId,subjectId);
            string observerMask=observer.isPlayer?Player.mask:BossState(observer.entityId)?.mask;string subjectMask=subject.isPlayer?Player.mask:BossState(subject.entityId)?.mask;
            return relation!=null&&relation.allied&&observerMask=="合作面具"&&subjectMask=="合作面具";
        }

        public string AgentContextEntityLabel(int observerId,int subjectId)
        {
            if(subjectId==-1)
            {
                var relation=GetRelationship(observerId,-1);if(relation!=null&&relation.knowsName)return Player.displayName;
                return Phase==DemoPhase.Night?"西装男（肤色未知，姓名未知）":"西装男（"+SkinToneName(Player.identitySkinIndex)+"，姓名未知）";
            }
            var subject=BossState(subjectId);if(subject==null)return "不知道是谁";var known=GetRelationship(observerId,subjectId);if(known!=null&&known.knowsName)return subject.displayName;
            return CharacterRoleName(subject.characterIndex)+"（"+(Phase==DemoPhase.Night?"肤色未知":SkinToneName(subject.skinIndex))+"，姓名未知）";
        }

        void RememberDeath(DemoCombatant victim,DemoCombatant killer)
        {
            int victimId=victim.isPlayer?-1:victim.entityId;int killerId=killer?(killer.isPlayer?-1:killer.entityId):-99;string location=AreaName(victim.transform.position);
            if(killerId>=0)
            {
                var killerState=BossState(killerId);AddAgentMemory(killerState,"KILLED",victimId,location,"我杀死了"+KnownEntityName(killerId,victimId)+"。");if(killerId<bossControllers.Count&&bossControllers[killerId])bossControllers[killerId].RequestReplan(AgentDecisionTrigger.CombatEnded);
            }
            // The murder event is distributed once by CreateMurderCase using each observer's real
            // sight cone and hearing radius. Duplicating it here used to give people behind the killer
            // impossible "eyewitness" knowledge.
        }

        public DemoCombatant CombatantById(int id)=>combatants.FirstOrDefault(x=>x&&x.entityId==id);
        public bool IsZombie(DemoCombatant value)=>value&&(value.isPlayer?Player.isZombie:value.entityId>=0&&Bosses[value.entityId].isZombie);
        public DemoCombatant FindNearbyZombie(DemoCombatant seeker,float radius)=>combatants.Where(x=>x&&x.gameObject.activeInHierarchy&&x!=seeker&&x.Alive&&IsZombie(x)&&Vector2.Distance(x.transform.position,seeker.transform.position)<=radius&&CanPerceive(seeker,x)).OrderBy(x=>Vector2.Distance(x.transform.position,seeker.transform.position)).FirstOrDefault();
        public BossDecision ChooseBossDecision(DemoCombatant self,BossRuntimeState state)
        {
            EnsureRuntimeServices();if(self==null||state==null)return new BossDecision(BossActionId.Wander,Vector2.zero,-99,4,AgentDecisionTuning.Default);
            var request=decisionProvider.Choose(this,self,state,Phase==DemoPhase.Day&&!state.isZombie);
            return BuildBossDecision(request.action,request.targetId,"",state,self,request.tuning);
        }
        BossDecision BuildBossDecision(BossActionId action,int targetId,string targetLocation,BossRuntimeState state,DemoCombatant self,AgentDecisionTuning tuning=null)
        {
            tuning=tuning??AgentDecisionTuning.Default;
            var target=CombatantById(targetId);Vector2 destination;
            CityLocation parsedLocation;bool hasLocation=Enum.TryParse(targetLocation,true,out parsedLocation);
            switch(action)
            {
                case BossActionId.Work:destination=EntrancePosition(WorkLocation(state.job));break;case BossActionId.Shop:destination=EntrancePosition(CityLocation.Shop);break;case BossActionId.Heal:destination=EntrancePosition(CityLocation.Restaurant);break;
                case BossActionId.Entertainment:destination=EntrancePosition(CityLocation.Entertainment);break;case BossActionId.Train:case BossActionId.TrainStrength:case BossActionId.TrainAgility:destination=EntrancePosition(CityLocation.Campus);break;case BossActionId.Investigate:destination=EntrancePosition(CityLocation.InternetCafe);break;
                case BossActionId.GoHome:case BossActionId.HideAtHome:case BossActionId.Hide:destination=HomeOf(state.id);break;
                case BossActionId.Flee:float fleeDistance=Mathf.Lerp(10f,5.5f,tuning.riskTolerance);Vector2 threatPosition=target?KnownTargetDestination(self,state,target):RandomNightLandmark();Vector2 away=(Vector2)self.transform.position-threatPosition;if(away.sqrMagnitude<.01f)away=UnityEngine.Random.insideUnitCircle.normalized;destination=ClampToCity((Vector2)self.transform.position+away.normalized*fleeDistance);break;
                case BossActionId.Wander:destination=hasLocation?EntrancePosition(parsedLocation):RandomDayDestination(state);break;
                case BossActionId.HealOrAvoidCombat:destination=HomeOf(state.id);break;
                case BossActionId.GoToKnownLocation:destination=hasLocation?EntrancePosition(parsedLocation):RandomNightLandmark();break;
                case BossActionId.PlaceMine:destination=hasLocation?EntrancePosition(parsedLocation):tuning.approach=="CAUTIOUS"?HomeOf(state.id):RandomNightLandmark();break;
                case BossActionId.Ambush:case BossActionId.Patrol:case BossActionId.Observe:case BossActionId.WatchFight:destination=hasLocation?EntrancePosition(parsedLocation):RandomNightLandmark();break;
                default:destination=target?KnownTargetDestination(self,state,target):(Phase==DemoPhase.Day?RandomDayDestination(state):RandomNightLandmark());break;
            }
            var rule=Database.AgentAction(action);float minHold=rule==null?4:rule.minHoldSeconds;float maxHold=rule==null?12:Mathf.Max(minHold,rule.maxHoldSeconds);float hold=Mathf.Lerp(minHold,maxHold,tuning.commitment);
            return new BossDecision(action,destination,targetId,hold,tuning);
        }
        public bool RequestLlmDecision(DemoCombatant self,BossRuntimeState state,AgentDecisionTrigger trigger,bool bypassCooldown=false)
        {
            if(agentDecisionService==null||state==null||!state.alive)return false;
            int requestEpoch=decisionEpoch;
            return agentDecisionService.RequestDecision(this,self,state,trigger,proposal=>
            {
                if(requestEpoch==decisionEpoch&&BossState(state.id)==state&&state.alive&&proposal.day==Day&&proposal.phase==Phase&&proposal.revision==state.decisionRevision)readyLlmDecisions[state.id]=proposal;
                else state.lastProviderStatus="LLM 返回已过期";
            },bypassCooldown||AgentDecisionService.IsUrgentTrigger(trigger));
        }
        public void InvalidateLlmDecision(BossRuntimeState state)
        {
            if(state==null)return;state.decisionRevision++;readyLlmDecisions.Remove(state.id);
        }
        public bool TryConsumeLlmDecision(int id,out AgentDecisionProposal proposal)
        {
            if(readyLlmDecisions.TryGetValue(id,out proposal)){readyLlmDecisions.Remove(id);return true;}return false;
        }
        public bool HasReadyLlmDecision(int id)=>readyLlmDecisions.ContainsKey(id);
        public BossDecision ValidateAgentDecision(DemoCombatant self,BossRuntimeState state,AgentDecisionProposal proposal)=>agentDecisionValidator.Validate(self,state,proposal);
        internal BossDecision ValidateAgentDecisionCore(DemoCombatant self,BossRuntimeState state,AgentDecisionProposal proposal)
        {
            AgentContextBuilder.EnsureMemory(state);
            BossDecision Fallback()=>ChooseBossDecision(self,state);
            if(proposal==null||proposal.day!=Day||proposal.phase!=Phase||proposal.revision!=state.decisionRevision)
            {state.lastDecisionSource="Local fallback";state.lastDecisionReason="LLM 计划已过期。";return Fallback();}
            bool day=Phase==DemoPhase.Day&&!state.isZombie;var rule=Database.AgentAction(proposal.action);
            if(rule==null||(day&&!rule.allowDay)||(!day&&!rule.allowNight)){state.lastDecisionSource="Local fallback";state.lastDecisionReason="模型选择了当前时段规则表中不可用的行动。";return Fallback();}
            if(!AgentContextBuilder.IsActionCurrentlyAvailable(this,self,state,rule)){state.lastDecisionSource="Local fallback";state.lastDecisionReason="模型选择的行动在当前资源、情报或目标条件下不可执行。";return Fallback();}
            if(rule.requiresTarget)
            {
                var target=CombatantById(proposal.targetId);var relation=GetRelationship(state.id,proposal.targetId);
                bool visible=CanPerceive(self,target);
                bool knows=relation!=null&&(relation.knowsName||relation.allied||relation.revengeTarget)||state.recentEvents.Any(x=>x.subjectId==proposal.targetId)||visible;
                if(!target||!target.Alive||target==self||(rule.targetMustBeKnown&&!knows)){state.lastDecisionSource="Local fallback";state.lastDecisionReason="模型目标不存在、已失效或不在角色知识范围内。";return Fallback();}
                if(!visible&&!TryGetLastKnownPosition(state,proposal.targetId,out _)){state.lastDecisionSource="Local fallback";state.lastDecisionReason="目标已离开视线且没有可追踪的最后位置。";return Fallback();}
                if(rule.targetMustBeAlly&&(relation==null||!relation.allied)){state.lastDecisionSource="Local fallback";state.lastDecisionReason=rule.actionId+" 的目标不是盟友。";return Fallback();}
                if(rule.targetMustBeRevenge&&state.revengeTargetId!=proposal.targetId){state.lastDecisionSource="Local fallback";state.lastDecisionReason=rule.actionId+" 的目标不是复仇目标。";return Fallback();}
            }
            proposal.tuning=proposal.tuning??AgentDecisionTuning.Default;
            proposal.tuning.commitment=Mathf.Clamp01(proposal.tuning.commitment);proposal.tuning.urgency=Mathf.Clamp01(proposal.tuning.urgency);proposal.tuning.riskTolerance=Mathf.Clamp01(proposal.tuning.riskTolerance);proposal.tuning.resourceBudget=Mathf.Clamp(proposal.tuning.resourceBudget,.1f,1f);
            int requiredMoney=rule.minimumMoney;
            if(proposal.action==BossActionId.Heal&&state.job==DemoJob.Chef)requiredMoney=Mathf.CeilToInt(Database.treatmentCost*.9f);
            if(proposal.action==BossActionId.Shop&&Mathf.FloorToInt(state.money*proposal.tuning.resourceBudget)<requiredMoney)requiredMoney=state.money+1;
            if(requiredMoney>state.money)
            {var correction=state.job==DemoJob.Unemployed?BossActionId.Wander:BossActionId.Work;state.lastDecisionSource="LLM";state.lastDecisionReason=proposal.reason+"（资金不足，Validator 已修正）";state.lastProviderStatus="LLM 计划经 Validator 修正";return BuildBossDecision(correction,-99,"",state,self);}
            if(proposal.action==BossActionId.Heal&&state.hp>=state.maxHp){state.lastDecisionSource="LLM";state.lastDecisionReason=proposal.reason+"（生命已满，Validator 已修正）";state.lastProviderStatus="LLM 计划经 Validator 修正";return BuildBossDecision(BossActionId.Wander,-99,"",state,self);}
            CityLocation location;
            if(!string.IsNullOrWhiteSpace(proposal.targetLocation)&&!Enum.TryParse(proposal.targetLocation,true,out location))
            {state.lastDecisionSource="Local fallback";state.lastDecisionReason="模型返回的地点不存在。";return Fallback();}
            if(!string.IsNullOrWhiteSpace(proposal.targetLocation)&&rule.allowedLocations!=null&&rule.allowedLocations.Length>0&&!rule.allowedLocations.Any(x=>string.Equals(x,proposal.targetLocation,StringComparison.OrdinalIgnoreCase)))
            {state.lastDecisionSource="Local fallback";state.lastDecisionReason="模型返回的地点不适用于该行动。";return Fallback();}
            if(proposal.action==BossActionId.GoToKnownLocation&&string.IsNullOrWhiteSpace(proposal.targetLocation))
            {state.lastDecisionSource="Local fallback";state.lastDecisionReason="GO_TO_KNOWN_LOCATION 缺少地点。";return Fallback();}
            var result=BuildBossDecision(proposal.action,proposal.targetId,proposal.targetLocation,state,self,proposal.tuning);
            result.holdSeconds=Mathf.Clamp(Mathf.Min(result.holdSeconds,Mathf.Lerp(4,proposal.replanAfterSeconds,proposal.confidence)),3,20);
            state.lastDecisionSource="LLM";state.lastDecisionReason=string.IsNullOrWhiteSpace(proposal.reason)?"模型选择了该行动。":proposal.reason;state.lastDecisionTarget=proposal.targetId==-99?(string.IsNullOrWhiteSpace(proposal.targetLocation)?AreaName(result.destination):proposal.targetLocation):DebugEntityName(proposal.targetId);state.lastProviderStatus="LLM 决策已验证";state.lastDecisionRealtime=Time.unscaledTime;
            state.lastDecisionParameters=proposal.tuning.DebugSummary;
            state.strategicGoal=proposal.strategicGoal;state.decisionConfidence=proposal.confidence;state.plannedRecheckSeconds=result.holdSeconds;if(state.lastChosenAction==proposal.action)state.repeatedActionCount++;else{state.lastChosenAction=proposal.action;state.repeatedActionCount=1;}state.consecutivePlanFailures=Mathf.Max(0,state.consecutivePlanFailures-1);
            if(!string.IsNullOrWhiteSpace(proposal.memoryNote))AddAgentMemory(state,"PLAN",proposal.targetId,AreaName(self.transform.position),proposal.memoryNote);
            return result;
        }
        public string DebugEntityName(int id){if(id==-1)return Player.displayName;var state=BossState(id);return state==null?"无":state.displayName;}
        public Vector2 HomeOf(int id)=>id>=0&&id<homes.Count?homes[id]:Vector2.zero;
        public Vector2 ClampToCity(Vector2 point)=>new Vector2(Mathf.Clamp(point.x,-54,54),Mathf.Clamp(point.y,-38,38));
        public List<Vector2> FindPath(Vector2 start,Vector2 goal)=>pathfinder==null?new List<Vector2>{goal}:pathfinder.FindPath(start,ClampToCity(goal));
        public Vector2 EntrancePosition(CityLocation location)
        {
            var entrance=CityEntrances.FirstOrDefault(x=>x.location==location);return entrance?FindOpen(entrance.transform.position):RandomDayDestination(null);
        }
        public Vector2 RandomNightLandmark()
        {
            var entrances=CityEntrances;return entrances.Length==0?Vector2.zero:FindOpen(entrances[UnityEngine.Random.Range(0,entrances.Length)].transform.position+(Vector3)UnityEngine.Random.insideUnitCircle*2);
        }
        public RelationshipState GetRelationship(int observerId,int subjectId)=>observerId< -1||subjectId< -1||observerId>=23||subjectId>=23?null:relationshipIndex[observerId+1,subjectId+1];
        public DemoCombatant FindKnownTarget(int observerId)
        {
            var ids=relationships.Where(x=>x.observerId==observerId&&x.subjectId>=-1&&x.knowsName).Select(x=>x.subjectId).OrderBy(x=>UnityEngine.Random.value);
            foreach(int id in ids){var value=CombatantById(id);if(value&&value.Alive)return value;}return null;
        }
        public DemoCombatant FindAlliedCombatant(int observerId)
        {
            var observer=CombatantById(observerId);var state=BossState(observerId);
            return relationships.Where(x=>x.observerId==observerId&&x.allied)
                .Select(x=>new{relation=x,target=CombatantById(x.subjectId)})
                .Where(x=>x.target&&x.target.Alive&&observer&&
                    (CanPerceive(observer,x.target)||state!=null&&TryGetLastKnownPosition(state,x.target.entityId,out _)))
                .OrderByDescending(x=>x.relation.affinity)
                .Select(x=>x.target).FirstOrDefault();
        }
        public DemoCombatant FindThreatTo(DemoCombatant ally,DemoCombatant helper)
        {
            foreach(var ai in bossControllers)if(ai&&ai.combatant.Alive&&ai.combatant!=helper&&
                (ai.CurrentAction==BossActionId.Hunt||ai.CurrentAction==BossActionId.Revenge)&&ai.state.currentTargetId==ally.entityId&&
                CanDamage(helper,ai.combatant)&&CanPerceive(helper,ai.combatant)&&Vector2.Distance(ai.transform.position,ally.transform.position)<=Database.visibleCombatRadius)return ai.combatant;
            var allyState=ally&&ally.entityId>=0?BossState(ally.entityId):null;
            if(allyState==null||allyState.recentEvents==null)return null;
            int marker=Phase==DemoPhase.Day?Mathf.RoundToInt(ClockMinutes):Mathf.RoundToInt(Database.dayEndHour*60+Database.nightSeconds-NightRemaining);
            var attackers=new HashSet<int>(allyState.recentEvents.Where(x=>x.day==Day&&x.subjectId>=-1&&
                (x.eventType=="ATTACKED"||x.eventType=="BETRAYAL")&&marker>=x.minute&&marker-x.minute<=20).Select(x=>x.subjectId));
            return combatants.Where(x=>x&&x.gameObject.activeInHierarchy&&x.Alive&&x!=ally&&x!=helper&&attackers.Contains(x.entityId)&&
                CanDamage(helper,x)&&CanPerceive(helper,x)&&Vector2.Distance(x.transform.position,ally.transform.position)<=Database.visibleCombatRadius)
                .OrderBy(x=>Vector2.Distance(x.transform.position,ally.transform.position)).FirstOrDefault();
        }
        public DemoCombatant FindSocialTarget(DemoCombatant self,BossRuntimeState state)
        {
            return combatants.Where(x=>x&&x.gameObject.activeInHierarchy&&x!=self&&x.Alive&&(x.isPlayer||x.entityId>=0)).OrderBy(x=>Vector2.Distance(self.transform.position,x.transform.position)+(GetRelationship(state.id,x.entityId)?.affinity??0)*-.03f).FirstOrDefault();
        }
        public bool CanPerceive(DemoCombatant observer,DemoCombatant subject)
        {
            if(!observer||!subject||!observer.gameObject.activeInHierarchy||!subject.gameObject.activeInHierarchy||!subject.Alive)return false;
            if(Phase==DemoPhase.Night&&!observer.isPlayer&&subject.isPlayer&&Player.mask=="隐身面具")return false;
            Vector2 delta=(Vector2)subject.transform.position-(Vector2)observer.transform.position;
            float distanceSquared=delta.sqrMagnitude;if(distanceSquared>Database.visibleCombatRadius*Database.visibleCombatRadius)return false;
            float facingSquared=observer.facing.sqrMagnitude;if(facingSquared>.0001f&&distanceSquared>.0001f&&Vector2.Dot(observer.facing,delta)<.5f*Mathf.Sqrt(facingSquared*distanceSquared))return false;
            return !Physics2D.Linecast(observer.transform.position,subject.transform.position,1<<8).collider;
        }
        public Vector2 KnownTargetDestination(DemoCombatant observer,BossRuntimeState state,DemoCombatant target)
        {
            if(CanPerceive(observer,target)){ObserveTarget(state,target);return target.transform.position;}
            Vector2 lastKnown;if(target&&TryGetLastKnownPosition(state,target.entityId,out lastKnown))return lastKnown;
            return Phase==DemoPhase.Day?RandomDayDestination(state):RandomNightLandmark();
        }
        public bool TryGetLastKnownPosition(BossRuntimeState state,int subjectId,out Vector2 position)
        {
            position=Vector2.zero;if(state==null)return false;
            int marker=Phase==DemoPhase.Day?Mathf.RoundToInt(ClockMinutes):Mathf.RoundToInt(Database.dayEndHour*60+Database.nightSeconds-NightRemaining);
            var sighting=(state.sightings??new List<AgentKnowledgeRecord>()).LastOrDefault(x=>x.subjectId==subjectId&&x.hasPosition&&x.day==Day&&x.phase==Phase&&
                marker>=x.minute&&marker-x.minute<=(Phase==DemoPhase.Day?15:10));
            if(sighting!=null){position=new Vector2(sighting.positionX,sighting.positionY);return true;}
            var memory=(state.recentEvents??new List<AgentMemoryEvent>()).Where(x=>x.subjectId==subjectId&&x.day==Day&&
                marker>=x.minute&&marker-x.minute<=(Phase==DemoPhase.Day?30:20)&&
                !string.IsNullOrWhiteSpace(x.location)&&IsLocatingMemoryEvent(x.eventType)).OrderBy(x=>x.minute).LastOrDefault();
            if(memory==null)return false;
            var entrance=CityEntrances.FirstOrDefault(x=>x.displayName==memory.location||string.Equals(x.location.ToString(),memory.location,StringComparison.OrdinalIgnoreCase));
            if(!entrance)return false;position=FindOpen(entrance.transform.position);return true;
        }
        public static bool IsLocatingMemoryEvent(string eventType)
        {
            switch(eventType)
            {
                case "SEEN":case "ATTACKED":case "BETRAYAL":case "ATTACKED_OTHER":case "CONVERSATION":
                case "PURCHASE":case "WORK":case "INVESTIGATED_MOVEMENT":case "COOPERATION":
                case "COOPERATION_REJECTED":case "NAME_REFUSED":case "GUARDED_CONTACT":case "WITNESSED_KILL":return true;
                default:return false;
            }
        }
        public void ObserveTarget(BossRuntimeState observer,DemoCombatant target)
        {
            if(observer==null||!target)return;int subjectId=target.isPlayer?-1:target.entityId;if(subjectId<-1)return;string area=AreaName(target.transform.position);int minute=Phase==DemoPhase.Day?Mathf.RoundToInt(ClockMinutes):Mathf.RoundToInt(Database.dayEndHour*60+Database.nightSeconds-NightRemaining);
            var last=observer.recentEvents==null?null:observer.recentEvents.LastOrDefault(x=>x.eventType=="SEEN"&&x.subjectId==subjectId);if(last!=null&&last.location==area&&last.day==Day&&minute-last.minute<30)return;
            AddAgentMemory(observer,"SEEN",subjectId,area,"我在"+area+"看见了"+KnownEntityName(observer.id,subjectId)+"。");
        }
        public BossDecision ValidateDecision(DemoCombatant self,BossRuntimeState state,BossDecision proposed)
        {
            bool day=Phase==DemoPhase.Day&&!state.isZombie;
            var rule=Database.AgentAction(proposed.action);
            if(rule!=null&&((day&&!rule.allowDay)||(!day&&!rule.allowNight)))return new BossDecision(day?BossActionId.Wander:BossActionId.Ambush,day?RandomDayDestination(state):RandomNightLandmark(),-99,8,proposed.tuning);
            if(day&&(proposed.action==BossActionId.Hunt||proposed.action==BossActionId.Flee||proposed.action==BossActionId.Ambush||proposed.action==BossActionId.PlaceMine||proposed.action==BossActionId.WatchFight||proposed.action==BossActionId.HideAtHome))return new BossDecision(BossActionId.Wander,RandomDayDestination(state),-99,8,proposed.tuning);
            if(!day&&(proposed.action==BossActionId.Work||proposed.action==BossActionId.Shop||proposed.action==BossActionId.Heal||proposed.action==BossActionId.Entertainment||proposed.action==BossActionId.Train||proposed.action==BossActionId.Investigate||proposed.action==BossActionId.Talk))return new BossDecision(BossActionId.Ambush,RandomNightLandmark(),-99,8,proposed.tuning);
            if(proposed.action==BossActionId.PlaceMine&&!CanPlaceMine(self))return new BossDecision(BossActionId.Ambush,RandomNightLandmark(),-99,8,proposed.tuning);
            if(proposed.targetId!=-99)
            {
                var target=CombatantById(proposed.targetId);if(!target||!target.Alive||target==self)return new BossDecision(day?BossActionId.Wander:BossActionId.Ambush,day?RandomDayDestination(state):RandomNightLandmark(),-99,8,proposed.tuning);
                var opinion=GetRelationship(state.id,proposed.targetId);bool social=proposed.action==BossActionId.Talk||proposed.action==BossActionId.AskName||proposed.action==BossActionId.SeekCooperation;
                if(day&&social&&opinion!=null&&(opinion.suspicion>=68||opinion.trust<18))
                {
                    Vector2 remembered;
                    if(CanPerceive(self,target)||TryGetLastKnownPosition(state,proposed.targetId,out remembered))
                        return new BossDecision(BossActionId.FollowKnownPerson,KnownTargetDestination(self,state,target),proposed.targetId,7,proposed.tuning);
                    return new BossDecision(BossActionId.Wander,RandomDayDestination(state),-99,7,proposed.tuning);
                }
            }
            proposed.destination=FindOpen(ClampToCity(proposed.destination));return proposed;
        }
        public void ResolveBossDayAction(BossRuntimeState state,BossDecision decision)
        {
            bool knewTarget=decision.targetId>=-1&&(GetRelationship(state.id,decision.targetId)?.knowsName??false);
            var tuning=decision.tuning??AgentDecisionTuning.Default;float effort=Mathf.Lerp(.75f,1.25f,tuning.commitment);
            state.busyUntilGameMinute=Mathf.Max(state.busyUntilGameMinute,ClockMinutes+BossActionMinutes(decision.action)*effort);
            switch(decision.action)
            {
                case BossActionId.Work:int pay=Mathf.RoundToInt(Wage(state.job)*effort);if(state.trait==DemoTrait.Laundering)pay*=2;state.money+=pay;RecordWorldEvent("WORK",state.id,-99,AreaName(CombatantById(state.id).transform.position),"工作赚取了 "+pay+" 元",false);break;
                case BossActionId.Heal:
                    int treatmentCost=state.job==DemoJob.Chef?Mathf.CeilToInt(Database.treatmentCost*.9f):Database.treatmentCost;int treatmentHealing=state.job==DemoJob.Nurse?Mathf.CeilToInt(Database.treatmentHealing*1.2f):Database.treatmentHealing;
                    if(state.money>=treatmentCost){state.money-=treatmentCost;state.hp=Mathf.Min(state.maxHp,state.hp+treatmentHealing);var c=CombatantById(state.id);if(c)c.hp=state.hp;}break;
                case BossActionId.Shop:
                    ResolveBossShop(state,tuning);break;
                case BossActionId.Entertainment:if(state.money>=Database.entertainmentCost){state.money-=Database.entertainmentCost;state.sanity=Mathf.Min(100,state.sanity+Mathf.RoundToInt(Database.entertainmentSanity*effort));}break;
                case BossActionId.Train:if(state.money>=Database.trainingCost){state.money-=Database.trainingCost;float gain=Mathf.Lerp(.035f,.065f,tuning.commitment);if(UnityEngine.Random.value<.5f)state.strength=Mathf.Min(1.5f,state.strength+gain);else state.agility=Mathf.Min(2f,state.agility+gain);var trained=CombatantById(state.id);if(trained){trained.strength=state.strength;trained.agility=state.agility;}}break;
                case BossActionId.TrainStrength:if(state.money>=Database.trainingCost){state.money-=Database.trainingCost;state.strength=Mathf.Min(1.5f,state.strength+Mathf.Lerp(.035f,.065f,tuning.commitment));var strengthTrained=CombatantById(state.id);if(strengthTrained)strengthTrained.strength=state.strength;}break;
                case BossActionId.TrainAgility:if(state.money>=Database.trainingCost){state.money-=Database.trainingCost;state.agility=Mathf.Min(2f,state.agility+Mathf.Lerp(.035f,.065f,tuning.commitment));var agilityTrained=CombatantById(state.id);if(agilityTrained)agilityTrained.agility=state.agility;}break;
                case BossActionId.Investigate:
                    if(state.money<Database.investigationCost)break;
                    state.money-=Database.investigationCost;
                    int caseLead=CaseInvestigativeLeadId(state);
                    var unknown=caseLead>=-1?GetRelationship(state.id,caseLead):relationships.Where(x=>x.observerId==state.id&&x.subjectId>=0&&!x.knowsName).OrderBy(x=>UnityEngine.Random.value).FirstOrDefault();
                    if(unknown!=null){unknown.knowsName=true;AddAgentMemory(state,"LEARNED_NAME",unknown.subjectId,AreaName(CombatantById(state.id).transform.position),
                        caseLead>=-1?"根据案件的现场或购武目击核对公开记录，确认了"+KnownEntityName(state.id,unknown.subjectId)+"的姓名。":"调查公开记录后确认了"+BossState(unknown.subjectId).displayName+"的姓名。");NotifyNpcKnowledgeChanged(state.id);}break;
                case BossActionId.Talk:
                case BossActionId.FindKnownPerson:
                    if(decision.targetId>=-1)
                    {
                        if(decision.targetId==-1){AddAgentMemory(state,"APPROACH_PLAYER",-1,AreaName(CombatantById(state.id).transform.position),"我尝试与玩家交谈，但尚未获得玩家回应。");break;}
                        int socialGain=3+Mathf.RoundToInt(tuning.commitment*5);var forward=GetRelationship(state.id,decision.targetId);var back=GetRelationship(decision.targetId,state.id);bool guarded=(forward!=null&&forward.suspicion>=58)||(back!=null&&back.suspicion>=58);
                        if(guarded){if(forward!=null)forward.suspicion=Mathf.Min(100,forward.suspicion+2);AddAgentMemory(state,"GUARDED_CONTACT",decision.targetId,AreaName(CombatantById(state.id).transform.position),"我仍然怀疑对方，因此拒绝透露姓名和关键情报。");break;}
                        if(forward!=null){forward.affinity=Mathf.Min(100,forward.affinity+socialGain);if(UnityEngine.Random.value<Mathf.Lerp(.24f,.52f,tuning.commitment))forward.knowsName=true;}if(back!=null){back.affinity=Mathf.Min(100,back.affinity+Mathf.Max(2,socialGain-2));if(UnityEngine.Random.value<Mathf.Lerp(.16f,.38f,tuning.commitment))back.knowsName=true;}
                        if(forward!=null){forward.trust=Mathf.Min(100,forward.trust+Mathf.Max(1,socialGain/2));forward.suspicion=Mathf.Max(0,forward.suspicion-1);}if(back!=null){back.trust=Mathf.Min(100,back.trust+Mathf.Max(1,socialGain/3));back.suspicion=Mathf.Max(0,back.suspicion-1);}
                        if(state.trait==DemoTrait.Thief&&UnityEngine.Random.value<Database.pickpocketChance){int amount=UnityEngine.Random.Range(20,51);if(decision.targetId==-1){amount=Mathf.Min(amount,Player.money);Player.money-=amount;}else{var victim=BossState(decision.targetId);amount=Mathf.Min(amount,victim.money);victim.money-=amount;}state.money+=amount;}
                    }break;
                case BossActionId.FollowKnownPerson:
                    if(decision.targetId>=-1)
                    {
                        var observer=CombatantById(state.id);var watched=CombatantById(decision.targetId);if(!CanPerceive(observer,watched))break;
                        var opinion=GetRelationship(state.id,decision.targetId);string observedArea=AreaName(watched.transform.position);
                        AddAgentMemory(state,"INVESTIGATED_MOVEMENT",decision.targetId,observedArea,"我保持距离观察了"+KnownEntityName(state.id,decision.targetId)+"的行动；这只能证明行踪，不能证明犯罪。");
                        if(opinion!=null&&opinion.suspicion>=55)opinion.suspicion=Mathf.Min(100,opinion.suspicion+2);
                    }break;
                case BossActionId.AskName:
                    if(decision.targetId>=-1)
                    {
                        if(decision.targetId==-1){AddAgentMemory(state,"APPROACH_PLAYER",-1,AreaName(CombatantById(state.id).transform.position),"我想问玩家的姓名，但玩家尚未回答。");break;}
                        var forward=GetRelationship(state.id,decision.targetId);var back=GetRelationship(decision.targetId,state.id);
                        bool targetAccepts=back!=null&&back.suspicion<55&&back.trust>=24&&UnityEngine.Random.value<Mathf.Clamp01(.16f+state.charm*.15f+tuning.commitment*.3f);
                        if(targetAccepts&&forward!=null){forward.knowsName=true;forward.trust=Mathf.Min(100,forward.trust+3);forward.suspicion=Mathf.Max(0,forward.suspicion-2);back.knowsName=true;back.trust=Mathf.Min(100,back.trust+2);AddAgentMemory(state,"LEARNED_NAME",decision.targetId,AreaName(CombatantById(state.id).transform.position),"通过交谈确认了对方的姓名。");}
                        else AddAgentMemory(state,"NAME_REFUSED",decision.targetId,AreaName(CombatantById(state.id).transform.position),"对方拒绝透露姓名。");
                    }break;
                case BossActionId.SeekCooperation:
                    if(decision.targetId>=-1)
                    {
                        var forward=GetRelationship(state.id,decision.targetId);var back=GetRelationship(decision.targetId,state.id);
                        if(decision.targetId==-1){AddAgentMemory(state,"COOPERATION_PROPOSAL",-1,AreaName(CombatantById(state.id).transform.position),"我想在下一次与玩家对话时提出合作，但尚未得到答复。");break;}
                        var other=BossState(decision.targetId);int affinity=back==null?0:back.affinity;bool accepted=other!=null&&forward!=null&&back!=null&&forward.suspicion<45&&back.suspicion<45&&(affinity>=15||other.personality==DemoPersonality.Kind||other.personality==DemoPersonality.Selfless||(other.hp<other.maxHp*.45f&&other.personality==DemoPersonality.Survivalist));
                        if(accepted&&forward!=null&&back!=null){forward.allied=back.allied=true;forward.affinity=Mathf.Max(forward.affinity,35);back.affinity=Mathf.Max(back.affinity,30);forward.trust=Mathf.Max(forward.trust,58);back.trust=Mathf.Max(back.trust,52);forward.suspicion=Mathf.Max(0,forward.suspicion-14);back.suspicion=Mathf.Max(0,back.suspicion-10);state.mask="合作面具";other.mask="合作面具";AddAgentMemory(state,"COOPERATION",decision.targetId,AreaName(CombatantById(state.id).transform.position),"双方同意暂时合作。");AddAgentMemory(other,"COOPERATION",state.id,AreaName(CombatantById(other.id).transform.position),"我接受了"+KnownEntityName(other.id,state.id)+"的合作请求。");if(other.id<bossControllers.Count&&bossControllers[other.id])bossControllers[other.id].RequestReplan(AgentDecisionTrigger.CooperationChanged);}
                        else {if(forward!=null)forward.suspicion=Mathf.Min(100,forward.suspicion+4);AddAgentMemory(state,"COOPERATION_REJECTED",decision.targetId,AreaName(CombatantById(state.id).transform.position),"对方拒绝了我的合作请求。");}
                    }break;
            }
            SyncRelationshipFlags();
            if(decision.targetId>=-1&&!knewTarget&&(GetRelationship(state.id,decision.targetId)?.knowsName??false))
            {
                AddAgentMemory(state,"LEARNED_NAME",decision.targetId,AreaName(CombatantById(state.id).transform.position),"我刚刚确认了"+KnownEntityName(state.id,decision.targetId)+"的身份，需要重新评估是否跟踪或接触。 ");
                NotifyNpcKnowledgeChanged(state.id);
            }
        }

        void NotifyNpcKnowledgeChanged(int id)
        {
            if(id<0||id>=bossControllers.Count)return;
            var controller=bossControllers[id];if(controller&&controller.state!=null&&controller.state.alive)controller.RequestReplan(AgentDecisionTrigger.LearnedName);
        }

        void ResolveBossShop(BossRuntimeState state,AgentDecisionTuning tuning)
        {
            if(state.inventory==null)state.inventory=new List<string>();if(state.inventory.Count>=Database.inventorySlots)return;
            int budget=Mathf.Min(state.money,Mathf.FloorToInt(state.money*Mathf.Clamp(tuning.resourceBudget,.1f,1f)));var current=Database.Weapon(state.weapon);WeaponConfig choice=null;
            var affordable=Database.weapons.Where(x=>x.price<=budget&&!state.inventory.Contains("武器:"+x.displayName));
            if(tuning.resourceFocus=="RANGE")choice=affordable.Where(x=>x.range>(current==null?0:current.range)).OrderByDescending(x=>x.range).ThenByDescending(x=>x.damage).FirstOrDefault();
            else if(tuning.resourceFocus=="POWER")choice=affordable.Where(x=>x.damage>(current==null?0:current.damage)).OrderByDescending(x=>x.damage).ThenByDescending(x=>x.range).FirstOrDefault();
            else choice=affordable.Where(x=>current==null||x.damage>current.damage||x.range>current.range).OrderByDescending(x=>x.damage+x.range*2).FirstOrDefault();
            if(choice!=null){state.money-=choice.price;state.weapon=choice.weapon;state.hasWeapon=true;state.inventory.Add("武器:"+choice.displayName);var fighter=CombatantById(state.id);if(fighter){fighter.weapon=state.weapon;fighter.armed=true;}RecordWorldEvent("PURCHASE",state.id,-99,AreaName(fighter.transform.position),"购买了"+choice.displayName,false,-1,choice.weapon.ToString());return;}
            if(tuning.resourceFocus=="DEFENSE")
            {
                var armor=Database.items.Where(x=>x.id.StartsWith("armor_")&&x.price<=budget).OrderByDescending(x=>x.amount).FirstOrDefault();if(armor!=null){state.money-=armor.price;state.armor=Mathf.Max(state.armor,armor.amount);state.inventory.Add(armor.displayName);var fighter=CombatantById(state.id);if(fighter)fighter.armor=state.armor;}
            }
            else if(tuning.resourceFocus=="RECOVERY")
            {
                var healing=Database.items.Where(x=>(x.id=="bandage"||x.id=="first_aid")&&x.price<=budget).OrderByDescending(x=>x.amount).FirstOrDefault();if(healing!=null){state.money-=healing.price;state.inventory.Add(healing.displayName);}
            }
        }
        public bool TryUseBossHealingItem(BossRuntimeState state)
        {
            if(state==null||!state.alive||state.inventory==null||state.maxHp<=0||state.hp<=0||state.hp>state.maxHp*.7f)return false;
            int missing=state.maxHp-state.hp;
            var bandage=Database.items.FirstOrDefault(x=>x.id=="bandage");var firstAid=Database.items.FirstOrDefault(x=>x.id=="first_aid");
            bool hasBandage=bandage!=null&&state.inventory.Contains(bandage.displayName),hasFirstAid=firstAid!=null&&state.inventory.Contains(firstAid.displayName);
            var selected=missing>=35&&hasFirstAid?firstAid:hasBandage?bandage:state.hp<=state.maxHp*.35f&&hasFirstAid?firstAid:null;
            if(selected==null)return false;
            state.inventory.Remove(selected.displayName);state.hp=Mathf.Min(state.maxHp,state.hp+selected.amount);
            var fighter=CombatantById(state.id);if(fighter)fighter.hp=state.hp;
            if(fighter)RecordWorldEvent("HEAL_ITEM",state.id,-99,AreaName(fighter.transform.position),"使用了"+selected.displayName+"处理伤势",false);
            return true;
        }
        float BossActionMinutes(BossActionId action)
        {
            switch(action)
            {
                case BossActionId.Work:return Database.workMinutes;
                case BossActionId.Shop:return Database.shoppingMinutes;
                case BossActionId.Heal:return Database.treatmentMinutes;
                case BossActionId.Entertainment:return Database.entertainmentMinutes;
                case BossActionId.Train:case BossActionId.TrainStrength:case BossActionId.TrainAgility:return Database.trainingMinutes;
                case BossActionId.Investigate:return Database.investigationMinutes;
                case BossActionId.Talk:case BossActionId.FindKnownPerson:case BossActionId.FollowKnownPerson:case BossActionId.AskName:case BossActionId.SeekCooperation:return Database.conversationMinutes;
                default:return 0;
            }
        }
        public bool IsLiveCombat(DemoCombatant a,DemoCombatant b)
        {
            if(!PlayerCombatant)return true;if(a.isPlayer||b.isPlayer)return true;return Vector2.Distance(PlayerCombatant.transform.position,a.transform.position)<Database.visibleCombatRadius||Vector2.Distance(PlayerCombatant.transform.position,b.transform.position)<Database.visibleCombatRadius;
        }

        void SimulateRemoteCombat()
        {
            foreach(var ai in bossControllers.Where(x=>x&&x.gameObject.activeInHierarchy&&x.combatant.Alive&&(x.CurrentAction==BossActionId.Hunt||x.CurrentAction==BossActionId.Revenge)).ToArray())
            {
                var target=CombatantById(ai.state.currentTargetId);if(!target||!target.gameObject.activeInHierarchy||!target.Alive||target.isPlayer||target.entityId<0||!CanDamage(ai.combatant,target)||IsLiveCombat(ai.combatant,target))continue;
                if(ai.state.weapon==DemoWeapon.Mine)continue;
                var config=Database.Weapon(ai.state.weapon);float reach=ai.combatant.armed?Mathf.Min(5f,config.range)+.25f:.82f;
                if(Vector2.Distance(ai.transform.position,target.transform.position)>reach||Physics2D.Linecast(ai.transform.position,target.transform.position,1<<8).collider)continue;
                int damage=ai.combatant.armed?Mathf.Max(1,Mathf.RoundToInt(config.damage*ai.state.strength*.42f)):Mathf.Max(3,Mathf.RoundToInt(6*ai.state.strength*.42f));target.TakeDamage(damage,ai.combatant,(Vector2)target.transform.position-(Vector2)ai.transform.position,++volleySequence,ai.combatant.armed?(DemoWeapon?)ai.state.weapon:null);
            }
            SimulateHomeInvasions();
        }

        void CompleteRevenge(BossRuntimeState state)
        {
            state.isRevenant=false;state.revengeTargetId=-99;state.revenantUntilDay=0;state.skinIndex=UnityEngine.Random.Range(0,3);RemoveBossJobBonus(state,state.job);state.job=(DemoJob)UnityEngine.Random.Range(0,12);ApplyBossJobBonus(state);state.fate=Mathf.Max(20,state.fate);
            var fighter=CombatantById(state.id);if(fighter&&characterCatalog)fighter.SetLook(characterCatalog.Find(state.characterIndex,state.skinIndex));
        }
        void SyncRelationshipFlags()
        {
            foreach(var state in Bosses)
            {
                var playerKnows=GetRelationship(-1,state.id);var knowsPlayer=GetRelationship(state.id,-1);if(playerKnows!=null)state.playerKnowsName=playerKnows.knowsName;if(knowsPlayer!=null)state.knowsPlayerName=knowsPlayer.knowsName;
                state.allied=(playerKnows!=null&&playerKnows.allied)||(knowsPlayer!=null&&knowsPlayer.allied);
            }
        }

        public DemoCombatant FindNightTarget(DemoCombatant seeker,BossRuntimeState state)
        {
            var profile=Database.personalities.FirstOrDefault(x=>x.personality==state.personality);float aggression=profile==null?.5f:profile.aggression;float caution=profile==null?.5f:profile.caution;float opportunism=profile==null?.5f:profile.opportunism;
            DemoCombatant best=null;float bestScore=float.MinValue;
            foreach(var candidate in combatants)
            {
                if(!candidate||!candidate.gameObject.activeInHierarchy||candidate==seeker||!candidate.Alive||!CanDamage(seeker,candidate))continue;
                if(candidate.isPlayer&&Player.mask=="隐身面具")continue;
                if(candidate.entityId<0&&!candidate.isPlayer&&!state.isZombie&&state.personality!=DemoPersonality.Mad)continue;
                float actualDistance=Vector2.Distance(seeker.transform.position,candidate.transform.position);bool visible=CanPerceive(seeker,candidate);
                var relation=GetRelationship(state.id,candidate.entityId);bool remembered=state.recentEvents!=null&&state.recentEvents.Any(x=>x.subjectId==candidate.entityId);bool known=relation!=null&&(relation.knowsName||relation.allied||relation.revengeTarget)||remembered;
                if(!visible&&!known)continue;
                float perceivedDistance=actualDistance;if(!visible){Vector2 lastKnown;if(!TryGetLastKnownPosition(state,candidate.entityId,out lastKnown))continue;perceivedDistance=Vector2.Distance(seeker.transform.position,lastKnown);}
                float hostility=relation==null?0:Mathf.Clamp01(-relation.affinity/70f);float revenge=relation!=null&&relation.revengeTarget?55:state.revengeTargetId==candidate.entityId?55:0;float score=aggression*25+opportunism*18+hostility*28+revenge-perceivedDistance*.8f;
                if(visible)score+=(1-Mathf.Clamp01((float)candidate.hp/Mathf.Max(1,candidate.maxHp)))*30*opportunism;
                if(relation!=null&&relation.allied)score-=100;if(state.personality==DemoPersonality.Selfless&&hostility<.75f)score-=24;
                if(candidate.entityId>=0&&visible&&state.trait==DemoTrait.Robber)score+=Mathf.InverseLerp(25,90,Bosses[candidate.entityId].fate)*18;
                if(!visible)score-=12*caution;
                if(score>bestScore){bestScore=score;best=candidate;}
            }
            return best;
        }

        public Vector2 RandomDayDestination(BossRuntimeState state)
        {
            var entrances=CityEntrances;if(entrances.Length==0)return Vector2.zero;
            CityEntrance chosen=entrances[UnityEngine.Random.Range(0,entrances.Length)];
            if(state!=null&&state.personality==DemoPersonality.Survivalist)
            {var preferred=entrances.FirstOrDefault(e=>e.location==CityLocation.Work||e.location==CityLocation.Shop||e.location==CityLocation.Restaurant);if(preferred)chosen=preferred;}
            return FindOpen(chosen.transform.position+(Vector3)UnityEngine.Random.insideUnitCircle*2);
        }
        public string AreaName(Vector2 point)
        {
            var entrances=CityEntrances;if(entrances.Length==0)return "街道";
            CityEntrance closest=null;float nearest=float.MaxValue;
            foreach(var entrance in entrances)
            {
                if(!entrance)continue;float distance=((Vector2)entrance.transform.position-point).sqrMagnitude;
                if(distance<nearest){nearest=distance;closest=entrance;}
            }
            return closest?closest.displayName:"街道";
        }
        public void ReportBossArea(BossRuntimeState state,string area)
        {
            if(state==null||state.lastArea==area)return;state.lastArea=area;
            if(Player.trait==DemoTrait.Tracking&&state.playerKnowsArea){state.pendingTrackedArea=area;state.trackedAreaRevealAt=ClockMinutes+30;}
        }

        public GameObject CreateWarning(Vector2 origin,Vector2 direction,WeaponConfig config)
        {
            var go=new GameObject("敌人攻击预警");go.transform.position=origin;var filter=go.AddComponent<MeshFilter>();var renderer=go.AddComponent<MeshRenderer>();var resources=go.AddComponent<DemoWarningResources>();resources.material=new Material(Shader.Find("Sprites/Default"));renderer.sharedMaterial=resources.material;renderer.sortingLayerName="Road";renderer.sortingOrder=40;
            const int segments=32;var vertices=new Vector3[segments+2];var colors=new Color[segments+2];var triangles=new int[segments*3];float center=Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg;
            for(int i=0;i<=segments;i++){float theta=(center-config.angle*.5f+config.angle*i/segments)*Mathf.Deg2Rad;vertices[i+1]=new Vector3(Mathf.Cos(theta),Mathf.Sin(theta))*config.range;if(i<segments){triangles[i*3]=0;triangles[i*3+1]=i+1;triangles[i*3+2]=i+2;}}
            for(int i=0;i<colors.Length;i++)colors[i]=new Color(1,.75f,.1f,.35f);resources.mesh=new Mesh();resources.mesh.vertices=vertices;resources.mesh.colors=colors;resources.mesh.triangles=triangles;filter.sharedMesh=resources.mesh;return go;
        }

        void TryInteract()
        {
            if(panel!=Panel.None){panel=Panel.None;return;}
            if(tutorialMode&&TutorialTryInteract())return;
            if(inHomeInterior)
            {
                if(Vector2.Distance(PlayerCombatant.transform.position,homeInteriorExit)<2.1f)ExitHomeInterior();else Show(activeHomeOwnerId==-2?"停尸房内按 F 查看已公报尸体；走到下方门口按 E 离开":"住宅内白天按 F 搜查；走到下方门口按 E 离开");
                return;
            }
            var mortuary=FindObjectsOfType<MortuaryDoor>().Where(x=>Vector2.Distance(x.transform.position,PlayerCombatant.transform.position)<Database.entranceInteractionRadius).OrderBy(x=>Vector2.Distance(x.transform.position,PlayerCombatant.transform.position)).FirstOrDefault();
            if(mortuary)
            {
                if(Phase!=DemoPhase.Day){Show("停尸房只在白天开放");return;}RecordWorldEvent("ENTER_MORTUARY",-1,-99,"停尸房门口","进入了停尸房",false);activeHomeOwnerId=-2;RebuildHomeInterior(3);EnterHomeInterior();Show("进入停尸房。按 F 查看已公报的尸体。",6);return;
            }
            var privateHome=FindObjectsOfType<ParticipantHomeDoor>().Where(x=>Vector2.Distance(x.transform.position,PlayerCombatant.transform.position)<Database.entranceInteractionRadius).OrderBy(x=>Vector2.Distance(x.transform.position,PlayerCombatant.transform.position)).FirstOrDefault();
            if(privateHome)
            {
                var owner=BossState(privateHome.ownerId);var relation=GetRelationship(-1,privateHome.ownerId);bool keyAccess=HasIdentifiedHomeKey(privateHome.ownerId);if(owner==null||((relation==null||!relation.knowsName)&&!keyAccess)){Show("你不知道房主姓名，也没有辨认出这栋住宅的钥匙");return;}RecordWorldEvent("ENTER_HOME",-1,owner.id,"H"+(owner.id+1)+"住宅门口","进入了一栋住宅",false);activeHomeOwnerId=owner.id;RebuildHomeInterior(owner.homeLayout);EnterHomeInterior();var resident=CombatantById(owner.id);if(owner.staysHomeTonight&&resident&&resident.Alive){resident.gameObject.SetActive(true);Place(resident,homeInteriorCenter+Vector2.up*1.8f);var controller=resident.GetComponent<DemoBossController>();if(controller)controller.enabled=false;}Show("进入 "+(relation!=null&&relation.knowsName?owner.displayName:"钥匙标记的住宅")+"。白天按 F 可搜查。",5);return;
            }
            var entrance=CityEntrances.Where(x=>Vector2.Distance(x.transform.position,PlayerCombatant.transform.position)<Database.entranceInteractionRadius).OrderBy(x=>Vector2.Distance(x.transform.position,PlayerCombatant.transform.position)).FirstOrDefault();
            if(entrance){selectedEntrance=entrance;panel=Panel.Location;return;}
            var nearby=bossControllers.Where(x=>x&&x.combatant.Alive&&Vector2.Distance(x.transform.position,PlayerCombatant.transform.position)<Database.conversationRadius).OrderBy(x=>Vector2.Distance(x.transform.position,PlayerCombatant.transform.position)).FirstOrDefault();
            if(nearby&&Phase==DemoPhase.Day){if(!Spend(Database.conversationMinutes))return;selectedBoss=nearby.state;selectedBoss.playerKnowsPersonality=true;if(Player.trait==DemoTrait.Tracking)selectedBoss.playerKnowsArea=true;dialogueHistory.Clear();dialogueInput="";dialogueStatus="你正在和"+(selectedBoss.playerKnowsName?selectedBoss.displayName:"陌生参与者")+"交谈。";panel=Panel.Conversation;return;}
            Show("附近没有可互动对象");
        }
        void TryLoot()
        {
            if(inHomeInterior)
            {
                if(activeHomeOwnerId==-2){panel=Panel.Mortuary;return;}
                if(activeHomeOwnerId>=0){SearchCurrentHome();return;}
            }
            selectedCorpse=corpses.Where(x=>!x.looted&&x.victim&&Vector2.Distance(x.victim.transform.position,PlayerCombatant.transform.position)<Database.corpseInteractionRadius).OrderBy(x=>Vector2.Distance(x.victim.transform.position,PlayerCombatant.transform.position)).FirstOrDefault();
            if(selectedCorpse==null){Show("附近没有可搜刮尸体");return;}PrepareCorpseLoot(selectedCorpse);panel=Panel.Corpse;
        }

        void StartNight()
        {
            nightSettlementRunning=false;
            FinalizeAcceleratedDay();
            ResolveReportedCases();SnapshotKnowledge("白天结束");
            if(Phase==DemoPhase.GameOver||Phase==DemoPhase.Complete)return;
            if(inHomeInterior)ExitHomeInterior();
            Phase=DemoPhase.Night;ClockMinutes=Database.dayEndHour*60;NightRemaining=Player.skipNextNight?.05f:Database.nightSeconds;panel=Panel.None;
            if(Player.skipNextNight){Player.skipNextNight=false;Show("审判未能票中真凶。你跳过这一夜，第三天白天将以孽种复活并亲自追凶。",8);}
            readyLlmDecisions.Clear();
            Player.invisibilitySpentTonight=false;
            foreach(var betrayer in Bosses.Where(x=>x.alive&&x.plansBetrayalAgainstPlayer))
            {
                var towardPlayer=GetRelationship(betrayer.id,-1);var towardBoss=GetRelationship(-1,betrayer.id);if(towardPlayer!=null)towardPlayer.allied=false;if(towardBoss!=null)towardBoss.allied=false;betrayer.allied=false;betrayer.plansBetrayalAgainstPlayer=false;
                AddAgentMemory(betrayer,"BETRAYAL",-1,AreaName(CombatantById(betrayer.id).transform.position),"夜幕降临，我终止了与玩家的合作，准备按自身利益行动。");
            }
            SyncRelationshipFlags();
            var home=CityEntrances.FirstOrDefault(e=>e.location==CityLocation.Home);if(Player.trait!=DemoTrait.Escape){activeHomeOwnerId=-1;RebuildHomeInterior(0);EnterHomeInterior();}
            if(Player.trait==DemoTrait.Fraud&&characterCatalog)PlayerCombatant.SetLook(characterCatalog.Find(0,UnityEngine.Random.Range(0,3)));
            if(Player.mask=="隐身面具"&&PlayerCombatant.display)PlayerCombatant.display.color=new Color(1,1,1,.42f);
            foreach(var ai in bossControllers){ai.StopForTransition();if(ai.state.alive){AddAgentMemory(ai.state,"NIGHT_STARTED",-99,AreaName(ai.transform.position),"第"+Day+"夜开始，必须重新评估生存和命运压力。");ai.RequestReplan(AgentDecisionTrigger.NightStarted);}if(ai.state.alive&&ai.state.trait!=DemoTrait.Escape)Place(ai.combatant,FindOpen(ai.home));}
            ConfigureNightHomeStayers();
            foreach(var ai in bossControllers.Where(x=>x.state.alive&&x.state.trait==DemoTrait.Fraud))if(characterCatalog)ai.combatant.SetLook(characterCatalog.Find(ai.state.characterIndex,UnityEngine.Random.Range(0,3)));
            ApplyNightDisguises();
            foreach(var civilian in worldActors.Where(x=>!x.law&&!x.IsCallingAlarm).Take(3))civilian.gameObject.SetActive(false);
            QueueDecisionBatch(AgentDecisionTrigger.NightStarted);Show("夜幕降临：180秒内猎杀、合作、躲避或回家。",8);SaveGame(false);BeginDecisionPause("正在生成 23 名角色的夜间计划……");
        }

        void StartNextDay()
        {
            if(nightSettlementRunning||Phase!=DemoPhase.Night)return;nightSettlementRunning=true;
            SnapshotKnowledge("夜晚结束");
            DaysCompleted++;
            int endedDay=Day;bool finalDay=endedDay>=Database.totalDays;int nextDay=endedDay+1;
            if(!finalDay){Day=nextDay;Phase=DemoPhase.Day;ClockMinutes=Database.dayStartHour*60;}else NightRemaining=0;
            bool revivePlayer=Player.pendingRevenant&&!Player.awaitingMurderVerdict&&!finalDay;
            bool playerRevenantExpired=Player.isRevenant&&nextDay>Player.revenantUntilDay;
            if(PlayerCombatant.Alive){Player.fate=Mathf.Min(999,Player.fate+Player.nextFateChange);Player.isZombie=Player.fate<0&&!Player.isRevenant;if(!finalDay)Player.nextFateChange=RollFateChange();}
            foreach(var state in Bosses)
            {
                if(state.alive&&state.isRevenant&&nextDay>state.revenantUntilDay)
                {state.alive=false;state.hp=0;state.isRevenant=false;bossControllers[state.id].combatant.gameObject.SetActive(false);continue;}
                if(state.alive)
                {
                    state.fate=Mathf.Min(999,state.fate+state.nextFateChange);state.isZombie=state.fate<0&&!state.isRevenant;
                    state.maxHp=Mathf.Min(state.baseMaxHp+30,state.maxHp+5);state.strength=Mathf.Min(1.5f,state.strength+.03f);state.agility=Mathf.Min(1.5f,state.agility+.02f);
                    if(!finalDay)state.nextFateChange=RollFateChange();
                }
                else if(!finalDay&&state.diedAtNight&&state.deathDay==endedDay)
                {
                    state.isRevenant=true;state.isZombie=false;state.revenantUntilDay=nextDay;
                    var death=deathHistory.LastOrDefault(x=>x.victimId==state.id&&x.day==endedDay&&x.atNight);
                    if(death==null)state.revengeTargetId=-99;
                    else if(death.peeperId!=-99&&death.killerId!=-99&&death.peeperId!=death.killerId)state.revengeTargetId=UnityEngine.Random.value<.5f?death.killerId:death.peeperId;
                    else state.revengeTargetId=death.peeperId!=-99?death.peeperId:death.killerId;
                }
            }
            SpreadNames();SalaryBlockedToday=SalaryBlockedNextDay;SalaryBlockedNextDay=false;
            if(playerRevenantExpired)
            {
                Player.hp=0;PlayerCombatant.hp=0;Player.isRevenant=false;nightSettlementRunning=false;EndPlayerRun("孽种未在一个昼夜内完成复仇，身份消散。本轮结束。");return;
            }
            if(finalDay)
            {
                if(!PlayerCombatant.Alive){EndPlayerRun("你在第七夜死亡，未能完成七日生存。");return;}
                Phase=DemoPhase.Complete;NightRemaining=0;panel=Panel.Result;if(cityPlayer){cityPlayer.enabled=false;cityPlayer.GetComponent<Rigidbody2D>().velocity=Vector2.zero;}foreach(var ai in bossControllers)ai.StopForTransition();foreach(var actor in worldActors)actor.combatant.GetComponent<Rigidbody2D>().velocity=Vector2.zero;
                Show("七日生存完成。最终命运 "+Player.fate+"，认识 "+Bosses.Count(x=>x.playerKnowsName)+"/"+Bosses.Length+"，存活参与者 "+LivingBossCount+"/"+Bosses.Length+"。",999);SaveGame(false);nightSettlementRunning=false;return;
            }
            panel=Panel.None;
            ResetAcceleratedDayCounters();
            PreparePublicMayorCases();
            readyLlmDecisions.Clear();
            foreach(var state in Bosses)state.busyUntilGameMinute=0;
            if(characterCatalog)PlayerCombatant.SetLook(characterCatalog.Find(0,Player.identitySkinIndex));if(PlayerCombatant.display)PlayerCombatant.display.color=Color.white;
            RestoreDayAppearances();
            Player.strength=Mathf.Max(.5f,Player.strength-Player.dailyStrengthBonus);Player.agility=Mathf.Max(.5f,Player.agility-Player.dailyAgilityBonus);Player.dailyStrengthBonus=0;Player.dailyAgilityBonus=0;Player.armor=0;EnsurePlayerInventoryModel();Player.inventory.RemoveAll(x=>x.StartsWith("防具:"));Player.ownedItems.RemoveAll(x=>x!=null&&x.itemId!=null&&x.itemId.StartsWith("防具:"));PlayerCombatant.strength=Player.strength;PlayerCombatant.agility=Player.agility;PlayerCombatant.armor=0;
            Player.invisibilitySpentTonight=false;
            foreach(var ai in bossControllers){ai.StopForTransition();if(ai.state.alive){AddAgentMemory(ai.state,"DAY_STARTED",-99,AreaName(ai.transform.position),"第"+Day+"天开始，明日命运变化为 "+Signed(ai.state.nextFateChange)+"。");ai.RequestReplan(AgentDecisionTrigger.DayStarted);}}
            foreach(var civilian in worldActors.Where(x=>!x.law))civilian.gameObject.SetActive(true);
            RestoreHomeStayersForDay();GenerateStoryEvents();
            foreach(var ai in bossControllers.Where(x=>x.state.alive))if(characterCatalog){ai.combatant.SetLook(characterCatalog.Find(ai.state.characterIndex,ai.state.skinIndex));ai.combatant.display.color=Color.white;}
            foreach(var state in Bosses)if(state.isRevenant&&!state.alive)ReviveBoss(state);
            if(revivePlayer)RevivePlayerAsRevenant();
            if(Player.pendingRevenant&&Player.awaitingMurderVerdict)PreparePlayerVerdictDay();
            EnsurePersistentCaseBodies();
            foreach(var corpse in corpses)if(corpse.victim){if(corpse.state!=null&&corpse.state.alive)corpse.victim.display.color=Color.white;else corpse.victim.gameObject.SetActive(false);}corpses.Clear();
            QueueDecisionBatch(AgentDecisionTrigger.DayStarted);Show("第"+Day+"天 08:00。明日命运 "+Signed(Player.nextFateChange)+(Player.isZombie?"；你已转为活尸":Player.isRevenant?"；孽种复仇期限为今晚":""),10);SaveGame(false);nightSettlementRunning=false;BeginDecisionPause("正在整理昨夜情报并生成白天计划……");
        }
        void ReviveBoss(BossRuntimeState state)
        {
            var ai=bossControllers[state.id];state.alive=true;state.hp=Mathf.Max(40,state.maxHp/2);var c=ai.combatant;c.gameObject.SetActive(true);c.hp=state.hp;c.maxHp=state.maxHp;c.ResetTransientCombatState();c.display.color=Color.white;c.GetComponent<Collider2D>().enabled=true;ai.enabled=true;Place(c,FindOpen(ai.home));
        }
        void RevivePlayerAsRevenant()
        {
            Player.pendingRevenant=false;Player.isRevenant=true;Player.isZombie=false;Player.revenantUntilDay=Day;Player.hp=Mathf.Max(40,Player.maxHp/2);
            PlayerCombatant.hp=Player.hp;PlayerCombatant.maxHp=Player.maxHp;PlayerCombatant.ResetTransientCombatState();var collider=PlayerCombatant.GetComponent<Collider2D>();if(collider)collider.enabled=true;if(PlayerCombatant.display)PlayerCombatant.display.color=Color.white;
            if(cityPlayer)cityPlayer.enabled=true;var home=CityEntrances.FirstOrDefault(e=>e.location==CityLocation.Home);Place(PlayerCombatant,FindOpen(home?home.transform.position:Vector2.zero));
            Show("你以孽种身份复活。请在今晚结束前击杀复仇目标。",10);
        }

        void CompletePlayerRevenge()
        {
            Player.isRevenant=false;Player.pendingRevenant=false;Player.revengeTargetId=-99;Player.revenantUntilDay=0;Player.fate=Mathf.Max(20,Player.fate);Player.identitySkinIndex=UnityEngine.Random.Range(0,3);RemovePlayerJobBonus(Player.job);Player.job=(DemoJob)UnityEngine.Random.Range(0,12);ApplyPlayerJobBonus();
            foreach(var relation in relationships.Where(x=>x.subjectId==-1)){relation.knowsName=false;relation.allied=false;relation.affinity=UnityEngine.Random.Range(-10,21);}foreach(var relation in relationships.Where(x=>x.observerId==-1))relation.allied=false;
            PlayerCombatant.strength=Player.strength;PlayerCombatant.agility=Player.agility;PlayerCombatant.maxHp=Player.maxHp;PlayerCombatant.hp=Player.hp;if(characterCatalog)PlayerCombatant.SetLook(characterCatalog.Find(0,Player.identitySkinIndex));SyncRelationshipFlags();Show("复仇完成：恢复正常并获得新的社会身份。",8);
        }
        void SpreadNames()
        {
            var transfers=new List<RelationshipState>();
            foreach(var source in Bosses.Where(x=>x.alive))foreach(var known in relationships.Where(r=>r.observerId==source.id&&r.knowsName).ToArray())
            {
                foreach(var friend in relationships.Where(r=>r.observerId==source.id&&r.subjectId>=0&&r.knowsName&&r.subjectId!=known.subjectId))
                {if(UnityEngine.Random.value<Database.nameSpreadChance){var target=GetRelationship(friend.subjectId,known.subjectId);if(target!=null&&!target.knowsName)transfers.Add(target);}}
            }
            foreach(var relation in transfers)relation.knowsName=true;SyncRelationshipFlags();
        }

        int RollFateChange()
        {
            float r=UnityEngine.Random.value;if(r<.2f)return UnityEngine.Random.Range(10,26);if(r<.45f)return UnityEngine.Random.Range(0,10);if(r<.75f)return UnityEngine.Random.Range(-25,-9);if(r<.95f)return UnityEngine.Random.Range(-45,-25);return UnityEngine.Random.Range(-60,-45);
        }

        void SaveGame(bool notify=true)
        {
            try
            {
                if(PlayerCombatant){Player.positionX=PlayerCombatant.transform.position.x;Player.positionY=PlayerCombatant.transform.position.y;}
                foreach(var ai in bossControllers)if(ai&&ai.state!=null){ai.state.positionX=ai.transform.position.x;ai.state.positionY=ai.transform.position.y;}
                var data=new DemoSaveData{day=Day,clockMinutes=ClockMinutes,phase=Phase,nightRemaining=NightRemaining,player=Player,bosses=Bosses,relationships=relationships.ToArray(),deaths=deathHistory.ToArray(),salaryBlockedNextDay=SalaryBlockedNextDay,salaryBlockedToday=SalaryBlockedToday,daysCompleted=DaysCompleted,seed=seed,hasRandomState=true,randomState=UnityEngine.Random.state,playerInHomeInterior=inHomeInterior,cases=murderCases.ToArray(),worldEvents=worldEvents.ToArray(),mines=mines.Where(x=>x&&x.owner).Select(x=>new MineSaveState{ownerId=x.owner.isPlayer?-1:x.owner.entityId,positionX=x.transform.position.x,positionY=x.transform.position.y,damage=x.damage,armDelay=Mathf.Max(0,x.armAt-Time.time),radius=x.radius,attackGroup=x.attackGroup}).ToArray(),worldActors=worldActors.Where(x=>x&&x.combatant).Select(x=>x.CaptureState()).ToArray(),activeHomeOwnerId=activeHomeOwnerId};
                string directory=Path.GetDirectoryName(SavePath);if(!string.IsNullOrEmpty(directory))Directory.CreateDirectory(directory);string temporary=SavePath+".tmp";string backup=SavePath+".bak";File.WriteAllText(temporary,JsonUtility.ToJson(data,true));if(File.Exists(SavePath))File.Replace(temporary,SavePath,backup,true);else File.Move(temporary,SavePath);if(notify)Show("已保存");
            }
            catch(Exception exception){Debug.LogError("保存失败："+exception.Message);if(notify)Show("保存失败，原存档仍保留");}
        }
        void LoadGame()
        {
            if(!File.Exists(SavePath)&&!File.Exists(SavePath+".bak")){Show("没有存档");return;}
            DemoSaveData data=null;bool recoveredBackup=false;string loadError="";
            foreach(string candidate in new[]{SavePath,SavePath+".bak"})
            {
                if(!File.Exists(candidate))continue;
                try
                {
                    var parsed=JsonUtility.FromJson<DemoSaveData>(File.ReadAllText(candidate));
                    if(parsed==null||parsed.player==null||parsed.bosses==null)throw new InvalidDataException("缺少玩家或角色数据");
                    if(parsed.bosses.Length!=23)throw new InvalidDataException("角色数量不是 23");
                    for(int i=0;i<parsed.bosses.Length;i++)if(parsed.bosses[i]==null||parsed.bosses[i].id!=i)throw new InvalidDataException("角色编号损坏");
                    if(parsed.day<1||!Enum.IsDefined(typeof(DemoPhase),parsed.phase))throw new InvalidDataException("日期或阶段无效");
                    data=parsed;recoveredBackup=candidate.EndsWith(".bak",StringComparison.OrdinalIgnoreCase);break;
                }
                catch(Exception exception){loadError=exception.Message;}
            }
            if(data==null){Debug.LogError("读取存档失败："+loadError);Show("存档损坏且没有可用备份");return;}
            CancelAgentRequests();decisionEpoch++;readyLlmDecisions.Clear();transitionLoading=false;Time.timeScale=1;
            ResetAcceleratedDayCounters();lastSightingAt.Clear();nextSightingScan=0;
            Day=data.day;ClockMinutes=data.clockMinutes;Phase=data.phase;NightRemaining=data.nightRemaining;Player=data.player;Bosses=data.bosses;SalaryBlockedNextDay=data.salaryBlockedNextDay;SalaryBlockedToday=data.salaryBlockedToday;DaysCompleted=data.daysCompleted;seed=data.seed;UnityEngine.Random.InitState(seed);EnsureRealNames();
            relationships.Clear();if(data.relationships!=null)relationships.AddRange(data.relationships);if(!RebuildRelationshipIndex())InitializeRelationships();deathHistory.Clear();if(data.deaths!=null)deathHistory.AddRange(data.deaths.Where(x=>x!=null));corpses.Clear();SyncRelationshipFlags();
            ClearCaseBodyMarkers();murderCases.Clear();if(data.cases!=null)murderCases.AddRange(data.cases.Where(x=>x!=null));foreach(var murder in murderCases)EnsureMurderCaseCollections(murder);worldEvents.Clear();if(data.worldEvents!=null)worldEvents.AddRange(data.worldEvents.Where(x=>x!=null));nextWorldEventId=worldEvents.Count==0?0:worldEvents.Max(x=>x.id)+1;activeHomeOwnerId=data.activeHomeOwnerId==-2?-2:data.activeHomeOwnerId>=0&&data.activeHomeOwnerId<Bosses.Length?data.activeHomeOwnerId:-1;EnsurePlayerInventoryModel();
            PlayerCombatant.hp=Player.hp;PlayerCombatant.maxHp=Player.maxHp;PlayerCombatant.weapon=Player.weapon;PlayerCombatant.strength=Player.strength;PlayerCombatant.agility=Player.agility;PlayerCombatant.armor=Player.armor;PlayerCombatant.ResetTransientCombatState();
            PlayerCombatant.armed=Player.hasWeapon;
            if(characterCatalog)PlayerCombatant.SetLook(characterCatalog.Find(0,Player.identitySkinIndex));var playerCollider=PlayerCombatant.GetComponent<Collider2D>();if(playerCollider)playerCollider.enabled=Player.hp>0;cityPlayer.enabled=Player.hp>0&&Phase!=DemoPhase.Complete&&Phase!=DemoPhase.GameOver;
            bool savedInside=data.playerInHomeInterior||Player.positionX>80;
            if(savedInside)RebuildHomeInterior(activeHomeOwnerId==-2?3:activeHomeOwnerId>=0?Bosses[activeHomeOwnerId].homeLayout:0);inHomeInterior=savedInside;if(homeInteriorRoot)homeInteriorRoot.SetActive(savedInside);
            Place(PlayerCombatant,savedInside?new Vector2(Player.positionX,Player.positionY):FindOpen(new Vector2(Player.positionX,Player.positionY)));
            if(cityCamera){if(savedInside)cityCamera.SetRoomView(homeInteriorCenter,6.25f);else cityCamera.ClearRoomView();}
            for(int i=0;i<Bosses.Length&&i<bossControllers.Count;i++)
            {
                var state=Bosses[i];if(state.baseMaxHp<=0)state.baseMaxHp=state.maxHp;if(state.inventory==null)state.inventory=new List<string>();if(state.knowledge==null)state.knowledge=new List<AgentKnowledgeRecord>();if(state.sightings==null)state.sightings=new List<AgentKnowledgeRecord>();if(state.groupMembers==null)state.groupMembers=new List<int>();if(string.IsNullOrWhiteSpace(state.strategicGoal))state.strategicGoal="SURVIVE";if(state.decisionConfidence<=0)state.decisionConfidence=.5f;if(state.plannedRecheckSeconds<=0)state.plannedRecheckSeconds=10;AgentContextBuilder.EnsureMemory(state);var ai=bossControllers[i];ai.gameObject.name="Boss "+(i+1)+" • "+state.identityCode+" • "+state.displayName+(state.isMayor?" • 市长":"");var c=ai.combatant;ai.state=state;c.hp=state.hp;c.maxHp=state.maxHp;c.weapon=state.weapon;c.armed=state.hasWeapon;c.armor=state.armor;c.strength=state.strength;c.agility=state.agility;c.ResetTransientCombatState();
                var currentDeath=deathHistory.LastOrDefault(x=>x.victimId==i&&x.day==Day&&!x.looted);bool showCorpse=!state.alive&&currentDeath!=null;bool residentInside=savedInside&&activeHomeOwnerId==i&&state.alive&&state.staysHomeTonight;bool hiddenAtHome=Phase==DemoPhase.Night&&state.alive&&state.staysHomeTonight&&!residentInside;c.gameObject.SetActive((state.alive&&!hiddenAtHome)||showCorpse);
                if(c.gameObject.activeSelf){Place(c,residentInside?homeInteriorCenter+Vector2.up*1.8f:FindOpen(new Vector2(state.positionX,state.positionY)));c.GetComponent<Collider2D>().enabled=state.alive;ai.enabled=state.alive&&!residentInside;c.display.color=state.alive?Color.white:new Color(.45f,.45f,.48f,.85f);}else ai.enabled=false;
            }
            foreach(var saved in deathHistory.Where(x=>x.day==Day&&!x.looted))
            {var victim=CombatantById(saved.victimId);if(!victim||!victim.gameObject.activeSelf)continue;var killer=CombatantById(saved.killerId);var state=BossState(saved.victimId);corpses.Add(new CorpseRecord{victim=victim,killer=killer,state=state,looted=saved.looted,blockedByLaw=saved.witnessedByLaw,diedAt=Time.time,saved=saved});}
            if(Phase==DemoPhase.Day)EnsurePersistentCaseBodies();
            foreach(var placed in mines.Where(x=>x).ToArray()){placed.enabled=false;Destroy(placed.gameObject);}mines.Clear();foreach(var shot in FindObjectsOfType<DemoProjectile>()){shot.enabled=false;var collider=shot.GetComponent<Collider2D>();if(collider)collider.enabled=false;Destroy(shot.gameObject);}foreach(var ai in bossControllers)ai.StopForTransition();
            if(data.mines!=null)foreach(var savedMine in data.mines)
            {
                if(savedMine==null||savedMine.ownerId< -1||savedMine.ownerId>=Bosses.Length||savedMine.damage<=0||savedMine.radius<=0||savedMine.radius>10||float.IsNaN(savedMine.radius)||float.IsInfinity(savedMine.radius)||float.IsNaN(savedMine.armDelay)||float.IsInfinity(savedMine.armDelay)||float.IsNaN(savedMine.positionX)||float.IsNaN(savedMine.positionY)||float.IsInfinity(savedMine.positionX)||float.IsInfinity(savedMine.positionY))continue;
                var owner=CombatantById(savedMine.ownerId);if(!owner)continue;
                SpawnMine(owner,new Vector2(savedMine.positionX,savedMine.positionY),savedMine.damage,savedMine.attackGroup,Mathf.Clamp(savedMine.armDelay,0,30),savedMine.radius);
                volleySequence=Mathf.Max(volleySequence,savedMine.attackGroup);
            }
            foreach(var actor in worldActors.Where(x=>x&&x.combatant))
            {
                var savedActor=data.worldActors?.FirstOrDefault(x=>x!=null&&x.entityId==actor.combatant.entityId);
                bool validPosition=savedActor!=null&&!float.IsNaN(savedActor.positionX)&&!float.IsNaN(savedActor.positionY)&&!float.IsInfinity(savedActor.positionX)&&!float.IsInfinity(savedActor.positionY);
                Place(actor.combatant,FindOpen(validPosition?new Vector2(savedActor.positionX,savedActor.positionY):actor.route[0]));
                actor.RestoreState(savedActor);
            }
            if(Phase==DemoPhase.Night)ApplyNightDisguises();else RestoreDayAppearances();
            panel=Phase==DemoPhase.Complete?Panel.Result:Player.awaitingMurderVerdict&&Phase==DemoPhase.Day?Panel.Intelligence:Panel.None;if(PlayerCombatant.display)PlayerCombatant.display.color=Player.hp<=0?new Color(.45f,.45f,.48f,.85f):Phase==DemoPhase.Night&&Player.mask=="隐身面具"?new Color(1,1,1,.42f):Color.white;
            int civilianIndex=0;foreach(var actor in worldActors.Where(x=>!x.law)){actor.gameObject.SetActive(Phase!=DemoPhase.Night||actor.IsCallingAlarm||civilianIndex++>=3);}
            if(data.hasRandomState)UnityEngine.Random.state=data.randomState;
            Show(recoveredBackup?"主存档损坏，已恢复备份存档":"已读取存档");
        }

        Vector2 FindOpen(Vector2 origin)
        {
            if(!Physics2D.OverlapCircle(origin,.35f,1<<8))return origin;
            for(int ring=1;ring<16;ring++)for(int i=0;i<16;i++){float a=i*Mathf.PI/8;Vector2 p=origin+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*ring*.5f;if(!Physics2D.OverlapCircle(p,.35f,1<<8))return p;}return origin;
        }
        static void Place(DemoCombatant target,Vector2 point){var rb=target.GetComponent<Rigidbody2D>();rb.position=point;rb.velocity=Vector2.zero;target.transform.position=point;}
        public void DebugPlace(DemoCombatant target,Vector2 point){Place(target,FindOpen(point));Physics2D.SyncTransforms();}
        public void DebugStartGame(){gameStarted=true;if(inHomeInterior)ExitHomeInterior();}
        public bool DebugInHomeInterior=>inHomeInterior;
        public void DebugEnterHome(){EnterHomeInterior();}
        public void DebugExitHome(){ExitHomeInterior();}
        public void DebugBeginNight(){if(Phase==DemoPhase.Day)StartNight();}
        public void DebugEndNight(){if(Phase==DemoPhase.Night)StartNextDay();}
        public void DebugSave(){SaveGame(false);}
        public void DebugLoad(){LoadGame();}
#if UNITY_EDITOR
        public int DebugPlacedMineCount=>mines.Count(x=>x);
        public DemoMine DebugFirstMine=>mines.FirstOrDefault(x=>x);
        public string DebugSaveContents=>File.Exists(SavePath)?File.ReadAllText(SavePath):"";
        public bool DebugGameStarted=>gameStarted;
        public void DebugEndPlayerRun(string reason="QA 游戏结束"){EndPlayerRun(reason);}
        public void DebugRestartToMainMenu(){RestartToMainMenu();}
        public DemoWorldActor DebugStartPlayerAlarm(){var actor=worldActors.FirstOrDefault(x=>x&&!x.law&&x.combatant.Alive);if(actor)actor.BeginAlarm(PlayerCombatant);return actor;}
        public void DebugResetBoss(int id,int hp,Vector2 position)
        {
            var state=BossState(id);var value=CombatantById(id);if(state==null||!value)return;state.alive=true;state.hp=hp;state.maxHp=Mathf.Max(state.maxHp,hp);state.isZombie=false;value.gameObject.SetActive(true);value.hp=hp;value.maxHp=state.maxHp;value.ResetTransientCombatState();value.GetComponent<Collider2D>().enabled=true;value.display.color=Color.white;var ai=value.GetComponent<DemoBossController>();if(ai){ai.enabled=false;ai.StopForTransition();}DebugPlace(value,position);
        }
        public void DebugSetKnown(int observerId,int subjectId,bool known)
        {
            var relation=GetRelationship(observerId,subjectId);if(relation!=null)relation.knowsName=known;SyncRelationshipFlags();
        }
        public void DebugResolveCorpse(int victimId,string chosen){DebugLootCorpse(victimId);}
        public void DebugWorkAt(CityLocation location)
        {
            selectedEntrance=CityEntrances.FirstOrDefault(x=>x.location==location);Work();
        }
        public void DebugBuyWeapon(DemoWeapon weapon){BuyWeapon(weapon);}
        public void DebugBuyItem(string id)
        {
            var item=Database.items.FirstOrDefault(x=>x.id==id);if(item!=null)BuyItem(item.displayName,item.price);
        }
        public void DebugBuyArmor(string id)
        {
            var item=Database.items.FirstOrDefault(x=>x.id==id);if(item!=null)BuyArmor(item.id,item.amount,item.price);
        }
        public void DebugUseConsumable(string item){UseConsumable(item);}
        public void DebugEquipMask(string item){EquipMask(item);}
        public void DebugPlayerAttack(Vector2 direction){PlayerAttack(direction);}
        public void DebugBuyDangerInformation(){BuyDangerInformation();}
        public void DebugSetClock(float minutes){ClockMinutes=minutes;}
        public void DebugBribePersonality(int bossId,DemoPersonality guess){inquiryBoss=BossState(bossId);BribeCheckPersonality(guess);}
        public DemoWorldActor DebugLawActor()=>worldActors.FirstOrDefault(x=>x&&x.law);
        public void DebugRemoteCombat(){SimulateRemoteCombat();}
        public string DebugObservedEventDetail(int observerId,string eventType,int actorId,int targetId,string rawDetail)
        {
            var observer=CombatantById(observerId);return ObservedEventDetail(observer,new WorldEventRecord{eventType=eventType,actorId=actorId,targetId=targetId,detail=rawDetail},actorId,targetId);
        }
        public ConversationPolicy DebugConversationPolicy(int bossId,string playerInput)=>BuildConversationPolicy(BossState(bossId),playerInput);
        public AgentDialogueResult DebugEnforceConversation(int bossId,string playerInput,AgentDialogueResult result)=>EnforceConversationPolicy(BossState(bossId),result,BuildConversationPolicy(BossState(bossId),playerInput));
        public string DebugPlayerKnownEntityLabel(int id)=>PlayerKnownEntityName(id);
        public bool DebugRegisterPlayerNameClaim(int bossId,string input){var state=BossState(bossId);return RegisterTruthfulPlayerName(state,GetRelationship(bossId,-1),input);}
#endif
        void Show(string text,float seconds=3){message=text;messageUntil=Time.unscaledTime+seconds;}
        static string Signed(int value)=>value>=0?"+"+value:value.ToString();

        void ApplyPlayerJobBonus()
        {
            switch(Player.job)
            {
                case DemoJob.Clerk:Player.charm+=.05f;break;case DemoJob.Waiter:Player.charm+=.1f;break;case DemoJob.ConstructionWorker:Player.strength+=.1f;break;case DemoJob.Courier:Player.agility+=.1f;break;
                case DemoJob.SecurityGuard:Player.maxHp+=20;Player.hp=Player.maxHp;break;case DemoJob.Unemployed:Player.money+=100;break;
            }
        }
        void RemovePlayerJobBonus(DemoJob job)
        {
            switch(job)
            {
                case DemoJob.Clerk:Player.charm=Mathf.Max(.5f,Player.charm-.05f);break;
                case DemoJob.Waiter:Player.charm=Mathf.Max(.5f,Player.charm-.1f);break;
                case DemoJob.ConstructionWorker:Player.strength=Mathf.Max(.5f,Player.strength-.1f);break;
                case DemoJob.Courier:Player.agility=Mathf.Max(.5f,Player.agility-.1f);break;
                case DemoJob.SecurityGuard:Player.maxHp=Mathf.Max(20,Player.maxHp-20);Player.hp=Mathf.Min(Player.hp,Player.maxHp);break;
            }
        }
        static void ApplyBossJobBonus(BossRuntimeState state)
        {
            switch(state.job)
            {
                case DemoJob.Clerk:state.charm+=.05f;break;case DemoJob.Waiter:state.charm+=.1f;break;case DemoJob.ConstructionWorker:state.strength+=.1f;break;case DemoJob.Courier:state.agility+=.1f;break;
                case DemoJob.SecurityGuard:state.maxHp+=20;if(state.baseMaxHp>0)state.baseMaxHp+=20;state.hp=state.maxHp;break;case DemoJob.Unemployed:state.money+=100;break;
            }
        }
        static void RemoveBossJobBonus(BossRuntimeState state,DemoJob job)
        {
            switch(job)
            {
                case DemoJob.Clerk:state.charm=Mathf.Max(.5f,state.charm-.05f);break;
                case DemoJob.Waiter:state.charm=Mathf.Max(.5f,state.charm-.1f);break;
                case DemoJob.ConstructionWorker:state.strength=Mathf.Max(.5f,state.strength-.1f);break;
                case DemoJob.Courier:state.agility=Mathf.Max(.5f,state.agility-.1f);break;
                case DemoJob.SecurityGuard:state.maxHp=Mathf.Max(20,state.maxHp-20);state.baseMaxHp=Mathf.Max(20,state.baseMaxHp-20);state.hp=Mathf.Min(state.hp,state.maxHp);break;
            }
        }

        void EquipOwned(DemoWeapon weapon)
        {
            var config=Database.Weapon(weapon);if(config==null)return;if(!Player.inventory.Contains("武器:"+config.displayName)){Show("背包中没有"+config.displayName);return;}Player.weapon=weapon;Player.hasWeapon=true;PlayerCombatant.weapon=weapon;PlayerCombatant.armed=true;Show("装备："+config.displayName);
        }
        int Wage(DemoJob job){var value=Database.jobs.FirstOrDefault(x=>x.job==job);return value==null?0:value.wage;}
        public CityLocation WorkLocation(DemoJob job)
        {
            switch(job)
            {
                case DemoJob.Clerk:case DemoJob.SecurityGuard:return CityLocation.Shop;
                case DemoJob.Waiter:case DemoJob.Chef:case DemoJob.Nurse:return CityLocation.Restaurant;
                case DemoJob.TeachingAssistant:return CityLocation.Campus;
                case DemoJob.InternetCafeManager:return CityLocation.InternetCafe;
                case DemoJob.ConstructionWorker:return CityLocation.Danger;
                case DemoJob.Unemployed:return CityLocation.Home;
                default:return CityLocation.Work;
            }
        }
        bool CanWorkAt(CityLocation location)
        {
            if(Player.job==DemoJob.Unemployed)return false;
            if(Player.job==DemoJob.Courier)return location!=CityLocation.Home;
            return WorkLocation(Player.job)==location;
        }
        int ItemPrice(string id,int fallback)
        {
            var item=Database.items==null?null:Database.items.FirstOrDefault(x=>x.id==id);return item==null?fallback:item.price;
        }
        int ItemAmount(string id,int fallback)
        {
            var item=Database.items==null?null:Database.items.FirstOrDefault(x=>x.id==id);return item==null||item.amount<=0?fallback:item.amount;
        }
        float ItemDuration(string id,float fallback)
        {
            var item=Database.items==null?null:Database.items.FirstOrDefault(x=>x.id==id);return item==null||item.durationSeconds<=0?fallback:item.durationSeconds;
        }
        string JobName(DemoJob job){var value=Database.jobs.FirstOrDefault(x=>x.job==job);return value==null?job.ToString():value.displayName;}
        string TraitName(DemoTrait trait){var value=Database.traits.FirstOrDefault(x=>x.trait==trait);return value==null?trait.ToString():value.displayName;}
        string PersonalityName(DemoPersonality p){var value=Database.personalities.FirstOrDefault(x=>x.personality==p);return value==null?p.ToString():value.displayName;}

        bool Spend(int minutes,int money=0)
        {
            if(Phase!=DemoPhase.Day){Show("夜晚无法执行该操作");return false;}if(!tutorialMode&&ClockMinutes+minutes>Database.dayEndHour*60){Show("今天剩余时间不足");return false;}if(Player.money<money){Show("金钱不足");return false;}Player.money-=money;if(!tutorialMode)AdvanceDayTime(minutes,"玩家在"+(selectedEntrance?selectedEntrance.displayName:"当前地点")+"执行耗时行为");return true;
        }
        void Work(){if(selectedEntrance&&!CanWorkAt(selectedEntrance.location)){Show("你的身份不能在这里工作");return;}if(!Spend(Database.workMinutes))return;int pay=SalaryBlockedToday?0:Wage(Player.job);if(Player.isMayor&&Player.mayorMode==DemoMayorMode.EasyMayor)pay=Mathf.Max(pay,60);if(Player.trait==DemoTrait.Laundering)pay*=2;Player.money+=pay;RecordWorldEvent("WORK",-1,-99,selectedEntrance?selectedEntrance.displayName:"工作地点","工作赚取了 "+pay+" 元",false);Show("工作1小时，获得 "+pay+" 元");}
        void Heal(int cost,int minutes,int amount){if(Player.job==DemoJob.Chef)cost=Mathf.CeilToInt(cost*.9f);if(Player.job==DemoJob.Nurse)amount=Mathf.CeilToInt(amount*1.2f);if(!Spend(minutes,cost))return;Player.hp=Mathf.Min(Player.maxHp,Player.hp+amount);PlayerCombatant.hp=Player.hp;Show("恢复 "+amount+" HP");}
        void BuyWeapon(DemoWeapon weapon)
        {
            var config=Database.Weapon(weapon);string item="武器:"+config.displayName;
            EnsurePlayerInventoryModel();
            if(weapon==DemoWeapon.Mine){if(Player.mines>=5){Show("最多携带5枚地雷");return;}if(!CanStoreItem(item))return;if(!Spend(Database.shoppingMinutes,config.price))return;if(!Player.inventory.Contains(item))AddOwnedItem(item);Player.mines++;RecordWorldEvent("PURCHASE",-1,-99,selectedEntrance?selectedEntrance.displayName:"商店","购买了地雷",false,-1,weapon.ToString());Show("购买地雷，当前 "+Player.mines+" 枚");return;}
            if(Player.inventory.Contains(item)){Show("已经拥有 "+config.displayName+"，可在物品页分配快捷栏");return;}if(!CanStoreItem(item)||!Spend(Database.shoppingMinutes,config.price))return;AddOwnedItem(item);RecordWorldEvent("PURCHASE",-1,-99,selectedEntrance?selectedEntrance.displayName:"商店","购买了"+config.displayName,false,-1,weapon.ToString());Show("购买 "+config.displayName+"，在背包物品页分配到快捷栏");
        }
        void BuyItem(string item,int price)
        {
            EnsurePlayerInventoryModel();if(item=="地雷"&&Player.mines>=5){Show("最多携带5枚地雷");return;}if(!CanStoreItem(item)||!Spend(Database.shoppingMinutes,price))return;AddOwnedItem(item);if(item=="地雷")Player.mines++;RecordWorldEvent("PURCHASE",-1,-99,selectedEntrance?selectedEntrance.displayName:"商店","购买了"+item,false);Show("购买 "+item);
        }
        bool CanStoreItem(string item)
        {
            if(Player.inventory.Contains(item)||Player.inventory.Count<Database.inventorySlots)return true;Show("背包已满");return false;
        }
        void BuyArmor(string armorId,int amount,int price)
        {
            string existing=Player.inventory.FirstOrDefault(x=>x.StartsWith("防具:"));if(existing==null&&Player.inventory.Count>=Database.inventorySlots){Show("背包已满");return;}if(!Spend(Database.shoppingMinutes,price))return;
            if(existing!=null)Player.inventory.Remove(existing);Player.ownedItems.RemoveAll(x=>x!=null&&x.itemId!=null&&x.itemId.StartsWith("防具:"));string item=armorId=="armor_advanced"?"防具:高级":"防具:普通";AddOwnedItem(item);Player.armor=amount;PlayerCombatant.armor=amount;RecordWorldEvent("PURCHASE",-1,-99,selectedEntrance?selectedEntrance.displayName:"商店","购买并装备了"+item,false);Show("装备防具："+amount+" 护甲");
        }
        void EquipMask(string item)
        {
            EnsurePlayerInventoryModel();if(!Player.inventory.Contains(item)){Show("背包中没有"+item);return;}
            if(item=="隐身面具"&&Phase==DemoPhase.Night&&Player.invisibilitySpentTonight){Show("隐身面具本夜已经失效");return;}Player.mask=item;if(PlayerCombatant.display)PlayerCombatant.display.color=Phase==DemoPhase.Night&&item=="隐身面具"?new Color(1,1,1,.42f):Color.white;Show("佩戴："+item);
        }
        void UseConsumable(string item)
        {
            if(!Player.inventory.Contains(item))return;
            if(item=="绷带"){Player.hp=Mathf.Min(Player.maxHp,Player.hp+ItemAmount("bandage",20));PlayerCombatant.hp=Player.hp;}
            else if(item=="急救包"){Player.hp=Mathf.Min(Player.maxHp,Player.hp+ItemAmount("first_aid",50));PlayerCombatant.hp=Player.hp;}
            else if(item=="止痛剂")Player.painkillerUntil=ItemDuration("painkiller",30);
            else return;
            ConsumeOwnedItem(item);Show("使用："+item);
        }

        void AskName()
        {
            if(selectedBoss==null||!Spend(Database.askNameMinutes))return;float chance=Database.askNameChance+(Player.charm-1)*.5f;if(selectedBoss.personality==DemoPersonality.Kind||selectedBoss.personality==DemoPersonality.Brave||selectedBoss.personality==DemoPersonality.Selfless)chance+=.15f;if(selectedBoss.personality==DemoPersonality.Cowardly)chance-=.1f;if(selectedBoss.personality==DemoPersonality.Evil)chance-=.15f;
            if(UnityEngine.Random.value<chance){selectedBoss.playerKnowsName=true;var relation=GetRelationship(-1,selectedBoss.id);if(relation!=null)relation.knowsName=true;Show("对方告诉你：我叫"+selectedBoss.displayName);}else Show("对方拒绝透露姓名");
        }
        void RevealPlayer(){if(selectedBoss==null)return;selectedBoss.knowsPlayerName=true;var relation=GetRelationship(selectedBoss.id,-1);if(relation!=null)relation.knowsName=true;Show("你向对方透露了姓名");}
        void AskArea(){if(selectedBoss==null||!Spend(Database.askAreaMinutes))return;if(UnityEngine.Random.value<Database.askAreaChance){selectedBoss.playerKnowsArea=true;selectedBoss.playerKnownArea=selectedBoss.lastArea;Show("记录常去区域："+selectedBoss.lastArea);}else Show("对方没有透露常去地点");}
        void InviteCooperation()
        {
            if(selectedBoss==null)return;if(!Player.inventory.Contains("合作面具")){Show("需要先购买一张合作面具赠给对方");return;}if(!Spend(Database.cooperationMinutes))return;
            float chance=Database.cooperationChance+(selectedBoss.playerKnowsName&&selectedBoss.knowsPlayerName?.2f:0f)+(selectedBoss.personality==DemoPersonality.Selfless?.2f:selectedBoss.personality==DemoPersonality.Kind?.1f:selectedBoss.personality==DemoPersonality.Evil?-.15f:0f);selectedBoss.allied=UnityEngine.Random.value<chance;var a=GetRelationship(-1,selectedBoss.id);var b=GetRelationship(selectedBoss.id,-1);if(a!=null)a.allied=selectedBoss.allied;if(b!=null)b.allied=selectedBoss.allied;
            if(selectedBoss.allied){ConsumeOwnedItem("合作面具");if(Player.mask=="合作面具")Player.mask="无";selectedBoss.mask="合作面具";}Show(selectedBoss.allied?"对方接受合作并佩戴面具；你还需要另一张合作面具":"对方拒绝合作");
        }
        void Pickpocket(){if(selectedBoss==null||Player.trait!=DemoTrait.Thief){Show("你的命格不支持偷窃");return;}if(!Spend(Database.pickpocketMinutes))return;if(UnityEngine.Random.value<Database.pickpocketChance){int amount=UnityEngine.Random.Range(20,51);Player.money+=amount;selectedBoss.money=Mathf.Max(0,selectedBoss.money-amount);Show("偷到 "+amount+" 元");}else{var relation=GetRelationship(selectedBoss.id,-1);if(relation!=null)relation.affinity=Mathf.Max(-100,relation.affinity-25);Show("偷窃失败，关系恶化");}}

        public ConversationPolicy BuildConversationPolicy(BossRuntimeState dialogueBoss,string playerInput)
        {
            string lower=(playerInput??"").Trim().ToLowerInvariant();var relation=dialogueBoss==null?null:GetRelationship(dialogueBoss.id,-1);
            int trust=relation==null?0:relation.trust,suspicion=relation==null?100:relation.suspicion,affinity=relation==null?0:relation.affinity;
            bool threatening=ContainsAny(lower,"杀了你","弄死","宰了你","威胁","抢你","闭嘴");
            bool asksPlayerName=ContainsAny(lower,"我叫什么","我说的叫什么","我的名字是什么","还记得我叫什么","记得我的名字","我刚才叫什么");
            string topic=asksPlayerName?"PLAYER_NAME":ContainsAny(lower,"你是谁","你叫什么","你的姓名","你的名字")?"NAME":
                ContainsAny(lower,"准备","打算","计划","去哪","哪里去","干什么","做什么","今天要")?"PLAN":
                ContainsAny(lower,"职业","工作是什么","什么工作","身份","命格","能力")?"IDENTITY":
                ContainsAny(lower,"多少钱","有多少钱","武器","装备","背包","面具","防具","命运")?"RESOURCES":
                ContainsAny(lower,"同伙","队友","认识谁","关系","信任谁","喜欢谁","讨厌谁")?"RELATIONSHIPS":
                ContainsAny(lower,"谁杀","凶手","看见谁","知道什么","情报","尸体","怀疑谁","昨晚")?"INTELLIGENCE":
                ContainsAny(lower,"合作","结盟","组队","联盟","一起")?"COOPERATION":threatening?"THREAT":"SMALL_TALK";
            bool openPersonality=dialogueBoss!=null&&(dialogueBoss.personality==DemoPersonality.Kind||dialogueBoss.personality==DemoPersonality.Selfless||dialogueBoss.personality==DemoPersonality.Brave);
            bool mayRevealName=topic=="NAME"&&dialogueBoss!=null&&(dialogueBoss.playerKnowsName||(trust>=48&&suspicion<=55)||(openPersonality&&trust>=30&&suspicion<=45));
            string budget="VAGUE";
            if(threatening)budget="NONE";
            else if(topic=="PLAYER_NAME")budget=dialogueBoss!=null&&dialogueBoss.knowsPlayerName?"FULL":"NONE";
            else if(topic=="NAME")budget=mayRevealName?"FULL":trust>=28&&suspicion<70?"VAGUE":"NONE";
            else if(topic=="PLAN")budget=dialogueBoss!=null&&dialogueBoss.allied&&trust>=55?"FULL":trust>=55&&suspicion<=45?"LIMITED":trust>=25?"VAGUE":"NONE";
            else if(topic=="IDENTITY")budget=dialogueBoss!=null&&dialogueBoss.allied&&trust>=65?"FULL":trust>=60&&suspicion<=40?"LIMITED":trust>=30?"VAGUE":"NONE";
            else if(topic=="RESOURCES")budget=dialogueBoss!=null&&dialogueBoss.allied&&trust>=72?"LIMITED":trust>=35?"VAGUE":"NONE";
            else if(topic=="RELATIONSHIPS"||topic=="INTELLIGENCE")budget=dialogueBoss!=null&&dialogueBoss.allied&&trust>=78&&suspicion<=25?"FULL":trust>=65&&suspicion<=38?"LIMITED":trust>=35?"VAGUE":"NONE";
            else if(topic=="COOPERATION")budget=trust>=45&&suspicion<=55?"LIMITED":"VAGUE";
            string stance=threatening||suspicion>=78?"HOSTILE":suspicion>=58?"GUARDED":trust>=68?"OPEN":trust>=38?"CAUTIOUS":"WARY";
            string guidance=budget=="NONE"?"拒绝作答或要求对方先证明诚意。":budget=="VAGUE"?"只谈态度，不给出姓名、数值、地点、目标或具体行动。":budget=="LIMITED"?"最多透露一项低风险事实，也可以要求等价情报。":"可以坦白，但仍按人格保留会危及生存的底牌。";
            return new ConversationPolicy{requestedTopic=topic,disclosureBudget=budget,stance=stance,trust=trust,suspicion=suspicion,affinity=affinity,allied=dialogueBoss!=null&&dialogueBoss.allied,knowsPlayerName=dialogueBoss!=null&&dialogueBoss.knowsPlayerName,playerKnowsOwnName=dialogueBoss!=null&&dialogueBoss.playerKnowsName,mayRevealOwnName=mayRevealName,guidance=guidance};
        }

        static bool ContainsAny(string value,params string[] terms){return terms.Any(value.Contains);}
        static bool IsSensitiveConversationTopic(string topic){return topic=="NAME"||topic=="PLAYER_NAME"||topic=="PLAN"||topic=="IDENTITY"||topic=="RESOURCES"||topic=="RELATIONSHIPS"||topic=="INTELLIGENCE";}
        static int DisclosureRank(string value){switch((value??"").Trim().ToUpperInvariant()){case "FULL":return 3;case "LIMITED":return 2;case "VAGUE":return 1;default:return 0;}}

        AgentDialogueResult EnforceConversationPolicy(BossRuntimeState dialogueBoss,AgentDialogueResult result,ConversationPolicy policy)
        {
            if(result==null)result=new AgentDialogueResult();string budget=policy.disclosureBudget??"NONE";int allowed=DisclosureRank(budget),claimed=DisclosureRank(result.disclosure);
            bool revealName=policy.requestedTopic=="NAME"&&policy.mayRevealOwnName&&result.revealOwnName;result.revealOwnName=revealName;
            if(policy.requestedTopic=="PLAYER_NAME")
            {
                result.reply=dialogueBoss.knowsPlayerName?"你告诉过我，你叫"+Player.displayName+"。":"你还没有把真实姓名告诉我。";result.disclosure=dialogueBoss.knowsPlayerName?"FULL":"NONE";result.intent=dialogueBoss.knowsPlayerName?"SMALL_TALK":"REFUSE";
            }
            else if(IsSensitiveConversationTopic(policy.requestedTopic)&&(allowed==0||(allowed==1&&policy.requestedTopic!="NAME")||claimed>allowed))
            {result.reply=GuardedDialogueReply(dialogueBoss,policy);result.disclosure=budget;result.intent=allowed==0?"REFUSE":result.intent;}
            if(policy.requestedTopic=="NAME"&&!revealName)
            {result.reply=GuardedDialogueReply(dialogueBoss,policy);result.disclosure=budget;result.intent="REFUSE";}
            string reply=string.IsNullOrWhiteSpace(result.reply)?GuardedDialogueReply(dialogueBoss,policy):result.reply.Trim();
            reply=Regex.Replace(reply,@"(?<![A-Za-z0-9])[A-Ka-k]-[1-3](?![A-Za-z0-9])","某个内部身份");
            foreach(var person in Bosses.Where(x=>x!=null&&!x.playerKnowsName&&!(x==dialogueBoss&&revealName)))if(!string.IsNullOrWhiteSpace(person.displayName))reply=reply.Replace(person.displayName,"某个参与者");
            if(revealName&&!reply.Contains(dialogueBoss.displayName))reply="我叫"+dialogueBoss.displayName+"。"+reply;
            string counter=(result.counterQuestion??"").Trim();if(!string.IsNullOrWhiteSpace(counter)&&!reply.Contains(counter)&&!reply.EndsWith("？",StringComparison.Ordinal)&&!reply.EndsWith("?",StringComparison.Ordinal))reply+=" "+counter;
            result.reply=reply.Length<=260?reply:reply.Substring(0,260);return result;
        }

        string GuardedDialogueReply(BossRuntimeState dialogueBoss,ConversationPolicy policy)
        {
            bool knowsPlayer=dialogueBoss!=null&&dialogueBoss.knowsPlayerName;
            switch(policy.requestedTopic)
            {
                case "NAME":return knowsPlayer?"名字不是白送的。先说说你能提供什么。":"你连自己的名字都没告诉我，凭什么先问我的？";
                case "PLAYER_NAME":return knowsPlayer?"你告诉过我，你叫"+Player.displayName+"。":"你还没有把真实姓名告诉我。";
                case "PLAN":return policy.disclosureBudget=="VAGUE"?"我会先处理自己的事。你这么关心我的去向，是想做什么？":"我的去向与你无关。";
                case "IDENTITY":return "身份在这里会招来麻烦。等我确定你可信再谈。";
                case "RESOURCES":return "我的底牌不会摆在街上给人清点。";
                case "RELATIONSHIPS":return "我和谁来往是我的事。你可以先说说自己信任谁。";
                case "INTELLIGENCE":return "情报可以换，但你得先拿一条同等分量的消息。";
                default:return policy.stance=="HOSTILE"?"到此为止。离我远点。":"先说说你为什么想知道。";
            }
        }

        bool RegisterTruthfulPlayerName(BossRuntimeState dialogueBoss,RelationshipState bossOpinion,string playerInput)
        {
            if(dialogueBoss==null||string.IsNullOrWhiteSpace(Player.displayName)||string.IsNullOrWhiteSpace(playerInput)||playerInput.IndexOf(Player.displayName,StringComparison.OrdinalIgnoreCase)<0)return false;
            bool newlyLearned=!dialogueBoss.knowsPlayerName;dialogueBoss.knowsPlayerName=true;if(bossOpinion!=null)bossOpinion.knowsName=true;return newlyLearned;
        }

        void SubmitBossDialogue()
        {
            if(selectedBoss==null||dialogueRequestPending||string.IsNullOrWhiteSpace(dialogueInput))return;
            var dialogueBoss=selectedBoss;string input=dialogueInput.Trim();dialogueInput="";dialogueHistory.Add("你："+input);TrimHistory(dialogueHistory);dialogueRequestPending=true;dialogueStatus="对方正在思考……";
            string history=string.Join("\n",dialogueHistory.Skip(Mathf.Max(0,dialogueHistory.Count-8)));
            bool requested=agentDecisionService!=null&&agentDecisionService.RequestConversation(this,dialogueBoss,input,history,(result,error)=>ApplyBossDialogue(dialogueBoss,result,error,input));
            if(!requested)ApplyBossDialogue(dialogueBoss,LocalBossDialogue(dialogueBoss,input),"LLM 不可用，使用本地对话",input);
        }
        void ApplyBossDialogue(BossRuntimeState dialogueBoss,AgentDialogueResult result,string error,string playerInput)
        {
            dialogueRequestPending=false;if(dialogueBoss==null||!dialogueBoss.alive)return;
            if(result==null)result=LocalBossDialogue(dialogueBoss,playerInput);
            var bossOpinion=GetRelationship(dialogueBoss.id,-1);var playerOpinion=GetRelationship(-1,dialogueBoss.id);
            string input=(playerInput??"").ToLowerInvariant();bool playerClaimsName=input.Contains("我叫")||input.Contains("名字是")||input.Contains("叫我");bool playerProvidedName=!string.IsNullOrWhiteSpace(Player.displayName)&&input.Contains(Player.displayName.ToLowerInvariant());
            bool newlyLearnedPlayerName=RegisterTruthfulPlayerName(dialogueBoss,bossOpinion,playerInput);
            var conversationPolicy=BuildConversationPolicy(dialogueBoss,playerInput);result=EnforceConversationPolicy(dialogueBoss,result,conversationPolicy);bool asksName=conversationPolicy.requestedTopic=="NAME";bool discussesCooperation=input.Contains("合作")||input.Contains("结盟")||input.Contains("组队")||input.Contains("联盟")||input.Contains("一起");bool threatening=input.Contains("杀了你")||input.Contains("弄死")||input.Contains("威胁")||input.Contains("宰了你");
            result.relationshipDelta=Mathf.Clamp(result.relationshipDelta,-8,8);if(threatening)result.relationshipDelta=Mathf.Min(result.relationshipDelta,-5);
            if(bossOpinion!=null){bossOpinion.affinity=Mathf.Clamp(bossOpinion.affinity+result.relationshipDelta,-100,100);bossOpinion.trust=Mathf.Clamp(bossOpinion.trust+Mathf.RoundToInt(result.relationshipDelta*.7f),0,100);bossOpinion.suspicion=Mathf.Clamp(bossOpinion.suspicion-Mathf.RoundToInt(result.relationshipDelta*.8f)+(threatening?24:0),0,100);}
            if(playerOpinion!=null){playerOpinion.affinity=Mathf.Clamp(playerOpinion.affinity+Mathf.RoundToInt(result.relationshipDelta*.5f),-100,100);playerOpinion.trust=Mathf.Clamp(playerOpinion.trust+Mathf.RoundToInt(result.relationshipDelta*.3f),0,100);}
            string intent=(result.intent??"").Trim().ToUpperInvariant();
            if(newlyLearnedPlayerName)AddAgentMemory(dialogueBoss,"LEARNED_NAME",-1,AreaName(PlayerCombatant.transform.position),"玩家主动告诉了我真实姓名。");
            else if(playerClaimsName&&!playerProvidedName)AddAgentMemory(dialogueBoss,"CLAIMED_NAME",-1,AreaName(PlayerCombatant.transform.position),"玩家自称使用了另一个名字，真实性未知。");
            int trust=bossOpinion==null?0:bossOpinion.trust,suspicion=bossOpinion==null?100:bossOpinion.suspicion;bool naturallyOpen=dialogueBoss.personality==DemoPersonality.Kind||dialogueBoss.personality==DemoPersonality.Selfless||dialogueBoss.personality==DemoPersonality.Brave;bool mayReveal=asksName&&conversationPolicy.mayRevealOwnName;
            if(result.revealOwnName&&mayReveal)
            {dialogueBoss.playerKnowsName=true;if(playerOpinion!=null)playerOpinion.knowsName=true;}
            string cooperation=discussesCooperation?(result.cooperation??"NONE").Trim().ToUpperInvariant():"NONE";
            bool desperate=dialogueBoss.personality==DemoPersonality.Survivalist&&dialogueBoss.hp<dialogueBoss.maxHp*.45f;bool willingToCooperate=bossOpinion!=null&&!threatening&&suspicion<=68&&((trust>=45)||(naturallyOpen&&trust>=28)||(desperate&&trust>=20));
            if(cooperation=="ACCEPT"&&!willingToCooperate){cooperation="REJECT";result.reply="我还不能信任你，合作暂时不成立。";}
            if(cooperation=="ACCEPT")
            {
                if(Player.inventory.Contains("合作面具"))
                {
                    dialogueBoss.allied=true;if(playerOpinion!=null)playerOpinion.allied=true;if(bossOpinion!=null)bossOpinion.allied=true;ConsumeOwnedItem("合作面具");if(Player.mask=="合作面具")Player.mask="无";dialogueBoss.mask="合作面具";
                    if(bossOpinion!=null){bossOpinion.trust=Mathf.Max(bossOpinion.trust,58);bossOpinion.suspicion=Mathf.Max(0,bossOpinion.suspicion-16);}if(playerOpinion!=null)playerOpinion.trust=Mathf.Max(playerOpinion.trust,45);
                    AddAgentMemory(dialogueBoss,"COOPERATION",-1,AreaName(PlayerCombatant.transform.position),"我与玩家建立了合作关系。");
                }
                else result.reply+="（你没有可交付的合作面具，关系暂未成立。）";
            }
            else if(cooperation=="END")
            {dialogueBoss.allied=false;if(playerOpinion!=null)playerOpinion.allied=false;if(bossOpinion!=null){bossOpinion.allied=false;bossOpinion.suspicion=Mathf.Min(100,bossOpinion.suspicion+12);}}
            bool deceptive=dialogueBoss.personality==DemoPersonality.Evil||dialogueBoss.personality==DemoPersonality.Mad||dialogueBoss.trait==DemoTrait.Fraud;
            if((cooperation=="ACCEPT"||dialogueBoss.allied)&&deceptive&&suspicion>=38&&(result.hiddenIntent??"").Trim().Equals("BETRAY_LATER",StringComparison.OrdinalIgnoreCase))
            {dialogueBoss.plansBetrayalAgainstPlayer=true;AddAgentMemory(dialogueBoss,"SECRET_INTENT",-1,AreaName(PlayerCombatant.transform.position),"我表面维持合作，但计划在有利时背叛玩家。");}
            if(!string.IsNullOrWhiteSpace(result.memoryNote))AddAgentMemory(dialogueBoss,"CONVERSATION",-1,AreaName(PlayerCombatant.transform.position),result.memoryNote);
            SyncRelationshipFlags();if(selectedBoss==dialogueBoss){dialogueHistory.Add((dialogueBoss.playerKnowsName?dialogueBoss.displayName:"对方")+"："+result.reply);TrimHistory(dialogueHistory);dialogueStatus=string.IsNullOrWhiteSpace(error)?"Source: LLM":"Source: Local fallback（"+error+"）";}dialogueBoss.lastProviderStatus=string.IsNullOrWhiteSpace(error)?"LLM 对话完成":"LLM 对话失败，使用 Local";
            if(dialogueBoss.id>=0&&dialogueBoss.id<bossControllers.Count&&bossControllers[dialogueBoss.id])bossControllers[dialogueBoss.id].RequestReplan(cooperation=="NONE"?AgentDecisionTrigger.LearnedName:AgentDecisionTrigger.CooperationChanged);
        }
        AgentDialogueResult LocalBossDialogue(BossRuntimeState dialogueBoss,string input)
        {
            string lower=(input??"").ToLowerInvariant();var relation=dialogueBoss==null?null:GetRelationship(dialogueBoss.id,-1);int affinity=relation==null?0:relation.affinity;var policy=BuildConversationPolicy(dialogueBoss,input);
            string smallTalk=dialogueBoss.personality==DemoPersonality.Kind?"今天街上不太安稳。你一路上看见什么了吗？":dialogueBoss.personality==DemoPersonality.Cowardly||dialogueBoss.personality==DemoPersonality.Survivalist?"别站得太近。你找我是为了什么？":dialogueBoss.personality==DemoPersonality.Evil||dialogueBoss.trait==DemoTrait.Fraud?"有意思。先说说，你觉得自己能拿什么来交换？":"我听见了。说说你真正想要什么。";
            var result=new AgentDialogueResult{reply=smallTalk,intent="SMALL_TALK",disclosure="VAGUE",counterQuestion="",cooperation="NONE",hiddenIntent="NONE",relationshipDelta=0,memoryNote="玩家主动与我交谈，我保留了自己的底牌。",reason="本地关系与信息边界规则"};
            if(lower.Contains("我叫")||lower.Contains("名字是")){result.intent="REVEAL_PLAYER_NAME";result.reply="好，我记住了。";}
            if(policy.requestedTopic=="NAME"){result.revealOwnName=policy.mayRevealOwnName;result.disclosure=result.revealOwnName?"FULL":policy.disclosureBudget;result.reply=result.revealOwnName?"我叫"+dialogueBoss.displayName+"。这个名字别随便告诉别人。":GuardedDialogueReply(dialogueBoss,policy);}
            else if(IsSensitiveConversationTopic(policy.requestedTopic)){result.disclosure=policy.disclosureBudget;result.reply=GuardedDialogueReply(dialogueBoss,policy);}
            if(lower.Contains("合作")||lower.Contains("结盟")||lower.Contains("一起")){bool accept=affinity>20||dialogueBoss.personality==DemoPersonality.Kind||dialogueBoss.personality==DemoPersonality.Selfless;result.cooperation=accept?"ACCEPT":"REJECT";result.reply=accept?"可以，至少现在我们需要彼此照应。":"不行，我还不能相信你。";result.relationshipDelta=accept?4:-1;}
            if(lower.Contains("威胁")||lower.Contains("杀了你")||lower.Contains("弄死")){result.reply="那就离我远点。";result.relationshipDelta=-8;result.memoryNote="玩家威胁了我，需要提高警惕。";}
            return result;
        }
        static void TrimHistory(List<string> history){while(history.Count>14)history.RemoveAt(0);}

        void DrawShopDialogue()
        {
            GUILayout.BeginVertical(ui.speechBox);
            GUILayout.Label("和店员聊聊",ui.heading);GUILayout.Label("描述你的预算和需求，让店员帮你挑选。",ui.muted);GUILayout.Space(8);
            foreach(var line in shopDialogueHistory.Skip(Mathf.Max(0,shopDialogueHistory.Count-4)))GUILayout.Label(line);
            GUILayout.Label(shopDialogueStatus,ui.muted);GUILayout.Space(8);GUILayout.BeginHorizontal();shopDialogueInput=GUILayout.TextField(shopDialogueInput,180,GUILayout.Height(40),GUILayout.ExpandWidth(true));
            GUI.enabled=!shopRequestPending&&!string.IsNullOrWhiteSpace(shopDialogueInput);if(GUILayout.Button(shopRequestPending?"思考中…":"询问店员",ui.compact,GUILayout.Width(124),GUILayout.Height(40)))SubmitShopDialogue();GUI.enabled=true;GUILayout.EndHorizontal();
            if(!string.IsNullOrWhiteSpace(shopRecommendedItem)&&GUILayout.Button("购买店员推荐："+ShopItemDisplayName(shopRecommendedItem)))BuyRecommendedShopItem();
            GUILayout.EndVertical();
        }
        void SubmitShopDialogue()
        {
            if(shopRequestPending||string.IsNullOrWhiteSpace(shopDialogueInput))return;string input=shopDialogueInput.Trim();shopDialogueInput="";shopDialogueHistory.Add("你："+input);TrimHistory(shopDialogueHistory);shopRequestPending=true;shopDialogueStatus="店员正在查看商品……";
            bool requested=agentDecisionService!=null&&agentDecisionService.RequestShop(this,input,string.Join("\n",shopDialogueHistory),(result,error)=>
            {
                shopRequestPending=false;if(result==null){shopDialogueStatus="LLM 暂不可用。建议先买绷带，夜晚前确保有武器。";shopRecommendedItem=Player.hp<Player.maxHp?"bandage":"Pistol";return;}
                shopRecommendedItem=IsValidShopItem(result.recommendedItemId)?result.recommendedItemId:"";shopDialogueHistory.Add("店员："+result.reply);TrimHistory(shopDialogueHistory);shopDialogueStatus=string.IsNullOrWhiteSpace(error)?"Source: LLM":"Source: Local fallback";
            });
            if(!requested){shopRequestPending=false;shopDialogueStatus="LLM 暂不可用。建议根据伤势和预算选购。";shopRecommendedItem=Player.hp<Player.maxHp?"bandage":"Pistol";}
        }
        bool IsValidShopItem(string id){if(string.IsNullOrWhiteSpace(id))return false;DemoWeapon weapon;if(Enum.TryParse(id,true,out weapon))return Database.Weapon(weapon)!=null;return Database.items.Any(x=>x.id.Equals(id,StringComparison.OrdinalIgnoreCase));}
        string ShopItemDisplayName(string id){DemoWeapon weapon;if(Enum.TryParse(id,true,out weapon))return Database.Weapon(weapon).displayName;var item=Database.items.FirstOrDefault(x=>x.id.Equals(id,StringComparison.OrdinalIgnoreCase));return item==null?id:item.displayName;}
        void BuyRecommendedShopItem()
        {
            DemoWeapon weapon;if(Enum.TryParse(shopRecommendedItem,true,out weapon)){BuyWeapon(weapon);return;}var item=Database.items.FirstOrDefault(x=>x.id.Equals(shopRecommendedItem,StringComparison.OrdinalIgnoreCase));if(item==null)return;if(item.id=="armor_basic"||item.id=="armor_advanced")BuyArmor(item.id,item.amount,item.price);else BuyItem(item.displayName,item.price);
        }

        void OnGUI()
        {
            if(ui==null)ui=new DemoUiArt();if(ui.button==null)ui.BuildStyles(GUI.skin);
            oldButtonStyle=GUI.skin.button;oldBoxStyle=GUI.skin.box;oldLabelStyle=GUI.skin.label;oldTextFieldStyle=GUI.skin.textField;
            GUI.skin.button=ui.button;GUI.skin.box=ui.box;GUI.skin.label=ui.label;GUI.skin.textField=ui.textField;
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);Matrix4x4 old=GUI.matrix;GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));float logicalWidth=Screen.width/scale,logicalHeight=Screen.height/scale;
            if(!gameStarted){DrawTitleScreen(logicalWidth,logicalHeight);GUI.matrix=old;RestoreUiSkin();return;}
            if(transitionLoading){GUI.Box(new Rect(logicalWidth*.5f-310,logicalHeight*.5f-55,620,110),transitionLoadingText+"\n世界暂停，完成后自动继续。",ui.notice);GUI.matrix=old;RestoreUiSkin();return;}
            if(Phase==DemoPhase.Night&&!inHomeInterior)DrawNightVision(logicalWidth,logicalHeight);
            else if(nightOverlayAlpha>.001f){Color previous=GUI.color;GUI.color=new Color(.025f,.04f,.095f,nightOverlayAlpha*.45f);GUI.DrawTexture(new Rect(0,0,logicalWidth,logicalHeight),overlayPixel);GUI.color=previous;}
            DrawCompactHud(logicalWidth,logicalHeight);
            if(Time.unscaledTime<messageUntil)GUI.Box(new Rect((logicalWidth-720)*.5f,logicalHeight-148,720,44),message,ui.notice);
            DrawContextPrompt(logicalWidth,logicalHeight);
            if(panel!=Panel.None)DrawPanel(logicalWidth,logicalHeight);
            if(tutorialMode)DrawTutorialOverlay(logicalWidth,logicalHeight);
            if(Phase==DemoPhase.GameOver)DrawGameOverOverlay(logicalWidth,logicalHeight);
            GUI.matrix=old;RestoreUiSkin();
        }

        void DrawGameOverOverlay(float width,float height)
        {
            Color old=GUI.color;GUI.color=new Color(.01f,.02f,.04f,.78f);GUI.DrawTexture(new Rect(0,0,width,height),overlayPixel);GUI.color=old;Rect card=new Rect(width*.5f-300,height*.5f-150,600,300);GUI.Box(card,"",ui.panelFrame);GUI.Label(new Rect(card.x+40,card.y+28,520,48),tutorialMode?"教程结束":"本轮结束",ui.title);GUI.Label(new Rect(card.x+55,card.y+90,490,70),message,ui.centerLabel);
            bool canLoad=!tutorialMode&&File.Exists(SavePath);if(canLoad&&GUI.Button(new Rect(card.x+70,card.y+190,215,48),"读取最近存档",ui.button)){gameStarted=true;LoadGame();return;}
            if(GUI.Button(new Rect(card.x+(canLoad?315:192),card.y+190,215,48),"返回主菜单",ui.button))RestartToMainMenu();
        }

        void RestoreUiSkin(){GUI.skin.button=oldButtonStyle;GUI.skin.box=oldBoxStyle;GUI.skin.label=oldLabelStyle;GUI.skin.textField=oldTextFieldStyle;}
        void DrawHudIcon(Texture2D texture,float x,float y,float size){if(texture)GUI.DrawTexture(new Rect(x,y,size,size),texture,ScaleMode.ScaleToFit,true);}
        void DrawProgress(Rect rect,float value,Texture2D fill)
        {
            value=Mathf.Clamp01(value);Color old=GUI.color;GUI.color=new Color(.12f,.18f,.23f);GUI.DrawTexture(rect,overlayPixel);GUI.color=fill==ui.progressRed?new Color(.87f,.32f,.33f):new Color(.24f,.69f,.8f);GUI.DrawTexture(new Rect(rect.x+1,rect.y+1,(rect.width-2)*value,rect.height-2),overlayPixel);GUI.color=old;
        }

        void DrawTitleScreen(float width,float height)
        {
            if(ui.titleBackground)GUI.DrawTexture(new Rect(0,0,width,height),ui.titleBackground,ScaleMode.ScaleAndCrop,true);
            Color before=GUI.color;GUI.color=new Color(.025f,.045f,.075f,.72f);GUI.DrawTexture(new Rect(0,0,width,height),overlayPixel);GUI.color=before;
            Rect card=new Rect(width*.5f-330,height*.5f-270,660,540);GUI.Box(card,"",ui.panelFrame);
            if(ui.titleBar)GUI.DrawTexture(new Rect(card.x+55,card.y+32,550,82),ui.titleBar,ScaleMode.StretchToFill,true);
            GUI.Label(new Rect(card.x+45,card.y+34,570,72),"大逃杀都市",ui.title);
            GUI.Label(new Rect(card.x+60,card.y+110,540,42),"24人七日社会推理 · 选择开局身份",ui.centerLabel);
            if(titleAiSettings)
            {
                GUI.Label(new Rect(card.x+70,card.y+158,520,30),"AI 接口设置",ui.heading);
                GUI.Label(new Rect(card.x+70,card.y+196,520,27),"API Key（仅保留到退出游戏，不写入项目或存档）",ui.label);
                titleApiKey=GUI.PasswordField(new Rect(card.x+70,card.y+225,520,38),titleApiKey,'●',256,ui.textField);
                GUI.Label(new Rect(card.x+70,card.y+273,520,27),"接口地址（HTTPS 完整地址或服务器根地址）",ui.label);
                titleEndpoint=GUI.TextField(new Rect(card.x+70,card.y+302,520,38),titleEndpoint,300,ui.textField);
                GUI.Label(new Rect(card.x+70,card.y+350,520,27),"模型名称",ui.label);
                titleModel=GUI.TextField(new Rect(card.x+70,card.y+379,520,38),titleModel,100,ui.textField);
                if(GUI.Button(new Rect(card.x+70,card.y+433,170,42),"保存设置"))
                {
                    if(AgentApiSettings.Save(titleApiKey,titleEndpoint,titleModel,out var error))
                    {titleApiKey="";titleAiSettings=false;titleSettingsMessage="";}
                    else titleSettingsMessage=error;
                }
                if(GUI.Button(new Rect(card.x+245,card.y+433,170,42),"清除 Key"))
                {AgentApiSettings.ClearKey();titleApiKey="";titleSettingsMessage="已清除本次运行的 Key。";}
                if(GUI.Button(new Rect(card.x+420,card.y+433,170,42),"返回"))
                {titleApiKey="";titleAiSettings=false;titleSettingsMessage="";}
                GUI.Label(new Rect(card.x+70,card.y+485,520,45),string.IsNullOrEmpty(titleSettingsMessage)?
                    "无 Key 时由本地决策运行；填入后由接口规划，本地规则执行与兜底。":titleSettingsMessage,ui.muted);
                return;
            }
            if(titleHelp)
            {
                GUI.Label(new Rect(card.x+72,card.y+162,516,215),"白天工作、购物、调查案件并建立关系。夜晚只有视野扇形内可见，身后听觉范围只显示模糊影子。\n\nWASD 移动，方向键攻击，E 互动，F 搜刮，K 公报尸体，I/J/M/B 打开功能界面，1—6 使用快捷栏。",ui.label);
                if(GUI.Button(new Rect(card.x+145,card.y+414,370,54),"返回主菜单"))titleHelp=false;
                return;
            }
            if(GUI.Button(new Rect(card.x+90,card.y+158,230,45),"简单 · 市长高薪"))BeginNewGame(DemoMayorMode.EasyMayor);
            if(GUI.Button(new Rect(card.x+340,card.y+158,230,45),"普通 · 非市长"))BeginNewGame(DemoMayorMode.NormalCitizen);
            if(GUI.Button(new Rect(card.x+90,card.y+211,230,45),"市长 · 随机职业"))BeginNewGame(DemoMayorMode.MayorOnly);
            if(GUI.Button(new Rect(card.x+340,card.y+211,230,45),"概率 · 可能市长"))BeginNewGame(DemoMayorMode.Random);
            if(GUI.Button(new Rect(card.x+145,card.y+264,370,44),"教程模式 · 固定推理演练"))BeginTutorial();
            bool hasSave=File.Exists(SavePath);if(GUI.Button(new Rect(card.x+145,card.y+314,370,44),hasSave?"继续存档":"继续存档（无存档）",hasSave?ui.button:ui.disabledButton)&&hasSave){gameStarted=true;LoadGame();}
            if(GUI.Button(new Rect(card.x+145,card.y+364,180,44),"操作说明"))titleHelp=true;
            if(GUI.Button(new Rect(card.x+335,card.y+364,180,44),"AI 接口设置"))
            {titleEndpoint=AgentApiSettings.Endpoint;titleModel=AgentApiSettings.Model;titleApiKey=AgentApiSettings.ApiKey;titleSettingsMessage="";titleAiSettings=true;}
            if(GUI.Button(new Rect(card.x+145,card.y+414,370,44),"退出游戏"))Application.Quit();
            if(GUI.Button(new Rect(card.x+145,card.y+465,370,34),AgentDecisionService.ForceOffline?"决策模式：纯本地 AI":AgentApiSettings.Configured?"决策模式：接口规划 + 本地兜底":"决策模式：本地 AI（未填写 Key）",ui.compact))AgentDecisionService.ForceOffline=!AgentDecisionService.ForceOffline;
            GUI.Label(new Rect(card.x+70,card.y+505,520,26),"主角："+Player.displayName+" · 所有人空手开局",ui.centerLabel);
        }

        void DrawContextPrompt(float width,float height)
        {
            if(panel!=Panel.None||!PlayerCombatant.Alive)return;Rect prompt=new Rect((width-420)*.5f,height-94,420,38);
            if(inHomeInterior){string room=activeHomeOwnerId==-2?"停尸房 · F 查看已公报尸体":activeHomeOwnerId>=0?"他人住宅 · 白天按 F 搜查":"我的公寓";GUI.Box(prompt,Vector2.Distance(PlayerCombatant.transform.position,homeInteriorExit)<2.1f?"E 离开 · 走过门槛也可离开":room+" · 向下走到门口离开",ui.notice);return;}
            var nearbyMortuary=FindObjectsOfType<MortuaryDoor>().FirstOrDefault(x=>Vector2.Distance(x.transform.position,PlayerCombatant.transform.position)<Database.entranceInteractionRadius);if(nearbyMortuary){GUI.Box(prompt,"E 进入停尸房（仅白天）",ui.notice);return;}
            var nearbyHome=FindObjectsOfType<ParticipantHomeDoor>().FirstOrDefault(x=>Vector2.Distance(x.transform.position,PlayerCombatant.transform.position)<Database.entranceInteractionRadius);if(nearbyHome){GUI.Box(prompt,"E 进入住宅 H"+(nearbyHome.ownerId+1),ui.notice);return;}
            var nearbyEntrance=CityEntrances.FirstOrDefault(x=>Vector2.Distance(x.transform.position,PlayerCombatant.transform.position)<Database.entranceInteractionRadius);if(nearbyEntrance){GUI.Box(prompt,"E 进入/使用："+LocationName(nearbyEntrance.location),ui.notice);return;}
            var nearbyBoss=bossControllers.Where(x=>x&&x.combatant.Alive&&Vector2.Distance(x.transform.position,PlayerCombatant.transform.position)<Database.conversationRadius).OrderBy(x=>Vector2.Distance(x.transform.position,PlayerCombatant.transform.position)).FirstOrDefault();if(nearbyBoss&&Phase==DemoPhase.Day){GUI.Box(prompt,"E 交谈："+(nearbyBoss.state.playerKnowsName?nearbyBoss.state.displayName:"陌生参与者"),ui.notice);return;}
            var corpse=corpses.FirstOrDefault(x=>!x.looted&&x.victim&&Vector2.Distance(x.victim.transform.position,PlayerCombatant.transform.position)<Database.corpseInteractionRadius);if(corpse!=null)GUI.Box(prompt,"F 搜刮尸体",ui.notice);
        }
        void DrawPanel(float width,float height)
        {
            if(previousPanel!=panel){previousPanel=panel;panelScroll=Vector2.zero;}
            Color previous=GUI.color;GUI.color=new Color(0,0,0,.55f);GUI.DrawTexture(new Rect(0,0,width,height),overlayPixel);GUI.color=previous;
            Rect box=new Rect((width-900)*.5f,(height-564)*.5f,900,564);GUI.Box(box,"",ui.panelFrame);
            GUI.Label(new Rect(box.x+34,box.y+26,700,34),PanelTitle(),ui.heading);
            if(GUI.Button(new Rect(box.xMax-130,box.y+25,94,34),"关闭  Esc",ui.compact)){panel=Panel.None;return;}
            GUILayout.BeginArea(new Rect(box.x+34,box.y+76,832,454));panelScroll=GUILayout.BeginScrollView(panelScroll);
            switch(panel)
            {
                case Panel.Location:DrawLocation();break;case Panel.Conversation:DrawConversation();break;case Panel.Inquiry:DrawInquiry();break;case Panel.Journal:DrawJournal();break;case Panel.Intelligence:DrawIntelligence();break;case Panel.Story:DrawStory();break;case Panel.Inventory:DrawInventory();break;case Panel.Status:DrawStatus();break;case Panel.Map:DrawMap();break;case Panel.Corpse:DrawCorpse();break;case Panel.Mortuary:DrawMortuary();break;case Panel.Help:DrawHelp();break;case Panel.Debug:DrawDebug();break;case Panel.Result:DrawResult();break;
            }
            GUILayout.EndScrollView();GUILayout.EndArea();
        }
        void DrawLocation()
        {
            if(!selectedEntrance)return;
            if(selectedEntrance.location==CityLocation.Shop){DrawShopDialogue();DrawWorkStatus(CityLocation.Shop);if(CanWorkAt(CityLocation.Shop)&&GUILayout.Button("执行本职工作（"+Database.workMinutes+"分钟 / 工资 $"+Wage(Player.job)+"）"))Work();DrawShopCatalog();return;}
            GUILayout.BeginHorizontal();if(ui.LocationIcon(selectedEntrance.location))GUILayout.Label(ui.LocationIcon(selectedEntrance.location),GUILayout.Width(56),GUILayout.Height(56));GUILayout.Label(LocationName(selectedEntrance.location),ui.heading,GUILayout.Height(56));GUILayout.EndHorizontal();
            DrawWorkStatus(selectedEntrance.location);
            if(CanWorkAt(selectedEntrance.location)&&GUILayout.Button("执行本职工作（"+Database.workMinutes+"分钟 / 工资 $"+Wage(Player.job)+"）"))Work();
            switch(selectedEntrance.location)
            {
                case CityLocation.Home:GUILayout.Label("住宅 / 玩家家");if(GUILayout.Button("进入住宅室内"))EnterHomeInterior();if(Phase==DemoPhase.Day&&GUILayout.Button("休息到夜晚"))AdvanceDayTime(Database.dayEndHour*60-ClockMinutes,"玩家在家休息到夜晚");if(Phase==DemoPhase.Night&&Player.trait==DemoTrait.Gatekeeper&&GUILayout.Button("守门：睡觉并跳过夜晚"))NightRemaining=0;break;
                case CityLocation.Work:GUILayout.Label("办公与城市服务工作区");break;
                case CityLocation.Shop:GUILayout.Label("武器与补给（购买后占用背包格）");foreach(var w in Database.weapons)if(GUILayout.Button(w.displayName+"  $"+w.price))BuyWeapon(w.weapon);if(GUILayout.Button("绷带 $"+ItemPrice("bandage",35)))BuyItem("绷带",ItemPrice("bandage",35));if(GUILayout.Button("急救包 $"+ItemPrice("first_aid",80)))BuyItem("急救包",ItemPrice("first_aid",80));if(GUILayout.Button("止痛剂 $"+ItemPrice("painkiller",45)))BuyItem("止痛剂",ItemPrice("painkiller",45));if(GUILayout.Button("普通防具 $"+ItemPrice("armor_basic",120)))BuyArmor("armor_basic",ItemAmount("armor_basic",20),ItemPrice("armor_basic",120));if(GUILayout.Button("高级防具 $"+ItemPrice("armor_advanced",240)))BuyArmor("armor_advanced",ItemAmount("armor_advanced",40),ItemPrice("armor_advanced",240));if(GUILayout.Button("隐身面具 $"+ItemPrice("mask_invisible",180)))BuyItem("隐身面具",ItemPrice("mask_invisible",180));if(GUILayout.Button("匿名面具 $"+ItemPrice("mask_anonymous",140)))BuyItem("匿名面具",ItemPrice("mask_anonymous",140));if(GUILayout.Button("合作面具 $"+ItemPrice("mask_coop",100)))BuyItem("合作面具",ItemPrice("mask_coop",100));break;
                case CityLocation.Restaurant:if(GUILayout.Button("简餐 $"+Database.simpleMealCost+" / "+Database.simpleMealMinutes+"分钟 / +"+Database.simpleMealHealing+"HP"))Heal(Database.simpleMealCost,Database.simpleMealMinutes,Database.simpleMealHealing);if(GUILayout.Button("治疗 $"+Database.treatmentCost+" / "+Database.treatmentMinutes+"分钟 / +"+Database.treatmentHealing+"HP"))Heal(Database.treatmentCost,Database.treatmentMinutes,Database.treatmentHealing);break;
                case CityLocation.Entertainment:if(GUILayout.Button("娱乐 $"+Database.entertainmentCost+" / "+Database.entertainmentMinutes+"分钟 / 理智+"+Database.entertainmentSanity)&&Spend(Database.entertainmentMinutes,Database.entertainmentCost)){Player.sanity=Mathf.Min(100,Player.sanity+Database.entertainmentSanity);Show("理智恢复");}break;
                case CityLocation.Campus:DrawFateTraining();break;
                case CityLocation.InternetCafe:int infoCost=Player.job==DemoJob.InternetCafeManager?Mathf.CeilToInt(Database.investigationCost*.9f):Database.investigationCost;if(GUILayout.Button("查询公开记录 $"+infoCost+" / "+Database.investigationMinutes+"分钟"))BuyPublicRecord(infoCost);break;
                case CityLocation.Danger:if(GUILayout.Button("打听战斗人物 $"+Database.dangerInformationCost+" / "+Database.dangerInformationMinutes+"分钟"))BuyDangerInformation();break;
            }
            if(selectedEntrance.location!=CityLocation.Home&&GUILayout.Button("贿赂店员核对人物线索 $"+Database.bribeCost+" / "+Database.bribeMinutes+"分钟")){inquiryBoss=null;panel=Panel.Inquiry;}
        }

        void DrawWorkStatus(CityLocation location)
        {
            if(Player.job==DemoJob.Unemployed){GUILayout.Label("当前职业：无业者。本局无法执行本职工作；这是开局随机职业。",ui.muted);return;}
            if(Player.job==DemoJob.Courier){GUILayout.Label("当前职业："+JobName(Player.job)+"。除住宅外，任意营业地点都可以工作。",ui.muted);return;}
            CityLocation workplace=WorkLocation(Player.job);
            GUILayout.Label("当前职业："+JobName(Player.job)+"；工作地点："+LocationName(workplace)+(location==workplace?"（已到达）":"。"),ui.muted);
        }

        void BuyPublicRecord(int cost)
        {
            if(!Spend(Database.investigationMinutes,cost))return;var unknown=Bosses.FirstOrDefault(x=>!x.playerKnowsJob);if(unknown==null){Show("目前没有新的公开记录");return;}unknown.playerKnowsJob=true;unknown.playerKnowsArea=true;unknown.playerKnownArea=unknown.lastArea;Show("线索："+JobName(unknown.job)+"，常去"+unknown.lastArea);
        }
        void BuyDangerInformation()
        {
            if(!Spend(Database.dangerInformationMinutes,Database.dangerInformationCost))return;var unknown=Bosses.FirstOrDefault(x=>!x.playerKnowsName);if(unknown==null){Show("目前没有新的姓名线索");return;}var relation=GetRelationship(-1,unknown.id);if(relation!=null)relation.knowsName=true;SyncRelationshipFlags();Show("听说这里常出现："+unknown.displayName);
        }

        void DrawInquiry()
        {
            GUILayout.Label("店员线索核验：先选择日记中已经知道姓名的人，再提出一个是/否问题。");
            if(inquiryBoss==null)
            {
                var known=Bosses.Where(x=>x.playerKnowsName).ToArray();
                if(known.Length==0){GUILayout.Label("日记中还没有可询问的姓名。");return;}
                foreach(var boss in known)if(GUILayout.Button(boss.displayName))inquiryBoss=boss;
                return;
            }
            GUILayout.Label("询问对象："+inquiryBoss.displayName);
            foreach(var personality in Database.personalities)
                if(GUILayout.Button("这个人是否属于“"+personality.displayName+"”性格？"))BribeCheckPersonality(personality.personality);
            if(GUILayout.Button("这个人是否为女性外观？"))BribeCheckGender(true);
            if(GUILayout.Button("这个人是否为男性外观？"))BribeCheckGender(false);
            if(GUILayout.Button("改问其他人"))inquiryBoss=null;
        }

        void BribeCheckPersonality(DemoPersonality guess)
        {
            if(inquiryBoss==null||!Spend(Database.bribeMinutes,Database.bribeCost))return;
            bool yes=inquiryBoss.personality==guess;if(yes)inquiryBoss.playerKnowsPersonality=true;
            Show("店员回答："+(yes?"是":"不是"));
        }
        void BribeCheckGender(bool femaleGuess)
        {
            if(inquiryBoss==null||!Spend(Database.bribeMinutes,Database.bribeCost))return;
            bool female=inquiryBoss.characterIndex==2||inquiryBoss.characterIndex==6;
            Show("店员回答："+(female==femaleGuess?"是":"不是"));
        }
        void DrawConversation()
        {
            if(selectedBoss==null){GUILayout.Label("交谈对象已离开。");return;}
            GUILayout.Label("交谈对象："+(selectedBoss.playerKnowsName?selectedBoss.displayName:"陌生参与者")+"　观察性格："+PersonalityName(selectedBoss.personality));
            if(Player.trait==DemoTrait.Robber)GUILayout.Label("命运分级："+(selectedBoss.fate<=30?"低":selectedBoss.fate<=70?"中":"高"));
            if(Player.trait==DemoTrait.Informant)GUILayout.Label("特殊状态："+(selectedBoss.isZombie?"活尸":selectedBoss.isRevenant?"孽种":"正常"));
            GUILayout.BeginVertical(ui.speechBox,GUILayout.MinHeight(185));
            foreach(var line in dialogueHistory.Skip(Mathf.Max(0,dialogueHistory.Count-8)))GUILayout.Label(line,GUILayout.Width(720));
            GUILayout.Label(dialogueStatus);
            GUILayout.EndVertical();
            GUILayout.Label("可以直接询问姓名、透露自己的姓名、邀请合作、威胁、道谢或闲聊：");
            dialogueInput=GUILayout.TextField(dialogueInput,180,GUILayout.Height(34));
            GUI.enabled=!dialogueRequestPending&&!string.IsNullOrWhiteSpace(dialogueInput);
            if(GUILayout.Button(dialogueRequestPending?"对方正在思考……":"发送",GUILayout.Height(34)))SubmitBossDialogue();
            GUI.enabled=true;
            if(Player.trait==DemoTrait.Thief&&GUILayout.Button("趁交谈尝试偷钱（15分钟）"))Pickpocket();
            if(!Player.knowledge.Any(x=>x.eventType=="FOOTWEAR"&&x.subjectId==selectedBoss.id)&&GUILayout.Button("观察对方鞋底花纹",ui.compact))ObserveFootwear(selectedBoss);
        }
        void DrawJournal()
        {
            GUILayout.Label("日记：身份和证词均按玩家已掌握的信息显示");foreach(var b in Bosses){string knownArea=b.playerKnownArea=="未知"?b.lastArea:b.playerKnownArea;bool sensesState=Player.trait==DemoTrait.Informant&&CombatantById(b.id)&&CombatantById(b.id).gameObject.activeInHierarchy&&Vector2.Distance(PlayerCombatant.transform.position,CombatantById(b.id).transform.position)<6;string line=PlayerKnownEntityName(b.id)+" | "+(b.playerKnowsPersonality?PersonalityName(b.personality):"性格未知")+" | "+(b.playerKnowsJob?JobName(b.job):"职业未知")+" | "+(b.playerKnowsArea?knownArea:"地点未知")+(b.allied?" | 合作":"")+(b.isMayor&&b.playerKnowsJob?" | 市长":"")+(b.isZombie&&sensesState?" | 活尸":"")+(b.isRevenant&&sensesState?" | 孽种":"")+(Player.isRevenant&&Player.revengeTargetId==b.id?" | 复仇目标":"")+(!b.alive&&b.playerKnowsDead?" | 已死亡":"");GUILayout.BeginHorizontal(ui.itemRow);GUILayout.Label(line,GUILayout.Width(620));if(GUILayout.Button("情报",ui.compact,GUILayout.Width(110))){selectedJournalId=b.id;panel=Panel.Intelligence;}GUILayout.EndHorizontal();}
            if(GUILayout.Button("查看全部情报",ui.compact)){selectedJournalId=-99;panel=Panel.Intelligence;}
            if(GUILayout.Button("查看故事栏",ui.compact))panel=Panel.Story;
        }
        void DrawInventory()
        {
            DrawInventoryGrid();
        }
        void DrawMap()
        {
            GUILayout.Label("城市地图（不显示其他参与者的实时位置）");Rect mapRect=GUILayoutUtility.GetRect(740,400);if(mapCamera&&mapTexture){mapCamera.Render();GUI.DrawTexture(mapRect,mapTexture,ScaleMode.StretchToFill,false);}
            Color old=GUI.color;GUI.color=new Color(.2f,1,.45f);Vector2 playerPoint=MapPoint(PlayerCombatant.transform.position,mapRect);GUI.DrawTexture(new Rect(playerPoint.x-5,playerPoint.y-5,10,10),debugSprite.texture);GUI.color=old;
            EnsurePlayerInventoryModel();foreach(var key in Player.homeKeys.Where(x=>x.identified&&x.ownerId>=0&&x.ownerId<homes.Count)){Vector2 keyPoint=MapPoint(homes[key.ownerId],mapRect);GUI.color=new Color(1,.08f,.08f,.32f);GUI.DrawTexture(new Rect(keyPoint.x-14,keyPoint.y-14,28,28),debugSprite.texture);GUI.color=new Color(1,.25f,.25f);GUI.DrawTexture(new Rect(keyPoint.x-5,keyPoint.y-5,10,10),debugSprite.texture);GUI.Label(new Rect(keyPoint.x+7,keyPoint.y-13,90,24),"钥匙 H"+(key.ownerId+1));GUI.color=old;}
            if(mortuaryDoor){Vector2 morguePoint=MapPoint(mortuaryDoor.transform.position,mapRect);GUI.color=new Color(.3f,.9f,1f);GUI.DrawTexture(new Rect(morguePoint.x-6,morguePoint.y-6,12,12),debugSprite.texture);GUI.Label(new Rect(morguePoint.x+8,morguePoint.y-13,90,24),"停尸房");GUI.color=old;}
            foreach(var entrance in CityEntrances){Vector2 p=MapPoint(entrance.transform.position,mapRect);GUI.Label(new Rect(p.x-45,p.y-12,90,24),entrance.displayName);}
        }
        static Vector2 MapPoint(Vector2 world,Rect rect)=>new Vector2(rect.x+(world.x+56)/112*rect.width,rect.y+(1-(world.y+40)/80)*rect.height);
        void DrawCorpse()
        {
            GUILayout.BeginHorizontal();if(ui.corpseIcon)GUILayout.Label(ui.corpseIcon,GUILayout.Width(78),GUILayout.Height(78));GUILayout.Label("死者背包",ui.heading,GUILayout.Height(78));GUILayout.EndHorizontal();DrawCorpseBackpack();
        }
        void DrawHelp(){GUILayout.Label("白天：工作、购物、治疗、训练、交谈并收集姓名。所有操作都会消耗游戏时间。\n\n夜晚：方向键向独立方向攻击。玩家只能看见面前 120° 扇形；身后近距离角色只留下模糊听觉影子。敌人黄色预警出现后方向锁定，可以躲开。\n\nF 搜刮死者背包只能获得钱和钥匙。到背包物品页辨认钥匙后，对应住宅会在地图显示红光；白天进入住宅按 F 可找到房主姓名，再去停尸房确认已公报尸体并领取命运。停尸房行为可能被目击并成为投票证据。\n\n1–6 使用快捷栏；I 打开背包；B 查看状态；J 查看日记；K 公报尸体。匿名面具会完全隐藏身份；合作面具让同伙互相看清；隐身面具在首次攻击后失效。\n\n砍刀前方180°；霰弹枪5发、±22°，同目标最多命中3发；电棍为中远距离。",GUILayout.Width(740));}
        void DrawResult(){GUILayout.Label("七日结算",GUI.skin.box);GUILayout.Space(12);GUILayout.Label("最终命运："+Player.fate+"　生命："+Player.hp+"/"+Player.maxHp+"　金钱："+Player.money);GUILayout.Label("认识参与者："+Bosses.Count(x=>x.playerKnowsName)+"/"+Bosses.Length+"　仍存活："+LivingBossCount+"/"+Bosses.Length+"　死亡事件："+deathHistory.Count);GUILayout.Label("状态："+(Player.isZombie?"活尸":Player.isRevenant?"孽种":"正常")+"　完成昼夜："+DaysCompleted+"/"+Database.totalDays);GUILayout.Space(20);if(GUILayout.Button("重新开始七日",GUILayout.Height(40)))RestartToMainMenu();}
        void DrawDebug()
        {
            GUILayout.Label("Agent Debug Overlay",ui.heading);GUILayout.Label("LLM 成功 "+LlmSuccessfulRequests+"　失败 "+LlmFailedRequests+"　Token "+LlmTotalTokens+"　延迟 "+LlmLastLatencyMs.ToString("0")+"ms / 平均 "+LlmAverageLatencyMs.ToString("0")+"ms　参与者存活 "+LivingBossCount+"/"+Bosses.Length);
            GUILayout.Label("今日玩家加速时间 "+acceleratedMinutesToday+" 分钟　NPC 已完成行为 "+acceleratedNpcActionsToday,ui.muted);
            foreach(var ai in bossControllers.Where(x=>x&&x.state.alive))
            {
                var state=ai.state;GUILayout.BeginVertical(GUI.skin.box);GUILayout.Label(state.displayName+" | "+PersonalityName(state.personality)+" | "+TraitName(state.trait),ui.heading);GUILayout.Label("HP "+state.hp+"/"+state.maxHp+"　Fate "+state.fate+" → "+Signed(state.nextFateChange)+"　理智 "+state.sanity+"　金钱 "+state.money);GUILayout.Label("Goal: "+state.strategicGoal+"　Confidence: "+state.decisionConfidence.ToString("0.00")+"　Recheck: "+state.plannedRecheckSeconds.ToString("0.0")+"s");GUILayout.Label("Action: "+state.currentAction+"　Target: "+state.lastDecisionTarget+"　Repeat: "+state.repeatedActionCount+"　Failures: "+state.consecutivePlanFailures);GUILayout.Label("Parameters: "+state.lastDecisionParameters);GUILayout.Label("Reason: "+state.lastDecisionReason);GUILayout.Label("Source: "+state.lastDecisionSource+"　Status: "+state.lastProviderStatus);GUILayout.EndVertical();
            }
            if(GUILayout.Button("立即进入夜晚"))AdvanceDayTime(Database.dayEndHour*60-ClockMinutes,"调试：推进到夜晚");if(GUILayout.Button("立即结束夜晚"))NightRemaining=0;if(Phase==DemoPhase.Night&&Player.trait==DemoTrait.Gatekeeper&&GUILayout.Button("守门：在家跳过夜晚"))NightRemaining=0;if(GUILayout.Button("命运 +50"))Player.fate+=50;if(GUILayout.Button("金钱 +500"))Player.money+=500;if((Phase==DemoPhase.GameOver||Phase==DemoPhase.Complete)&&GUILayout.Button("重新开始"))RestartToMainMenu();
        }

        public bool AgentRequestsIdle=>!agentDecisionService||agentDecisionService.IsIdle;
        public void CancelAgentRequests(){dialogueRequestPending=false;shopRequestPending=false;if(agentDecisionService)agentDecisionService.CancelPendingRequests();}
    }
}
