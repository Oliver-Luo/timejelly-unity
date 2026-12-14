# Third-Party Assets & Provenance —《时空果冻 TimeJelly》Unity 源码仓

> **Repository**: `Oliver-Luo/timejelly-unity`（《时空果冻》v5.0.0 Unity 6 + SpatialAdapter 完整工程源码）  
> **Companion VibeLab Publish Repo**: [Oliver-Luo/timejelly](https://github.com/Oliver-Luo/timejelly)  
> **License**: MIT License — Copyright (c) 2026 Oliver-Luo  
> **Audit Date**: 2026-12-14

本文件透明列出本仓库所有原创代码/几何/贴图、AI 辅助生成资产以及官方 SDK 依赖的来源与许可协议。本仓库**不包含任何付费 Unity Asset Store 资源包、CC-BY-NC 冲突素材、自定义 HLSL 着色器、第三方版权音频/字体，或签名密钥/凭据**。

---

## 1. 原创代码与程序化资产（MIT）

| 类别 / Category | 仓库路径 / Path | 数量 / Count | 来源说明 / Provenance | 许可证 / License |
| --- | --- | --- | --- | --- |
| 运行时与编辑器 C# 源码 | `Assets/TimeJelly/Scripts/**`、`Assets/TimeJelly/Editor/TimeJellyV2Verifier.cs`、`Assets/Editor/TimeJellySceneBuilder.cs`、`Assets/Editor/TimeJellyProceduralAssets.cs` | 15 个 `.cs` | 作者 100% 原创（50 Hz 隔离物理因果引擎、3.15 MiB 零 GC 平铺姿态表、24 关 72 结局目录、零分配解析幽灵轨迹、SpatialAdapter 双相机烘焙器、24,000 次确定性 CI 验证套件） | MIT |
| 程序化 3D 网格与 SpatialAdapter 导出产物 | `Assets/TimeJelly/Generated/Meshes/*.asset`（含下文 1 件 Hero 古钟）、`Assets/StreamingAssets/SpatialAdapterExport/**` | 22 个源网格 + 40 个 `.glb` | 21 个道具/果冻壳/72 结局全息图鉴网格/单网格「过去自己」轮廓由 `TimeJellyProceduralAssets.cs` 程序化倒角烘焙（原点 Z 对称）；`SpatialAdapterExport/` 为 PICO `SpatialAdapter` 从本工程场景与 39 份共享材质自动导出的 `.glb` | MIT |
| 共享 URP 标准材质（0 自定义 HLSL） | `Assets/TimeJelly/Generated/Materials/*.mat` | 39 份材质（`<= 40` 预算；`0` 个 `.shader`/`.hlsl`） | 仅使用 Unity URP 内置 `Universal Render Pipeline/Lit` 与 `Unlit` 着色器及作者参数配置，严格满足 SpatialAdapter 零自定义 HLSL 要求 | MIT（配置）/ Unity Companion License（内置着色器） |
| 程序化图集与光学贴图 | `Assets/TimeJelly/Generated/Textures/*.png` | 6 张 PNG | 100% 由 `TimeJellyProceduralAssets.cs` 逐像素合成（`ChapterBackdropAtlas`、`CodexPaletteAtlas`、`ContactShadowDisc`、`JellyFresnelEdge`、`NowSliceGrad`、`PastSelfFresnel`） | MIT |
| 程序化空间音频 | `Assets/TimeJelly/Scripts/Visual/TimeJellyAudio.cs` | 0 个外部音频文件 | 100% 运行时通过 `AudioClip.Create` 合成（16 声部五声音阶玻璃音、磁带倒放刮擦、果冻弹性声、古钟金铃、悖论与击掌和弦），**0 个 `.wav`/`.ogg`/`.mp3`** | MIT |
| 空间字体 | 无内嵌字体文件 | 0 个 `.ttf`/`.otf` | 全部空间文本通过 PICO `SpatialAdapterNativeText` 调用系统原生字体渲染 | 系统内置 / OS Built-in |

---

## 2. AI 辅助生成的原创资产声明（MIT）

| 资产 / Asset | 仓库路径 / Path | 制作与处理流程 / Provenance | 许可证 / License |
| --- | --- | --- | --- |
| 英雄道具：11,740 面仿古青铜鎏金寺庙钟 | `Assets/TimeJelly/Generated/Meshes/BellDome.asset`<br>`Assets/TimeJelly/Generated/Textures/PBR/P3_TempleBell_{Base,Normal,MS}.png` | 作者通过 **PICO AI Generation Service** 定向生成原始 3D GLB 模型，经本地左手系坐标/法线/切线/UV V-flip/原点 Z 轴对称化导入，并解包烘焙 512×512 Base + OpenGL 单位法线 + 双协议 `MetallicSmoothness` 贴图；无任何第三方版权模型 | MIT（原创资产；PICO AI Generation Service 辅助生成声明） |
| 3 套博物馆级四章 PBR 沙盘材质贴图 | `Assets/TimeJelly/Generated/Textures/PBR/P3_{SlateTerrazzo,OiledWalnut,CarraraPorcelain}_{BaseMap,Normal,MetallicSmoothness}.png`（9 张 512×512 PNG） | 作者通过 AI 图像生成工具定向创作深板岩水磨石、沁油胡桃木、卡拉拉白大理石正交表面纹理，经本地 Python/PIL 光照均衡无缝化与 Sobel 法线/双协议金属粗糙度烘焙；无任何第三方图库版权 | MIT（原创美术；AI 辅助生成声明） |
| 应用图标 | `Assets/TimeJelly/Generated/AppIcon_1024.png` | 作者通过 AI 图像生成工具定向创作的 1024×1024 原创青色果冻与多米诺图标，无任何第三方商标或受保护形象 | MIT（原创美术；AI 辅助生成声明） |

---

## 3. 官方引擎、SDK 包与自动生成配置资产

### 3.1 Unity Package Manager 依赖（`Packages/manifest.json`）

以下包通过 Unity 官方 Registry 或 GitHub `Pico-Developer` 公开仓库按需拉取，**未将第三方 SDK 源码拷贝入 `Assets/`**：

| Package | 来源 / Source | 许可证 / License |
| --- | --- | --- |
| Unity 6 (`6000.3.25f1`) + URP `17.3.0` + XR Hands `1.7.3` + XR Interaction Toolkit `3.3.2` + XR Management `4.6.1` + Input System `1.20.1` + Built-in Modules | Unity Registry (`packages.unity.com`) | Unity EULA / Unity Companion License |
| `com.bytedance.pico.spatialadapter`、`com.bytedance.pico.xr` | `https://github.com/Pico-Developer/PICO-Unity-SDK.git` | PICO SDK EULA |
| `com.bytedance.ide.trae`、`com.bytedance.pico.mcp-extensions`（仅编辑器可选） | `https://github.com/Pico-Developer/*` | PICO / ByteDance Editor EULA |
| `com.unity.formats.usd`（PICO fork，仅编辑器） | `https://github.com/Pico-Developer/usd-unity-sdk.git` | Apache-2.0 |
| `com.plattar.unitygltf`（PICO fork，仅编辑器导出 `.glb`） | `https://github.com/Pico-Developer/gltf-exporter.git` | MIT |

### 3.2 工程内随 SDK/模板自动生成的标准配置文件

| 路径 / Path | 说明 / Description | 许可证 / License |
| --- | --- | --- |
| `Assets/Resources/PXR_PlatformSetting.asset`、`PXR_ProjectSetting.asset`、`PXR_DebuggerPanel.prefab` | PICO Unity XR SDK 默认配置与调试面板（`appID` 为空，无凭据） | PICO SDK EULA |
| `Assets/XR/**`、`Assets/XRI/**`、`Assets/Settings/**`、`Assets/Editor/SpatialAdapterExporterSettings.asset`、`Assets/InputSystem_Actions.inputactions` | Unity XR Management / XRI / URP / SpatialAdapter 标准工程配置资产 | Unity Companion License / PICO SDK EULA |
| `Assets/TutorialInfo/**`、`Assets/Readme.asset` | Unity 6 URP 空白模板附带的默认说明脚本（`Assets/TutorialInfo/Scripts/{Readme,Editor/ReadmeEditor}.cs`，仅编辑器展示，不随 APK 打包；已清理模板 `Layout.wlt` 中的本地路径残留） | Unity Companion License |

---

## 4. 安全与隐私自检声明

- **0 密钥 / 0 签名文件**：仓库不含任何 `.keystore`、`.jks`、密码或 API Token；`ProjectSettings.asset` 中 `androidUseCustomKeystore: 0` 且 `AndroidKeystoreName` / `AndroidKeyaliasName` 均为空（`TimeJellySceneBuilder.cs` 亦显式禁用自定义 keystore）。
- **0 个人路径 / 0 内网域名**：全仓扫描无 `/Users/` 本机路径、无个人邮箱、无外部网络请求或内网地址。
- **单文件体积安全**：最大单文件 `Assets/Scenes/TimeJellyMain.unity` 为 `1.28 MB`（远低于 GitHub 50 MB 阈值），无需 Git LFS。
