<#
.SYNOPSIS
Builds the native libopenmpt reference DLL used by tools/NativeOracle.

.DESCRIPTION
The managed library stays pure C#. This script only builds a dev-time oracle
from the upstream libopenmpt sources. It targets the self-contained
"libopenmpt-small" project (bundled minimp3/miniz/stb_vorbis), which is enough
for MOD/S3M/XM/IT playback.

.PARAMETER OpenMptSource
Path to the openmpt checkout.

.PARAMETER Configuration
MSBuild configuration. ReleaseShared produces a DLL.

.PARAMETER Platform
MSBuild platform. x64 is the supported target.
#>
param(
    [string]$OpenMptSource = "C:\Users\HMHamster\Documents\from-git\openmpt",
    [string]$Configuration = "ReleaseShared",
    [string]$Platform = "x64"
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $OpenMptSource "build\vs2022win11\libopenmpt-small.vcxproj"
$scratch = Join-Path $repoRoot ".oracle"
$outDir = Join-Path $scratch "binshared"
$nativeDir = Join-Path $PSScriptRoot "NativeOracle\native\win-x64"

if (-not (Test-Path $project)) {
    throw "libopenmpt-small.vcxproj not found under $OpenMptSource"
}

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$msbuild = $null
if (Test-Path $vswhere) {
    $msbuild = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\MSBuild.exe" |
        Select-Object -First 1
}
if (-not $msbuild) {
    $fallbacks = @(
        "${env:ProgramFiles(x86)}\Microsoft Visual Studio\18\BuildTools\MSBuild\Current\Bin\MSBuild.exe",
        "${env:ProgramFiles(x86)}\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe",
        "${env:ProgramFiles}\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe"
    )
    $msbuild = $fallbacks | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $msbuild) {
    throw "MSBuild not found. Install Visual Studio Build Tools with the C++ workload."
}

New-Item -ItemType Directory -Force $scratch, $outDir, $nativeDir | Out-Null

$upstreamBin = Join-Path $OpenMptSource "bin"
$upstreamObj = Join-Path $OpenMptSource "build\obj"
$hadBin = Test-Path $upstreamBin
$hadObj = Test-Path $upstreamObj

Write-Host "Building $Configuration|$Platform with $msbuild"
& $msbuild $project `
    /p:Configuration=$Configuration `
    /p:Platform=$Platform `
    /p:SpectreMitigation=false `
    "/p:OutDir=$($outDir -replace '\\','/')/" `
    /m:1 `
    /verbosity:minimal
if ($LASTEXITCODE -ne 0) {
    throw "MSBuild failed with exit code $LASTEXITCODE"
}

$dlls = @(
    "libopenmpt-small.dll",
    "openmpt-minimp3.dll",
    "openmpt-miniz.dll",
    "openmpt-stb_vorbis.dll"
)
foreach ($dll in $dlls) {
    $source = Join-Path $outDir $dll
    if (-not (Test-Path $source)) {
        throw "Expected build output missing: $source"
    }
    Copy-Item $source $nativeDir -Force
}

# The ext projects write import libraries into the source tree's bin/.
# Remove only directories that our build created.
if (-not $hadBin -and (Test-Path $upstreamBin)) {
    Remove-Item -Recurse -Force $upstreamBin
}
if (-not $hadObj -and (Test-Path $upstreamObj)) {
    Remove-Item -Recurse -Force $upstreamObj
}

Write-Host "Native oracle copied to $nativeDir"
Get-ChildItem $nativeDir -Filter *.dll | ForEach-Object {
    $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Host ("  {0}  {1}" -f $hash.Substring(0, 16), $_.Name)
}
