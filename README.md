# LibOpenMPTSharp

A pure-C# translation of libopenmpt's playback core, intended for Rosinante and
for any other .NET host (Godot, Unity, plain Windows). The shipped library has
no native dependencies and no engine-specific references.

**Status: MOD, S3M, XM and IT load and render; pattern data for MOD/S3M/XM/IT
is bit-identical to libopenmpt and MOD/S3M row/tick timing matches native.** M0
(harness), M1 (core types), M2 (MOD loader), M3 (S3M loader + playback), M4
(XM loader + envelopes + volume-column effects, ping-pong loops), M5 (IT loader
+ instruments, IT envelopes, auto-vibrato, filters, NNA, linear slides) and
M6a/M6b (tick engine + int fixed-point mixer) are complete. Most synthetic IT
fixtures are bit-exact, as are `DEADLOCK.XM`, `elw-sick.xm`, `space_debris.mod`
and `test.s3m`; `Foregone.it` is at -100.6 dB, `CRONOLOG.S3M` at -91.6 dB,
`ELYSIUM.MOD` at -70.4 dB, `2nd_pm.s3m` at -70.9 dB, `aryx.s3m` at -68.6 dB
and `stardstm.mod` at -61.2 dB. The only notable outlier is `external.xm`
(-36.0 dB, one loop-wrap transient). Remaining work: exact ping-pong lookahead
and the `external.xm` transient. The repo builds
the native reference oracle, renders modules with it,
stores reference hashes, and compares WAV/pattern/trace dumps. See
[`docs/PLAN.md`](docs/PLAN.md) for the full plan and baseline numbers.

## Reference version

* Upstream: libopenmpt **0.9.0-pre.13**
* Git commit: `8647d88982ec1d3937b66a4b23bc59ab9e2b5c96` (2026-11-29)
* Source used for the oracle: `C:\Users\HMHamster\Documents\from-git\openmpt`

## Layout

```
src/LibOpenMPTSharp/     pure C# library (netstandard2.1 + net8.0)
tools/NativeOracle/      dev-only P/Invoke oracle (native libopenmpt)
tools/RenderWav/         renders modules with the managed library
tools/WaveCompare/       sample-exact / correlation report
tools/build-oracle.ps1   builds libopenmpt-small.dll + dependencies
corpus/                  MOD/S3M/XM/IT test corpus
```

## Validation

- `dotnet build LibOpenMPTSharp.sln -c Release` builds the library for both
  `netstandard2.1` and `net8.0` with 0 warnings / 0 errors.
- The full corpus (45 MOD/S3M/XM/IT modules) loads and renders 2 s each with
  no exceptions and no NaN/Inf samples.
- `Read` output is independent of the caller's buffer size (bit-identical for
  practical sizes; the degenerate 1-frame case agrees to better than -80 dB).

## Build the harness

```powershell
# Builds the native reference DLL into tools/NativeOracle/native/win-x64
powershell -ExecutionPolicy Bypass -File tools/build-oracle.ps1

# Build the managed solution
dotnet build LibOpenMPTSharp.sln -c Release
```

## Using the library

```csharp
using LibOpenMPT;

using var module = Module.LoadFromFile("song.it"); // or Module.Load(byte[])
Console.WriteLine($"{module.Title}  {module.DurationSeconds:0.0}s");

// Render 48 kHz interleaved stereo float32 in any buffer size.
var buffer = new float[1024 * 2];
while (true)
{
    int frames = module.Read(buffer);
    if (frames == 0)
        break;
    // buffer[0 .. frames*2) holds the next frames (L, R, L, R, ...)
}
```

`Read` accepts an arbitrary buffer size and produces the same audio regardless
of the caller's buffer length.

## Render and compare

```powershell
# Reference render (48 kHz, float32, libopenmpt defaults)
dotnet run --project tools/NativeOracle -c Release -- `
    --out renders/native-48k corpus/rosinante/ELYSIUM.MOD

# Managed render (once the port renders)
dotnet run --project tools/RenderWav -c Release -- `
    --out renders/managed-48k corpus/rosinante/ELYSIUM.MOD

# Exactness report
dotnet run --project tools/WaveCompare -c Release -- `
    renders/native-48k/ELYSIUM.MOD.wav `
    renders/managed-48k/ELYSIUM.MOD.wav
```

The canonical profile is 48 kHz stereo float32, `SINC8LP`, cutoff 0.97,
default ramps, 100% stereo separation, Compatible mix levels, no dither and
no fade-at-end. `WaveCompare` reports the raw PCM SHA-256 (bit-exact proof),
the first differing sample, max absolute difference, null residual and
correlation.

## Licensing

The translation is a derivative work of OpenMPT (BSD-3-Clause). The upstream
notice is preserved in `LICENSE-OPENMPT`; every ported file will cite its
source file, function and upstream commit.



