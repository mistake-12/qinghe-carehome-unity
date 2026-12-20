using UnityEngine;

namespace BattleCity
{
    public sealed class DemoWorldActor : MonoBehaviour
    {
        public FullDemoManager manager;
        public DemoCombatant combatant;
        public bool law;
        public Vector2[] route;
        public bool IsCallingAlarm { get; private set; }
        public float AlarmRemaining => IsCallingAlarm ? Mathf.Max(0,alarmEndsAt-Time.time) : 0;
        int target;
        float alarmEndsAt;
        DemoCombatant reportedKiller;
        TextMesh alarmText;
        Color activeColor;
        void Start(){if(activeColor.a<=0&&combatant&&combatant.display)activeColor=combatant.display.color;}
        void Update()
        {
            if(!manager||!combatant||!combatant.Alive)return;
            if(manager.Phase==DemoPhase.GameOver||manager.Phase==DemoPhase.Complete){combatant.GetComponent<Rigidbody2D>().velocity=Vector2.zero;return;}
            if(IsCallingAlarm)
            {
                combatant.GetComponent<Rigidbody2D>().velocity=Vector2.zero;
                if(alarmText)alarmText.text="报警 "+Mathf.CeilToInt(AlarmRemaining);
                if(Time.time>=alarmEndsAt){IsCallingAlarm=false;if(alarmText)Destroy(alarmText.gameObject);manager.CompleteAlarm(reportedKiller,this);}
                return;
            }
            if(manager.Phase==DemoPhase.Night && !law){combatant.GetComponent<Rigidbody2D>().velocity=Vector2.zero;return;}
            if(route==null||route.Length==0)return;
            Vector2 delta=route[target]-(Vector2)transform.position;
            if(delta.magnitude<.5f){target=(target+1)%route.Length;return;}
            var body=combatant.GetComponent<Rigidbody2D>(); Vector2 direction=delta.normalized;
            if(Physics2D.CircleCast(body.position,.25f,direction,.5f,1<<8).collider) direction=new Vector2(-direction.y,direction.x);
            body.velocity=direction*(law?2f:1.4f); combatant.SetFacing(direction);
        }

        public void BeginAlarm(DemoCombatant killer)
        {
            if(law||IsCallingAlarm||!combatant.Alive||manager.Phase!=DemoPhase.Day)return;
            StartAlarm(killer,manager.Database.civilianAlarmSeconds);
        }
        void StartAlarm(DemoCombatant killer,float seconds)
        {
            reportedKiller=killer;alarmEndsAt=Time.time+seconds;IsCallingAlarm=true;
            var go=new GameObject("报警倒计时");go.transform.SetParent(transform,false);go.transform.localPosition=Vector3.up;
            alarmText=go.AddComponent<TextMesh>();alarmText.text="报警 "+Mathf.CeilToInt(seconds);alarmText.fontSize=42;alarmText.characterSize=.06f;alarmText.anchor=TextAnchor.MiddleCenter;alarmText.color=new Color(1,.85f,.1f);
            var renderer=alarmText.GetComponent<MeshRenderer>();renderer.sortingLayerName="Foreground";renderer.sortingOrder=30;
        }
        public void CancelAlarm()
        {
            IsCallingAlarm=false;reportedKiller=null;alarmEndsAt=0;if(alarmText){Destroy(alarmText.gameObject);alarmText=null;}
        }
        public WorldActorSaveState CaptureState()=>new WorldActorSaveState{entityId=combatant.entityId,hp=combatant.hp,positionX=transform.position.x,positionY=transform.position.y,routeTarget=target,alarmRemaining=AlarmRemaining,reportedKillerId=reportedKiller?reportedKiller.entityId:-99};
        public void RestoreState(WorldActorSaveState saved)
        {
            if(activeColor.a<=0)activeColor=law?new Color(.2f,.45f,.9f):new Color(.72f,.78f,.84f);
            CancelAlarm();target=saved==null?0:Mathf.Clamp(saved.routeTarget,0,Mathf.Max(0,(route?.Length??1)-1));combatant.hp=saved==null?combatant.maxHp:Mathf.Clamp(saved.hp,0,combatant.maxHp);
            bool alive=combatant.Alive;enabled=alive;var collider=combatant.GetComponent<Collider2D>();if(collider)collider.enabled=alive;
            if(combatant.display)combatant.display.color=alive?activeColor:new Color(.45f,.45f,.48f,.85f);
            if(alive&&saved!=null&&saved.alarmRemaining>0&&saved.alarmRemaining<=manager.Database.civilianAlarmSeconds&&!float.IsNaN(saved.alarmRemaining)&&!float.IsInfinity(saved.alarmRemaining)&&!law)StartAlarm(manager.CombatantById(saved.reportedKillerId),saved.alarmRemaining);
        }
    }
}
