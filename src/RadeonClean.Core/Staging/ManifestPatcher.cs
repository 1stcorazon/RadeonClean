using System.Text.Json;
using System.Text.Json.Nodes;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Staging;

public sealed record ManifestPatchResult(string File, int EntriesRemoved);

/// <summary>
/// Applies manifest entry filters to staged vendor JSON manifests so the vendor installer
/// no longer references packages that were removed from the staged tree. Files that are
/// missing, not valid JSON or contain no matching entries are left untouched.
/// </summary>
public static class ManifestPatcher
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public static IReadOnlyList<ManifestPatchResult> Patch(string stagedRoot, IReadOnlyList<PlannedManifestFilter> filters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stagedRoot);
        ArgumentNullException.ThrowIfNull(filters);

        var results = new List<ManifestPatchResult>();
        if (filters.Count == 0)
        {
            return results;
        }

        var root = Path.GetFullPath(stagedRoot);
        foreach (var group in filters.GroupBy(f => f.Filter.File, StringComparer.OrdinalIgnoreCase))
        {
            var relative = group.Key.Replace('\\', '/').TrimStart('/');
            var fullPath = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(fullPath))
            {
                continue;
            }

            JsonNode? document;
            try
            {
                document = JsonNode.Parse(File.ReadAllText(fullPath));
            }
            catch (JsonException)
            {
                continue;
            }

            if (document is null)
            {
                continue;
            }

            var removed = 0;
            foreach (var planned in group)
            {
                removed += RemoveMatching(document, planned.Filter);
            }

            if (removed > 0)
            {
                File.WriteAllText(fullPath, document.ToJsonString(WriteOptions));
                results.Add(new ManifestPatchResult(relative, removed));
            }
        }

        return results;
    }

    private static int RemoveMatching(JsonNode document, ManifestEntryFilter filter)
    {
        if (Resolve(document, filter.ArrayPath) is not JsonArray array)
        {
            return 0;
        }

        var removed = 0;
        for (var i = array.Count - 1; i >= 0; i--)
        {
            if (array[i] is not JsonObject item)
            {
                continue;
            }

            var value = GetString(Resolve(item, filter.Field));
            if (value is not null && value.StartsWith(filter.Prefix, StringComparison.OrdinalIgnoreCase))
            {
                array.RemoveAt(i);
                removed++;
            }
        }

        return removed;
    }

    private static JsonNode? Resolve(JsonNode node, string dottedPath)
    {
        var current = node;
        foreach (var segment in dottedPath.Split('.'))
        {
            if (current is not JsonObject obj || !obj.TryGetPropertyValue(segment, out var next))
            {
                return null;
            }

            current = next;
        }

        return current;
    }

    private static string? GetString(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
