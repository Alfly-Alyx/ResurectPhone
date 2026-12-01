using System.Formats.Tar;
using System.IO.Compression;
using ResurectPhone.Infrastructure.Windows.NokiaN9;
using Xunit;

namespace ResurectPhone.Infrastructure.Windows.Tests;

public sealed class N9PackageOwnershipTests
{
    private static byte[] Tar(string user, int uid)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        using (var writer = new TarWriter(gzip, TarEntryFormat.Gnu, leaveOpen: true))
        {
            writer.WriteEntry(new GnuTarEntry(TarEntryType.Directory, "./opt/") { Uid = uid, Gid = uid, UserName = user, GroupName = user, Mode = (UnixFileMode)0b111_101_101 });
            writer.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, "./opt/app.jar")
            {
                Uid = uid, Gid = uid, UserName = user, GroupName = user, Mode = (UnixFileMode)0b110_100_100,
                DataStream = new MemoryStream("contenu"u8.ToArray())
            });
        }
        return output.ToArray();
    }

    [Fact]
    public void OnlyOwnersChange()
    {
        var original = Tar("wunderw", 1000);
        Assert.True(N9PackageOwnership.HasNonRootOwner(original));

        var rewritten = N9PackageOwnership.RewriteOwners(original);

        Assert.False(N9PackageOwnership.HasNonRootOwner(rewritten));
        using var reader = new TarReader(new GZipStream(new MemoryStream(rewritten), CompressionMode.Decompress));
        var directory = reader.GetNextEntry()!;
        var file = reader.GetNextEntry(copyData: true)!;
        Assert.Equal("./opt/", directory.Name);
        Assert.Equal((UnixFileMode)0b110_100_100, file.Mode);
        Assert.Equal("contenu", new StreamReader(file.DataStream!).ReadToEnd());
        Assert.Equal(0, file.Uid);
    }

    [Fact]
    public void RootOwnedArchivesAreLeftAlone() =>
        Assert.False(N9PackageOwnership.HasNonRootOwner(Tar("root", 0)));
}

public sealed class N9FlashToolsTests
{
    [Fact]
    public void TheMirrorSourcesPackageIsRootOwnedAndListsTheMirrors()
    {
        var deb = N9Flasher.BuildMirrorSourcesPackage();
        var members = N9PackageOwnership.ReadArchive(deb);

        Assert.Equal(["debian-binary", "control.tar.gz", "data.tar.gz"], members.Keys);
        Assert.False(N9PackageOwnership.HasNonRootOwner(members["data.tar.gz"]));
        using var reader = new TarReader(new GZipStream(new MemoryStream(members["data.tar.gz"]), CompressionMode.Decompress));
        TarEntry? list = null;
        while (reader.GetNextEntry(copyData: true) is { } entry)
            if (entry.Name.EndsWith("resurectphone.list", StringComparison.Ordinal))
                list = entry;
        Assert.NotNull(list);
        Assert.Contains("wunderwungiel.pl/MeeGo/n9mirror/001", new StreamReader(list.DataStream!).ReadToEnd(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheBatteryIsTheNonZeroLevel() =>
        Assert.Equal(95, N9SshConnectionService.ParseBattery("  battery.charge_level.percentage = 0  (0x0)  (int)\n  battery.charge_level.percentage = 95  (0x5f)  (int)\n"));

    [Fact]
    public async Task FlashingIsRefusedWhenFilesAreMissingOrTheBatteryIsLow()
    {
        var flasher = new N9Flasher(Path.Combine(Path.GetTempPath(), "rp-empty-" + Guid.NewGuid().ToString("N")));

        var readiness = await flasher.CheckAsync(ResurectPhone.Core.NokiaN9.N9FlashPlan.KernelPlus, 20);

        Assert.False(readiness.Ready);
        Assert.Equal(4, readiness.Checks.Count);
        Assert.All(readiness.Checks, check => Assert.False(check.Passed));
    }
}
