#requires -Version 5.1
<#
.SYNOPSIS
    Bit-exact parity regression runner: native libopenmpt vs LibOpenMPTSharp.

.DESCRIPTION
    Renders every module in a test-track folder with the native oracle and with
    the managed library, compares them with WaveCompare, writes a CSV report and
    exits non-zero if any *deterministic* module differs.

    Two files are known to be nondeterministic inside native libopenmpt itself
    (run-to-run different SHA-256); they are skipped by default and can be
    re-checked with -VerifyNondeterministic or included with
    -IncludeNondeterministic. See docs/PARITY.md.

.EXAMPLE
    # Canonical primary target: 48 kHz stereo float32, chunk 4096, full song.
    powershell -ExecutionPolicy Bypass -File tools/parity.ps1

.EXAMPLE
    # Secondary target: 44.1 kHz stereo int16, dither 0, full song.
    powershell -ExecutionPolicy Bypass -File tools/parity.ps1 -Rate 44100 -Int16

.EXAMPLE
    # Quick 20 s pass and also prove the two exclusions are nondeterministic.
    powershell -ExecutionPolicy Bypass -File tools/parity.ps1 -MaxSeconds 20 -VerifyNondeterministic
#>
param(
    [string]$Tracks = "C:\Users\HMHamster\Documents\my-git\test-tracks",
    [int]$Rate = 48000,
    [int]$Chunk = 4096,
    [switch]$Int16,
    [int]$MaxSeconds = 0,
    [string]$OutDir = "",
    [string]$Report = "",
    [switch]$IncludeNondeterministic,
    [switch]$VerifyNondeterministic
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

if (-not $OutDir)   { $OutDir = Join-Path $root "renders\parity" }
if (-not $Report)   { $Report = Join-Path $root "renders\parity-report.csv" }

$nativeOracle = Join-Path $root "tools\NativeOracle\bin\Release\net8.0\NativeOracle.dll"
$renderWav    = Join-Path $root "tools\RenderWav\bin\Release\net8.0\RenderWav.dll"
$waveCompare  = Join-Path $root "tools\WaveCompare\bin\Release\net8.0\WaveCompare.dll"

foreach ($tool in @($nativeOracle, $renderWav, $waveCompare)) {
    if (-not (Test-Path $tool)) {
        throw "Missing tool '$tool'. Build the solution first: dotnet build LibOpenMPTSharp.sln -c Release"
    }
}
if (-not (Test-Path $Tracks)) {
    throw "Test-track folder not found: $Tracks"
}

# Files where native libopenmpt is itself nondeterministic. Rendering native
# twice produces different SHA-256 values (verified with -VerifyNondeterministic),
# so bit-exact managed output is mathematically impossible.
$nondeterministic = @(
    @{ Name = "Razor-ub.umx";            Reason = "native render differs run-to-run (random seed)" },
    @{ Name = "instrument_mode_demo.it"; Reason = "native render differs run-to-run (random seed)" },
    @{ Name = "it-swing.it";             Reason = "native render differs run-to-run (pan/volume swing PRNG)" }
)
$nondetByName = @{}
foreach ($n in $nondeterministic) { $nondetByName[$n.Name] = $n.Reason }

$nativeDir  = Join-Path $OutDir "native"
$managedDir = Join-Path $OutDir "managed"
New-Item -ItemType Directory -Force -Path $nativeDir, $managedDir | Out-Null

function Invoke-WaveCompare([string]$reference, [string]$candidate) {
    $text = (& dotnet $waveCompare $reference $candidate 2>&1) -join "`n"
    $exact = $text -match "exact:\s*YES"
    $nullDb = ""
    $m = [regex]::Match($text, "null:\s*(-?[0-9.,]+)\s*dB")
    if ($m.Success) { $nullDb = $m.Groups[1].Value }
    $firstFrame = -1
    $m = [regex]::Match($text, "first diff: sample \d+ \(frame (\d+)")
    if ($m.Success) { $firstFrame = [long]$m.Groups[1].Value }
    $maxDiff = ""
    $m = [regex]::Match($text, "max diff:\s*([0-9.,]+)")
    if ($m.Success) { $maxDiff = $m.Groups[1].Value }
    $refSha = ""
    $m = [regex]::Match($text, "sha256:\s+reference\s+([0-9a-fA-F]+)")
    if ($m.Success) { $refSha = $m.Groups[1].Value }
    $candSha = ""
    $m = [regex]::Match($text, "sha256:\s+candidate\s+([0-9a-fA-F]+)")
    if ($m.Success) { $candSha = $m.Groups[1].Value }
    return [pscustomobject]@{
        Exact      = $exact
        NullDb     = $nullDb
        FirstFrame = $firstFrame
        MaxDiff    = $maxDiff
        ReferenceSha = $refSha
        CandidateSha = $candSha
        Text       = $text
    }
}

$rateLabel = if ($Int16) { "$Rate Hz int16" } else { "$Rate Hz float32" }
$scopeLabel = if ($MaxSeconds -gt 0) { "$MaxSeconds s" } else { "full song" }
Write-Host "Parity run: $rateLabel, chunk $Chunk, $scopeLabel"
Write-Host "Tracks: $Tracks"

$rows = @()
$files = Get-ChildItem $Tracks -Recurse -File | Sort-Object Name
$deterministicCount = 0
$deterministicExact = 0

foreach ($file in $files) {
    $name = $file.Name
    $nativeWav  = Join-Path $nativeDir  "$name.wav"
    $managedWav = Join-Path $managedDir "$name.wav"

    if ($nondetByName.ContainsKey($name) -and -not $IncludeNondeterministic) {
        $status = "excluded-nondeterministic"
        $verify = ""
        if ($VerifyNondeterministic) {
            # Render native twice and prove the output is not reproducible.
            $first  = Join-Path $nativeDir  "verify-a-$name.wav"
            $second = Join-Path $nativeDir  "verify-b-$name.wav"
            $common = @("--out", $nativeDir, "--rate", "$Rate", "--chunk", "$Chunk")
            if ($Int16) { $common += "--int16" }
            if ($MaxSeconds -gt 0) { $common += @("--max", "$MaxSeconds") }
            & dotnet $nativeOracle @common $file.FullName 2>&1 | Out-Null
            Copy-Item $nativeWav $first -Force
            & dotnet $nativeOracle @common $file.FullName 2>&1 | Out-Null
            Copy-Item $nativeWav $second -Force
            $shaA = (Get-FileHash $first -Algorithm SHA256).Hash
            $shaB = (Get-FileHash $second -Algorithm SHA256).Hash
            $verify = if ($shaA -ne $shaB) { "native-a=$shaA native-b=$shaB"; "confirmed-different" } else { "WARNING-same-sha=$shaA" }
            Remove-Item $first, $second, $nativeWav -Force -ErrorAction SilentlyContinue
        }
        $rows += [pscustomobject]@{
            File = $name; Status = $status; Exact = "skipped"; NullDb = "";
            FirstDiffSeconds = ""; MaxDiff = ""; ReferenceSha = ""; CandidateSha = ""; Verify = ($verify -join "; ")
        }
        Write-Host ("  {0,-32} {1}" -f $name, $status)
        continue
    }

    $common = @("--rate", "$Rate", "--chunk", "$Chunk")
    if ($Int16) { $common += "--int16" }
    if ($MaxSeconds -gt 0) { $common += @("--max", "$MaxSeconds") }

    & dotnet $nativeOracle --out $nativeDir @common $file.FullName 2>&1 | Out-Null
    & dotnet $renderWav    --out $managedDir @common $file.FullName 2>&1 | Out-Null

    $cmp = Invoke-WaveCompare $nativeWav $managedWav
    $firstSeconds = if ($cmp.FirstFrame -ge 0) { [math]::Round($cmp.FirstFrame / [double]$Rate, 3) } else { "" }
    $status = if ($cmp.Exact) { "exact" } else { "differs" }

    $deterministicCount++
    if ($cmp.Exact) { $deterministicExact++ }

    $rows += [pscustomobject]@{
        File = $name; Status = $status;
        Exact = $(if ($cmp.Exact) { "YES" } else { "no" });
        NullDb = $cmp.NullDb; FirstDiffSeconds = $firstSeconds; MaxDiff = $cmp.MaxDiff;
        ReferenceSha = $cmp.ReferenceSha; CandidateSha = $cmp.CandidateSha; Verify = ""
    }

    $detail = if ($cmp.Exact) { "exact" } else { "differs  null=$($cmp.NullDb) dB  first=${firstSeconds}s" }
    Write-Host ("  {0,-32} {1}" -f $name, $detail)

    Remove-Item $nativeWav, $managedWav -Force -ErrorAction SilentlyContinue
}

New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Report) | Out-Null
$rows | Export-Csv -Path $Report -NoTypeInformation -Encoding UTF8

$excluded = @($rows | Where-Object { $_.Status -eq "excluded-nondeterministic" }).Count
Write-Host ""
Write-Host ("Deterministic exact: {0} / {1}" -f $deterministicExact, $deterministicCount)
Write-Host ("Excluded (native nondeterministic): {0}" -f $excluded)
Write-Host ("Report: {0}" -f $Report)

if ($deterministicExact -ne $deterministicCount) {
    Write-Host "PARITY FAILURE" -ForegroundColor Red
    exit 1
}
Write-Host "PARITY OK" -ForegroundColor Green
exit 0
