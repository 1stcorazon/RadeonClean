using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace RadeonClean.Core.Packaging;

public sealed class SevenZipException(string message, int exitCode, string standardOutput, string standardError)
    : Exception(message)
{
    public int ExitCode { get; } = exitCode;
    public string StandardOutput { get; } = standardOutput;
    public string StandardError { get; } = standardError;
}

/// <summary>Thin wrapper around the 7-Zip CLI for extraction, 7z archive creation and progress parsing.</summary>
public sealed partial class SevenZipRunner(IProcessRunner? processRunner = null)
{
    private readonly IProcessRunner _processRunner = processRunner ?? new ProcessRunner();

    public async Task ExtractAsync(
        SevenZipOptions options,
        string archivePath,
        string destinationDirectory,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);

        var fullArchive = Path.GetFullPath(archivePath);
        var fullDestination = Path.GetFullPath(destinationDirectory);
        Directory.CreateDirectory(fullDestination);

        var startInfo = new ProcessStartInfo
        {
            FileName = options.SevenZipExePath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(fullDestination) ?? Environment.CurrentDirectory,
        };
        startInfo.ArgumentList.Add("x");
        startInfo.ArgumentList.Add(fullArchive);
        startInfo.ArgumentList.Add("-o" + fullDestination);
        startInfo.ArgumentList.Add("-y");
        startInfo.ArgumentList.Add("-bsp1");

        var result = await _processRunner
            .RunAsync(startInfo, line => ReportProgress(line, progress), cancellationToken)
            .ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new SevenZipException(
                $"7-Zip extraction failed (exit {result.ExitCode}): {Summarize(result)}",
                result.ExitCode, result.StandardOutput, result.StandardError);
        }

        progress?.Report(1.0);
    }

    public async Task CreateArchiveAsync(
        SevenZipOptions options,
        string sourceDirectory,
        string archivePath,
        int compressionLevel = 5,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);

        var fullSource = Path.GetFullPath(sourceDirectory);
        if (!Directory.Exists(fullSource))
        {
            throw new DirectoryNotFoundException($"Source directory not found: {fullSource}");
        }

        compressionLevel = Math.Clamp(compressionLevel, 0, 9);
        var fullArchive = Path.GetFullPath(archivePath);
        var archiveDirectory = Path.GetDirectoryName(fullArchive);
        if (!string.IsNullOrEmpty(archiveDirectory))
        {
            Directory.CreateDirectory(archiveDirectory);
        }

        if (File.Exists(fullArchive))
        {
            File.Delete(fullArchive);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = options.SevenZipExePath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = fullSource,
        };
        startInfo.ArgumentList.Add("a");
        startInfo.ArgumentList.Add("-t7z");
        startInfo.ArgumentList.Add(fullArchive);
        startInfo.ArgumentList.Add("*");
        startInfo.ArgumentList.Add("-r");
        startInfo.ArgumentList.Add("-mx=" + compressionLevel.ToString(CultureInfo.InvariantCulture));
        startInfo.ArgumentList.Add("-bsp1");
        startInfo.ArgumentList.Add("-y");

        var result = await _processRunner
            .RunAsync(startInfo, line => ReportProgress(line, progress), cancellationToken)
            .ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new SevenZipException(
                $"7-Zip archive creation failed (exit {result.ExitCode}): {Summarize(result)}",
                result.ExitCode, result.StandardOutput, result.StandardError);
        }

        progress?.Report(1.0);
    }

    private static void ReportProgress(string line, IProgress<double>? progress)
    {
        if (progress is null)
        {
            return;
        }

        var match = PercentRegex().Match(line);
        if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var percent))
        {
            progress.Report(Math.Clamp(percent / 100.0, 0.0, 1.0));
        }
    }

    private static string Summarize(ProcessResult result)
    {
        var text = (string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError).Trim();
        return text.Length <= 500 ? text : text[^500..];
    }

    [GeneratedRegex(@"(\d{1,3})%")]
    private static partial Regex PercentRegex();
}
