# Native reference pack (48 kHz, float32)

Produced by `tools/NativeOracle` against libopenmpt **0.9.0-pre.13**
(commit `8647d88`) built as `libopenmpt-small.dll` (ReleaseShared, x64).

Canonical profile, matching libopenmpt defaults:

* 48 000 Hz, stereo, interleaved float32
* interpolation filter length 8 (`SINC8LP`, cutoff 0.97, Kaiser4T)
* volume ramping strength -1 (default 363/952 us)
* stereo separation 100 %
* mix levels `Compatible`
* Amiga filter off
* no dither (float path)
* `play.at_end = stop`, repeat count 0 (no fade tail)
* render chunk 4096 frames

`sha256` is computed over the raw interleaved float32 PCM, so it is directly
comparable with `tools/WaveCompare --require-exact`.

Regenerate:

```powershell
powershell -ExecutionPolicy Bypass -File tools/build-oracle.ps1
dotnet run --project tools/NativeOracle -c Release -- --no-wav `
    --out renders/native-48k corpus/rosinante/*
```

The `.json` files here are the committed hashes. `renders/` is git-ignored.
