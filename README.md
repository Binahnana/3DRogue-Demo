# 终焉防线（Final Perimeter）

![Built with Gemini](https://img.shields.io/badge/Built%20Entirely%20by-Gemini-4285F4?style=for-the-badge&logo=googlegemini&logoColor=white)
![Unity](https://img.shields.io/badge/Unity-6000.3.21f1-000000?style=flat-square&logo=unity)
![URP](https://img.shields.io/badge/URP-17.3.0%20Forward+-222222?style=flat-square)
![HotUpdate](https://img.shields.io/badge/HotUpdate-HybridCLR%20%2B%20YooAsset%203.0.7-2EA043?style=flat-square)
![Tests](https://img.shields.io/badge/PlayMode%20Tests-15%20Suites%20%2F%2093%20Tests-8957E5?style=flat-square)

> [!IMPORTANT]
> **声明：此项目全由 Gemini 实现。**
> 从底层架构设计、HybridCLR + YooAsset 热更新集成、角色双通道状态机、敌人与关底 Boss AI、44 项肉鸽构筑与 UI、夜景战术照明与自定义 Shader、音效声道隔离整合，到 15 套（93 项）自动化 PlayMode 集成测试及仓库整理，均由 **Gemini** 独立完成。

一款基于 **Unity 6000.3.21f1（URP Forward+）** 打造的 3D 俯视角肉鸽生存射击 Demo。玩家将在冷蓝夜色笼罩的街区中，依托前方 50° 战术照明锥与手中武器，迎战持续 10 分钟、共 7 波递进演化的写实尸潮，构筑专属词条与神话觉醒组合，最终击败双阶段关底 Boss。

---

## 游戏画面展示

| 主菜单界面 | 夜景实战与战术 HUD |
| :---: | :---: |
| ![主菜单界面](docs/images/menu.jpg) | ![夜景实战与战术 HUD](docs/images/battle.jpg) |
| 末日主题主视觉，集成开始作战、觉醒图鉴、游戏设置与退出入口 | 50° 战术照明锥、角色定位环、URP Decal 血迹与波次倒计时 HUD |

| 肉鸽升级三选一 | 局内构筑与音频 / 显示设置 |
| :---: | :---: |
| ![肉鸽升级三选一](docs/images/levelup.jpg) | ![局内构筑与音频 / 显示设置](docs/images/settings.jpg) |
| 普通 / 稀有 / 史诗词条选卡、觉醒路线前置提示与 `[R]` 免费刷新 | 三页签暂停菜单，支持音量调节、全屏/窗口切换与多档分辨率实时应用 |

---

## 核心环境与技术栈

| 组件 | 版本 / 说明 |
| :--- | :--- |
| 引擎版本 | Unity `6000.3.21f1` |
| 渲染管线 | Universal RP `17.3.0`（Forward+，启用 Decal 与 Stencil 透视渲染特性） |
| 输入系统 | 新版 Input System `1.20.0` |
| 导航寻路 | AI Navigation `2.0.14`（烘焙 `NavMeshSurface`，支持脱网自愈与降级移动） |
| 代码热更新 | HybridCLR（`com.code-philosophy.hybridclr`） |
| 资源热更新 | YooAsset `3.0.7`（`DefaultPackage` 分组，支持 Editor 模拟与双模式加载） |
| UI 与字体 | uGUI `2.0.0` + TextMeshPro（含动态 CJK SDFAA 回退字体） |
| 自动化测试 | Unity Test Framework `1.6.0`（PlayMode 集成测试） |

---

## 核心玩法与系统亮点

### 1. 双通道并行状态机与防围死机动
- **上下半身解耦**：`PlayerController` 并行驱动移动通道（`Idle / Move / Dead`）与动作通道（`Aim / Shoot / Reload / Hit / Dead`）。受击硬直仅打断动作通道与换弹（具备「坚定装填」词条时豁免），不锁死脚下走位。
- **脊柱瞄准补偿**：基于鼠标世界射线实时补偿上半身朝向，结合独立 `PlayerAnimatorBridge` 统一收口动画参数。
- **主动战术冲刺**：支持 `Space` / `Left Shift` 冲刺（持续 `0.22s`、速度 `15.5 m/s`、冷却 `3.2s`），全程无敌帧、停步不过冲，并可推开近身非 Boss 僵尸。
- **防围死软阻滞与脱困**：通过 `CharacterCollisionFilter` 解除玩家与存活敌人间的硬物理阻塞（保留射线/子弹检测），叠合零 GC 怪群软阻滞（保障有输入时沿输入方向净移速恒 ≥ 70%）与受击脱困宽限（默认 `0.8s` 无敌帧）。

### 2. 10 分钟 7 波递进尸潮与双阶段关底 Boss
由 `WaveSpawner` 统一导演，底层 `EnemySpawner` 提供 Prefab/YooAsset 双模式加载、对象池预热复用、边界夹紧与定向扇区包抄选点：

| 波次 | 名称 | 时间段 | 普通怪生命倍率 | 移速倍率 | 精英怪 | 说明 |
| :---: | :--- | :---: | :---: | :---: | :---: | :--- |
| 1 | 初潮热身 | 00:00 – 01:00 | 1.00× | 1.08× | — | 上限 11 只 |
| 2 | 感染扩散 | 01:00 – 02:30 | 1.15× | 1.22× | 周期 32s | 上限 18 只，开启前方包抄 |
| 3 | 尸潮初现 | 02:30 – 04:00 | 1.35× | 1.38× | 周期 30s | 上限 24 只 |
| 4 | 精英压迫 | 04:00 – 06:00 | 1.65× | 1.54× | 周期 28s ×2 | 上限 30 只 |
| 5 | 高压尸潮 | 06:00 – 08:00 | 2.00× | 1.68× | 周期 26s ×2 | 上限 36 只 |
| 6 | 决战前夜 | 08:00 – 10:00 | 2.40× | 1.82× | 周期 25s ×3 | 上限 42 只 |
| 7 | 终焉降临 | 10:00+ | 2.80× | 1.88× | 周期 45s | 刷出关底 Boss，杂兵上限收紧至 14 |

- **敌人梯队**（均实现 `ISpawnedEnemy` 与 `IDamageable`，支持 `NavMeshAgent` 绕障与防隔墙近战射线校验）：
  - **普通僵尸（`Zombie` / `Zombie2`）**：双写实 PBR 模型变体，零 GC 等权混刷。
  - **变异精英（`ZombiePlus`）**：`1.25×` 体型、高血高伤、攻击霸体、抗击退与重型音效，带专属头顶血条。
  - **关底 Boss（`Boss`）**：`2.2×` 体型、常驻全程霸体（防无限硬直控死），具备**毁灭冲锋**、**裂地冲击波**及半血狂暴二阶段**8 向能量弹**，配套程序化贴地预警（`BossTelegraphVisual`）；击败后自动清场并触发胜利结算。

### 3. 44 项肉鸽升级词条与 9 套神话觉醒
`DefaultUpgradeTable` 共配置 **44 项词条**（**普通 9 / 稀有 10 / 史诗 11 / 传说 5 / 神话觉醒 9**）：
- **9 套双前置神话觉醒**：弹幕风暴、铁壁反击、战术滑步、血沸过载、烈焰剧爆、瘟疫蔓延、炼狱毒火、狂战沸血、碎骨处决。
- **核心机制**：灼烧/剧毒元素 DoT、空尖减速、连锁电弧（独立共享材质防克隆泄漏）、暴击校准、临时护盾（上限 `50%` 最大生命，应急绷带溢出治疗转化）、初期 3 次免费刷新（每波 +1）、Lv.2 稀有 / Lv.5 史诗里程碑保底、3 分钟解锁传说 / 5 分钟解锁神话的 SmoothStep 稀有度曲线。
- **局内辅助菜单**：科幻切角玻璃风格 UI，支持实时查看「当前构筑 / 觉醒合成图鉴 / 游戏设置」，带顶部波次与 Boss 专属血条、下一波刷新倒计时与冲刺冷却槽。

### 4. 夜景战术视觉与沉浸音画
- **冷蓝夜景与 50° 战术照明锥**：定制夜间天空盒（`Mat_NightSkybox.mat`）与场景 **12 盏**白光路灯，`PlayerVisionLight` 在玩家前方投射 50° 阴影聚光灯与近脚衔接补光，并利用 **URP Rendering Layers** 实现世界与玩家本体的硬件级光照隔离，防止金属手枪与角色 360° 过曝。
- **遮挡透视与定位**：PC/Mobile Renderer 严格按序配置 `PlayerVisibleStencilMask` → `PlayerOccludedSilhouette` 两个 `RenderObjects` 特性，遮挡时透出冰青色轮廓；配合顶层脚底定位环与瞄准箭头保证混战可读性。
- **URP Decal 血液表现**：`BloodEffectManager` 基于薄投影盒与环形上限池化管理地面/墙面血迹（零 GC），搭配 `PlayerDamageVignetteHUD` 全屏暗红受击血雾。
- **2D 声道隔离与动态 BGM**：武器开火使用 6 声道运行时音频池（截断多余空尾音防耗尽声道），换弹音效独立可打断，人声受击/死亡挂载独立 `PlayerVoiceAudio` 子对象（跨死亡冻帧自然播完），`RunBgmController` 支持常态与 Boss 战 BGM 平滑交叉淡入淡出。

### 5. 俯视角中心死区摄像机
`TopDownCamera` 采用**双锚点分离架构**（逻辑死区锚点 + 平滑焦点），由无 GC 静态求解器 `CameraDeadZoneSolver` 驱动：死区内移动相机零漂移、越界贴边推框且停步不过冲，鼠标瞄准前瞻以死区锚点为基准并支持 `CameraWorldBounds` 地图裁剪。

### 6. HybridCLR + YooAsset 3.0.7 热更新架构
清晰拆分 `AoT` 引导层与 `HotUpdate` 业务层，场景流转支持 YooAsset 与 `SceneManager` 双模式回退，开箱即可在编辑器直开单场景调试，也可走完整热更启动流。

---

## 操作按键说明

| 场景 | 按键 / 操作 | 功能 |
| :--- | :--- | :--- |
| 局内战斗 | `W` / `A` / `S` / `D` 或方向键 | 角色八方向移动 |
| 局内战斗 | 鼠标移动 | 瞄准方向控制（联动脊柱补偿与视野锥） |
| 局内战斗 | 鼠标左键 | 射击（长按连发） |
| 局内战斗 | `R` | 手动换弹 |
| 局内战斗 | `Space` / `Left Shift` | 战术冲刺（无敌帧 + 推开近身非 Boss 敌人） |
| 局内菜单 | `Tab` / `Esc` | 打开 / 关闭构筑、觉醒图鉴与设置菜单 |
| 主菜单 | `W` / `S` 或 `↑` / `↓` / 鼠标悬停 | 切换菜单选项 |
| 主菜单 | `Enter` / `Space` / 鼠标左键 | 确认选择（`Esc` 返回上一级/关闭弹窗） |

---

## 技术架构与目录结构

```mermaid
flowchart LR
    Boot["BootScene (AoT 启动引导)"] --> Yoo["HybridCLR + YooAsset 加载"]
    Yoo --> HotEntry["HotUpdateEntry (热更入口)"]
    HotEntry --> StartMenu["Startmenu (主菜单场景)"]
    StartMenu -->|"开始游戏"| Run["Run (主玩法场景)"]
    Run --> Session["GameSession (会话编排)"]
    Session --> Player["Player 双通道 FSM + 照明锥"]
    Session --> Wave["WaveSpawner (7 波导演) / Boss"]
    Session --> Roguelike["UpgradeRoller (44 词条 / 9 觉醒)"]
    Session --> UI["HUD / 三选一 / 构筑菜单 / 结算"]
    UI -->|"返回主菜单"| StartMenu
```

整理后的核心仓库目录：

```text
3D俯视角射击demo/
├── Assets/
│   ├── AoT/                        # 启动引导、YooAsset 加载、HybridCLR 集成及 Editor 工具
│   │   ├── Editor/                 # HotUpdateBuildTools (Tools/HotUpdate 菜单)
│   │   ├── Generated/              # HybridCLR 生成代码
│   │   └── Runtime/                # GameLauncher、YooAssetUpdater、HybridClrLoader、ResourceCenter 等
│   ├── HotUpdate/Runtime/          # 全部热更新玩法代码 (Game.HotUpdate)
│   │   ├── Audio/                  # RunBgmController (常态/Boss BGM 切换)
│   │   ├── Camera/                 # TopDownCamera 双锚点死区摄像机套件
│   │   ├── Combat/                 # IDamageable、PistolWeapon、弹道、电弧、碰撞过滤
│   │   ├── Core/                   # GameSession 局内引导
│   │   ├── Enemy/                  # WaveSpawner、EnemySpawner、Zombie/、Boss/
│   │   ├── FSM/                    # 通用有限状态机基础层
│   │   ├── Player/                 # 双通道角色控制、PlayerHealth、照明锥与透视指示
│   │   ├── Progression/            # 经验、血包与 Upgrade/ 肉鸽升级系统
│   │   ├── UI/                     # MainMenu/、HUD、波次/Boss 血条、选卡与结算面板
│   │   ├── VFX/Blood/              # URP Decal 血液池与受击血雾 HUD
│   │   └── HotUpdateEntry.cs       # 热更新主入口
│   ├── HotUpdateDLL/               # 编译导出的热更 DLL 资产
│   ├── HybridCLR/                  # HybridCLR 配置文件
│   ├── Resource/                   # 经依赖闭包精简后的运行资产
│   │   ├── Animation/              # 角色动画片段
│   │   ├── Animator/               # Player / Zombie AnimatorController
│   │   ├── Audios/                 # 精选 56 个音效与 BGM（武器/人声/僵尸/血肉/菜单）
│   │   ├── Fonts/                  # HUD_CJK_Fallback_SDF 动态中文字体
│   │   ├── Materials/              # 地图、敌人专属、血液 Decal 等 URP 材质
│   │   ├── Other/                  # 保留的第三方模型与贴图依赖
│   │   ├── Prefab/                 # Player、Zombie、Zombie2、ZombiePlus、Boss
│   │   ├── Shaders/                # StencilMask、Silhouette、TacticalOverlay
│   │   ├── Textures/               # 血液贴图、HUD 血雾贴图
│   │   └── UI/                     # 主菜单原画/徽标与科幻 HUD 切图
│   ├── Scenes/                     # BootScene、Startmenu、Run 及烘焙 NavMesh 资产
│   ├── Settings/                   # URP 管线配置、PC/Mobile Renderer、后处理 Profile
│   ├── Tests/PlayMode/             # 15 个 PlayMode 集成测试套件（93 项测试）
│   ├── TextMesh Pro/               # TMP 资源与默认字体回退配置
│   ├── BundleCollectorSetting.asset
│   └── InputSystem_Actions.inputactions
├── docs/images/                    # README 游戏画面展示截图
├── Packages/manifest.json
├── ProjectSettings/
├── AGENTS.md                       # 工程架构约定与避坑指南
└── README.md
```

---

## 快速开始

1. **克隆仓库（请务必启用 Git LFS）**
   本项目中的 `.fbx`、`.png`、`.wav`、`.mp3`、`.ttf` 等二进制资产由 Git LFS 管理：
   ```bash
   git lfs install
   git clone <repository-url>
   cd 3D俯视角射击demo
   git lfs pull
   ```
2. **使用 Unity Hub 打开项目**
   选择 **Unity `6000.3.21f1`** 打开仓库根目录，等待首次资产导入与编译完成。
3. **运行游戏**
   - **完整热更新流程**：打开 `Assets/Scenes/BootScene.unity` 点击 Play（场景流转：`BootScene → Startmenu → Run`）。
   - **快速调试**：也可直接打开 `Assets/Scenes/Startmenu.unity` 或 `Assets/Scenes/Run.unity` 点击 Play（内置双模式加载回退，自动补全会话与 HUD）。
4. **热更新构建工具**
   通过顶部菜单使用 `AoT/Editor/HotUpdateBuildTools.cs` 提供的快捷项：
   - `Tools/HotUpdate/1. 配置 HybridCLR 与 YooAsset 收集器`
   - `HybridCLR/Generate/All`（生成最新 `link.xml`、`AOTGenericReferences.cs` 与裁剪 AOT DLL；完成后待域重载再执行下一步）
   - `Tools/HotUpdate/2. 编译热更 DLL 并拷贝到 HotUpdateDLL`
   - `Tools/HotUpdate/3. 构建 YooAsset 内置资源包 (OfflinePlayMode)`（输出至 `Assets/StreamingAssets/yoo/`）
   - 打包 Player 时以 `Assets/Scenes/BootScene.unity` 作为启动场景（`Startmenu` / `Run` 均从 `StreamingAssets/yoo/DefaultPackage` 热更加载）。

> **提示**：修改 `Run.unity` 中的 `/Map` 障碍物布局后，请重新烘焙 `NavMeshSurface` 并保存至 `Assets/Scenes/SampleScene/NavMesh-Navigation.asset`。

---

## 自动化测试

`Assets/Tests/PlayMode/` 包含 **15 个测试套件、共 93 项 PlayMode 集成测试**，通过 Unity `Window → General → Test Runner → PlayMode` 运行全部或单项测试：

| 测试文件 | 用例数 | 覆盖范围 |
| :--- | :---: | :--- |
| `ZombieStateMachinePlayModeTests.cs` | 14 | 僵尸 5 状态机、寻路绕障、隔墙射线校验与对象池复位 |
| `Phase1ExperiencePlayModeTests.cs` | 11 | 经验曲线、波次与基础体验闭环 |
| `TopDownCameraDeadZonePlayModeTests.cs` | 9 | 双锚点死区求解、前瞻防微动与边界裁剪 |
| `BloodEffectPlayModeTests.cs` | 7 | URP Decal 血液池化上限、淘汰与受击血雾 HUD |
| `WaveSpawnerPlayModeTests.cs` | 7 | 7 波时间表、双普通怪混刷、关底 Boss 出生与胜利清场 |
| `Phase3EscapeAndReadabilityPlayModeTests.cs` | 6 | 防围死软阻滞、主动冲刺、透视轮廓与可读性指示器 |
| `PlayerHudPlayModeTests.cs` | 6 | 局内 HUD 数值绑定、护盾展示、弹匣上限与换弹打断 |
| `PlayerVoiceAudioPlayModeTests.cs` | 5 | 玩家人声声道隔离、护盾吸收静音与死亡跨冻帧播放 |
| `UpgradeProgressionAndEpicPlayModeTests.cs` | 5 | 稀有度解锁门槛、史诗里程碑保底与觉醒联动 |
| `WeaponAudioPlayModeTests.cs` | 5 | 武器 6 声道音频池、空尾音截断与换弹中断 |
| `BossPlayModeTests.cs` | 4 | Boss Prefab 骨骼/材质规范、常驻霸体与头顶血条 |
| `Phase2PressureAndBossSkillsPlayModeTests.cs` | 4 | 精英压迫、Boss 冲锋/冲击波/狂暴弹幕技能循环 |
| `ZombiePlusPlayModeTests.cs` | 4 | 精英变异体体型、材质发光驱动与攻击霸体 |
| `NightLightingAndVisionConePlayModeTests.cs` | 3 | 夜景天空盒、12 盏路灯与 50° 照明锥硬件光隔离 |
| `StartMenuPlayModeTests.cs` | 3 | 主菜单选项切换、设置持久化与双模式切场 |

---

## 开源与免费素材致谢

感谢以下开源框架及免费第三方素材提供者（仓库已通过依赖闭包精简，仅保留实际引用到的资产）：

- **开源热更新框架**：
  - [HybridCLR](https://github.com/focus-creative-games/hybridclr) — 特性完备的 Unity C# 热更新方案
  - [YooAsset](https://github.com/tuyoogame/YooAsset) — 资源包管理与热更新框架
- **保留的第三方模型 / 贴图 / UI 素材包**：
  - `FreeTestCharacterAsuna`（玩家角色基础模型与部分贴图）
  - `NewPunch`（`Zombie` 普通僵尸模型）
  - `ZombieMale_AAB`（`Zombie2` 普通僵尸变体模型）
  - `Zombie_Mutant`（`ZombiePlus` 变异精英模型）
  - `Character BorshinWarrior`（`Boss` 关底首领模型）
  - `YughuesFreePavementsMaterials`（街区地面与环境 PBR 贴图）
  - `OccaSoftware`（准星贴图 `Crosshair_11.png`）
  - `Darth_Artisan`（场景树木模型 `Free_Trees`）
