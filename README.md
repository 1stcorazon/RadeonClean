# RadeonClean

**Slim AMD Radeon driver packages in a natural, NVCleanstall-style flow.**  
Pick a driver, turn off what you don't want, choose your tweaks, then run AMD Setup directly or create one clean installer file.

> Working title. RadeonClean is an independent, MIT-licensed open-source project and is **not affiliated with, endorsed by, or supported by AMD**. "AMD", "Radeon", "Adrenalin" are trademarks of Advanced Micro Devices, Inc. and are used only to describe compatibility.

## Status: early (v0.1.3)

The architecture, core pipeline, the four-step wizard shell, the live AMD driver catalog and a first real Adrenalin manifest are in place and tested.
Next up: validating trimmed installs on real hardware, install monitoring and post-install tweaks.

## Supported drivers and GPUs

AMD publishes **two packages with the same Adrenalin version number**, split by GPU generation across both discrete cards and Ryzen integrated graphics:

- **RX 7000 / RX 9000 branch** (`win11-b` package, listed on AMD's RX 7600, RX 7800 XT, RX 7900 XTX and RX 9070 XT pages): Radeon RX 7000 and RX 9000 series, plus newer Ryzen integrated graphics (Phoenix, Strix, Strix Halo, Krackan). For Adrenalin 26.12.1 the file is 983 MB.
- **RX 5000 / RX 6000 branch** (`win11-a` package, listed on AMD's RX 6600, RX 6750 XT, RX 6800 XT and RX 5700 XT pages): Radeon RX 5000 and RX 6000 series, plus Ryzen 6000 / 7000 era integrated graphics (Rembrandt, Raphael, DragonRange, Granite Ridge, Mendocino). For Adrenalin 26.12.1 the file is 956 MB.

RadeonClean detects the GPU family and fetches the matching branch automatically. Detection reads the adapter name and PCI device ID, and also looks up AMD display devices under `Enum\PCI`, so it still identifies an RX 6750 XT or RX 6600 after DDU when Windows shows "Microsoft Basic Display Adapter". If no AMD GPU can be identified, the Driver step offers a manual RX 5000 / RX 6000 branch switch. When both a discrete card and an integrated GPU are present, the discrete card decides the branch. **Best driver for my hardware** picks that branch's newest recommended WHQL release, currently **Adrenalin 26.12.1** for both branches. RX 5000 and RX 6000 cards are **not** capped at older versions: 26.12.1 is their latest driver too, it simply comes from the `win11-a` download.

Before the Components step, RadeonClean also parses the package's display INF and checks that it lists the detected GPU's PCI device ID. If a wrong-branch package is chosen (for example a local `win11-b` file for an RX 6750 XT), the app stops with an explanation of AMD Error 182 (unsupported hardware) instead of building or launching an installer that AMD Setup will reject.

| Branch and driver versions tested | Radeon GPUs listed in the package INF | RadeonClean status |
|---|---|---|
| **RX 7000 / RX 9000 branch, 26.11.2 and 26.12.1** (`win11-b`) | RX 7000, RX 9000, newer Ryzen integrated graphics | Layout verified. **26.12.1 installed on an RX 7700 XT**; 26.11.2 verified by the automated real-package test |
| **RX 7000 / RX 9000 branch, older unified releases** (tested 24.12.1, 25.3.1, 25.8.1, 25.9.2, 25.10.2, 25.12.1, 26.1.1, 26.2.2, 26.3.1, 26.5.1) | RX 7000 / RX 9000; releases up to 25.9.2 also include RX 5000 / RX 6000 | Layout verified |
| **RX 5000 / RX 6000 branch, 26.11.2 and 26.12.1** (`win11-a`) | RX 5000, RX 6000, Ryzen 6000 / 7000 era integrated graphics | Layout verified: Recommended plan passes, tweak task XMLs present, vendor manifest patching valid; INF device-ID check verified (`73DF`, `164E`) |
| RX 500 / Polaris / Vega / older, Pro Edition, OEM laptop packages | Not covered by this manifest | Not supported |

### Which driver for which GPU

- **Radeon RX 7000 or RX 9000:** RadeonClean uses AMD's RX 7600 product pages, which list the `win11-b` package. The best-driver pick and every catalog entry download that branch (current recommended: Adrenalin 26.12.1, 983 MB).
- **Radeon RX 5000 or RX 6000:** RadeonClean detects the card and switches to AMD's RX 6600 product pages, which list the separate `win11-a` package for these GPUs (the RX 6750 XT page lists the same `win11-a` file). The best-driver pick and every catalog entry download that branch (current recommended: Adrenalin 26.12.1, 956 MB).
- **Ryzen integrated graphics:** Ryzen 6000 / 7000 era integrated GPUs (Rembrandt, Raphael, DragonRange, Granite Ridge, Mendocino) use the RX 6600 `win11-a` branch; Ryzen 7040 / 8040 and newer integrated GPUs (Phoenix, Strix, Strix Halo, Krackan) use the RX 7600 `win11-b` branch. RadeonClean picks this from the PCI device ID. Laptop users should review the NPU and Camera/ISP switches (Recommended removes them).
- **Discrete card plus integrated GPU:** the discrete card decides the branch, so an RX 7700 XT next to a Raphael iGPU still gets `win11-b`. An iGPU from the other branch never blocks the package that supports the discrete card.
- **Anything else:** legacy branches (RX 500 / Polaris / Vega and older), Pro Edition packages and OEM-customized laptop packages are not covered. A local package can still be tried with Browse for drivers on my PC; if its layout does not match, the app stops with "No manifest matched this package layout" instead of producing a broken installer, and if its display INF has no entry for the detected GPU, the app stops with the Error 182 explanation.

### How this was verified

- **Layout verification (14 packages):** for each tested package, the manifest detects the layout, maps every component folder (missing optional folders simply show "not found"), the Recommended plan succeeds with zero issues, all four tweak task XMLs exist, and patching copies of the real `InstallManifest.json` and `InstallLegacy.json` produces valid JSON with only the excluded package entries removed.
- **GPU series verification:** the display INF of each package was parsed for RX 5000 / RX 6000 / RX 7000 / RX 9000 model strings, Ryzen integrated GPU device IDs and PCI device IDs.
  - RX 7600 `win11-b` packages (26.11.2 and 26.12.1): RX 7000 IDs (`7448`, `744C`, `7470`, `747E`, `7480`, `7489`), RX 9000 IDs (`7550`, `7551`, `7590`) and newer Ryzen integrated IDs (`15BF`, `15C8`, `150E`, `1586`, `1114`, `1902`) are present. RX 5000 / RX 6000 IDs (`731F`, `73BF`, `73DF`, `73FF`, `743F`) are absent from 25.10.2 onward and present in 25.9.2 and older packages. The 26.12.1 `win11-b` INF has **zero entries for `73DF` (RX 6750 XT / RX 6700 XT)**; installing that package on an RX 6750 XT is what makes AMD Setup show Error 182.
  - RX 6600 `win11-a` packages (26.11.2 and 26.12.1): RX 5000 / RX 6000 IDs (`7312`, `731F`, `7340`, `73BF`, `73DF`, `73FF`, `743F`) and model names are present, including 49 `73DF` entries with generic `PCI\VEN_1002&DEV_73DF&REV_x` fallbacks for every board partner. Ryzen 6000 / 7000 era integrated IDs (`164E`, `1681`, `13C0`, `1506`) are present; RX 7000 / RX 9000 IDs and newer Ryzen integrated IDs are absent.
- **Wrong-branch protection:** the automated tests run the INF compatibility check against both real 26.12.1 packages: the RX 6750 XT (`73DF`) is accepted by `win11-a` and rejected by `win11-b` with an Error 182 explanation, and the RX 7700 XT (`747E`) is accepted by `win11-b` and rejected by `win11-a`. RX 7700 XT plus Raphael iGPU still accepts `win11-b`.
- **Actual installation:** verified with **Adrenalin 26.12.1 (`win11-b`) on a Radeon RX 7700 XT**. The RX 5000 / RX 6000 `win11-a` packages were validated at the package, layout and INF level, not installed on an RX 5000 / RX 6000 card here.
- **Extra files and missing parts:** RX 7000 / RX 9000 packages from 24.12.1 through 25.9.2 contain a few extra files the manifest does not map (RadeonLED, USBCPDFW, AMDDIME, I2STDM audio); the RX 5000 / RX 6000 `win11-a` packages contain three RadeonLED files. They are always kept and never slimmed. Some optional switches show "not found in this package" when that version lacks the component (for example HD Audio Controller Extension or the Visual C++ runtime in several 25.x packages).
- **Catalog pages:** RX 7000 / RX 9000 releases come from AMD's RX 7600 current and previous pages; RX 5000 / RX 6000 releases come from AMD's RX 6600 current and previous pages. Both currently list the 30 newest releases, 25.3.1 through 26.12.1.

**Working today**

- **WPF wizard (MVVM):** Driver → Components → Tweaks → Build & install, with live plan preview, validation and error reporting. The step bar uses Fluent icons instead of numbers: download (Driver), cube (Components), wrench (Tweaks) and rocket (Build & install).
- **Windows 11 look (WinUI style), dark & light:** every surface, card, button, input, scrollbar and switch follows the Windows 11 (WinUI) palette and shapes with the red accent kept; dark is the default and a **moon / sun icon button** in the top bar switches the theme live (the title bar, rounded corners and Mica backdrop follow on Windows 11).
- **Windows 11 style top bar with app icon:** a compact single-row top bar with the RadeonClean app icon aligned with the title, the status badge and the theme button. The mark is **Open Bowl RC**: a white R on an AMD red (`#ED1C24`) rounded square tile, with the bowl opening into a C. The same app icon is embedded in the exe so the title bar and taskbar show it too.
- **WinUI switches instead of checkboxes:** Components and Tweaks use Windows 11 toggle switches with **On / Off** labels and the same meaning everywhere: **On keeps it, Off deletes/disables it**. For components, Off removes the part from the package; for tweaks, Off disables the matching AMD background task in the installer and On keeps the task as AMD ships it. All tweaks start **On** (kept) so nothing is disabled unless the user turns it off. Tweak badges say **Safe to turn off** for the verified picks and **Only turn off if needed** for the advanced helper-tasks tweak.
- **Icons:** every component and tweak card has a Fluent UI System Icon on the left (Windows 11 style), and the Driver step uses icons for the detected GPU, the three driver sources, the best-match panel, the refresh and browse buttons and the info line. The manifest picks component/tweak icons with `"icon": "shield"` style names; unknown names fall back to a neutral cube.
- **GPU detection (DDU-safe):** lists display adapters from the Windows display class registry key, flags AMD adapters (PCI vendor `1002`), and falls back to AMD display devices under `Enum\PCI` by hardware ID. After DDU, when Windows shows "Microsoft Basic Display Adapter", the app still recognizes the Radeon and picks the right branch. If no AMD GPU can be identified, the Driver step offers a manual RX 5000 / RX 6000 branch switch.
- **Three driver sources (NVCleanstall-style):**
  - **Best driver for my hardware:** automatically picks the right AMD driver branch for the detected GPU (RX 5000 / RX 6000 cards and Ryzen 6000 / 7000 era integrated graphics use the RX 6600 `win11-a` branch; RX 7000 / RX 9000 cards and Ryzen 7040 / 8040 and newer integrated graphics use the RX 7600 `win11-b` branch), downloads its newest WHQL package from amd.com, verifies it, and unpacks it with 7-Zip. The unpacked package's display INF is checked against the detected GPU's PCI device ID before continuing, so a wrong-branch package is stopped with an Error 182 explanation instead of reaching AMD Setup.
  - **Choose a driver version:** live list of current and previous AMD Adrenalin releases scraped from AMD's product pages (WHQL / Optional badges, release date, size, newest first).
  - **Browse for drivers on my PC:** pick an already-extracted package folder, or an installer `.exe` from disk.
- **Download and extraction progress + cache:** a progress bar in the footer sits right under the download status text, which shows percentage, downloaded size, total size and the live download speed (for example `Downloading Adrenalin 26.12.1 WHQL… 36% (356.22 MB of 983.06 MB, 24.5 MB/s)`), and also shows 7-Zip unpack progress.
  - **Portable cache and output location:** the release is a portable zip. Unzip it anywhere writable and everything stays inside that RadeonClean folder: downloads, extracted packages and staging in `cache` (`cache\downloads`, `cache\extract`, `cache\stage`) and created installer files in `output` (`output\RadeonClean_AMD_Setup.exe` by default). Only when the program folder is not writable (for example `C:\Program Files`) do both fall back to `%LOCALAPPDATA%\RadeonClean`. The cleanup card always shows the exact cache path in use.
  - **Already downloaded earlier:** if the installer for the selected release already exists in `cache\downloads`, is a valid Windows executable (MZ header) and is at least half of the size AMD lists, it is reused immediately after restarting the app too, with no network request (the status shows "Using existing download (…)"). AMD's listed size is approximate (for example 26.11.2 is listed as 887 MB while the actual file is 957 MB), so files noticeably larger than the listed size still count as complete; only files smaller than half of the listed size are treated as incomplete.
  - **Partial download:** an interrupted download stays as `<file>.part` and the next attempt resumes it with an HTTP Range request instead of starting over.
  - **Wrong or changed file:** if an existing file is much smaller or larger than the size listed by AMD (for example AMD replaced the file behind the same name), it is downloaded again; a non-executable result is rejected.
  - **Already extracted:** unpacked packages are cached by installer name and byte length in `cache\extract` and reused without unpacking again (the status shows "Using the cached driver package"). A different driver version gets its own download and extract folder, which the end-of-flow cleanup can remove.
- **Manifest-driven inspection:** `manifests/*.json` describe each package layout: required/optional components, path globs, dependencies, tweaks. Unmatched files are always kept.
- **Real Adrenalin manifest (`adrenalin-2026`):** maps the combined installer layout, verified against 14 packages from Adrenalin 24.12.1 through 26.12.1, including both the `win11-b` RX 7000 / RX 9000 26.12.1 package and the `win11-a` RX 5000 / RX 6000 26.12.1 package, and installed with 26.12.1 on an RX 7700 XT (see [Supported drivers and GPUs](#supported-drivers-and-gpus)). Installer framework and display driver are required; audio parts, NPU (Ryzen AI), camera/ISP, USB-C, AMD Settings (branding), Visual C++ redistributable, Ryzen Master SDK and the User Experience Program are optional. Every component shows its original package/folder name in parentheses next to the friendly title.
- **Display driver components (like RadeonSoftwareSlimmer):** inside the display driver folder, **AMD Crash Defender**, **AMD Noise Suppression**, **HD Audio Controller Extension** and **AMD Controller Emulation (AMD Link)** are separate switches, on by default. Turning one off removes that sub-package from the staged display driver; Crash Defender also notes that Windows can still register its service after setup.
- **Simplified components page:** one-line descriptions, no category badges and no repeated helper text; the only extra hint appears when a group switch is keeping a part off. Disabling a part shows one short message ("Audio Drivers is off, so this part is off too.").
- **Audio group with master switch:** **Audio Drivers** is a master switch. While it is on, **HDMI / DisplayPort Audio** and **Audio CoProcessor, SoundWire & Streaming** are on by default and can each be turned off (for example when you never use monitor audio). Turning Audio Drivers off forces both off, disables their switches and greys them out until Audio Drivers is turned on again.
- **Presets (only two), managing display parts too:** quick-selection pills above the component list: **Recommended** (default; keeps the display driver core, monitor audio support, AMD Settings and the audio parts; removes telemetry, NPU, camera/ISP, Ryzen Master SDK, AMD Crash Defender, AMD Noise Suppression and AMD Controller Emulation) and **Full debloat** (keeps only installer framework, display driver core and AMD Settings; also removes every audio driver, HD Audio Controller Extension, Crash Defender, Noise Suppression, AMD Controller Emulation, USB-C, Visual C++, Ryzen Master SDK, NPU, camera/ISP and telemetry). Presets only move the switches: the display driver is locked on, AMD Settings stays on by default in every preset but can be turned off. Any manual switch change clears the active preset highlight.
- **Build & install modes and plan:** the Build plan card shows the destination for the selected mode. In the default **Run installer when ready (fast)** mode it shows the extracted installer folder (`cache\stage` inside the RadeonClean folder; each build creates a `run-YYYYMMDD-HHMMSS` folder there) and no `.exe` is created. **Build & run installer** stages the trimmed files and launches AMD Setup right away; **Build & show in folder** stages the same trimmed folder and opens it in Explorer without launching AMD Setup. The alternative **Create installer file (.exe, slow)** uses fast 7-Zip compression (level 1) into one RadeonClean self-extracting `.exe`, saved by default to `output\RadeonClean_AMD_Setup.exe` inside the RadeonClean folder; afterwards a prompt asks whether to **Run installer now** or **Just keep the file**, and **Create & show in folder** builds the file and opens Explorer with it selected. After either mode has produced a result, the secondary button becomes **Show in folder** and only opens the existing staging folder or created `.exe` without rebuilding.
- **What the slow .exe is:** it is RadeonClean's own 7-Zip self-extracting wrapper around the trimmed AMD package, not AMD's original signed bootstrapper. When run, it unpacks the trimmed package to a temporary folder and starts AMD's official `Setup.exe` from it. The wrapper carries the RadeonClean Open Bowl RC icon: the bundled `7zSD.sfx` is copied to a temporary branded module with RadeonClean's icon resources while the original file stays unmodified. It intentionally does not use AMD's logo, since it is not an official AMD release.
- **Clean install help and official links only:** the Driver step reminds you to uninstall old graphics drivers with **DDU (Display Driver Uninstaller)** in Safe Mode if drivers are already installed, with an **Official DDU page** button (wagnardsoft.com). An **Official AMD download page** button (amd.com) is there for manual downloads. External links point only to first-party official pages, never mirrors.
- **Pending restart warning (AMD Error 206):** the Build step checks the Windows pending-update/restart flags (`Component Based Servicing\RebootPending`, `WindowsUpdate\Auto Update\RebootRequired`, `PendingFileRenameOperations`, `UpdateExeVolatile`). If Windows needs a restart, a red banner explains that AMD Setup will stop with Error 206 ("pending Windows install or update") until Windows is restarted.
- **Cleanup at the end:** after building, RadeonClean offers to remove its temporary files in the `cache` folder next to RadeonClean.exe (`downloads`, `extract` and `stage`). Created installer files are never touched. In the **Create installer file** flow the prompt has a **Clean up temporary files** switch on by default, and choosing Run installer now or Just keep the file runs the cleanup. In the default direct-run flow a **Clean up now** button appears after AMD Setup is launched; click it once the installation has finished. Cleanup never deletes the active staging folder while AMD Setup is still running: the AMD installer is a chain of processes (bootstrap `Setup.exe`, elevated `AMDSoftwareInstaller.exe`, helpers) and the bootstrap exits early, so removing staging files behind the running installer causes AMD error 186 ("Config folder Not Found"). If you click too early, the staging folder is kept and you can click Clean up now again afterwards.
- **Vendor manifest filtering:** when a component is excluded, its entries are also stripped from AMD's JSON manifests (`Config/InstallManifest.json`, `InstallLegacy.json`, `cccmanifest_64.json`) in the staged copy, so the vendor installer no longer references removed files.
- **Build-time tweaks (kept by default, turn off to disable):** four switches rewrite AMD's scheduled-task XML files in the staged package (`scheduledTaskDisable`) when turned off, titled by the task they manage instead of starting with "Disable": **AMD auto-update background tasks** (AMD Updater, AMD COMPUTE, AMD RELAUNCHER), **User Experience Program tasks** (AMDInstallLauncher, AMDInstallUEP), **AMD Link tasks** (AMDLinkUpdate, ModifyLinkUpdate; AMD Link is discontinued) and **AMD helper tasks** (EnableWindowsDriverSearch, AMDScoSupportTypeUpdate, AMDUWPLauncher). All start On (kept). The first three are marked **Safe to turn off**; the helper-tasks tweak is marked **Only turn off if needed** and its description explains why: inspecting the task XMLs and `InstallManagerApp.exe` shows they do hardware- or feature-specific work (Bluetooth SCO call audio on affected AMD laptops, AMD Software UWP auto-launch, re-enabling Windows driver search after setup).
- **Plan validation:** required components can't be removed, missing dependencies are reported, unknown ids rejected.
- **Staging + repacking:** copies only kept files, applies manifest filters and tweaks to the staged copy, creates a `.7z` with `7zr.exe` and wraps it with a branded copy of the `7zSD.sfx` installer module (RadeonClean icon resources) into a single setup `.exe`, with SHA-256 of the output.
- **Resumable downloader** (`DriverDownloader`): HTTP Range resume, progress, SHA-256 verification, skip-if-already-verified.
- **145 unit/integration tests** (including real 7-Zip archive + SFX build and RadeonClean icon branding when the tools are fetched, AMD page parser tests, separate RX 7600 / RX 6600 catalog branch tests, GPU name / PCI device-ID / integrated-graphics branch mapping tests, display-INF compatibility tests for Error 182, download reuse, portable cache / output location and cache cleanup tests, opt-in real-package layout tests via `RADEONCLEAN_PACKAGE_DIR` and `RADEONCLEAN_PACKAGE_DIR_RX6000`, and an opt-in saved-page parser test via `RADEONCLEAN_AMD_PAGES_DIR`).

**Next milestones**

1. **Real-world install validation:** build a trimmed package for Adrenalin 26.12.1 and verify it installs cleanly in a VM snapshot; adjust the manifest if AMD's setup expects removed packages.
2. **More tweak actions:** post-install registry and service actions next to the build-time scheduled-task tweaks (the manifest schema and build plan already carry tweak selections).
3. **Install monitor:** watch the launched AMD `Setup.exe` and show progress like NVCleanstall does.
4. **More GPU coverage:** the catalog covers AMD's two current branches through the RX 7600 and RX 6600 pages; add legacy branches (RX 500 / Polaris / Vega), Pro Edition and OEM laptop packages.
5. **Polish:** screenshots and code signing (SignPath / cert) for SmartScreen reputation.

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

With the demo package: turn off the *Telemetry* and *AMD Software* switches, choose your tweaks, continue to **Build & install**, then use the default **Run installer when ready** or **Create installer file (.exe, slow)** (the created installer lands in `output\RadeonClean_AMD_Setup.exe` inside the RadeonClean folder).

> The real `adrenalin-2026` manifest matches the extracted combined-installer layout (for example `whql-amd-software-adrenalin-edition-26.12.1-win11-b`). Layouts without a matching manifest show a clear "no manifest matched" message.

> **Portable release zip:** unzip the release folder anywhere writable and run `RadeonClean.exe`. The cache (`cache\downloads`, `cache\extract`, `cache\stage`) and created installer files (`output\RadeonClean_AMD_Setup.exe`) stay in that same RadeonClean folder, and the cleanup card shows the exact cache path. Only when the program folder is read-only (for example `C:\Program Files`) does RadeonClean fall back to `%LOCALAPPDATA%\RadeonClean`.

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
│  │  ├─ Packaging/                SevenZipRunner, ProcessRunner, SfxConfig, SfxPackageWriter, SfxIconBrander (RadeonClean icon resources on the SFX wrapper), InstallerBuilder
│  │  ├─ Download/                 DriverDownloader (resume + SHA-256), DownloadCache (reuse existing installers)
│  │  ├─ Catalog/                  IDriverCatalog, JsonDriverCatalog, AmdDriverCatalog + AmdDriverPageParser (RX 7600 and RX 6600 branches), DriverCompatibility (GPU to branch mapping), DriverPackageCompatibility (display INF vs detected GPU check)
│  │  ├─ Platform/                 IGpuDetector + WindowsGpuDetector (display class + Enum\PCI fallback), AmdPciIds (RX 5000 / RX 6000 and RX 7000 / RX 9000 device IDs)
│  │  └─ Util/                     Hashing, CacheCleanup (downloads / extract / stage cleanup), CacheLocations (portable cache and output folders inside RadeonClean, fallback to %LOCALAPPDATA%)
│  └─ RadeonClean.App/             net10.0-windows WPF app (CommunityToolkit.Mvvm)
│     ├─ ViewModels/               MainViewModel + step view-models
│     ├─ Views/                    DriverStepView, ComponentsStepView, TweaksStepView, BuildStepView
│     ├─ Assets/                   RadeonClean.ico (exe, title bar, taskbar), RadeonCleanLogo.png / .svg (top bar, Open Bowl RC mark)
│     ├─ Themes/                  Dark.xaml, Light.xaml (WinUI palette, red accent), Icons.xaml (Fluent UI icons)
│     └─ App.xaml(.cs), MainWindow.xaml(.cs), Converters.cs, ThemeManager.cs
├─ tests/RadeonClean.Core.Tests/   xunit tests (unit tests + real 7-Zip integration + opt-in real-package layout test)
├─ manifests/                      adrenalin-2026.json, example-layout.json + README (schema, matching rules, checklist)
├─ third_party/7zip/               README only; binaries fetched by script and git-ignored
├─ third_party/fluentui-icons/     MIT license + note for the Fluent UI System Icons used in Icons.xaml
├─ scripts/                        fetch-7zip.ps1, make-demo-package.ps1
├─ design/logo-proposals/          20 SVG logo proposals + preview sheets (chosen: 06 Open Bowl RC)
├─ packaging/PORTABLE-README.txt   README.txt shipped inside the release zip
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

- **Local-only:** RadeonClean does not upload anything; the only network use is loading AMD's public driver listing and downloading drivers from AMD when you ask it to. External buttons open only official first-party pages: AMD's driver download page (`amd.com`) and Wagnardsoft's DDU page (`wagnardsoft.com`), never mirrors or bundles.
- **Signed driver payloads are never modified.** Component rules only remove optional packages/apps; tweaks are installer-level or post-install setting changes.
- **No driver redistribution.** Drivers are downloaded from AMD at runtime; the repo contains no AMD binaries.
- **Trademarks:** not affiliated with AMD; uses names only to describe compatibility. Uses "NVCleanstall" only as a UX inspiration; no code or assets from it are used (clean-room MIT implementation).
- **Third-party:** .NET/WPF (MIT), CommunityToolkit.Mvvm (MIT), xunit (Apache-2.0), 7-Zip `7zr.exe` (LGPL-2.1+, unmodified separate executable, fetched not vendored), `7zSD.sfx` from the LZMA SDK (public domain, fetched not vendored; created installers use a temporary copy with RadeonClean's own icon resources) and [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons) (MIT, path data embedded in `Themes/Icons.xaml`, license in `third_party/fluentui-icons`).

## License

[MIT](LICENSE) © RadeonClean contributors
