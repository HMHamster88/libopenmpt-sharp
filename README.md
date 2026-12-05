# LibOpenMPTSharp

A pure-C# translation of libopenmpt's playback core, intended for Rosinante and
for any other .NET host (Godot, Unity, plain Windows). The shipped library has
no native dependencies and no engine-specific references.

**Status: MOD, S3M, XM and IT load and render, and every deterministic file in
the 53-file test corpus is bit-identical to native libopenmpt at full length**
(48 kHz stereo float32 and 44.1 kHz stereo int16). The only two files that
differ are `Razor-ub.umx` and `instrument_mode_demo.it`, which native libopenmpt
itself renders non-deterministically between runs; the parity runner confirms
this by rendering native twice and comparing the two SHA-256 values. M0
(harness), M1 (core types), M2 (MOD loader), M3 (S3M loader + playback), M4
(XM loader + envelopes + volume-column effects, ping-pong loops), M5 (IT loader
+ instruments, IT envelopes, auto-vibrato, filters, NNA, linear slides) and
M6a/M6b (tick engine + int fixed-point mixer) are complete. See
[`docs/PARITY.md`](docs/PARITY.md) for the profiles, per-target results,
exclusion evidence and the regression command; see
[`docs/PLAN.md`](docs/PLAN.md) for the milestone history.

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
tools/parity.ps1         native-vs-managed parity regression runner
tools/golden.ps1         native-free managed golden-hash regression suite
tests/LibOpenMPTSharp.Tests/  xUnit golden-hash and manifest tests
tests/golden/            checked-in managed-output SHA-256 manifests
.github/workflows/ci.yml build + golden-hash CI
tools/build-oracle.ps1   builds libopenmpt-small.dll + dependencies
corpus/                  MOD/S3M/XM/IT test corpus
```

## Validation

- `dotnet build LibOpenMPTSharp.sln -c Release` builds the library for both
  `netstandard2.1` and `net8.0` with 0 warnings / 0 errors.
- `powershell -ExecutionPolicy Bypass -File tools/parity.ps1` renders every
  test track with native libopenmpt and with the managed library, compares the
  raw PCM and exits non-zero on any deterministic difference. Full-song
  results: 51/53 at 48 kHz float32 and 51/53 at 44.1 kHz int16; the two
  exceptions are native-nondeterministic (see
  [`docs/PARITY.md`](docs/PARITY.md)).
- `powershell -ExecutionPolicy Bypass -File tools/golden.ps1` checks the
  checked-in `tests/golden/managed-hashes.json` manifest and needs no native
  DLL. It covers 53 tracks x 2 profiles (48 kHz float32 and 44.1 kHz int16).
- `dotnet test tests/LibOpenMPTSharp.Tests/LibOpenMPTSharp.Tests.csproj -c Release`
  is the native-free CI gate. It renders every file in the in-repo `corpus/`
  against `tests/golden/corpus-hashes.json` (45 files x 2 profiles) and fails
  on any hash mismatch or missing/extra corpus file.
- The managed mixer mirrors native at both chunk 1024 and chunk 4096, so the
  output is stable across practical caller buffer sizes.
- `RenderWav --bench` reports load time and render throughput; full-song
  rendering runs at roughly 29x-145x realtime on the development machine.
- Every module in the corpus loads and renders without exceptions or
  NaN/Inf samples.
- `dotnet pack` produces the `0.1.0` package with 0 warnings. It was verified
  by installing the `.nupkg` into a clean console app and rendering a module
  through the packaged `net8.0` assembly.

## Rosinante integration

The sibling `rosinante` project can run this engine through
`Rosinante.Tracker`'s optional adapter (`--engine=libopenmpt`). The adapter
keeps the existing pattern/timeline metadata and swaps only the PCM producer;
the classic engine remains the default, so the old path is unchanged. This is
why `Module` also exposes seek/repeat/mute, row events and
`ModuleChannelState`. See the Rosinante `README.md` for the sibling-checkout
build flag and the `--render-one` comparison commands.

## Continuous integration

`.github/workflows/ci.yml` has two jobs:

| Job | Runner | What it proves |
| --- | --- | --- |
| Build | `ubuntu-latest` | `netstandard2.1` + `net8.0` build cleanly, and `src/` contains no `DllImport`/`LibraryImport` |
| Golden | `windows-latest` | `dotnet test` reproduces every corpus PCM hash for both canonical profiles |

The golden hashes are pinned on Windows because the resampler table is
computed with platform `libm` (`Math.Sin`/`Math.Sqrt`); the managed renderer
is deterministic per platform. Native parity via `tools/parity.ps1` remains a
developer-only check because it needs the native oracle built from upstream
OpenMPT.

## Build the harness

```powershell
# Builds the native reference DLL into tools/NativeOracle/native/win-x64
powershell -ExecutionPolicy Bypass -File tools/build-oracle.ps1

# Build the managed solution
dotnet build LibOpenMPTSharp.sln -c Release
```

## NuGet package

```powershell
dotnet pack src/LibOpenMPTSharp/LibOpenMPTSharp.csproj -c Release -o .artifacts
```

This produces `LibOpenMPTSharp.0.1.0.nupkg` for `netstandard2.1` and `net8.0`
(with XML documentation, README, `docs/` and `LICENSE-OPENMPT`) plus a
`.snupkg` symbol package. A prebuilt package is attached to the
[v0.1.0 GitHub Release](https://github.com/HMHamster88/libopenmpt-sharp/releases/tag/v0.1.0);
it is not published on nuget.org yet.

The public API is deliberately small:

- `LibOpenMPT.Module` - loading, rendering, seek/repeat/mute and playback state
- `LibOpenMPT.ModuleChannelState` - channel snapshot for transport/UI
- `LibOpenMPT.UnsupportedModuleException` - thrown for unsupported/malformed files

All engine, loader and mixer types are internal. The dev-only tools access them
through `InternalsVisibleTo`. See [`docs/RELEASING.md`](docs/RELEASING.md) for
the release checklist.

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



