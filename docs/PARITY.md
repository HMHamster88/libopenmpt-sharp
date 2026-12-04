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
| `it-swing.it` (`corpus/synthetic`) | native output differs between two renders (pan/volume swing PRNG) |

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

## Extended song properties / Modern tempo

The XM loader reads the optional MPT chunk sequence that may follow the sample
data (song message, MIDI config, pattern/channel names, mix-plugin chunks) and
the `STPM` extended song-properties block. Supported settings:

- tempo mode (`TM..`): Classic, Alternative and Modern
- rows per beat / measure (`RPB.`, `RPM.`)
- default tempo and its fraction (`DT..`, `DTFR`)
- tempo swing (`SWNG`)
- sample preamp (`SPA.`) and default global volume (`DGV.`)

`corpus/upstream/test.xm` (an MPTS/Modern-tempo test module) is now
**bit-exact** (6.906 s, matching native). The 53-track corpus contains no MPTS
blocks, so its results are unchanged.

## Synthetic-fixture gaps (outside the 53-track corpus)

The in-repo `corpus/` also contains loader/timing fixtures. They are not part of
the 53-track parity corpus, but they are pinned by the managed-only
`tests/golden/corpus-hashes.json` manifest. Current status:

| File | Status |
| --- | --- |
| `corpus/upstream/test.mod` | -43.69 dB. Native keeps the mixer block's stale loop lookahead after a ProTracker one-shot switch (the sample's real loop is 0..128 but the one-shot channel loops 0..length); managed switches the loop correctly but wraps interpolation immediately, so the rest of that block differs. |

`corpus/synthetic/sample-note.mod` and `corpus/synthetic/audio-notes.mod` are
now bit-exact. ProTracker one-shot loops (loop start 0) wrap without setting
the back-wrap interpolation flag, and after the first full pass the channel
switches to the sample's real loop (`nLoopEnd = nLength = sample.nLoopEnd`),
matching native's mixer.

Only the loop lookahead inside the switch block is not yet modelled; it is
chunk/tick dependent and does not affect the 53-track corpus.

`corpus/synthetic/it-swing.it` is native-nondeterministic (see above).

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

## Golden hashes (native-free CI)

There are two checked-in manifests, both storing the SHA-256 of the managed PCM
for the same two profiles (chunk 4096, full song):

- `48k-float` - 48 kHz stereo float32
- `44k-int16` - 44.1 kHz stereo int16

| Manifest | Tracks | Use |
| --- | --- | --- |
| `tests/golden/managed-hashes.json` | external 53-track set | manual `tools/golden.ps1` |
| `tests/golden/corpus-hashes.json` | in-repo `corpus/` (45 files) | `dotnet test` / CI |

Both need only the managed renderer, not the native oracle. The in-repo corpus
manifest keys entries by path relative to `corpus/` (for example
`synthetic/foo.mod`) so the test can locate them without the external tracks.

### xUnit / CI

```powershell
dotnet test tests/LibOpenMPTSharp.Tests/LibOpenMPTSharp.Tests.csproj -c Release
```

This renders every corpus file for both profiles and compares the raw PCM hash
with `corpus-hashes.json`; a second test fails if a corpus file is missing from
the manifest or a manifest entry no longer exists. It needs neither the native
oracle nor the external test tracks, so it is the CI gate
(`.github/workflows/ci.yml`).

### PowerShell runner (external tracks)

```powershell
powershell -ExecutionPolicy Bypass -File tools/golden.ps1
```

It re-renders each track, hashes the WAV `data` chunk and compares against the
manifest, exiting non-zero on any mismatch. Regenerate intentionally after a
rendering change:

```powershell
# external 53-track manifest (keys are file names)
powershell -ExecutionPolicy Bypass -File tools/golden.ps1 -Update

# in-repo corpus manifest (keys are corpus-relative paths)
powershell -ExecutionPolicy Bypass -File tools/golden.ps1 `
    -Tracks corpus -Manifest tests/golden/corpus-hashes.json `
    -KeyBy RelativePath -Update

# or a single profile
powershell -ExecutionPolicy Bypass -File tools/golden.ps1 -Profiles 48k-float -Update
```

`-Tracks` defaults to `C:\Users\HMHamster\Documents\my-git\test-tracks`. The
two native-nondeterministic files are included because the managed renderer is
deterministic (its PRNG is seeded); those rows guard managed stability, while
native parity for the rest is covered by `tools/parity.ps1`.

The corpus manifest is a managed-regression guard, not a native-parity claim:
`corpus/upstream/test.mod` is pinned at its current -43.69 dB result, and
`corpus/synthetic/it-swing.it` is native-nondeterministic. A deliberate mixer
change therefore requires regenerating the corpus manifest even when native
parity is unchanged.

## Performance

`RenderWav --bench` loads a module once and reports load time and full-song
render throughput (48 kHz float32, chunk 4096, on the development machine):

```
ELYSIUM.MOD    load 18.8 ms | 222.7 s audio in 1.54 s (144.8x realtime)
pod.s3m        load 10.0 ms | 315.0 s audio in 5.93 s ( 53.1x realtime)
DEADLOCK.XM    load  7.6 ms | 259.2 s audio in 9.03 s ( 28.7x realtime)
Organic.it     load 17.9 ms | 183.2 s audio in 3.81 s ( 48.1x realtime)
Razor-ub.umx   load  7.8 ms | 283.2 s audio in 5.55 s ( 51.1x realtime)
```

The slowest observed case is still well above realtime, which is ample for a
game/tracker host. The loader is tens of milliseconds per module.

## Verifying "bit-exact" claim

A run is exact only when `sha256: reference` equals `sha256: candidate` in the
`WaveCompare` output. RMS/correlation values are shown for diagnostics but are
not used as the pass criterion.
