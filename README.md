# 终焉防线（Final Perimeter）

![Built with Gemini](https://img.shields.io/badge/Built%20Entirely%20by-Gemini-4285F4?style=for-the-badge&logo=googlegemini&logoColor=white)
![Unity](https://img.shields.io/badge/Unity-6000.3.21f1-000000?style=flat-square&logo=unity)
![URP](https://img.shields.io/badge/URP-17.3-222222?style=flat-square)
![HotUpdate](https://img.shields.io/badge/HotUpdate-HybridCLR%20%2B%20YooAsset%203.0.7-2EA043?style=flat-square)
![Platforms](https://img.shields.io/badge/Platforms-Windows%20%7C%20Android-3DDC84?style=flat-square&logo=android&logoColor=white)

> [!IMPORTANT]
> **声明：此项目全由 Gemini 实现。** 涵盖架构设计、热更新集成、玩法与 Boss AI、UI 视觉、夜景光影、音效隔离及 16 套（99 项）PlayMode 自动化测试。

一款基于 **Unity 6000.3.21f1（URP）** 打造的 3D 俯视角肉鸽生存射击 Demo。玩家将在冷蓝夜色中依托 50° 战术照明锥迎战 10 分钟 7 波尸潮与双阶段关底 Boss，支持 PC 与 Android 双端游玩。

---

## 游戏画面展示

### PC 端

| 主菜单界面 | 夜景实战与战术 HUD |
| :---: | :---: |
| ![主菜单界面](docs/images/menu.jpg) | ![夜景实战与战术 HUD](docs/images/battle.jpg) |
| 末日主视觉，集成开始、图鉴与设置入口 | 50° 战术照明锥、定位环与血迹贴花 |

| 肉鸽升级三选一 | 局内构筑与设置菜单 |
| :---: | :---: |
| ![肉鸽升级三选一](docs/images/levelup.jpg) | ![局内构筑与设置菜单](docs/images/settings.jpg) |
| 分级词条选卡、觉醒线索与免费刷新 | 构筑总览、音量、全屏与多档分辨率 |

### Android 真机

| 虚拟双摇杆实战 | 升级三选一（安全区适配） |
| :---: | :---: |
| ![Android 真机实战](docs/images/mobile-battle.jpg) | ![Android 真机升级三选一](docs/images/mobile-levelup.jpg) |
| 双段瞄准连发摇杆与加粗曳光弹 | 挖孔屏适配、防误触保护与纯触屏提示 |

---

## 核心亮点

- **俯视角射击与机动**：上下半身双通道动作解耦，支持无敌帧战术冲刺、防围死软阻滞，搭配双层加粗曳光弹与 HDR 枪口焰。
- **10 分钟 7 波尸潮 & 双阶段 Boss**：双普通怪变体混刷与精英压迫，关底 Boss 拥有冲锋、冲击波及半血狂暴弹幕与贴地预警，击败后自动清场结算。
- **肉鸽构筑**：内置 44 项词条与 9 套双前置神话觉醒，涵盖元素 DoT、暴击、连锁电弧、护盾转化及里程碑保底。
- **夜景视听表现**：50° 战术照明锥与硬件光隔离、墙后冰青遮挡轮廓、URP Decal 血迹池、声道隔离音效及常态 / Boss 动态 BGM。
- **PC / Android 双端适配**：键鼠与虚拟双摇杆自适应切换，支持挖孔屏安全区适配、触控专属 UI 布局与升级防误触。
- **热更新与质量保障**：采用 HybridCLR + YooAsset 3.0.7 架构，配套 16 套（99 项）PlayMode 自动化集成测试。

---

## 操作方式

| 平台 | 移动 | 瞄准 / 射击 | 换弹 | 冲刺 | 菜单 / 设置 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **PC 键鼠** | `WASD` / 方向键 | 鼠标瞄准，左键连发 | `R` | `Space` / `Shift` | `Tab` / `Esc` |
| **Android 触屏** | 左半屏虚拟摇杆 | 右摇杆轻推瞄准、推满连发 | 右下换弹按钮 | 右下冲刺按钮 | 右上菜单 / 设置按钮 |

> 主菜单支持 `W` / `S` / 方向键 / 鼠标悬停切换，`Enter` / `Space` / 点击确认，`Esc` 返回。

---

## 快速运行

1. **启用 Git LFS 克隆仓库**
   ```bash
   git lfs install
   git clone <repository-url>
   cd 3Drogue-Demo
   git lfs pull
   ```
2. **打开项目**：使用 **Unity `6000.3.21f1`** 打开仓库根目录，等待首次资产导入完成。
3. **启动游玩**：打开 `Assets/Scenes/BootScene.unity` 点击 Play 体验完整热更新流程（也可直开 `Startmenu.unity` 或 `Run.unity` 快速调试）。
4. **发布打包**：打包 PC / Android Player 前，执行菜单 `Tools/HotUpdate/5. 一键准备当前平台发布资源` 即可自动生成当前平台内置资源包。

> 更多架构约定、热更新构建细节、避坑指南与自动化测试说明，请查阅 [AGENTS.md](AGENTS.md)。

---

## 致谢

- **开源框架**：[HybridCLR](https://github.com/focus-creative-games/hybridclr)、[YooAsset](https://github.com/tuyoogame/YooAsset)
- **第三方免费素材**：`FreeTestCharacterAsuna`、`NewPunch`、`ZombieMale_AAB`、`Zombie_Mutant`、`Character BorshinWarrior`、`YughuesFreePavementsMaterials`、`OccaSoftware`、`Darth_Artisan`
