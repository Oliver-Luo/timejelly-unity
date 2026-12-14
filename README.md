# 时空果冻 · TimeJelly — Unity 6 完整开源源码仓

> **v5.0.0 · PICO Space Program 2026（Unity 空间应用创作赛道）** · Unity 6 (`6000.3.25f1`) + PICO Unity Spatial (`SpatialAdapter`)  
> **VibeLab Android 发布与评审仓**：[Oliver-Luo/timejelly](https://github.com/Oliver-Luo/timejelly) · **二次开发指南**：[SECONDARY_DEVELOPMENT_GUIDE.md](SECONDARY_DEVELOPMENT_GUIDE.md) · **资产来源与许可**：[THIRD_PARTY_ASSETS.md](THIRD_PARTY_ASSETS.md)

本仓库为《时空果冻 TimeJelly》的 **MIT 开源 Unity 6 完整工程源码**（包含 `Assets/`、`Packages/`、`ProjectSettings/` 与预烘焙 `SpatialAdapterExport/` GLB，不含 `Library/`、APK 或任何签名密钥）。如需直接查看实机预览截图、3 分钟评审指令或一键构建 VibeLab 发布包，请访问发布主仓 [Oliver-Luo/timejelly](https://github.com/Oliver-Luo/timejelly)。

---

## 核心可复用开源模块 / Top Reusable Open-Source Modules

| 模块 / Module | 源码路径 / Relative Path | 核心技术亮点 / Highlights |
| --- | --- | --- |
| **1. 隔离 50 Hz 确定性因果物理引擎** | [`Assets/TimeJelly/Scripts/Sim/CausalPhysicsEngine.cs`](Assets/TimeJelly/Scripts/Sim/CausalPhysicsEngine.cs)<br>[`Assets/TimeJelly/Scripts/Sim/AnalyticGhostArc.cs`](Assets/TimeJelly/Scripts/Sim/AnalyticGhostArc.cs) | 独立 `LocalPhysicsMode.Physics3D` 物理场景、17 个 `0.5 s` 增量检查点、双向 `[0.25×..2.0×]` 时间膨胀、2-Pass 因果回环（Bootstrap / Paradox）求解与零 PhysX 扰动解析幽灵轨 |
| **2. 3.15 MiB 零 GC 时间切片平铺姿态表** | [`Assets/TimeJelly/Scripts/Sim/PoseTimelineTable.cs`](Assets/TimeJelly/Scripts/Sim/PoseTimelineTable.cs) | 启动一次分配 `492 对象 × 240 关键帧 @ 30 Hz` 连续 `CompactPose` 数组，时间轴前后拖曳严格 `O(1)`、`0 B` GC，内置编辑前后幽灵轨对比缓冲 |
| **3. 24 关 × 72 结局纯数据关卡与图鉴** | [`Assets/TimeJelly/Scripts/Sim/TimeJellyLevels.cs`](Assets/TimeJelly/Scripts/Sim/TimeJellyLevels.cs)<br>[`Assets/TimeJelly/Scripts/Sim/TimeJellyCodex.cs`](Assets/TimeJelly/Scripts/Sim/TimeJellyCodex.cs) | 4 章（拨动 / 拉伸 / 回环 / 步入时间）24 关共 72 个物理可达结局（Miss / Bell / Paradox），含 L24 跨时空与「过去的自己」击掌终章与图鉴持久化 |
| **4. 0 自定义 HLSL 的 Shared/Full 双空间沙盘烘焙器** | [`Assets/Editor/TimeJellySceneBuilder.cs`](Assets/Editor/TimeJellySceneBuilder.cs)<br>[`Assets/Editor/TimeJellyProceduralAssets.cs`](Assets/Editor/TimeJellyProceduralAssets.cs)<br>[`Assets/TimeJelly/Scripts/Visual/TimeJellyStageController.cs`](Assets/TimeJelly/Scripts/Visual/TimeJellyStageController.cs) | 严格 `0` 自定义 HLSL、`0` `LineRenderer`、`39 <= 40` 共享 URP 材质、2 个 `SpatialCamera`（Full Space + Shared Space 桌案窗）与程序化 2 段倒角顶点 AO 网格/四章 PBR 沙盘 |
| **5. 72 结局可达性与 24,000 次确定性 CI 验证套件** | [`Assets/TimeJelly/Editor/TimeJellyV2Verifier.cs`](Assets/TimeJelly/Editor/TimeJellyV2Verifier.cs) | 命令行无头校验 `72/72` 结局可达性、24 关 × 1,000 次 = `24,000` 次比特一致物理哈希、0 B GC 拖曳、`codexDrawCalls <= 2` 与 SpatialAdapter 材质/纹理门禁 |

---

## 工程规模一览 / Repository Snapshot

- **Unity 版本**：Unity 6 (`6000.3.25f1`) + URP `17.3.0` + PICO Unity Spatial (`SpatialAdapter`)
- **核心脚本**：`15` 个原创 C# 源码文件（含 2 个 Unity URP 模板说明脚本共 `17` 个 `.cs`）
- **自定义着色器**：**`0` 个 `.shader`/`.hlsl`**（100% 兼容 PICO SpatialAdapter 零自定义着色器管线）
- **资产洁净度**：0 外部字体、0 外部音频、0 付费资源包、0 密钥与本机路径，全仓约 `9.3 MiB`（无需 Git LFS）

---

## 快速开始 / Quick Start

1. 使用 **Unity 6000.3.25f1**（含 Android Build Support）打开本仓库目录，等待 Unity Package Manager 自动解析 `Packages/manifest.json`。
2. 打开 `Assets/Scenes/TimeJellyMain.unity`，或在 Unity 顶部菜单依次执行：
   - `TimeJelly -> 1. Verify All 24 Levels (72 Endings)`
   - `TimeJelly -> 5. Run Quick v2.0.0 CI Verifier (25x Determinism)`
3. 完整 24,000 次确定性无头验证命令与二次开发复用方法请查看 [SECONDARY_DEVELOPMENT_GUIDE.md](SECONDARY_DEVELOPMENT_GUIDE.md)。

---

## PICO Space Program 2026 四部曲 · Project Portfolio

| 作品 / App | 赛道 / Track | 发布与源码仓库 / Repositories |
| --- | --- | --- |
| 《穿窗》ChuanChuang | PICO Spatial | [Oliver-Luo/chuanchuang](https://github.com/Oliver-Luo/chuanchuang)（含完整 Kotlin 源码与 `EXTENDING.md`） |
| 《阈界 LIMEN》 | 沉浸内容 / OpenXR | 发布仓 [Oliver-Luo/limen-vr](https://github.com/Oliver-Luo/limen-vr) · Unity 源码仓 [Oliver-Luo/limen-vr-unity](https://github.com/Oliver-Luo/limen-vr-unity) |
| **《时空果冻》TimeJelly** | Unity Spatial | 发布仓 [Oliver-Luo/timejelly](https://github.com/Oliver-Luo/timejelly) · **Unity 源码仓 *(本仓)*** |
| 《榫卯》SunMao | PICO Spatial | [Oliver-Luo/sunmao](https://github.com/Oliver-Luo/sunmao) |

## License

Released under the [MIT License](LICENSE). See [THIRD_PARTY_ASSETS.md](THIRD_PARTY_ASSETS.md) for full asset & SDK provenance.
