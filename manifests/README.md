# Layout manifests

RadeonClean is data-driven: it knows nothing hard-coded about AMD's installer layout.
Each **manifest** describes one extracted driver package layout: which components can be
removed and which tweaks are offered. The app scans every `*.json` in this folder (copied
next to `RadeonClean.exe` as `manifests\`), inspects the selected package folder against each
manifest's `detectAny` patterns, and uses the first one that matches.

> **Status:** the repository ships `adrenalin-2026.json` (tested with Adrenalin 26.12.1) and
> `example-layout.json`, a synthetic layout that never matches real driver packages.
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
      "category": "Drivers",           // chip label: Drivers, Apps, Privacy, Other...
      "required": true,                // cannot be unticked
      "defaultIncluded": true,         // initial checkbox state for optional components
      "dependsOn": [],                 // ids that must be included if this one is included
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
      "id": "disable-telemetry",
      "title": "Disable telemetry tasks",
      "description": "Shown under the title",
      "group": "Privacy",
      "recommended": true,
      "defaultEnabled": false,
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
  always stay checked);
- optional components that should be on by default (for example AMD Settings) are simply left
  out of every preset's `excludedComponentIds`, so they stay checked but can still be unticked;
- at most one preset may set `"default": true`; it is applied when the components step opens.

Picking or changing any checkbox by hand clears the active preset selection.

## Tweaks (build-time)

`action: "scheduledTaskDisable"` is applied during the build to the staged copy of the package:
for every file in the semicolon-separated `parameters.files` list, the task XML's
`Task/Settings/Enabled` element is set to `false` (trigger-level `Enabled` elements are left
alone). Missing files are skipped. The extracted source folder is never modified.

All other actions (`notImplemented`, `registryValue`, `serviceDisable`, `fileWrite`) are shown in
the UI and recorded in the build plan, but are not applied automatically yet.

## Validation

`ManifestLoader` rejects a manifest with any of: unsupported `schemaVersion`, missing
`layout`, invalid/duplicate component, tweak or preset ids, missing titles, components without
paths, invalid glob patterns, dependencies on unknown components, self-dependencies and
dependency cycles, presets that reference unknown or required components, more than one
default preset, invalid `manifestFilters` entries, and `scheduledTaskDisable` tweaks without a
`files` parameter. Invalid manifests are reported in the UI by file name.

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
