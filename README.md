# RadeonClean

**Slim AMD Radeon driver packages in a natural, NVCleanstall-style flow.**  
Pick a driver, untick what you don't want, choose your tweaks, press **Build installer**, and get one clean self-extracting setup.

> Working title. RadeonClean is an independent, MIT-licensed open-source project and is **not affiliated with, endorsed by, or supported by AMD**. "AMD", "Radeon", "Adrenalin" are trademarks of Advanced Micro Devices, Inc. and are used only to describe compatibility.

## Status: early (v0.1.0)

The architecture, core pipeline, the four-step wizard shell and a first real Adrenalin manifest are in place and tested.
Next up: validating trimmed installs on real hardware and wiring the online driver catalog.

**Working today**

- **WPF wizard (MVVM):** Driver → Components → Tweaks → Build & install, with live plan preview, validation and error reporting.
- **Dark & light themes:** defaults to a Windows 11-style dark theme; the **Dark mode** toggle in the header switches live (the title bar follows). Light palette is the original look.
- **GPU detection:** lists display adapters from the Windows display class registry key and flags AMD adapters (PCI vendor `1002`).
- **Three driver sources (NVCleanstall-style):**
  - **Best driver for my hardware:** automatically downloads the recommended Adrenalin package from amd.com, verifies it, and unpacks it with 7-Zip.
  - **Choose a driver version:** live list of current and previous AMD Adrenalin releases scraped from AMD's product pages (WHQL / Optional badges, release date, size, newest first).
  - **Browse for drivers on my PC:** pick an already-extracted package folder, or an installer `.exe` from disk.
- **Download and extraction cache:** resumable download with progress into `%LOCALAPPDATA%\RadeonClean\downloads`; the unpacked package is cached under `%LOCALAPPDATA%\RadeonClean\extract` and reused on later runs.
- **Manifest-driven inspection:** `manifests/*.json` describe each package layout: required/optional components, path globs, dependencies, tweaks. Unmatched files are always kept.
- **Real Adrenalin manifest (`adrenalin-2026`):** maps the combined installer layout, tested with Adrenalin 26.12.1. Installer framework and display driver are required; audio, NPU (Ryzen AI), camera/ISP, USB-C, AMD Settings (branding), Visual C++ redistributable, Ryzen Master SDK and the User Experience Program are optional. Every component shows its original package/folder name in parentheses next to the friendly title.
- **Presets:** quick-selection pills above the component list: **Recommended** (default; drops telemetry, NPU drivers, camera/ISP drivers and Ryzen Master SDK, keeps AMD Settings), **Full debloat** (keeps only installer framework, display driver and AMD Settings) and **Everything kept**. Presets only set the checkboxes: the display driver is locked on, AMD Settings stays checked by default in every preset but can be unticked.
- **Save or run directly:** on the Build step choose **Save installer file (.exe)** (fast 7-Zip compression level 1 into one self-extracting setup; afterwards a final prompt asks whether to **Run installer now** or **Just keep the file**) or **Run installer when ready (fast)** (skips repacking: stages the trimmed files and launches AMD Setup directly).
- **Vendor manifest filtering:** when a component is excluded, its entries are also stripped from AMD's JSON manifests (`Config/InstallManifest.json`, `InstallLegacy.json`, `cccmanifest_64.json`) in the staged copy, so the vendor installer no longer references removed files.
- **Build-time tweaks:** real tweaks that rewrite AMD's scheduled-task XML files in the staged package (`scheduledTaskDisable`): auto-update tasks, User Experience Program tasks and AMD Link tasks are recommended and on by default; the remaining helper tasks are off by default.
- **Plan validation:** required components can't be removed, missing dependencies are reported, unknown ids rejected.
- **Staging + repacking:** copies only kept files, applies manifest filters and tweaks to the staged copy, creates a `.7z` with `7zr.exe` and wraps it with the `7zSD.sfx` installer module into a single setup `.exe`, with SHA-256 of the output.
- **Resumable downloader** (`DriverDownloader`): HTTP Range resume, progress, SHA-256 verification, skip-if-already-verified.
- **82 unit/integration tests** (including real 7-Zip archive + SFX build when the tools are fetched, AMD page parser tests, an opt-in real-package layout test via `RADEONCLEAN_PACKAGE_DIR`, and an opt-in saved-page parser test via `RADEONCLEAN_AMD_PAGES_DIR`).

**Next milestones**

1. **Real-world install validation:** build a trimmed package for Adrenalin 26.12.1 and verify it installs cleanly in a VM snapshot; adjust the manifest if AMD's setup expects removed packages.
2. **More tweak actions:** post-install registry and service actions next to the build-time scheduled-task tweaks (the manifest schema and build plan already carry tweak selections).
3. **Install monitor:** watch the launched AMD `Setup.exe` and show progress like NVCleanstall does.
4. **Per-GPU catalog pages:** the catalog currently reads AMD's evergreen RX 7600 pages (AMD ships one unified package for modern Radeon GPUs); add product-specific pages for legacy cards.
5. **Polish:** app icon, screenshots, code signing (SignPath / cert) for SmartScreen reputation.

## Quick start

Requirements: Windows 10/11 x64, [.NET SDK 10 or 11](https://dotnet.microsoft.com/download) (the repo targets **net10.0 LTS** and rolls forward to a newer runtime).

```powershell
# 1. Get the unmodified 7-Zip tools (7zr.exe + 7zSD.sfx) into third_party\7zip\ (git-ignored)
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

> The real `adrenalin-2026` manifest matches the extracted combined-installer layout (for example `whql-amd-software-adrenalin-edition-26.12.1-win11-b`). Layouts without a matching manifest show a clear "no manifest matched" message.

## Repository layout

```
RadeonClean/
├─ src/
│  ├─ RadeonClean.Core/            net10.0 class library, no UI dependencies
│  │  ├─ Models/                   DriverRelease, GpuDevice, ComponentManifest, PackageInspection, BuildPlan
│  │  ├─ Matching/                 GlobPattern (**, *, ?, directory-prefix rules)
│  │  ├─ Manifests/                ManifestLoader + validation (ids, deps, cycles, patterns, manifest filters)
│  │  ├─ Inspection/               PackageInspector (first-match ownership, unmatched files kept)
│  │  ├─ Planning/                 BuildPlanner (required/dependency/unknown checks, totals, filters)
│  │  ├─ Staging/                  PackageStager (copy kept files), ManifestPatcher (strip vendor manifest entries), TweakApplier (task XML tweaks)
│  │  ├─ Packaging/                SevenZipRunner, ProcessRunner, SfxConfig, SfxPackageWriter, InstallerBuilder
│  │  ├─ Download/                 DriverDownloader (resume + SHA-256)
│  │  ├─ Catalog/                  IDriverCatalog, JsonDriverCatalog, AmdDriverCatalog + AmdDriverPageParser
│  │  ├─ Platform/                 IGpuDetector + WindowsGpuDetector (registry)
│  │  └─ Util/                     Hashing
│  └─ RadeonClean.App/             net10.0-windows WPF app (CommunityToolkit.Mvvm)
│     ├─ ViewModels/               MainViewModel + step view-models
│     ├─ Views/                    DriverStepView, ComponentsStepView, TweaksStepView, BuildStepView
│     └─ App.xaml(.cs), MainWindow.xaml(.cs), Converters.cs
├─ tests/RadeonClean.Core.Tests/   xunit tests (unit tests + real 7-Zip integration + opt-in real-package layout test)
├─ manifests/                      adrenalin-2026.json, example-layout.json + README (schema, matching rules, checklist)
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
  → BuildPlanner (validate selection, compute removals + manifest filters)
  → PackageStager (copy kept files to temp) → ManifestPatcher (strip removed vendor manifest entries)
  → TweakApplier (scheduled-task XML tweaks on the staged copy)
  → SevenZipRunner.CreateArchiveAsync (7zr.exe, .7z)
  → SfxPackageWriter ([7zSD.sfx][UTF-8 config][archive.7z]) → output setup .exe + SHA-256
```

## Manifests

See [`manifests/README.md`](manifests/README.md) for the schema, matching rules and the contributor checklist. In short: a manifest declares a `layout`, `detectAny` anchors, components (with required/dependency flags and path globs) and tweaks. Files not matching any component are **always kept**: the pipeline never deletes what it cannot classify.

## Safety & legal

- **Local-only:** RadeonClean does not upload anything; the only future network use is downloading drivers from AMD when you ask it to.
- **Signed driver payloads are never modified.** Component rules only remove optional packages/apps; tweaks are installer-level or post-install setting changes.
- **No driver redistribution.** Drivers are downloaded from AMD at runtime; the repo contains no AMD binaries.
- **Trademarks:** not affiliated with AMD; uses names only to describe compatibility. Uses "NVCleanstall" only as a UX inspiration; no code or assets from it are used (clean-room MIT implementation).
- **Third-party:** .NET/WPF (MIT), CommunityToolkit.Mvvm (MIT), xunit (Apache-2.0), 7-Zip `7zr.exe` (LGPL-2.1+, unmodified separate executable, fetched not vendored) and `7zSD.sfx` from the LZMA SDK (public domain, fetched not vendored).

## License

[MIT](LICENSE) © RadeonClean contributors
