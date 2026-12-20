using UnityEngine;

namespace BattleCity
{
    [RequireComponent(typeof(Camera))]
    public sealed class CityCamera : MonoBehaviour
    {
        public CityDemoSettings settings;
        public Transform target;
        public bool clampToWorld = true;
        Vector3 velocity;
        Camera view;
        bool roomView;
        Vector2 roomCenter;
        float roomSize;
        public void SetRoomView(Vector2 center,float size){roomView=true;roomCenter=center;roomSize=size;clampToWorld=false;Snap();}
        public void ClearRoomView(){roomView=false;clampToWorld=true;Snap();}
        void Awake() { view = GetComponent<Camera>(); view.ResetAspect(); Snap(); }
        Vector3 Destination()
        {
            if(roomView)return new Vector3(roomCenter.x,roomCenter.y,-10);
            Vector2 half = settings.WorldSize * .5f;
            float height = view.orthographicSize;
            float width = height * view.aspect;
            Vector2 p = (Vector2)target.position + settings.cameraLookAhead;
            if (clampToWorld)
            {
                p.x = Mathf.Clamp(p.x, -Mathf.Max(0, half.x-width), Mathf.Max(0, half.x-width));
                p.y = Mathf.Clamp(p.y, -Mathf.Max(0, half.y-height), Mathf.Max(0, half.y-height));
            }
            return new Vector3(p.x, p.y, -10);
        }
        public void Snap()
        {
            if (!view) view = GetComponent<Camera>();
            if (!target || !settings) return;
            view.orthographicSize = roomView?Mathf.Max(roomSize,8.3f/view.aspect):settings.cameraSize;
            transform.position = Destination(); velocity = Vector3.zero;
        }
        void LateUpdate()
        {
            if (!target || !settings) return;
            view.orthographicSize = roomView?Mathf.Max(roomSize,8.3f/view.aspect):settings.cameraSize;
            transform.position = Vector3.SmoothDamp(transform.position, Destination(), ref velocity, settings.cameraSmoothTime);
        }
    }
}
