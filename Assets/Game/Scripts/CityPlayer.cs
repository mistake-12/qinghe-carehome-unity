using UnityEngine;

namespace BattleCity
{
    [RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D))]
    public sealed class CityPlayer : MonoBehaviour
    {
        public CityDemoSettings settings;
        public Transform visual;
        public Vector2 InputDirection { get; private set; }
        public float DistanceTravelled { get; private set; }
        public float MovingSeconds { get; private set; }
        public float EffectiveMoveSpeed => runtimeMoveSpeed>0?runtimeMoveSpeed:settings.moveSpeed;
        public bool InputBlocked { get; set; }
        Rigidbody2D body;
        Vector2 previousPosition;
        float stepPhase;
        Vector2 lungeVelocity;
        float lungeUntil;
        float runtimeMoveSpeed=-1;
#if UNITY_EDITOR
        [System.NonSerialized] public bool testInputEnabled;
        [System.NonSerialized] public Vector2 testInput;
#endif
        void Awake() { body = GetComponent<Rigidbody2D>(); previousPosition = body.position; }
        void Update()
        {
            // Movement is intentionally WASD-only. Arrow keys are reserved for independent attack direction.
            float horizontal=(Input.GetKey(KeyCode.D)?1:0)-(Input.GetKey(KeyCode.A)?1:0);
            float vertical=(Input.GetKey(KeyCode.W)?1:0)-(Input.GetKey(KeyCode.S)?1:0);
            InputDirection = Vector2.ClampMagnitude(new Vector2(horizontal,vertical), 1);
            if(InputBlocked)InputDirection=Vector2.zero;
#if UNITY_EDITOR
            if (testInputEnabled) InputDirection = Vector2.ClampMagnitude(testInput, 1);
#endif
            if (visual && InputDirection.sqrMagnitude > .01f)
            {
                var combatant=GetComponent<DemoCombatant>();if(combatant)combatant.SetFacing(InputDirection);
                stepPhase += Time.deltaTime * 12;
                visual.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(stepPhase)) * .045f, 0);
            }
        }
        void FixedUpdate()
        {
            var combatant=GetComponent<DemoCombatant>();
            if(combatant&&(!combatant.Alive||combatant.IsStunned)){body.velocity=Vector2.zero;return;}
            float distance = Vector2.Distance(body.position, previousPosition);
            if (distance < EffectiveMoveSpeed * Time.fixedDeltaTime * 3) DistanceTravelled += distance;
            if (distance > .001f) MovingSeconds += Time.fixedDeltaTime;
            previousPosition = body.position;
            body.velocity = Time.time < lungeUntil ? lungeVelocity : InputDirection * EffectiveMoveSpeed;
        }
        public void SetRuntimeMoveSpeed(float value){runtimeMoveSpeed=Mathf.Max(.1f,value);}
        public void BeginLunge(Vector2 direction,float distance,float duration)
        {
            duration=Mathf.Max(.02f,duration);lungeVelocity=direction.normalized*(distance/duration);lungeUntil=Time.time+duration;
        }
        void OnDisable() { lungeUntil=0;if (body) body.velocity = Vector2.zero; }
    }
}
