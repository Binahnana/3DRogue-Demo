# AGENTS.md

本项目为 Unity `6000.3.21f1`（URP + 新版 InputSystem）3D 俯视角射击 Demo，采用 **HybridCLR + YooAsset 3.0.7** 热更新架构，并已安装 `com.unity.pipeline`（支持 Unity MCP 实时操控）。

## 程序集与目录边界

- `Assets/AoT/`（`AoT.asmdef` / `AoT.Editor.asmdef`，命名空间 `Game.AoT`）：启动引导、资源更新与 HybridCLR 加载器；构建工具菜单位于 `Tools/HotUpdate/`。
- `Assets/HotUpdate/Runtime/`（`HotUpdate.asmdef`，命名空间 `Game.HotUpdate`）：所有玩法业务代码放于此目录，不手写 `.meta`，通过 Unity 刷新自动生成。
  - `FSM/`（命名空间 `Game.HotUpdate.FSM`）：通用有限状态机基础层（`IState`、`StateBase`、`StateMachine`），供玩家、后续敌人与 NPC 复用。
  - `Player/`：玩家控制器、输入、脊柱瞄准补偿、动画桥接（`PlayerAnimatorBridge`）、上下文（`PlayerStateContext`）及 `States/Locomotion/`、`States/Action/` 双通道状态类。
  - `Combat/`：武器与弹道（`PistolWeapon`、`BulletProjectile`）。
  - `Camera/`、`Core/`：俯视角跟随摄像机（`TopDownCamera`）与会话引导（`GameSession`）。

## 角色状态机约定

- **双通道并行状态机**：`PlayerController` 装配并驱动两个独立状态机：
  - **移动通道（下半身）**：`Idle` / `Move` / `Dead`（`PlayerLocomotionStateId`）。
  - **动作通道（上半身）**：`Aim` / `Shoot` / `Reload` / `Hit` / `Dead`（`PlayerActionStateId`）。受击 `Hit` 仅作用于动作通道（打断换弹），不锁死移动通道。
- **单一职责边界**：
  - 所有 `Animator` 参数驱动统一收口到 `PlayerAnimatorBridge`，对应 `Assets/Resource/Animator/PlayerAnimator.controller` 既有参数（`MoveX`、`MoveY`、`Shoot`、`Reload`、`Hit`、`IsDead`）。
  - `PistolWeapon` 仅负责弹药数据、开火冷却、子弹对象池与音画表现，不直接操作 `Animator`；换弹倒计时与空弹匣自动换弹由动作状态机驱动。
- **外部接入入口**：
  - 生命/受击系统通过 `PlayerController.TriggerHit(float? durationOverride = null)` 与 `PlayerController.SetDead(bool isDead)` 驱动状态切换；状态变更可通过 `OnLocomotionStateChanged` / `OnActionStateChanged` 订阅。

## HybridCLR 与序列化避坑

- **禁止在 `HotUpdate` 中以热更枚举作为 AOT 泛型值类型参数**：例如 `Dictionary<HotEnum, T>`、`EqualityComparer<HotEnum>`、`Action<HotEnum, HotEnum>` 可能在真机 IL2CPP 下引发 AOT 泛型补充元数据问题。`StateMachine<TStateId, TContext>` 已通过 `keySelector` 映射为 `int` 键配合 `Dictionary<int, ...>` 以及自定义委托 `StateChangedHandler` 规避该问题，扩展状态机时请保持此模式。
- **保持 `Player.prefab` 序列化兼容**：修改 `PlayerController` 或 `PistolWeapon` 时，避免重命名或删除已有 `[SerializeField]` 字段，防止 `Assets/Resource/Prefab/Player.prefab` 丢失引用。
- **状态机生命周期销毁**：`MonoBehaviour.OnDestroy` 中停止状态机应调用 `Stop(notifyExit: false)`，避免死亡状态下销毁对象时触发 `Dead.OnExit` 产生复活副作用。
