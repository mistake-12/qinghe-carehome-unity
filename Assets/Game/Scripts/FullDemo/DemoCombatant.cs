using UnityEngine;

namespace BattleCity
{
    [RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D))]
    public sealed class DemoCombatant : MonoBehaviour
    {
        public int entityId;
        public bool isPlayer;
        public bool isLaw;
        public SpriteRenderer display;
        public CharacterLook look;
        public bool useUnknownLook;
        public Sprite unknownDown,unknownUp,unknownLeft,unknownRight,unknownReady1,unknownReady2,unknownReady3;
        public DemoWeapon weapon;
        public bool armed;
        public int hp = 100;
        public int maxHp = 100;
        public int armor;
        public float strength = 1;
        public float agility = 1;
        public Vector2 facing = Vector2.down;
        public bool Alive => hp > 0;
        public bool IsStunned => Time.time < stunnedUntil;
        public float LastAttackTime { get; set; } = -99;
        public string LastLethalWeapon { get; private set; }
        public FullDemoManager Manager { get; set; }
        Rigidbody2D body;
        Color originalColor = Color.white;
        float stunnedUntil;
        float lastDamagedAt = -99;
        int lastHitGroup = int.MinValue;
        Coroutine hitFlash;

        void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            if (display) originalColor = display.color;
        }

        public void SetLook(CharacterLook value)
        {
            look = value;if(display)originalColor=display.color;
            if (display && look != null) SetFacing(facing);
        }
        public void CaptureDisplayColor(){if(display)originalColor=display.color;}

        public void SetFacing(Vector2 direction)
        {
            if (direction.sqrMagnitude < .01f || !display) return;
            facing = Mathf.Abs(direction.x) > Mathf.Abs(direction.y) ? new Vector2(Mathf.Sign(direction.x),0) : new Vector2(0,Mathf.Sign(direction.y));
            display.flipX = false;
            if(useUnknownLook)display.sprite=facing.x<0?unknownLeft:facing.x>0?unknownRight:facing.y>0?unknownUp:unknownDown;
            else if (look != null) display.sprite = facing.x<0?look.left:facing.x>0?look.right:facing.y>0?look.up:look.down;
        }

        public void ShowPreparation(int frame, Vector2 direction)
        {
            if (!display || (look == null&&!useUnknownLook)) return;
            Sprite sprite = useUnknownLook?(frame==0?unknownReady1:frame==1?unknownReady2:unknownReady3):(frame == 0 ? look.ready1 : frame == 1 ? look.ready2 : look.ready3);
            display.sprite = sprite;
            display.flipX = direction.x < 0;
        }

        public void TakeDamage(int amount, DemoCombatant source, Vector2 hitDirection, int hitGroup = 0, DemoWeapon? weapon = null)
        {
            if (!Alive || amount <= 0) return;
            float invulnerability=Manager&&Manager.Database?Manager.Database.hitInvulnerabilitySeconds:.25f;if (Time.time-lastDamagedAt<invulnerability && hitGroup!=lastHitGroup) return;
            lastDamagedAt=Time.time;lastHitGroup=hitGroup;
            if (armor > 0) { int blocked=Mathf.Min(armor,amount); armor-=blocked; amount-=blocked;if(isPlayer&&Manager!=null)Manager.Player.armor=armor;else if(entityId>=0&&Manager!=null)Manager.SyncBossArmor(entityId,armor); }
            if (entityId >= 0 && Manager != null)
            {
                var state=Manager.BossState(entityId);
                if (state != null && state.trait == DemoTrait.Mimic) amount=Mathf.CeilToInt(amount*.75f);
            }
            else if(isPlayer&&Manager!=null&&Manager.Player.trait==DemoTrait.Mimic)amount=Mathf.CeilToInt(amount*.75f);
            hp=Mathf.Max(0,hp-amount);
            if(amount>0)LastLethalWeapon=weapon.HasValue?weapon.Value.ToString():source?(source.armed?source.weapon.ToString():"徒手"):"不明";
            if (isPlayer) Manager.Player.hp=hp; else if (entityId>=0) Manager.SyncBossHealth(entityId,hp);
            if (display && gameObject.activeInHierarchy) { if(hitFlash!=null)StopCoroutine(hitFlash); hitFlash=StartCoroutine(Flash()); }
            if (amount>0 && body && Alive) body.AddForce(hitDirection.normalized*Mathf.Min(2.5f,amount*.04f),ForceMode2D.Impulse);
            Manager?.SpawnDamageNumber(transform.position,amount);
            Manager?.OnDamageApplied(this,source,amount);
            if (!Alive) Manager?.OnCombatantDied(this,source);
        }
        public void Stun(float seconds){stunnedUntil=Mathf.Max(stunnedUntil,Time.time+seconds);if(body)body.velocity=Vector2.zero;}
        public void ResetTransientCombatState()
        {
            stunnedUntil=0;lastDamagedAt=-99;lastHitGroup=int.MinValue;LastAttackTime=-99;LastLethalWeapon=null;if(body)body.velocity=Vector2.zero;
        }

        System.Collections.IEnumerator Flash()
        {
            // Strong, short hit overlay. Restarting the coroutine on each hit keeps rapid attacks readable.
            display.color=new Color(1f,.08f,.08f,1f); yield return new WaitForSeconds(.06f);
            display.color=new Color(1f,.55f,.55f,1f); yield return new WaitForSeconds(.055f);
            display.color=Alive?originalColor:new Color(.45f,.45f,.48f,.85f);hitFlash=null;
        }
    }
}
