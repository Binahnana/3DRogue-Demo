# AGENTS.md

本项目为 Unity `6000.3.21f1`（URP + 新版 InputSystem）3D 俯视角射击 Demo，采用 **HybridCLR + YooAsset 3.0.7** 热更新架构，并已安装 `com.unity.pipeline`（支持 Unity MCP 实时操控）。

## 程序集与目录边界

- `Assets/AoT/`（`AoT.asmdef` / `AoT.Editor.asmdef`，命名空间 `Game.AoT`）：启动引导、资源更新与 HybridCLR 加载器；构建工具菜单位于 `Tools/HotUpdate/`。
- `Assets/HotUpdate/Runtime/`（`HotUpdate.asmdef`，命名空间 `Game.HotUpdate`）：所有玩法业务代码放于此目录，不手写 `.meta`，通过 Unity 刷新自动生成。
  - `FSM/`（命名空间 `Game.HotUpdate.FSM`）：通用有限状态机基础层（`IState`、`StateBase`、`StateMachine`），供玩家、后续敌人与 NPC 复用。
  - `Player/`：玩家控制器、输入（含 `Space/Shift` 主动冲刺）、脊柱瞄准补偿、动画桥接（`PlayerAnimatorBridge`）、上下文（`PlayerStateContext`）、生命组件（`PlayerHealth`，实现 `IDamageable`，默认无敌帧 `0.8s`）、可读性指示器（`PlayerVisibilityIndicator`，独立世界容器顶层脚底环与 `Player` 层归属）及 `States/Locomotion/`、`States/Action/` 双通道状态类。
  - `Combat/`：通用伤害接口（`IDamageable`、`DamageInfo`）、玩家-敌人硬碰撞过滤协调器（`CharacterCollisionFilter`）、武器与弹道（`PistolWeapon`、`BulletProjectile`）、程序化电弧特效（`ChainLightningVisual`，必须使用 `sharedMaterial` 防克隆泄漏）及敌人负面状态（`EnemyStatusEffect`）；`PistolWeapon` 命中后自动查找 `IDamageable` 扣血并派发 `OnBulletHit`，暴露 `InfiniteReserveAmmo`、`OnReloadCanceled` 及 `SetMagazineSize(...)` 供 HUD 与升级系统联动。
  - `Enemy/`：独立波次导演（`WaveSpawner`、`WaveConfig`、`DefaultWaveTable`）、底层对象池与安全选点刷怪器（`EnemySpawner`、`EnemySpawnEntry`、`ISpawnedEnemy`、`EnemySpawnTracker`）、`Boss/` 关底阶段技能与程序化预警弹幕（`BossSkillController`、`BossTelegraphVisual`），以及 `Zombie/` 单通道僵尸状态机（`ZombieController`、`ZombieStateContext`、`ZombieAnimatorBridge`、`ZombieEliteVisualFeedback` 与 `States/` 5 状态类）。
  - `Progression/`：玩家经验值（`PlayerExperience`）、血包掉落（`HealthPickupSpawner`）与肉鸽升级系统（`Upgrade/`：`DefaultUpgradeTable`、`UpgradeRoller`、`PlayerUpgradeState`、`LevelUpFlowController`）。
  - `UI/`：主菜单模块（`MainMenu/`：`StartMenuController`、`StartMenuItemView`、`StartMenuVisualAssets`，配套背景与透明徽标资产位于 `Assets/Resource/UI/MainMenu/`）、局内常驻 HUD（`PlayerHudController`）、波次/Boss 顶部血条与开局指引（`WaveHudController`/`WaveHudFactory`）、构筑/合成/设置三页签菜单（`HudUtilityMenuController`/`HudUtilityMenuFactory`，含返回主菜单）、升级三选一面板（`LevelUpPanelController`/`LevelUpPanelFactory`、`UpgradeCardView`）、胜负统一结算面板（`DeathMenuController`/`DeathMenuFactory`，含返回主菜单）、准星控制器（`CrosshairCursorController`）、程序化切角样式库（`SciFiMenuStyle`）及敌人世界空间血条（`EnemyWorldHealthBar`，`DefaultExecutionOrder(120)` 晚于 `TopDownCamera` 执行 Billboard）。
  - `VFX/Blood/`：偏写实暗红血液表现系统（`BloodEffectManager` 环形池化 URP Decal 与 3D 血肉音效、`BloodDecalInstance`、`ZombieBloodFeedback`、`PlayerDamageVignetteHUD`）；`HotUpdate.asmdef` 已补充引用 `Unity.RenderPipelines.Universal.Runtime`、`UnityEngine.UI` 与 `Unity.TextMeshPro`。
  - `Camera/`、`Core/`：俯视角中心死区跟随摄像机套件（`TopDownCamera`、`CameraDeadZoneSettings`、`CameraDeadZoneSolver`、`CameraWorldBounds`、可选调试叠加层 `CameraDeadZoneDebugOverlay`）与会话引导（`GameSession`）。
- `Assets/Tests/PlayMode/`（`Game.Tests.PlayMode.asmdef`，受 `UNITY_INCLUDE_TESTS` 约束不打入热更包）：PlayMode 集成测试，可通过 Unity MCP `test_run`（`mode: "playmode"`）运行。

## 角色状态机约定

- **双通道并行状态机**：`PlayerController` 装配并驱动两个独立状态机：
  - **移动通道（下半身）**：`Idle` / `Move` / `Dead`（`PlayerLocomotionStateId`）。
  - **动作通道（上半身）**：`Aim` / `Shoot` / `Reload` / `Hit` / `Dead`（`PlayerActionStateId`）。受击 `Hit` 仅作用于动作通道（打断换弹），不锁死移动通道。
- **单一职责边界**：
  - 所有 `Animator` 参数驱动统一收口到 `PlayerAnimatorBridge`，对应 `Assets/Resource/Animator/PlayerAnimator.controller` 既有参数（`MoveX`、`MoveY`、`Shoot`、`Reload`、`Hit`、`IsDead`）。
  - `PistolWeapon` 仅负责弹药数据、开火冷却、子弹对象池与音画表现，不直接操作 `Animator`；换弹倒计时与空弹匣自动换弹由动作状态机驱动。
- **外部接入入口**：
  - `PlayerHealth` 已预挂于 `Player.prefab`（并与 `PlayerExperience` 一并在 `GameSession` 自动兜底），受击时统一驱动 `PlayerController.TriggerHit()`、`NotifyDamagedEscapeGrace(...)` 与 `SetDead(true)`，并支持临时护盾（`CurrentShield` / `AddShield` / `OnShieldChanged`，上限 `50% MaxHealth`，受击优先吸收，如应急绷带溢出治疗转化）；`ZombieStateContext.TryApplyMeleeHit()` 检测到目标为 `PlayerHealth` 时不再重复调用 `TriggerHit()`，避免同帧双次受击硬直与血雾叠加。状态变更可通过 `OnLocomotionStateChanged` / `OnActionStateChanged` 订阅。
- **防围死脱困与主动冲刺约定**：
  - 玩家 `CharacterController` 与所有存活敌人非 Trigger 碰撞体通过 `CharacterCollisionFilter` 调用 `Physics.IgnoreCollision` 解除硬阻塞（**保留**敌人 `CapsuleCollider.isTrigger = false` 以兼容子弹与射线检测；PhysX 在禁用再启用 Collider 后会重置忽略关系，因此在 `ZombieController.OnEnable` / `OnSpawnedFromPool` / `ZombieStateContext.SetCollidersEnabled(true)` 后必须调用 `RefreshEnemyColliders`）。移动时叠加零 GC 怪群软阻滞（仅作用于当帧位移向量，确保有输入时沿输入方向净移速恒 ≥ 70%）。
  - 玩家支持 `Space / Left Shift` 主动冲刺（`TryTriggerDash`，`0.22s / 15.5m/s / CD 3.2s`，全程无敌、不写入持久水平速度防滑冰过冲、推开近身非 Boss 僵尸）；真实受击（不含血之契约 `ConsumeHealthNonLethal`）触发 `0.8s` 无敌与脱困宽限/轻度推怪，外推统一走 `ZombieController.ApplyExternalPush`（独立于 FSM、不打断状态且默认忽略 Boss）。
- **玩家遮挡透视与预警渲染层级约定**：
  - User Layer 6 固定为 `Player`。`Assets/Settings/PC_Renderer.asset` 与 `Mobile_Renderer.asset` 均按严格顺序配置了两个 `RenderObjects` Feature：**先 `PlayerVisibleStencilMask`**（`Game/URP/PlayerStencilMask`，`LEqual` 写入 Stencil Ref 4）**后 `PlayerOccludedSilhouette`**（`Game/URP/PlayerSilhouette`，`Greater` 且 `Stencil != 4` 绘制冰青透视轮廓），防止空旷处自身自遮挡发蓝；三款自定义 Shader（`PlayerStencilMask`、`PlayerSilhouette`、`TacticalOverlay`）均已加入 `GraphicsSettings.m_AlwaysIncludedShaders`。
  - 渲染队列层级：Boss 贴地预警（`3050`, `LEqual`）→ Boss 透视边框/蓄力前缘（`3100`, `ZTest Always`）→ Boss 能量弹（`3120`）→ 玩家脚底定位环与瞄准箭头（`PlayerVisibilityIndicator`，`3150/3155`, `ZTest Always`，独立根容器不污染玩家节点）。

## 敌人生成与肉鸽成长约定

- **10 分钟波次刷怪与底层对象池分层**：
  - `WaveSpawner` 负责 10 分钟（600s）7 波递进节奏（`DefaultWaveTable.CreateWaves()`，移速曲线 `1.08× → 1.88×`，第 7 波杂兵上限收紧至 `14` 且 Boss 技能释放期间暂停补刷小怪）与三轨调度（普通 `Zombie` + 第 2 波起周期精英 `ZombiePlus` + 第 10 分钟仅刷一次的关底 Boss），追踪玩家移动方向以在第 2 波起执行前方扇区包抄截击（贴墙自动回退全向选点），派发 `OnWaveChanged` / `OnBossSpawned` / `OnBossDefeated`（HybridCLR 安全自定义委托），并同时响应 `WaveSpawner.SetPaused(true)` 与 `EnemySpawner.SetSpawningPaused(true)` 暂停。击败关底 Boss 后自动停刷、调用 `EnemySpawner.DespawnAllActiveEnemiesExcept(...)` 清场小怪并触发结算面板「作战胜利」模式；`LevelUpFlowController` 守卫 `IsBossDefeated` 防止 Boss 死亡经验弹出三选一抢占胜利屏。
  - `EnemySpawner` 在 `WaveSpawner` 接管时置 `_externalDriveOnly = true` 退居底层服务，提供 Prefab/YooAsset 双模式加载、对象池预热复用、场地边界夹紧 + NavMesh 投影 + 防卡墙环形/定向扇区选点（`TryFindRingSpawnPosition` / `TryFindDirectionalRingSpawnPosition` / `SpawnById`）与经验结算；直开场景下的辅助 UI/流程兜底绑定按 `_boundAuxiliaryPlayer` 幂等单次执行（避免高频刷怪重绑清零统计），并提供 `SetAutoBootstrapGameUi(false)` 供隔离单元测试关闭自动弹窗暂停。`SampleScene` 的 `/EnemySpawner` 已同时挂好 `EnemySpawner`（`Zombie` + `ZombiePlus` + `Boss`）与 `WaveSpawner`，`GameSession` 会优先绑定并启动 `WaveSpawner`。
  - **正式 Boss 与占位回退协议**：`SampleScene` 的 `/EnemySpawner` 已配置正式 `"Boss"` 条目（`Assets/Resource/Prefab/Boss.prefab`，YooAsset 地址 `"Boss"`，`weight = 0`，`prewarmCount = 1`）。`WaveSpawner` 在第 7 波（600s）检测到 `EnemySpawner.HasReadyEntry("Boss")` 时直接刷出正式 Boss（按 `wave.hpMultiplier` 与 `wave.speedMultiplier * _bossSpeedFactor` 缩放，不再叠乘占位倍率）；仅当关卡/测试省略 `"Boss"` 条目时才回退 `ZombiePlus` 占位倍率（`_placeholderBossHpFactor = 4.0`、`_placeholderBossScaleMultiplier = 1.35`、`_placeholderBossSpeedFactor = 0.85`），回池时 `ZombieController` 自动还原 `_baseLocalScale` 与移速。
- **未来敌人 AI / 血量接入协议**：敌人组件实现 `ISpawnedEnemy`（`OnSpawnedFromPool(EnemySpawnContext)` / `OnDespawnedToPool()`）即可零耦合拿到目标玩家、生命/移速/缩放倍率、`IsElite`/`IsBoss` 标记与追踪器；敌人死亡时调用 `EnemySpawnTracker.NotifyKilled()` 自动扣减存活数、回池、结算经验并派发 `EnemySpawner.OnEnemyKilled`（若改掉落经验宝石，可将 `_grantExpOnEnemyKilled` 设为 `false` 并监听 `OnEnemyKilled` 在 `deathPosition` 生成掉落物）。
- **经验值与升级队列**：`PlayerExperience` 由 `GameSession`（或直开场景时的 `EnemySpawner`）自动补挂在玩家身上，支持单次跨多级升级、`PendingLevelUpCount` / `ConsumePendingLevelUp()` 待选卡队列及经验获取倍率词条（`ResetProgression()` 默认还原局内倍率）。
- **Zombie 状态机与导航装配**：
  - `ZombieController` 实现 `ISpawnedEnemy` 与 `IDamageable`，驱动单通道 5 状态机（`Idle` / `Chase` / `Attack` / `Hit` / `Dead`），由 `ZombieAnimatorBridge` 统一驱动 `Assets/Resource/Animator/ZombieAnimator.controller`（参数：`MoveSpeed`、`Attack`、`Hit`、`IsDead`；当前使用 Humanoid 占位动作，可直接替换为专属僵尸 Clip）。
  - 寻路支持 **NavMeshAgent 优先（带脱网节流自愈）+ 无 NavMesh 安全 XZ 降级移动**；`SampleScene` 的 `/Navigation` 挂载 `NavMeshSurface`（`Volume (0,2,0) / (44,10,44)`，`PhysicsColliders`，烘焙数据落盘于 `Assets/Scenes/SampleScene/NavMesh-Navigation.asset`），`/Map` 已挂 `NavMeshModifier`（`Not Walkable` + `applyToChildren` 避免矮花坛/掩体顶面生出可行走面），`/Player` 已挂 `NavMeshModifier`（`ignoreFromBuild` 防挖洞），Humanoid `agentClimb = 0.4`。**修改 `/Map` 障碍物布局后必须重烘 `NavMeshSurface` 并持久化保存至 `NavMesh-Navigation.asset`**。
  - 近战进入攻击与命中结算统一通过 `ZombieStateContext.HasClearMeleeLineToTarget()`（`y + 0.55m` 射线，忽略 Trigger、双方自身及其他僵尸）阻止隔薄墙停步与隔墙扣血，确保僵尸继续沿 NavMesh 绕障。
  - `ZombieDeadState` 先禁用寻路/碰撞体并派发 `OnDied`，待死亡延迟后调用 `EnemySpawnTracker.NotifyKilled()` 回池与结算经验；复用时在 `OnSpawnedFromPool` 中满血、恢复碰撞体、Warp NavMesh、`SnapToLocomotionImmediate()` 复位动画姿态并派发 `ZombieController.OnReset` 供视觉与血条无顺序依赖地复位。
  - **精英强化版 `ZombiePlus.prefab`**：路径 `Assets/Resource/Prefab/ZombiePlus.prefab`（YooAsset 地址 `"ZombiePlus"`，已作为精英条目接入 `SampleScene` 的 `/EnemySpawner`）；`1.25×` 体型、复用 `ZombieController` 与 `ZombieAnimator`（`applyRootMotion = false`）、高血高伤 + 攻击霸体（`_canInterruptAttackOnHit = false`）+ 抗击退 + `Monster` 重型音效；使用独立 URP Lit 材质 `Assets/Resource/Materials/Enemies/Mat_ZombiePlus_Elite.mat`（必须保持 `_EMISSION` 开启，否则 `ZombieEliteVisualFeedback` 通过 `MaterialPropertyBlock` 写入 `_EmissionColor` 不生效），并挂 `EliteHealthBarCanvas`（`EnemyWorldHealthBar`，无 `GraphicRaycaster`、全部关闭 `raycastTarget`、独立子节点 `BarRoot` 控显隐）。
  - **正式关底 `Boss.prefab`**：路径 `Assets/Resource/Prefab/Boss.prefab`（YooAsset 地址 `"Boss"`，模型 `Assets/Resource/Other/Character BorshinWarrior/meshes/BorshinWarriorLow2.fbx` 已改为 Humanoid 并经显式 22 骨映射 + T-Pose 校正，重导时切勿改回 Generic 或丢弃 T-Pose 骨架对齐，否则双臂会穿胸）；根缩放 `(2.2, 2.2, 2.2)`、13 个 Renderer 全部使用 URP Lit 材质（`BODY` 绑定开启 `_EMISSION` 的 `Assets/Resource/Materials/Enemies/Mat_Boss_Body.mat`，`ZombieEliteVisualFeedback` 仅驱动 `BODY` 以保留发光红眼 `eyes.mat` 与金属护甲原色）；复用 `ZombieController` 与 `ZombieAnimator`（`applyRootMotion = false`）、开启全程常驻霸体 `_immuneToHitStagger = true` 与攻击霸体 `_canInterruptAttackOnHit = false`（防手枪连射无限硬直控死）、高避障优先级（`NavMeshAgent.avoidancePriority = 20`）、`BossHealthBarCanvas` 头顶血条，并已预挂 `BossSkillController`（毁灭冲锋、裂地冲击波与 50% 血狂暴二阶段 8 向能量弹，经 `ZombieController.SetExternalActionLocked` / `SetInnateSpeedMultiplier` 与普通状态机及空尖减速正交协同）。**避坑**：Boss 地面预警/冲击波/弹幕由 `BossTelegraphVisual` 运行时创建于独立根级世界容器，切勿把额外 `Renderer` 静态挂进 `Boss.prefab` 子节点（会破坏 `BossPlayModeTests` 严格 13 Renderer 断言），且初始技能宽限冷却 `_initialSkillDelay = 2.8s` 避免出生即抢占普通追击状态。

## 俯视角中心死区摄像机约定

- **双锚点分离架构**：`TopDownCamera` 将**逻辑死区锚点**（`_deadZoneAnchor`，由无 GC 静态求解器 `CameraDeadZoneSolver` 驱动）与**平滑焦点**（`_smoothedFocus`）分离，确保玩家在死区内移动时相机零漂移、越界时贴边推框且停步不过冲；支持矩形/圆形、世界 XZ/视口占比双模式、硬边界防出屏、可选静止自动回中与 `CameraWorldBounds` 地图裁剪。
- **瞄准前瞻防死区微动**：`TopDownCamera` 计算鼠标瞄准前瞻时以 `_deadZoneAnchor`（而非玩家瞬时位置）为基准，避免鼠标不动时玩家在死区内移动触发相机微动。
- **场景与会话双入口兼容**：`SampleScene` 的 `/Main Camera` 已挂载 `TopDownCamera` 并绑定 `/Player`（同时开启 `_autoFindPlayer`）；经 `BootScene` -> `GameSession` 启动时会复用已有组件并调用 `SetTarget` + `SnapToTarget()`。修改 `TopDownCamera` 时保留既有 `[SerializeField]` 字段与公开签名。

## 血液表现与 URP Decal 约定

- **URP Decal 渲染配置**：`Assets/Settings/PC_Renderer.asset` 与 `Mobile_Renderer.asset` 均已启用 `DecalRendererFeature`（`Automatic` / `AlbedoNormal`）。本项目 URP 17.3 原生 Decal Shader 名称为 `Shader Graphs/Decal`，其纹理属性为 `Base_Map`、`Normal_Map`、`Normal_Blend` 与 `_DrawOrder`（**不是** `_BaseMap`）。
- **低耦合血液联动与环形上限**：`ZombieController.OnHitEffect`（自定义委托）与 `OnDied` 由 `Zombie.prefab` 上的 `ZombieBloodFeedback` 桥接至场景级 `BloodEffectManager`，采用薄投影盒（地面深 `0.22m`、墙面深 `0.30m`）防止血迹糊满路过角色全身，并通过 `_maxActiveDecals` 环形上限淘汰最旧血迹实现零 GC。
- **受击血雾 HUD**：`SampleScene` 现有 `Canvas` 下 `PlayerDamageVignette` 挂载 `PlayerDamageVignetteHUD`（全屏拉伸、`raycastTarget = false`、默认 `_tintColor = Color.white` 避免压黑暗红贴图、`alpha = 0` 时自动关闭 `Image` 防 Overdraw），直开场景自动找玩家、`BootScene` 入口由 `GameSession` 显式调用 `BindPlayer`。

## 局内 HUD 与 TMP 中文字体约定

- **场景流转与主菜单约定**：主玩法场景已由 `SampleScene.unity` 更名为 `Assets/Scenes/Run.unity`，新增主菜单场景 `Assets/Scenes/Startmenu.unity`；Build Settings 顺序为 `BootScene -> Startmenu -> Run`，YooAsset `DefaultPackage/Scene` 分组与 `HotUpdateBuildTools` 均同步注册 `Startmenu.unity` 与 `Run.unity`。`HotUpdateEntry.StartGame()` 优先加载 `Startmenu`，由 `StartMenuController` 与 `HotUpdateBootstrap`（`EnterGameplayScene` / `ReturnToStartMenu`）完成双模式切场（YooAsset 优先，直开场景时回退 `SceneManager`）；局内设置与主菜单设置共享 `PlayerPrefs` 键 `"GameSettings.MasterVolume"`。
- **Canvas 缩放与层级隔离**：`Run` 的 `/Canvas` 使用 `Scale With Screen Size (1920×1080, Match=0.5)`；`/Canvas/GameplayHUD` 挂载独立子 `Canvas` 隔离高频数值重绘并挂载 `PlayerHudController`（所有非交互节点关闭 `raycastTarget`，动态数值文本禁用 `enableAutoSizing` 且采用值缓存避免每帧 GC）。运行时科幻玻璃 UI 按 `sortingOrder` 分层隔离：`WaveHudOverlay (25，无 GraphicRaycaster)` → `HudUtilityBar (40)` → `LevelUpPanel (50)` → `HudUtilityMenuOverlay (60)` → `DeathMenuOverlay (70)`；`CrosshairCursorController.OnDisable()` 同步隐藏 `RawImage` 防止弹出面板时残留蓝色准星。
- **波次/Boss 血条与构筑选卡联动**：`WaveHudController` 展示顶部波次标题/存活时间/击杀数（与 `DeathMenuController.GetAccurateKillCount()` 保持一致口径，Boss 击败当帧立即同步含 Boss 击杀）、独立醒目的「下一波怪物刷新倒计时 / 关底 Boss 降临倒计时」（最后 10 秒警示脉动）、左下角「冲刺 [SPACE]」冷却槽、切波/狂暴/高危横幅、底部开局键位指引与关底 Boss 专属顶部血条（激活时自动调用 `EnemyWorldHealthBar.SetSuppressedByHud(true)` 隐藏 Boss 世界血条，精英世界血条在屏幕上缘及顶部/右上角 UI 禁区自动避让）；`HudUtilityMenu` 提供「当前构筑（`移动速度` 与 `常驻减伤` 独立分行，死亡面板激活时守卫禁止打开）/ 合成说明（永久可见 `Scrollbar` + 可解锁优先排序）/ 游戏设置」三页签；`LevelUpFlowController` 支持初始 3 次免费刷新（每推进 1 波 +1、自动排除上一轮卡片）、应急绷带 `<70%` 血量阈值与溢出转护盾、Lv.2 稀有/Lv.5 纯史诗里程碑保底及卡片觉醒联动线索（5 分钟前前置齐备提示 `05:00` 解锁）。`UpgradeRoller` 采用「等级 + 波次/时间（50/50）」SmoothStep 进度稀有度曲线，且强制**神话词条满 5 分钟（`300s`）解锁**、**传说词条满 Lv.6 且 3 分钟（`180s`）解锁**（单手最多 1 张传说、Lv.5/10/15 史诗里程碑保底、前期压低史诗出率并延后觉醒前置加权至中后期、后期温和封顶）；`PlayerUpgradeState` 多来源动态伤害加成统一经 `RefreshBonusDamageMultiplier()` 汇总（切勿在单个 Buff 结束时直接写 `SetBonusDamageMultiplier(1f)` 互覆盖），且 `ChainLightning` 电弧必须使用处刑弹斩杀前的正常伤害源，严禁传导 `9999` 斩杀值。
- **双入口绑定与升级扩展**：`PlayerHudController` 支持直开 `SampleScene` 自动查找/补绑与 `BootScene` -> `GameSession.BindPlayer(...)` 显式注入；右下角复用 `Assets/Resource/UI/Light theme spritesheet 2.png` 中的 `LT Handgun 4`（uGUI `Image`，勿直接拖入 `SpriteRenderer`），无限备弹显示 `12 / ∞` 并支持 `PistolWeapon.SetMagazineSize(...)` 动态刷新弹匣上限，换弹被受击打断时通过 `PistolWeapon.OnReloadCanceled` 立即清除换弹状态，护盾大于 0 时在血量文本右侧附加青色 `+{shield}`（无护盾时保持原格式）。
- **TMP CJK 动态回退字体**：已导入 TMP Essentials；中文与 `∞` 符号由 `Assets/Resource/Fonts/HUD_CJK_Fallback_SDF.asset`（动态 SDFAA、`1024×1024`、采样 `44` / 边距 `5`、`m_ClearDynamicDataOnBuild = true`，已同时注册至 `TMP_Settings.fallbackFontAssets` 与 `LiberationSans SDF.fallbackFontAssetTable`）提供。若重建 TMP 动态字体资产，必须将 `material` 与 `atlasTextures[0]` 通过 `AssetDatabase.AddObjectToAsset` 挂入 `.asset` 防止重载变粉。**避坑**：该回退字体不含装饰符 `✦`（`\u2726`）或 Emoji（如 `⚠`），新增 UI 文案统一使用中文标点与 ASCII 字符避免渲染成 `□`。

## HybridCLR 与序列化避坑

- **禁止在 `HotUpdate` 中以热更枚举或值类型作为 AOT 泛型参数**：例如 `Dictionary<HotEnum, T>`、`EqualityComparer<HotEnum>`、`Action<HotEnum, HotEnum>` 或 `Action<DamageInfo>` 可能在真机 IL2CPP 下引发 AOT 泛型补充元数据问题。`StateMachine<TStateId, TContext>` 已通过 `keySelector` 映射为 `int` 键配合 `Dictionary<int, ...>` 以及自定义委托规避该问题，扩展状态机与事件时请保持此模式。
- **保持 `Assets/Resource/Prefab/` 下 YooAsset 地址唯一**：`BundleCollectorSetting` 对 `Assets/Resource/Prefab` 使用 `AddressByFileName` 且开启 `SupportExtensionless`，该目录**仅放置 `.prefab` 资产**，切勿将同名的 `.fbx` 模型直接放于此目录（`Zombie.fbx` 已保 GUID 移回原模型目录），否则会与 `Zombie.prefab` 产生 `"Zombie"` 地址冲突。
- **保持 `Player.prefab` 序列化兼容**：修改 `PlayerController` 或 `PistolWeapon` 时，避免重命名或删除已有 `[SerializeField]` 字段，防止 `Assets/Resource/Prefab/Player.prefab` 丢失引用。
- **状态机生命周期销毁**：`MonoBehaviour.OnDestroy` 中停止状态机应调用 `Stop(notifyExit: false)`，避免死亡状态下销毁对象时触发 `Dead.OnExit` 产生复活副作用。
