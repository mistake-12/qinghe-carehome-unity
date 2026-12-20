using System;
using System.Linq;
using UnityEngine;

namespace BattleCity
{
    public sealed partial class FullDemoManager
    {
        void DrawCompactHud(float width,float height)
        {
            const float top=18;
            string time=Phase==DemoPhase.Day?Mathf.FloorToInt(ClockMinutes/60).ToString("00")+":"+Mathf.FloorToInt(ClockMinutes%60).ToString("00"):Phase==DemoPhase.Night?Mathf.CeilToInt(NightRemaining)+" 秒":"已结束";
            GUI.Box(new Rect(18,top,242,76),"",ui.hud);
            DrawHudIcon(Phase==DemoPhase.Night?ui.nightIcon:ui.dayIcon,30,top+15,38);
            GUI.Label(new Rect(80,top+8,170,29),"第 "+Day+" 天  /  "+Database.totalDays+" 天",ui.heading);
            GUI.Label(new Rect(80,top+42,164,23),(Phase==DemoPhase.Night?"夜晚  ":"白天  ")+time,ui.label);

            GUI.Box(new Rect(272,top,236,76),"",ui.hud);DrawHudIcon(ui.hpIcon,284,top+16,36);
            GUI.Label(new Rect(332,top+10,160,24),"生命   "+Player.hp+" / "+Player.maxHp);
            DrawProgress(new Rect(332,top+44,156,10),Player.maxHp>0?(float)Player.hp/Player.maxHp:0,ui.progressRed);

            float right=width-570;
            GUI.Box(new Rect(right,top,190,76),"",ui.hud);DrawHudIcon(ui.fateIcon,right+12,top+18,36);
            GUI.Label(new Rect(right+60,top+8,116,27),"命运  "+Player.fate,ui.heading);
            GUI.Label(new Rect(right+60,top+42,116,23),"明日  "+Signed(Player.nextFateChange),ui.muted);
            GUI.Box(new Rect(right+202,top,152,76),"",ui.hud);DrawHudIcon(ui.moneyIcon,right+214,top+20,34);
            GUI.Label(new Rect(right+258,top+8,87,25),"金钱",ui.muted);GUI.Label(new Rect(right+258,top+36,87,28),Player.money.ToString(),ui.heading);
            GUI.Box(new Rect(right+366,top,186,76),"",ui.hud);DrawHudIcon(ui.sanityIcon,right+378,top+18,36);
            GUI.Label(new Rect(right+424,top+9,114,25),"理智  "+Player.sanity);DrawProgress(new Rect(right+424,top+44,110,10),Player.sanity/100f,ui.progressBlue);

            float bottom=height-94;var weapon=Database.Weapon(Player.weapon);float cooldown=Mathf.Max(0,weapon.cooldown-(Time.time-PlayerCombatant.LastAttackTime));
            GUI.Box(new Rect(18,bottom,300,76),"",ui.hud);DrawHudIcon(ui.WeaponIcon(Player.weapon),30,bottom+12,48);
            GUI.Label(new Rect(90,bottom+8,215,26),(Player.hasWeapon?weapon.displayName:"徒手")+(cooldown>.01f?"  ·  "+cooldown.ToString("0.0")+"s":"  ·  就绪"),ui.label);
            GUI.Label(new Rect(90,bottom+40,215,25),JobName(Player.job)+" · "+TraitName(Player.trait),ui.muted);

            float buttonsX=width-332;
            if(GUI.Button(new Rect(buttonsX,bottom+1,96,34),"I  背包",ui.compact))TogglePanel(Panel.Inventory);
            if(GUI.Button(new Rect(buttonsX+106,bottom+1,96,34),"J  日记",ui.compact))TogglePanel(Panel.Journal);
            if(GUI.Button(new Rect(buttonsX+212,bottom+1,102,34),"M  地图",ui.compact))TogglePanel(Panel.Map);
            GUI.Label(new Rect(buttonsX,bottom+45,320,26),"WASD 移动   ↑↓←→ 攻击   H 帮助",ui.muted);
            EnsurePlayerInventoryModel();float quickX=(width-6*58)*.5f;for(int i=0;i<6;i++){Rect slot=new Rect(quickX+i*58,bottom+8,52,58);GUI.Box(slot,"",ui.hud);GUI.Label(new Rect(slot.x+3,slot.y+1,15,18),(i+1).ToString(),ui.muted);string item=Player.quickSlots[i];if(!string.IsNullOrEmpty(item)){var icon=ui.ItemIcon(item);if(icon)GUI.DrawTexture(new Rect(slot.x+15,slot.y+8,31,31),icon,ScaleMode.ScaleToFit,true);var stack=Player.ownedItems.FirstOrDefault(x=>x.itemId==item);if(stack!=null&&stack.count>1)GUI.Label(new Rect(slot.x+28,slot.y+36,22,18),stack.count.ToString(),ui.muted);}}
            if(Player.isZombie||Player.isRevenant)GUI.Label(new Rect(20,102,320,26),Player.isZombie?"当前身份：活尸":"当前身份：孽种 · 必须在今晚完成复仇",ui.label);
        }
        void TogglePanel(Panel value){panel=panel==value?Panel.None:value;GUI.FocusControl(null);}
        string PanelTitle()
        {
            switch(panel){case Panel.Location:return selectedEntrance?LocationName(selectedEntrance.location):"地点";case Panel.Inventory:return "装备与物品";case Panel.Status:return "角色状态";case Panel.Conversation:return "交谈";case Panel.Journal:return "人物日记";case Panel.Intelligence:return "个人情报";case Panel.Story:return "本局故事";case Panel.Map:return "城区地图";case Panel.Corpse:return "死者背包";case Panel.Mortuary:return "停尸房辨认";case Panel.Debug:return "智能人观察";case Panel.Result:return "七日结算";case Panel.Inquiry:return "人物线索";default:return "操作说明";}
        }
        static string LocationName(CityLocation location)
        {
            switch(location){case CityLocation.Home:return "我的公寓";case CityLocation.Work:return "办公楼";case CityLocation.Shop:return "便利商店";case CityLocation.Restaurant:return "餐厅与诊疗";case CityLocation.Entertainment:return "娱乐街区";case CityLocation.Danger:return "危险街区";case CityLocation.Campus:return "学校";case CityLocation.InternetCafe:return "网吧";default:return "城区";}
        }
        void DrawInventoryGrid()
        {
            EnsurePlayerInventoryModel();GUILayout.BeginHorizontal();if(GUILayout.Button("← 装备页",inventoryOwnedPage?ui.button:ui.compact,GUILayout.Height(38)))inventoryOwnedPage=true;if(GUILayout.Button("物品页 →",!inventoryOwnedPage?ui.button:ui.compact,GUILayout.Height(38)))inventoryOwnedPage=false;GUILayout.EndHorizontal();GUILayout.Space(12);
            if(inventoryOwnedPage)
            {
                GUILayout.Label("1—6 快捷栏：游戏中按对应数字使用或装备",ui.heading);GUILayout.BeginHorizontal();for(int i=0;i<6;i++){int slot=i;string item=Player.quickSlots[i];GUILayout.BeginVertical(ui.itemRow,GUILayout.Width(130),GUILayout.Height(126));GUILayout.Label((i+1)+"",ui.heading);GUILayout.Label(item==null?ui.slotNormal:ui.ItemIcon(item),GUILayout.Width(42),GUILayout.Height(42));GUILayout.Label(string.IsNullOrEmpty(item)?"空":item.Replace("武器:",""),ui.muted);if(!string.IsNullOrEmpty(item)&&GUILayout.Button("清空",ui.compact))Player.quickSlots[slot]=null;GUILayout.EndVertical();}GUILayout.EndHorizontal();
                GUILayout.Space(14);GUILayout.BeginHorizontal();GUILayout.BeginVertical(ui.itemRow,GUILayout.Width(390));GUILayout.Label("面具栏",ui.heading);GUILayout.Label(Player.mask);GUILayout.Label(Player.mask=="匿名面具"?"夜晚完全隐藏身份":Player.mask=="隐身面具"?"攻击前不被选为目标":Player.mask=="合作面具"?"同伙互相完全辨认":"没有面具效果",ui.muted);GUILayout.EndVertical();GUILayout.BeginVertical(ui.itemRow,GUILayout.Width(390));GUILayout.Label("防具栏",ui.heading);GUILayout.Label(Player.armor+" 护甲");GUILayout.Label("护甲先于生命承受伤害",ui.muted);GUILayout.EndVertical();GUILayout.EndHorizontal();
            }
            else
            {
                GUILayout.Label("点击武器或道具放入第一个空快捷栏；面具可在此佩戴，防具购买后直接装备且损耗不会重置。尸体钥匙需要先辨认，辨认后对应住宅会在地图上显示红光。",ui.muted);var items=Player.ownedItems.ToArray();
                foreach(var stack in items){GUILayout.BeginHorizontal(ui.itemRow);GUILayout.Label(ui.ItemIcon(stack.itemId),GUILayout.Width(48),GUILayout.Height(48));GUILayout.Label(stack.itemId+(stack.count>1?" × "+stack.count:""),GUILayout.Width(360));if(stack.itemId.EndsWith("面具")){if(GUILayout.Button("自动装备",ui.compact,GUILayout.Width(130)))EquipMask(stack.itemId);}else if(stack.itemId.StartsWith("防具:"))GUILayout.Label(Player.armor>0?"已装备":"已耗尽",ui.muted,GUILayout.Width(130));else if(GUILayout.Button("放入快捷栏",ui.compact,GUILayout.Width(130)))AssignToFirstFreeQuickSlot(stack.itemId);GUILayout.EndHorizontal();}
                EnsurePlayerInventoryModel();foreach(var key in Player.homeKeys){GUILayout.BeginHorizontal(ui.itemRow);GUILayout.Label(ui.mapIcon,GUILayout.Width(48),GUILayout.Height(48));GUILayout.Label(key.identified?"H"+(key.ownerId+1)+" 住宅钥匙":"未辨认的住宅钥匙",GUILayout.Width(360));GUI.enabled=!key.identified;if(GUILayout.Button(key.identified?"已标记":"辨认钥匙",ui.compact,GUILayout.Width(130)))IdentifyHomeKey(key);GUI.enabled=true;GUILayout.EndHorizontal();}
            }
        }
        void DrawShopCatalog()
        {
            GUILayout.Space(16);GUILayout.Label("商品目录",ui.heading);GUILayout.Label("余额 $"+Player.money+"    背包 "+Player.inventory.Count+" / "+Database.inventorySlots+"    购买消耗 "+Database.shoppingMinutes+" 分钟",ui.muted);GUILayout.Space(8);
            for(int i=0;i<Database.weapons.Length;i+=2)
            {
                GUILayout.BeginHorizontal();
                for(int j=i;j<Mathf.Min(i+2,Database.weapons.Length);j++){var weapon=Database.weapons[j];ShopCard(ui.WeaponIcon(weapon.weapon),weapon.displayName,weapon.price,()=>BuyWeapon(weapon.weapon));}
                GUILayout.EndHorizontal();
            }
            for(int i=0;i<Database.items.Length;i+=2)
            {
                GUILayout.BeginHorizontal();
                for(int j=i;j<Mathf.Min(i+2,Database.items.Length);j++){var item=Database.items[j];ShopCard(ui.ItemIcon(item.displayName),item.displayName,item.price,()=>{if(item.id=="armor_basic"||item.id=="armor_advanced")BuyArmor(item.id,item.amount,item.price);else BuyItem(item.displayName,item.price);});}
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(12);if(GUILayout.Button("向店员核对人物线索  $"+Database.bribeCost,ui.compact,GUILayout.Height(36))){inquiryBoss=null;panel=Panel.Inquiry;}
        }
        void ShopCard(Texture2D icon,string name,int price,Action purchase)
        {
            GUILayout.BeginHorizontal(ui.itemRow,GUILayout.Width(394),GUILayout.Height(76));GUILayout.Label(icon,GUILayout.Width(44),GUILayout.Height(44));GUILayout.Space(8);
            GUILayout.BeginVertical();GUILayout.Label(name);GUILayout.Label("$ "+price,ui.muted);GUILayout.EndVertical();GUILayout.FlexibleSpace();
            bool allowed=Player.money>=price;GUI.enabled=allowed;
            if(GUILayout.Button("购买",allowed?ui.compact:ui.disabledButton,GUILayout.Width(78),GUILayout.Height(36)))purchase();GUI.enabled=true;GUILayout.EndHorizontal();
        }
    }
}
