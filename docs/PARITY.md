# Bit-exact parity

LibOpenMPTSharp is validated by rendering every module with both native
libopenmpt (through the dev-only `NativeOracle`) and the managed library, then
comparing the raw PCM. `WaveCompare` reports the SHA-256 of both streams; the
result is "exact" only when the hashes are identical.

## Canonical profiles

| Target | Settings |
| --- | --- |
| Primary | 48 kHz, stereo float32, SINC8LP, cutoff 0.97, default ramps, 100% separation, Compatible mix levels, no dither, `play.at_end=stop` |
| Secondary | 44.1 kHz, stereo int16, dither 0 |

The primary target is the one used by the library by default. The mixer is
fixed-point (int32, scaled by `1 << 27`) and int16 output is derived from the
fixed-point mix buffer exactly like native: `(v + 2048) >> 12`, clamped.

## Current status

Test corpus: 53 files (MOD, S3M, XM, IT and UMX containers).

| Run | Exact | Notes |
| --- | --- | --- |
| 20 s, 48 kHz float | 51 / 53 | only the two native-nondeterministic files differ |
| 20 s, 44.1 kHz int16 | 51 / 53 | same two files |
| Full song, 48 kHz float | 51 / 53 | same two files |
| Full song, 44.1 kHz int16 | 51 / 53 | same two files |
| 20 s, 48 kHz float, chunk 1024 | 51 / 53 | same two files |

In other words, **every deterministic file is bit-exact**. The two failures are
not ports of a managed bug; they are files whose native playback is not
reproducible (see below).

Reports are written by `tools/parity.ps1` (CSV, one row per file).

## Known-nondeterministic files

Native libopenmpt renders these differently run-to-run, so no implementation
can be bit-identical to it:

| File | Reason |
| --- | --- |
| `Razor-ub.umx` | native output differs between two renders (random-seeded playback) |
| `instrument_mode_demo.it` | native output differs between two renders (random-seeded playback) |

Verification is built into the runner:

```powershell
powershell -ExecutionPolicy Bypass -File tools/parity.ps1 -VerifyNondeterministic
```

For each excluded file the runner renders native twice and compares the two
SHA-256 values. It prints `confirmed-different` when they differ. Example from
one run (the values change every run):

```
instrument_mode_demo.it  native-a=8322...7587 native-b=A4B6...276E confirmed-different
Razor-ub.umx             native-a=3140...CDDF native-b=FB28...BA21 confirmed-different
```

These files are skipped by default. Pass `-IncludeNondeterministic` to compare
them anyway.

## Running the regression

```powershell
# Build once
dotnet build LibOpenMPTSharp.sln -c Release

# Primary target, full song (default)
powershell -ExecutionPolicy Bypass -File tools/parity.ps1

# Secondary target, full song
powershell -ExecutionPolicy Bypass -File tools/parity.ps1 -Rate 44100 -Int16

# Quick 20 s pass, plus proof of the exclusions
powershell -ExecutionPolicy Bypass -File tools/parity.ps1 -MaxSeconds 20 -VerifyNondeterministic

# Point at another corpus / report location
powershell -ExecutionPolicy Bypass -File tools/parity.ps1 `
    -Tracks D:\tracks -Report renders\my-report.csv -OutDir renders\parity-out
```

The script exits `0` when every deterministic file is exact and `1` otherwise,
so it can be used as a CI gate. `-Tracks` defaults to
`C:\Users\HMHamster\Documents\my-git\test-tracks`.

## Buffer size (chunk) behaviour

The canonical chunk size is 4096 frames. Native libopenmpt itself is not
strictly chunk-invariant: block-based global-volume ramping produces differences
of about one float LSB (~1e-6, around -120 dB) between chunk 1024 and chunk
4096, at the same frames in both implementations. LibOpenMPTSharp reproduces
native's behaviour at **both** chunk sizes (51/53 at chunk 1024 as well as
4096), so the small chunk-to-chunk difference is expected and not a managed
bug. Keep the chunk size fixed when comparing hashes.

## Verifying "bit-exact" claim

A run is exact only when `sha256: reference` equals `sha256: candidate` in the
`WaveCompare` output. RMS/correlation values are shown for diagnostics but are
not used as the pass criterion.
