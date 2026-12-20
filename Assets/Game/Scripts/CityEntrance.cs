using UnityEngine;
using UnityEngine.Events;

namespace BattleCity
{
    public enum CityLocation { Home, Work, Shop, Restaurant, Entertainment, Danger, Campus, InternetCafe }
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class CityEntrance : MonoBehaviour
    {
        public CityLocation location;
        public string displayName;
        public UnityEvent onPlayerEntered = new UnityEvent();
        public UnityEvent onPlayerExited = new UnityEvent();
        public bool PlayerNearby { get; private set; }
        void OnTriggerEnter2D(Collider2D other)
        {
            if (!other.GetComponent<CityPlayer>()) return;
            PlayerNearby = true; onPlayerEntered.Invoke();
        }
        void OnTriggerExit2D(Collider2D other)
        {
            if (!other.GetComponent<CityPlayer>()) return;
            PlayerNearby = false; onPlayerExited.Invoke();
        }
        void OnDisable() { PlayerNearby = false; }
        void OnDrawGizmos()
        {
            Gizmos.color = PlayerNearby ? Color.green : Color.cyan;
            var box = GetComponent<BoxCollider2D>();
            Gizmos.DrawWireCube(transform.position + (Vector3)box.offset, box.size);
        }
    }
}
