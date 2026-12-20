using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BattleCity
{
    public enum DemoPhase { Day, Night, GameOver, Complete }
    public enum DemoMayorMode { EasyMayor, NormalCitizen, MayorOnly, Random }
    public enum DemoPersonality { Kind, Brave, Violent, Cowardly, Evil, Mad, Survivalist, Selfless }
    public enum DemoTrait { Peeping, Laundering, Killer, Tracking, Violence, Fraud, Escape, Robber, Mimic, Thief, Informant, Gatekeeper }
    public enum DemoJob { Clerk, OfficeWorker, Waiter, Chef, ConstructionWorker, TeachingAssistant, InternetCafeManager, Courier, SecurityGuard, Cleaner, Nurse, Unemployed }
    public enum BossActionId
    {
        Wander, Work, Shop, Heal, Entertainment, Train, Investigate, Talk, FindKnownPerson, GoHome,
        Hunt, TrackKnownTarget, Ambush, Flee, HelpAlly, PlaceMine, WatchFight, HideAtHome,
        TrainStrength, TrainAgility, AskName, SeekCooperation, FollowKnownPerson,
        Hide, Patrol, FollowTarget, HealOrAvoidCombat, GoToKnownLocation, Observe, Revenge
    }

    [Serializable]
    public sealed class WeaponConfig
    {
        public DemoWeapon weapon;
        public string displayName;
        public int damage;
        public float cooldown;
        public float enemyPrepare;
        public float range;
        public float angle;
        public float projectileSpeed;
        public int projectileCount = 1;
        public float spread;
        public int price;
        public float lungeDistance;
        public float lungeDuration = .12f;
    }

    [Serializable] public sealed class JobConfig { public DemoJob job; public string displayName; public int wage; public string bonus; }
    [Serializable] public sealed class ItemConfig { public string id; public string displayName; public int price; public string effect; public int amount; public float durationSeconds; }
    [Serializable] public sealed class TraitConfig
    {
        public DemoTrait trait;
        public string displayName;
        public string description;
        [TextArea] public string decisionGuidance;
    }
    [Serializable] public sealed class PersonalityConfig
    {
        public DemoPersonality personality;
        public string displayName;
        public DemoWeapon preferredWeapon;
        [TextArea] public string decisionGuidance;
        [Range(0,1)] public float aggression;
        [Range(0,1)] public float caution;
        [Range(0,1)] public float sociability;
        [Range(0,1)] public float altruism;
        [Range(0,1)] public float opportunism;
        [Range(0,1)] public float unpredictability;
        [Range(0,1)] public float survivalPriority;
    }

    [Serializable]
    public sealed class AgentActionRule
    {
        public BossActionId action;
        public string actionId;
        public bool allowDay;
        public bool allowNight;
        public bool requiresTarget;
        public bool targetMustBeKnown;
        public bool targetMustBeAlly;
        public bool targetMustBeRevenge;
        public int minimumMoney;
        public float minHoldSeconds = 4;
        public float maxHoldSeconds = 12;
        [TextArea] public string description;
        public string[] allowedLocations;
        public string parameterHints;
    }

    [CreateAssetMenu(menuName = "Battle City/Full Demo Database")]
    public sealed class FullDemoDatabase : ScriptableObject
    {
        public int schemaVersion = 5;
        public float dayStartHour = 8;
        public float dayEndHour = 20;
        public float gameMinutesPerRealSecond = 2;
        public float nightSeconds = 180;
        public int totalDays = 7;
        public float playerMoveSpeed = 4.5f;
        public float enemyMoveSpeed = 4f;
        public int initialMoney = 120;
        public int initialFate = 60;
        public int initialHealth = 100;
        public int inventorySlots = 6;
        public float hitInvulnerabilitySeconds = .25f;
        public float civilianAlarmSeconds = 8;
        public float remoteCombatStepSeconds = 2;
        public float nameSpreadChance = .4f;
        public float askNameChance = .45f;
        public float askAreaChance = .55f;
        public float cooperationChance = .35f;
        public float pickpocketChance = .45f;
        [Header("Day action time and economy")]
        public int conversationMinutes = 15;
        public int askNameMinutes = 30;
        public int askAreaMinutes = 15;
        public int cooperationMinutes = 15;
        public int pickpocketMinutes = 15;
        public int workMinutes = 60;
        public int shoppingMinutes = 5;
        public int simpleMealCost = 20;
        public int simpleMealMinutes = 20;
        public int simpleMealHealing = 10;
        public int treatmentCost = 60;
        public int treatmentMinutes = 30;
        public int treatmentHealing = 50;
        public int entertainmentCost = 30;
        public int entertainmentMinutes = 30;
        public int entertainmentSanity = 30;
        public int trainingCost = 50;
        public int trainingMinutes = 60;
        public int investigationCost = 40;
        public int investigationMinutes = 30;
        public int dangerInformationCost = 50;
        public int dangerInformationMinutes = 20;
        public int bribeCost = 40;
        public int bribeMinutes = 20;
        [Header("Crime and world interaction")]
        public int dayMurderFatePenalty = 20;
        public int murderSanityPenalty = 20;
        public float civilianWitnessRadius = 8;
        public float cleanerWitnessRadius = 5;
        public float lawWitnessRadius = 9;
        public float corpseInteractionRadius = 1.8f;
        public float conversationRadius = 2;
        public float entranceInteractionRadius = 2.2f;
        public float visibleCombatRadius = 14;
        public float corpseAfterLootSeconds = 30;
        public WeaponConfig[] weapons;
        public JobConfig[] jobs;
        public ItemConfig[] items;
        public TraitConfig[] traits;
        public PersonalityConfig[] personalities;
        [Header("LLM behavior policy")]
        public AgentActionRule[] agentActionRules;

        public WeaponConfig Weapon(DemoWeapon value)
        {
            if (weapons != null)
                foreach (var entry in weapons) if (entry.weapon == value) return entry;
            return null;
        }

        public AgentActionRule AgentAction(BossActionId value)
        {
            if(agentActionRules!=null)
                foreach(var entry in agentActionRules)if(entry!=null&&entry.action==value)return entry;
            return null;
        }

        public static FullDemoDatabase CreateDefaults()
        {
            var data = CreateInstance<FullDemoDatabase>();
            data.name = "FullDemoDatabase Runtime Fallback";
            data.weapons = new[]
            {
                W(DemoWeapon.Dagger,"匕首",18,.65f,.24f,1.15f,180,0,1,0,80,1.5f,.12f),
                W(DemoWeapon.Machete,"砍刀",26,.9f,.4f,1.45f,180,0,1,0,130),
                W(DemoWeapon.Baton,"电棍",20,.8f,.36f,4.8f,24,0,1,0,150),
                W(DemoWeapon.Hammer,"大锤",42,1.35f,.7f,1.35f,90,0,1,0,180),
                W(DemoWeapon.Pistol,"手枪",24,.85f,.35f,8,6,10,1,0,170),
                W(DemoWeapon.Blowdart,"吹箭",12,.45f,.22f,7,5,13,1,0,110),
                W(DemoWeapon.Shotgun,"霰弹枪",10,1.3f,.55f,5.5f,44,10,5,44,220),
                W(DemoWeapon.Mine,"地雷",55,1.8f,.8f,1.1f,360,0,1,0,60),
            };
            data.jobs=new[]
            {
                J(DemoJob.Clerk,"便利店店员",22,"魅力+0.05"),J(DemoJob.OfficeWorker,"办公室职员",28,"无"),J(DemoJob.Waiter,"餐厅服务员",24,"魅力+0.10"),J(DemoJob.Chef,"厨师",30,"治疗消费-10%"),
                J(DemoJob.ConstructionWorker,"工地工人",34,"力量+0.10"),J(DemoJob.TeachingAssistant,"校园助教",26,"训练消费-10%"),J(DemoJob.InternetCafeManager,"网吧管理员",23,"打听费用-10%"),J(DemoJob.Courier,"快递员",27,"敏捷+0.10"),
                J(DemoJob.SecurityGuard,"保安",32,"体质+1颗心"),J(DemoJob.Cleaner,"清洁工",20,"不易引起市民注意"),J(DemoJob.Nurse,"护士",29,"治疗量+20%"),J(DemoJob.Unemployed,"无业者",0,"开局金钱+100")
            };
            data.items=new[]
            {
                I("bandage","绷带",35,"恢复20 HP",20),I("first_aid","急救包",80,"恢复50 HP",50),I("painkiller","止痛剂",45,"30秒移动速度+10%",10,30),
                I("armor_basic","普通防具",120,"20护甲",20),I("armor_advanced","高级防具",240,"40护甲",40),I("mask_invisible","隐身面具",180,"夜晚隐身至首次攻击"),I("mask_anonymous","匿名面具",140,"阻止陌生目击新增姓名"),I("mask_coop","合作面具",100,"合作双方免伤")
            };
            data.traits=new[]
            {
                T(DemoTrait.Peeping,"偷窥","目睹有效夜间击杀获得10%收益"),T(DemoTrait.Laundering,"洗钱","工资×2"),T(DemoTrait.Killer,"杀手","杀人不降低理智"),T(DemoTrait.Tracking,"跟踪","交谈后记录最后区域"),
                T(DemoTrait.Violence,"暴力","治安目击不阻止夜间收益"),T(DemoTrait.Fraud,"诈骗","夜晚随机使用另一肤色外观"),T(DemoTrait.Escape,"潜逃","夜幕降临时不强制回家"),T(DemoTrait.Robber,"劫匪","看到命运分级"),
                T(DemoTrait.Mimic,"模仿","受到伤害×0.75"),T(DemoTrait.Thief,"窃贼","白天可偷钱"),T(DemoTrait.Informant,"线人","辨认活尸和孽种"),T(DemoTrait.Gatekeeper,"守门","可在家跳过夜晚")
            };
            data.personalities=new[]
            {
                P(DemoPersonality.Kind,"善良",DemoWeapon.Baton,"重视互惠、沟通和避免无谓伤害；会帮助可信的人，但遭到背叛或命运濒危时也会自保，不会无条件信任。",.22f,.58f,.78f,.72f,.22f,.12f,.62f),
                P(DemoPersonality.Brave,"勇敢",DemoWeapon.Machete,"愿意承担经过判断的风险、保护盟友并正面解决威胁；勇敢不等于鲁莽，重伤或情报不足时会准备或撤离。",.62f,.36f,.55f,.58f,.32f,.18f,.56f),
                P(DemoPersonality.Violent,"暴力",DemoWeapon.Hammer,"更容易用威胁和战斗解决冲突，偏爱高收益目标；仍会考虑伤势、装备、人数差和命运压力，不应永远选择猎杀。",.86f,.22f,.28f,.12f,.66f,.26f,.48f),
                P(DemoPersonality.Cowardly,"懦弱",DemoWeapon.Blowdart,"优先降低暴露和受伤风险，偏爱远程武器、隐藏、观察与有退路的合作；命运危急时可能伏击弱者而非正面对抗。",.24f,.9f,.42f,.28f,.58f,.16f,.92f),
                P(DemoPersonality.Evil,"邪恶",DemoWeapon.Dagger,"重视个人利益和可否认性，善用虚假合作、尾随、伏击与背叛；在公开风险高或收益不足时会克制。",.68f,.48f,.5f,.08f,.92f,.3f,.66f),
                P(DemoPersonality.Mad,"疯狂",DemoWeapon.Shotgun,"情绪和低理智会放大冒险与突然改变计划，但仍受真实知识和生存条件约束；理智较高时也能短暂理性准备。",.72f,.22f,.44f,.24f,.54f,.94f,.38f),
                P(DemoPersonality.Survivalist,"求生",DemoWeapon.Pistol,"持续比较资源、伤势、命运和撤退路线，偏爱准备充分后行动；危机越高越务实，可能合作也可能及时止损。",.42f,.78f,.4f,.26f,.7f,.12f,.96f),
                P(DemoPersonality.Selfless,"无私",DemoWeapon.Baton,"把盟友和弱者的安全置于个人收益之前，倾向帮助、警告和承担风险；若牺牲毫无作用也会先恢复或寻找援助。",.4f,.46f,.7f,.96f,.08f,.1f,.48f)
            };
            data.agentActionRules=CreateAgentActionRules(data);
            return data;
        }

        static WeaponConfig W(DemoWeapon weapon,string name,int damage,float cooldown,float prepare,float range,float angle,float speed,int count,float spread,int price,float lungeDistance=0,float lungeDuration=.12f)
        {
            return new WeaponConfig { weapon=weapon,displayName=name,damage=damage,cooldown=cooldown,enemyPrepare=prepare,range=range,angle=angle,projectileSpeed=speed,projectileCount=count,spread=spread,price=price,lungeDistance=lungeDistance,lungeDuration=lungeDuration };
        }
        static JobConfig J(DemoJob job,string name,int wage,string bonus)=>new JobConfig{job=job,displayName=name,wage=wage,bonus=bonus};
        static ItemConfig I(string id,string name,int price,string effect,int amount=0,float duration=0)=>new ItemConfig{id=id,displayName=name,price=price,effect=effect,amount=amount,durationSeconds=duration};
        static TraitConfig T(DemoTrait trait,string name,string description)=>new TraitConfig{trait=trait,displayName=name,description=description,decisionGuidance=TraitGuidance(trait)};
        static PersonalityConfig P(DemoPersonality personality,string name,DemoWeapon weapon,string guidance,float aggression,float caution,float sociability,float altruism,float opportunism,float unpredictability,float survivalPriority)=>new PersonalityConfig{personality=personality,displayName=name,preferredWeapon=weapon,decisionGuidance=guidance,aggression=aggression,caution=caution,sociability=sociability,altruism=altruism,opportunism=opportunism,unpredictability=unpredictability,survivalPriority=survivalPriority};

        static string TraitGuidance(DemoTrait trait)
        {
            switch(trait)
            {
                case DemoTrait.Peeping:return "亲眼观察战斗能获得收益，倾向 OBSERVE、FOLLOW_TARGET 或安全距离旁观，但被发现或受伤后应撤离。";
                case DemoTrait.Laundering:return "工作收入更高，因此资源不足时 WORK 价值明显上升；有钱后更适合 SHOP、HEAL 或训练，不能凭空增加金钱。";
                case DemoTrait.Killer:return "杀人不会降低理智，更能承受 HUNT 的心理代价；仍需衡量生命、装备、目击和复仇风险。";
                case DemoTrait.Tracking:return "交谈后更容易掌握对方去向，TALK、INVESTIGATE、FOLLOW_KNOWN_PERSON 和 FOLLOW_TARGET 的情报价值更高。";
                case DemoTrait.Violence:return "治安目击不会阻止夜间收益，更敢在有目击风险时战斗；这不免除伤害和死亡风险。";
                case DemoTrait.Fraud:return "擅长隐藏身份和制造误判，偏好 TALK、SEEK_COOPERATION、FOLLOW_TARGET 与 AMBUSH，也可能为了长期利益暂时友善。";
                case DemoTrait.Escape:return "夜幕开始不会被强制送回家，擅长选择 FLEE、HIDE、PATROL 或远离危险的地点。";
                case DemoTrait.Robber:return "能粗略判断他人命运压力，倾向挑选收益高且风险可控的目标，不代表必须主动攻击。";
                case DemoTrait.Mimic:return "承受的伤害较低，可以比同等生命的人略多承担风险，也适合保护盟友或拖延敌人。";
                case DemoTrait.Thief:return "白天社交接触可能带来偷窃机会，TALK、FOLLOW_KNOWN_PERSON 和 ASK_NAME 的资源价值更高，但关系与报复风险仍存在。";
                case DemoTrait.Informant:return "能辨认特殊身份，INVESTIGATE、OBSERVE、WARN 和基于可靠情报的目标选择更有价值。";
                case DemoTrait.Gatekeeper:return "在家能安全跳过夜晚，低生命、命运压力不高或缺乏目标时 HIDE/GO_HOME 的价值很高。";
                default:return "根据当前实际状态谨慎使用命格优势。";
            }
        }

        static AgentActionRule[] CreateAgentActionRules(FullDemoDatabase data)
        {
            string[] all={"Home","Work","Shop","Restaurant","Entertainment","Danger","Campus","InternetCafe"};
            return new[]
            {
                R(BossActionId.Work,"WORK",true,false,false,false,false,false,0,7,14,"前往自己的工作地点换取稳定收入；适合资金不足、风险准备或洗钱命格。",null,"commitment 决定停留投入，urgency 决定赶路速度"),
                R(BossActionId.Shop,"SHOP",true,false,false,false,false,false,Mathf.Min(data.weapons.Min(x=>x.price),data.items.Min(x=>x.price)),5,11,"购买真实目录中的可负担装备；resourceBudget 限制愿意动用的现金比例。",new[]{"Shop"},"resourceBudget 必须与购买必要性一致"),
                R(BossActionId.Heal,"HEAL",true,false,false,false,false,false,data.treatmentCost,6,13,"去餐厅治疗已有伤势；满生命时无效，重伤或准备夜战时优先级上升。",new[]{"Restaurant"},"受伤越重通常 commitment 越高"),
                R(BossActionId.Entertainment,"ENTERTAIN",true,false,false,false,false,false,data.entertainmentCost,6,12,"付费恢复理智；低理智、疯狂冲动或连续创伤后更有价值。",new[]{"Entertainment"},"低理智可提高 commitment，但不能忽略命运危机"),
                R(BossActionId.TrainStrength,"TRAIN_STRENGTH",true,false,false,false,false,false,data.trainingCost,8,15,"花钱训练力量，改善近战与伤害能力；适合有余钱且短期威胁较低时。",new[]{"Campus"},"近战武器和勇敢/暴力倾向可提高价值"),
                R(BossActionId.TrainAgility,"TRAIN_AGILITY",true,false,false,false,false,false,data.trainingCost,8,15,"花钱训练敏捷，改善移动和脱离能力；适合谨慎、远程或求生计划。",new[]{"Campus"},"谨慎、逃跑或追踪计划可提高价值"),
                R(BossActionId.Investigate,"INVESTIGATE",true,false,false,false,false,false,data.investigationCost,6,13,"购买或搜索姓名与公开情报；只有情报不足且资金允许时才值得。",new[]{"InternetCafe"},"Tracking/Informant 或缺少目标时提高 commitment"),
                R(BossActionId.Talk,"TALK",true,false,true,true,false,false,0,5,12,"与已实际接触或认识的人交流，以改善关系、试探意图或交换信息。",all,"approach 表达谨慎、均衡或大胆的社交姿态"),
                R(BossActionId.AskName,"ASK_NAME",true,false,true,true,false,false,0,5,11,"向已接触但姓名未知的人询问姓名；对方可以拒绝，不能把未知姓名当成已知。",all,"低关系时宜谨慎，高魅力可更直接"),
                R(BossActionId.SeekCooperation,"SEEK_COOPERATION",true,false,true,true,false,false,0,6,13,"向已知对象提出临时合作；对方会独立判断接受、拒绝或日后背叛。",all,"commitment 表达合作投入，riskTolerance 体现对背叛风险的接受度"),
                R(BossActionId.FollowKnownPerson,"FOLLOW_KNOWN_PERSON",true,false,true,true,false,false,0,6,15,"寻找或尾随已知人物以交谈、观察或维持接触；白天不会自动攻击。",all,"谨慎 approach 保持更远距离"),
                R(BossActionId.GoHome,"GO_HOME",true,false,false,false,false,false,0,8,18,"返回自己的住宅，适合结束白天、降低暴露或为夜晚做准备。",new[]{"Home"},"commitment 决定在家停留时间"),
                R(BossActionId.Wander,"WANDER",true,false,false,false,false,false,0,4,11,"在城市中探索并寻找新的接触机会；缺乏明确目标时使用。",all,"targetLocation 可指定合法区域，urgency 通常较低"),

                R(BossActionId.Hunt,"HUNT",false,true,true,true,false,false,0,4,13,"主动追击已知且存活的目标并进入战斗；应权衡生命、武器、关系、目击和命运压力。",all,"riskTolerance、commitment 和 approach 控制追击投入与交战距离"),
                R(BossActionId.Hide,"HIDE",false,true,false,false,false,false,0,8,20,"前往住宅或所选地点隐藏，降低主动接触；适合重伤、缺乏装备或等待局势变化。",all,"低 riskTolerance 和高 commitment 表示更彻底躲避"),
                R(BossActionId.Patrol,"PATROL",false,true,false,false,false,false,0,7,17,"在选定区域巡查，寻找遭遇与情报，但不预先指定攻击对象。",all,"urgency 控制巡逻速度，riskTolerance 影响区域选择"),
                R(BossActionId.Ambush,"AMBUSH",false,true,false,false,false,false,0,7,18,"在已知地点等待机会，适合近战、诈骗或缺乏可靠实时目标时。",all,"commitment 决定等待多久，approach 决定伏击大胆程度"),
                R(BossActionId.FollowTarget,"FOLLOW_TARGET",false,true,true,true,false,false,0,5,16,"跟踪已知目标并保持距离以获取机会；不会自动攻击，后续需重新决策为 HUNT。",all,"approach 和 riskTolerance 决定跟踪距离"),
                R(BossActionId.HelpAlly,"HELP_ALLY",false,true,true,true,true,false,0,5,14,"靠近真实盟友并在盟友受威胁时介入；没有威胁时保护性跟随。",all,"altruism、关系和自身伤势决定 commitment"),
                R(BossActionId.Flee,"FLEE",false,true,true,true,false,false,0,4,11,"远离一个已知的现实威胁；目标表示从谁身边撤离，而非攻击目标。",all,"urgency 越高移动越快，riskTolerance 越低撤离距离越远"),
                R(BossActionId.HealOrAvoidCombat,"HEAL_OR_AVOID_COMBAT",false,true,false,false,false,false,0,8,19,"避免战斗并去安全地点等待；夜间不凭空治疗，只保存生命等待白天恢复。",new[]{"Home","Restaurant"},"重伤时使用高 commitment 和高 urgency"),
                R(BossActionId.GoToKnownLocation,"GO_TO_KNOWN_LOCATION",false,true,false,false,false,false,0,6,16,"前往一个真实地点寻找线索、会合或改变路线，不自动攻击。",all,"必须给出 availableLocations 中的 targetLocation"),
                R(BossActionId.Observe,"OBSERVE",false,true,false,false,false,false,0,6,16,"在选定地点观察局势，收集亲眼可见的信息，不自动介入。",all,"谨慎角色应降低 riskTolerance 并保持距离"),
                R(BossActionId.PlaceMine,"PLACE_MINE",false,true,false,false,false,false,0,5,12,"携带地雷时前往地点布置一枚地雷；受同时布置数量限制，布雷本身不会追击目标。",all,"谨慎时优先在住宅附近设防，资源紧张时控制布置频率"),
                R(BossActionId.Revenge,"REVENGE",false,true,true,true,false,true,0,5,15,"只追击系统记录的真实复仇目标；仍可因重伤暂缓，但不能更换复仇对象。",all,"commitment 可很高，但伤势和装备仍决定 riskTolerance")
            };
        }

        static AgentActionRule R(BossActionId action,string id,bool day,bool night,bool target,bool known,bool ally,bool revenge,int money,float minHold,float maxHold,string description,string[] locations,string hints)
        {
            return new AgentActionRule{action=action,actionId=id,allowDay=day,allowNight=night,requiresTarget=target,targetMustBeKnown=known,targetMustBeAlly=ally,targetMustBeRevenge=revenge,minimumMoney=money,minHoldSeconds=minHold,maxHoldSeconds=maxHold,description=description,allowedLocations=locations,parameterHints=hints};
        }
    }

    [Serializable]
    public sealed class AgentMemoryEvent
    {
        public int day;
        public int minute;
        public string eventType;
        public int subjectId = -99;
        public string location;
        public string text;
        [Range(0,1)] public float importance;
        [Range(0,1)] public float reliability = 1;
        public int occurrences = 1;

        public AgentMemoryEvent() { }
        public AgentMemoryEvent(int day,int minute,string eventType,int subjectId,string location,string text,float importance=.5f,float reliability=1)
        {this.day=day;this.minute=minute;this.eventType=eventType;this.subjectId=subjectId;this.location=location;this.text=text;this.importance=Mathf.Clamp01(importance);this.reliability=Mathf.Clamp01(reliability);occurrences=1;}
    }

    [Serializable]
    public sealed class BossRuntimeState
    {
        public int id;
        public string identityCode;
        public string displayName;
        public int characterIndex;
        public int skinIndex;
        public DemoPersonality personality;
        public DemoTrait trait;
        public DemoJob job;
        public DemoWeapon weapon;
        public bool hasWeapon;
        public int hp;
        public int maxHp;
        public int baseMaxHp;
        public float strength;
        public float agility;
        public float charm;
        public int sanity;
        public int fate;
        public int nextFateChange;
        public int money;
        public int armor;
        public int mines;
        public string mask = "无";
        public List<string> inventory = new List<string>();
        public bool alive = true;
        public bool isZombie;
        public bool isRevenant;
        public bool playerKnowsName;
        public bool playerKnowsPersonality;
        public bool playerKnowsJob;
        public bool playerKnowsArea;
        public bool playerKnowsDead;
        public bool knowsPlayerName;
        public bool allied;
        public bool isMayor;
        public int homeIndex = -1;
        public int homeLayout;
        public bool homeSearchedByPlayer;
        public bool staysHomeTonight;
        public int mayorSurveillanceUses = 3;
        public bool mayorKillerDebt;
        public int mayorKilledDay;
        public int lastSnapshotDay;
        public string publicStatement = "";
        public List<int> groupMembers = new List<int>();
        public List<AgentKnowledgeRecord> knowledge = new List<AgentKnowledgeRecord>();
        public List<AgentKnowledgeRecord> sightings = new List<AgentKnowledgeRecord>();
        public int revengeTargetId = -99;
        public int revenantUntilDay;
        public int deathDay;
        public bool diedAtNight;
        public BossActionId currentAction;
        public int currentTargetId = -99;
        public float positionX;
        public float positionY;
        public string lastArea = "未知";
        public string playerKnownArea = "未知";
        public string pendingTrackedArea = "";
        public float trackedAreaRevealAt;
        public float busyUntilGameMinute;
        public List<AgentMemoryEvent> recentEvents = new List<AgentMemoryEvent>();
        public string lastDecisionReason = "尚未规划";
        public string lastDecisionSource = "Local";
        public string lastDecisionTarget = "无";
        public string lastDecisionParameters = "默认参数";
        public string lastProviderStatus = "等待首次决策";
        public float lastDecisionRealtime = -999;
        public int decisionRevision;
        public bool plansBetrayalAgainstPlayer;
        public string strategicGoal = "SURVIVE";
        [Range(0,1)] public float decisionConfidence = .5f;
        public float plannedRecheckSeconds = 10;
        public BossActionId lastChosenAction;
        public int repeatedActionCount;
        public int consecutivePlanFailures;
    }

    [Serializable]
    public sealed class RelationshipState
    {
        public int observerId;
        public int subjectId;
        public bool knowsName;
        public int affinity;
        public int trust;
        public int suspicion;
        public bool allied;
        public bool revengeTarget;
    }

    [Serializable]
    public sealed class DeathRecordState
    {
        public int victimId;
        public int killerId = -99;
        public int peeperId = -99;
        public int day;
        public bool atNight;
        public bool witnessedByLaw;
        public bool victimWasLaw;
        public bool playerKnewName;
        public bool victimKnewPlayer;
        public bool looted;
        public bool cashTaken;
        public bool keyTaken;
        public int lootMoney;
        public bool appearanceInspected;
        public bool fateClaimed;
        public bool mortuaryIdentified;
        public float positionX;
        public float positionY;
    }

    [Serializable]
    public sealed class PlayerRuntimeState
    {
        public string displayName = "玩家";
        public string identityCode = "A-2";
        public int hp = 100;
        public int maxHp = 100;
        public float strength = 1;
        public float agility = 1;
        public float charm = 1;
        public float dailyStrengthBonus;
        public float dailyAgilityBonus;
        public int sanity = 100;
        public int fate = 60;
        public int nextFateChange;
        public int money = 120;
        public DemoJob job;
        public DemoTrait trait;
        public DemoWeapon weapon = DemoWeapon.Dagger;
        public bool hasWeapon;
        public int armor;
        public int mines;
        public DemoMayorMode mayorMode = DemoMayorMode.NormalCitizen;
        public bool isMayor;
        public int mayorSurveillanceUses = 3;
        public bool mayorKillerDebt;
        public int mayorKilledDay;
        public string[] quickSlots = new string[6];
        public List<InventoryStack> ownedItems = new List<InventoryStack>();
        public List<HomeKeyState> homeKeys = new List<HomeKeyState>();
        public List<AgentKnowledgeRecord> knowledge = new List<AgentKnowledgeRecord>();
        public List<AgentKnowledgeRecord> sightings = new List<AgentKnowledgeRecord>();
        public string mask = "无";
        public bool invisibilitySpentTonight;
        public bool isZombie;
        public bool isRevenant;
        public bool pendingRevenant;
        public bool awaitingMurderVerdict;
        public bool skipNextNight;
        public string lastWords;
        public int revengeTargetId = -99;
        public int revenantUntilDay;
        public int deathDay;
        public int identitySkinIndex = 1;
        public float painkillerUntil;
        public float positionX;
        public float positionY;
        public List<string> inventory = new List<string>();
    }

    [Serializable]
    public sealed class WorldActorSaveState
    {
        public int entityId;
        public int hp;
        public float positionX;
        public float positionY;
        public int routeTarget;
        public float alarmRemaining;
        public int reportedKillerId=-99;
    }

    [Serializable]
    public sealed class MineSaveState
    {
        public int ownerId;
        public float positionX;
        public float positionY;
        public int damage;
        public float armDelay;
        public float radius;
        public int attackGroup;
    }

    [Serializable]
    public sealed class DemoSaveData
    {
        public int day = 1;
        public float clockMinutes = 480;
        public DemoPhase phase;
        public float nightRemaining;
        public PlayerRuntimeState player;
        public BossRuntimeState[] bosses;
        public RelationshipState[] relationships;
        public DeathRecordState[] deaths;
        public bool salaryBlockedNextDay;
        public bool salaryBlockedToday;
        public int daysCompleted;
        public int seed;
        public bool hasRandomState;
        public UnityEngine.Random.State randomState;
        public bool playerInHomeInterior;
        public MurderCaseState[] cases;
        public WorldEventRecord[] worldEvents;
        public MineSaveState[] mines;
        public WorldActorSaveState[] worldActors;
        public int activeHomeOwnerId = -1;
    }

    [Serializable] public sealed class InventoryStack { public string itemId; public int count; public InventoryStack(){} public InventoryStack(string id,int amount=1){itemId=id;count=amount;} }
    [Serializable] public sealed class HomeKeyState
    {
        public int ownerId=-99;
        public bool identified;
        public bool homeSearched;
        public HomeKeyState(){}
        public HomeKeyState(int owner){ownerId=owner;}
    }
    [Serializable] public sealed class AgentKnowledgeRecord
    {
        public int day; public int minute; public DemoPhase phase; public int caseId=-1; public int subjectId=-99; public int otherId=-99; public string eventType; public string location; public string detail; public string itemId; public float positionX; public float positionY; public bool hasPosition; public float reliability=1; public bool publicKnowledge; public bool isLie;
    }
    [Serializable] public sealed class WorldEventRecord
    {
        public int id; public int day; public DemoPhase phase; public int minute; public int caseId=-1; public string eventType; public int actorId=-99; public int targetId=-99; public string location; public string detail; public string itemId; public float positionX; public float positionY; public bool hasPosition; public bool secret;
    }
    [Serializable] public sealed class VoteRecord { public int voterId=-99; public int suspectId=-99; public string reason; }
    [Serializable] public sealed class WitnessStatement
    {
        public int speakerId=-99; public string text; public bool isLie; public bool directWitness; public bool exculpatory; public float reliability=.5f; public int accusedId=-99; public int observedSubjectId=-99; public string sourceType="AUTO"; public string appearanceGroup;
    }
    [Serializable] public sealed class CaseLedgerEntry
    {
        public int day; public int minute; public string weapon; public string buyerAppearance;
    }
    [Serializable] public sealed class MurderCaseState
    {
        public int id; public int victimId=-99; public int killerId=-99; public int day; public DemoPhase deathPhase; public int deathMinute; public string lethalWeapon; public bool forensicIdentified; public float positionX; public float positionY; public string sceneArea; public bool discovered; public int discoveredById=-99; public bool reported; public bool resolved; public int convictedId=-99; public int playerVoteId=-99; public bool correctVerdict; public string visibleKillerGroup; public bool killerAnonymous; public bool victimIdentityPublic; public string publicVictimName; public string publicVictimRole; public string publicVictimSkin; public bool mortuaryIdentified; public bool mortuaryTamperingObserved; public int mortuaryWitnessId=-99; public string attackDirection; public string primaryFootprint; public string incidentalFootprint; public bool sceneInspected; public bool ledgerChecked; public List<CaseLedgerEntry> purchaseLedger=new List<CaseLedgerEntry>(); public List<WitnessStatement> statements=new List<WitnessStatement>(); public List<VoteRecord> votes=new List<VoteRecord>(); public List<string> appliedStatementKeys=new List<string>();
    }
}
