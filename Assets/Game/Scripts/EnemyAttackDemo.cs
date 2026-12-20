using UnityEngine;

namespace BattleCity
{
    public enum DemoWeapon { Dagger, Machete, Baton, Hammer, Pistol, Blowdart, Shotgun, Mine }
    [RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D))]
    public sealed class EnemyAttackDemo : MonoBehaviour
    {
        public enum Phase { Approach, Prepare1, Prepare2, Prepare3, Attack, Recover }
        [Header("Target / original cropped character")]
        public Transform player;
        public SpriteRenderer character;
        public Sprite down, up, left, right;
        public Sprite[] preparations = new Sprite[3];
        [Header("Appearance: one role, three skin variants")]
        public CharacterCatalog appearanceCatalog;
        [Range(0, 10)] public int characterIndex;
        [Range(0, 2)] public int skinIndex = 1;
        int appliedCharacter = -1, appliedSkin = -1;
        [Header("Shared effects (no damage)")]
        public Sprite bullet, dart, slash, hammer, electric, mine, explosion;
        public DemoWeapon weapon = DemoWeapon.Dagger;
        public bool cycleWeapons = true;
        [Header("Timing / movement")]
        [Min(0)] public float moveSpeed = 1.35f;
        [Min(.1f)] public float preparationFrameTime = .35f;
        [Min(.1f)] public float recoveryTime = 1.25f;
        [Min(0)] public float daggerDashSpeed = 5;
        public float projectileSpeed = 6;
        public Phase CurrentPhase { get; private set; }
        public Vector2 LockedDirection { get; private set; } = Vector2.left;
        public int AttacksPerformed { get; private set; }
        public int PreparationSequence { get; private set; }
        public DemoWeapon LastAttackWeapon { get; private set; }
        public Vector2 Facing { get; private set; } = Vector2.left;
        Rigidbody2D body;
        float timer;
        Mesh telegraphMesh;
        Material telegraphMaterial;
        MeshRenderer telegraphRenderer;
        DemoWeapon activeWeapon;
        static readonly string[] WeaponNames = { "匕首突进", "砍刀180°挥砍", "电棍", "大锤", "手枪", "吹箭", "霰弹枪±22°五弹", "地雷" };
        public float AttackRange => RangeFor(weapon);
        public static float RangeFor(DemoWeapon value) => value == DemoWeapon.Dagger ? 1.15f : value == DemoWeapon.Machete ? 1.45f : value == DemoWeapon.Hammer ? 1.35f : value == DemoWeapon.Pistol ? 8f : value == DemoWeapon.Blowdart ? 7f : value == DemoWeapon.Shotgun ? 5.5f : value == DemoWeapon.Mine ? 1.1f : 4.8f;
        public static float AngleFor(DemoWeapon value) => value == DemoWeapon.Dagger || value == DemoWeapon.Machete ? 180 : value == DemoWeapon.Shotgun ? 44 : value == DemoWeapon.Hammer ? 90 : value == DemoWeapon.Mine ? 360 : 24;
        void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            if (!appearanceCatalog) appearanceCatalog = Resources.Load<CharacterCatalog>("CharacterCatalog");
            ApplyAppearance();
            // Keep the warning OUTSIDE the actor's SortingGroup so it stays on the ground.
            var go = new GameObject("Locked attack warning"); go.transform.SetParent(transform.parent, false);
            go.transform.position = transform.position;
            var filter = go.AddComponent<MeshFilter>(); telegraphMesh = new Mesh(); filter.sharedMesh = telegraphMesh;
            telegraphRenderer = go.AddComponent<MeshRenderer>();
            telegraphMaterial = new Material(Shader.Find("Sprites/Default")); telegraphRenderer.sharedMaterial = telegraphMaterial;
            telegraphRenderer.sortingLayerName = "Road"; telegraphRenderer.sortingOrder = 30;
            telegraphRenderer.enabled = false;
            ShowFacing(Vector2.left);
        }
        void Update()
        {
            if (!player) { body.velocity = Vector2.zero; return; }
            if (Input.GetKeyDown(KeyCode.RightBracket)) characterIndex = (characterIndex + 1) % 11;
            if (Input.GetKeyDown(KeyCode.LeftBracket)) characterIndex = (characterIndex + 10) % 11;
            if (Input.GetKeyDown(KeyCode.V)) skinIndex = (skinIndex + 1) % 3;
            if (appliedCharacter != characterIndex || appliedSkin != skinIndex) ApplyAppearance();
            for (int i = 0; i < 8; i++) if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) SelectWeapon((DemoWeapon)i);
            if (Input.GetKeyDown(KeyCode.T)) cycleWeapons = !cycleWeapons;
            timer += Time.deltaTime;
            Vector2 offset = player.position - transform.position;
            switch (CurrentPhase)
            {
                case Phase.Approach:
                    ShowFacing(offset);
                    if (offset.magnitude <= AttackRange && !Physics2D.Linecast(body.position, player.position, 1 << 8).collider) BeginAttack(offset);
                    break;
                case Phase.Prepare1:
                case Phase.Prepare2:
                case Phase.Prepare3:
                    int frame = Mathf.Min(2, Mathf.FloorToInt(timer / preparationFrameTime));
                    CurrentPhase = (Phase)((int)Phase.Prepare1 + frame);
                    PreparationSequence |= 1 << frame;
                    character.sprite = preparations[frame]; character.flipX = LockedDirection.x < -.1f;
                    if (timer >= preparationFrameTime * 3) Release();
                    break;
                case Phase.Attack:
                    if (timer >= (activeWeapon == DemoWeapon.Dagger ? .24f : .4f))
                    { CurrentPhase = Phase.Recover; timer = 0; ShowFacing(LockedDirection); }
                    break;
                case Phase.Recover:
                    if (timer >= recoveryTime)
                    {
                        if (cycleWeapons) weapon = (DemoWeapon)(((int)weapon + 1) % 8);
                        CurrentPhase = Phase.Approach; timer = 0;
                    }
                    break;
            }
        }
        void FixedUpdate()
        {
            body.velocity = Vector2.zero;
            if (!player) return;
            if (CurrentPhase == Phase.Approach)
            {
                Vector2 direction = ((Vector2)player.position - body.position).normalized;
                // Local obstacle avoidance only, sufficient for this single nearby test enemy.
                if (Physics2D.CircleCast(body.position, .32f, direction, .7f, 1 << 8).collider)
                {
                    Vector2 side = new Vector2(-direction.y, direction.x);
                    direction = !Physics2D.CircleCast(body.position, .32f, side, .7f, 1 << 8).collider ? side : -side;
                    if (Physics2D.CircleCast(body.position, .32f, direction, .7f, 1 << 8).collider) direction = Vector2.zero;
                }
                body.velocity = direction * moveSpeed;
            }
            if (CurrentPhase == Phase.Attack && activeWeapon == DemoWeapon.Dagger) body.velocity = LockedDirection * daggerDashSpeed;
        }
        public void SelectWeapon(DemoWeapon selection)
        {
            weapon = selection; cycleWeapons = false; CurrentPhase = Phase.Approach; timer = 0;
            if (telegraphRenderer) telegraphRenderer.enabled = false;
            if (body) body.velocity = Vector2.zero;
        }
        void ShowFacing(Vector2 direction)
        {
            if (direction.sqrMagnitude < .001f) return;
            Facing = Mathf.Abs(direction.x) > Mathf.Abs(direction.y) ? new Vector2(Mathf.Sign(direction.x), 0) : new Vector2(0, Mathf.Sign(direction.y));
            character.flipX = false;
            character.sprite = Facing.x < 0 ? left : Facing.x > 0 ? right : Facing.y > 0 ? up : down;
        }
        void ApplyAppearance()
        {
            appliedCharacter = characterIndex; appliedSkin = skinIndex;
            var look = appearanceCatalog ? appearanceCatalog.Find(characterIndex, skinIndex) : null;
            // Never substitute another person's art or display the worker's opaque background.
            if (look == null || look.requiresCleanup || !look.IsComplete) return;
            down=look.down; up=look.up; left=look.left; right=look.right;
            preparations=new[]{look.ready1,look.ready2,look.ready3};
            ShowFacing(Facing);
        }
        void BeginAttack(Vector2 direction)
        {
            activeWeapon = weapon;
            LockedDirection = direction.sqrMagnitude < .01f ? Vector2.down : direction.normalized;
            CurrentPhase = Phase.Prepare1; timer = 0; PreparationSequence = 1;
            character.sprite = preparations[0]; character.flipX = LockedDirection.x < -.1f;
            telegraphRenderer.transform.position = transform.position;
            WarningMesh(); telegraphRenderer.enabled = true;
        }
        void WarningMesh()
        {
            float angle = AngleFor(activeWeapon);
            float reach = RangeFor(activeWeapon);
            const int segments = 32;
            var vertices = new Vector3[segments + 2]; var colors = new Color[vertices.Length]; var triangles = new int[segments * 3];
            float center = Mathf.Atan2(LockedDirection.y, LockedDirection.x) * Mathf.Rad2Deg;
            for (int i = 0; i <= segments; i++)
            {
                float theta = (center - angle * .5f + angle * i / segments) * Mathf.Deg2Rad;
                vertices[i + 1] = new Vector3(Mathf.Cos(theta), Mathf.Sin(theta), 0) * reach;
                if (i < segments) { triangles[i * 3] = 0; triangles[i * 3 + 1] = i + 1; triangles[i * 3 + 2] = i + 2; }
            }
            for (int i = 0; i < colors.Length; i++) colors[i] = new Color(1, .72f, .15f, .35f);
            telegraphMesh.Clear(); telegraphMesh.vertices = vertices; telegraphMesh.colors = colors; telegraphMesh.triangles = triangles; telegraphMesh.RecalculateBounds();
        }
        void Release()
        {
            CurrentPhase = Phase.Attack; timer = 0; telegraphRenderer.enabled = false;
            AttacksPerformed++; LastAttackWeapon = activeWeapon;
            float angle = Mathf.Atan2(LockedDirection.y, LockedDirection.x) * Mathf.Rad2Deg;
            Vector2 origin = body.position;
            switch (activeWeapon)
            {
                case DemoWeapon.Dagger: SectorFlash(slash, origin, angle); break;
                case DemoWeapon.Machete: SectorFlash(slash, origin, angle); break;
                case DemoWeapon.Hammer: SectorFlash(hammer, origin, angle); break;
                case DemoWeapon.Baton: SectorFlash(electric, origin, angle + 180); break;
                case DemoWeapon.Pistol: Shoot(LockedDirection, false); break;
                case DemoWeapon.Blowdart: Shoot(LockedDirection, true); break;
                case DemoWeapon.Shotgun:
                    for (int i = -2; i <= 2; i++) Shoot(Quaternion.Euler(0, 0, i * 11) * LockedDirection, false);
                    break;
                case DemoWeapon.Mine:
                    var effect = EnemyAttackEffect.Spawn(mine, origin + LockedDirection * .85f, 0, new Vector2(1.15f, .85f), EnemyAttackEffect.Kind.Mine, 10);
                    effect.player = player; effect.explosion = explosion; break;
            }
        }
        void SectorFlash(Sprite sprite, Vector2 origin, float artAngle)
        {
            // The same radius and angle drive warning and effect bounds. No shrinking on spawn.
            float radius=RangeFor(activeWeapon);
            float width=2*radius*Mathf.Sin(AngleFor(activeWeapon)*.5f*Mathf.Deg2Rad);
            var effect=EnemyAttackEffect.Spawn(sprite,origin+LockedDirection*(radius*.5f),artAngle,
                new Vector2(radius,width),EnemyAttackEffect.Kind.Flash,.38f);
            effect.preserveFootprint=true;
        }
        void Flash(Sprite sprite, Vector2 origin, float angle, Vector2 size)
        { EnemyAttackEffect.Spawn(sprite, origin, angle, size, EnemyAttackEffect.Kind.Flash, .38f); }
        void Shoot(Vector2 direction, bool isDart)
        {
            // Bullet source points LEFT, dart source points RIGHT.
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + (isDart ? 0 : 180);
            var fx = EnemyAttackEffect.Spawn(isDart ? dart : bullet, body.position + direction * .6f, angle, new Vector2(1, .42f), EnemyAttackEffect.Kind.Projectile, 2.5f);
            fx.velocity = direction * projectileSpeed; fx.player = player;
        }
        void OnGUI()
        {
            Matrix4x4 previous = GUI.matrix;
            float scale = Mathf.Clamp(Screen.width / 1100f, .6f, 1.2f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            GUI.Box(new Rect(12, 12, 430, 120), "敌人攻击演示 · 暂无伤害");
            GUI.Label(new Rect(24, 36, 410, 24), "武器：" + WeaponNames[(int)weapon] + "    状态：" + CurrentPhase);
            GUI.Label(new Rect(24, 58, 410, 24), "WASD移动躲避 | 1–8切武器 | T自动轮换：" + (cycleWeapons ? "开" : "关"));
            GUI.Label(new Rect(24, 80, 410, 24), "黄色区域出现后方向锁定，可绕开；地雷靠近后爆炸。");
            var selected=appearanceCatalog ? appearanceCatalog.Find(characterIndex,skinIndex) : null;
            GUI.Label(new Rect(24,102,410,24), "[ / ]角色，V肤色："+(selected == null ? "原西装男" : selected.displayName+" / "+(skinIndex+1)+(selected.requiresCleanup?"（待去背景，保留当前外观）":"")));
            GUI.matrix = previous;
        }
        void OnDisable() { if (body) body.velocity = Vector2.zero; if (telegraphRenderer) telegraphRenderer.enabled = false; }
        void OnDestroy()
        {
            if (telegraphRenderer) Destroy(telegraphRenderer.gameObject);
            if (telegraphMesh) Destroy(telegraphMesh);
            if (telegraphMaterial) Destroy(telegraphMaterial);
        }
    }
}
