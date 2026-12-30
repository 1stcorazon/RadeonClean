# Layout manifests

RadeonClean is data-driven: it knows nothing hard-coded about AMD's installer layout.
Each **manifest** describes one extracted driver package layout: which components can be
removed and which tweaks are offered. The app scans every `*.json` in this folder (copied
next to `RadeonClean.exe` as `manifests\`), inspects the selected package folder against each
manifest's `detectAny` patterns, and uses the first one that matches.

> **Status:** the repository ships `adrenalin-2026.json` (layout-verified against 14 real
> packages from Adrenalin 24.12.1 through 26.12.1, including both the RX 7000 / RX 9000
> `win11-b` package and the separate RX 5000 / RX 6000 `win11-a` package, and installed with
> 26.12.1 on a Radeon RX 7700 XT) and `example-layout.json`, a synthetic layout that never
> matches real driver packages. See the main README section "Supported drivers and GPUs" for
> the full table.
> To verify a manifest against a local extracted package, point `RADEONCLEAN_PACKAGE_DIR`
> at it and run the tests:
> `RADEONCLEAN_PACKAGE_DIR=C:\path\to\extracted\package dotnet test tests/RadeonClean.Core.Tests`.

## Schema (`schemaVersion: "1"`)

```jsonc
{
  "schemaVersion": "1",
  "layout": "adrenalin-2026",          // stable id, lowercase [a-z0-9._-]
  "description": "Short human note",
  "detectAny": ["Packages/Drivers/Display/**"],   // if non-empty, at least one pattern must match a file
  "components": [
    {
      "id": "display-driver",          // lowercase [a-z0-9._-], unique
      "title": "Display Driver",
      "description": "Shown under the title in the UI",
      "packageName": "Packages\\Drivers\\Display\\WT6A_INF", // original package/folder name, shown in parentheses
      "icon": "desktop",               // optional: icon name from Themes/Icons.xaml ("shield", "usb_plug", ...)
      "category": "Drivers",           // category label stored in the manifest (not shown on cards)
      "required": true,                // cannot be switched off
      "defaultIncluded": true,         // initial switch state for optional components
      "dependsOn": [],                 // ids that must be included if this one is included (and that act as parent switches)
      "paths": ["Packages/Drivers/Display"], // globs relative to the package root
      "manifestFilters": [             // optional: vendor manifest entries to strip when excluded
        { "file": "Config/InstallManifest.json", "arrayPath": "Packages.Package", "field": "Info.url", "prefix": "Drivers\\Audio" }
      ]
    }
  ],
  "presets": [
    {
      "id": "recommended",             // lowercase [a-z0-9._-], unique
      "title": "Recommended",
      "description": "Shown under the preset buttons",
      "excludedComponentIds": ["uep-telemetry"], // everything else is included; required components are not allowed here
      "default": true                  // applied automatically when the components step opens
    }
  ],
  "tweaks": [
    {
      "id": "uep-tasks",
      "title": "User Experience Program tasks", // name the task; do not start with "Disable"
      "description": "Turns off the tasks that install the optional program after setup.",
      "group": "Privacy",
      "icon": "shield_checkmark",      // optional: icon shown on the left of the tweak card
      "recommended": true,
      "defaultEnabled": false,         // false = task is kept by default (switch starts On); keep this false
      "requiresAdmin": false,
      "action": "scheduledTaskDisable", // notImplemented | scheduledTaskDisable (others are reserved)
      "parameters": { "files": "Config/AMDAUEPInstaller.xml;Config/InstallUEP.xml" }
    }
  ]
}
```

## Path matching rules

- Paths are relative to the **package root**, use `/`, and are matched case-insensitively.
- `*` matches within one path segment, `?` one character, `**` any number of segments.
- A pattern naming a directory also covers everything beneath it
  (`Packages/Apps/Telemetry` → `Packages/Apps/Telemetry/x.exe`).
- **Ownership is first-match:** the first component (in manifest order) whose pattern matches
  a file owns it. Keep component rules non-overlapping and specific ones first.
- Files that match **no** component are *unmatched*: they are counted in the UI, always
  kept, and never deleted. When unsure, do not add a rule.
- Specific parts must come **before** the broader component that would otherwise own them.
  For example, the display driver parts (`display-crash-defender`, `display-noise-suppression`,
  ...) are listed before `display-driver` so they own their `WT6A_INF\amdfendr` style folders.

## Parent groups and master switches

A component that another component lists in `dependsOn` becomes a **parent**. Its switch acts
as a master switch and the components depending on it are shown indented beneath it:

- A parent may omit `paths` when it only groups its children (like `audio-drivers`). It then owns
  no files itself: the files belong to the children, and the parent shows the combined size.
- While the parent switch is on, each child is on by default and can be turned off on its own
  (for example, turn off only *HDMI / DisplayPort Audio* while keeping the other audio parts).
- When the parent switch is off, its children are forced off, greyed out and cannot be toggled.
  Their individual preference is remembered, so turning the parent back on brings back the
  children that were previously on.
- When a parent is off, the UI sends both the parent and its children as excluded, so the build
  plan never contains a kept child whose parent is excluded.
- A `required` component can be a parent too (like `display-driver`): its own switch is locked on
  and its children stay toggleable.

## Vendor manifest filters

`manifestFilters` lets an excluded component also remove its own entries from AMD's installer
JSON files while the package is staged for the build (the selected source folder is never
modified):

- `file`: relative path of a JSON file inside the package, for example `Config/InstallManifest.json`.
- `arrayPath`: dot-separated path to the JSON array, for example `Packages.Package`.
- `field`: dot-separated field of each array element, for example `Info.url`.
- `prefix`: entries whose field value starts with this text (case-insensitive) are removed.
  JSON values contain single backslashes, so write `"Drivers\\Audio"` in the manifest file.

Notes:

- Filters only touch staged copies during a build, never the extracted source folder.
- Missing files, invalid JSON and entries that match nothing are left untouched.
- Filtering is best-effort: it removes references, but AMD's setup behaviour still has to be
  verified by installing the built package on a test machine.

## Presets

Presets are quick selections shown as pill buttons above the component list. A preset lists the
components it excludes; every other component is included. Rules enforced by validation:

- ids are unique lowercase identifiers and every referenced component must exist;
- a preset may not exclude a `required` component (so the display driver and installer framework
  always stay on);
- optional components that should be on by default (for example AMD Settings) are simply left
  out of every preset's `excludedComponentIds`, so they stay on but can still be switched off;
- excluding a parent removes its children too, so a preset can just name the parent (the UI
  still sends the gated children as excluded);
- at most one preset may set `"default": true`; it is applied when the components step opens.

The shipped `adrenalin-2026.json` defines only two presets, **Recommended** and **Full debloat**.
Both manage the optional display driver parts too: Recommended drops Crash Defender, Noise
Suppression and AMD Link controller emulation while keeping monitor audio support, and Full
debloat drops all four display parts. Anything else is up to the user's switches. Turning any
switch by hand clears the active preset selection.

## Icons

Components and tweaks take an optional `"icon"` name. The app turns `snake_case` into the
resource key `IconPascalCase` and looks it up in `src/RadeonClean.App/Themes/Icons.xaml`
(Fluent UI System Icons, MIT, 20px regular). Available names in the current icon set:

`box`, `cube`, `desktop`, `shield`, `mic`, `speaker_1`, `speaker_2`, `tv`, `laptop`, `games`,
`sparkle`, `camera`, `usb_plug`, `settings`, `code`, `gauge`, `data_usage`, `arrow_sync`,
`shield_checkmark`, `link`, `weather_moon`, `weather_sunny`, `wrench`, `arrow_download`,
`apps_list`, `folder_open`, `checkmark_circle`, `info`, `arrow_clockwise`, `document`, `rocket`

Unknown or empty names fall back to `cube`, so adding a new icon is just adding its geometry
resource and using the matching name.

## Tweaks (build-time, kept by default)

Tweaks use the same switch meaning as components: **On keeps the AMD task, Off disables it in
the installer**. In the manifest, `"defaultEnabled": false` means the tweak is not applied by
default, so the task is kept and the switch starts On; `"defaultEnabled": true` would mean the
task is not kept by default. All shipped tweaks use `false`. Titles name the task instead of
starting with "Disable" ("AMD auto-update background tasks", "User Experience Program tasks",
"AMD Link tasks", "AMD helper tasks"). Recommended tweaks show a "Safe to turn off" badge;
tweaks with `"recommended": false` show "Only turn off if needed" and should explain the
trade-offs in their description.

`action: "scheduledTaskDisable"` is applied during the build to the staged copy of the package:
for every file in the semicolon-separated `parameters.files` list, the task XML's
`Task/Settings/Enabled` element is set to `false` (trigger-level `Enabled` elements are left
alone). Missing files are skipped. The extracted source folder is never modified.

The shipped `adrenalin-2026.json` offers a fourth tweak, **AMD helper tasks**
(`EnableWindowsDriverSearch`, `AMDScoSupportTypeUpdate`, `AMDUWPLauncher`), with
`"recommended": false` and `"defaultEnabled": false` (so it starts On/kept and shows "Only turn
off if needed"). Its description explains why: the task XMLs and `InstallManagerApp.exe` show
hardware- or feature-specific work (Bluetooth SCO support type on certain AMD laptops, Windows
driver update search, launching the AMD UWP app). Keep such explanations in the description for
any advanced tweak so users can decide before turning it off.

All other actions (`notImplemented`, `registryValue`, `serviceDisable`, `fileWrite`) are shown in
the UI and recorded in the build plan, but are not applied automatically yet.

## Validation

`ManifestLoader` rejects a manifest with any of: unsupported `schemaVersion`, missing
`layout`, invalid/duplicate component, tweak or preset ids, missing titles, components without
paths that are not the parent of another component, invalid glob patterns, dependencies on
unknown components, self-dependencies and dependency cycles, presets that reference unknown or
required components, more than one default preset, invalid `manifestFilters` entries, and
`scheduledTaskDisable` tweaks without a `files` parameter. Invalid manifests are reported in
the UI by file name.

## Adding a real Adrenalin layout (contributor checklist)

1. Obtain an official AMD Adrenalin package and unpack it (RadeonClean can do this with
   7-Zip when you pick the installer `.exe`).
2. List the extracted tree and identify optional component folders (apps, telemetry, add-ons)
   and the folders that are **required** (display driver, audio driver, anything the
   installer needs to run).
3. Create `adrenalin-<layout>.json` here. Give every rule a precise `paths` value; make the
   display driver `required: true`.
4. Add a short `description` and, if applicable, a `detectAny` anchor that only exists in
   that layout.
5. Test against at least two driver versions of that layout with
   `dotnet test tests/RadeonClean.Core.Tests` (fixture tests) and by running the app.
6. **Never** point rules at `*.sys` / `*.inf` driver payloads to "tweak" them: driver
   binaries are signed and must stay untouched. Tweaks describe installer-level or
   post-install settings only.
