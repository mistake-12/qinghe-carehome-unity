using System;
using UnityEngine;

namespace CareHome
{
    [Serializable]
    public sealed class HomeRoom
    {
        public string id, title, kind, description;
        public Rect bounds;
        public Vector2 door, servicePoint, bedsidePoint;
        public int residentIndex = -1;
        public int capacity;
        public Vector2[] bedPoints;
    }

    [Serializable]
    public sealed class HomePersonSlot
    {
        public string id, role, roomId, bedId;
        public int characterIndex, skinIndex, level;
        public Vector2 position;
    }

    // Floor geometry and camera controls. The simulation is a separate runtime component.
    public sealed class NursingHomeMap : MonoBehaviour
    {
        public HomeRoom[] rooms;
        public HomePersonSlot[] personSlots;
        public Camera mapCamera;
        public GameObject labelRoot, peopleRoot;
        public Font uiFont;
        public Vector2 staffArrival = new Vector2(0, -31);
        public Rect mapBounds = new Rect(-49, -35, 98, 70);
        public int selectedRoom = -1;
        public bool showPeople = true, showLabels = true;
        public bool showInterface = true;
        public bool enableSimulation = true;
        [NonSerialized] public bool simulationInterface;
        GUIStyle title, heading, body, muted, button, badge;
        Texture2D pixel;
        Vector3 previousMouse;
        float previousAspect;
        public bool initialized { get; private set; }

        void Start()
        {
            Application.runInBackground = true;
            if (mapCamera) { UpdateViewport(); FitMap(); }
            initialized = true;
            if (enableSimulation && !GetComponent<CareHomeSimulation>()) gameObject.AddComponent<CareHomeSimulation>();
        }

        void UpdateViewport()
        {
            if (!mapCamera) return;
            var simulation=GetComponent<CareHomeSimulation>();
            mapCamera.rect = simulationInterface&&simulation
                ? CareHomeLayout.MapViewport(Screen.width,Screen.height,simulation.DiaryOpen,simulation.DiaryExpanded)
                : showInterface?new Rect(0,.12f,1,.78f):new Rect(0,0,1,1);
        }

        public void RefreshViewport(){UpdateViewport();}

        public void FitMap()
        {
            if (!mapCamera) return;
            UpdateViewport();
            float aspect = Screen.width * mapCamera.rect.width / Mathf.Max(1, Screen.height * mapCamera.rect.height);
            mapCamera.orthographicSize = Mathf.Max(37, 51 / aspect);
            mapCamera.transform.position = new Vector3(0, 0, -20);
        }

        public void FocusRoom(int index)
        {
            if (index < 0 || rooms == null || index >= rooms.Length || !mapCamera) return;
            selectedRoom = index;
            var r = rooms[index];
            mapCamera.transform.position = new Vector3(r.bounds.center.x, r.bounds.center.y, -20);
            mapCamera.orthographicSize = Mathf.Max(8, r.bounds.width * .65f);
        }

        void Update()
        {
            if (!mapCamera) return;
            var simulation = GetComponent<CareHomeSimulation>();
            float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
            if (Mathf.Abs(aspect - previousAspect) > .01f) { previousAspect = aspect; UpdateViewport(); }
            if (simulation && (simulation.EditingApi || simulation.InformationDossierOpen)) return;
            var mouse = Input.mousePosition;
            bool inside = mapCamera.pixelRect.Contains(mouse);
            if (inside)
            {
                float wheel = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(wheel) > .001f)
                    mapCamera.orthographicSize = Mathf.Clamp(mapCamera.orthographicSize * (1 - wheel * 1.3f), 6, 62);
                if (Input.GetMouseButton(2) && !Input.GetMouseButtonDown(2))
                {
                    var delta = mapCamera.ScreenToWorldPoint(previousMouse) - mapCamera.ScreenToWorldPoint(mouse);
                    mapCamera.transform.position += new Vector3(delta.x, delta.y, 0);
                }
                if (Input.GetMouseButtonDown(0))
                {
                    Vector2 world = mapCamera.ScreenToWorldPoint(mouse);
                    selectedRoom = -1;
                    for (int i = 0; i < rooms.Length; i++) if (rooms[i].bounds.Contains(world)) { selectedRoom = i; break; }
                }
            }
            previousMouse = mouse;
            if (Input.GetKeyDown(KeyCode.Home)) FitMap();
            if (!simulation && Input.GetKeyDown(KeyCode.Tab)) { showPeople = !showPeople; if (peopleRoot) peopleRoot.SetActive(showPeople); }
            if (Input.GetKeyDown(KeyCode.H)) { showLabels = !showLabels; if (labelRoot) labelRoot.SetActive(showLabels); }
            Vector2 pan = new Vector2((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
                (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
            mapCamera.transform.position += (Vector3)(pan * mapCamera.orthographicSize * Time.unscaledDeltaTime);
            var p = mapCamera.transform.position;
            mapCamera.transform.position = new Vector3(Mathf.Clamp(p.x, -48, 48), Mathf.Clamp(p.y, -34, 34), -20);
        }

        void Styles()
        {
            if (body != null) return;
            if (!uiFont) uiFont = Resources.Load<Font>("Fonts/SourceHanSansSC-Regular");
            body = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 17, wordWrap = true, richText = false,
                normal = { textColor = new Color(.23f, .29f, .29f) } };
            title = new GUIStyle(body) { fontSize = 28, fontStyle = FontStyle.Bold };
            heading = new GUIStyle(body) { fontSize = 21, fontStyle = FontStyle.Bold };
            muted = new GUIStyle(body) { fontSize = 14, normal = { textColor = new Color(.47f, .52f, .5f) } };
            button = new GUIStyle(GUI.skin.button) { font = uiFont, fontSize = 15, fixedHeight = 36 };
            badge = new GUIStyle(body) { fontSize = 14, alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(.22f, .4f, .35f) } };
            pixel = new Texture2D(1, 1); pixel.SetPixel(0, 0, Color.white); pixel.Apply();
        }

        void Fill(Rect r, Color c) { var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, pixel); GUI.color = old; }
        void OnGUI()
        {
            if (!showInterface) return;
            Styles();
            float scale=Mathf.Min(Screen.width/1600f,Screen.height/900f);
            var old=GUI.matrix;var canvas=CareHomeLayout.Canvas(Screen.width,Screen.height);
            GUI.matrix=Matrix4x4.TRS(new Vector3(canvas.x,canvas.y,0),Quaternion.identity,Vector3.one*scale);
            Fill(new Rect(0,0,1600,90),new Color(.96f,.96f,.93f));
            GUI.Label(new Rect(24,14,850,38),"青禾养老院 / 单层空间原型",title);
            GUI.Label(new Rect(24,55,1200,30),"12间单人房＋6间双人房 · 24床位 · 电影 / 平层舞台 / 探访 / 餐厅 / 护士站",muted);
            Fill(new Rect(0,800,1600,100),new Color(.96f,.96f,.93f));
            string detail=selectedRoom>=0&&selectedRoom<rooms.Length?rooms[selectedRoom].title+" · "+rooms[selectedRoom].description:"点击房间查看 · 滚轮缩放 · 中键平移 · Home全景";
            GUI.Label(new Rect(24,815,1150,65),detail,body);
            if(GUI.Button(new Rect(1200,822,165,36),"整层视图",button))FitMap();
            if(GUI.Button(new Rect(1380,822,195,36),showLabels?"隐藏房间标识":"显示房间标识",button)){showLabels=!showLabels;labelRoot.SetActive(showLabels);}
            GUI.matrix=old;
        }
        void OnDestroy() { if (pixel) Destroy(pixel); }
    }
}

