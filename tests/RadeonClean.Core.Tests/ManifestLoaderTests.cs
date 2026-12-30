using RadeonClean.Core.Manifests;

namespace RadeonClean.Core.Tests;

public class ManifestLoaderTests
{
    private const string ValidManifest = """
    {
      "schemaVersion": "1",
      "layout": "adrenalin-test",
      "description": "Synthetic layout used by tests",
      "detectAny": ["Packages/Drivers/Display/**"],
      "components": [
        { "id": "display-driver", "title": "Display Driver", "required": true, "paths": ["Packages/Drivers/Display"] },
        { "id": "amd-link", "title": "AMD Link", "category": "Apps", "paths": ["Packages/Apps/AMD Link"] },
        { "id": "amd-app", "title": "AMD Software", "category": "Apps", "dependsOn": ["amd-link"], "paths": ["Packages/Apps/AMD Software"] }
      ],
      "tweaks": [
        { "id": "disable-telemetry", "title": "Disable telemetry", "group": "Privacy", "recommended": true, "defaultEnabled": true },
        { "id": "disable-crash-defender", "title": "Disable Crash Defender", "group": "Services", "action": "serviceDisable", "parameters": { "service": "AMD Crash Defender Service" } }
      ]
    }
    """;

    [Fact]
    public async Task LoadsValidManifest()
    {
        var manifest = await ManifestLoader.LoadFromJsonAsync(ValidManifest);
        Assert.Equal("1", manifest.SchemaVersion);
        Assert.Equal("adrenalin-test", manifest.Layout);
        Assert.Equal(3, manifest.Components.Count);
        Assert.True(manifest.Components[0].Required);
        Assert.Equal(["amd-link"], manifest.Components[2].DependsOn);
        Assert.Equal(2, manifest.Tweaks.Count);
        Assert.True(manifest.Tweaks[0].Recommended);
        Assert.Equal(RadeonClean.Core.Models.TweakActionKind.ServiceDisable, manifest.Tweaks[1].Action);
        Assert.Equal("AMD Crash Defender Service", manifest.Tweaks[1].Parameters["service"]);
    }

    [Fact]
    public async Task MinimalManifestUsesDefaults()
    {
        var manifest = await ManifestLoader.LoadFromJsonAsync("""{ "layout": "minimal" }""");
        Assert.Equal("1", manifest.SchemaVersion);
        Assert.Empty(manifest.Components);
        Assert.Empty(manifest.Tweaks);
        Assert.Empty(manifest.DetectAny);
    }

    [Fact]
    public async Task DuplicateComponentIdsAreRejected()
    {
        var ex = await Assert.ThrowsAsync<ManifestException>(() => ManifestLoader.LoadFromJsonAsync("""
        {
          "layout": "dup",
          "components": [
            { "id": "app", "title": "A", "paths": ["a"] },
            { "id": "app", "title": "B", "paths": ["b"] }
          ]
        }
        """));
        Assert.Contains(ex.Errors, e => e.Contains("Duplicate component id 'app'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnknownDependencyIsRejected()
    {
        var ex = await Assert.ThrowsAsync<ManifestException>(() => ManifestLoader.LoadFromJsonAsync("""
        {
          "layout": "dep",
          "components": [
            { "id": "app", "title": "A", "dependsOn": ["missing"], "paths": ["a"] }
          ]
        }
        """));
        Assert.Contains(ex.Errors, e => e.Contains("unknown component 'missing'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DependencyCyclesAreRejected()
    {
        var ex = await Assert.ThrowsAsync<ManifestException>(() => ManifestLoader.LoadFromJsonAsync("""
        {
          "layout": "cycle",
          "components": [
            { "id": "a", "title": "A", "dependsOn": ["b"], "paths": ["a"] },
            { "id": "b", "title": "B", "dependsOn": ["a"], "paths": ["b"] }
          ]
        }
        """));
        Assert.Contains(ex.Errors, e => e.StartsWith("Dependency cycle:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MissingPathsAndInvalidIdsAreRejected()
    {
        var ex = await Assert.ThrowsAsync<ManifestException>(() => ManifestLoader.LoadFromJsonAsync("""
        {
          "layout": "bad",
          "components": [
            { "id": "Bad Id", "title": "", "paths": [] }
          ]
        }
        """));
        Assert.Contains(ex.Errors, e => e.Contains("is invalid", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("needs a title", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("at least one path", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InvalidManifestFiltersAreRejected()
    {
        var ex = await Assert.ThrowsAsync<ManifestException>(() => ManifestLoader.LoadFromJsonAsync("""
        {
          "layout": "filters",
          "components": [
            { "id": "a", "title": "A", "paths": ["a"], "manifestFilters": [
              { "file": "../evil.json", "arrayPath": "Packages.Package", "field": "Info.url", "prefix": "x" },
              { "file": "Config/InstallManifest.json", "arrayPath": "Packages..Package", "field": "Info.url", "prefix": "x" },
              { "file": "Config/InstallManifest.json", "arrayPath": "Packages.Package", "field": "Info.url", "prefix": "" }
            ] }
          ]
        }
        """));
        Assert.Equal(3, ex.Errors.Count(e => e.Contains("manifestFilters", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ParentGroupMayOmitPathsWhenAChildDependsOnIt()
    {
        var manifest = await ManifestLoader.LoadFromJsonAsync("""
        {
          "layout": "grouped",
          "components": [
            { "id": "audio", "title": "Audio Drivers", "paths": [] },
            { "id": "audio-hdmi", "title": "HDMI Audio", "dependsOn": ["audio"], "paths": ["audio/hdmi"] }
          ]
        }
        """);

        Assert.Empty(manifest.Components[0].Paths);
        Assert.Equal(["audio"], manifest.Components[1].DependsOn);
    }

    [Fact]
    public async Task PresetsReferencingUnknownOrRequiredComponentsAreRejected()
    {
        var ex = await Assert.ThrowsAsync<ManifestException>(() => ManifestLoader.LoadFromJsonAsync("""
        {
          "layout": "presets",
          "components": [
            { "id": "required-one", "title": "Required", "required": true, "paths": ["a"] },
            { "id": "optional-one", "title": "Optional", "paths": ["b"] }
          ],
          "presets": [
            { "id": "p1", "title": "P1", "default": true, "excludedComponentIds": ["required-one", "ghost"] },
            { "id": "p2", "title": "P2", "default": true, "excludedComponentIds": ["optional-one"] },
            { "id": "p1", "title": "dup" }
          ]
        }
        """));
        Assert.Contains(ex.Errors, e => e.Contains("cannot exclude required component 'required-one'", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("references unknown component 'ghost'", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("At most one preset", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("Duplicate preset id 'p1'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ScheduledTaskDisableTweakWithoutFilesIsRejected()
    {
        var ex = await Assert.ThrowsAsync<ManifestException>(() => ManifestLoader.LoadFromJsonAsync("""
        {
          "layout": "t",
          "tweaks": [ { "id": "x", "title": "X", "action": "scheduledTaskDisable", "parameters": {} } ]
        }
        """));
        Assert.Contains(ex.Errors, e => e.Contains("needs a non-empty 'files' parameter", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnsupportedSchemaVersionIsRejected()
    {
        var ex = await Assert.ThrowsAsync<ManifestException>(() =>
            ManifestLoader.LoadFromJsonAsync("""{ "schemaVersion": "99", "layout": "x" }"""));
        Assert.Contains(ex.Errors, e => e.Contains("Unsupported schemaVersion '99'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MalformedJsonThrowsManifestException()
    {
        var ex = await Assert.ThrowsAsync<ManifestException>(() => ManifestLoader.LoadFromJsonAsync("{ not json"));
        Assert.Contains(ex.Errors, e => e.StartsWith("JSON parse error:", StringComparison.Ordinal));
    }
}
