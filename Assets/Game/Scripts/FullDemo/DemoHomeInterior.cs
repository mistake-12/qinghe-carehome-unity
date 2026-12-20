using System.Collections.Generic;
using UnityEngine;

namespace BattleCity
{
    /// <summary>A small furnished apartment assembled from the owner's four original atlases.</summary>
    public sealed class DemoHomeInterior : MonoBehaviour
    {
        readonly Dictionary<string,Sprite> sprites=new Dictionary<string,Sprite>();
        public Vector2 Center { get; private set; }
        public int CurrentLayout { get; private set; }
        public Vector2 Exit => Center+new Vector2(0,-4.25f);
        public Rect WalkBounds => new Rect(Center.x-6.65f,Center.y-4.45f,13.3f,8.8f);

        public void Build(Vector2 center,int layout=0)
        {
            layout=layout==3?3:Mathf.Abs(layout)%3;CurrentLayout=layout;
            for(int i=transform.childCount-1;i>=0;i--)Destroy(transform.GetChild(i).gameObject);
            foreach(var sprite in sprites.Values)if(sprite)Destroy(sprite);
            sprites.Clear();
            Center=center;transform.position=center;
            for(int y=0;y<9;y++)for(int x=0;x<14;x++)
                Art("木地板",Crop("wall",new Rect(32*(x%3)+1,32*(y%2)+1,30,30)),new Vector2(x-6.5f,y-4),1, false,"Ground",0);
            for(int x=0;x<14;x++)
                Art("后墙",Crop("wall",new Rect(32*(x%3),96,32,32)),new Vector2(x-6.5f,4.1f),1,false,"Road",0);
            Wall("后墙碰撞",new Vector2(0,4.6f),new Vector2(14.5f,.4f));
            Wall("左墙",new Vector2(-7.1f,0),new Vector2(.3f,9.6f));
            Wall("右墙",new Vector2(7.1f,0),new Vector2(.3f,9.6f));
            Wall("前墙左",new Vector2(-4,-4.7f),new Vector2(6.4f,.3f));
            Wall("前墙右",new Vector2(4,-4.7f),new Vector2(6.4f,.3f));
            Wall("门槛安全碰撞",new Vector2(0,-4.9f),new Vector2(2.1f,.3f));

            if(layout==3)
            {
                BuildMortuary();
                return;
            }

            // Living area: sofa, chair, table, bookshelf and curtains.
            float mirror=layout==1?-1:1;float shift=layout==2?1.15f:0;
            Prop("沙发","bedroom",new Rect(65,0,63,33),mirror*(-2.8f)+shift,1.5f,3.6f);
            Prop("扶手椅","bedroom",new Rect(0,0,32,34),mirror*(-5.1f)+shift,-.15f,1.45f);
            Prop("茶几","bedroom",new Rect(69,104,56,24),mirror*(-2.25f)+shift,-.7f,2.6f);
            Prop("书柜","bedroom",new Rect(33,97,31,33),-5.65f,2.25f,1.6f);
            Art("窗帘",Crop("bedroom",new Rect(0,160,65,31)),new Vector2(-2.8f,4.2f),3.1f,false,"Road",3);
            Prop("矮柜","bedroom",new Rect(0,74,31,21),-.4f,3.25f,1.5f);

            // Kitchen along the back/right wall, kept clear of the central walk route.
            Prop("冰箱","kitchen",new Rect(0,0,31,34),layout==1?-5.55f:5.55f,2.45f,1.35f);
            Prop("水槽","kitchen",new Rect(0,42,31,23),layout==1?-2.0f:2.0f,3.25f,1.4f);
            Prop("灶台","kitchen",new Rect(32,72,31,25),layout==1?-3.45f:3.45f,3.25f,1.4f);
            Prop("厨房收纳柜","wall",new Rect(32,160,32,32),4.85f,.35f,1.5f);
            Prop("餐桌","bedroom",new Rect(69,104,56,24),3.1f,-1.7f,2.6f);
            Prop("餐椅","wall",new Rect(32,128,32,32),4.95f,-2.6f,1.1f);

            // A compact wash corner uses the supplied sanitary sprites rather than placeholder blocks.
            Prop("洗手盆","bathroom",new Rect(0,68,31,28),-5.65f,-3.1f,1.0f);
            Prop("洗衣机","bathroom",new Rect(96,104,32,27),-4.25f,-3.1f,1.15f);
            Art("入户门垫",Crop("wall",new Rect(0,160,32,32)),new Vector2(0,-4.1f),1.8f,false,"Road",2);
        }

        void BuildMortuary()
        {
            // Cold storage, wash stations and examination tables assembled from the supplied
            // kitchen, living-room and bathroom sheets.
            Art("停尸房后帘",Crop("bedroom",new Rect(0,160,65,31)),new Vector2(0,4.18f),6.2f,false,"Road",3);
            Prop("冷藏柜左","kitchen",new Rect(0,0,31,34),-5.65f,2.55f,1.45f);
            Prop("冷藏柜右","kitchen",new Rect(0,0,31,34),5.65f,2.55f,1.45f);
            Prop("清洗池左","bathroom",new Rect(0,68,31,28),-5.55f,-2.7f,1.2f);
            Prop("清洗池右","bathroom",new Rect(0,68,31,28),5.55f,-2.7f,1.2f);
            Prop("器械柜左","wall",new Rect(0,160,32,32),-5.55f,.2f,1.45f);
            Prop("器械柜右","wall",new Rect(0,160,32,32),5.55f,.2f,1.45f);
            Prop("检验台一","bedroom",new Rect(69,104,56,24),-2.45f,1.3f,3.25f);
            Prop("检验台二","bedroom",new Rect(69,104,56,24),2.45f,1.3f,3.25f);
            Prop("检验台三","bedroom",new Rect(69,104,56,24),-2.45f,-1.7f,3.25f);
            Prop("检验台四","bedroom",new Rect(69,104,56,24),2.45f,-1.7f,3.25f);
            Prop("洗衣消毒机","bathroom",new Rect(96,104,32,27),0,3.1f,1.35f);
            Art("停尸房门垫",Crop("wall",new Rect(0,160,32,32)),new Vector2(0,-4.1f),1.8f,false,"Road",2);
        }

        public bool AtExit(Vector2 position)=>Mathf.Abs(position.x-Center.x)<.8f&&position.y<Center.y-4.12f;
        Sprite Crop(string sheet,Rect topRect)
        {
            string key=sheet+topRect;if(sprites.TryGetValue(key,out var existing))return existing;
            var texture=Resources.Load<Texture2D>("UI/Furniture/furniture_"+sheet);if(!texture)return null;
            texture.filterMode=FilterMode.Point;
            var rect=new Rect(topRect.x,texture.height-topRect.y-topRect.height,topRect.width,topRect.height);
            var sprite=Sprite.Create(texture,rect,new Vector2(.5f,0),32,0,SpriteMeshType.FullRect);sprites[key]=sprite;return sprite;
        }
        void Prop(string name,string sheet,Rect rect,float x,float y,float width)
        {Art(name,Crop(sheet,rect),new Vector2(x,y),width,true,"World",0);}
        void Art(string name,Sprite sprite,Vector2 offset,float width,bool obstacle,string layer,int order)
        {
            if(!sprite)return;var go=new GameObject(name);go.transform.SetParent(transform,false);go.transform.localPosition=offset;
            var visual=new GameObject("Sprite");visual.transform.SetParent(go.transform,false);var sr=visual.AddComponent<SpriteRenderer>();sr.sprite=sprite;sr.sortingLayerName=layer;sr.sortingOrder=order;
            float scale=width/sprite.bounds.size.x;visual.transform.localScale=Vector3.one*scale;
            if(!obstacle)visual.transform.localPosition=Vector3.down*sprite.bounds.size.y*scale*.5f;
            if(obstacle){go.layer=8;var collider=go.AddComponent<BoxCollider2D>();float h=Mathf.Min(.8f,sprite.bounds.size.y*scale*.45f);collider.size=new Vector2(width*.86f,h);collider.offset=new Vector2(0,h*.5f);go.AddComponent<CityDepthSort>();}
        }
        void Wall(string name,Vector2 offset,Vector2 size)
        {
            var go=new GameObject(name);go.transform.SetParent(transform,false);go.transform.localPosition=offset;go.layer=8;go.AddComponent<BoxCollider2D>().size=size;
            if(name=="门槛安全碰撞"||name=="后墙碰撞")return;
            var sprite=Crop("wall",new Rect(1,97,30,30));var visual=new GameObject("Wall Sprite");visual.transform.SetParent(go.transform,false);visual.transform.localPosition=Vector3.down*size.y*.5f;
            var sr=visual.AddComponent<SpriteRenderer>();sr.sprite=sprite;sr.drawMode=SpriteDrawMode.Tiled;sr.size=size;sr.sortingLayerName="Road";sr.sortingOrder=4;sr.color=new Color(.72f,.8f,.83f);
        }
        void OnDestroy(){foreach(var sprite in sprites.Values)if(sprite)Destroy(sprite);}
    }
}
