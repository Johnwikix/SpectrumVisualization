param([string]$DxcPath)
$ErrorActionPreference = 'Stop'
if (-not $DxcPath) { $DxcPath = Join-Path $env:USERPROFILE '.nuget/packages/microsoft.direct3d.dxc/1.9.2609.5/build/native/bin/x64/dxc.exe' }
if (-not (Test-Path -LiteralPath $DxcPath)) { throw 'Restore Microsoft.Direct3D.DXC or pass -DxcPath with a matching DXC executable.' }
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$cmake = & $vswhere -latest -products '*' -find 'Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe' | Select-Object -First 1
if (-not $cmake) { throw 'Install the Visual Studio C++ CMake tools.' }
$cache = Join-Path $PSScriptRoot 'cache/4.18.0'
New-Item -ItemType Directory -Force -Path $cache | Out-Null
$archives = @(
    @{ Name='NRD'; Folder='NRD-8f12a22fc90e6a3c7f5da4c9c3103633c842963a'; Url='https://codeload.github.com/NVIDIA-RTX/NRD/zip/8f12a22fc90e6a3c7f5da4c9c3103633c842963a'; Sha='7DDA88A615D549B5CAD0F24DB8EF2BB04A04A7F863A8CAC71ECB1A58F2374EED' },
    @{ Name='ShaderMake'; Folder='ShaderMake-3f01623a76b092ac127d2debd79a672f55d77665'; Url='https://codeload.github.com/NVIDIA-RTX/ShaderMake/zip/3f01623a76b092ac127d2debd79a672f55d77665'; Sha='BECDD4593F09F42B191C3A9579569D6497869AD624FDB0275F7708508BFCADD7' },
    @{ Name='MathLib'; Folder='MathLib-f8a21ea27028f34864f725f65b260a9384d75acb'; Url='https://codeload.github.com/NVIDIA-RTX/MathLib/zip/f8a21ea27028f34864f725f65b260a9384d75acb'; Sha='3080BBCDAB652250F6BF282CB26CFC75BA89C5BEDF221AD13EABDE2AB029FA0E' }
)
foreach ($archive in $archives) {
    $zip = Join-Path $cache ($archive.Name + '.zip')
    if (-not (Test-Path -LiteralPath $zip)) { Invoke-WebRequest -Uri $archive.Url -OutFile $zip }
    if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $archive.Sha) { throw "Source archive checksum mismatch: $($archive.Name)" }
    Expand-Archive -LiteralPath $zip -DestinationPath $cache -Force
}
$source = Join-Path $cache $archives[0].Folder
# In 4.18.0 CompareMaterials expands to scalar true without material IDs.
# Cast (scalar broadcast) instead of constructing a vector from one scalar.
$temporal = Join-Path $source 'Shaders/RELAX_TemporalAccumulation.cs.hlsl'
$shader = [IO.File]::ReadAllText($temporal)
$constructors = [regex]'float([34])\( CompareMaterials\('
if ($constructors.Matches($shader).Count -ne 5) { throw 'Unexpected RELAX comparison layout.' }
[IO.File]::WriteAllText($temporal, $constructors.Replace($shader, '(float$1)( CompareMaterials('))
$shaderMake = Join-Path $cache $archives[1].Folder
$mathLib = Join-Path $cache $archives[2].Folder
$build = Join-Path $cache 'build'
& $cmake -S $source -B $build -G 'Visual Studio 18 2026' -A x64 -T v145 `
    -DCMAKE_SUPPRESS_REGENERATION=ON -DNRD_NORMAL_ENCODING=4 -DNRD_ROUGHNESS_ENCODING=1 -DNRD_NRI=OFF `
    -DNRD_EMBEDS_DXBC_SHADERS=OFF -DNRD_EMBEDS_SPIRV_SHADERS=OFF -DNRD_EMBEDS_DXIL_SHADERS=ON `
    -DSHADERMAKE_FIND_COMPILERS=OFF "-DSHADERMAKE_DXC_PATH=$DxcPath" -DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded `
    "-DFETCHCONTENT_SOURCE_DIR_SHADERMAKE=$shaderMake" "-DFETCHCONTENT_SOURCE_DIR_MATHLIB=$mathLib" -DFETCHCONTENT_FULLY_DISCONNECTED=ON
if ($LASTEXITCODE -ne 0) { throw 'NRD CMake configure failed.' }
& $cmake --build $build --config Release --target NRD --parallel 1
if ($LASTEXITCODE -ne 0) { throw 'NRD build failed.' }
foreach ($folder in @('Include','Shaders','Runtime')) { New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot $folder) | Out-Null }
foreach ($name in @('NRD.h','NRDDescs.h','NRDSettings.h')) { Copy-Item -LiteralPath (Join-Path $source "Include/$name") -Destination (Join-Path $PSScriptRoot 'Include') }
foreach ($name in @('NRD.hlsli','NRDConfig.hlsli')) { Copy-Item -LiteralPath (Join-Path $source "Shaders/$name") -Destination (Join-Path $PSScriptRoot 'Shaders') }
# CMake generates this file with host-dependent newlines. Keep the packaged shader source stable.
$config = Join-Path $PSScriptRoot 'Shaders/NRDConfig.hlsli'
[IO.File]::WriteAllText($config, [IO.File]::ReadAllText($config).Replace("`r`n", "`n"))
Copy-Item -LiteralPath (Join-Path $source '_Bin/Release/NRD.dll') -Destination (Join-Path $PSScriptRoot 'Runtime')
Copy-Item -LiteralPath (Join-Path $source 'LICENSE.txt') -Destination $PSScriptRoot
Copy-Item -LiteralPath (Join-Path $mathLib 'LICENSE.txt') -Destination (Join-Path $PSScriptRoot 'MathLib-LICENSE.txt')
Copy-Item -LiteralPath (Join-Path $shaderMake 'LICENSE.txt') -Destination (Join-Path $PSScriptRoot 'ShaderMake-LICENSE.txt')
# Rebuilding intentionally refreshes the locally produced DLL's checksum; upstream archives remain pinned.
$hashes = [ordered]@{}
@('Include/NRD.h','Include/NRDDescs.h','Include/NRDSettings.h','Shaders/NRD.hlsli','Shaders/NRDConfig.hlsli','Runtime/NRD.dll','LICENSE.txt','MathLib-LICENSE.txt','ShaderMake-LICENSE.txt') | ForEach-Object {
    $hashes[$_] = (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $_) -Algorithm SHA256).Hash
}
$hashes | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'checksums.json') -Encoding utf8
& (Join-Path $PSScriptRoot 'Verify.ps1')
