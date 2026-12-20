using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BattleCity.Editor
{
    [InitializeOnLoad]
    public static class CityDemoBuilder
    {
        public const string ScenePath = "Assets/Game/Scenes/CityDemo.unity";
        const string Root = "Assets/Game/";
        const string Atlas = Root + "Art/CityPixels.png";
        static CityDemoSettings settings;
        static Dictionary<string, Sprite> sprites;
        static Dictionary<string, Transform> groups;
        static Sprite white;
        static float S => settings.layoutScale;
        static CityDemoBuilder() { EditorApplication.delayCall += FirstBuild; }
        static void FirstBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || File.Exists(ScenePath)) return;
            // Never replace unsaved user work. The menu remains available.
            if (SceneManager.GetActiveScene().isDirty) return;
            Build();
        }

        [MenuItem("Battle City/Build Demo Scene")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            foreach (string folder in new[]{"Scenes","Prefabs","Scripts","Art","Data","Documentation"}) Directory.CreateDirectory(Root+folder);
            settings = AssetDatabase.LoadAssetAtPath<CityDemoSettings>(Root+"Data/CityDemoSettings.asset");
            if (!settings) { settings=ScriptableObject.CreateInstance<CityDemoSettings>(); AssetDatabase.CreateAsset(settings,Root+"Data/CityDemoSettings.asset"); }
            SetupLayers(); PrepareArt();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("CITY DEMO — compact encounter district");
            groups = new Dictionary<string, Transform>();
            foreach (string name in new[]{"Ground","Road","Buildings","Props","Collision","Interactables","Characters","Foreground"})
            { var go=new GameObject(name); go.transform.SetParent(root.transform); groups[name]=go.transform; }
            Ground(); Roads(); Buildings(); Props(); Boundaries(); PlayerAndCamera();
            EditorSceneManager.SaveScene(scene,ScenePath);
            var others=EditorBuildSettings.scenes.Where(s=>s.path!=ScenePath).ToList();
            others.Insert(0,new EditorBuildSettingsScene(ScenePath,true)); EditorBuildSettings.scenes=others.ToArray();
            AssetDatabase.SaveAssets();
            Validate(); EditorApplication.delayCall += Capture;
            Selection.activeObject=root;
            if (SceneView.lastActiveSceneView) { SceneView.lastActiveSceneView.in2DMode=true; SceneView.lastActiveSceneView.LookAt(new Vector3(0,0,0),Quaternion.identity,60); }
            Debug.Log("City Demo ready. Open Assets/Game/Scenes/CityDemo.unity and press Play. WASD / arrows. Settings in Assets/Game/Data.");
        }
        static void SetupLayers()
        {
            var manager=new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers=manager.FindProperty("layers");
            foreach (var pair in new[]{(8,"CityObstacle"),(9,"CityPlayer"),(10,"CityEntrance")}) layers.GetArrayElementAtIndex(pair.Item1).stringValue=pair.Item2;
            var sorting=manager.FindProperty("m_SortingLayers");
            foreach (string name in new[]{"Ground","Road","World","Foreground"})
            {
                bool found=false; for(int i=0;i<sorting.arraySize;i++) if(sorting.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue==name) found=true;
                if(found) continue;
                int index=sorting.arraySize; sorting.InsertArrayElementAtIndex(index); var item=sorting.GetArrayElementAtIndex(index);
                item.FindPropertyRelative("name").stringValue=name; item.FindPropertyRelative("uniqueID").intValue=21000+index; item.FindPropertyRelative("locked").boolValue=false;
            }
            manager.ApplyModifiedProperties();
        }
        static SpriteRect Slice(string name,int x,int top,int w,int h)
        { return new SpriteRect { name=name,rect=new Rect(x,1024-top-h,w,h),alignment=SpriteAlignment.Custom,pivot=new Vector2(.5f,0),spriteID=GUID.Generate() }; }
        static void PrepareArt()
        {
            // Only the working copy is sliced; third-party PNG and .meta files are untouched.
            if(!File.Exists(Atlas)) File.Copy("Assets/CP_V1.1.0_nyknck/CP_V1.1.0_nyknck/CP_V1.0.4_nyknck/CP_V1.0.4.png",Atlas);
            AssetDatabase.ImportAsset(Atlas,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(Atlas);
            importer.textureType=TextureImporterType.Sprite; importer.spriteImportMode=SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit=8; importer.filterMode=FilterMode.Point; importer.mipmapEnabled=false;
            importer.textureCompression=TextureImporterCompression.Uncompressed; importer.maxTextureSize=2048;
            importer.SaveAndReimport();
            var factory=new SpriteDataProviderFactories(); factory.Init();
            var provider=factory.GetSpriteEditorDataProviderFromObject(importer); provider.InitSpriteEditorDataProvider();
            var oldRects=provider.GetSpriteRects().ToDictionary(r=>r.name);
            var slices=new[]{
                Slice("TowerRed",32,32,48,96),Slice("TowerBlue",112,32,48,96),Slice("TowerGrey",192,32,48,96),Slice("Office",272,32,80,96),
                Slice("Restaurant",16,176,64,48),Slice("Shop",112,176,48,48),Slice("Arcade",192,170,64,54),Slice("Home",288,176,48,48),
                Slice("Market",16,278,64,50),Slice("Cafe",112,278,48,50),Slice("Net",208,272,32,64),Slice("NarrowOffice",288,272,48,96),
                Slice("Truck",16,384,64,32),Slice("CarRed",128,384,48,32),Slice("Bus",16,448,64,32),Slice("CarBlue",128,448,48,32),
                Slice("Tree",384,512,16,32),Slice("TreeTall",416,512,16,32),Slice("Lamp",384,416,16,32),Slice("LampRound",464,416,16,32),
                Slice("Bin",400,160,16,16),Slice("Bench",400,48,32,16)
            };
            foreach(var slice in slices) if(oldRects.TryGetValue(slice.name,out var old)) slice.spriteID=old.spriteID;
            provider.SetSpriteRects(slices);
            provider.GetDataProvider<ISpriteNameFileIdDataProvider>().SetNameFileIdPairs(slices.Select(r=>new SpriteNameFileIdPair(r.name,r.spriteID)));
            provider.Apply();
            importer.SaveAndReimport();
            sprites=AssetDatabase.LoadAllAssetsAtPath(Atlas).OfType<Sprite>().ToDictionary(s=>s.name);
            string path=Root+"Art/White.png";
            if(!File.Exists(path)) { var t=new Texture2D(4,4); t.SetPixels(Enumerable.Repeat(Color.white,16).ToArray()); t.Apply(); File.WriteAllBytes(path,t.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(t); }
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var wi=(TextureImporter)AssetImporter.GetAtPath(path); wi.textureType=TextureImporterType.Sprite; wi.spritePixelsPerUnit=4; wi.filterMode=FilterMode.Point; wi.textureCompression=TextureImporterCompression.Uncompressed; wi.SaveAndReimport();
            white=AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
        static Color Hex(string value) { ColorUtility.TryParseHtmlString("#"+value,out var c); return c; }
        static GameObject Rect(string name,string group,Vector2 center,Vector2 size,string color,string layer,int order=0)
        {
            var go=new GameObject(name); go.transform.SetParent(groups[group]); go.transform.position=center*S; go.transform.localScale=new Vector3(size.x*S,size.y*S,1);
            var r=go.AddComponent<SpriteRenderer>(); r.sprite=white; r.color=Hex(color); r.sortingLayerName=layer; r.sortingOrder=order; return go;
        }
        static void Label(string text,Vector2 point,float size,string group="Road",int order=8)
        {
            var go=new GameObject(text); go.transform.SetParent(groups[group]); go.transform.position=point*S;
            var tm=go.AddComponent<TextMesh>(); tm.text=text; tm.fontSize=64; tm.characterSize=size*S; tm.anchor=TextAnchor.MiddleCenter; tm.color=Hex("D9D4BE");
            tm.GetComponent<MeshRenderer>().sortingLayerName=group=="Road"?"Road":"World"; tm.GetComponent<MeshRenderer>().sortingOrder=order;
        }
        static void Ground()
        {
            Rect("District base","Ground",Vector2.zero,settings.mapSize,"58615F","Ground");
            // Subtle pavement joints, not a road grid.
            for(float x=-54;x<56;x+=3) Rect("Pavement joint","Ground",new Vector2(x,0),new Vector2(.025f,80),"535B5A","Ground",1);
            for(float y=-39;y<40;y+=3) Rect("Pavement joint","Ground",new Vector2(0,y),new Vector2(112,.025f),"535B5A","Ground",1);
            Rect("Campus lawn","Ground",new Vector2(42,26),new Vector2(25,23),"405F50","Ground",2);
            Rect("Freight concrete","Ground",new Vector2(42,-25),new Vector2(24,24),"66665E","Ground",2);
            Rect("Residential garden","Ground",new Vector2(-43,-26),new Vector2(21,25),"4B6557","Ground",2);
        }
        static void Segment(string name,Vector2 a,Vector2 b,float width,bool main)
        {
            Vector2 delta=b-a; float length=delta.magnitude;
            var go=Rect(name,"Road",(a+b)*.5f,new Vector2(length+width,width),main?"343C49":"74766F","Road",main?2:0);
            go.transform.rotation=Quaternion.Euler(0,0,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
            if(!main) return;
            for(float d=1.5f;d<length-1;d+=4)
            {
                Vector2 p=a+delta.normalized*d;
                var stripe=Rect("Broken lane marking","Road",p,new Vector2(1.35f,.10f),"C5BCA0","Road",3);
                stripe.transform.rotation=go.transform.rotation;
            }
        }
        static void Plaza(string name,Vector2 center,Vector2 size,string color)
        {
            Rect(name,"Road",center,size,color,"Road",1);
            for(float x=-size.x/2+1;x<size.x/2;x+=2) Rect("Plaza inlay","Road",center+new Vector2(x,0),new Vector2(.06f,size.y-1),"9B9888","Road",2);
        }
        static void Roads()
        {
            float w=settings.mainRoadWidth, a=settings.alleyWidth;
            // Bent east-west spine. The offset junction conceals the far end.
            Segment("Market Street west",new Vector2(-53,-9),new Vector2(5,-9),w,true);
            Segment("Market Street turn",new Vector2(5,-9),new Vector2(13,0),w,true);
            Segment("Market Street east",new Vector2(13,0),new Vector2(53,0),w,true);
            Segment("Station Avenue south",new Vector2(-23,-36),new Vector2(-23,11),w,true);
            Segment("Station Avenue bend",new Vector2(-23,11),new Vector2(-17,19),w,true);
            Segment("Station Avenue north",new Vector2(-17,19),new Vector2(-17,36),w,true);
            Segment("East Link south",new Vector2(31,-36),new Vector2(31,10),w,true);
            Segment("East Link bend",new Vector2(31,10),new Vector2(26,18),w,true);
            Segment("East Link north",new Vector2(26,18),new Vector2(26,36),w,true);
            Segment("North connecting lane",new Vector2(-50,22),new Vector2(50,22),4,false);
            Segment("South connecting lane",new Vector2(-51,-27),new Vector2(50,-27),4,false);
            Segment("West escape passage",new Vector2(-36,-34),new Vector2(-36,31),a,false);
            Segment("Central escape passage",new Vector2(0,-34),new Vector2(0,31),a,false);
            Segment("Backstreet arcade",new Vector2(-49,6),new Vector2(17,6),a,false);
            Segment("Freight back lane",new Vector2(45,-34),new Vector2(45,12),a,false);
            Segment("Canal passage",new Vector2(-14,-18),new Vector2(48,-18),a,false);
            Plaza("Market Square • 4-person arena",new Vector2(-5,-7),new Vector2(16,14),"8A8475");
            Plaza("Campus Court • 3-person arena",new Vector2(39,14),new Vector2(17,12),"90988C");
            Plaza("Freight Yard • 4-person arena",new Vector2(39,-24),new Vector2(14,13),"827D6C");
            Label("MARKET ST.",new Vector2(-40,-9),.20f); Label("EAST LINK",new Vector2(41,0),.20f);
            Label("STATION",new Vector2(-16,25),.18f); Label("MARKET SQUARE",new Vector2(-5,-11),.17f);
            Label("CAMPUS COURT",new Vector2(39,11),.17f); Label("FREIGHT YARD",new Vector2(39,-25),.17f);
            // Crosswalks at encounter nodes, leave road junction centers legible.
            foreach(var c in new[]{new Vector2(-29,-9),new Vector2(22,0),new Vector2(31,-14)})
                for(int i=-2;i<=2;i++) Rect("Crosswalk","Road",c+new Vector2(0,i*.85f),new Vector2(1.8f,.4f),"C7C7B5","Road",5);
        }
        static GameObject Art(string name,string key,Vector2 feet,float width,string group)
        {
            var go=new GameObject(name); go.transform.SetParent(groups[group]); go.transform.position=feet*S;
            var sr=go.AddComponent<SpriteRenderer>(); sr.sprite=sprites[key]; float scale=width/sr.sprite.bounds.size.x*S; go.transform.localScale=Vector3.one*scale;
            go.AddComponent<SortingGroup>(); go.AddComponent<CityDepthSort>(); return go;
        }
        static void Obstacle(string name,Vector2 feet,Vector2 size)
        {
            var go=new GameObject(name+" footprint"); go.transform.SetParent(groups["Collision"]); go.transform.position=feet*S; go.layer=8;
            var box=go.AddComponent<BoxCollider2D>(); box.size=size*S; box.offset=new Vector2(0,size.y*.5f*S);
        }
        static void Building(string name,string key,float x,float y,float width,CityLocation? function=null)
        {
            Vector2 feet=new Vector2(x,y); float depth=3.4f;
            Rect(name+" sidewalk","Ground",feet+new Vector2(0,2.6f),new Vector2(width+1.2f,7.2f),"83867E","Ground",3);
            Rect(name+" shadow","Ground",feet+new Vector2(.6f,1.6f),new Vector2(width+1,4.6f),"3D4749","Ground",4);
            var go=Art(name,key,feet,width,"Buildings"); Obstacle(name,feet,new Vector2(width*.92f,depth));
            if(function.HasValue)
            {
                var entry=new GameObject("Entrance • "+name); entry.transform.SetParent(groups["Interactables"]); entry.transform.position=(feet+Vector2.down*.9f)*S; entry.layer=10;
                var box=entry.AddComponent<BoxCollider2D>(); box.isTrigger=true; box.size=new Vector2(2,1.2f)*S;
                var component=entry.AddComponent<CityEntrance>(); component.location=function.Value; component.displayName=name;
                Rect("Entrance threshold • "+name,"Road",feet+Vector2.down*.7f,new Vector2(1.8f,.24f),"E5CD88","Road",7);
                Label(name,feet+new Vector2(0,-1.9f),.14f);
            }
        }
        static void Buildings()
        {
            Building("01 HOME","Home",-44,-23,7,CityLocation.Home);
            Building("02 WORK / OFFICE","Office",-43,25,10,CityLocation.Work);
            Building("03 SUPPLY STORE","Shop",-9,1,7,CityLocation.Shop);
            Building("04 RESTAURANT","Restaurant",18,5,9,CityLocation.Restaurant);
            Building("05 ARCADE","Arcade",-44,10,9,CityLocation.Entertainment);
            Building("06 BLACK DOCK","Office",40,-15,9,CityLocation.Danger);
            Building("07 CAMPUS","Office",39,25,11,CityLocation.Campus);
            Building("08 INTERNET CAFE","Net",8,-23,5,CityLocation.InternetCafe);
            // Irregular clusters and gaps, never long continuous walls.
            Building("Garden apartments","TowerRed",-51,-36,6); Building("Garden corner shop","Cafe",-41,-36,6);
            Building("South tenement","TowerGrey",-29,-36,5); Building("South kiosk","Home",-15,-36,6);
            Building("South market","Market",-7,-36,7); Building("South studio","Home",7,-36,7);
            Building("South offices","NarrowOffice",20,-36,6); Building("Freight garage","Home",39,-36,7); Building("Depot annex","Cafe",51,-36,6);
            Building("West housing","Home",-51,-5,6); Building("West grocery","Market",-42,-5,7);
            Building("Station south housing","TowerBlue",-30,-23,5); Building("Station courtyard","Home",-14,-23,7);
            Building("Central apartment","Home",-6,-23,6); Building("South service shop","Shop",20,-15,7);
            Building("Dock office","TowerGrey",51,-15,6);
            Building("Station corner","Home",-29,-5,5); Building("Station records","Cafe",-16,9,6);
            Building("Arcade side building","Home",-30,10,5); Building("West annex","NarrowOffice",-52,10,5);
            Building("Gallery","Market",-7,10,8); Building("Central clinic","TowerBlue",7,11,6);
            Building("East service kiosk","Shop",39,4,6); Building("East apartment","TowerRed",51,4,6);
            Building("Office annex","TowerGrey",-29,25,6); Building("North studios","Home",-8,25,7);
            Building("North convenience","Market",4,25,8); Building("Campus library","TowerGrey",17,25,6);
            Building("Northwest skyline","Home",-50,32,7); Building("Station skyline","Home",-29,32,7);
            Building("North apartments","Home",-7,32,7); Building("Northeast skyline","Home",13,32,7);
            Building("Campus east wing","Home",51,27,6);
        }
        static void Prop(string key,float x,float y,float width,bool solid=false)
        {
            Art(key,key,new Vector2(x,y),width,"Props");
            if(solid) Obstacle(key,new Vector2(x,y),new Vector2(width*.75f,.65f));
        }
        static void Props()
        {
            foreach(var p in new[]{new Vector2(-50,-30),new Vector2(-40,-30),new Vector2(-50,-17),new Vector2(34,21),new Vector2(46,21),new Vector2(51,16),new Vector2(34,32),new Vector2(46,34),new Vector2(-12,19)}) Prop("Tree",p.x,p.y,2,true);
            foreach(var p in new[]{new Vector2(-33,-5),new Vector2(-18,-13),new Vector2(3,-13),new Vector2(14,-4),new Vector2(28,4),new Vector2(48,-4),new Vector2(-20,20),new Vector2(28,-29)}) Prop("Lamp",p.x,p.y,1.1f);
            Prop("CarBlue",-42,-12,3.8f,true); Prop("CarRed",18,-3,3.8f,true);
            Prop("Truck",48,-21,5,true); Prop("Bus",-20,29,5,true);
            Prop("Bench",34,17,2.5f); Prop("Bench",47,17,2.5f); Prop("Bin",43,-12,1);
            // Recognizable plaza monument, peripheral so the arena stays open.
            Rect("Clock monument base","Road",new Vector2(-10,-3),new Vector2(1.6f,1.6f),"596973","Road",5);
            Prop("LampRound",-10,-3,1.6f,true);
        }
        static void Boundaries()
        {
            Vector2 half=settings.mapSize*.5f;
            Obstacle("North boundary",new Vector2(0,half.y),new Vector2(settings.mapSize.x+4,2));
            Obstacle("South boundary",new Vector2(0,-half.y-2),new Vector2(settings.mapSize.x+4,2));
            Obstacle("West boundary",new Vector2(-half.x-1,-half.y),new Vector2(2,settings.mapSize.y));
            Obstacle("East boundary",new Vector2(half.x+1,-half.y),new Vector2(2,settings.mapSize.y));
            Rect("North retaining wall","Ground",new Vector2(0,39.5f),new Vector2(112,1),"26333E","Ground",5);
            Rect("South retaining wall","Ground",new Vector2(0,-39.5f),new Vector2(112,1),"26333E","Ground",5);
        }
        static void PlayerAndCamera()
        {
            var player=new GameObject("Player"); player.transform.SetParent(groups["Characters"]); player.transform.position=new Vector3(-44,-25,0)*S; player.layer=9; player.tag="Player";
            var body=player.AddComponent<Rigidbody2D>(); body.gravityScale=0; body.constraints=RigidbodyConstraints2D.FreezeRotation; body.interpolation=RigidbodyInterpolation2D.Interpolate; body.collisionDetectionMode=CollisionDetectionMode2D.Continuous;
            var circle=player.AddComponent<CircleCollider2D>(); circle.radius=.28f;
            string matPath=Root+"Data/PlayerFriction.physicsMaterial2D";
            var friction=AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(matPath);
            if(!friction) { friction=new PhysicsMaterial2D("Player friction"){friction=0,bounciness=0}; AssetDatabase.CreateAsset(friction,matPath); }
            circle.sharedMaterial=friction;
            player.AddComponent<SortingGroup>(); player.AddComponent<CityDepthSort>();
            var visual=new GameObject("Placeholder person").transform; visual.SetParent(player.transform,false);
            PersonPart(visual,"Shadow",new Vector2(0,0),new Vector2(.65f,.18f),"273443",0);
            PersonPart(visual,"Left boot",new Vector2(-.15f,.14f),new Vector2(.19f,.27f),"1B2331",1);
            PersonPart(visual,"Right boot",new Vector2(.15f,.14f),new Vector2(.19f,.27f),"1B2331",1);
            PersonPart(visual,"Coat",new Vector2(0,.50f),new Vector2(.60f,.55f),"E4D9B7",2);
            PersonPart(visual,"Face",new Vector2(0,.89f),new Vector2(.38f,.34f),"D8A578",3);
            PersonPart(visual,"Hair",new Vector2(0,1.06f),new Vector2(.44f,.16f),"292637",4);
            var controller=player.AddComponent<CityPlayer>(); controller.settings=settings; controller.visual=visual;
            PrefabUtility.SaveAsPrefabAssetAndConnect(player,Root+"Prefabs/Player.prefab",InteractionMode.AutomatedAction);
            var cam=new GameObject("Main Camera"); cam.tag="MainCamera"; var camera=cam.AddComponent<Camera>(); camera.orthographic=true; camera.orthographicSize=settings.cameraSize; camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Hex("28323F");
            cam.AddComponent<AudioListener>(); var follow=cam.AddComponent<CityCamera>(); follow.settings=settings; follow.target=player.transform; follow.Snap();
            var sight=new GameObject("Building corner sight veil"); sight.transform.SetParent(groups["Foreground"]); var vision=sight.AddComponent<CitySight>(); vision.settings=settings; vision.target=player.transform;
        }
        static void PersonPart(Transform parent,string name,Vector2 center,Vector2 size,string color,int order)
        {
            var go=new GameObject(name); go.transform.SetParent(parent,false); go.transform.localPosition=center; go.transform.localScale=new Vector3(size.x,size.y,1);
            var r=go.AddComponent<SpriteRenderer>(); r.sprite=white; r.color=Hex(color); r.sortingOrder=order;
        }

        [MenuItem("Battle City/Validate Scene")]
        public static void Validate()
        {
            var entrances=UnityEngine.Object.FindObjectsOfType<CityEntrance>();
            var player=UnityEngine.Object.FindObjectOfType<CityPlayer>();
            if(!player || entrances.Length!=8) throw new Exception("Expected one player and eight entrances.");
            settings=player.settings; Physics2D.SyncTransforms();
            // Flood fill with the actual player radius against physical colliders.
            float step=.5f*S; Vector2 half=settings.WorldSize*.5f;
            int nx=Mathf.RoundToInt(half.x*2/step),ny=Mathf.RoundToInt(half.y*2/step);
            var seen=new bool[nx,ny]; var queue=new Queue<Vector2Int>();
            Func<Vector2,Vector2Int> cell=p=>new Vector2Int(Mathf.Clamp(Mathf.RoundToInt((p.x+half.x)/step),0,nx-1),Mathf.Clamp(Mathf.RoundToInt((p.y+half.y)/step),0,ny-1));
            Func<Vector2Int,Vector2> point=c=>new Vector2(c.x*step-half.x,c.y*step-half.y);
            var start=cell(player.transform.position); queue.Enqueue(start); seen[start.x,start.y]=true; int reachable=0;
            var dirs=new[]{Vector2Int.left,Vector2Int.right,Vector2Int.up,Vector2Int.down};
            while(queue.Count>0)
            {
                var c=queue.Dequeue(); reachable++;
                foreach(var d in dirs) {var n=c+d; if(n.x<0||n.y<0||n.x>=nx||n.y>=ny||seen[n.x,n.y]) continue; if(Physics2D.OverlapCircle(point(n),.32f,1<<8)) continue; seen[n.x,n.y]=true; queue.Enqueue(n);}
            }
            var lines=new List<string>{"CITY DEMO — EDITOR VALIDATION",DateTime.Now.ToString("s"),"Connected cells: "+reachable};
            foreach(var e in entrances)
            {
                var c=cell(e.transform.position); bool ok=seen[c.x,c.y]; lines.Add(e.location+": "+(ok?"reachable":"BLOCKED"));
                if(!ok) throw new Exception("Unreachable entrance: "+e.name);
            }
            lines.Add("Three arenas, three bent main roads and five cross/back lanes; collision flood fill uses 0.32 radius.");
            lines.Add("Nominal east-west path is ~114 units / "+settings.moveSpeed+" speed. Actual play-mode test is recorded separately.");
            File.WriteAllLines(Root+"Documentation/Validation.txt",lines);
            Debug.Log(string.Join("\n",lines));
        }
        [MenuItem("Battle City/Capture Preview")]
        public static void Capture()
        {
            Directory.CreateDirectory("Temp/CityDemo"); var camera=Camera.main; if(!camera) return;
            settings=UnityEngine.Object.FindObjectOfType<CityPlayer>().settings;
            Vector3 position=camera.transform.position; float size=camera.orthographicSize;
            Render(camera,"Temp/CityDemo/player-view.png",1280,720);
            var sight=UnityEngine.Object.FindObjectOfType<CitySight>();
            var veil=sight?sight.GetComponent<MeshRenderer>():null;
            bool wasVisible=veil && veil.enabled;
            if(veil) veil.enabled=false;
            camera.transform.position=new Vector3(0,0,-10); camera.orthographicSize=42*settings.layoutScale;
            Render(camera,"Temp/CityDemo/overview.png",1600,1200);
            if(veil) veil.enabled=wasVisible;
            camera.transform.position=position; camera.orthographicSize=size; camera.ResetAspect();
        }
        static void Render(Camera camera,string path,int width,int height)
        {
            SortingGroup.UpdateAllSortingGroups();
            var target=RenderTexture.GetTemporary(width,height,24); var old=RenderTexture.active;
            camera.targetTexture=target; camera.aspect=(float)width/height; camera.Render(); RenderTexture.active=target;
            var image=new Texture2D(width,height,TextureFormat.RGB24,false); image.ReadPixels(new Rect(0,0,width,height),0,0); image.Apply(); File.WriteAllBytes(path,image.EncodeToPNG());
            camera.targetTexture=null; RenderTexture.active=old; RenderTexture.ReleaseTemporary(target); UnityEngine.Object.DestroyImmediate(image);
        }
    }
}
