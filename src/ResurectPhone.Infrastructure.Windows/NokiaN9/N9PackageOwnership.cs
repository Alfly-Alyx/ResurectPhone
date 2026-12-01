using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

namespace ResurectPhone.Infrastructure.Windows.NokiaN9;

/// <summary>
/// Aegis refuses to install a file whose archive owner is not root ("error setting permissions …
/// Operation not permitted"). Some community packages were built by a normal user. This rewrites
/// only the owner fields of their data archive to root; contents, modes, dates and the control
/// archive (with its digsigsums hashes) stay identical.
/// </summary>
internal static class N9PackageOwnership
{
    /// <summary>Returns the path of a package whose files are owned by root: the same file when nothing needs to change.</summary>
    public static async Task<string> EnsureRootOwnedAsync(string debPath, CancellationToken cancellationToken)
    {
        var members = ReadArchive(await File.ReadAllBytesAsync(debPath, cancellationToken));
        if (!members.TryGetValue("control.tar.gz", out var control) || !members.TryGetValue("data.tar.gz", out var data))
            throw new InvalidDataException("Paquet Debian inattendu : archives control.tar.gz et data.tar.gz attendues.");
        if (!HasNonRootOwner(data))
            return debPath;

        var directory = Path.Combine(Path.GetTempPath(), "ResurectPhone-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var controlPath = Path.Combine(directory, "control.tar.gz");
            var dataPath = Path.Combine(directory, "data.tar.gz");
            await File.WriteAllBytesAsync(controlPath, control, cancellationToken);
            await File.WriteAllBytesAsync(dataPath, RewriteOwners(data), cancellationToken);
            var output = Path.Combine(Path.GetDirectoryName(debPath)!, Path.GetFileNameWithoutExtension(debPath) + "-root.deb");
            await N9DebianArchiveAssembler.AssembleAsync(controlPath, dataPath, output, cancellationToken);
            return output;
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    internal static Dictionary<string, byte[]> ReadArchive(byte[] deb)
    {
        if (deb.Length < 8 || Encoding.ASCII.GetString(deb, 0, 8) != "!<arch>\n")
            throw new InvalidDataException("Ce fichier n’est pas un paquet Debian.");
        var members = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var position = 8;
        while (position + 60 <= deb.Length)
        {
            var name = Encoding.ASCII.GetString(deb, position, 16).Trim().TrimEnd('/');
            var size = int.Parse(Encoding.ASCII.GetString(deb, position + 48, 10).Trim(), System.Globalization.CultureInfo.InvariantCulture);
            members[name] = deb.AsSpan(position + 60, size).ToArray();
            position += 60 + size + (size % 2);
        }
        return members;
    }

    internal static bool HasNonRootOwner(byte[] gzipTar)
    {
        using var reader = new TarReader(new GZipStream(new MemoryStream(gzipTar), CompressionMode.Decompress));
        while (reader.GetNextEntry() is { } entry)
        {
            if (entry is PosixTarEntry posix && (posix.UserName is not ("root" or "") || posix.GroupName is not ("root" or "")))
                return true;
            if (entry is not PosixTarEntry && (entry.Uid != 0 || entry.Gid != 0))
                return true;
        }
        return false;
    }

    internal static byte[] RewriteOwners(byte[] gzipTar)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        using (var writer = new TarWriter(gzip, TarEntryFormat.Gnu, leaveOpen: true))
        using (var reader = new TarReader(new GZipStream(new MemoryStream(gzipTar), CompressionMode.Decompress)))
        {
            while (reader.GetNextEntry(copyData: true) is { } entry)
            {
                var copy = new GnuTarEntry(entry.EntryType, entry.Name)
                {
                    Mode = entry.Mode,
                    ModificationTime = entry.ModificationTime,
                    Uid = 0,
                    Gid = 0,
                    UserName = "root",
                    GroupName = "root"
                };
                if (entry.EntryType is TarEntryType.SymbolicLink or TarEntryType.HardLink)
                    copy.LinkName = entry.LinkName;
                if (entry.DataStream is { } stream)
                    copy.DataStream = stream;
                writer.WriteEntry(copy);
            }
        }
        return output.ToArray();
    }
}
