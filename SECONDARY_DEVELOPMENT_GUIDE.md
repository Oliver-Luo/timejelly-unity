# 二次开发指南 · Secondary Development Guide —《时空果冻 TimeJelly》

> **Target Engine**: Unity 6 (`6000.3.25f1`) + URP `17.3.0` + PICO Unity Spatial (`SpatialAdapter`)  
> **Companion VibeLab Publish Repo**: [Oliver-Luo/timejelly](https://github.com/Oliver-Luo/timejelly)

本指南面向希望复用《时空果冻》隔离式 50 Hz 因果物理引擎、3.15 MiB 零 GC 时间切片回放表、72 结局可达性与 24,000 次确定性校验器，或 0 自定义 HLSL 的 PICO `SpatialAdapter` Shared/Full 双空间沙盘搭建流程的开发者。

---

## 1. 环境准备与打开工程 / Opening in Unity 6

1. 安装 **Unity 6000.3.25f1**（勾选 Android Build Support + OpenJDK + Android SDK & NDK）。
2. 克隆本仓库并在 Unity Hub 中以项目目录打开（需已安装 Git，Unity Package Manager 会自动拉取 `Packages/manifest.json` 中的 `PICO-Unity-SDK` `SpatialAdapter`/`XR` 与 `gltf-exporter`）。
3. 打开主场景 `Assets/Scenes/TimeJellyMain.unity`，或通过顶部菜单直接构建与校验：
   - `TimeJelly -> 1. Verify All 24 Levels (72 Endings)`（`TimeJellySceneBuilder.VerifyAllLevels`）
   - `TimeJelly -> 2. Build Scene Only`（`TimeJellySceneBuilder.BuildSceneOnly`）
   - `TimeJelly -> 4. Run Full v2.0.0 CI Verifier (1000x Determinism)`（`TimeJellyV2Verifier.RunAllChecks`）
   - `TimeJelly -> 5. Run Quick v2.0.0 CI Verifier (25x Determinism)`（`TimeJellyV2Verifier.RunQuickVerify`）

---

## 2. 复用核心模块 / Reusing Core Modules

### 模块 A：隔离 50 Hz 因果物理重算与零 GC 时间切片回放

- **路径**：
  - 因果仿真引擎：`Assets/TimeJelly/Scripts/Sim/CausalPhysicsEngine.cs`
  - 平铺零 GC 姿态表：`Assets/TimeJelly/Scripts/Sim/PoseTimelineTable.cs`
  - 零 PhysX 解析幽灵轨：`Assets/TimeJelly/Scripts/Sim/AnalyticGhostArc.cs`
  - 核心数据结构：`Assets/TimeJelly/Scripts/Sim/TimeJellyTypes.cs`
- **架构特点**：
  - `CausalPhysicsEngine` 在独立 `LocalPhysicsMode.Physics3D` 物理场景中预分配 24 Box + 6 Sphere 代理刚体，支持每 `0.5 s` 缓存一个物理检查点（共 `17` 个检查点）、每帧 `<= 3.8 ms` 均摊步进、`[0.25x .. 2.0x]` 双向时间膨胀与 2-Pass 因果回环（Bootstrap Loop / Grandfather Paradox）。
  - `PoseTimelineTable` 启动时一次性分配 `492 对象 × 240 关键帧 @ 30 Hz × 28 B = ~3.15 MiB` 连续数组（`CompactPose`），时间轴拖曳为纯 `O(1)` 查表 + **0 B GC**，并内置编辑前/后双轨迹对比缓冲（`CaptureCurrentAsGhost`）。
  - `AnalyticGhostArc` 用 32 步纯算术解析积分预测落点，完全不触碰 PhysX 状态，确保开启/关闭预览轨时的仿真结果 100% 比特一致。

### 模块 B：24 关 × 3 结局（72 结局）数据驱动目录与图鉴

- **路径**：
  - 关卡目录：`Assets/TimeJelly/Scripts/Sim/TimeJellyLevels.cs`
  - 图鉴状态机：`Assets/TimeJelly/Scripts/Sim/TimeJellyCodex.cs`
- **新增自定义关卡方式**：
  1. 在 `TimeJellyLevels.CreateAllLevels()` 中参照 `BuildDominoBridgeLevel`、`BuildStretchGateLevel` 或 `BuildCausalLoopLevel` 新增一条 `LevelSpec`，同时声明 `canonicalEdit`（金铃解）与 `paradoxEdit`（悖论解）。
  2. 运行 `TimeJelly -> 1. Verify All 24 Levels (72 Endings)`，自动确认初始状态必得 `Miss`、`canonicalEdit` 在 `<= 120 ms` 内触发 `Bell` 且不超胶囊/碰撞池上限、`paradoxEdit` 必触发 `Paradox`。

### 模块 C：0 自定义 HLSL 的 SpatialAdapter Shared / Full 双空间沙盘构建器

- **路径**：
  - 双空间场景烘焙器：`Assets/Editor/TimeJellySceneBuilder.cs`
  - 程序化 2 段倒角网格与四章贴图烘焙：`Assets/Editor/TimeJellyProceduralAssets.cs`
  - 运行时舞台控制器：`Assets/TimeJelly/Scripts/Visual/TimeJellyStageController.cs`
- **复用要点**：
  - 场景内预置 **2 个 `SpatialCamera`**（1 个 `Unconstrained` 用于 Full Space，1 个 `Constrained` 配 `TimeJellySharedVolumeConfig.asset` 用于 Shared Space 桌案窗），运行期按 `SpaceMode` 无缝切换且零动态 `Instantiate()`。
  - 全场景 **0 个自定义 `.shader`/`.hlsl`**，所有视觉层次均通过 39 份共享 URP Lit/Unlit 材质（`<= 40` 预算）、程序化 2 段倒角顶点 AO 网格、UV 偏移四章色板图集与双协议 `512×512` 线性 PBR 贴图实现，可直接被 `SpatialAdapter` 导出为 `.glb` 并在系统空间中以 `60 FPS` 稳定渲染。

---

## 3. 运行自动化编辑器验证 / Running Automated Verification

在终端通过 Unity Batchmode 无头运行快速或全量确定性门禁（macOS 示例路径，请按本机 Unity 安装位置调整）：

```bash
UNITY_BIN="/Applications/Unity/Hub/Editor/6000.3.25f1/Unity.app/Contents/MacOS/Unity"

# 1. 快速 CI 门禁（场景与 SpatialAdapter 约束 + 24 关 72 结局可达性 + 0 B GC + 25x 确定性校验）
"$UNITY_BIN" -batchmode -quit -nographics \
  -projectPath "$(pwd)" \
  -executeMethod TimeJelly.Editor.TimeJellyV2Verifier.RunQuickVerify \
  -logFile -

# 2. 完整 CI 门禁（24 关 × 1,000 次 = 24,000 次全确定性哈希校验 + 全套 SpatialAdapter / Fresnel / 源码卫生门禁）
"$UNITY_BIN" -batchmode -quit -nographics \
  -projectPath "$(pwd)" \
  -executeMethod TimeJelly.Editor.TimeJellyV2Verifier.RunAllChecks \
  -logFile -

# 3. 仅验证 24 关 × 3 结局（72/72 Miss / Bell / Paradox）物理可达性与 120ms 预算
"$UNITY_BIN" -batchmode -quit -nographics \
  -projectPath "$(pwd)" \
  -executeMethod TimeJelly.Editor.TimeJellySceneBuilder.VerifyAllLevels \
  -logFile -
```

验证通过后日志将输出 `[TimeJellyV2Verifier] ALL V2.0.0 GATES PASSED`，覆盖：
- `2` 个 `SpatialCamera`（Full + Shared）、`39 <= 40` 共享材质、`0` 自定义 HLSL、`0` `LineRenderer`、`codexDrawCalls <= 2`；
- `24/24` 关卡与 `72/72` 结局（Miss / Bell / Paradox）全部可达；
- `PoseTimelineTable` 与 `AnalyticGhostArc` 严格 `0 B` 托管堆分配；
- `24,000 / 24,000` 次仿真终态哈希 100% 比特一致。

---

## Quick English Summary

1. **Open**: Install **Unity `6000.3.25f1`** with Android Build Support, open this repo folder in Unity Hub, and let UPM resolve `Packages/manifest.json` (`PICO-Unity-SDK` SpatialAdapter + URP).
2. **Reuse**: Copy `Assets/TimeJelly/Scripts/Sim/` for an isolated 50 Hz deterministic `PhysicsScene` replay engine with 17 incremental checkpoints, a 3.15 MiB zero-GC `PoseTimelineTable`, and a zero-PhysX `AnalyticGhostArc`; refer to `TimeJellySceneBuilder.cs` and `TimeJellyProceduralAssets.cs` for a 0-HLSL Dual-Space (Shared + Full) `SpatialAdapter` diorama architecture.
3. **Verify**: Run `TimeJelly -> 5. Run Quick v2.0.0 CI Verifier (25x Determinism)` or `-executeMethod TimeJelly.Editor.TimeJellyV2Verifier.RunAllChecks` in batchmode to verify all 72 endings, zero-GC playback, and 24,000 bit-identical PhysX runs.
