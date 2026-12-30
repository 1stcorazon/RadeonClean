using System.Text;

namespace RadeonClean.Core.Packaging;

/// <summary>Configuration block placed between the 7zSD.sfx module and the 7z archive.</summary>
public sealed record SfxConfig
{
    public string Title { get; init; } = "RadeonClean driver package";
    public string BeginPrompt { get; init; } = "Do you want to install the AMD graphics drivers?";
    public string RunProgram { get; init; } = "Setup.exe";
    public string? ExtractTitle { get; init; }
    public string? ExtractDialogText { get; init; }
    public IReadOnlyList<string> ExtraLines { get; init; } = [];

    public string BuildConfigText()
    {
        static string Quote(string value) =>
            "\"" + value.Replace("\"", "'", StringComparison.Ordinal)
                .Replace("\r", " ", StringComparison.Ordinal)
                .Replace("\n", " ", StringComparison.Ordinal) + "\"";

        var sb = new StringBuilder();
        sb.Append(";!@Install@!UTF-8!\n");
        sb.Append("Title=").Append(Quote(Title)).Append('\n');
        sb.Append("BeginPrompt=").Append(Quote(BeginPrompt)).Append('\n');
        if (!string.IsNullOrWhiteSpace(ExtractTitle))
        {
            sb.Append("ExtractTitle=").Append(Quote(ExtractTitle)).Append('\n');
        }

        if (!string.IsNullOrWhiteSpace(ExtractDialogText))
        {
            sb.Append("ExtractDialogText=").Append(Quote(ExtractDialogText)).Append('\n');
        }

        sb.Append("RunProgram=").Append(Quote(RunProgram)).Append('\n');
        foreach (var line in ExtraLines)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                sb.Append(line.TrimEnd('\r', '\n')).Append('\n');
            }
        }

        sb.Append(";!@InstallEnd@!\n");
        return sb.ToString();
    }
}
