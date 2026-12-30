using System.Text.Json.Nodes;
using System.Xml.Linq;
using RadeonClean.Core.Inspection;
using RadeonClean.Core.Manifests;
using RadeonClean.Core.Models;
using RadeonClean.Core.Planning;
using RadeonClean.Core.Staging;

namespace RadeonClean.Core.Tests;

/// <summary>
/// Runs against a real extracted Adrenalin package when RADEONCLEAN_PACKAGE_DIR points at one
/// (for example C:\Users\me\AppData\Local\RadeonClean\extract\whql-amd-...). Returns early and
/// passes otherwise, so CI stays hermetic.
/// </summary>
public class RealPackageLayoutTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "RadeonClean.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    [Fact]
    public async Task AdrenalinManifestCoversRealPackageAndBuildsCleanPlan()
    {
        var packageDir = Environment.GetEnvironmentVariable("RADEONCLEAN_PACKAGE_DIR");
        if (string.IsNullOrWhiteSpace(packageDir) || !Directory.Exists(packageDir))
        {
            return;
        }

        var manifest = await ManifestLoader.LoadFromFileAsync(Path.Combine(RepoRoot(), "manifests", "adrenalin-2026.json"));
        var inspection = new PackageInspector().Inspect(packageDir, manifest);

        Assert.True(inspection.LayoutApplies);
        Assert.True(inspection.TotalFiles > 100);
        Assert.Equal(0, inspection.UnmatchedFiles);
        Assert.All(inspection.Components.Where(c => c.Definition.Paths.Count > 0), c =>
            Assert.True(c.FileCount > 0, $"Component '{c.Definition.Id}' matched no files in {packageDir}."));
        Assert.Equal(0, inspection.Find("audio-drivers")!.FileCount); // virtual parent group, owned by its children
        Assert.All(manifest.Components, c =>
            Assert.False(string.IsNullOrWhiteSpace(c.PackageName), $"Component '{c.Id}' needs a packageName."));

        // Presets: the display driver is required, AMD Settings is kept by every preset but stays optional.
        var settingsComponent = manifest.Components.Single(c => c.Id == "amd-settings");
        Assert.False(settingsComponent.Required);
        Assert.All(manifest.Presets, p => Assert.DoesNotContain("amd-settings", p.ExcludedComponentIds));
        var recommended = manifest.Presets.Single(p => p.Default);
        Assert.Equal("recommended", recommended.Id);
        Assert.DoesNotContain("display-driver", recommended.ExcludedComponentIds);
        Assert.DoesNotContain("amd-settings", recommended.ExcludedComponentIds);
        Assert.Contains("ryzen-master-sdk", recommended.ExcludedComponentIds);
        Assert.Equal(2, manifest.Presets.Count);
        Assert.DoesNotContain(manifest.Presets, p => p.Id == "everything");
        Assert.DoesNotContain("audio-drivers", recommended.ExcludedComponentIds);
        Assert.DoesNotContain("audio-hdmi", recommended.ExcludedComponentIds);
        Assert.DoesNotContain("audio-laptop", recommended.ExcludedComponentIds);
        // Recommended keeps monitor audio support but drops Crash Defender, Noise Suppression and AMD Link emulation.
        Assert.DoesNotContain("display-hd-audio-extension", recommended.ExcludedComponentIds);
        Assert.Contains("display-crash-defender", recommended.ExcludedComponentIds);
        Assert.Contains("display-noise-suppression", recommended.ExcludedComponentIds);
        Assert.Contains("display-controller-emulation", recommended.ExcludedComponentIds);
        var fullDebloat = manifest.Presets.Single(p => p.Id == "full-debloat");

        // Gated children of an excluded parent are removed too, even when the preset only
        // names the parent (the UI sends them as excluded because their switches are blocked off).
        var fullDebloatExcluded = new HashSet<string>(fullDebloat.ExcludedComponentIds, StringComparer.Ordinal);
        foreach (var component in manifest.Components)
        {
            if (component.DependsOn.Any(fullDebloatExcluded.Contains))
            {
                fullDebloatExcluded.Add(component.Id);
            }
        }

        var optionalKeptByFullDebloat = manifest.Components
            .Where(c => !c.Required)
            .Select(c => c.Id)
            .Where(id => !fullDebloatExcluded.Contains(id))
            .ToArray();
        Assert.Equal(["amd-settings"], optionalKeptByFullDebloat);
        Assert.Contains("audio-hdmi", fullDebloatExcluded);
        Assert.Contains("audio-laptop", fullDebloatExcluded);
        Assert.Contains("display-crash-defender", fullDebloatExcluded);
        Assert.Contains("display-noise-suppression", fullDebloatExcluded);
        Assert.Contains("display-hd-audio-extension", fullDebloatExcluded);
        Assert.Contains("display-controller-emulation", fullDebloatExcluded);

        // Audio is a parent group: both children depend on it, and excluding the parent alone
        // without its children is rejected by the planner while the children stay kept.
        var hdmi = manifest.Components.Single(c => c.Id == "audio-hdmi");
        var laptopAudio = manifest.Components.Single(c => c.Id == "audio-laptop");
        Assert.Contains("audio-drivers", hdmi.DependsOn);
        Assert.Contains("audio-drivers", laptopAudio.DependsOn);
        Assert.True(hdmi.Paths.Count > 0 && laptopAudio.Paths.Count > 0);
        var parentOnly = new BuildPlanner().Plan(inspection, new ComponentSelection
        {
            ExcludedComponentIds = new HashSet<string>(["audio-drivers"]),
        });
        Assert.False(parentOnly.Succeeded);

        // Display driver components: each optional part is its own display sub-package inside WT6A_INF.
        foreach (var id in new[] { "display-crash-defender", "display-noise-suppression", "display-hd-audio-extension", "display-controller-emulation" })
        {
            var component = manifest.Components.Single(c => c.Id == id);
            Assert.Contains("display-driver", component.DependsOn);
            Assert.True(inspection.Find(id)!.FileCount > 0, $"Display part '{id}' matched no files.");
        }

        // Typical desktop slimming selection: drop NPU, camera, telemetry, Ryzen SDK, VC++, settings,
        // monitor audio (HDMI / DisplayPort part only), Crash Defender and Noise Suppression.
        var selection = new ComponentSelection
        {
            ExcludedComponentIds = new HashSet<string>
            {
                "npu-drivers", "camera-isp-drivers", "uep-telemetry", "ryzen-master-sdk", "vc-redist", "amd-settings",
                "audio-hdmi", "display-crash-defender", "display-noise-suppression",
            },
        };
        var result = new BuildPlanner().Plan(inspection, selection);

        Assert.True(result.Succeeded, string.Join("; ", result.Issues.Select(i => i.Message)));
        var plan = result.Plan!;
        Assert.True(plan.BytesRemoved > 500L * 1024 * 1024, $"Expected more than 500 MB removed, got {plan.BytesRemoved}.");
        Assert.True(plan.FilesRemoved > 100);
        Assert.NotEmpty(plan.ManifestFilters);

        // Patching copies of the real installer manifests keeps them valid JSON and removes only
        // the entries of excluded packages, while core packages stay referenced.
        using var patchedConfig = new TempDir();
        foreach (var file in plan.ManifestFilters.Select(f => f.Filter.File).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var source = Path.Combine(packageDir, file.Replace('/', Path.DirectorySeparatorChar));
            var target = patchedConfig.Combine(file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }

        var patches = ManifestPatcher.Patch(patchedConfig.Path, plan.ManifestFilters);
        Assert.NotEmpty(patches);
        Assert.All(patches, p => Assert.True(p.EntriesRemoved > 0, $"Filter for {p.File} removed nothing."));
        var installManifest = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(patchedConfig.Combine("Config/InstallManifest.json")))!;
        var installUrls = installManifest["Packages"]!["Package"]!.AsArray()
            .Select(p => (string?)p!["Info"]!["url"] ?? string.Empty).ToArray();
        Assert.DoesNotContain(installUrls, u => u.StartsWith("Drivers\\AMDNPU", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(installUrls, u => u.StartsWith("Drivers\\AMDISP", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(installUrls, u => u.StartsWith("Apps\\RyzenMasterSDK", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(installUrls, u => u.StartsWith("Apps\\AUEP64", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(installUrls, u => u.StartsWith("Drivers\\Audio\\hdmi", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(installUrls, u => u.StartsWith("Drivers\\Display", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(installUrls, u => u.Contains("Drivers\\Audio\\acpafd", StringComparison.OrdinalIgnoreCase));
        var legacyManifest = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(patchedConfig.Combine("Config/InstallLegacy.json")))!;
        var legacyUrls = legacyManifest["Packages"]!["Package"]!.AsArray()
            .Select(p => (string?)p!["Info"]!["url"] ?? string.Empty).ToArray();
        Assert.DoesNotContain(legacyUrls, u => u.StartsWith("Apps\\RyzenMasterSDK", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(legacyUrls, u => u.StartsWith("Apps\\AUEP64", StringComparison.OrdinalIgnoreCase));

        // Required components cannot be excluded.
        var invalid = new BuildPlanner().Plan(inspection, new ComponentSelection
        {
            ExcludedComponentIds = new HashSet<string>(["display-driver"]),
        });
        Assert.False(invalid.Succeeded);

        // Tweaks: all off by default, positive titles describing the task, and each offered tweak
        // is tested by applying it to a copy: Settings/Enabled becomes false while trigger Enabled
        // values stay alone.
        Assert.Equal(4, manifest.Tweaks.Count);
        Assert.All(manifest.Tweaks, t => Assert.Equal(TweakActionKind.ScheduledTaskDisable, t.Action));
        Assert.All(manifest.Tweaks, t => Assert.False(t.DefaultEnabled, $"Tweak '{t.Id}' must be off by default."));
        Assert.All(manifest.Tweaks, t => Assert.False(t.Title.StartsWith("Disable", StringComparison.OrdinalIgnoreCase),
            $"Tweak title '{t.Title}' should name the task instead of starting with 'Disable'."));
        Assert.All(manifest.Tweaks, t => Assert.False(string.IsNullOrWhiteSpace(t.Icon), $"Tweak '{t.Id}' needs an icon."));
        Assert.All(manifest.Components, c => Assert.False(string.IsNullOrWhiteSpace(c.Icon), $"Component '{c.Id}' needs an icon."));

        // The remaining AMD helper tasks are offered as an opt-in, not recommended tweak whose
        // description explains the trade-offs (Bluetooth SCO audio, UWP launcher, driver search).
        var helperTweak = manifest.Tweaks.Single(t => t.Id == "amd-helper-tasks");
        Assert.False(helperTweak.Recommended);
        Assert.False(helperTweak.DefaultEnabled);
        Assert.Contains("EnableWindowsDriverSearch", helperTweak.Parameters["files"], StringComparison.Ordinal);
        Assert.Contains("AMDScoSupportTypeUpdate", helperTweak.Parameters["files"], StringComparison.Ordinal);
        Assert.Contains("AMDUWPLauncher", helperTweak.Parameters["files"], StringComparison.Ordinal);
        Assert.Contains("Bluetooth", helperTweak.Description, StringComparison.OrdinalIgnoreCase);

        using var configCopy = new TempDir();
        foreach (var relative in manifest.Tweaks.SelectMany(t => t.Parameters["files"].Split(';', StringSplitOptions.RemoveEmptyEntries)))
        {
            var normalized = relative.Replace('\\', '/').Trim();
            var source = Path.Combine(packageDir, normalized.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(source), $"Missing task file referenced by a tweak: {normalized}");
            var target = Path.Combine(configCopy.Path, normalized.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }

        var applied = TweakApplier.Apply(configCopy.Path, manifest.Tweaks);
        Assert.Equal(manifest.Tweaks.Count, applied.Count);
        Assert.All(applied, r => Assert.True(r.FilesModified > 0, $"Tweak '{r.TweakId}' modified no files."));
        foreach (var relative in manifest.Tweaks.SelectMany(t => t.Parameters["files"].Split(';', StringSplitOptions.RemoveEmptyEntries)))
        {
            var document = XDocument.Load(Path.Combine(configCopy.Path, relative.Replace('\\', '/').Trim().Replace('/', Path.DirectorySeparatorChar)));
            var settings = document.Root!.Elements().Single(e => e.Name.LocalName == "Settings");
            var enabled = settings.Elements().Single(e => e.Name.LocalName == "Enabled");
            Assert.Equal("false", enabled.Value.Trim());
            var triggerEnabledValues = document.Root.Elements()
                .Where(e => e.Name.LocalName == "Triggers")
                .SelectMany(e => e.Descendants())
                .Where(e => e.Name.LocalName == "Enabled")
                .Select(e => e.Value.Trim())
                .ToArray();
            Assert.All(triggerEnabledValues, v => Assert.Equal("true", v));
        }
    }

    [Fact]
    public async Task Rx5000Rx6000BranchPackageMatchesManifestAndBuildsCleanPlan()
    {
        var packageDir = Environment.GetEnvironmentVariable("RADEONCLEAN_PACKAGE_DIR_RX6000");
        if (string.IsNullOrWhiteSpace(packageDir) || !Directory.Exists(packageDir))
        {
            return;
        }

        var manifest = await ManifestLoader.LoadFromFileAsync(Path.Combine(RepoRoot(), "manifests", "adrenalin-2026.json"));
        var inspection = new PackageInspector().Inspect(packageDir, manifest);

        Assert.True(inspection.LayoutApplies);
        Assert.True(inspection.TotalFiles > 100);
        Assert.All(inspection.Components.Where(c => c.Definition.Paths.Count > 0), c =>
            Assert.True(c.FileCount > 0, $"Component '{c.Definition.Id}' matched no files in {packageDir}."));

        // The RX 5000 / RX 6000 "win11-a" package ships extra RadeonLED files that the manifest
        // does not map; they are always kept and never slimmed.
        var owned = new HashSet<string>(inspection.Components.SelectMany(c => c.RelativePaths), StringComparer.OrdinalIgnoreCase);
        var unmatched = Directory.EnumerateFiles(packageDir, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(packageDir, f).Replace('\\', '/'))
            .Where(rel => !owned.Contains(rel))
            .ToArray();
        Assert.NotEmpty(unmatched);
        Assert.All(unmatched, rel => Assert.Contains("RadeonLED", rel, StringComparison.OrdinalIgnoreCase));

        var recommended = manifest.Presets.Single(p => p.Default);
        var excluded = new HashSet<string>(recommended.ExcludedComponentIds, StringComparer.Ordinal);
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var component in manifest.Components)
            {
                if (!excluded.Contains(component.Id) && component.DependsOn.Any(excluded.Contains))
                {
                    excluded.Add(component.Id);
                    changed = true;
                }
            }
        }

        var result = new BuildPlanner().Plan(inspection, new ComponentSelection { ExcludedComponentIds = excluded });
        Assert.True(result.Succeeded, string.Join("; ", result.Issues.Select(i => i.Message)));
        Assert.True(result.Plan!.BytesRemoved > 600L * 1024 * 1024, $"Expected more than 600 MB removed, got {result.Plan.BytesRemoved}.");

        foreach (var relative in manifest.Tweaks.SelectMany(t => t.Parameters["files"].Split(';', StringSplitOptions.RemoveEmptyEntries)))
        {
            var normalized = relative.Replace('\\', '/').Trim();
            Assert.True(File.Exists(Path.Combine(packageDir, normalized.Replace('/', Path.DirectorySeparatorChar))),
                $"Missing task file referenced by a tweak: {normalized}");
        }

        using var patchedConfig = new TempDir();
        foreach (var file in result.Plan.ManifestFilters.Select(f => f.Filter.File).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var source = Path.Combine(packageDir, file.Replace('/', Path.DirectorySeparatorChar));
            var target = patchedConfig.Combine(file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }

        var patches = ManifestPatcher.Patch(patchedConfig.Path, result.Plan.ManifestFilters);
        Assert.NotEmpty(patches);
        Assert.All(patches, p => Assert.True(p.EntriesRemoved > 0));
        foreach (var patch in patches)
        {
            JsonNode.Parse(File.ReadAllText(patchedConfig.Combine(patch.File.Replace('/', Path.DirectorySeparatorChar))));
        }
    }
}
