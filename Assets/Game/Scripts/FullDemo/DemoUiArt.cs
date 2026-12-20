using System.Collections.Generic;
using UnityEngine;

namespace BattleCity
{
    /// <summary>Loads the user-supplied UI contact sheets after their non-destructive crop pass.</summary>
    public sealed class DemoUiArt
    {
        readonly List<Texture2D> ownedTextures=new List<Texture2D>();
        Font fallbackFont;
        public readonly Texture2D titleBackground;
        public readonly Texture2D mainPanel;
        public readonly Texture2D speechPanel;
        public readonly Texture2D smallFrame;
        public readonly Texture2D titleBar;
        public readonly Texture2D buttonNormal;
        public readonly Texture2D buttonHover;
        public readonly Texture2D buttonPressed;
        public readonly Texture2D buttonDisabled;
        public readonly Texture2D buttonSelected;
        public readonly Texture2D hpIcon;
        public readonly Texture2D fateIcon;
        public readonly Texture2D moneyIcon;
        public readonly Texture2D sanityIcon;
        public readonly Texture2D dayIcon;
        public readonly Texture2D nightIcon;
        public readonly Texture2D timeIcon;
        public readonly Texture2D inventoryIcon;
        public readonly Texture2D journalIcon;
        public readonly Texture2D mapIcon;
        public readonly Texture2D progressBlue;
        public readonly Texture2D progressRed;
        public readonly Texture2D interactionMarker;
        public readonly Texture2D slotNormal;
        public readonly Texture2D slotSelected;
        public readonly Texture2D slotDisabled;
        public readonly Texture2D corpseIcon;
        public readonly Texture2D cooperationIcon;
        public readonly Texture2D targetIcon;
        public readonly Texture2D unknownIcon;
        public readonly Texture2D knownIcon;
        public readonly Texture2D tutorialPanel;

        public GUIStyle button;
        public GUIStyle disabledButton;
        public GUIStyle box;
        public GUIStyle speechBox;
        public GUIStyle itemRow;
        public GUIStyle label;
        public GUIStyle heading;
        public GUIStyle title;
        public GUIStyle textField;
        public GUIStyle centerLabel;
        public GUIStyle notice;
        public GUIStyle hud;
        public GUIStyle muted;
        public GUIStyle compact;
        public GUIStyle panelFrame;

        public DemoUiArt()
        {
            titleBackground=Load("title_background");mainPanel=Load("main_panel");speechPanel=Load("speech_panel");smallFrame=Load("small_frame");titleBar=Load("title_bar");
            buttonNormal=Load("button_normal");buttonHover=Load("button_hover");buttonPressed=Load("button_pressed");buttonDisabled=Load("button_disabled");buttonSelected=Load("button_selected");
            hpIcon=Load("hud_hp_full");fateIcon=Load("hud_fate");moneyIcon=Load("hud_money");sanityIcon=Load("hud_sanity");dayIcon=Load("hud_day");nightIcon=Load("hud_night");timeIcon=Load("hud_time");inventoryIcon=Load("hud_inventory");journalIcon=Load("hud_journal");mapIcon=Load("hud_map");
            progressBlue=Load("progress_blue_full");progressRed=Load("progress_red_full");interactionMarker=Load("interaction_marker");
            slotNormal=Load("slot_normal");slotSelected=Load("slot_selected");slotDisabled=Load("slot_disabled");
            corpseIcon=Load("status_corpse");cooperationIcon=Load("status_cooperation");targetIcon=Load("status_target");unknownIcon=Load("status_unknown");knownIcon=Load("status_known");tutorialPanel=Load("tutorial_panel");
        }

        static Texture2D Load(string name)=>Resources.Load<Texture2D>("UI/Generated/"+name);

        public void BuildStyles(GUISkin skin)
        {
            // Keep the shipped UI typography identical on every machine.  Falling back to an
            // operating-system font is only for a damaged/missing project asset.
            var font=Resources.Load<Font>("Fonts/SourceHanSansSC-Regular");
            if(!font){font=Font.CreateDynamicFontFromOSFont(new[]{"Source Han Sans SC","思源黑体","Microsoft YaHei UI","Microsoft YaHei","SimHei"},18);fallbackFont=font;}
            button=new GUIStyle(skin.button){font=font,fontSize=17,fontStyle=FontStyle.Normal,alignment=TextAnchor.MiddleCenter,padding=new RectOffset(18,18,8,8),margin=new RectOffset(4,4,5,5),normal={textColor=Color.white},hover={textColor=Color.white},active={textColor=Color.white},focused={textColor=Color.white}};
            button.normal.background=Fit(buttonNormal,240,44);button.hover.background=Fit(buttonHover,240,44);button.active.background=Fit(buttonPressed,240,44);button.focused.background=button.normal.background;button.onNormal.background=Fit(buttonSelected,240,44);button.onHover.background=button.onNormal.background;button.onActive.background=button.active.background;
            button.onFocused.background=button.onNormal.background;button.onFocused.textColor=Color.white;
            button.border=new RectOffset(20,20,9,9);
            disabledButton=new GUIStyle(button);disabledButton.normal.background=Fit(buttonDisabled,240,44);disabledButton.hover.background=disabledButton.normal.background;disabledButton.active.background=disabledButton.normal.background;disabledButton.normal.textColor=new Color(.62f,.68f,.74f);disabledButton.hover.textColor=disabledButton.normal.textColor;disabledButton.active.textColor=disabledButton.normal.textColor;
            box=new GUIStyle(skin.box){font=font,fontSize=16,padding=new RectOffset(18,18,16,16),alignment=TextAnchor.MiddleLeft,normal={textColor=Color.white}};box.normal.background=Surface(new Color(.09f,.13f,.18f,.97f),new Color(.29f,.38f,.46f));box.border=new RectOffset(2,2,2,2);
            panelFrame=new GUIStyle(box);panelFrame.normal.background=Fit(mainPanel,418,235);panelFrame.border=new RectOffset(58,58,26,26);
            speechBox=new GUIStyle(box){padding=new RectOffset(18,18,16,16)};
            itemRow=new GUIStyle(box){padding=new RectOffset(14,14,12,12),margin=new RectOffset(4,4,4,4)};
            label=new GUIStyle(skin.label){font=font,fontSize=17,normal={textColor=new Color(.90f,.94f,.96f)},wordWrap=true,padding=new RectOffset(0,0,2,2)};
            heading=new GUIStyle(label){fontSize=23,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleLeft,normal={textColor=new Color(.65f,.85f,.9f)}};
            title=new GUIStyle(label){fontSize=44,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,normal={textColor=Color.white}};
            centerLabel=new GUIStyle(label){alignment=TextAnchor.MiddleCenter};
            notice=new GUIStyle(box){fontSize=17,alignment=TextAnchor.MiddleCenter,padding=new RectOffset(16,16,8,8),wordWrap=true};
            hud=new GUIStyle(box){padding=new RectOffset(12,12,10,10)};
            muted=new GUIStyle(label){fontSize=14,normal={textColor=new Color(.6f,.68f,.74f)}};
            compact=new GUIStyle(button){fontSize=15,padding=new RectOffset(12,12,6,6)};
            textField=new GUIStyle(skin.textField){font=font,fontSize=18,padding=new RectOffset(12,12,8,8),border=new RectOffset(2,2,2,2),normal={textColor=Color.white,background=Surface(new Color(.05f,.08f,.12f),new Color(.32f,.47f,.56f))},focused={textColor=Color.white,background=Surface(new Color(.07f,.12f,.17f),new Color(.42f,.76f,.84f))}};
        }

        // GUIStyle borders are measured in source pixels. Resize the supplied high-resolution
        // artwork once so a forty-pixel button cannot inherit a hundred-pixel decoration.
        Texture2D Fit(Texture2D source,int width,int height)
        {
            if(!source)return null;if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return source;var old=RenderTexture.active;bool oldWrite=GL.sRGBWrite;var rt=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);GL.sRGBWrite=QualitySettings.activeColorSpace==ColorSpace.Linear;Graphics.Blit(source,rt);RenderTexture.active=rt;
            var result=new Texture2D(width,height,TextureFormat.RGBA32,false);result.ReadPixels(new Rect(0,0,width,height),0,0);result.Apply();result.filterMode=FilterMode.Bilinear;result.wrapMode=TextureWrapMode.Clamp;RenderTexture.active=old;GL.sRGBWrite=oldWrite;RenderTexture.ReleaseTemporary(rt);ownedTextures.Add(result);return result;
        }
        Texture2D Surface(Color fill,Color edge)
        {
            var texture=new Texture2D(8,8,TextureFormat.RGBA32,false);for(int y=0;y<8;y++)for(int x=0;x<8;x++)texture.SetPixel(x,y,x==0||y==0||x==7||y==7?edge:fill);texture.Apply();texture.filterMode=FilterMode.Point;texture.wrapMode=TextureWrapMode.Clamp;ownedTextures.Add(texture);return texture;
        }
        public void Dispose(){foreach(var texture in ownedTextures)if(texture)Object.Destroy(texture);ownedTextures.Clear();if(fallbackFont)Object.Destroy(fallbackFont);}

        public Texture2D LocationIcon(CityLocation location)
        {
            switch(location)
            {
                case CityLocation.Home:return Load("location_home");case CityLocation.Work:return Load("location_work");case CityLocation.Shop:return Load("location_shop");case CityLocation.Restaurant:return Load("location_restaurant");
                case CityLocation.Entertainment:return Load("location_entertainment");case CityLocation.Danger:return Load("location_danger");case CityLocation.Campus:return Load("location_campus");case CityLocation.InternetCafe:return Load("location_internet_cafe");default:return Load("location_pin");
            }
        }

        public Texture2D WeaponIcon(DemoWeapon weapon)=>Load("weapon_"+weapon.ToString().ToLowerInvariant());
        public Texture2D ItemIcon(string item)
        {
            if(string.IsNullOrWhiteSpace(item))return inventoryIcon;
            if(item.StartsWith("武器:"))
            {
                string display=item.Substring(3);foreach(DemoWeapon weapon in System.Enum.GetValues(typeof(DemoWeapon)))if(display.Contains(WeaponChinese(weapon)))return WeaponIcon(weapon);
            }
            if(item.Contains("绷带"))return Load("item_bandage");if(item.Contains("急救"))return Load("item_first_aid");if(item.Contains("止痛"))return Load("item_medicine");if(item.Contains("高级"))return Load("item_armor_heavy");if(item.Contains("防具"))return Load("item_armor_light");if(item.Contains("隐身"))return Load("item_mask_stealth");if(item.Contains("匿名"))return Load("item_mask_plain");if(item.Contains("合作"))return Load("item_mask_coop");return inventoryIcon;
        }
        static string WeaponChinese(DemoWeapon weapon)
        {
            switch(weapon){case DemoWeapon.Dagger:return "匕首";case DemoWeapon.Machete:return "砍刀";case DemoWeapon.Baton:return "电棍";case DemoWeapon.Hammer:return "大锤";case DemoWeapon.Pistol:return "手枪";case DemoWeapon.Blowdart:return "吹箭";case DemoWeapon.Shotgun:return "霰弹枪";default:return "地雷";}
        }
    }

    public sealed class DemoInteractionMarker : MonoBehaviour
    {
        Vector3 origin;
        float phase;
        void Start(){origin=transform.localPosition;phase=Random.value*5f;}
        void Update(){transform.localPosition=origin+Vector3.up*(Mathf.Sin(Time.unscaledTime*2.4f+phase)*.12f);}
    }
}
