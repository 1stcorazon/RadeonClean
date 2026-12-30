# RadeonClean

**Slim AMD Radeon driver packages in a natural, NVCleanstall-style flow.**  
Pick a driver, untick what you don't want, choose your tweaks, press **Build installer** — get one clean self-extracting setup.

> Working title. RadeonClean is an independent, MIT-licensed open-source project and is **not affiliated with, endorsed by, or supported by AMD**. "AMD", "Radeon", "Adrenalin" are trademarks of Advanced Micro Devices, Inc. and are used only to describe compatibility.

## Status — early scaffold (v0.1.0)

The architecture, core pipeline and the full four-step wizard shell are in place and tested.
The next milestone is the real AMD Adrenalin layout manifest + online driver catalog.

**Working today**

- **WPF wizard (MVVM)** — Driver → Components → Tweaks → Build & install, with live plan preview, validation and error reporting.
- **Dark & light themes** — defaults to a Windows 11-style dark theme; the **Dark mode** toggle in the header switches live (the title bar follows). Light palette is the original look.
- **GPU detection** — lists display adapters from the Windows display class registry key and flags AMD adapters (PCI vendor `1002`).
- **Local package source** — pick an already-extracted driver package folder, or an installer `.exe` (unpacked with 7-Zip).
- **Manifest-driven inspection** — `manifests/*.json` describe each package layout: required/optional components, path globs, dependencies, tweaks. Unmatched files are always kept.
- **Plan validation** — required components can't be removed, missing dependencies are reported, unknown ids rejected.
- **Staging + repacking** — copies only kept files, creates a `.7z` with `7zr.exe` and wraps it with the `7zSD.sfx` installer module into a single setup `.exe`, with SHA-256 of the output.
- **Resumable downloader** (`DriverDownloader`) — HTTP Range resume, progress, SHA-256 verification, skip-if-already-verified.
- **56 unit/integration tests** (including real 7-Zip archive + SFX build when the tools are fetched).

**Next milestones**

1. **Real Adrenalin manifests** — inspect current official packages, map optional components (telemetry, AMD Software app, extras…) and required driver folders; add fixture-backed tests per layout. Funding the roadmap with safe defaults.
2. **Online driver catalog** — wire `IDriverCatalog` to AMD's driver listing, match the detected GPU, offer WHQL/Optional versions, download + verify.
3. **Tweak appliers** — post-install registry / service / scheduled-task actions (the manifest schema and build plan already carry tweak selections).
4. **Install monitor** — launch the built installer and watch AMD's `Setup.exe` like NVCleanstall does.
5. **Polish** — app icon, screenshots, code signing (SignPath / cert) for SmartScreen reputation.

## Quick start

Requirements: Windows 10/11 x64, [.NET SDK 10 or 11](https://dotnet.microsoft.com/download) (the repo targets **net10.0 LTS** and rolls forward to a newer runtime).

```powershell
# 1. Get the unmodified 7-Zip tools (7zr.exe + 7zSD.sfx) into third_party\7zip\ — git-ignored
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\fetch-7zip.ps1

# 2. Build & test
dotnet build RadeonClean.sln
dotnet test tests\RadeonClean.Core.Tests

# 3. Run the app
dotnet run --project src\RadeonClean.App

# 4. Optional: create a synthetic demo package that matches manifests\example-layout.json
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\make-demo-package.ps1
#    -> %TEMP%\RadeonClean-demo-package  (pick this folder in step 1)
```

With the demo package: uncheck *Telemetry* / *AMD Software*, tick tweaks, continue to **Build installer** and the self-extracting setup lands in `Downloads\RadeonClean_AMD_Setup.exe`.

> Real AMD driver packages won't match yet — the only manifest shipped is the synthetic `example-synthetic` one. Selecting a real package shows a clear "no manifest matched" message until a real Adrenalin manifest lands.

## Repository layout

```
RadeonClean/
├─ src/
│  ├─ RadeonClean.Core/            net10.0 class library — no UI dependencies
│  │  ├─ Models/                   DriverRelease, GpuDevice, ComponentManifest, PackageInspection, BuildPlan
│  │  ├─ Matching/                 GlobPattern (**, *, ?, directory-prefix rules)
│  │  ├─ Manifests/                ManifestLoader + validation (ids, deps, cycles, patterns)
│  │  ├─ Inspection/               PackageInspector (first-match ownership, unmatched files kept)
│  │  ├─ Planning/                 BuildPlanner (required/dependency/unknown checks, totals)
│  │  ├─ Staging/                  PackageStager (copy kept files only)
│  │  ├─ Packaging/                SevenZipRunner, ProcessRunner, SfxConfig, SfxPackageWriter, InstallerBuilder
│  │  ├─ Download/                 DriverDownloader (resume + SHA-256)
│  │  ├─ Catalog/                  IDriverCatalog + JsonDriverCatalog
│  │  ├─ Platform/                 IGpuDetector + WindowsGpuDetector (registry)
│  │  └─ Util/                     Hashing
│  └─ RadeonClean.App/             net10.0-windows WPF app (CommunityToolkit.Mvvm)
│     ├─ ViewModels/               MainViewModel + step view-models
│     ├─ Views/                    DriverStepView, ComponentsStepView, TweaksStepView, BuildStepView
│     └─ App.xaml(.cs), MainWindow.xaml(.cs), Converters.cs
├─ tests/RadeonClean.Core.Tests/   xunit tests (54 unit + 2 real 7-Zip integration tests)
├─ manifests/                      layout manifests + README (schema, matching rules, contributor checklist)
├─ third_party/7zip/               README only; binaries fetched by script and git-ignored
├─ scripts/                        fetch-7zip.ps1, make-demo-package.ps1
├─ .github/workflows/ci.yml        build + test on push/PR; self-contained win-x64 release on v* tags
├─ Directory.Build.props           nullable, warnings-as-errors, RollForward Major
└─ LICENSE                         MIT
```

### Pipeline in one line

```
source folder or installer.exe
  → PackageInspector (manifest DetectAny + component globs)
  → BuildPlanner (validate selection, compute removals)
  → PackageStager (copy kept files to temp)
  → SevenZipRunner.CreateArchiveAsync (7zr.exe, .7z)
  → SfxPackageWriter ([7zSD.sfx][UTF-8 config][archive.7z]) → output setup .exe + SHA-256
```

## Manifests

See [`manifests/README.md`](manifests/README.md) for the schema, matching rules and the contributor checklist. In short: a manifest declares a `layout`, `detectAny` anchors, components (with required/dependency flags and path globs) and tweaks. Files not matching any component are **always kept** — the pipeline never deletes what it cannot classify.

## Safety & legal

- **Local-only:** RadeonClean does not upload anything; the only future network use is downloading drivers from AMD when you ask it to.
- **Signed driver payloads are never modified.** Component rules only remove optional packages/apps; tweaks are installer-level or post-install setting changes.
- **No driver redistribution.** Drivers are downloaded from AMD at runtime; the repo contains no AMD binaries.
- **Trademarks:** not affiliated with AMD; uses names only to describe compatibility. Uses "NVCleanstall" only as a UX inspiration — no code or assets from it are used (clean-room MIT implementation).
- **Third-party:** .NET/WPF (MIT), CommunityToolkit.Mvvm (MIT), xunit (Apache-2.0), 7-Zip `7zr.exe` (LGPL-2.1+, unmodified separate executable, fetched not vendored) and `7zSD.sfx` from the LZMA SDK (public domain, fetched not vendored).

## License

[MIT](LICENSE) © RadeonClean contributors
