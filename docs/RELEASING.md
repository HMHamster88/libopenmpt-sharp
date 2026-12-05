# Releasing LibOpenMPTSharp

The library ships as a single NuGet package, `LibOpenMPTSharp`, targeting
`netstandard2.1` and `net8.0`. There are no package dependencies and no native
assets.

## Public API

The package exposes exactly three public types:

- `LibOpenMPT.Module`
- `LibOpenMPT.ModuleChannelState`
- `LibOpenMPT.UnsupportedModuleException`

Everything else (loaders, mixer, pattern/sample/instrument types) is
`internal`. The dev-only `RenderWav` and `ModuleDump` tools are granted access
through `InternalsVisibleTo` in the library project.

When adding a new public type, add XML documentation for it and its public
members; the build treats missing public docs as warnings (`CS1591`).

## Checklist

1. **Bump the version** in `src/LibOpenMPTSharp/LibOpenMPTSharp.csproj`
   (`VersionPrefix`). Keep the changelog/README status in sync.
2. **Build clean**:

   ```powershell
   dotnet build LibOpenMPTSharp.sln -c Release --no-incremental
   ```

   The library must build with 0 warnings / 0 errors. The whole solution should
   also be warning-free.

3. **Run the native-free regression**:

   ```powershell
   dotnet test tests/LibOpenMPTSharp.Tests/LibOpenMPTSharp.Tests.csproj -c Release
   ```

   All corpus golden hashes must pass. If the rendering changed intentionally,
   regenerate `tests/golden/corpus-hashes.json` first (see
   [`PARITY.md`](PARITY.md)).

4. **Optional native parity check** (developer machine with the oracle):

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools/parity.ps1 -VerifyNondeterministic
   ```

   Expected: every deterministic file exact (51/53 on the standard corpus; the
   two remaining files are native-nondeterministic).

5. **Pack**:

   ```powershell
   dotnet pack src/LibOpenMPTSharp/LibOpenMPTSharp.csproj -c Release -o .artifacts
   ```

   Output: `LibOpenMPTSharp.<version>.nupkg` and
   `LibOpenMPTSharp.<version>.snupkg`.

6. **Inspect the package**:

   ```powershell
   tar -tf .artifacts/LibOpenMPTSharp.0.1.0.nupkg
   ```

   Expected entries: `lib/net8.0/` and `lib/netstandard2.1/` DLL + XML docs,
   `README.md`, `LICENSE-OPENMPT`, `docs/PARITY.md`, `docs/PLAN.md`, and the
   nuspec.

   Check the nuspec for the id, version, license expression, tags and
   repository metadata. `RepositoryUrl` points at
   `https://github.com/HMHamster88/libopenmpt-sharp`.

7. **Consumer smoke test** (recommended for a new version):

   ```powershell
   $dir = Join-Path $env:TEMP "lompt-consumer"
   dotnet new console -o $dir --framework net8.0
   dotnet add $dir package LibOpenMPTSharp --version 0.1.0 --source .artifacts
   # Program.cs: using var m = Module.LoadFromFile(path); m.Read(buffer);
   dotnet run --project $dir -c Release -- corpus/rosinante/ELYSIUM.MOD
   ```

   Confirm the module loads, `Read` returns frames, and malformed data throws
   `UnsupportedModuleException`.

8. **Publish**:

   ```powershell
   dotnet nuget push .artifacts/LibOpenMPTSharp.<version>.nupkg `
       --api-key $env:NUGET_API_KEY `
       --source https://api.nuget.org/v3/index.json
   dotnet nuget push .artifacts/LibOpenMPTSharp.<version>.snupkg `
       --api-key $env:NUGET_API_KEY `
       --source https://api.nuget.org/v3/index.json
   ```

9. **After publishing**, install the exact published version in a clean project
   and repeat the smoke test.

## Packaging notes

- `PackageLicenseExpression` is `BSD-3-Clause`; the full upstream notice is
  shipped as `LICENSE-OPENMPT`.
- `EnablePackageValidation` runs during `dotnet pack`.
- `IncludeSymbols` produces the `.snupkg`; the PDBs are not in the main package.
- `EmbedUntrackedSources` embeds source paths for symbols; `SourceLink` is not
  configured yet because the repository URL is not set in the project.
