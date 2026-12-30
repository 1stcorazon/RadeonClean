using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Platform;

public interface IGpuDetector
{
    /// <summary>Returns display adapters found on this machine (empty when unavailable).</summary>
    IReadOnlyList<GpuDevice> Detect();
}

/// <summary>
/// Reads display adapters from the Windows display class registry key
/// (HKLM\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}).
/// </summary>
public sealed partial class WindowsGpuDetector : IGpuDetector
{
    private const string DisplayClassKeyPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    public IReadOnlyList<GpuDevice> Detect()
    {
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }

        try
        {
            return DetectWindows();
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return [];
        }
    }

    [SupportedOSPlatform("windows")]
    private static IReadOnlyList<GpuDevice> DetectWindows()
    {
        var devices = new List<GpuDevice>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using var classKey = Registry.LocalMachine.OpenSubKey(DisplayClassKeyPath);
        if (classKey is null)
        {
            return devices;
        }

        foreach (var subKeyName in classKey.GetSubKeyNames())
        {
            // Adapter instances are named 0000, 0001, ...; skip "Properties", "Configuration", etc.
            if (subKeyName.Length < 4 || !subKeyName.All(char.IsAsciiDigit))
            {
                continue;
            }

            using var adapterKey = classKey.OpenSubKey(subKeyName);
            if (adapterKey is null)
            {
                continue;
            }

            var description = adapterKey.GetValue("DriverDesc") as string;
            var provider = adapterKey.GetValue("ProviderName") as string ?? "";
            var driverVersion = adapterKey.GetValue("DriverVersion") as string;
            var matchingId = adapterKey.GetValue("MatchingDeviceId") as string ?? "";

            string? vendorId = null;
            string? deviceId = null;
            string? subsystemId = null;
            var idMatch = HardwareIdRegex().Match(matchingId);
            if (idMatch.Success)
            {
                vendorId = idMatch.Groups[1].Value.ToLowerInvariant();
                deviceId = idMatch.Groups[2].Value.ToLowerInvariant();
                if (idMatch.Groups[3].Success)
                {
                    subsystemId = idMatch.Groups[3].Value.ToLowerInvariant();
                }
            }

            var name = string.IsNullOrWhiteSpace(description) ? matchingId : description!;
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var key = $"{vendorId}:{deviceId}:{name}";
            if (!seen.Add(key))
            {
                continue;
            }

            devices.Add(new GpuDevice
            {
                Name = name,
                Vendor = provider,
                VendorId = vendorId,
                DeviceId = deviceId,
                SubsystemId = subsystemId,
                DriverVersion = driverVersion,
            });
        }

        return devices;
    }

    [GeneratedRegex(@"ven_([0-9a-f]{4})&dev_([0-9a-f]{4})(?:&subsys_([0-9a-f]{8}))?", RegexOptions.IgnoreCase)]
    private static partial Regex HardwareIdRegex();
}
