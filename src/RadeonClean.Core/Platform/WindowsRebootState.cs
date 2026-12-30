using System.Runtime.Versioning;
using Microsoft.Win32;

namespace RadeonClean.Core.Platform;

/// <summary>
/// Detects pending Windows updates or restarts. AMD Setup refuses to run while any of these
/// flags is set and shows "Error 206 - AMD Software install cannot proceed due to a pending
/// Windows install or update", so RadeonClean warns about it before building.
/// </summary>
public static class WindowsRebootState
{
    public static bool IsPending()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            return IsPendingWindows();
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    [SupportedOSPlatform("windows")]
    private static bool IsPendingWindows()
    {
        if (KeyExists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending"))
        {
            return true;
        }

        if (KeyExists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"))
        {
            return true;
        }

        using (var sessionManager = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager"))
        {
            if (sessionManager?.GetValue("PendingFileRenameOperations") is string[] { Length: > 0 })
            {
                return true;
            }
        }

        using (var updates = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Updates"))
        {
            if (updates?.GetValue("UpdateExeVolatile") is int volatileValue && volatileValue != 0)
            {
                return true;
            }
        }

        return false;
    }

    [SupportedOSPlatform("windows")]
    private static bool KeyExists(string path)
    {
        using var key = Registry.LocalMachine.OpenSubKey(path);
        return key is not null;
    }
}
