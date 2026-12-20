# 青禾养老院 · QingHe CareHome (Unity V4.5)

基于 Unity Built-in Render Pipeline (DX11) 与 UI Toolkit 构建的 2.8 公顷滨水康养养老院互动沙盘与沉浸式多角色共情体验工程（120 单人间、4 层建筑剖切、5,334 实例白膜城市、120 FPS 级合批优化、三角色漫游与多轮分支人文对话）。

## 环境要求

- **Unity 版本**：`2022.3.2f1c1`（请全员保持与 `ProjectSettings/ProjectVersion.txt` 一致）
- **操作系统**：Windows 10/11（DX11）或 macOS（Editor 可打开，性能实测基于 Windows DX11）
- **无需安装 Blender**：全部 77 个 `.fbx` 建筑/家具/园林/角色模型与 64 张材质贴图均已内置在 `Assets/QingHeCareHome/Art/` 中。

## 快速上手（组员 3 步入组）

1. **克隆仓库**
   ```bash
   git clone https://github.com/mistake-12/qinghe-carehome-unity.git
   ```
   （也可使用 GitHub Desktop / Fork 直接克隆）
2. **用 Unity Hub 打开工程**
   - 在 Unity Hub 中点击 **Add project from disk**，选择仓库根目录（包含 `Assets`、`Packages`、`ProjectSettings` 的目录）。
   - 首次打开时 Unity 会自动重建 `Library/` 本地缓存，耐心等待导入完成即可。
3. **打开主场景并运行**
   - 打开场景：`Assets/QingHeCareHome/Scenes/QingHeCareHome.unity`
   - 点击 **Play** 即可运行（默认离线仿真模式 `OfflineSimulationSource` 开箱即用；大型 `*.jsonl` 完整 ABM 回放轨迹已通过 `.gitignore` 忽略以保持仓库轻量化，如需完整回放可将轨迹文件放入 `Assets/StreamingAssets/QingHeCareHome/`）。

## 核心目录结构

- `Assets/QingHeCareHome/Scenes/QingHeCareHome.unity` — 青禾养老院 V4.5 主场景
- `Assets/QingHeCareHome/Scripts/World/` — 渲染合批、光照、白膜城、镜头操控、三角色防穿墙漫游与多轮分支对话
- `Assets/QingHeCareHome/Scripts/UI/` & `UI/` — UI Toolkit 零重排 HUD 与绘本级对话界面（纯 UI Toolkit，无 OnGUI）
- `Assets/QingHeCareHome/Scripts/Simulation/` & `Bridge/` & `Core/` — 离线仿真、床头记忆卡、织梦存储与共享契约
- `Assets/QingHeCareHome/Art/` — 77 个 FBX 模型、64 张贴图、9 个自定义 Shader 与布局清单 JSON
- `Assets/QingHeCareHome/Editor/` — 场景构建器、空间审计 `QingHeSpatialAudit` 与 V4.5 性能/截图评测套件

## 团队协作规范

1. **保留所有 `.meta` 文件**：新增/移动/删除资产务必连同 `.meta` 一起提交，避免场景丢引用或粉红材质。
2. **严禁提交密钥与缓存**：`.gitignore` 已屏蔽 `Library/`、`Temp/`、`Logs/`、`*.jsonl` 以及本地 API 配置文件（如 `CareHomeDemoApi.txt`），请勿使用 `git add -f` 强行提交。
3. **避免多人同时修改主场景**：分工开发优先使用独立脚本、Prefab 或个人测试场景；修改 `QingHeCareHome.unity` 前请先在群内同步。
