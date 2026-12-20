using UnityEngine;

namespace BattleCity
{
    // Visual-only prototype. This component never applies damage.
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class EnemyAttackEffect : MonoBehaviour
    {
        public enum Kind { Flash, Projectile, Mine }
        public Kind kind;
        public Vector2 velocity;
        public float lifetime = .35f;
        public Transform player;
        public Sprite explosion;
        public float mineArmTime = .65f;
        public float mineTriggerRadius = 1.25f;
        public bool preserveFootprint;
        public static int SpawnedProjectiles { get; private set; }
        public static int MineExplosions { get; private set; }
        float age;
        SpriteRenderer display;
        Vector3 initialScale;
        public static EnemyAttackEffect Spawn(Sprite sprite, Vector2 position, float angle, Vector2 size, Kind type, float seconds)
        {
            var go = new GameObject("Enemy demo FX • " + type);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0, 0, angle);
            var renderer = go.AddComponent<SpriteRenderer>(); renderer.sprite = sprite;
            renderer.sortingLayerName = "Foreground"; renderer.sortingOrder = 5;
            go.transform.localScale = new Vector3(size.x / sprite.bounds.size.x, size.y / sprite.bounds.size.y, 1);
            var fx = go.AddComponent<EnemyAttackEffect>(); fx.kind = type; fx.lifetime = seconds;
            if (type == Kind.Projectile) SpawnedProjectiles++;
            return fx;
        }
        void Start() { display = GetComponent<SpriteRenderer>(); initialScale = transform.localScale; }
        void Update()
        {
            age += Time.deltaTime;
            if (kind == Kind.Projectile)
            {
                Vector2 step = velocity * Time.deltaTime;
                var hit = Physics2D.CircleCast(transform.position, .09f, step.normalized, step.magnitude, 1 << 8);
                if (hit.collider) { Destroy(gameObject); return; }
                transform.position += (Vector3)step;
                if (player && Vector2.Distance(transform.position, player.position) < .3f) { Destroy(gameObject); return; }
            }
            else if (kind == Kind.Mine)
            {
                display.color = age < mineArmTime ? new Color(1, 1, 1, .55f) : Color.white;
                if (age >= mineArmTime && player && Vector2.Distance(player.position, transform.position) < mineTriggerRadius)
                {
                    Spawn(explosion, transform.position, 0, new Vector2(3, 3), Kind.Flash, .55f);
                    MineExplosions++; Destroy(gameObject); return;
                }
            }
            else
            {
                float t = Mathf.Clamp01(age / lifetime);
                transform.localScale = preserveFootprint ? initialScale : initialScale * Mathf.Lerp(.8f, 1.15f, t);
                display.color = new Color(1, 1, 1, 1 - t * t);
            }
            if (age >= lifetime) Destroy(gameObject);
        }
    }
}
