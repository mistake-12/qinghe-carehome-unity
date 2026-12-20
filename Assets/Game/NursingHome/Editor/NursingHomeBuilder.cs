using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BattleCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CareHome.Editor
{
    public static partial class NursingHomeBuilder
    {
        public const string RootPath = "Assets/Game/NursingHome";
        public const string ScenePath = "Assets/Game/Scenes/CityDemo.unity";
        static Transform root, floors, furniture, walls, labels, people;
        static NursingHomeMap map;
        static Sprite white;
        static Font font;
        static readonly Dictionary<string, Sprite> art = new Dictionary<string, Sprite>();
        static readonly List<HomeRoom> rooms = new List<HomeRoom>();
        static readonly List<HomePersonSlot> slots = new List<HomePersonSlot>();
        static Color C(string hex) { ColorUtility.TryParseHtmlString("#" + hex, out var c); return c; }
        static readonly Color Sage = new Color(.49f, .64f, .55f);

        [MenuItem("Care Home/Build Single Floor Map")]
        public static void BuildMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        // Separate from menu prompts so batch verification does not interact with the desktop.
        public static void BuildBatch()
        {
            Build();
            ValidateMap();
            File.WriteAllText(RootPath + "/Documentation/BuildSucceeded.txt", "NursingHome map built and navigation validated.\n");
        }

        static void Build()
        {
            foreach (var d in new[] { "/Art", "/Scenes", "/Documentation", "/Data" }) Directory.CreateDirectory(RootPath + d);
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            CareHomeArtImporter.ImportAll();
            PrepareSprites();
            font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Game/Resources/Fonts/SourceHanSansSC-Regular.otf");
            if (!font) throw new InvalidOperationException("Missing bundled Chinese font.");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            rooms.Clear(); slots.Clear();
            root = new GameObject("青禾养老院 · 单层").transform;
            map = root.gameObject.AddComponent<NursingHomeMap>();
            map.uiFont = font;
            floors = Group("01 地面与走廊"); walls = Group("02 墙体与门洞"); furniture = Group("03 家具与设备");
            labels = Group("04 房号与导视"); people = Group("05 人物位置预览（无行为）");
            map.labelRoot = labels.gameObject; map.peopleRoot = people.gameObject;
            Quad("建筑投影", floors, new Vector2(.4f, -.6f), new Vector2(98, 70), C("BAC9C0"), "Ground", -3);
            Quad("建筑底板", floors, Vector2.zero, new Vector2(96, 68), C("E3E7DB"), "Ground", -2);
            // A continuous cross-shaped spine and two full-width residential corridors.
            Quad("中央通道", floors, Vector2.zero, new Vector2(12, 68), C("E7EADB"), "Ground", 0);
            Quad("公共走廊", floors, Vector2.zero, new Vector2(96, 4), C("E7EADB"), "Ground", 1);
            Quad("北侧走廊", floors, new Vector2(0, 22.5f), new Vector2(96, 5), C("E7EADB"), "Ground", 1);
            Quad("南侧走廊", floors, new Vector2(0, -22.5f), new Vector2(96, 5), C("E7EADB"), "Ground", 1);
            if(art.TryGetValue("corridor_floor",out var corridor))
            {
                TiledModule("中央通道新地面",floors,Vector2.zero,new Vector2(12,68),corridor,"Ground",2,Color.white);
                TiledModule("公共走廊新地面",floors,Vector2.zero,new Vector2(96,4),corridor,"Ground",2,Color.white);
                TiledModule("北侧走廊新地面",floors,new Vector2(0,22.5f),new Vector2(96,5),corridor,"Ground",2,Color.white);
                TiledModule("南侧走廊新地面",floors,new Vector2(0,-22.5f),new Vector2(96,5),corridor,"Ground",2,Color.white);
            }
            float[] xMin = { -48, -34, -20, 6, 20, 34 };
            float[] yMin = { 25, 11, -20, -34 };
            int number = 1,resident = 0;
            int[] doubleRooms={2,6,9,13,18,22};
            int[] publicRooms={3,10,15,17,20,24};
            for (int row = 0; row < 4; row++) for (int col = 0; col < 6; col++)
            {
                bool communal=publicRooms.Contains(number),shared=doubleRooms.Contains(number);
                string kind=communal?number==3?"Cinema":number==10?"Stage":number==15?"Visiting":number==17?"Music":number==20?"Workshop":"Quiet":"Resident";
                string name=communal?number==3?"电影室":number==10?"平层舞台":number==15?"家属探访室":number==17?"音乐活动室":number==20?"手工活动室":"安静阅读室":"老人房 "+number.ToString("00");
                var r = AddRoom("R" + number.ToString("00"), name, kind,
                    new Rect(xMin[col], yMin[row], 14, 9), row == 1 || row == 3,
                    communal?name+" · 每周活动与预约使用。":shared?"双人居住房 · 两个独立床位、床旁呼叫和隐私设施。":"单人居住房 · 独立床位、衣柜、座椅与呼叫点。",communal?-1:resident);
                if(communal)PublicFurniture(r);else {r.capacity=shared?2:1;r.bedPoints=shared?
                    new[]{new Vector2(r.bounds.xMin+4.5f,r.bounds.yMin+4),new Vector2(r.bounds.xMax-4.5f,r.bounds.yMin+4)}:
                    new[]{r.bedsidePoint};ResidentFurniture(r,resident+1);resident+=r.capacity;}
                number++;
            }

            var dining = AddRoom("P01", "餐厅", "Dining", new Rect(-48, 2, 20, 9), false, "共用餐厅 · 24 个用餐座位，保留中间通道。");
            DiningFurniture(dining);
            var lounge = AddRoom("P02", "娱乐室", "Lounge", new Rect(-28, 2, 22, 9), false, "阅读、交谈、桌面活动与休闲。");
            LoungeFurniture(lounge);
            var station = AddRoom("P03", "护士站", "Nurse", new Rect(6, 2, 14, 9), false, "位于中央通道旁；预留值班、调度与物品准备位置。");
            NurseFurniture(station);
            var bath = AddRoom("P04", "浴室", "Bath", new Rect(20, 2, 16, 9), false, "共用洗浴与卫生设施，设分隔区域及等候空间。");
            BathFurniture(bath);
            var laundry = AddRoom("P05", "洗衣间", "Laundry", new Rect(36, 2, 12, 9), false, "洗衣设备、布草柜和清洁用品。");
            UtilityFurniture(laundry, true);

            for (int i = 0; i < 3; i++)
            {
                var r = AddRoom("N" + (i + 1).ToString("00"), "夜班宿舍 " + (i + 1), "NightStaff",
                    new Rect(6 + 14 * i, -11, 14, 9), true,
                    "夜班护工单人休息室 · 靠近护士站，预留独立床位与储物柜。");
                ResidentFurniture(r, 25 + i);
            }
            var kitchen = AddRoom("P06", "备餐厨房", "Kitchen", new Rect(-48, -11, 16, 9), true, "位于餐厅附近；配置备餐台、水槽、冰箱和灶台。");
            KitchenFurniture(kitchen);
            var office = AddRoom("P07", "管理办公室", "Office", new Rect(-32, -11, 14, 9), true, "管理者办公、档案存放与家属沟通位置。");
            OfficeFurniture(office);
            var storage = AddRoom("P08", "储物间", "Storage", new Rect(-18, -11, 12, 9), true, "用于放置公共物资与日常用品。");
            UtilityFurniture(storage, false);

            // Only one visible arrival gate. It is a spawn landmark, never a scene transition.
            WallSegment("外边界北", new Vector2(0, 34.25f), new Vector2(96.5f, .5f));
            WallSegment("外边界西", new Vector2(-48.25f, 0), new Vector2(.5f, 68.5f));
            WallSegment("外边界东", new Vector2(48.25f, 0), new Vector2(.5f, 68.5f));
            WallSegment("大门左边界", new Vector2(-25.5f, -34.25f), new Vector2(45.5f, .5f));
            WallSegment("大门右边界", new Vector2(25.5f, -34.25f), new Vector2(45.5f, .5f));
            Solid("大门外安全边界", new Vector2(0, -35), new Vector2(6, .5f));
            Quad("护工到达门垫", floors, new Vector2(0, -33), new Vector2(5.2f, 1.5f), C("789B8D"), "Road", 3);
            Quad("玻璃大门左", furniture, new Vector2(-1.35f, -34.1f), new Vector2(2.6f, .36f), C("9BC7CE"), "World", 10);
            Quad("玻璃大门右", furniture, new Vector2(1.35f, -34.1f), new Vector2(2.6f, .36f), C("9BC7CE"), "World", 10);
            rooms.Add(new HomeRoom { id = "G01", title = "护工到达大门", kind = "Arrival", bounds = new Rect(-5.8f, -34, 11.6f, 9),
                door = new Vector2(0, -33), servicePoint = map.staffArrival, bedsidePoint = map.staffArrival,
                description = "9 个可招募护工素材名额的到达位置。\n无外部地图、无进出场景切换。" });
            Label("护工到达 / 大门", new Vector2(0, -32.7f), .095f, C("284B43"));
            Label("中央通道", new Vector2(0, 15.5f), .105f, C("78917E"));
            Label("中央通道", new Vector2(0, -15.5f), .105f, C("78917E"));
            Label("北区居住走廊", new Vector2(0, 22.5f), .105f, C("5C7565"));
            Label("南区居住走廊", new Vector2(0, -22.5f), .105f, C("5C7565"));
            Planter(new Vector2(-3.4f, 29)); Planter(new Vector2(3.4f, 29));
            Planter(new Vector2(-3.5f, 7)); Planter(new Vector2(3.5f, 7));
            Planter(new Vector2(-3.5f, -6)); Planter(new Vector2(3.5f, -6));
            BuildPeople();
            map.rooms = rooms.ToArray(); map.personSlots = slots.ToArray();
            var cameraObject = new GameObject("Main Camera"); cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 38;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = C("D6E0D5"); camera.transform.position = new Vector3(0, 0, -20);
            camera.nearClipPlane = .1f; camera.farClipPlane = 100; map.mapCamera = camera;
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            File.WriteAllText(RootPath + "/Data/CharacterAssignments.json", JsonUtility.ToJson(new SlotManifest { slots = map.personSlots }, true));
            File.WriteAllText(RootPath + "/Data/RoomManifest.json", JsonUtility.ToJson(new RoomManifest { rooms = map.rooms }, true));
            AssetDatabase.Refresh();
            if (SceneView.lastActiveSceneView) { SceneView.lastActiveSceneView.in2DMode = true; SceneView.lastActiveSceneView.LookAt(Vector3.zero, Quaternion.identity, 42); }
            Debug.Log("NursingHome built: 12 single rooms, 6 double rooms, 24 beds, 6 new activity rooms.");
        }

        [Serializable] sealed class SlotManifest { public HomePersonSlot[] slots; }
        [Serializable] sealed class RoomManifest { public HomeRoom[] rooms; }
        static Transform Group(string name) { var t = new GameObject(name).transform; t.SetParent(root); return t; }

        static HomeRoom AddRoom(string id, string name, string kind, Rect r, bool doorAtTop, string description, int resident = -1)
        {
            var room = new HomeRoom { id = id, title = name, kind = kind, bounds = r, residentIndex = resident,
                door = new Vector2(r.center.x, doorAtTop ? r.yMax : r.yMin), servicePoint = r.center,
                bedsidePoint = new Vector2(r.xMin + 4.5f, r.yMin + 4), description = description };
            rooms.Add(room);
            Color fill = kind == "Resident" ? C("F0E3C8") : kind == "NightStaff" ? C("DFE6D6") : kind == "Bath" || kind == "Laundry" ? C("DAE7E4") : C("EBE8D8");
            Quad(id + " 地面", floors, r.center, r.size, fill, "Ground", 4);
            string floorKey=kind=="Resident"||kind=="NightStaff"||kind=="Lounge"?"resident_floor":kind=="Cinema"?"cinema_floor":kind=="Bath"||kind=="Laundry"?"bath_floor":"corridor_floor";
            if(art.TryGetValue(floorKey,out var newFloor))
            {
                if(kind=="Cinema")StretchedModule(id+" 地毯",floors,r.center,r.size,newFloor,"Ground",5);
                else TiledModule(id+" 新地面",floors,r.center,r.size,newFloor,"Ground",5,Color.white);
            }
            else if (kind == "Resident" || kind == "NightStaff" || kind == "Lounge")
            {
                var go = new GameObject(id + " 木纹"); go.transform.SetParent(floors); go.transform.position = r.center;
                var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = art["floor"]; sr.drawMode = SpriteDrawMode.Tiled; sr.size = r.size;
                sr.color = new Color(1, 1, 1, .19f); sr.sortingLayerName = "Ground"; sr.sortingOrder = 5;
            }
            else if(!art.ContainsKey(floorKey))for (float x = r.xMin + 2; x < r.xMax; x += 2)
                Quad("地砖缝", floors, new Vector2(x, r.center.y), new Vector2(.025f, r.height), new Color(.5f, .6f, .56f, .14f), "Ground", 6);
            WallSegment(id + " 西墙", new Vector2(r.xMin, r.center.y), new Vector2(.4f, r.height));
            WallSegment(id + " 东墙", new Vector2(r.xMax, r.center.y), new Vector2(.4f, r.height));
            float closedY = doorAtTop ? r.yMin : r.yMax;
            WallSegment(id + " 实墙", new Vector2(r.center.x, closedY), new Vector2(r.width, .4f));
            float half = (r.width - 2.4f) * .5f;
            WallSegment(id + " 门左", new Vector2(r.xMin + half * .5f, room.door.y), new Vector2(half, .4f));
            WallSegment(id + " 门右", new Vector2(r.xMax - half * .5f, room.door.y), new Vector2(half, .4f));
            Quad(id + " 门槛", floors, room.door, new Vector2(2.4f, .42f), kind == "Resident" ? Sage : C("B1A47E"), "Road", 10);
            // Open door leaf does not obstruct the 2.4-unit clear opening.
            if(art.ContainsKey("door_open"))Prop(id+" 开启的门扇","door_open",room.door+new Vector2(-1.22f,doorAtTop?-.6f:.6f),.65f,false,5010);
            else Quad(id + " 开启的门扇", furniture, room.door + new Vector2(-1.22f, doorAtTop ? -.6f : .6f), new Vector2(.12f, 1.15f), C("A38F70"), "World", 5010);
            if (kind == "Resident")
            {
                if(art.ContainsKey("window"))Prop(id+" 新窗","window",new Vector2(r.center.x,closedY),3.5f,false,5021);
                else
                {
                    Quad(id + " 窗框", furniture, new Vector2(r.center.x, closedY), new Vector2(3.5f, .49f), C("7C9A98"), "World", 5020);
                    Quad(id + " 窗玻璃", furniture, new Vector2(r.center.x, closedY + .04f), new Vector2(3.1f, .21f), C("C2E0E4"), "World", 5021);
                }
            }
            string label = kind == "Resident" ? id + "  居住房" : name;
            var labelPosition = new Vector2(r.center.x + (kind == "Resident" ? 1.4f : 3.1f), doorAtTop ? r.yMax - 1.05f : r.yMin + 1.05f);
            Quad(id + " 导视底牌", floors, labelPosition, new Vector2(kind == "Resident" ? 4.2f : 5.5f, .7f), C("F5F1E7"), "Road", 40);
            Label(label, labelPosition, kind == "Resident" ? .105f : .115f, C("264138"));
            return room;
        }

        static void BuildPeople()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>("Assets/Game/Resources/CharacterCatalog.asset");
            if (!catalog || catalog.looks == null || catalog.looks.Length != 33) throw new InvalidOperationException("Expected 11 character types x 3 skins.");
            int[] careTypes = { 4, 6, 10 }; // worker, nurse, doctor: three complete types = nine unique looks.
            var elders = catalog.looks.Where(x => !careTypes.Contains(x.characterIndex)).OrderBy(x => x.characterIndex).ThenBy(x => x.skinIndex).ToArray();
            var carers = catalog.looks.Where(x => careTypes.Contains(x.characterIndex)).OrderBy(x => x.characterIndex).ThenBy(x => x.skinIndex).ToArray();
            int resident=0;
            foreach(var r in rooms.Where(x=>x.kind=="Resident"))for(int bed=0;bed<r.capacity;bed++)
            {
                Vector2 p=r.bedPoints[bed];
                Person(elders[resident], p, "老人位置 " + (resident + 1).ToString("00"), "E"+(resident+1).ToString("00"));
                slots.Add(new HomePersonSlot { id = "E" + (resident + 1).ToString("00"), role = "Resident", roomId = r.id,bedId=r.id+"-B"+(bed+1),
                    characterIndex = elders[resident].characterIndex, skinIndex = elders[resident].skinIndex, position = p });
                resident++;
            }
            if(resident!=elders.Length)throw new InvalidOperationException("Residential capacity must match 24 residents.");
            for (int i = 0; i < carers.Length; i++)
            {
                Vector2 p = new Vector2(-3.1f + (i % 3) * 3.1f, -26.8f - (i / 3) * 2.1f);
                int level = 1 + i % 5;
                Person(carers[i], p, "护工名额 " + (i + 1) + " · Lv." + level, "C"+(i+1).ToString("00"));
                slots.Add(new HomePersonSlot { id = "C" + (i + 1).ToString("00"), role = "RecruitableCaregiver", roomId = "G01", level = level,
                    characterIndex = carers[i].characterIndex, skinIndex = carers[i].skinIndex, position = p });
            }
        }
        static void Person(CharacterLook look, Vector2 p, string name,string id)
        {
            if (!look.down) throw new InvalidOperationException("Missing character sprite: " + name);
            var go = new GameObject(name); go.transform.SetParent(people); go.transform.position = p;
            var frames=CareHomeVisuals.Frames(id);
            var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = frames!=null?frames[0]:look.down; sr.sortingLayerName = "World"; sr.sortingOrder = 3000;
            go.transform.localScale = frames!=null?Vector3.one:Vector3.one * (1.65f / look.down.bounds.size.y);
        }
    }
}
