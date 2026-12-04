#requires -Version 5.1
<#
.SYNOPSIS
    Managed-output golden hash regression suite (no native DLL required).

.DESCRIPTION
    Renders test tracks with the managed library only and compares the SHA-256
    of the raw PCM against a checked-in manifest. This catches rendering
    regressions in CI without building or loading native libopenmpt.

    Native bit-parity is covered separately by tools/parity.ps1, which does
    need the native oracle. The golden suite pins the managed output that was
    verified against native; for the two native-nondeterministic files it only
    pins managed stability.

.EXAMPLE
    # Verify the checked-in hashes (canonical profiles).
    powershell -ExecutionPolicy Bypass -File tools/golden.ps1

.EXAMPLE
    # Regenerate all hashes after an intentional rendering change.
    powershell -ExecutionPolicy Bypass -File tools/golden.ps1 -Update

.EXAMPLE
    # Only the primary profile.
    powershell -ExecutionPolicy Bypass -File tools/golden.ps1 -Profiles 48k-float

.EXAMPLE
    # Regenerate the in-repo corpus manifest used by dotnet test (paths as keys).
    powershell -ExecutionPolicy Bypass -File tools/golden.ps1 `
        -Tracks corpus -Manifest tests/golden/corpus-hashes.json `
        -KeyBy RelativePath -Update
#>
param(
    [string]$Tracks = "C:\Users\HMHamster\Documents\my-git\test-tracks",
    [string]$Manifest = "",
    [string[]]$Profiles = @("48k-float", "44k-int16"),
    [switch]$Update,
    [int]$Chunk = 4096,
    [int]$MaxSeconds = 0,
    [string]$OutDir = "",
    [ValidateSet("Name", "RelativePath")]
    [string]$KeyBy = "Name"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

if (-not $Manifest) { $Manifest = Join-Path $root "tests\golden\managed-hashes.json" }
if (-not $OutDir)   { $OutDir   = Join-Path $root "renders\golden" }

$renderWav = Join-Path $root "tools\RenderWav\bin\Release\net8.0\RenderWav.dll"
if (-not (Test-Path $renderWav)) {
    throw "Missing tool '$renderWav'. Build first: dotnet build LibOpenMPTSharp.sln -c Release"
}
if (-not (Test-Path $Tracks)) { throw "Test-track folder not found: $Tracks" }

$profileDefs = @{
    "48k-float" = @{ Rate = 48000; Int16 = $false }
    "44k-int16" = @{ Rate = 44100; Int16 = $true }
}
foreach ($p in $Profiles) {
    if (-not $profileDefs.ContainsKey($p)) {
        throw "Unknown profile '$p'. Known: $($profileDefs.Keys -join ', ')"
    }
}

function Get-PcmSha256([string]$Path) {
    $bytes = [System.IO.File]::ReadAllBytes($Path)
    if ($bytes.Length -lt 12) { throw "Not a WAV: $Path" }
    $pos = 12
    while ($pos + 8 -le $bytes.Length) {
        $id = [System.Text.Encoding]::ASCII.GetString($bytes, $pos, 4)
        $size = [System.BitConverter]::ToInt32($bytes, $pos + 4)
        $pos += 8
        if ($id -eq "data") {
            $sha = [System.Security.Cryptography.SHA256]::Create()
            try { $hash = $sha.ComputeHash($bytes, $pos, $size) }
            finally { $sha.Dispose() }
            return (($hash | ForEach-Object { $_.ToString("x2") }) -join "")
        }
        $pos += $size
        if ($size -band 1) { $pos++ }
    }
    throw "No data chunk in $Path"
}

function Render-PcmHash([System.IO.FileInfo]$File, [int]$Rate, [bool]$Int16, [int]$ChunkFrames, [int]$Seconds) {
    $renderArgs = @("--out", $OutDir, "--rate", "$Rate", "--chunk", "$ChunkFrames")
    if ($Int16) { $renderArgs += "--int16" }
    if ($Seconds -gt 0) { $renderArgs += @("--max", "$Seconds") }
    & dotnet $renderWav @renderArgs $File.FullName 2>&1 | Out-Null
    $wav = Join-Path $OutDir "$($File.Name).wav"
    if (-not (Test-Path $wav)) { throw "Managed render failed for $($File.Name)" }
    $hash = Get-PcmSha256 $wav
    Remove-Item $wav -Force -ErrorAction SilentlyContinue
    return $hash
}

New-Item -ItemType Directory -Force -Path $OutDir, (Split-Path -Parent $Manifest) | Out-Null
$tracksRoot = (Resolve-Path $Tracks).Path.TrimEnd('\', '/')
$files = Get-ChildItem $Tracks -Recurse -File | Sort-Object Name

function Get-TrackKey([System.IO.FileInfo]$File) {
    if ($KeyBy -eq "RelativePath") {
        return $File.FullName.Substring($tracksRoot.Length + 1).Replace('\', '/')
    }
    return $File.Name
}

if ($Update) {
    $outProfiles = @{}
    $outHashes = @{}
    if (Test-Path $Manifest) {
        $existing = Get-Content $Manifest -Raw | ConvertFrom-Json
        foreach ($p in $existing.profiles.PSObject.Properties) { $outProfiles[$p.Name] = $p.Value }
        foreach ($h in $existing.hashes.PSObject.Properties)   { $outHashes[$h.Name] = $h.Value }
    }

    foreach ($profile in $Profiles) {
        $def = $profileDefs[$profile]
        $outProfiles[$profile] = @{
            rate = $def.Rate; int16 = $def.Int16; chunk = $Chunk; maxSeconds = $MaxSeconds
        }
        $hashes = @{}
        Write-Host ("Updating profile {0} ({1} Hz, int16={2}, chunk {3}, {4})" -f `
            $profile, $def.Rate, $def.Int16, $Chunk, $(if ($MaxSeconds -gt 0) { "$MaxSeconds s" } else { "full song" }))
        foreach ($file in $files) {
            $key = Get-TrackKey $file
            $hash = Render-PcmHash $file $def.Rate ([bool]$def.Int16) $Chunk $MaxSeconds
            $hashes[$key] = $hash
            Write-Host ("  {0,-48} {1}" -f $key, $hash.Substring(0, 16))
        }
        $outHashes[$profile] = $hashes
    }

    $manifestObj = [ordered]@{
        version = 1
        generatedBy = "tools/golden.ps1"
        keyBy = $KeyBy
        profiles = $outProfiles
        hashes = $outHashes
    }
    $manifestObj | ConvertTo-Json -Depth 10 | Set-Content -Path $Manifest -Encoding UTF8
    Write-Host ""
    Write-Host "Wrote $Manifest"
    exit 0
}

if (-not (Test-Path $Manifest)) { throw "Golden manifest not found: $Manifest" }
$golden = Get-Content $Manifest -Raw | ConvertFrom-Json

$checked = 0
$failed = 0
foreach ($profile in $Profiles) {
    $meta = $golden.profiles.$profile
    if (-not $meta) { throw "Profile '$profile' missing from $Manifest" }
    $expectedHashes = $golden.hashes.$profile
    if (-not $expectedHashes) { throw "No hashes for profile '$profile' in $Manifest" }

    $rate = [int]$meta.rate
    $int16 = [bool]$meta.int16
    $chunk = [int]$meta.chunk
    $seconds = [int]$meta.maxSeconds
    Write-Host ("Verifying profile {0} ({1} Hz, int16={2}, chunk {3}, {4})" -f `
        $profile, $rate, $int16, $chunk, $(if ($seconds -gt 0) { "$seconds s" } else { "full song" }))

    $byKey = @{}
    foreach ($f in $files) { $byKey[(Get-TrackKey $f)] = $f }

    foreach ($prop in $expectedHashes.PSObject.Properties) {
        $name = $prop.Name
        $file = $byKey[$name]
        if (-not $file) {
            Write-Host ("  {0,-32} MISSING" -f $name) -ForegroundColor Red
            $failed++
            continue
        }
        $actual = Render-PcmHash $file $rate $int16 $chunk $seconds
        $checked++
        if ($actual -eq $prop.Value) {
            Write-Host ("  {0,-32} ok" -f $name)
        } else {
            Write-Host ("  {0,-32} MISMATCH" -f $name) -ForegroundColor Red
            Write-Host ("      expected {0}" -f $prop.Value)
            Write-Host ("      actual   {0}" -f $actual)
            $failed++
        }
    }
}

Write-Host ""
Write-Host ("Golden hashes: {0} checked, {1} failed" -f $checked, $failed)
if ($failed -gt 0) {
    Write-Host "GOLDEN FAILURE" -ForegroundColor Red
    exit 1
}
Write-Host "GOLDEN OK" -ForegroundColor Green
exit 0
