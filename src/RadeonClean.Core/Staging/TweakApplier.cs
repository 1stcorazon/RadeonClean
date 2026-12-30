using System.Xml.Linq;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Staging;

public sealed record TweakApplyResult(string TweakId, string Title, int FilesModified);

/// <summary>
/// Applies supported tweaks to the staged package before it is archived. Tweaks never touch the
/// extracted source folder, and actions that are not implemented yet are recorded in the build
/// plan only.
/// </summary>
public static class TweakApplier
{
    private static readonly string[] AfterEnabledSettings =
    [
        "Hidden", "DeleteExpiredTaskAfter", "Priority", "RunOnlyIfIdle", "WakeToRun",
        "ExecutionTimeLimit", "Maintenance", "MaintenanceSettings", "Volatile", "AllowStartOnDemand",
    ];

    public static IReadOnlyList<TweakApplyResult> Apply(string stagedRoot, IReadOnlyList<TweakDefinition> tweaks)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stagedRoot);
        ArgumentNullException.ThrowIfNull(tweaks);

        var results = new List<TweakApplyResult>();
        foreach (var tweak in tweaks)
        {
            switch (tweak.Action)
            {
                case TweakActionKind.ScheduledTaskDisable:
                    var modified = DisableScheduledTasks(stagedRoot, tweak);
                    results.Add(new TweakApplyResult(tweak.Id, tweak.Title, modified));
                    break;
                default:
                    // NotImplemented, RegistryValue, ServiceDisable and FileWrite are not applied to
                    // the package yet; they stay recorded in the build plan.
                    break;
            }
        }

        return results;
    }

    private static int DisableScheduledTasks(string stagedRoot, TweakDefinition tweak)
    {
        if (!tweak.Parameters.TryGetValue("files", out var fileList) || string.IsNullOrWhiteSpace(fileList))
        {
            return 0;
        }

        var root = Path.GetFullPath(stagedRoot);
        var modified = 0;
        foreach (var entry in fileList.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var relative = entry.Replace('\\', '/').TrimStart('/');
            var fullPath = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(fullPath))
            {
                continue;
            }

            XDocument document;
            try
            {
                document = XDocument.Load(fullPath, LoadOptions.PreserveWhitespace);
            }
            catch (System.Xml.XmlException)
            {
                continue;
            }

            if (document.Root is null)
            {
                continue;
            }

            var settings = document.Root.Elements().FirstOrDefault(e => e.Name.LocalName == "Settings");
            if (settings is null)
            {
                continue;
            }

            var enabled = settings.Elements().FirstOrDefault(e => e.Name.LocalName == "Enabled");
            if (enabled is not null)
            {
                if (!string.Equals(enabled.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase))
                {
                    enabled.Value = "false";
                    modified++;
                }
            }
            else
            {
                var element = new XElement(settings.Name.Namespace + "Enabled", "false");
                var anchor = settings.Elements().FirstOrDefault(e => AfterEnabledSettings.Contains(e.Name.LocalName, StringComparer.Ordinal));
                if (anchor is not null)
                {
                    anchor.AddBeforeSelf(element);
                }
                else
                {
                    settings.Add(element);
                }

                modified++;
            }

            document.Save(fullPath);
        }

        return modified;
    }
}
