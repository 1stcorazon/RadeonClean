using RadeonClean.Core.Models;

namespace RadeonClean.Core.Planning;

/// <summary>Validates a component/tweak selection against an inspection and resolves the build plan.</summary>
public sealed class BuildPlanner
{
    public PlanResult Plan(PackageInspection inspection, ComponentSelection selection)
    {
        ArgumentNullException.ThrowIfNull(inspection);
        ArgumentNullException.ThrowIfNull(selection);

        var manifest = inspection.Manifest;
        var components = manifest.Components.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var tweakIds = manifest.Tweaks.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var issues = new List<PlanIssue>();

        foreach (var id in selection.ExcludedComponentIds)
        {
            if (!components.ContainsKey(id))
            {
                issues.Add(new PlanIssue(PlanSeverity.Error, "unknown-component", $"Unknown component '{id}'."));
            }
        }

        foreach (var id in selection.EnabledTweakIds)
        {
            if (!tweakIds.Contains(id))
            {
                issues.Add(new PlanIssue(PlanSeverity.Error, "unknown-tweak", $"Unknown tweak '{id}'."));
            }
        }

        foreach (var component in manifest.Components)
        {
            if (component.Required && selection.ExcludedComponentIds.Contains(component.Id))
            {
                issues.Add(new PlanIssue(
                    PlanSeverity.Error,
                    "required-component",
                    $"'{component.Title}' is required and cannot be excluded."));
            }
        }

        foreach (var component in manifest.Components)
        {
            if (selection.ExcludedComponentIds.Contains(component.Id))
            {
                continue;
            }

            foreach (var dependency in component.DependsOn)
            {
                if (selection.ExcludedComponentIds.Contains(dependency))
                {
                    var dependencyTitle = components.TryGetValue(dependency, out var d) ? d.Title : dependency;
                    issues.Add(new PlanIssue(
                        PlanSeverity.Error,
                        "dependency-excluded",
                        $"'{component.Title}' requires '{dependencyTitle}', which is excluded."));
                }
            }
        }

        if (issues.Any(i => i.Severity == PlanSeverity.Error))
        {
            return new PlanResult { Issues = issues };
        }

        var removals = new List<PlannedRemoval>();
        var filesRemoved = 0;
        var bytesRemoved = 0L;
        foreach (var scan in inspection.Components)
        {
            if (!selection.ExcludedComponentIds.Contains(scan.Definition.Id) || scan.FileCount == 0)
            {
                continue;
            }

            removals.Add(new PlannedRemoval
            {
                ComponentId = scan.Definition.Id,
                RelativePaths = scan.RelativePaths,
                Bytes = scan.TotalBytes,
            });
            filesRemoved += scan.FileCount;
            bytesRemoved += scan.TotalBytes;
        }

        var manifestFilters = manifest.Components
            .Where(c => selection.ExcludedComponentIds.Contains(c.Id))
            .SelectMany(c => c.ManifestFilters.Select(f => new PlannedManifestFilter
            {
                ComponentId = c.Id,
                Filter = f,
            }))
            .ToArray();

        var plan = new BuildPlan
        {
            PackageRoot = inspection.RootPath,
            Removals = removals,
            ManifestFilters = manifestFilters,
            KeptComponentIds = manifest.Components
                .Where(c => !selection.ExcludedComponentIds.Contains(c.Id))
                .Select(c => c.Id)
                .ToArray(),
            ExcludedComponentIds = manifest.Components
                .Where(c => selection.ExcludedComponentIds.Contains(c.Id))
                .Select(c => c.Id)
                .ToArray(),
            EnabledTweaks = manifest.Tweaks
                .Where(t => selection.EnabledTweakIds.Contains(t.Id))
                .ToArray(),
            FilesRemoved = filesRemoved,
            BytesRemoved = bytesRemoved,
            FilesRemaining = Math.Max(0, inspection.TotalFiles - filesRemoved),
            BytesRemaining = Math.Max(0, inspection.TotalBytes - bytesRemoved),
        };

        return new PlanResult { Plan = plan, Issues = issues };
    }
}
