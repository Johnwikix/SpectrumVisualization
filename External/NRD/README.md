# NVIDIA Real-Time Denoisers SDK

Spectrum uses NVIDIA-RTX/NRD v4.18.0 at commit
`8f12a22fc90e6a3c7f5da4c9c3103633c842963a`. The vendored runtime embeds the
official Shader Model 6.0 DXIL denoisers. The build enables signed normal
encoding (`NRD_NORMAL_ENCODING=4`) and linear roughness
(`NRD_ROUGHNESS_ENCODING=1`).

町景 uses RELAX_DIFFUSE_SPECULAR for material-demodulated primary lighting.
Temporal upscaling selects RELAX_DIFFUSE_SPECULAR_SH so the resolve pass can
re-jitter the lighting using directional moments. This layout stays active
during a temporary upscaler fallback.
SIGMA_SHADOW_TRANSLUCENCY filters the dominant sun
or moon visibility on opaque primary surfaces. The other light and secondary
paths stay in RELAX. Glass reflection and transmission each run RELAX_DIFFUSE
with virtual surfaces, separate material factors and independent histories.
The optical denoisers share transient textures and pipeline objects.
The native D3D12 bridge
executes the complete SDK dispatch sequence on the caller's queue. Two
descriptor and constant-buffer regions keep in-flight frames independent.

The SDK runs on DXR adapters across vendors. On a compatible RTX adapter,
the optional DLSS Ray Reconstruction mode bypasses NRD and reconstructs at
the original resolution. Spectrum falls back to NRD if Ray Reconstruction
is unsupported or fails. Both paths composite the current frame's stable
emissive contributions after reconstruction.

Run `External/NRD/Verify.ps1` to verify the pinned runtime, headers, shader
packing helpers and licenses. Normal vendor-enabled builds verify the files
and compile the native bridge. They package `NRD.dll` beside
`Spectrum.Reconstruction.dll` with the SDK notices under `Licenses/`.

To rebuild the SDK, run `External/NRD/Rebuild.ps1` using PowerShell 7, the
Visual Studio C++/CMake toolchain and Windows SDK. `-DxcPath` overrides the
compiler from the pinned Microsoft.Direct3D.DXC 1.9.2609.5 package. The
script verifies the pinned source archives for NRD, ShaderMake and MathLib,
keeps temporary material in `cache/`, and refreshes the binary checksums.
For normal encoding 4, the SDK expands CompareMaterials to scalar true.
The rebuild script uses HLSL vector casts at the five RELAX temporal
comparisons so DXC broadcasts that scalar to every tap.
