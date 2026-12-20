using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace CareHome.Editor
{
    public static partial class NursingHomeBuilder
    {
        struct Cut
        {
            public string name; public int x, y, w, h;
            public Cut(string n, int x, int y, int w, int h) { name = n; this.x = x; this.y = y; this.w = w; this.h = h; }
        }
        static void PrepareSprites()
        {
            art.Clear();
            PrepareAtlas("wall", new[] { new Cut("floor", 0, 0, 32, 32), new Cut("chair", 32, 128, 32, 32), new Cut("cupboard", 0, 160, 32, 32) });
            PrepareAtlas("bedroom", new[] { new Cut("sofa", 65, 0, 63, 33), new Cut("armchair", 0, 0, 32, 34), new Cut("table", 69, 104, 56, 24), new Cut("books", 33, 97, 31, 33), new Cut("cabinet", 0, 74, 31, 21) });
            PrepareAtlas("kitchen", new[] { new Cut("fridge", 0, 0, 31, 34), new Cut("sink", 0, 42, 31, 23), new Cut("stove", 32, 72, 31, 25) });
            PrepareAtlas("bathroom", new[] { new Cut("toilet", 0, 0, 31, 33), new Cut("basin", 0, 68, 31, 28), new Cut("washer", 96, 104, 32, 27) });
            foreach(var key in new[]{"chair","cupboard","sofa","armchair","table","books","cabinet","fridge","sink","stove","toilet","basin","washer","bed","staff_bed","nurse_desk","shower","bath_tub","planter","call_button","device_sensor","device_terminal","resident_floor","corridor_floor","cinema_floor","bath_floor","wall_segment","wall_vertical","door_open","window"})
            {
                string path=RootPath+"/Resources/CareHomeArt/Props/"+key+".png";
                if(File.Exists(path))PrepareNewProp(path,key);
            }
            string whitePath = RootPath + "/Art/Solid.png";
            if (!File.Exists(whitePath))
            {
                var t = new Texture2D(4, 4); t.SetPixels(Enumerable.Repeat(Color.white, 16).ToArray()); t.Apply();
                File.WriteAllBytes(whitePath, t.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(t);
            }
            AssetDatabase.ImportAsset(whitePath, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(whitePath); ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single; ti.spritePixelsPerUnit = 4; ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed; ti.mipmapEnabled = false; ti.SaveAndReimport();
            white = AssetDatabase.LoadAssetAtPath<Sprite>(whitePath);
        }

        static void PrepareAtlas(string sheet, Cut[] cuts)
        {
            string source = "Assets/Game/Resources/UI/Furniture/furniture_" + sheet + ".png";
            string path = RootPath + "/Art/" + sheet + ".png";
            if (!File.Exists(source)) throw new FileNotFoundException("Missing source furniture atlas", source);
            if (!File.Exists(path)) File.Copy(source, path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = 32; importer.filterMode = FilterMode.Point; importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            var factory = new SpriteDataProviderFactories(); factory.Init();
            var provider = factory.GetSpriteEditorDataProviderFromObject(importer); provider.InitSpriteEditorDataProvider();
            var previous = provider.GetSpriteRects().ToDictionary(x => x.name);
            var sourceTexture = new Texture2D(2, 2); sourceTexture.LoadImage(File.ReadAllBytes(path));
            int height = sourceTexture.height;
            var slices = new List<SpriteRect>();
            foreach (var c in cuts)
            {
                if (c.x + c.w > sourceTexture.width || c.y + c.h > sourceTexture.height) throw new InvalidOperationException("Atlas slice outside image: " + c.name);
                var rect = new Rect(c.x, height - c.y - c.h, c.w, c.h);
                if (c.name != "floor")
                {
                    int minX = c.w, minY = c.h, maxX = -1, maxY = -1;
                    for (int y = 0; y < c.h; y++) for (int x = 0; x < c.w; x++)
                        if (sourceTexture.GetPixel(c.x + x, (int)rect.y + y).a > .02f)
                        { minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y); }
                    if (maxX >= minX) rect = new Rect(rect.x + minX, rect.y + minY, maxX - minX + 1, maxY - minY + 1);
                }
                slices.Add(new SpriteRect { name = c.name, rect = rect, alignment = SpriteAlignment.Center, pivot = new Vector2(.5f, .5f),
                    spriteID = previous.TryGetValue(c.name, out var old) ? old.spriteID : GUID.Generate() });
            }
            UnityEngine.Object.DestroyImmediate(sourceTexture);
            provider.SetSpriteRects(slices.ToArray());
            provider.GetDataProvider<ISpriteNameFileIdDataProvider>().SetNameFileIdPairs(slices.Select(x => new SpriteNameFileIdPair(x.name, x.spriteID)));
            provider.Apply(); importer.SaveAndReimport();
            foreach (var s in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>()) art[s.name] = s;
        }

        static void PrepareNewProp(string path,string key)
        {
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=TextureImporterType.Sprite;importer.spriteImportMode=SpriteImportMode.Multiple;
            bool floor=key=="resident_floor"||key=="corridor_floor"||key=="cinema_floor"||key=="bath_floor";
            importer.spritePixelsPerUnit=floor?128:64;importer.filterMode=FilterMode.Bilinear;
            importer.textureCompression=TextureImporterCompression.Uncompressed;importer.mipmapEnabled=false;
            importer.alphaIsTransparency=!floor;importer.maxTextureSize=floor?1024:512;
            // Tiled floor and wall renderers require the full rectangle mesh. Tight meshes
            // produce visible seams and a warning for every placed room segment.
            var textureSettings=new TextureImporterSettings();
            importer.ReadTextureSettings(textureSettings);
            textureSettings.spriteMeshType=SpriteMeshType.FullRect;
            importer.SetTextureSettings(textureSettings);
            importer.SaveAndReimport();
            var texture=new Texture2D(2,2);texture.LoadImage(File.ReadAllBytes(path));
            var pixels=texture.GetPixels32();int minX=texture.width,minY=texture.height,maxX=-1,maxY=-1;
            for(int y=0;y<texture.height;y++)for(int x=0;x<texture.width;x++)if(floor||pixels[y*texture.width+x].a>24)
            {minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);}
            if(maxX<minX)throw new InvalidDataException("Empty prop art: "+path);
            var factory=new SpriteDataProviderFactories();factory.Init();
            var provider=factory.GetSpriteEditorDataProviderFromObject(importer);provider.InitSpriteEditorDataProvider();
            var old=provider.GetSpriteRects().FirstOrDefault();
            var rect=new SpriteRect{name=key,rect=new Rect(minX,minY,maxX-minX+1,maxY-minY+1),alignment=SpriteAlignment.Center,
                pivot=new Vector2(.5f,.5f),spriteID=old!=null?old.spriteID:GUID.Generate()};
            provider.SetSpriteRects(new[]{rect});
            provider.GetDataProvider<ISpriteNameFileIdDataProvider>().SetNameFileIdPairs(new[]{new SpriteNameFileIdPair(key,rect.spriteID)});
            provider.Apply();importer.SaveAndReimport();
            art[key]=AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().First(x=>x.name==key);
            UnityEngine.Object.DestroyImmediate(texture);
        }

        static GameObject Quad(string name, Transform parent, Vector2 p, Vector2 size, Color color, string layer, int order)
        {
            var go = new GameObject(name); go.transform.SetParent(parent); go.transform.position = p;
            go.transform.localScale = new Vector3(size.x / white.bounds.size.x, size.y / white.bounds.size.y, 1);
            var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = white; sr.color = color; sr.sortingLayerName = layer; sr.sortingOrder = order;
            return go;
        }
        static GameObject TiledModule(string name,Transform parent,Vector2 p,Vector2 size,Sprite sprite,string layer,int order,Color tint)
        {
            var go=new GameObject(name);go.transform.SetParent(parent);go.transform.position=p;
            var sr=go.AddComponent<SpriteRenderer>();sr.sprite=sprite;sr.drawMode=SpriteDrawMode.Tiled;sr.size=size;
            sr.color=tint;sr.sortingLayerName=layer;sr.sortingOrder=order;return go;
        }
        static GameObject StretchedModule(string name,Transform parent,Vector2 p,Vector2 size,Sprite sprite,string layer,int order)
        {
            var go=new GameObject(name);go.transform.SetParent(parent);go.transform.position=p;
            go.transform.localScale=new Vector3(size.x/sprite.bounds.size.x,size.y/sprite.bounds.size.y,1);
            var sr=go.AddComponent<SpriteRenderer>();sr.sprite=sprite;
            sr.sortingLayerName=layer;sr.sortingOrder=order;return go;
        }
        static void Solid(string name, Vector2 p, Vector2 size)
        {
            var go = new GameObject(name); go.transform.SetParent(walls); go.transform.position = p; go.layer = 8;
            go.AddComponent<BoxCollider2D>().size = size;
        }
        static void WallSegment(string name, Vector2 p, Vector2 size)
        {
            Quad(name + " 投影", walls, p + new Vector2(.12f, -.18f), size + new Vector2(.17f, .15f), new Color(.2f, .29f, .23f, .18f), "Road", 20);
            string key=size.x<size.y?"wall_vertical":"wall_segment";
            if(art.TryGetValue(key,out var wall))TiledModule(name+" 新墙体",walls,p,size,wall,"World",5001,Color.white);
            else
            {
                Quad(name + " 轮廓", walls, p, size + new Vector2(.07f, .07f), C("7B8A80"), "World", 5000);
                Quad(name + " 墙顶", walls, p + new Vector2(0, .05f), size, C("FCFAE9"), "World", 5001);
            }
            Solid(name + " 碰撞", p, size);
        }
        static void Label(string text, Vector2 p, float size, Color color)
        {
            var go = new GameObject(text); go.transform.SetParent(labels); go.transform.position = p;
            var tm = go.AddComponent<TextMesh>(); tm.font = font; tm.text = text; tm.fontSize = 64; tm.characterSize = size;
            tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = color;
            var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = font.material;
            renderer.sortingLayerName = "Foreground"; renderer.sortingOrder = 100;
        }
        static GameObject Prop(string name, string key, Vector2 p, float width, bool block = true,int order=2000)
        {
            var s = art[key]; var go = new GameObject(name); go.transform.SetParent(furniture); go.transform.position = p;
            var child = new GameObject("图像"); child.transform.SetParent(go.transform, false);
            var sr = child.AddComponent<SpriteRenderer>(); sr.sprite = s; sr.sortingLayerName = "World"; sr.sortingOrder = order;
            float scale = width / s.bounds.size.x; child.transform.localScale = Vector3.one * scale;
            float height = s.bounds.size.y * scale;
            if (block)
            {
                go.layer = 8; var col = go.AddComponent<BoxCollider2D>();
                col.size = new Vector2(width * .8f, Mathf.Min(1.1f, height * .65f)); col.offset = Vector2.down * height * .15f;
            }
            return go;
        }
        static void Bed(Vector2 p, Color blanket,bool staff)
        {
            if(art.TryGetValue(staff?"staff_bed":"bed",out var bed))
            {
                var go=new GameObject("护理床");go.transform.SetParent(furniture);go.transform.position=p;
                var sr=go.AddComponent<SpriteRenderer>();sr.sprite=bed;sr.sortingLayerName="World";sr.sortingOrder=2001;
                go.transform.localScale=Vector3.one*(2.6f/bed.bounds.size.x);
                Solid("床体碰撞",p,new Vector2(2.4f,3.9f));return;
            }
            // Simple editable in-scene geometry supplies the one essential prop absent from the atlas.
            Quad("床底投影", furniture, p + new Vector2(.13f, -.15f), new Vector2(2.6f, 4.2f), new Color(.3f, .3f, .24f, .16f), "Road", 30);
            Quad("床架", furniture, p, new Vector2(2.5f, 4.1f), C("8E8069"), "World", 2000);
            Quad("床垫", furniture, p, new Vector2(2.25f, 3.8f), C("FAF8EB"), "World", 2001);
            Quad("床头板", furniture, p + Vector2.up * 2, new Vector2(2.6f, .3f), C("BDA780"), "World", 2002);
            Quad("被褥", furniture, p + Vector2.down * .55f, new Vector2(2.17f, 2.55f), blanket, "World", 2002);
            Quad("被沿", furniture, p + Vector2.up * .74f, new Vector2(2.17f, .19f), Color.Lerp(blanket, Color.white, .45f), "World", 2003);
            Quad("枕头", furniture, p + Vector2.up * 1.32f, new Vector2(1.65f, .61f), C("FFFFFF"), "World", 2003);
            Solid("床体碰撞", p, new Vector2(2.4f, 3.9f));
        }
        static void ResidentFurniture(HomeRoom r, int index)
        {
            Color[] blankets = { C("96B7A4"), C("94B7C0"), C("C6AC8D"), C("B6ABC8") };
            bool shared=r.kind=="Resident"&&r.capacity==2;
            Bed(new Vector2(r.bounds.xMin + 2.5f, r.bounds.yMin + 5.3f), blankets[index % blankets.Length],index>24);
            Prop("一号床头柜", "cabinet", new Vector2(r.bounds.xMin + 4.5f, r.bounds.yMin + 6.5f), 1.05f);
            Prop("一号衣柜", "cupboard", new Vector2(r.bounds.xMin + 1.65f, r.bounds.yMin + 1.45f), 1.25f);
            if(shared)
            {
                Bed(new Vector2(r.bounds.xMax - 2.5f,r.bounds.yMin+5.3f),blankets[(index+1)%blankets.Length],false);
                Prop("二号床头柜","cabinet",new Vector2(r.bounds.xMax-4.5f,r.bounds.yMin+6.5f),1.05f);
                Prop("二号衣柜","cupboard",new Vector2(r.bounds.xMax-1.65f,r.bounds.yMin+1.45f),1.25f);
                // Curtains are drawn along the head side; the centre aisle stays clear for assistance.
                Quad("双人房隐私帘",furniture,new Vector2(r.bounds.center.x,r.bounds.yMin+6.8f),new Vector2(.09f,2.0f),C("B4C9BE"),"World",2004);
            }
            else
            {
                Prop("座椅", "armchair", new Vector2(r.bounds.xMax - 2.1f, r.bounds.yMin + 4.5f), 1.65f);
                Prop("小桌", "table", new Vector2(r.bounds.xMax - 4.6f, r.bounds.yMin + 6.4f), 2.2f);
            }
            if(index<=24)BedsideDevice(r,index,false);
            if(shared)BedsideDevice(r,index+1,true);
            if(index<=24&&art.ContainsKey("device_sensor"))
            {
                BindDevice(Prop("环境传感器","device_sensor",new Vector2(r.bounds.xMax-.75f,r.bounds.yMax-.65f),.45f,false,5020),"EE"+index.ToString("00"));
                if(index<=10)BindDevice(Prop("离床传感器","device_sensor",new Vector2(r.bounds.xMin+1.2f,r.bounds.yMin+3.0f),.35f,false,5020),"SE"+index.ToString("00"));
                if(shared&&index+1<=10)BindDevice(Prop("二号床离床传感器","device_sensor",new Vector2(r.bounds.xMax-1.2f,r.bounds.yMin+3.0f),.35f,false,5020),"SE"+(index+1).ToString("00"));
            }
        }
        static void BedsideDevice(HomeRoom r,int resident,bool right)
        {
            Vector2 p=new Vector2(right?r.bounds.xMax-.43f:r.bounds.xMin+.43f,r.bounds.yMin+5.5f);
            if(art.ContainsKey("call_button"))BindDevice(Prop("床旁呼叫按钮 E"+resident.ToString("00"),"call_button",p,.42f,false,5020),"BE"+resident.ToString("00"));
            else Quad("床旁呼叫按钮 E"+resident.ToString("00"),furniture,p,new Vector2(.18f,.4f),C("C97864"),"World",5020);
        }
        static void PublicFurniture(HomeRoom r)
        {
            var p=r.bounds;
            if(r.kind=="Cinema")
            {
                Quad("影院幕布",furniture,new Vector2(p.center.x,p.yMax-1.05f),new Vector2(8.5f,1.25f),C("F4F1E7"),"World",2200);
                Quad("幕布框",furniture,new Vector2(p.center.x,p.yMax-.32f),new Vector2(9.2f,.16f),C("667B72"),"World",2201);
                Label("今日放映",new Vector2(p.center.x,p.yMax-1.05f),.13f,C("30463F"));
                for(int row=0;row<2;row++)for(int col=0;col<4;col++)
                    Prop("影院座椅","armchair",new Vector2(p.xMin+2.15f+col*3.1f,p.yMin+3.1f+row*1.65f),1.05f,false);
                Quad("轮椅席位",floors,new Vector2(p.xMax-1.65f,p.yMin+2.1f),new Vector2(1.45f,.08f),C("8FAEA4"),"Ground",8);
            }
            else if(r.kind=="Stage")
            {
                Quad("平层表演区",floors,new Vector2(p.center.x,p.yMax-2.2f),new Vector2(8.8f,2.15f),C("C8B4A0"),"Ground",8);
                if(art.TryGetValue("resident_floor",out var stageFloor))
                    TiledModule("平层舞台木地面",floors,new Vector2(p.center.x,p.yMax-2.2f),new Vector2(8.8f,2.15f),stageFloor,"Ground",9,Color.white);
                Quad("平层舞台前缘",floors,new Vector2(p.center.x,p.yMax-3.28f),new Vector2(8.8f,.14f),C("9E8262"),"Ground",10);
                Quad("舞台背景",furniture,new Vector2(p.center.x,p.yMax-.55f),new Vector2(9.4f,.55f),C("759284"),"World",2201);
                Quad("话筒",furniture,new Vector2(p.center.x,p.yMax-2.35f),new Vector2(.12f,1.05f),C("465D57"),"World",2202);
                for(int col=0;col<4;col++)Prop("观众席","armchair",new Vector2(p.xMin+2.2f+col*3.1f,p.yMin+2.4f),1.0f,false);
            }
            else if(r.kind=="Visiting")
            {
                Prop("探访沙发","sofa",new Vector2(p.xMin+3.5f,p.yMax-2.5f),3.4f,false);
                Prop("探访桌","table",new Vector2(p.center.x,p.center.y),2.5f,false);
                Prop("探访座椅","armchair",new Vector2(p.xMax-2.3f,p.yMin+3.2f),1.4f,false);
            }
            else if(r.kind=="Quiet")
            {
                Prop("书架","books",new Vector2(p.xMax-1.4f,p.yMax-1.4f),1.8f,false);
                Prop("阅读桌","table",new Vector2(p.center.x,p.center.y),3.0f,false);
                Prop("阅读椅","armchair",new Vector2(p.xMin+2.3f,p.yMin+3.2f),1.3f,false);
            }
            else
            {
                Prop("活动桌","table",new Vector2(p.center.x,p.center.y),3.3f,false);
                for(int col=0;col<2;col++)Prop("活动座椅","armchair",new Vector2(p.xMin+2.2f+col*9.4f,p.yMin+3.4f),1.25f,false);
                if(r.kind=="Music")Quad("曲目公告板",furniture,new Vector2(p.center.x,p.yMax-.8f),new Vector2(4.4f,.8f),C("86A497"),"World",2200);
            }
        }
        static void DiningFurniture(HomeRoom r)
        {
            for (int col = 0; col < 2; col++) for (int row = 0; row < 2; row++)
            {
                Vector2 p = new Vector2(r.bounds.xMin + 4.8f + col * 10.2f, r.bounds.yMin + 3.6f + row * 3.1f);
                Prop("餐桌", "table", p, 3.7f);
                foreach (float dx in new[] { -.95f, .95f }) foreach (float dy in new[] { -1.05f, 1.05f })
                    Prop("餐椅", "chair", p + new Vector2(dx, dy), .8f);
                Prop("餐椅", "chair", p + new Vector2(-2.45f, 0), .8f);
                Prop("餐椅", "chair", p + new Vector2(2.45f, 0), .8f);
            }
        }
        static void LoungeFurniture(HomeRoom r)
        {
            var p = r.bounds;
            Prop("休闲沙发", "sofa", new Vector2(p.xMin + 4.2f, p.yMin + 6.5f), 4.8f);
            Prop("休闲茶几", "table", new Vector2(p.xMin + 4.2f, p.yMin + 4.1f), 3.2f);
            Prop("阅读扶手椅", "armchair", new Vector2(p.xMin + 1.7f, p.yMin + 3.2f), 1.6f);
            Prop("书架", "books", new Vector2(p.xMax - 1.5f, p.yMax - 1.8f), 1.9f);
            Prop("活动桌", "table", new Vector2(p.xMax - 5.3f, p.yMin + 5.7f), 4);
            foreach (float dx in new[] { -1.3f, 1.3f }) foreach (float dy in new[] { -1.3f, 1.3f })
                Prop("活动椅", "chair", new Vector2(p.xMax - 5.3f + dx, p.yMin + 5.7f + dy), .9f);
        }
        static void NurseFurniture(HomeRoom r)
        {
            var p = r.bounds;
            if(art.ContainsKey("nurse_desk"))Prop("护理台","nurse_desk",new Vector2(p.center.x,p.yMax-2.2f),8.5f,false);
            else
            {
                Quad("护理台", furniture, new Vector2(p.center.x, p.yMax - 2.2f), new Vector2(8.5f, 1.2f), C("8FAB9E"), "World", 2000);
                Quad("台面", furniture, new Vector2(p.center.x, p.yMax - 2f), new Vector2(8.5f, .5f), C("DCEAE3"), "World", 2001);
            }
            Solid("护理台碰撞", new Vector2(p.center.x, p.yMax - 2.2f), new Vector2(8.5f, 1.2f));
            if(art.ContainsKey("device_terminal"))Prop("设备中央终端","device_terminal",new Vector2(p.center.x,p.yMax-1.2f),1.2f,false);
            foreach (float x in new[] { p.xMin + 3, p.xMax - 3 })
            {
                Prop("工作椅", "chair", new Vector2(x, p.yMin + 4.7f), 1);
                Quad("值班显示屏", furniture, new Vector2(x, p.yMax - 1.8f), new Vector2(1.05f, .5f), C("446F70"), "World", 2003);
            }
            Quad("护理标识竖", furniture, new Vector2(p.center.x, p.yMax - .8f), new Vector2(.3f, 1.05f), C("679485"), "World", 2004);
            Quad("护理标识横", furniture, new Vector2(p.center.x, p.yMax - .8f), new Vector2(1.05f, .3f), C("679485"), "World", 2004);
        }
        static void BathFurniture(HomeRoom r)
        {
            var p = r.bounds;
            for (int i = 0; i < 3; i++)
            {
                float x = p.xMin + 2.8f + i * 5;
                if (i == 0) Prop("卫生设施", "toilet", new Vector2(x, p.yMax - 2), 1.1f);
                else
                {
                    Vector2 at = new Vector2(x, p.yMax - 2.5f);
                    if(art.ContainsKey(i==1?"shower":"bath_tub"))Prop(i==1?"淋浴设施":"浴缸设施",i==1?"shower":"bath_tub",at,2.8f,false);
                    else
                    {
                        Quad(i == 1 ? "淋浴底盘" : "浴缸外沿", furniture, at, new Vector2(2.8f, 3), C("F9FCF7"), "World", 2000);
                        Quad("洗浴内壁", furniture, at, new Vector2(2.4f, 2.5f), C("ADCED0"), "World", 2001);
                        Quad("淋浴立管", furniture, at + new Vector2(0, 1.1f), new Vector2(.12f, .9f), C("708D92"), "World", 2002);
                        Quad("淋浴喷头", furniture, at + new Vector2(.25f, .75f), new Vector2(.55f, .17f), C("6C8B91"), "World", 2003);
                    }
                    if (i == 2) Solid("浴缸碰撞", at, new Vector2(2.8f, 3));
                }
                if (i < 2) WallSegment("卫浴分隔", new Vector2(x + 2.3f, p.yMax - 2), new Vector2(.16f, 3.4f));
                Quad("卫浴干湿分区", floors, new Vector2(x, p.yMax - 2.5f), new Vector2(4, 4), C("CBDCD9"), "Ground", 7);
            }
            Prop("洗手盆", "basin", new Vector2(p.xMin + 2, p.yMin + 3), 1.2f);
            Prop("洗手盆", "basin", new Vector2(p.xMax - 2, p.yMin + 3), 1.2f);
        }
        static void KitchenFurniture(HomeRoom r)
        {
            var p = r.bounds;
            Prop("冰箱", "fridge", new Vector2(p.xMin + 2, p.yMin + 4.5f), 2);
            Prop("备餐水槽", "sink", new Vector2(p.xMin + 5, p.yMin + 5), 2.2f);
            Prop("灶台", "stove", new Vector2(p.xMax - 2, p.yMin + 5), 2.2f);
            Prop("备餐台", "table", new Vector2(p.xMax - 4, p.yMin + 2.6f), 3.2f);
        }
        static void OfficeFurniture(HomeRoom r)
        {
            var p = r.bounds;
            Prop("办公桌", "table", new Vector2(p.xMin + 4, p.yMin + 5.5f), 3.4f);
            Prop("办公椅", "chair", new Vector2(p.xMin + 4, p.yMin + 3.8f), 1.1f);
            Prop("档案书柜", "books", new Vector2(p.xMax - 2, p.yMax - 2), 1.9f);
            Prop("访客座椅", "armchair", new Vector2(p.xMax - 2, p.yMin + 3.5f), 1.7f);
        }
        static void UtilityFurniture(HomeRoom r, bool washing)
        {
            var p = r.bounds;
            foreach (float x in new[] { p.xMin + 2, p.xMax - 2 })
            {
                Prop(washing ? "洗衣设备" : "储物柜", washing ? "washer" : "cupboard", new Vector2(x, p.yMax - 2), 1.8f);
                Prop("用品柜", "cabinet", new Vector2(x, p.yMin + 3.5f), 1.7f);
            }
        }
        static void Planter(Vector2 p)
        {
            if(art.ContainsKey("planter")){Prop("盆栽","planter",p,1.2f);return;}
            Quad("花盆", furniture, p, new Vector2(.95f, .85f), C("B8A085"), "World", 2000);
            Quad("绿植冠", furniture, p + Vector2.up * .3f, new Vector2(1.2f, .85f), C("739981"), "World", 2001);
            Quad("绿植亮面", furniture, p + new Vector2(-.15f, .6f), new Vector2(.75f, .45f), C("95B28E"), "World", 2002);
            Solid("花盆碰撞", p, new Vector2(.8f, .8f));
        }

        static void BindDevice(GameObject item,string id)
        {
            var view=item.AddComponent<CareDeviceVisual>();view.deviceId=id;
            view.shell=item.GetComponentInChildren<SpriteRenderer>();
            var dot=Quad(id+" 状态灯",item.transform,Vector2.zero,new Vector2(.11f,.11f),C("59A882"),"World",5022);
            dot.transform.localPosition=new Vector3(.13f,.13f,0);view.indicator=dot.GetComponent<SpriteRenderer>();
        }
    }
}
