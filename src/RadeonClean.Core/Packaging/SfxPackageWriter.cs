using System.Text;

namespace RadeonClean.Core.Packaging;

/// <summary>
/// Builds a 7-Zip installer SFX: [7zSD.sfx module][UTF-8 config block][.7z archive].
/// </summary>
public static class SfxPackageWriter
{
    public static readonly Encoding ConfigEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public static byte[] Compose(byte[] sfxModule, string configText, byte[] archive)
    {
        ArgumentNullException.ThrowIfNull(sfxModule);
        ArgumentNullException.ThrowIfNull(configText);
        ArgumentNullException.ThrowIfNull(archive);
        if (sfxModule.Length == 0)
        {
            throw new ArgumentException("SFX module must not be empty.", nameof(sfxModule));
        }

        if (archive.Length == 0)
        {
            throw new ArgumentException("Archive must not be empty.", nameof(archive));
        }

        var config = ConfigEncoding.GetBytes(configText);
        var result = new byte[sfxModule.Length + config.Length + archive.Length];
        Buffer.BlockCopy(sfxModule, 0, result, 0, sfxModule.Length);
        Buffer.BlockCopy(config, 0, result, sfxModule.Length, config.Length);
        Buffer.BlockCopy(archive, 0, result, sfxModule.Length + config.Length, archive.Length);
        return result;
    }

    public static async Task WriteAsync(
        string sfxModulePath,
        string archivePath,
        string outputPath,
        SfxConfig config,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sfxModulePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(config);

        var fullOutput = Path.GetFullPath(outputPath);
        var outputDirectory = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        var configBytes = ConfigEncoding.GetBytes(config.BuildConfigText());
        var tempPath = fullOutput + ".tmp";
        try
        {
            await using (var output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                await using (var sfx = new FileStream(sfxModulePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true))
                {
                    await sfx.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                }

                await output.WriteAsync(configBytes, cancellationToken).ConfigureAwait(false);

                await using (var archive = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true))
                {
                    await archive.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                }

                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempPath, fullOutput, overwrite: true);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
