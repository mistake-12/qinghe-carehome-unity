using UnityEngine;

namespace BattleCity
{
    [RequireComponent(typeof(SpriteRenderer),typeof(CircleCollider2D))]
    public sealed class DemoProjectile : MonoBehaviour
    {
        public DemoCombatant owner;
        public Vector2 velocity;
        public int damage;
        public float life = 2;
        public int volleyId;
        public DemoWeapon weapon;
        float age;
        void Awake() { GetComponent<CircleCollider2D>().isTrigger=true; }
        void Update()
        {
            float distance=velocity.magnitude*Time.deltaTime;
            var wall=Physics2D.CircleCast(transform.position,.08f,velocity.normalized,distance,1<<8);
            if(wall.collider){Destroy(gameObject);return;}
            transform.position+=(Vector3)(velocity*Time.deltaTime);
            age+=Time.deltaTime; if(age>=life) Destroy(gameObject);
        }
        void OnTriggerEnter2D(Collider2D other)
        {
            var target=other.GetComponent<DemoCombatant>();
            if(!target || target==owner || !target.Alive) return;
            if(owner && owner.Manager && !owner.Manager.CanDamage(owner,target)) return;
            if(owner && owner.Manager && !owner.Manager.RegisterVolleyHit(volleyId,target)) { Destroy(gameObject); return; }
            target.TakeDamage(damage,owner,velocity,volleyId,weapon); Destroy(gameObject);
        }
    }

    public sealed class DemoMine : MonoBehaviour
    {
        public DemoCombatant owner;
        public int damage;
        public float armAt;
        public float radius=1.1f;
        public int attackGroup;
        void Update()
        {
            if(!owner||!owner.Manager){Destroy(gameObject);return;}
            if(Time.time<armAt) return;
            foreach(var hit in Physics2D.OverlapCircleAll(transform.position,radius))
            {
                var target=hit.GetComponent<DemoCombatant>();
                if(!target || !target.Alive || target==owner || !owner.Manager.CanDamage(owner,target)||Physics2D.Linecast(transform.position,target.transform.position,1<<8).collider) continue;
                owner.Manager.ExplodeMine(this,target); return;
            }
        }
    }

    public sealed class DemoWarningResources : MonoBehaviour
    {
        public Mesh mesh;
        public Material material;
        void OnDestroy(){if(mesh)Destroy(mesh);if(material)Destroy(material);}
    }
}
