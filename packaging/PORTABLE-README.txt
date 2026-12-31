RadeonClean v0.1.3 (portable, Windows 10/11 x64)
=================================================

RadeonClean trims AMD Radeon driver packages: pick a driver, switch off what you do not need,
then run AMD Setup directly or create one installer file.

No installation needed. Unzip this folder anywhere writable (for example Downloads or Desktop)
and run RadeonClean.exe. The .NET runtime is bundled, nothing else has to be installed.


First run
---------

- Windows SmartScreen may warn because RadeonClean.exe is not code-signed yet. Click
  "More info" and then "Run anyway".
- RadeonClean keeps its downloaded installers, unpacked drivers and staging files in the
  "cache" folder inside this same RadeonClean folder (created on first launch). Created
  installer files go to the "output" folder inside this same folder by default
  (output\RadeonClean_AMD_Setup.exe). The Build step offers cleanup: created installer files
  are never deleted; after a direct run click "Clean up now" once AMD Setup has finished.
- If you already have graphics drivers installed, uninstall them first with DDU (Display
  Driver Uninstaller) in Safe Mode. The Driver step has a button for the official DDU page
  (wagnardsoft.com) and a link to AMD's official download page (amd.com).
- If Windows has a pending update or restart, AMD Setup stops with Error 206. RadeonClean
  shows a red warning on the Build step; restart Windows and try again.


Supported drivers and GPUs
--------------------------

- Layout verified against 14 real packages from Adrenalin 24.12.1 through 26.12.1.
  26.12.1 (WHQL) was installed on a Radeon RX 7700 XT.
- AMD publishes two packages with the same Adrenalin version number:
  * Radeon RX 7000 / RX 9000 series (plus newer Ryzen integrated graphics: Phoenix, Strix,
    Strix Halo, Krackan): the "win11-b" package from AMD's RX 7600 page (26.12.1, 983 MB).
  * Radeon RX 5000 / RX 6000 series (plus Ryzen 6000 / 7000 era integrated graphics:
    Rembrandt, Raphael, DragonRange, Granite Ridge, Mendocino): the separate "win11-a"
    package from AMD's RX 6600 / RX 6750 XT page (26.12.1, 956 MB).
  RadeonClean detects the GPU family (adapter name and PCI device ID, also after DDU when
  Windows shows "Microsoft Basic Display Adapter") and automatically uses the matching
  branch. The latest Adrenalin 26.12.1 is available for RX 5000 and RX 6000 as well, it just
  comes from the "win11-a" download. The RX 5000 / RX 6000 26.11.2 and 26.12.1 packages were
  validated at the package and layout level.
- AMD Setup shows Error 182 ("graphics hardware ... not supported") when the wrong branch is
  installed, for example the win11-b package on an RX 6750 XT. RadeonClean checks the
  package's display INF against the detected GPU before building and stops with a clear
  explanation if the package does not list the card.
- Not supported: RX 500 / Polaris / Vega and older, AMD Software: Pro Edition, OEM-customized
  laptop packages, NVIDIA and Intel GPUs.
- The catalog lists the 30 newest releases from AMD's driver pages. If a package layout does
  not match, RadeonClean stops with a clear message instead of building a broken installer.


Using RadeonClean
-----------------

1. Driver: choose the best driver for your hardware, pick a version from AMD's list, or
   browse for a driver installer / extracted folder on your PC. Downloading and unpacking
   happen automatically and are cached for next time.
2. Components: switches turned on are kept, switches turned off are removed (AMD Settings,
   audio parts, Crash Defender, Noise Suppression, NPU, camera, telemetry, and so on).
   Start with "Recommended" or "Full debloat", or flip individual switches.
3. Tweaks: optional AMD background tasks. On keeps the task, Off disables it in the
   installer. All start On; "Safe to turn off" marks the ones without side effects.
4. Build & install:
   - "Run installer when ready (fast)" (default) skips 7-Zip repacking: the trimmed files
     are copied to cache\stage\run-* and AMD Setup starts directly from Setup.exe. The Build
     plan shows this extracted installer folder when fast mode is selected. "Build & show in
     folder" stages the same folder and opens it without starting AMD Setup. Clean up
     afterwards with "Clean up now".
   - "Create installer file (.exe, slow)" packs the trimmed files into one RadeonClean
     self-extracting .exe at output\RadeonClean_AMD_Setup.exe inside this folder. The .exe
     is a RadeonClean 7-Zip wrapper (with the RadeonClean icon, not an AMD logo): when run,
     it unpacks the trimmed package and starts AMD's official Setup.exe. "Create & show in
     folder" builds it and opens Explorer with the file selected. At the end you can run it
     or just keep it, with the cleanup switch on by default.
   - After a result exists, the secondary button changes to "Show in folder" and only opens
     the existing staging folder or created .exe without rebuilding.
   - If this RadeonClean folder is read-only (for example under Program Files), the cache and
     output folders fall back to %LOCALAPPDATA%\RadeonClean.


Notes
-----

- RadeonClean only trims the installer package. Signed AMD driver binaries, INF files and
  catalog signatures are never modified.
- Only official first-party pages are opened from the app (amd.com and wagnardsoft.com).
- License: MIT (see LICENSE).
- Third-party: .NET/WPF (MIT), CommunityToolkit.Mvvm (MIT), 7-Zip 7zr.exe (LGPL 2.1+,
  unmodified separate executable, license in third_party\7zip\License.txt), 7zSD.sfx from
  the LZMA SDK (public domain), Fluent UI System Icons (MIT, see
  third_party\fluentui-icons\LICENSE).
- RadeonClean is an independent project, not affiliated with, endorsed by or supported by
  AMD. AMD, Radeon and Adrenalin are trademarks of Advanced Micro Devices, Inc. and are used
  only to describe compatibility.
