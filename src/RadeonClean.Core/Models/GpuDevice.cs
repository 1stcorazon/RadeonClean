namespace RadeonClean.Core.Models;

/// <summary>A display adapter detected on the local machine.</summary>
public sealed record GpuDevice
{
    public string Name { get; init; } = "";
    public string Vendor { get; init; } = "";
    public string? VendorId { get; init; }
    public string? DeviceId { get; init; }
    public string? SubsystemId { get; init; }
    public string? DriverVersion { get; init; }

    /// <summary>PCI vendor 0x1002 is AMD.</summary>
    public bool IsAmd => string.Equals(VendorId, "1002", StringComparison.OrdinalIgnoreCase);
}
