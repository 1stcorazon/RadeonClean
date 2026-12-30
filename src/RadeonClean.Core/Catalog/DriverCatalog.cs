using System.Text.Json;
using RadeonClean.Core.Manifests;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Catalog;

/// <summary>
/// AMD publishes two packages with the same Adrenalin version: a separate branch for Radeon
/// RX 5000 / RX 6000 cards (for example the RX 6600 product page, "win11-a" package) and the
/// RX 7000 / RX 9000 branch (for example the RX 7600 product page, "win11-b" package).
/// </summary>
public enum AmdDriverBranch
{
    /// <summary>Radeon RX 7000 / RX 9000 unified package (AMD RX 7600 pages). Also the default.</summary>
    Rx7000Rx9000,

    /// <summary>Radeon RX 5000 / RX 6000 package (AMD RX 6600 pages).</summary>
    Rx5000Rx6000,
}

/// <summary>Source of available AMD driver releases (online catalog adapters implement this).</summary>
public interface IDriverCatalog
{
    Task<IReadOnlyList<DriverRelease>> GetReleasesAsync(
        AmdDriverBranch branch = AmdDriverBranch.Rx7000Rx9000,
        CancellationToken cancellationToken = default);
}

/// <summary>Reads a driver catalog from a local JSON file. Useful for offline builds and tests.</summary>
public sealed class JsonDriverCatalog(string filePath, JsonSerializerOptions? options = null) : IDriverCatalog
{
    private readonly string _filePath = filePath;
    private readonly JsonSerializerOptions _options = options ?? ManifestLoader.SerializerOptions;

    public async Task<IReadOnlyList<DriverRelease>> GetReleasesAsync(
        AmdDriverBranch branch = AmdDriverBranch.Rx7000Rx9000,
        CancellationToken cancellationToken = default)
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
