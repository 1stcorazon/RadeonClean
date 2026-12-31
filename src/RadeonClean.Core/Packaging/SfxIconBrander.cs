using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace RadeonClean.Core.Packaging;

/// <summary>
/// Creates a temporary copy of the 7zSD.sfx module with RadeonClean's own icon resources
/// (RT_ICON / RT_GROUP_ICON) so a created self-extracting installer shows the Open Bowl RC icon
/// in Explorer instead of the generic 7-Zip SFX icon. The original third_party/7zip/7zSD.sfx
/// stays unmodified; this is a RadeonClean wrapper around AMD's official Setup.exe, not an
/// AMD-signed installer, so it intentionally carries the RadeonClean icon and no AMD logo.
/// </summary>
public static class SfxIconBrander
{
    private const uint RtIcon = 3;
    private const uint RtGroupIcon = 14;
    private const ushort LanguageEnUs = 1033;
    private const string EmbeddedIconName = "RadeonClean.Core.Assets.RadeonClean.ico";
    private static readonly Lazy<byte[]> EmbeddedIcon = new(LoadEmbeddedIcon, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The app icon (ICO file bytes) embedded in RadeonClean.Core.</summary>
    public static byte[] RadeonCleanIcon => EmbeddedIcon.Value;

    /// <summary>
    /// Copies <paramref name="sourceModulePath"/> to <paramref name="destinationModulePath"/> and
    /// replaces its icon resources with the entries from <paramref name="icoBytes"/>. Returns false
    /// (and leaves no destination file) when the source is not a PE module, the icon is invalid,
    /// the platform is not Windows or the resource update fails.
    /// </summary>
    public static bool TryCreateBrandedModule(
        string sourceModulePath,
        string destinationModulePath,
        byte[] icoBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceModulePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationModulePath);
        ArgumentNullException.ThrowIfNull(icoBytes);
        cancellationToken.ThrowIfCancellationRequested();

        if (!OperatingSystem.IsWindows()
            || !TryParseIcon(icoBytes, out var entries)
            || !LooksLikePe(sourceModulePath))
        {
            return false;
        }

        var destinationFull = Path.GetFullPath(destinationModulePath);
        var destinationDirectory = Path.GetDirectoryName(destinationFull);
        if (!string.IsNullOrEmpty(destinationDirectory))
        {
            Directory.CreateDirectory(destinationDirectory);
        }

        cancellationToken.ThrowIfCancellationRequested();
        File.Copy(sourceModulePath, destinationFull, overwrite: true);

        var handle = BeginUpdateResourceW(destinationFull, bDeleteExistingResources: false);
        if (handle == IntPtr.Zero)
        {
            TryDelete(destinationFull);
            return false;
        }

        var ok = true;
        try
        {
            foreach (var entry in entries)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    ok = false;
                    break;
                }

                if (!UpdateResourceBytes(handle, RtIcon, entry.Id, entry.Data))
                {
                    ok = false;
                    break;
                }
            }

            if (ok)
            {
                var groupIcon = BuildGroupIcon(entries);
                if (!UpdateResourceBytes(handle, RtGroupIcon, 1, groupIcon))
                {
                    ok = false;
                }
            }
        }
        finally
        {
            if (!EndUpdateResourceW(handle, !ok))
            {
                ok = false;
            }
        }

        if (!ok)
        {
            TryDelete(destinationFull);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return ok;
    }

    private static bool TryParseIcon(byte[] icoBytes, out List<IconEntry> entries)
    {
        entries = [];
        if (icoBytes.Length < 6)
        {
            return false;
        }

        var reserved = BinaryPrimitives.ReadUInt16LittleEndian(icoBytes.AsSpan(0));
        var type = BinaryPrimitives.ReadUInt16LittleEndian(icoBytes.AsSpan(2));
        var count = BinaryPrimitives.ReadUInt16LittleEndian(icoBytes.AsSpan(4));
        if (reserved != 0 || type != 1 || count == 0 || count > 64 || icoBytes.Length < 6 + count * 16)
        {
            return false;
        }

        for (var i = 0; i < count; i++)
        {
            var span = icoBytes.AsSpan(6 + i * 16, 16);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(span[8..]);
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(span[12..]);
            if (size == 0 || offset > icoBytes.Length || size > icoBytes.Length - offset)
            {
                entries.Clear();
                return false;
            }

            entries.Add(new IconEntry(
                span[0],
                span[1],
                span[2],
                span[3],
                BinaryPrimitives.ReadUInt16LittleEndian(span[4..]),
                BinaryPrimitives.ReadUInt16LittleEndian(span[6..]),
                (ushort)(i + 1),
                icoBytes.AsSpan((int)offset, (int)size).ToArray()));
        }

        return true;
    }

    private static byte[] BuildGroupIcon(IReadOnlyList<IconEntry> entries)
    {
        var group = new byte[6 + 14 * entries.Count];
        BinaryPrimitives.WriteUInt16LittleEndian(group.AsSpan(0), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(group.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(group.AsSpan(4), (ushort)entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var span = group.AsSpan(6 + i * 14, 14);
            span[0] = entry.Width;
            span[1] = entry.Height;
            span[2] = entry.ColorCount;
            span[3] = entry.Reserved;
            BinaryPrimitives.WriteUInt16LittleEndian(span[4..], entry.Planes);
            BinaryPrimitives.WriteUInt16LittleEndian(span[6..], entry.BitCount);
            BinaryPrimitives.WriteUInt32LittleEndian(span[8..], (uint)entry.Data.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(span[12..], entry.Id);
        }

        return group;
    }

    private static bool LooksLikePe(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length < 0x40)
            {
                return false;
            }

            Span<byte> dos = stackalloc byte[2];
            stream.ReadExactly(dos);
            if (dos[0] != (byte)'M' || dos[1] != (byte)'Z')
            {
                return false;
            }

            stream.Position = 0x3c;
            Span<byte> offsetBytes = stackalloc byte[4];
            stream.ReadExactly(offsetBytes);
            var peOffset = BinaryPrimitives.ReadInt32LittleEndian(offsetBytes);
            if (peOffset < 0 || peOffset + 4 > stream.Length)
            {
                return false;
            }

            stream.Position = peOffset;
            Span<byte> signature = stackalloc byte[4];
            stream.ReadExactly(signature);
            return signature[0] == (byte)'P'
                && signature[1] == (byte)'E'
                && signature[2] == 0
                && signature[3] == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static bool UpdateResourceBytes(IntPtr handle, uint type, uint name, byte[] data)
    {
        var pinned = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            return UpdateResourceW(
                handle,
                new IntPtr((long)type),
                new IntPtr((long)name),
                LanguageEnUs,
                pinned.AddrOfPinnedObject(),
                (uint)data.Length);
        }
        finally
        {
            pinned.Free();
        }
    }

    private static byte[] LoadEmbeddedIcon()
    {
        using var stream = typeof(SfxIconBrander).Assembly.GetManifestResourceStream(EmbeddedIconName);
        if (stream is null)
        {
            return [];
        }

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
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

    private sealed record IconEntry(
        byte Width,
        byte Height,
        byte ColorCount,
        byte Reserved,
        ushort Planes,
        ushort BitCount,
        ushort Id,
        byte[] Data);

    [DllImport("kernel32.dll", EntryPoint = "BeginUpdateResourceW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr BeginUpdateResourceW(string pFileName, [MarshalAs(UnmanagedType.Bool)] bool bDeleteExistingResources);

    [DllImport("kernel32.dll", EntryPoint = "UpdateResourceW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateResourceW(
        IntPtr hUpdate,
        IntPtr lpType,
        IntPtr lpName,
        ushort wLanguage,
        IntPtr lpData,
        uint cbData);

    [DllImport("kernel32.dll", EntryPoint = "EndUpdateResourceW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EndUpdateResourceW(IntPtr hUpdate, [MarshalAs(UnmanagedType.Bool)] bool fDiscard);
}
