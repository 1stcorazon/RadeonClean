using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RadeonClean.Core.Matching;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Manifests;

public sealed class ManifestException(IReadOnlyList<string> errors)
    : Exception("Invalid manifest: " + string.Join("; ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

public static partial class ManifestLoader
{
    public static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static async Task<ComponentManifest> LoadFromFileAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await using var stream = File.OpenRead(path);
        return await LoadFromStreamAsync(stream, cancellationToken).ConfigureAwait(false);
    }

    public static async Task<ComponentManifest> LoadFromJsonAsync(string json, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        return await LoadFromStreamAsync(stream, cancellationToken).ConfigureAwait(false);
    }

    public static async Task<ComponentManifest> LoadFromStreamAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ComponentManifest? manifest;
        try
        {
            manifest = await JsonSerializer.DeserializeAsync<ComponentManifest>(stream, SerializerOptions, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JsonException ex)
        {
            throw new ManifestException([$"JSON parse error: {ex.Message}"]);
        }

        if (manifest is null)
        {
            throw new ManifestException(["Manifest is empty."]);
        }

        var errors = Validate(manifest);
        if (errors.Count > 0)
        {
            throw new ManifestException(errors);
        }

        return manifest;
    }

    public static IReadOnlyList<string> Validate(ComponentManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var errors = new List<string>();

        if (manifest.SchemaVersion != ComponentManifest.CurrentSchemaVersion)
        {
            errors.Add($"Unsupported schemaVersion '{manifest.SchemaVersion}' (expected '{ComponentManifest.CurrentSchemaVersion}').");
        }

        if (string.IsNullOrWhiteSpace(manifest.Layout))
        {
            errors.Add("layout is required.");
        }

        var parentIds = manifest.Components
            .SelectMany(c => c.DependsOn)
            .ToHashSet(StringComparer.Ordinal);

        var components = new Dictionary<string, ComponentDefinition>(StringComparer.Ordinal);
        foreach (var component in manifest.Components)
        {
            if (string.IsNullOrWhiteSpace(component.Id) || !IdPattern().IsMatch(component.Id))
            {
                errors.Add($"Component id '{component.Id}' is invalid (lowercase letters, digits, '.', '_' or '-' only).");
            }
            else if (!components.TryAdd(component.Id, component))
            {
                errors.Add($"Duplicate component id '{component.Id}'.");
            }

            if (string.IsNullOrWhiteSpace(component.Title))
            {
                errors.Add($"Component '{component.Id}' needs a title.");
            }

            if (component.Paths.Count == 0 && !parentIds.Contains(component.Id))
            {
                errors.Add($"Component '{component.Id}' must define at least one path pattern (or be the parent of another component).");
            }

            foreach (var pattern in component.Paths)
            {
                var error = TryValidatePattern(pattern);
                if (error is not null)
                {
                    errors.Add($"Component '{component.Id}' has an invalid path pattern '{pattern}': {error}");
                }
            }

            foreach (var filter in component.ManifestFilters)
            {
                var error = TryValidateManifestFilter(filter);
                if (error is not null)
                {
                    errors.Add($"Component '{component.Id}' has an invalid manifestFilters entry: {error}");
                }
            }
        }

        foreach (var component in manifest.Components)
        {
            foreach (var dependency in component.DependsOn)
            {
                if (dependency == component.Id)
                {
                    errors.Add($"Component '{component.Id}' cannot depend on itself.");
                }
                else if (!components.ContainsKey(dependency))
                {
                    errors.Add($"Component '{component.Id}' depends on unknown component '{dependency}'.");
                }
            }
        }

        foreach (var cycle in FindDependencyCycles(manifest.Components))
        {
            errors.Add($"Dependency cycle: {cycle}.");
        }

        foreach (var pattern in manifest.DetectAny)
        {
            var error = TryValidatePattern(pattern);
            if (error is not null)
            {
                errors.Add($"detectAny pattern '{pattern}' is invalid: {error}");
            }
        }

        var tweakIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tweak in manifest.Tweaks)
        {
            if (string.IsNullOrWhiteSpace(tweak.Id) || !IdPattern().IsMatch(tweak.Id))
            {
                errors.Add($"Tweak id '{tweak.Id}' is invalid.");
            }
            else if (!tweakIds.Add(tweak.Id))
            {
                errors.Add($"Duplicate tweak id '{tweak.Id}'.");
            }

            if (string.IsNullOrWhiteSpace(tweak.Title))
            {
                errors.Add($"Tweak '{tweak.Id}' needs a title.");
            }

            if (tweak.Action == TweakActionKind.ScheduledTaskDisable &&
                (!tweak.Parameters.TryGetValue("files", out var taskFiles) || string.IsNullOrWhiteSpace(taskFiles)))
            {
                errors.Add($"Tweak '{tweak.Id}' with action scheduledTaskDisable needs a non-empty 'files' parameter.");
            }
        }

        var presetIds = new HashSet<string>(StringComparer.Ordinal);
        var defaultPresetCount = 0;
        foreach (var preset in manifest.Presets)
        {
            if (string.IsNullOrWhiteSpace(preset.Id) || !IdPattern().IsMatch(preset.Id))
            {
                errors.Add($"Preset id '{preset.Id}' is invalid (lowercase letters, digits, '.', '_' or '-' only).");
            }
            else if (!presetIds.Add(preset.Id))
            {
                errors.Add($"Duplicate preset id '{preset.Id}'.");
            }

            if (string.IsNullOrWhiteSpace(preset.Title))
            {
                errors.Add($"Preset '{preset.Id}' needs a title.");
            }

            if (preset.Default)
            {
                defaultPresetCount++;
            }

            foreach (var excludedId in preset.ExcludedComponentIds)
            {
                if (!components.TryGetValue(excludedId, out var component))
                {
                    errors.Add($"Preset '{preset.Id}' references unknown component '{excludedId}'.");
                }
                else if (component.Required)
                {
                    errors.Add($"Preset '{preset.Id}' cannot exclude required component '{excludedId}'.");
                }
            }
        }

        if (defaultPresetCount > 1)
        {
            errors.Add("At most one preset may be marked as default.");
        }

        return errors;
    }

    private static string? TryValidateManifestFilter(ManifestEntryFilter? filter)
    {
        if (filter is null)
        {
            return "filter is null";
        }

        if (string.IsNullOrWhiteSpace(filter.File) || Path.IsPathRooted(filter.File) ||
            !filter.File.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            return $"file '{filter.File}' must be a relative .json path";
        }

        var normalizedFile = GlobPattern.NormalizeRelativePath(filter.File);
        if (normalizedFile.Split('/').Any(segment => segment is ".." or "." or ""))
        {
            return $"file '{filter.File}' must not contain relative segments";
        }

        if (string.IsNullOrWhiteSpace(filter.ArrayPath) || filter.ArrayPath.Split('.').Any(string.IsNullOrWhiteSpace))
        {
            return $"arrayPath '{filter.ArrayPath}' is invalid";
        }

        if (string.IsNullOrWhiteSpace(filter.Field) || filter.Field.Split('.').Any(string.IsNullOrWhiteSpace))
        {
            return $"field '{filter.Field}' is invalid";
        }

        if (string.IsNullOrWhiteSpace(filter.Prefix))
        {
            return "prefix is required";
        }

        return null;
    }

    private static string? TryValidatePattern(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            return "pattern is empty";
        }

        try
        {
            GlobPattern.Parse(pattern);
            return null;
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            return ex.Message;
        }
    }

    private static IEnumerable<string> FindDependencyCycles(IReadOnlyList<ComponentDefinition> components)
    {
        var byId = components
            .Where(c => !string.IsNullOrWhiteSpace(c.Id))
            .GroupBy(c => c.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var state = new Dictionary<string, int>(StringComparer.Ordinal); // 0 = unvisited, 1 = visiting, 2 = done
        var stack = new List<string>();

        IEnumerable<string> Walk(string id)
        {
            if (!byId.TryGetValue(id, out var component))
            {
                yield break;
            }

            state[id] = 1;
            stack.Add(id);
            foreach (var dependency in component.DependsOn)
            {
                if (!byId.ContainsKey(dependency) || dependency == id)
                {
                    continue;
                }

                var depState = state.GetValueOrDefault(dependency);
                if (depState == 1)
                {
                    var start = stack.IndexOf(dependency);
                    yield return string.Join(" -> ", stack.Skip(start).Append(dependency));
                }
                else if (depState == 0)
                {
                    foreach (var cycle in Walk(dependency))
                    {
                        yield return cycle;
                    }
                }
            }

            stack.RemoveAt(stack.Count - 1);
            state[id] = 2;
        }

        foreach (var id in byId.Keys)
        {
            if (state.GetValueOrDefault(id) == 0)
            {
                foreach (var cycle in Walk(id))
                {
                    yield return cycle;
                }
            }
        }
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]*$")]
    private static partial Regex IdPattern();
}
