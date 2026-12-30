using System.Runtime.Versioning;
using System.Security;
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
/// When Windows is running a generic display driver (for example after DDU) the card is also
/// looked up under Enum\PCI by its hardware ID so the Radeon model can still be identified.
/// </summary>
public sealed partial class WindowsGpuDetector : IGpuDetector
{
    private const string DisplayClassKeyPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const string DisplayClassGuid = "{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const string PciEnumKeyPath = @"SYSTEM\CurrentControlSet\Enum\PCI";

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
        catch (Exception ex) when (IsRegistryReadError(ex))
        {
            return [];
        }
    }

    [SupportedOSPlatform("windows")]
    private static IReadOnlyList<GpuDevice> DetectWindows()
    {
        var devices = new List<GpuDevice>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            ReadDisplayClassDevices(devices, seen);
        }
        catch (Exception ex) when (IsRegistryReadError(ex))
        {
            // Keep whatever was found and still try the PCI hardware IDs below.
        }

        TryAddAmdPciDevices(devices);
        return devices;
    }

    [SupportedOSPlatform("windows")]
    private static void ReadDisplayClassDevices(List<GpuDevice> devices, HashSet<string> seen)
    {
        using var classKey = Registry.LocalMachine.OpenSubKey(DisplayClassKeyPath);
        if (classKey is null)
        {
            return;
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

            // After DDU the display class entry can be "Microsoft Basic Display Adapter" even
            // though its hardware ID still names the Radeon. Give it a recognizable name.
            if (string.Equals(vendorId, "1002", StringComparison.OrdinalIgnoreCase)
                && AmdPciIds.IsKnownDeviceId(deviceId)
                && !name.Contains("Radeon", StringComparison.OrdinalIgnoreCase))
            {
                name = AmdPciIds.DescribeDevice(deviceId);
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
    }

    /// <summary>
    /// Adds AMD display devices found under Enum\PCI when the display class entry does not
    /// expose them (for example after DDU, when Windows runs Microsoft Basic Display Adapter
    /// and the display class only has a generic entry). The PCI hardware ID still reveals the
    /// Radeon device ID, which is what selects the right AMD driver branch.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static void TryAddAmdPciDevices(List<GpuDevice> devices)
    {
        try
        {
            AddAmdPciDevices(devices);
        }
        catch (Exception ex) when (IsRegistryReadError(ex))
        {
            // Detection is best effort; the name based branch logic still works when available.
        }
    }

    [SupportedOSPlatform("windows")]
    private static void AddAmdPciDevices(List<GpuDevice> devices)
    {
        var knownDeviceIds = new HashSet<string>(
            devices.Where(d => d.IsAmd && !string.IsNullOrWhiteSpace(d.DeviceId)).Select(d => d.DeviceId!),
            StringComparer.OrdinalIgnoreCase);

        using var pciKey = Registry.LocalMachine.OpenSubKey(PciEnumKeyPath);
        if (pciKey is null)
        {
            return;
        }

        var addedFallback = false;
        foreach (var keyName in pciKey.GetSubKeyNames())
        {
            var match = AmdPciDeviceNameRegex().Match(keyName);
            if (!match.Success)
            {
                continue;
            }

            var deviceId = match.Groups[1].Value.ToUpperInvariant();
            if (knownDeviceIds.Contains(deviceId))
            {
                continue;
            }

            using var deviceKey = pciKey.OpenSubKey(keyName);
            if (deviceKey is null)
            {
                continue;
            }

            string? description = null;
            var isDisplay = false;
            foreach (var instanceName in deviceKey.GetSubKeyNames())
            {
                using var instance = deviceKey.OpenSubKey(instanceName);
                if (instance is null)
                {
                    continue;
                }

                var classGuid = instance.GetValue("ClassGUID") as string;
                if (!string.Equals(classGuid, DisplayClassGuid, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                isDisplay = true;
                description = CleanDeviceDescription(instance.GetValue("DeviceDesc") as string);
                break;
            }

            if (!isDisplay)
            {
                continue;
            }

            knownDeviceIds.Add(deviceId);
            addedFallback = true;
            var displayName = !string.IsNullOrWhiteSpace(description) && description.Contains("Radeon", StringComparison.OrdinalIgnoreCase)
                ? description!
                : AmdPciIds.DescribeDevice(deviceId);

            devices.Add(new GpuDevice
            {
                Name = displayName,
                Vendor = "Advanced Micro Devices, Inc.",
                VendorId = "1002",
                DeviceId = deviceId.ToLowerInvariant(),
            });
        }

        if (addedFallback)
        {
            // Do not show the generic "Microsoft Basic Display Adapter" next to the real Radeon
            // device that was found through its PCI hardware ID.
            devices.RemoveAll(d => !d.IsAmd && d.Name.Contains("Basic Display", StringComparison.OrdinalIgnoreCase));
        }
    }

    private static bool IsRegistryReadError(Exception ex) =>
        ex is SecurityException or UnauthorizedAccessException or IOException;

    private static string? CleanDeviceDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        var separator = description.IndexOf(';');
        return (separator >= 0 ? description[(separator + 1)..] : description).Trim();
    }

    [GeneratedRegex(@"ven_([0-9a-f]{4})&dev_([0-9a-f]{4})(?:&subsys_([0-9a-f]{8}))?", RegexOptions.IgnoreCase)]
    private static partial Regex HardwareIdRegex();

    [GeneratedRegex(@"^VEN_1002&DEV_([0-9A-F]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex AmdPciDeviceNameRegex();
}
