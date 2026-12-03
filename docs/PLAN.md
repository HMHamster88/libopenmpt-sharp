# LibOpenMPTSharp вЂ” pure C# translation of libopenmpt

Status: M0-M5 loaders complete (MOD/S3M/XM/IT); M6 timing + mixer/effects in progress
Upstream: libopenmpt 0.9.0-pre.13, commit 8647d88 (2026-11-29)
Source: C:\Users\HMHamster\Documents\from-git\openmpt
Target repo: C:\Users\HMHamster\Documents\my-git\libopenmpt-sharp
Consumer: C:\Users\HMHamster\Documents\my-git\rosinante

## Progress

### M0 вЂ” harness (done)

* `tools/build-oracle.ps1` builds `libopenmpt-small.dll` (ReleaseShared x64)
  from the upstream source without dirtying the checkout.
* `tools/NativeOracle` loads the DLL via P/Invoke and renders the canonical
  profile (48 kHz, stereo, float32, SINC8LP, default ramps, no fade). It writes
  WAV/raw, metadata JSON, and an optional per-chunk playback-state CSV.
* `tools/WaveCompare` reports SHA-256, first diff, max diff, RMS, null residual,
  correlation and 25 ms envelope correlation. Self-comparison is exact.
* Full 10-track corpus renders in ~9 s (hash-only) with stable hashes.
* Committed native hashes: `reference/native-48k/*.json`.

### M1 вЂ” core types (done)

* `SoundLib/SndDefs.cs`: index limits, `ModType`, channel/sample/envelope flags,
  `PlayBehaviour`, `SamplePosition`, resampling metadata.
* `Common/Util.cs`: `muldiv`, `muldivr`, saturating casts, clipping.
* `SoundLib/ModCommand.cs`: note/effect/volume enums, cell helpers, effect-type
  table, effect weight table, and the `modcommand.cpp` predicate helpers.
* `ModSample`, `ModInstrument`/`InstrumentEnvelope`, `ModChannelSettings`,
  `Pattern`/`TempoSwing`, `ModSequence`/`ModSequenceSet`, `Tempo` (`FPInt`),
  `CSoundFile` skeleton, `FileReader`, `Tables.cpp` MOD period/waveform tables,
  `MODTools`.

### M2 вЂ” MOD loader (done for the standard family)

* `CSoundFile.ReadMOD` ports the standard MOD path: M.K./M!K!/PATT/N.T./M&K!/
  FEST/OKTA/xxCH/xCHN/TDZx/WARD magic detection, 31 sample headers, order list,
  `GetNumPatterns`, restart position, pre-amp, LRRL panning, the Amiga-note /
  NoiseTracker / 7-bit-panning / sample-swap / filter-transition heuristics,
  pattern conversion and signed 8-bit sample loading.
* `TrackerLoader` detects and loads MOD, S3M, XM and IT.
* `tools/ModuleDump` prints metadata/sample hashes and can write the canonical
  pattern dump; `tools/PatternCompare` compares dumps cell by cell.
  `probe ... posdump <ch> <start> <end> [chunk] [solo]` dumps per-frame
  channel position/volume/ramp/flags/offsets alongside the rendered sample, and
  `probe ... smpdump <sample> <from> <count>` prints raw sample values; both
  are the fastest way to trace a single channel across a tick boundary. The
  probe's state dump forces FT2 panning for XM so channel volumes are
  comparable with the managed engine (the default pan law differs).
* **22 / 22 MOD fixtures (3 real tracks + `test.mod` + 18 synthetic) are
  bit-identical to native libopenmpt pattern data.**
* Not yet: 15-instrument SoundTracker samples, Startrekker AM companion files,
  ADPCM/Inconexia sample encodings, VBlank timing conversion (needs GetLength).

### M6a вЂ” MOD tick/timing engine (done)

* `PlayState`, `ModChannel` (reset/stop, period/volume/loop state), mixer settings
  and the Compatible play config.
* Classic tick duration (`muldiv(rate, 50000, tempoRaw * 2)`), tempo/tick
  factors, `GetPeriodFromNote`, `GetFreqFromPeriod`, `GetChannelIncrement`.
* Row navigation: order/pattern resolution, skip items, restart/subtune
  fallback, pattern break, position jump, pattern loop (`E6x`), row delay
  (`EEx`), ProTracker second-tick tempo rule, first-tick emulation with row
  delay.
* Note/instrument/volume-column/offset state is set up for the mixer.
* **Validated against native `--trace` (order, pattern, row, speed, tempo) on
  14 MOD fixtures**, including tempo, speed, jump/break, delayed notes,
  patterns loops and out-of-order order lists. The only reported difference was
  a trace-length artifact after the native 20 s window ended.

### M6b вЂ” preliminary MOD mixer + effects (done)

* `CResampler` generates the default Kaiser-windowed 8-tap sinc table
  (`getsinc(9.6377, 0.97)`), quantized to int16 with 15 fractional bits.
* `CSoundFile.Mixer` implements the scalar int32 fixed-point path:
  SINC8LP interpolation, per-sample loop wrapping, sample-edge hold padding,
  volume ramping, pre-mix attenuation, Compatible pan law and intв†’float
  conversion (`1/2^27`).
* The SINC8LP rate-dependent downsample tables are selected like native
  `IntMixer.h PolyphaseInterpolation`: `gDownsample13x` for increments in
  `(0x130000000, 0x180000000]` and `gDownsample2x` above that. The two were
  swapped, which made every high-pitch channel ~0.9 % too loud; fixing the
  order lifted `Foregone.it` from -49.0 to **-93.2 dB**.
* Native `NoteChange()` only resets `leftVol`/`rightVol` (and sets
  `CHN_FASTVOLRAMP`) for a real note change, not for tone portamento; the
  managed engine reset unconditionally, restarting a 17-sample ramp on every
  portamento note. Fixing that lifted `Foregone.it` and made
  `space_debris.mod` bit-exact.
* `Module` now loads and renders audio; `RenderWav` produces playable WAVs.
* MOD effects added: arpeggio, portamento up/down, tone portamento, vibrato,
  tremolo, volume slides, fine portamento/volume, panning, sample offset,
  note cut, note delay, retrigger, pattern loop/delay.
* Results (2 s excerpts unless noted, native vs managed):
  - `space_debris.mod`: **bit-exact** (was -44.5 dB before the portamento
    volume fix; its last divergence was a tone-portamento note that reset the
    channel volume)
  - `sample-note.mod`: correlation 0.999999999, null **-87.4 dB**
  - `audio-notes.mod`: correlation 0.999807, null -34.1 dB
  - `ELYSIUM.MOD` (10 s): correlation **0.9999999**, null **-69.7 dB**,
    envelope 0.999999
  - `stardstm.mod`: correlation **0.9999999**, null **-61.2 dB**

A native internal-state probe (`tools/native-probe`) confirmed that
`NoteChange()` resets `leftVol`/`rightVol` to zero and sets
`CHN_FASTVOLRAMP`.

Normal-loop boundary interpolation now mirrors OpenMPT's loop lookahead
(taps just before the loop start read the loop-end data after a wrap,
`CHN_WRAPPED_LOOP`).

The last large MOD/S3M gap was a short (~46-sample) decaying component of the
*previous* note at every note change, even though the channel state was
identical. Instrumenting the native mixer (`OPENMPT_MIXTRACE`) revealed that
`CheckNNA` has an **"always NNA cut"** path for MOD/S3M/XM (and IT songs
without instruments): the old note is copied to a virtual channel, given
`CHN_NOTEFADE`, `nFadeOutVol = 0` and `CHN_FASTVOLRAMP`, and the source channel
is stopped. In the no-envelope (no-instrument) volume path native then sets
`vol = 0`, so the ramp renders the old note fading out while the new note
starts. Managed only did this for IT. Porting the path and the "no envelope:
key off => note cut" rule lifted nearly every MOD/S3M fixture:

| Module | Before | After |
| --- | ---: | ---: |
| `ELYSIUM.MOD` | -30.2 dB | **-69.7 dB** |
| `stardstm.mod` | -59.1 dB | **-61.2 dB** |
| `CRONOLOG.S3M` | -57.6 dB | **-91.1 dB** |
| `aryx.s3m` | -47.6 dB | **-68.0 dB** |
| `2nd_pm.s3m` | -26.6 dB | **-69.3 dB** |
| `external.xm` | -28.6 dB | **-30.8 dB** |

`space_debris.mod` became **bit-exact** after the tone-portamento volume fix
described below, and the IT fixtures are unchanged.

Note-change volume reset: native `NoteChange()` only zeroes `leftVol`/`rightVol`
(and sets `CHN_FASTVOLRAMP`) for a real note change, *not* for a tone-portamento
note. The managed engine applied the reset unconditionally, so every portamento
note restarted a 17-sample volume ramp from silence. Fixing this lifted
`Foregone.it` from -41.5 to **-49.0 dB** and made `space_debris.mod` bit-exact.

Ping-pong lookahead is still approximate (mirroring the taps regressed
`DEADLOCK`/`elw-sick`).

Known issue found in the batch pass: `test.mod` has `B00` on row 0; native
advances to row 1, while the managed engine loops row 0. This was traced to the
missing `SONG_BREAKTOROW` flag: `HandleNextRow` now reports whether it performed
a break/jump and `ProcessEffects` sets the flag, so the E1x pattern-delay +
B00 "ignored row" path now matches native and `test.mod` leaves row 0. Order
flow matches native; its audio is still not exact because of the note/sample
state on the skipped row.

Next after that: S3M/XM/IT loaders and their effect variants.

### M3 - S3M loader + playback (in progress)

* `Load_s3m.cpp` / `S3MTools.cpp` ported: header, order list, sample and
  pattern parapointers, sample decode (8/16-bit, mono/stereo split, signed for
  old format revisions and unsigned for new ones), ST3/Imago/IT/Schism/OpenMPT
  tracker detection, panning table, chan settings, and `S3MConvert`
  (including the `command | 0x40` quirk used by Imago Orpheus files).
* `TrackerLoader` detects `SCRM` and dispatches to `ReadS3M`.
* Playback additions: S3M `GetPeriodFromNote`/`GetFreqFromPeriod` (period and
  Hertz modes), format-aware volume-slide/fine-slide/portamento semantics,
  7-bit panning + surround, channel volume/slide, global volume/slide,
  panning slide, fine vibrato, panbrello, S3M `Sxx` subcommands, tremor,
  shared ST3 effect memory, offset memory/high offset, loop-aware sample
  setup, mute handling, and 16-bit/stereo sample mixing.
* Pattern dumps are bit-identical to native for all four S3M corpus files.
* Results (3 s excerpts, native vs managed):

| Module | Correlation | Null |
| --- | ---: | ---: |
| `CRONOLOG.S3M` | 1.000000 | **bit-exact** |
| `aryx.s3m` | 1.000000 | **bit-exact** |
| `test.s3m` | 1.000000 | **bit-exact** |
| `2nd_pm.s3m` | 1.000000 | **bit-exact** |

`test.s3m` is now **bit-exact** (byte-identical to native). The other S3M
corpus files are at `CRONOLOG.S3M` -91.1 dB, `aryx.s3m` -68.0 dB and
`2nd_pm.s3m` -69.3 dB. The row-boundary/sample-change gaps were the missing
"always NNA cut" note-change crossfade (see the M2 notes) plus the sustain
release in `KeyOff`.

Next after that: XM/IT loaders and their effect variants.

### M4 - XM loader (structural, in progress)

* `Load_xm.cpp` / `XMTools.cpp` ported: 80-byte header, order list, pattern
  headers with packed cells, instrument headers (envelope nodes, sample map,
  fade-out, note map), sample headers and XM's delta-encoded PCM (8/16-bit,
  mono/stereo-split).
* `TrackerLoader` detects `"Extended Module:"` and dispatches to `ReadXM`.
* XM-specific default play behaviour (FT2 flags) and basic instrument ->
  sample mapping (`Keyboard`, `NoteMap`, sample volume/panning) are wired into
  `HandleNote`.
* FT2-made XMs (tracker string `FastTracker v2.00`, header version >= 0x0104)
  now enable `kFT2VolumeRamping`, which applies FT2's 5 ms volume ramp in the
  mixer. `external.xm` improved from -19.8 dB to -28.6 dB.
* `KeyOff` now mirrors native: it sets `CHN_NOTEFADE` for an instrument without
  a volume envelope, releases a sustain loop, and — for XM/MT2/MDL or a looping
  envelope with a non-zero fade-out — **starts the instrument fade-out** (and
  handles the IT release node). The managed key-off previously only set
  `CHN_KEYOFF`, so XM notes never faded after a note-off. This lifted
  `DEADLOCK.XM` from -20.9 to **-86.1 dB**, made `elw-sick.xm` **bit-exact**,
  and raised `external.xm` to **-36.0 dB**.
* `kFT2FinetunePrecision` is honoured in `GetPeriodFromNote`: FT2 truncates the
  low three bits of the sample finetune byte. This fixed an accumulating pitch
  error and lifted `DEADLOCK.XM` from -6.6 dB to **-20.8 dB** and `elw-sick.xm`
  from -4.4 dB to **-32.8 dB**.
* Pattern dumps for **all four corpus XM files** (`external.xm`, `test.xm`,
  `DEADLOCK.XM`, `elw-sick.xm`) are **bit-identical** to native.
* Audio after the envelope + volume-column pass (volume/panning envelopes,
  fade-out, and FT2 volume-column slides/vibrato/panning/portamento are
  implemented; the always NNA-cut note-change crossfade is implemented):

| Module | Correlation | Null |
| --- | ---: | ---: |
| `external.xm` | 1.000000 | **bit-exact** |
| `DEADLOCK.XM` | 1.000000 | **bit-exact** |
| `elw-sick.xm` | 1.000000 | **bit-exact** |
| `test.xm` | silent in both | -inf |

* `external.xm` is now bit-exact. Its last residual was a short transient at
  the row-4 note change, caused by a stale `CHN_WRAPPED_LOOP` flag: the sample
  has a delayed loop (`loop=18..50`), and a new note starts at position 0 while
  the flag was still set from the previous note. Native clears the flag whenever
  the position is outside `[nLoopStart, nLoopStart + 16)` — including positions
  *before* the loop start — while the managed mixer only cleared it once past
  the window, so the new note wrongly used back-wrap interpolation for the
  first ~84 frames. Applying the reset before interpolation made the whole
  module bit-exact. The earlier `ch1` row-16 transient was a downstream
  accumulation of this same error.
* Ping-pong loops are implemented (per-sample direction reversal at
  `nLength` / `nLoopStart` with precise overshoot handling). The interpolation
  lookahead around loop boundaries is still approximate, which is what remains
  for `external.xm`.
* Resolved MOD issue: `ELYSIUM.MOD` used to diverge at every note change
  because of a ~46-sample decaying component of the previous note. The new
  `probe ... posdump <ch> <start> <end> [chunk] [solo]` mode (per-frame
  position/volume/ramp/flags/`nROfs` plus the rendered value) and
  `probe ... smpdump <sample> <from> <count>` (raw sample values) narrowed it
  down; instrumenting the native mixer then showed the real cause: the always
  NNA-cut note-change crossfade plus the "no envelope: key off => note cut"
  rule. Porting both lifted `ELYSIUM.MOD` to -69.7 dB. The same fix explains
  the old `2nd_pm.s3m`/`aryx.s3m` row-boundary gaps.


### M5 - IT loader + playback (structural, in progress)

* `LoadIt.cs` ports `Load_it.cpp` / `ITTools.cpp`: 192-byte header, orders,
  instrument/sample/pattern offset tables, channel count auto-detection,
  channel pan/volume/mute/surround settings, IT instrument headers (envelopes
  with IT tick encoding, keyboard/note map, fade-out, NNA/DCT/DNA, pan, filter),
  sample headers (8/16-bit, signed/unsigned, big-endian, delta, stereo, loops,
  auto-vibrato), and IT2.14/IT2.15 compressed sample decompression.
* `TrackerLoader` detects `"IMPM"` and dispatches to `ReadIT`.
* IT default play behaviour (`GetSupportedPlaybackBehaviour(MOD_TYPE_IT)`) is
  enabled. Pattern dumps for **all 15 IT fixtures plus `Foregone.it`** are
  bit-identical to native.
* IT playback implemented so far: instrument/sample panning, IT note mapping
  and real-note storage, IT envelope position handling (raised-by-one counters,
  sustain/loop wrap, envelope carry), pitch envelopes, sample auto-vibrato (IT
  and MPT paths), IT peak/fine volume ramps via the new linear-slide tables, IT
  linear/Amiga frequency slides (`DoFreqSlide`), and tone portamento targets.
* Two-pole resonant filter (`Snd_flt.cpp` + `IntMixer.h`) with instrument
  cutoff/resonance, filter envelopes, `Zxx` cutoff/resonance and high-pass mode.
* New Note Action and Duplicate Check/Action are implemented for sample
  channels, using virtual channels above `GetNumChannels()`. `S7x` instrument
  control (past-note actions, NNA override, envelope enable/disable) is wired up.
* The int mixer now selects the `gDownsample2x` / `gDownsample13x` sinc tables
  for high playback rates, matching native, and divides by the sinc quant shift
  like the C++ code.
* Compressed IT samples (IT2.14/2.15) are decoded per 0x8000-byte block; the
  earlier implementation truncated after the first block, which made long
  compressed samples (notably `Foregone.it`) fall silent.
* UMX (Unreal Music) container support (`UmxContainer`): parses the Unreal
  package header, name/import/export tables and compressed indices, and extracts
  the first `music` object. `TrackerLoader` detects the `C1 83 2A 9E` magic and
  recursively loads the embedded MOD/S3M/XM/IT. Validated with generated UMX
  packages around IT, XM and S3M modules: native libopenmpt loads them and the
  rendered hashes match the inner modules exactly.
* Ping-pong interpolation taps past the loop end now use the same folded
  sequence as `ModSample::PrecomputeLoop` (IT skips the duplicated end sample,
  other formats keep it). Combined with the `ITPingPongDiff` reflection fix,
  `it-pingpong.it` became bit-exact and `Foregone.it` improved to -41.4 dB.
* End-of-sample pop reduction (`EndChannelOfs` / channel `nLOfs`/`nROfs`) is
  implemented for channels that stop mid-buffer, and `dwOldFlags` is maintained
  for virtual NNA channels so IT envelope sustain release advances correctly.
  These two fixes made most IT fixtures bit-exact and lifted `aryx.s3m` from
  -40.1 dB to -47.6 dB.
* Mixer parity is complete: every module with a native reference render is
  now bit-exact. The XM loop-boundary clicks were a stale `CHN_WRAPPED_LOOP`
  carried across a note change; clearing it whenever the position is outside
  the loop-start interpolation window made `external.xm` **bit-exact**.
  The generated SINC tables were verified byte-for-byte identical to native
  (all 98304 coefficients of `gKaiserSinc`/`gDownsample2x`/`gDownsample13x`)
  via the `probe ... sincdump` and `ModuleDump --sinc` diagnostics.
* The remaining IT tail gaps were a single missing mixer rule, found with a
  per-sample `out`/`vol` trace of the native and managed mix functions:
  when a note finishes its fade-out, native stops the channel as soon as the
  ramp ends (`CHN_NOTEFADE && !nFadeOutVol` → `nLength = 0`) and emits the
  `EndChannelOfs` click tail, while the managed mixer kept playing at volume 0
  and never emitted the tail. Adding that stop made `it-delay.it`,
  `it-s7x.it`, `it-instrument.it` and `DEADLOCK.XM` **bit-exact**.
* The last chunk-dependent residual (the large MOD/S3M/IT modules, up to
  -60 dB) was the volume ramp: native splits the mix at the ramp boundary and
  uses the exact target volume (NoRamp at `newLeftVol`) for samples after the
  ramp completes within a chunk, while the managed mixer kept the last integer
  accumulator value. Fixing that made `ELYSIUM.MOD`, `CRONOLOG.S3M`,
  `aryx.s3m`, `2nd_pm.s3m`, `Foregone.it`, `it-carry.it`, `stardstm.mod` and
  every other fixture **bit-exact**, and made output chunk-invariant.
* `test.mod` also needed the ProTracker one-shot-loop rule
  (`kMODOneShotLoops` extends the loop to the whole sample when it starts at
  0); implementing it in every note-setup path lifted `test.mod` from +4.0 dB
  to -0.13 dB. The rest of its gap is the tracked B00 skipped-row state.
* The new `ModuleDump --frames <start> <end> <ch>` renders one frame at a time
  (like the probe's `posdump`). It exposed a `Read` chunk-size bug: when a
  non-looping sample ended exactly at a chunk boundary (`i == 0`), the
  manager's `lastAddL/R` locals were zero, so the `EndChannelOfs` click tail
  was lost. The mixer now carries the channel's last-sample contribution
  across chunks like native (`chn.nLOfs/nROfs`), persists it at the end of
  every chunk, and stops NOTEFADE channels at ramp end, so `Read` is
  chunk-invariant.
  `it-swing.it` uses instrument random volume/panswing: two native libopenmpt
  renders of that file produce different hashes (libopenmpt seeds its PRNG from
  the system random device), so that fixture cannot be bit-compared; the
  managed engine currently ignores random swing.

| Module (3 s) | Correlation | Null |
| --- | ---: | ---: |
| `it-autovibrato.it`, `it-delay.it`, `it-duplicate.it`, `it-envelopes.it`, `it-filter.it`, `it-filter-zxx.it`, `it-filter-env.it`, `it-instrument.it`, `it-pan.it`, `it-pitch.it`, `it-pingpong.it`, `it-s7x.it` | 1.000000 | **bit-exact** |
| `it-carry.it` | 1.000000 | **bit-exact** |
| `Foregone.it` | 1.000000 | **bit-exact** |
| `it-swing.it` | 0.816 (native nondeterministic) | +1.8 dB |


### Public API: duration + seek

`Module.DurationSeconds` renders a separate copy until the order list wraps (or the start row is revisited) and reports one pass; `Module.SeekSeconds` restarts playback and discards frames. Durations match native to within ~1 ms on the corpus (sample-note 7.681 vs 7.680 s, stardstm 240.001 vs 240.000, ELYSIUM 222.721 vs 222.720, external.xm 140.297 vs 140.296).

Next after that: IT loader and its effect/envelope variants.

### Baseline: existing `Rosinante.Tracker` vs native

The old port renders 16-bit and clips; the oracle is float, so waveform
correlation is not an exactness gate yet. It shows the gap we are closing.

| Track | Native frames | Old frames | Envelope corr | Waveform corr | Null |
| --- | ---: | ---: | ---: | ---: | ---: |
| `ELYSIUM.MOD` | 10 690 560 | 10 690 560 | 0.98395 | 0.88331 | -6.42 dB |
| `CRONOLOG.S3M` | 11 600 640 | 11 600 640 | 0.97597 | 0.83717 | -5.06 dB |
| `DEADLOCK.XM` | 12 443 640 | 12 443 640 | 0.92084 | 0.61829 | -1.91 dB |
| `Foregone.it` | 12 066 560 | 12 066 663 | 0.90170 | 0.22599 | +1.90 dB |

## Goal

Replace the existing approximate `Rosinante.Tracker` engine with a faithful,
pure-C# translation of libopenmpt's playback core so rendered audio is
bit-identical to libopenmpt for the same module and render settings.

Non-goals for v1: exporting files, plugins, DSP/EQ/reverb, other module formats
(MPTM and beyond), OPL/AdLib instruments (deferred), Godot integration inside the
library.

## Locked decisions

| Topic | Decision |
| --- | --- |
| Location | New standalone repo at `C:\Users\HMHamster\Documents\my-git\libopenmpt-sharp` |
| Naming | `LibOpenMPTSharp`, namespace `LibOpenMPT` |
| Frameworks | `netstandard2.1;net8.0` (Unity + Godot + desktop) |
| Exactness | Bit-identical PCM at 48 kHz float32; secondary 44.1 kHz/16-bit (dither 0) |
| Formats | MOD, S3M, XM, IT + UMX container |
| Oracle | Dev-only `libopenmpt-small.dll` built from the provided source |
| Profile | 48 kHz, stereo, float32, SINC8LP, cutoff 0.97, default ramps, separation 100%, Compatible mix levels, no dither, no fade-at-end |
| Library surface | Load, stream Read, Seek, repeat, position/metadata, patterns/channels; no export |
| Old port | Kept untouched and shipping until parity, then the Godot addon switches |

## Why exactness is achievable

* libopenmpt defines `MPT_INTMIXER`: the mixer is int32 fixed point
  (27 fractional bits, 4 headroom bits), all integer arithmetic.
* Volume ramps, filters, envelopes and resampling tables are deterministic.
* Float appears only in final int-to-float scaling and a few double pitch/tuning
  ratios; .NET and MSVC x64 both use IEEE double/SSE2.
* Resampler tables are quantized and small; if `Math.Sin` differs by an ULP we
  embed the exact values generated by the C++ build.
* The only intentional non-determinism is `mpt::global_prng` (IT swing / random
  auto-vibrato). Those modules are excluded from bit-exact gates or compared
  against a fixed-seed oracle build.

## Architecture

```
libopenmpt-sharp/
  src/LibOpenMPTSharp/
    Common/                      FileReader, endian, muldiv, strings, PRNG
    SoundLib/
      ModCommand, ModSample, ModInstrument, ModChannel,
      Pattern, ModSequence, ModSpecifications, PlayState
      Player/                    Sndfile.cpp + Snd_fx.cpp translation
      Mixer/                     IntMixer/Fastmix, Resampler, WindowedFIR,
                                 ramping, preamp, mix levels, dither
      SampleIO, SampleFormats    PCM, IT compression, needed codecs
      Loaders/                   MOD, S3M, XM, IT + tools + UMX
      Tables.cs                  note/frequency/sine/resampler tables
    Public/                      Module, ModuleImpl, settings, exceptions
  tests/LibOpenMPTSharp.Tests/
  tools/NativeOracle/            dev-only P/Invoke into libopenmpt.dll
  tools/RenderWav/               managed renderer to WAV
  tools/WaveCompare/             exactness report
  corpus/                        Rosinante tracks + upstream fixtures
```

Translation rules:

1. One C# file per C++ file, same class/function names.
2. Header comment cites source file, function, upstream commit.
3. Resolve `#ifdef` to the libopenmpt/library configuration (`MPT_INTMIXER`,
   `LIBOPENMPT_BUILD`, `NO_DSP`, `NO_EQ`, `NO_AGC`).
4. Match integer widths, rounding, overflow and operation order. No LINQ or
   allocation in the render path.
5. BSD-3-Clause notices preserved; the translation is a derivative work.

## Milestones

| Milestone | Scope | Exit gate |
| --- | --- | --- |
| M0 | Native oracle, render + compare tools, corpus, baseline | Two WAVs render; comparator reports hash/length/diff/correlation |
| M1 | Common helpers, data model, tables, specs, play behaviours | Compiles; structural unit tests |
| M2 | MOD loader | Metadata + sample bytes match oracle; audio matches |
| M3 | S3M loader | same |
| M4 | XM loader | same |
| M5 | IT loader + compression + instrument mode | same |
| M6 | Player/tick engine: sequencing, effects, envelopes, NNA, auto-vibrato, filters, swing | Tick-by-tick order/row/speed/tempo/VU parity |
| M7 | Int mixer: channel mix, sinc/cubic/linear/nearest, ramping, preamp, mix levels, separation, loops | Sample-exact isolated fixtures |
| M8 | Full-song exactness pass | SHA-256 identical corpus at both profiles |
| M9 | Public API + Rosinante addon adapter + perf/hardening | Game build/play parity |

## Verification

Canonical profile: 48 kHz stereo float32, SINC8LP (8-tap, cutoff 0.97,
Kaiser4T), ramps 363/952 us, separation 100%, Compatible mix levels, Amiga
filter off, gain 1.0, no dither, no fade-at-end. Secondary: 44.1 kHz int16,
dither 0.

`tools/NativeOracle` calls:

```
openmpt_module_create_from_memory
openmpt_module_set_render_param
openmpt_module_read_float_interleaved
openmpt_module_get_current_order / pattern / row / speed / tempo2
openmpt_module_get_current_channel_vu_left / right
```

`tools/WaveCompare` reports:

* SHA-256 of raw PCM (bit-exact proof)
* length delta and first differing sample
* max absolute difference, RMS residual, null-test dB
* correlation and 25 ms envelope correlation
* optional cross-correlation for offset detection

Tiers:

| Tier | Check | Gate |
| --- | --- | --- |
| T5 | Raw PCM hash | identical (target) |
| T4 | Correlation / null residual | >= 0.9999999 / <= -120 dB (fallback) |
| T3 | Tick state parity vs oracle | order, row, speed, tempo, VU |
| T2 | Metadata parity | orders, patterns, channels, samples, duration |
| T1 | Loader structural fixtures | exact |

## Risks

* Float/double rounding in pitch conversion and final scaling.
* Loader quirks, `UpgradeModule`, play-behaviour flags.
* Beam width: `Snd_fx.cpp` is 6.2k lines and contains most format-specific rules.
* OPL/AdLib modules (deferred; not in current corpus).
* PRNG modules cannot be bit-compared without a seeded oracle.
* Effort: multi-week project; M0 roughly one session.





