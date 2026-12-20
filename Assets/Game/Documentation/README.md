# 大逃杀都市 · 紧凑城区 Demo

打开 `Assets/Game/Scenes/CityDemo.unity`，点击 Play。WASD 移动，方向键向四个独立方向攻击；E 互动、F 搜刮、I 背包、J 日记、M 大地图。玩家在住宅门前出生，完成七个白天与七个夜晚后进入总结果。完整昼夜、战斗和功能说明见 `FullDemo.md`。

## 地图与素材

- 112 × 80 单位；三条有错位转折的主路，宽 6 单位；支路宽 4，小巷宽 3。
- 市场广场、校园前庭、货运院三个开阔战斗空间。
- 住宅—车站—西侧后巷；市场—中部后巷—南支路；东街—货运后巷—校园前庭形成多条回环。道路之外的铺装地面也可步行。
- 住宅 / 工作 / 补给店 / 餐厅 / 娱乐厅 / 黑道货站 / 校园 / 网吧，共八个有标识、门槛和 Trigger 的入口。编号为地点编号，与人物性格无关。
- 主体采用用户提供的 `CP_V1.1.0_nyknck`，以工作副本 `Game/Art/CityPixels.png` 切分建筑、车、树、路灯等。三个第三方原始目录及其导入设置未改动，也未下载素材。
- `City_Tilemap` 更适合正面街景，现代城市道具包为另一套高分辨率风格，本版没有为凑数量混用。地面、标线、招牌、玩家由占位 Sprite / 世界文字组成。

## 调整方式

集中配置在 `Assets/Game/Data/CityDemoSettings.asset`：

| 参数 | 用途 |
| --- | --- |
| moveSpeed | 地图原型跑速；完整 Demo 运行时由 `FullDemoDatabase` 设置为 4.5 单位 / 秒 |
| cameraSize | 正交半高，默认 8；16:9 下可见约 28.4 × 16 单位 |
| cameraSmoothTime / cameraLookAhead | 跟随平滑与向上偏移 |
| layoutScale | 整张布局缩放，调整后重建 |
| mainRoadWidth / alleyWidth | 主街、小巷绘制宽度，调整后重建 |
| mapSize | 地图边界与相机约束；改变整体大小优先用 layoutScale，边界尺寸不会自动重排建筑 |
| cornerOcclusion / occlusionOpacity | 建筑转角视线遮罩开关与浓度，原型视觉效果 |

菜单 `Battle City > Build Demo Scene` 会重建生成场景，覆盖该场景手工修改；想保留手工版本应先另存场景。重建不会重置已有配置资产。改变街宽不会自动挪动建筑，需要同步调整 `CityDemoBuilder.cs` 布局并重新验收。

## 层级、遮挡与扩展

场景分组：Ground、Road、Buildings、Props、Collision、Interactables、Characters、Foreground。排序层使用 Ground、Road、World、Foreground。人物、建筑、树和高物件都在 World，SortingGroup 根据脚底 Y 排序，不能给 Buildings 和 Characters 分配彼此固定前后的独立排序层。

建筑的落地实体足迹位于 Collision；立面和屋顶向上延伸，可遮住后方人物。车辆、树和地标有简化碰撞，普通灯与小装饰不增加碰撞。人物采用无重力 Rigidbody2D、连续碰撞检测、无摩擦圆形脚底碰撞。

入口位于 Interactables，`CityEntrance` 有地点枚举、显示名、PlayerNearby、onPlayerEntered / onPlayerExited 事件，完整 Demo 使用 E 打开相应功能窗口。`Player.prefab` 仍是唯一玩家控制器。

默认通过立面 / 屋顶与人物前后排序产生自然遮挡。另有可选的运行时射线遮罩，启用 cornerOcclusion 可以验证转角视野；它只影响显示，Boss 的行动选择、视线和 A* 寻路由完整 Demo 脚本独立处理。M 打开的全图不显示其他参与者实时位置，也没有常驻小地图。建议 Game 窗口使用 16:9 横屏比例。

## 验收

`Battle City > Validate Scene`：按玩家半径检查八个入口的碰撞可达性。

`Battle City > Run Movement Acceptance Check`：自动进入 Play Mode，使用同一个玩家控制器沿西—东主路跑图，检查斜向速度、建筑阻挡、入口进入/离开和边界相机；测试结束自动退出 Play。测试以 4 倍时间加速，记录游戏秒数，不修改配置跑速。

结果：`Validation.txt`、`PlayCheck.txt`。预览输出：项目 `Temp/CityDemo/`。

完整 Demo 已接入 23 名独立 NPC、普通市民、治安巡逻、23 栋可进入住宅、八种武器、昼夜、对话、经济、视觉/听觉情报、尸体公报、证词投票、市长监控、命运结算、双页背包和存档。DeepSeek 负责受限的高层计划、博弈对话和每日故事动机，本地 AI 在请求失败时继续完整流程。
