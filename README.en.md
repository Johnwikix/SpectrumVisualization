**English** | [**中文**](README.md)

<div align="center">
  <img src="Assets/spectrumLogo.png" alt="SpectrumVisualization Logo" width="160">

  <h1>SpectrumVisualization</h1>

  <h3>Every beat you can see</h3>

  <p>
    A lightweight audio-spectrum visualizer built with WinUI 3 / Win2D / D3D12 / ComputeSharp<br>
    WASAPI loopback · Three effects · HDR10 · AA / temporal reconstruction · Hardware path tracing · GPU lyrics · Wallpaper mode
  </p>

  <p>
    <a href="https://github.com/Johnwikix/SpectrumVisualization"><img src="https://img.shields.io/badge/GitHub-Johnwikix%2FSpectrumVisualization-181717?logo=github" alt="GitHub"></a>
    <img src="https://img.shields.io/badge/C%23-WinUI_3-purple?logo=dotnet" alt="C# / WinUI 3">
    <img src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet" alt=".NET 10">
    <a href="LICENSE.txt"><img src="https://img.shields.io/badge/License-AGPL--3.0-blue" alt="AGPL-3.0 License"></a>
    <img src="https://img.shields.io/badge/Platform-Windows_10%2F11-0078D4?logo=windows" alt="Windows 10/11">
  </p>

  <img src="doc/pic/example.gif" alt="SpectrumVisualization Demo" width="100%" style="border-radius: 10px; margin-top: 20px; margin-bottom: 20px;">

</div>

---

## Table of Contents

- [Highlighted Features](#highlighted-features)
- [Download & Install](#download--install)
- [Demonstration](#demonstration)
- [Community](#community)
- [Contribute & Build](#contribute--build)
- [License & Credits](#license--credits)

---

## Highlighted Features

### Three renderers on one quality pipeline
- **Aurora Ring (default):** A Win2D / SDR ring for the embedded widget. The spectrum bars pick colors from the album art's primary tone plus a 4-color palette, bass hits fire a ripple ring, and the cover "breathes" with the bass envelope. The SMTC cover and title are pulled automatically.
- **Sonic Topography:** A dedicated D3D12 + ComputeSharp render thread. Writes an FP16 linear scene that ends up encoded as either SDR or HDR10; the terrain height field follows a 15-dim audio feature vector in real time, and beats / meteor bursts leave ripples and particles behind.
- **Folia:** A D3D12 GPU lyric stage with 17 lyric modes (Luminous, Mindscape, Partita, Fume, Cappella, Tilt, Claddagh, Monet, Diorama, Pendolo, Sonnet, Tempera, Lumiere, Hanabi, Metaphor, Nebbia, Machi), 5 animated backgrounds (Fluid, Latent, Monet, Nomand, Sora) and 5 cover filters (Dithering, Fluted glass, Paper texture, Halftone dots, Lens distortion). Machi uses hardware DXR and a perspective camera for the convenience store, gas station and Kowloon streets. It defaults to cross-vendor NRD and offers DLSS Ray Reconstruction on compatible hardware. All three use the existing HDR / SDR output.

### Hardware path tracing in Machi
- **One backend and a real device gate:** the convenience store, gas station and Kowloon sets share a single hardware DXR backend (Tier 1.0 / SM 6.3, NRD on SM 6.0 DXIL). Devices with DXR 1.1 and Shader Model 6.5 switch to inline ray queries that reuse the holographic lyric alpha test, while older hardware keeps the TraceRay pipeline. Software adapters are rejected; without DXR, Machi is disabled in Settings with the reason shown.
- **Sets and scene clock:** the convenience store, gas station and Kowloon were rebuilt in Blender, each with a 600,000-triangle budget including surrounding buildings and moving props. These sets and the cruise ship share independent Sun and Moon tracks. The four-minute cycle starts at a simulated 21:00 local standard time and uses approximate orbits for the device's current date. Automatic mode follows the device clock in real time. Both bodies can appear together in a clear sky. Rain, fog and snow hide the Moon.
- **Location:** dynamic time modes use the coordinates provided by Windows. Windows can ask for permission when the app is in the foreground. When location is unavailable, the scene uses 30° N and the central meridian of the device's standard time zone. The app keeps the coordinates in memory.
- **Light and materials:** lamp housings keep their linear HDR emission and flux is distributed by actual luminaire area; street lamps are emissive meshes traced as real geometry instead of stacked light cones and ground fill. Asphalt, paving, wall tiles and metal roofs sample tiled maps with roughness and bump, and car paint gets its own clear-coat reflection layer.
- **Wet surfaces, puddles and glass:** road wetness and puddle depth are computed separately, so low spots spread into sheets during rain and drain afterwards. Wet reflections solve against the IOR of air and water, surface roughness and the actually visible lights. Glass resolves closed thin windows for both reflection and transmission, keeping thickness, closure and inner / outer normals, and light passing through glass is counted once along the refracted path.
- **Denoising and reconstruction:** cross-vendor NRD by default, DLSS Ray Reconstruction on compatible hardware, or no denoising at all, which uses the raw traced radiance. If RR fails on a frame, NRD inputs are completed from that frame's samples, motion and jitter. NRD can drive DLSS / XeSS / FSR while RR reconstructs straight to output resolution; Machi owns its denoise and reconstruction instead of running the host's global temporal pass.
- **Sampling and lens** settings offer 1–16 samples per pixel and 1–32 bounces, with older settings defaulting to 1 SPP and 8 bounces. Focal length ranges from 28 to 105 mm and defaults to 55 mm, based on the 24 mm height of a 35 mm full-frame image. Dispersion, depth of field and bloom toggle independently, and depth of field and rain composite at output size after denoising. Machi defaults to its own quality settings at 67% render scale and keeps any saved quality choices. The status text names the active reconstruction.
- **Song switches, camera moves and stability:** street cameras, vehicles and fans run on the scene clock, and song switches, seeks and late cover loads keep trace and denoise history in the same set. Ray tracing, denoising and super resolution share the same perspective camera, including the framing adjustment for subtitles.
- **Measured frame cost:** at 1080p on an RTX 5070 Ti with night rain, 1 SPP, 8 bounces and NRD, GPU frame cost including post and lyrics fell from 14.91 / 16.59 / 17.89 ms to 7.14 / 7.12 / 6.93 ms across the three sets (offscreen measurement, median of two 84-frame rounds; not a presented on-screen frame rate, and on-device look still needs a manual pass).

### Lyrics matching and GPU glyphs
- Lyrics are matched through SMTC by title / artist / album / duration: the OriginalSound player's source priority is honoured by **reading its lyrics database read-only** (no writable open, no player service calls, no write-back), then Spectrum's network cache and online sources fill in; online they try QQ word-by-word, NetEase line-by-line and QQ line-by-line in order, and local / cached lyrics cover KRC / QRC / LRC / TTML, with translations and time offsets. Unmatched songs show song information.
- The network lyrics cache is on by default, stores successful results only as per-title / artist / album JSON, and its directory can be chosen on the About page; the OriginalSound lyrics directory is never modified.
- Glyphs are generated by D3D12 compute shaders as half-precision MTSDF with edge correction and Gaussian shadows, then cached per font / weight / italic / grapheme and reused incrementally across songs. Unsupported devices or overly complex outlines keep the background CPU generator; the CPU fallback uploads only missing tiles.
- Song switches prepare the next scene in the background: the previous song and its own playback clock keep drawing until the new scene is ready, then the whole group swaps; stale results from fast skipping are dropped. The lyric font picker has previews, sizes run 50–200% and weights 100–900.

### Anti-aliasing and temporal reconstruction
- **Off / FXAA 3.11 / SMAA 1x HIGH** for spatial AA, with no extra DLL dependencies for the closed variant.
- **XeSS / FSR 3.1 / DLSS + DLAA** for temporal reconstruction, with explicit DLSS J / K / L / M presets. SDK headers and DLLs are pinned by SHA-256; SDK initialization failure silently falls back to FXAA while keeping the user's selection.
- **DLSS RR shares the same native reconstruction bridge:** same device, command list and texture borrowing as SR, with no extra swap chain or frame loop. Machi owns its own denoise and reconstruction; see the path-tracing section above.
- **A shared output pipeline** owns SDR / HDR10 brightness mapping, PQ / sRGB encoding and dither. Toggling HDR or AA does not rewrite saved preferences.
- **Shader lifecycle** precompiles every built-in HLSL entry at build time; bytecode invalidates by full source / entry / target / compile options, while driver pipelines rebuild from GPU, driver and OS identifiers. The Settings page offers a one-click clear-and-rebuild whose result the render worker reloads at a safe boundary.

### HDR10 output and display detection
- White point 80–500 nit, peak 80–4000 nit. The window's actual display is detected automatically; non-HDR displays fall back to SDR silently.
- User intent (the toggle) and actual output (HdrStatus) are tracked separately; the Settings page reports the current HDR10 / SDR / Unavailable / Failed state directly.

### Wallpaper mode with auto-pause
- The tray toggle expands the current effect across the primary screen below desktop icons; turning it off restores the widget's previous bounds and locked / full-screen state.
- The renderer auto-pauses when a maximized or fullscreen window on the primary screen fully covers the wallpaper, and resumes the moment it does not. Secondary-screen changes, the desktop showing, hidden / transparent windows do not trigger false pauses.

### Custom title bar and lock state
- Self-painted drag region plus minimize / maximize / close buttons that fade in on hover.
- Lock state uses `WS_EX_LAYERED` click-through; a two-stage idle / hover polling timer hands the buttons back to the cursor while hovering. Locked windows stay out of the taskbar and never steal focus.

### Tray + SMTC
- Tray context menu: toggle wallpaper mode, unlock, cycle effect, open settings, exit.
- SMTC playback is observed with HQPlayer preferred, a double empty-enumeration guard for stable Playback sessions, and a replay cache so flipping back to Aurora does not blank the title / artist.
- A debug overlay shows FPS, submission / drop counts, CPU / Present / GPU wait, input / output dimensions, AA mode, HDR and presentation path, sampled at 0.5 Hz on the UI thread.

### Localization and settings
- zh-CN / en-US resw files are kept in sync; the resource keys are checked statically before commit. The first-launch language follows `Windows.System.UserProfile.GlobalizationPreferences`.
- Three-layer settings: `AppSettings` (runtime state + `Changed` event), `SaveSetting` (persistence DTO whose property names are the JSON field names) and `SettingManager` with the source-generated `SettingsJsonContext`. Adding a setting touches at least four locations; the default must be written and kept identical in both `AppSettings` and `SaveSetting`.
- The Settings window has General / Aurora Ring / Sonic Topography / Folia / About pages: HDR, refresh rate, render scale, AA / DLSS presets and shader management live under General, while Folia offers lyric mode, animated background, cover filter, cover overlay, font / size / weight, lyric source status and manual retry, plus a collapsed Machi group for set / time of day / weather / camera motion, lens focal length, denoiser, samples per pixel and bounces, dispersion / depth of field / bloom, and its own quality override.

### NativeAOT and trimming
- Release publishes set `PublishAot=true` / `PublishTrimmed=true` / `SelfContained=true` / `BuiltInComInteropSupport=true` / `PublishReadyToRun=true`. x64 only.
- The C++ bridge (`Native/Reconstruction/`) exposes a C ABI that borrows the host D3D12 device, command list and textures. When starting with a Win2D effect, a dedicated low-priority thread warms up spatial AA and available SR modes offscreen and hands off the device and caches as needed. When starting with a GPU effect, the background thread probes device capabilities and the render thread initializes the selected reconstruction mode after submitting the first frame.

---

## Download & Install

<div align="center">

| Microsoft Store (Recommended) | Manual Install |
| :---: | :---: |
| <a href="https://apps.microsoft.com/detail/9PL2DSHJ79W7?hl=en-us&gl=US"><picture><source media="(prefers-color-scheme: dark)" srcset="https://get.microsoft.com/images/en-us%20dark.svg"><img src="https://get.microsoft.com/images/en-us%20light.svg" width="200" alt="Get Audio Visualization from Microsoft Store"></picture></a><br>[Audio Visualization · Microsoft Store](https://apps.microsoft.com/detail/9PL2DSHJ79W7?hl=en-us&gl=US) | **Build from source (Release NativeAOT):** see [Contribute & Build](#contribute--build) below |

The Store build ships as MSIX and updates through the Store. Requirements: Windows 10 1809 (10.0.17763.0) or later, x64 only.

**[Changelog](doc/Changelog.md) · [Design & verification](doc/design/) · [License](LICENSE.txt)**

</div>

---

## Demonstration

The main window opens at 1024×1024 and supports widget / fullscreen / maximized / locked states. Toggling "Wallpaper (primary display)" in the tray expands the current effect across the primary screen below desktop icons.

> Animated demo: [doc/pic/example.gif](doc/pic/example.gif)

### Mode screenshots

Both effects captured live in the window widget, wallpaper (primary screen) and locked modes (window centered on a 4K primary display):

| Effect | Window widget | Wallpaper (primary screen) | Locked |
| :--- | :---: | :---: | :---: |
| **Aurora Ring** | <img src="doc/pic/aurora-window.png" width="100%" alt="Aurora Ring, window widget"> | <img src="doc/pic/aurora-wallpaper.png" width="100%" alt="Aurora Ring, wallpaper mode"> | <img src="doc/pic/aurora-lock.png" width="100%" alt="Aurora Ring, locked"> |
| **Sonic Topography** | <img src="doc/pic/sonic-window.png" width="100%" alt="Sonic Topography, window widget"> | <img src="doc/pic/sonic-wallpaper.png" width="100%" alt="Sonic Topography, wallpaper mode"> | <img src="doc/pic/sonic-lock.png" width="100%" alt="Sonic Topography, locked"> |

Snapshots gathered by the offscreen / on-machine verification scripts (see [`doc/verification/`](doc/verification/)):

- [Aurora cover transition](doc/verification/aurora-cover-transition.png)
- [Aurora text transition](doc/verification/aurora-text-transition.png)
- [Settings page](doc/verification/aurora-settings.png)
- [Sonic Topography, NativeAOT offscreen](doc/verification/native-sonic.png)
- [Sonic Topography rotation A](doc/verification/sonic-rotation-a.png)
- [Sonic Topography rotation B](doc/verification/sonic-rotation-b.png)
- [Wallpaper mode (primary)](doc/verification/wallpaper-primary.png)
- [Tray menu with icons](doc/verification/wallpaper-tray.png)
- [Widget after Wallpaper is turned off (UIA overlay)](doc/verification/wallpaper-restored.png)

---

## Community

Per project convention, **on-machine display and interaction tests are performed by the user.** Unless explicitly authorized during a turn, contributors do not start or operate the main application / Settings window, do not run UI automation, do not take desktop screenshots, do not measure on-screen FPS, do not toggle wallpaper mode, do not change display HDR / resolution, and do not interfere with the user's audio environment. Verification is offscreen-driven; see [verification scope](doc/verification/) ([`doc/verification/README.md`](doc/verification/README.md) is the index).

Report issues or feedback:

- GitHub: [Johnwikix/SpectrumVisualization](https://github.com/Johnwikix/SpectrumVisualization)
- Mirror (linked from the [Settings page](View/WindowSettingsPage.xaml)): [Gitee](https://gitee.com/people_1/win-ex-spectrum-test)

---

## Contribute & Build

### Development environment

- Windows 10 1809 (10.0.17763.0) or newer, **x64 only**
- .NET 10 SDK
- Visual Studio 2026 with the Windows App SDK and C++ workloads (building the native bridge additionally requires the VS 2026 C++ x64 toolset v145 and the Windows SDK)
- PowerShell 7

### Debug build

```powershell
dotnet build WinExSpectrumTest.csproj -c Debug -p:Platform=x64 -p:WindowsPackageType=None
```

### Release NativeAOT publish

```powershell
dotnet publish WinExSpectrumTest.csproj -c Release -r win-x64 -p:Platform=x64 `
    -p:PublishAot=true -p:PublishTrimmed=true -p:BuiltInComInteropSupport=true `
    -p:WindowsPackageType=None -p:AppxPackage=false `
    -p:GenerateAppxPackageOnBuild=false -p:EnableMsixTooling=false `
    -p:AppxPackageSigningEnabled=false
```

Output: `bin/x64/Release/net10.0-windows10.0.26100.0/win-x64/publish/Spectrum.exe`. `ReconstructionAssets.targets` builds the native bridge and copies the XeSS / FSR / DLSS release DLLs and licenses into the publish directory; `ShaderAssets.targets` precompiles every built-in HLSL entry into `ShaderCache/`, and `FoliaTextAssets.targets` builds and carries the native glyph helper library (msdfgen).

- Reuse an already built bridge: `-p:SkipReconstructionNativeBuild=true`
- Spatial-AA-only variant: `-p:EnableVendorReconstruction=false` (start from a clean output directory)

### Verify vendor SDKs

```powershell
./External/Upscalers/Restore.ps1 -VerifyOnly
./Native/Reconstruction/Build.ps1
```

`Restore.ps1` verifies SHA-256 and refills missing files from their pinned upstream commits.

### Repository conventions (see `AGENTS.md`)

- Touches to the render thread, audio pipeline, settings system or localization require re-running the corresponding offscreen probe or a Release NativeAOT publish.
- Every functional change adds a top entry in [`doc/Changelog.md`](doc/Changelog.md).
- The default code-quality and review standards are listed in the closing section of [`AGENTS.md`](AGENTS.md).

### Offscreen probes (separate projects, excluded from the main build)

```
doc/verification/
├─ AudioProbe.csproj            # NativeAOT WASAPI sample-rate fallback and capture cadence
├─ AuroraProbe/                 # Aurora stereo mirror / seam-difference regression
├─ AuroraRenderProbe/           # Aurora cover / text transition real-draw regression
├─ HdrProbe/                    # HDR / SR / spatial and temporal AA / Folia lyrics regression
├─ WallpaperOcclusionProbe/     # Fullscreen / maximized occlusion regression
└─ desktop.ps1, ui-test.ps1,
   wallpaper-*.ps1              # Desktop / state / wallpaper / tray regression scripts
```

See [`doc/verification/README.md`](doc/verification/README.md) and [`doc/design/gpu-effects-quality-aa.md`](doc/design/gpu-effects-quality-aa.md) for details.

---

## License & Credits

This project is open-source under the **[GNU AGPL-3.0 License](LICENSE.txt)**. Folia’s lyric modes, animated backgrounds, shot planning and palette algorithms are adapted from [folia-major](https://github.com/chthollyphile/folia-major). The application prepares plans in C# when the song, font or viewport changes. The D3D12 renderer consumes these plans and runs HLSL each frame. Distributing or network-serving a modified version requires providing the corresponding complete source under AGPL-3.0.

The asset provenance notes list the generators for the Hanabi catalog, Nebbia icons and Machi scenes, along with the frozen baseline for pixel comparisons. [Folia provenance](External/Folia/NOTICE.md)

### References & Inspiration

The source repository retains upstream scripts for synchronization and regression comparisons. Spectrum implements the per-mode D3D12 renderers, MTSDF glyph pipeline, HDR output, SMTC and lyric adapters, Machi DXR backend, NRD / DLSS Ray Reconstruction integration and Blender sets. Machi’s framing points, signs and weather parameters come from upstream.

| Project | Use |
| --- | --- |
| [BetterLyrics](https://github.com/jayfunc/BetterLyrics) | Early inspiration for SMTC text and cover reading |
| [OriginalSound (music_player)](https://github.com/Johnwikix/original-sound-hq-player) | Custom title bar, layered click-through lock, adaptive desktop-lyrics text color, `AnimatedTextBlock` text animations, desktop wallpaper host; Folia matches its lyrics database read-only in the player's source order |
| [folia-major](https://github.com/chthollyphile/folia-major) | Folia lyric modes, animated backgrounds, shot planning, palettes and artwork (GNU AGPL-3.0) |
| [Paper Shaders](https://github.com/paper-design/shaders) | Origin of the Paper background GLSL (shipped with folia-major, Apache-2.0) |
| [Lyricify-Lyrics-Helper](https://github.com/WXRIW/Lyricify-Lyrics-Helper) | Lyric parsing, word timings and QQ / NetEase search (Apache-2.0) |
| [msdfgen](https://github.com/Chlumsky/msdfgen) | Glyph MTSDF distance-field generation (MIT) |
| [Earcut](https://github.com/mapbox/earcut) | Polygon triangulation ported to C# for Tempera and Sonnet (ISC) |
| [ComputeSharp](https://github.com/Sergio0694/ComputeSharp) | D3D12 compute shader integration |
| [Intel XeSS](https://github.com/intel/xess) / [AMD FidelityFX SDK](https://github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK) / [NVIDIA NGX DLSS](https://github.com/NVIDIA/DLSS) | Temporal reconstruction: XeSS, FSR 3.1, DLSS / DLAA, with DLSS J / K / L / M presets |
| [SMAA 1x](https://github.com/iryoku/smaa) | Spatial anti-aliasing |
| [FXAA 3.11](https://download.nvidia.com/developer/tools/SDK/10.5/FXAA_WhitePaper.pdf) | Brightness-mapped edge cleanup |

Vendored SDKs under `External/` and other third-party resources retain their original terms. The `Licenses/` directory collects the license texts that ship with the published output, and [`External/Folia/NOTICE.md`](External/Folia/NOTICE.md) keeps the provenance and license notes in sync. `External/Upscalers/README.md` lists the pinned upstream commits and SHA-256 for XeSS / FSR / DLSS; distributors must satisfy each SDK's trademark / attribution / end-user license / commercial-release requirements. Keeping the files in this tree does not itself complete those requirements.

---

<div align="center">

<sub>This project is open-source under the GNU AGPL-3.0 License. All third-party resources belong to their respective owners.</sub>
<br>
<sub>On-machine display / interaction tests are performed by the user; builds and offscreen verification live under `doc/verification/`.</sub>

</div>
