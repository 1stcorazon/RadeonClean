# Layout manifests

RadeonClean is data-driven: it knows nothing hard-coded about AMD's installer layout.
Each **manifest** describes one extracted driver package layout — which components can be
removed and which tweaks are offered. The app scans every `*.json` in this folder (copied
next to `RadeonClean.exe` as `manifests\`), inspects the selected package folder against each
manifest's `detectAny` patterns, and uses the first one that matches.

> **Status:** the repository ships only `example-layout.json`, a clearly-labelled synthetic
> layout that never matches real driver packages. Real Adrenalin manifests are the next
> milestone (see the roadmap in the root `README.md`).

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
      "category": "Drivers",           // chip label: Drivers, Apps, Privacy, Other...
      "required": true,                // cannot be unticked
      "defaultIncluded": true,         // initial checkbox state for optional components
      "dependsOn": [],                 // ids that must be included if this one is included
      "paths": ["Packages/Drivers/Display"]  // globs relative to the package root
    }
  ],
  "tweaks": [
    {
      "id": "disable-telemetry",
      "title": "Disable telemetry",
      "description": "Shown under the title",
      "group": "Privacy",
      "recommended": true,
      "defaultEnabled": false,
      "requiresAdmin": true,
      "action": "notImplemented",      // notImplemented | registryValue | serviceDisable | scheduledTaskDisable | fileWrite
      "parameters": {}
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
- Files that match **no** component are *unmatched* — they are counted in the UI, always
  kept, and never deleted. When unsure, do not add a rule.

## Validation

`ManifestLoader` rejects a manifest with any of: unsupported `schemaVersion`, missing
`layout`, invalid/duplicate component or tweak ids, missing titles, components without paths,
invalid glob patterns, dependencies on unknown components, self-dependencies and dependency
cycles. Invalid manifests are reported in the UI by file name.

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
6. **Never** point rules at `*.sys` / `*.inf` driver payloads to "tweak" them — driver
   binaries are signed and must stay untouched. Tweaks describe installer-level or
   post-install settings only.
