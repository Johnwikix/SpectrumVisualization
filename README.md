[**English**](README.en.md) | **中文**

<div align="center">
  <img src="Assets/spectrumLogo.png" alt="LightRhymes 映律图标" width="160">

  <h1>LightRhymes 映律</h1>

  <p><strong>让每一次鼓点都看得见</strong></p>

  <h3>首款将原生 DXR 实时路径追踪、同步歌词与实时音频响应融入同一场景的 Windows 动态壁纸应用</h3>

  <p>
    基于 WinUI 3 / Win2D / D3D12 / ComputeSharp 的 Windows 音频可视化应用<br>
    WASAPI 环回 · 四种可视化效果 · HDR10 · 多显示器壁纸
  </p>

  <p>
    <a href="https://github.com/Johnwikix/LightRhymes"><img src="https://img.shields.io/badge/GitHub-Johnwikix%2FLightRhymes-181717?logo=github" alt="GitHub"></a>
    <img src="https://img.shields.io/badge/C%23-WinUI_3-purple?logo=dotnet" alt="C# / WinUI 3">
    <img src="https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet" alt=".NET 11">
    <a href="LICENSE.txt"><img src="https://img.shields.io/badge/License-AGPL--3.0-blue" alt="AGPL-3.0 License"></a>
    <img src="https://img.shields.io/badge/Platform-Windows_10%2F11-0078D4?logo=windows" alt="Windows 10/11">
  </p>

  <img src="doc/pic/rayscape-cruise-night.jpg" width="100%" alt="光迹万象的海上邮轮在晴夜亮起舷窗，甲板屏显示同步歌词">
  <p><em>光迹万象 · 海上邮轮。窗格响应音乐，甲板屏显示同步歌词。</em></p>

</div>

---

## 目录

- [核心特性](#核心特性)
- [下载与安装](#下载与安装)
- [演示](#演示)
- [社区](#社区)
- [贡献与构建](#贡献与构建)
- [许可与致谢](#许可与致谢)

---

## 核心特性

### 四种可视化效果

- **极光之环（Aurora Ring，默认）**是基于 Win2D 的 SDR 频谱小组件。频谱采用 SMTC 专辑封面配色，节拍触发涟漪圆环，封面随低音缩放。
- **音域回响（Sonic Topography）**在独立的 D3D12 + ComputeSharp 渲染线程中绘制起伏地形、节拍涟漪与流星粒子，支持 SDR 和 HDR10。
- **辞曲新境（Folia）**是基于 D3D12 的 GPU 歌词舞台，提供 18 种歌词模式、5 种动态背景和 5 种封面滤镜。支持封面配色与预设主题、关键词着色，以及舞台字体、缩放和字重设置。烟岚的几何背景和镜台的渐变跟唱默认开启。
- **叠印**让歌词沿弧面滚动、翻页或迎面展开。镜头跟着歌声移向重音，彩色字影向外扩散，句尾拉远展示整句。
- 辞曲新境仅显示当前歌词模式的专属设置。各窗口可独立选择音频响应档位和凝彩、商籁、叠印通用的镜头动效。新窗口默认开启商籁的胶片与镜头后处理、镜台的当前字漂移。
- **光迹万象（Rayscape）**是独立的硬件路径追踪效果。便利店街角、加油站停车场、九龙城寨酒吧和海上邮轮均可显示同步歌词，支持小组件和多显示器壁纸模式。

### 光迹万象的硬件路径追踪

- **硬件要求**为 DXR Tier 1.0 与 Shader Model 6.3。支持 DXR 1.1 和 Shader Model 6.5 的设备可使用内联射线查询。设置页显示硬件能力与实际运行的降噪和重建状态。
- **四套布景**可手动选取或按歌曲自动选择。街区有车辆、发光招牌、雨地积水和玻璃反射。邮轮带波浪驱动的船体运动、甲板歌词屏，两舷客舱窗格随频谱点亮。资源规格见 [布景资产说明](External/Folia/Machi/README.md)。
- **时段与天气**支持跟随设备时钟、四分钟昼夜循环、固定时段，以及晴、雨、雪、雾。太阳和月亮轨迹按设备日期计算。在「通用 → 高级」开启「使用精准地理位置」后，动态时段可用 Windows 坐标。开关默认关闭，关闭或定位不可用时，使用北纬 30° 和系统标准时区的中央经线。坐标仅在内存中使用。
- **降噪**默认自动选择，兼容设备优先使用 DLSS Ray Reconstruction，其余设备使用 NRD。也可手动选择 NRD、DLSS Ray Reconstruction 或无降噪。光线重建失败时可回退 NRD。
- **独立画质**默认开启，渲染比例为 **67%**。抗锯齿在 NRD 或无降噪路径下按 GPU 能力自动选择 DLSS、FSR 3.1 或 XeSS，超分不可用时回退 FXAA。已保存的选项继续生效。
- **镜头与采样**提供 28–105 mm 焦距（默认 55 mm）、1–16 SPP（默认 1）和 1–32 次最大反弹（默认 8），色散、景深和泛光可单独开关。加载场景时直接呈现首张 DXR 渲染帧，耗时较长时显示等待提示。

### 歌词匹配与 GPU 字形

- 「通用 → 歌词来源」支持关闭在线匹配、切换译文和选择来源，也可导入文本歌词并按 0.1 秒校正当前歌曲。手动选择和时间偏移按窗口保存，清理缓存会保留这些选择。

- 根据 SMTC 的歌曲信息匹配歌词。播放来源为 Sincerus 溯音时，优先按其设置只读获取歌词，再按允许的来源查找 LightRhymes 映律缓存和网络。在线来源依次为 QQ 音乐逐字、酷狗逐字、网易云音乐逐行和 LRCLIB。支持 KRC、QRC、LRC、TTML，以及译文和播放器配置的时间偏移。
- 「通用 → 歌词来源」可重新匹配，就绪后卡片下方显示 Sincerus 溯音、LightRhymes 映律缓存或在线匹配。网络歌词缓存默认开启，只保存成功结果，缓存目录在各窗口的「通用 → 歌词缓存」中设置。
- 极光之环和音域回响可显示底部同步字幕。字幕字体与 12–48 px 字号在「通用」中独立设置，辞曲新境的舞台字体另有 50–200% 缩放和 100–900 字重。
- GPU 字形采用带边缘纠错和高斯阴影的半精度 MTSDF，跨歌曲复用图集，必要时在后台回退 CPU 生成。辞曲新境在后台用 C# 准备歌曲的排版和动画，场景就绪后整组切换。

### 抗锯齿与时域重建

- D3D12 效果共用 **1–100% 渲染比例**和全局画质设置。抗锯齿可选关闭、FXAA 3.11、SMAA 1x、XeSS、FSR 3.1 或 DLSS，DLSS 可选择 J / K / L / M 模型。超分初始化失败时可回退 FXAA，并保留保存的选择。
- 公共输出流水线负责 SDR / HDR10 亮度映射、PQ / sRGB 编码与抖动。光迹万象将路径追踪场景的降噪和重建接到这条输出流水线。
- 构建时预编译内置 HLSL。「通用 → 着色器管理」可清除并重建缓存，渲染线程在安全边界重新加载。

### HDR10 输出与硬件探测

- 白点和峰值亮度范围均为 80–4000 nit。应用按窗口所在显示器探测 HDR 能力，必要时回退 SDR。
- 用户意图（开关）与实际输出状态（HdrStatus）分离，设置页可直接看到当前显示器在 HDR10 / SDR / Unavailable / Failed 之间的实际状态。

### 多窗口、壁纸和托盘

- 从托盘的「设置」进入「窗口管理」，可以新建、重命名、显示、隐藏和关闭可视化窗口，也可为每个窗口选择显示器、切换小组件与壁纸或调整锁定。这些窗口各自保存效果、画质、位置与外观。
- 壁纸绘制在目标显示器的桌面图标下方，每台显示器同时使用一个壁纸窗口。显示器断开时回退小组件，重新连上后可恢复壁纸。同屏最大化或全屏窗口完整覆盖壁纸时自动暂停渲染。
- 托盘的各窗口菜单可切换效果与壁纸模式。小组件支持悬停显示标题栏、全屏和锁定穿透点击。

### 设置与诊断

- 初次打开可选择场景和联网歌词偏好。托盘可暂停或恢复全部窗口，也可切换节能模式。
- 从托盘或设置侧栏打开「全局快捷键」。总开关默认关闭。启用后，**Ctrl+Alt+Shift+P** 暂停或恢复全部窗口，**Ctrl+Alt+Shift+W** 切换最近操作窗口的壁纸模式。可更改或清除组合，也可为节能模式、打开设置和切换效果分配快捷键。
- 鼠标移到窗口顶部可显示按钮。按 **Ctrl+,** 打开设置，**Ctrl+←/→** 切换效果，**L** 锁定，**F** 切换全屏，**Esc** 退出全屏。可从托盘解除锁定或退出壁纸。
- 「通用 → 场景预设」可收藏、导入导出或将当前效果应用到其他窗口。「窗口管理 → 更多」可复制所选窗口或将上次移除的窗口恢复为小组件。
- 「关于」提供[官网](https://johnwikix.github.io/sincerus-lightrhymes/lightrhymes)、[使用指南](https://johnwikix.github.io/sincerus-lightrhymes/guide/lightrhymes)、[常见问题](https://johnwikix.github.io/sincerus-lightrhymes/faq/lightrhymes)和商店许可刷新。尚未取得完整许可时可在此购买支持开发。

- 设置侧栏可以切换编辑目标。每个窗口有通用、极光之环、音域回响、辞曲新境和光迹万象五个分类。「关于」位于侧栏底部。界面提供中文和英文。
- 通用页集中配置 HDR、渲染比例、抗锯齿、垂直同步、歌词来源、字幕和精准定位。刷新率默认 60，预设最高 240，也可取消应用帧率上限。
- 调试覆盖层显示渲染与提交速率、CPU 和 GPU 时间、硬件占用、功耗、温度、显存、渲染尺寸及实际重建模式。

---

## 下载与安装

<div align="center">

| Microsoft Store (推荐) | 手动安装 |
| :---: | :---: |
| <a href="https://apps.microsoft.com/detail/9PL2DSHJ79W7"><picture><source media="(prefers-color-scheme: dark)" srcset="https://get.microsoft.com/images/zh-cn%20dark.svg"><img src="https://get.microsoft.com/images/zh-cn%20light.svg" width="200" alt="从 Microsoft Store 获取 LightRhymes 映律"></picture></a><br>[LightRhymes 映律 · Microsoft Store](https://apps.microsoft.com/detail/9PL2DSHJ79W7) | **从源码构建 Release NativeAOT**：见下方 [贡献与构建](#贡献与构建) |

商店版本以 MSIX 分发，由 Microsoft Store 提供更新。项目清单声明最低版本为 Windows 10 1809（10.0.17763.0），仅 x64。光迹万象另有 DXR 硬件要求。

</div>

### 定价与支持

**LightRhymes 映律的获取方式即将调整：Microsoft Store 页面将加入付费选项。**

- **免费试用不设期限。** 试用不是限时活动，可以长期使用，不会到期失效。
- **试用版与付费版完全一致。** 功能、画质、HDR 与壁纸能力、更新节奏都相同，不含水印、时长限制、功能裁剪或画质降级。
- **付费仅表示支持作者。** 商店收费只用于支持这个项目的持续开发和维护，不代表解锁额外内容。想支持就付费，想正常使用就选试用，两者体验相同。
- **从源码构建不受影响。** 依 AGPL-3.0 自行构建的版本不涉及商店定价。

<div align="center">

**[变更记录](doc/Changelog.md) · [设计与验证](doc/design/) · [许可证](LICENSE.txt)**

</div>

---

## 演示

新窗口默认以 720×720 小组件打开，尺寸按目标显示器工作区调整。可在窗口管理或托盘的窗口菜单中切换壁纸模式。

以下为 OBS 实录的完整 1920×1080 静帧。HDR 画面已转换为 SDR 供网页查看。

### 光迹万象 · DXR 路径追踪

#### 海上邮轮

![晴天日落下的邮轮、起伏的海面和甲板歌词屏](doc/pic/rayscape-cruise.jpg)

#### 便利店街角

![便利店场景中的雨水、路面倒影、发光灯箱与同步歌词](doc/pic/rayscape-convenience-store.jpg)

#### 加油站停车场

![黄昏下的加油站、车辆、湿润路面与灯牌](doc/pic/rayscape-gas-station.jpg)

#### 九龙城寨酒吧

![九龙城寨酒吧的霓虹街道与场景歌词](doc/pic/rayscape-kowloon-bar.jpg)

### 辞曲新境 · 歌词舞台

#### 镜台

![镜台模式中的逐字渐变歌词与浮动几何体](doc/pic/folia-diorama.jpg)

#### 烟岚

![烟岚模式中的几何背景与漂移歌词](doc/pic/folia-fume.jpg)

#### 商籁

![商籁模式中的发光字形、圆形舞台与动态标线](doc/pic/folia-sonnet.jpg)

#### 雾笺

![雾笺模式中透过雾面显现的手写歌词](doc/pic/folia-nebbia.jpg)

#### 钟摆

![钟摆模式中的圆盘、轨迹线与歌词](doc/pic/folia-pendolo.jpg)

#### 花火

![花火模式中的胶片边框、歌词和绽放光迹](doc/pic/folia-hanabi.jpg)

### 实时频谱与窗口管理

#### 音域回响

![音域回响的紫色地形和音频驱动的亮色起伏](doc/pic/sonic-topography.jpg)

#### 极光之环

![极光之环的圆形频谱、专辑封面和同步字幕](doc/pic/aurora-ring.jpg)

#### 窗口管理

![当前的窗口管理页，显示两个可视化窗口及小组件与壁纸模式切换](doc/pic/window-management.jpg)

---

## 社区

项目默认采用静态检查、构建和离屏探针验证。实机显示、交互、音频设备和壁纸验收由用户自行完成。[验证约定](AGENTS.md) · [验证记录](doc/verification/README.md)

提交 Issue 或反馈：

- 仓库：[Johnwikix/LightRhymes](https://github.com/Johnwikix/LightRhymes)
- 镜像（[设置页](View/WindowSettingsPage.xaml) 中提供）：[Gitee](https://gitee.com/people_1/win-ex-spectrum-test)

---

## 贡献与构建

### 开发环境

- Windows 10 1809 (10.0.17763.0) 及以上，**x64 only**
- .NET 11 SDK，项目目标为 `net11.0-windows10.0.26100.0`
- Visual Studio 2026 + Windows App SDK / C++ 工作负载（构建原生桥时需要 VS 2026 C++ x64 工具集 v145 和 Windows SDK）
- PowerShell 7

### Debug 构建

```powershell
dotnet build WinExSpectrumTest.csproj -c Debug -r win-x64 -p:Platform=x64 -p:WindowsPackageType=None -p:PublishAot=false
```

### Release NativeAOT 发布

```powershell
dotnet publish WinExSpectrumTest.csproj -c Release -r win-x64 -p:Platform=x64 `
    -o .\bin\publish\win-x64 `
    -p:PublishAot=true -p:PublishTrimmed=true -p:PublishReadyToRun=false `
    -p:WindowsPackageType=None -p:AppxPackage=false `
    -p:GenerateAppxPackageOnBuild=false -p:EnableMsixTooling=false `
    -p:AppxPackageSigningEnabled=false
```

上述命令发布供直接运行的自包含版本，入口为 `bin/publish/win-x64/Spectrum.exe`。构建会携带原生重建桥、厂商 SDK 运行库与许可、msdfgen 字形辅助库，以及 `ShaderCache/` 下的预编译着色器。

- 复用已构建桥：`-p:SkipReconstructionNativeBuild=true`
- 只构建空间 AA 版本：`-p:EnableVendorReconstruction=false`（先用干净输出目录）

### 校验厂商 SDK 与构建原生桥

```powershell
./External/Upscalers/Restore.ps1 -VerifyOnly
./Native/Reconstruction/Build.ps1
```

`-VerifyOnly` 校验仓库中 SDK 文件的 SHA-256。需要补齐缺失文件时，运行不带参数的 `Restore.ps1`，脚本按固定的官方提交恢复。

### 仓库约定（详见 `AGENTS.md`）

- 修改渲染线程、音频管线、设置体系或本地化后必须重跑对应离屏探针或 Release NativeAOT 发布。
- 任何功能改动在 `doc/Changelog.md` 顶部追加一条记录。
- 默认代码质量与审查标准见 `AGENTS.md` 末尾。

### 离屏探针（独立项目，从主工程排除）

```
doc/verification/
├─ AudioProbe.csproj            # NativeAOT WASAPI 采样率回退与采集节奏验证
├─ AuroraProbe/                 # 极光之环频谱镜像 / 接缝差验证
├─ AuroraRenderProbe/           # 极光之环封面 / 文字过渡实绘制
├─ HdrProbe/                    # HDR / SR / 空间与时域 AA / Folia 歌词离屏回归
├─ WallpaperOcclusionProbe/     # 全屏 / 最大化遮挡几何回归
└─ desktop.ps1, ui-test.ps1,
   wallpaper-*.ps1              # 桌面 / 状态 / 壁纸 / 托盘回归脚本
```

详情见 [`doc/verification/README.md`](doc/verification/README.md) 与 [`doc/design/gpu-effects-quality-aa.md`](doc/design/gpu-effects-quality-aa.md)。

---

## 许可与致谢

本项目采用 **[GNU AGPL-3.0 许可证](LICENSE.txt)**。辞曲新境的歌词模式、动态背景、分镜与配色算法改编自 [folia-major](https://github.com/chthollyphile/folia-major)。其中文闪（Wenflash）另改编自 [Zilux2](https://github.com/KaFuuChino2006/Zilux2)：设置默认值、封面配色、强调词与共享美术按 MIT 使用（许可见 `External/Folia/Zilux2-LICENSE.txt`），字面布局、时序、相机与装饰实现改编自其 AGPL-3.0 前端源码。切歌、换字体、改视口时，应用在后台用 C# 生成规划，D3D12 按帧读取规划并运行 HLSL。分发或通过网络提供修改版时，须按 AGPL-3.0 提供对应的完整源码。

花火目录、雾笺图标、文闪美术与町景资源的生成入口，以及历史逐像素对照所需的基线，见[资源来源说明](External/Folia/NOTICE.md)。

### 引用与灵感

上游原版脚本保存在源码仓库供同步和回归比对。Spectrum 实现了各模式的 D3D12 渲染器、MTSDF 字形管线、HDR 输出、SMTC 与歌词适配，以及光迹万象的 DXR 后端和 NRD / DLSS Ray Reconstruction 集成。陆地场景沿用上游町景的取景点、招牌和天气参数，布景扩建与海上邮轮资源记录在 [布景资产说明](External/Folia/Machi/README.md)。

| 项目 | 用途 |
| --- | --- |
| [BetterLyrics](https://github.com/jayfunc/BetterLyrics) | 早期的 SMTC 文本与封面读取灵感 |
| [Sincerus 溯音](https://github.com/Johnwikix/original-sound-hq-player) | 自定义标题栏、锁定态穿透、自适应歌词文字色、`AnimatedTextBlock` 文字切换动画、桌面壁纸宿主和只读歌词库适配 |
| [folia-major](https://github.com/chthollyphile/folia-major) | 辞曲新境的歌词模式、动态背景、分镜、配色和美术资源（GNU AGPL-3.0） |
| [Zilux2](https://github.com/KaFuuChino2006/Zilux2) | 文闪（Wenflash）的设置默认值、封面配色、强调词与共享美术（MIT）；字面布局、时序、哈希、相机、装饰和遮罩实现改编自其 `lumiere-folia` 前端（AGPL-3.0） |
| [Paper Shaders](https://github.com/paper-design/shaders) | Paper 动态背景 GLSL 来源（随 folia-major 分发，Apache-2.0） |
| [Lyricify-Lyrics-Helper](https://github.com/WXRIW/Lyricify-Lyrics-Helper) | 歌词解析、逐字时间与 QQ / 网易云搜索（Apache-2.0） |
| [msdfgen](https://github.com/Chlumsky/msdfgen) | 字形 MTSDF 距离场生成（MIT） |
| [Earcut](https://github.com/mapbox/earcut) | 凝彩和商籁的 C# 多边形三角化实现（ISC） |
| [ComputeSharp](https://github.com/Sergio0694/ComputeSharp) | D3D12 计算着色器集成 |
| [Intel XeSS](https://github.com/intel/xess) / [AMD FidelityFX SDK](https://github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK) / [NVIDIA NGX DLSS](https://github.com/NVIDIA/DLSS) | 时域重建：XeSS、FSR 3.1、DLSS / DLAA，DLSS 可选 J / K / L / M preset |
| [SMAA 1x](https://github.com/iryoku/smaa) | 空间抗锯齿 |
| [FXAA 3.11](https://download.nvidia.com/developer/tools/SDK/10.5/FXAA_WhitePaper.pdf) | 亮度映射后处理边缘 |

`External/` 下的厂商 SDK 与第三方资源保留各自原始许可证；`Licenses/` 目录存放随发布产物分发的许可文本，来源与许可说明同步维护在 [`External/Folia/NOTICE.md`](External/Folia/NOTICE.md)。`External/Upscalers/README.md` 列出 XeSS / FSR / DLSS 的固定上游 commit 与 SHA-256；发布者须按各 SDK 许可完成商标 / 署名 / 终端许可 / 商业发布通知等要求，仓库本身不代为提交这些申请。

---

<div align="center">

<sub>本项目以 GNU AGPL-3.0 许可证开源。所有第三方资源归各自所有者所有。</sub>
<br>
<sub>实机显示 / 交互测试由用户自行完成；构建与离屏验证见 `doc/verification/`。</sub>

</div>
