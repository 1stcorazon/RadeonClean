using System.Text.Json;
using RadeonClean.Core.Manifests;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Catalog;

/// <summary>Source of available AMD driver releases (online catalog adapters implement this).</summary>
public interface IDriverCatalog
{
    Task<IReadOnlyList<DriverRelease>> GetReleasesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Reads a driver catalog from a local JSON file. Useful for offline builds and tests.</summary>
public sealed class JsonDriverCatalog(string filePath, JsonSerializerOptions? options = null) : IDriverCatalog
{
    private readonly string _filePath = filePath;
    private readonly JsonSerializerOptions _options = options ?? ManifestLoader.SerializerOptions;

    public async Task<IReadOnlyList<DriverRelease>> GetReleasesAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_filePath))
        {
            return [];
        }

        await using var stream = File.OpenRead(_filePath);
        var releases = await JsonSerializer
            .DeserializeAsync<List<DriverRelease>>(stream, _options, cancellationToken)
            .ConfigureAwait(false);
        return releases ?? [];
    }
}
