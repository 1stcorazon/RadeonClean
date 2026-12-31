# 7-Zip tools (downloaded, not committed)

The binaries in this folder are **not tracked by git**. Run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/fetch-7zip.ps1
```

It downloads and places two unmodified files here:

| File | Purpose | Source | License |
|---|---|---|---|
| `7zr.exe` | Creates `.7z` archives and unpacks installer `.exe` packages | <https://www.7-zip.org/a/7zr.exe> | 7-Zip (GNU LGPL 2.1+) |
| `7zSD.sfx` | Installer SFX module prepended to the archive (`7zSD.sfx + config + archive.7z`) | LZMA SDK package linked from <https://www.7-zip.org/sdk.html> (`bin\7zSD.sfx`) | LZMA SDK (public domain) |

Both files are redistributed unmodified. If you build a release, keep them alongside the app
(`third_party\7zip\`) and include 7-Zip's license text (<https://www.7-zip.org/license.txt>).
RadeonClean invokes them only as separate executables and never links against 7-Zip code.

When RadeonClean creates a self-extracting installer, it works on a temporary copy of
`7zSD.sfx` whose icon resources are replaced with RadeonClean's own Open Bowl RC icon (via the
Windows resource update APIs, `SfxIconBrander`); the `7zSD.sfx` file in this folder is never
modified. The created `.exe` is a RadeonClean wrapper around AMD's official Setup files, not an
AMD-signed installer, and intentionally carries no AMD logo.
