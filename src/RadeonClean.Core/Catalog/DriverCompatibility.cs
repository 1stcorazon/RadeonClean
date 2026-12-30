using System.Text.RegularExpressions;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Catalog;

/// <summary>
/// GPU family limits derived from AMD's display INF files. Adrenalin 25.9.2 and older still list
/// Radeon RX 5000 and RX 6000 device IDs; starting with Adrenalin 25.10.2 the unified package
/// only contains RX 7000 and RX 9000 (plus Radeon integrated graphics).
/// </summary>
public static partial class DriverCompatibility
{
    public static readonly Version LastVersionSupportingRx5000And6000 = new(25, 9, 2);

    public static bool IsRx5000Or6000(string? gpuName) =>
        !string.IsNullOrWhiteSpace(gpuName) && Rx5000Or6000Regex().IsMatch(gpuName);

    /// <summary>True when the release version is 25.9.2 or older (or cannot be parsed as newer).</summary>
    public static bool SupportsRx5000And6000(string? version) =>
        TryParseVersion(version, out var parsed) && parsed <= LastVersionSupportingRx5000And6000;

    public static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (!Version.TryParse(text.Trim(), out var parsed) || parsed is null)
        {
            return false;
        }

        version = parsed;
        return true;
    }

    /// <summary>
    /// Picks the best release from a newest-first list. For detected RX 5000 / RX 6000 GPUs only
    /// releases up to 25.9.2 are considered, falling back to the full list when none match.
    /// </summary>
    public static DriverRelease? PickBestRelease(IEnumerable<DriverRelease> releases, IEnumerable<GpuDevice> gpus)
    {
        ArgumentNullException.ThrowIfNull(releases);
        ArgumentNullException.ThrowIfNull(gpus);

        var all = releases.ToList();
        if (all.Count == 0)
        {
            return null;
        }

        var candidates = all;
        if (gpus.Any(gpu => IsRx5000Or6000(gpu.Name)))
        {
            var legacy = all.Where(release => SupportsRx5000And6000(release.Version)).ToList();
            if (legacy.Count > 0)
            {
                candidates = legacy;
            }
        }

        return candidates.FirstOrDefault(r => r.Recommended && r.Channel == DriverChannel.Whql)
            ?? candidates.FirstOrDefault(r => r.Channel == DriverChannel.Whql)
            ?? candidates.FirstOrDefault();
    }

    [GeneratedRegex(@"RX\s*[56]\d{3}", RegexOptions.IgnoreCase)]
    private static partial Regex Rx5000Or6000Regex();
}
