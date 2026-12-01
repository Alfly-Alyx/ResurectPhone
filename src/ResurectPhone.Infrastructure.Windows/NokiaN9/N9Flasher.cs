using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.Infrastructure.Windows.NokiaN9;

/// <summary>
/// Flashing with Nokia's flasher, from the files prepared and checked on the PC.
/// Documented sequences (github.com/teleshoes/n9-config, flashing/instructions):
/// factory system "flasher -F rom.bin -f -R"; kernel-plus "flasher -F rom.bin -f", then
/// "flasher -F rom.bin -k zImage --flash-only=kernel -f", then "flasher -R".
/// </summary>
public sealed class N9Flasher : IN9FlashService
{
    public const int MinimumBattery = 50;
    private readonly string _directory;

    public N9Flasher(string? directory = null)
    {
        _directory = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "ResurectPhone", "N9", "Kernels", "kernel-plus-20131128");
    }

    private string Flasher => Path.Combine(_directory, "flasher.exe");
    private string Rom => Path.Combine(_directory, N9KernelAssets.Stock005.Name);
    private string Kernel => Path.Combine(_directory, N9KernelAssets.ImageName);

    public async Task<N9FlashReadiness> CheckAsync(N9FlashPlan plan, int? batteryPercent, CancellationToken cancellationToken = default)
    {
        var checks = new List<(string, bool, string)>();
        async Task Check(string label, string path, string expected, HashAlgorithmName algorithm, long? size = null)
        {
            if (!File.Exists(path))
            {
                checks.Add((label, false, "Absent : lancez d’abord « Préparer kernel-plus » (Système), qui télécharge et vérifie les fichiers."));
                return;
            }
            if (size is { } length && new FileInfo(path).Length != length)
            {
                checks.Add((label, false, "Taille inattendue : fichier incomplet ou modifié."));
                return;
            }
            await using var stream = File.OpenRead(path);
            var hash = algorithm == HashAlgorithmName.SHA1
                ? Convert.ToHexString(await SHA1.HashDataAsync(stream, cancellationToken))
                : Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
            var passed = hash.Equals(expected, StringComparison.OrdinalIgnoreCase);
            checks.Add((label, passed, passed ? "Empreinte vérifiée." : "Empreinte différente : fichier modifié."));
        }

        await Check("Programme de flashage Nokia", Flasher, N9KernelAssets.FlasherHash, HashAlgorithmName.SHA256);
        await Check("ROM Harmattan PR1.3 variante 005 (1,2 Go)", Rom, N9KernelAssets.Stock005.Sha1, HashAlgorithmName.SHA1, N9KernelAssets.Stock005.Size);
        if (plan == N9FlashPlan.KernelPlus)
            await Check("Noyau kernel-plus 2.6.32.61", Kernel, N9KernelAssets.ImageHash, HashAlgorithmName.SHA256);
        checks.Add(("Batterie", batteryPercent >= MinimumBattery,
            batteryPercent is { } level
                ? level >= MinimumBattery ? $"{level} % : suffisant." : $"{level} % : chargez le N9 au-dessus de {MinimumBattery} % avant de flasher."
                : "Niveau inconnu : connectez le N9 au logiciel pour le lire."));
        return new N9FlashReadiness(checks);
    }

    public async Task<N9MaintenanceReport> FlashAsync(N9FlashPlan plan, IProgress<N9OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var log = new StringBuilder();
        var steps = plan == N9FlashPlan.FactoryRom
            ? new[] { ("Réinstallation du système d’usine", new[] { "-F", Rom, "-f", "-R" }) }
            : new[]
            {
                ("1/3 — Réinstallation du système (ROM)", new[] { "-F", Rom, "-f" }),
                ("2/3 — Écriture de kernel-plus", new[] { "-F", Rom, "-k", Kernel, "--flash-only=kernel", "-f" }),
                ("3/3 — Redémarrage du téléphone", new[] { "-R" })
            };
        var first = true;
        foreach (var (title, arguments) in steps)
        {
            progress?.Report(new(title + " : en attente du téléphone…"));
            // Only the first step may be cancelled, and only before the phone is found:
            // once writing has started, every step must run to its end.
            await RunFlasherAsync(title, arguments, log, progress, first ? cancellationToken : CancellationToken.None);
            first = false;
        }
        return new N9MaintenanceReport(
            plan == N9FlashPlan.FactoryRom ? "Système d’usine réinstallé" : "kernel-plus écrit sur le N9",
            log.ToString().Trim() + "\n\nLe téléphone redémarre. Il faut ensuite remettre le mode développeur (rubrique « Brancher le téléphone »), puis relancer la remise en service complète.");
    }

    private async Task RunFlasherAsync(string title, string[] arguments, StringBuilder log, IProgress<N9OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var info = new ProcessStartInfo(Flasher)
        {
            WorkingDirectory = _directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);
        using var process = Process.Start(info) ?? throw new N9ConnectionException("Le programme de flashage n’a pas démarré.");
        var deviceFound = false;
        var succeeded = false;
        void OnLine(string? line)
        {
            if (string.IsNullOrWhiteSpace(line))
                return;
            lock (log) log.AppendLine(line);
            if (line.Contains("not found, waiting", StringComparison.OrdinalIgnoreCase))
                progress?.Report(new(title + " : éteignez le N9, puis branchez-le au PC (câble USB)."));
            else
            {
                if (line.Contains("Found device", StringComparison.OrdinalIgnoreCase) || line.Contains("USB device found", StringComparison.OrdinalIgnoreCase))
                    deviceFound = true;
                if (line.Contains("Success", StringComparison.OrdinalIgnoreCase))
                    succeeded = true;
                progress?.Report(new(title + " : " + line.Trim()));
            }
        }
        process.OutputDataReceived += (_, e) => OnLine(e.Data);
        process.ErrorDataReceived += (_, e) => OnLine(e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using (cancellationToken.Register(() =>
        {
            if (!deviceFound && !process.HasExited)
                process.Kill(entireProcessTree: true);
        }))
        {
            await process.WaitForExitAsync(CancellationToken.None);
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (process.ExitCode != 0 || (!succeeded && arguments[0] != "-R"))
            throw new N9ConnectionException(title + " n’a pas abouti (code " + process.ExitCode + "). Ne débranchez pas le téléphone : relancez la même opération.\n" + log);
    }

    public async Task<string?> StageMirrorSourcesPackageAsync(CancellationToken cancellationToken = default)
    {
        var root = DriveInfo.GetDrives().Where(drive =>
        {
            try { return drive.IsReady && drive.VolumeLabel.Trim().Equals("Nokia N9", StringComparison.OrdinalIgnoreCase); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }).Select(drive => drive.RootDirectory.FullName).FirstOrDefault();
        if (root is null)
            return null;
        var directory = Path.Combine(root, "ResurectPhone");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "resurectphone-sources_1.0_all.deb");
        await File.WriteAllBytesAsync(path, BuildMirrorSourcesPackage(), cancellationToken);
        return path;
    }

    /// <summary>A root-owned package that adds the working mirrors as APT sources (Aegis accepts root-owned files).</summary>
    internal static byte[] BuildMirrorSourcesPackage()
    {
        const string target = "etc/apt/sources.list.d/resurectphone.list";
        var sources = Encoding.UTF8.GetBytes(string.Join('\n', N9OnlineResources.RepositorySources.Select(source => source.SourceLine).Distinct()) + "\n");
        var control = Encoding.UTF8.GetBytes(
            "Package: resurectphone-sources\nVersion: 1.0\nArchitecture: all\nMaintainer: ResurectPhone\nPriority: optional\nSection: user/other\n" +
            "Maemo-Display-Name: ResurectPhone : sources\nDescription: Working Harmattan mirrors, so that developer mode can be installed again\n");
        var digsigsums = Encoding.UTF8.GetBytes($"S 15 com.nokia.maemo H 40 {Convert.ToHexString(SHA1.HashData(sources)).ToLowerInvariant()} R {target.Length} {target}\n");

        byte[] TarGz(params (string Name, byte[]? Content, TarEntryType Type)[] entries)
        {
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
            using (var writer = new TarWriter(gzip, TarEntryFormat.Gnu, leaveOpen: true))
            {
                foreach (var (name, content, type) in entries)
                {
                    var entry = new GnuTarEntry(type, name)
                    {
                        Uid = 0, Gid = 0, UserName = "root", GroupName = "root",
                        Mode = type == TarEntryType.Directory ? (UnixFileMode)0b111_101_101 : (UnixFileMode)0b110_100_100,
                        ModificationTime = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero)
                    };
                    if (content is not null)
                        entry.DataStream = new MemoryStream(content);
                    writer.WriteEntry(entry);
                }
            }
            return output.ToArray();
        }

        var controlTar = TarGz(("./", null, TarEntryType.Directory), ("./control", control, TarEntryType.RegularFile), ("./digsigsums", digsigsums, TarEntryType.RegularFile));
        var dataTar = TarGz(("./", null, TarEntryType.Directory), ("./etc/", null, TarEntryType.Directory), ("./etc/apt/", null, TarEntryType.Directory),
            ("./etc/apt/sources.list.d/", null, TarEntryType.Directory), ("./" + target, sources, TarEntryType.RegularFile));

        using var deb = new MemoryStream();
        void Member(string name, byte[] content)
        {
            var header = $"{name + "/",-16}{0,-12}{0,-6}{0,-6}{"100644",-8}{content.Length,-10}`\n";
            deb.Write(Encoding.ASCII.GetBytes(header));
            deb.Write(content);
            if (content.Length % 2 == 1) deb.WriteByte((byte)'\n');
        }
        deb.Write("!<arch>\n"u8);
        Member("debian-binary", "2.0\n"u8.ToArray());
        Member("control.tar.gz", controlTar);
        Member("data.tar.gz", dataTar);
        return deb.ToArray();
    }
}
