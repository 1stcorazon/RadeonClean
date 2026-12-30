using System.Text;
using System.Xml;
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

            var (document, encoding) = TryLoadXml(fullPath);
            if (document?.Root is null)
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

            SaveXml(fullPath, document, encoding);
        }

        return modified;
    }

    /// <summary>
    /// Loads a task XML using the encoding that matches the actual bytes (BOM or UTF-8) instead of
    /// trusting the XML declaration. Some AMD task files (for example AMDUWPLauncher.xml) declare
    /// UTF-16 while being plain ASCII, which makes a normal XDocument.Load fail.
    /// </summary>
    private static (XDocument? Document, Encoding Encoding) TryLoadXml(string path)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, new UTF8Encoding(false));
        }

        Encoding encoding;
        var bomLength = 0;
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            encoding = new UnicodeEncoding(bigEndian: false, byteOrderMark: true);
            bomLength = 2;
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            encoding = new UnicodeEncoding(bigEndian: true, byteOrderMark: true);
            bomLength = 2;
        }
        else if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            bomLength = 3;
        }
        else
        {
            encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }

        var text = encoding.GetString(bytes, bomLength, bytes.Length - bomLength);
        try
        {
            return (XDocument.Parse(text, LoadOptions.PreserveWhitespace), encoding);
        }
        catch (XmlException)
        {
            return (null, encoding);
        }
    }

    private static void SaveXml(string path, XDocument document, Encoding encoding)
    {
        // The writer rewrites the declaration encoding to match the bytes actually written.
        var settings = new XmlWriterSettings
        {
            Encoding = encoding,
            Indent = false,
            OmitXmlDeclaration = document.Declaration is null,
            NewLineHandling = NewLineHandling.None,
        };
        using var writer = XmlWriter.Create(path, settings);
        document.Save(writer);
    }
}
