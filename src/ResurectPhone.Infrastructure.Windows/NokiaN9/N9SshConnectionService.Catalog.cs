using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.Infrastructure.Windows.NokiaN9;

public sealed partial class N9SshConnectionService : IN9AppCatalogService
{
    private static readonly HttpClient CatalogClient = new() { Timeout = TimeSpan.FromMinutes(5), MaxResponseContentBufferSize = 64 * 1024 * 1024 };

    public Task<IReadOnlyList<N9PackageState>> ReadPackageStatesAsync(IEnumerable<string> packages,
        CancellationToken cancellationToken = default)
    {
        var names = packages.Distinct(StringComparer.Ordinal).ToArray();
        foreach (var name in names)
            if (!Regex.IsMatch(name, "^[a-z0-9][a-z0-9+.-]+$", RegexOptions.CultureInvariant))
                throw new ArgumentException("Nom de paquet invalide : " + name);
        return WithMaintenanceClientAsync<IReadOnlyList<N9PackageState>>(async (client, _) =>
        {
            // For each package: its version when installed, and whether a menu entry exists.
            var script = "for p in " + string.Join(' ', names.Select(Quote)) + "; do\n" +
                "  v=$(dpkg-query -W -f='${Status}|${Version}' \"$p\" 2>/dev/null | sed -n 's/^install ok installed|//p')\n" +
                "  d=0; if [ -n \"$v\" ] && dpkg -L \"$p\" 2>/dev/null | grep -E '^/usr/share/applications/[^/]+[.]desktop$' | while read f; do test -f \"$f\" && echo x; done | grep -q x; then d=1; fi\n" +
                "  printf '%s|%s|%s\\n' \"$p\" \"$v\" \"$d\"\ndone";
            var result = await RunMaintenanceScriptAsync(client, script, null, cancellationToken);
            RequireSuccess(result, "Lecture des applications impossible.");
            return result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(line => line.Split('|'))
                .Where(fields => fields.Length == 3)
                .Select(fields => new N9PackageState(fields[0], fields[1].Length == 0 ? null : fields[1], fields[2] == "1"))
                .ToArray();
        }, cancellationToken);
    }

    public async Task<N9MaintenanceReport> InstallCatalogAppAsync(string appId, IProgress<N9OperationProgress>? progress = null,
        char[]? administratorPassword = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var app = N9AppCatalog.Apps.SingleOrDefault(candidate => candidate.Id == appId)
                ?? throw new ArgumentException("Application inconnue.", nameof(appId));
            var states = await ReadPackageStatesAsync(app.Packages.Select(package => package.Package), cancellationToken);
            var lines = new List<string>();
            var step = 0;
            foreach (var package in app.Packages)
            {
                step++;
                if (states.FirstOrDefault(state => state.Package == package.Package)?.Version == package.Version)
                {
                    lines.Add(package.Package + " " + package.Version + " : déjà installé");
                    continue;
                }
                progress?.Report(new($"{step}/{app.Packages.Count} — Téléchargement et vérification de {package.Package}…"));
                var path = await DownloadCatalogPackageAsync(package, cancellationToken);
                // Same files, owner fields set to root: Aegis refuses files owned by another user.
                path = await N9PackageOwnership.EnsureRootOwnedAsync(path, cancellationToken);
                var local = await InspectLocalPackageAsync(path, cancellationToken);
                if (local.Metadata.Package != package.Package || local.Metadata.Version != package.Version)
                    throw new InvalidDataException("Identité inattendue pour le paquet " + package.Package + ".");
                progress?.Report(new($"{step}/{app.Packages.Count} — Installation de {package.Package} sur le N9…"));
                var report = await InstallLocalPackageAsync(local, administratorPassword?.ToArray(), cancellationToken);
                lines.Add(package.Package + " " + package.Version + " : " + report.Summary);
            }
            if (app.DeadSourceListToRemove is { } list)
            {
                progress?.Report(new("Retrait de la source APT fermée ajoutée par l’application…"));
                await WithMaintenanceClientAsync((client, _) => WithAdministratorAsync(client, administratorPassword?.ToArray(), async password =>
                {
                    var result = await RunMaintenanceScriptAsync(client, "rm -f " + Quote(list) + "\ntest ! -e " + Quote(list), password, cancellationToken);
                    RequireSuccess(result, "La source APT " + list + " n’a pas pu être retirée.");
                    return true;
                }, cancellationToken), cancellationToken);
                lines.Add("Source APT fermée retirée : " + list);
            }
            var final = await ReadPackageStatesAsync([app.MainPackage], cancellationToken);
            if (final.FirstOrDefault()?.IsInstalled != true)
                throw new N9ConnectionException(app.Name + " n’apparaît pas comme installé après l’opération.");
            return new N9MaintenanceReport(app.Name + " installé", string.Join('\n', lines) + "\nSource : " + app.Source, Health: N9Health.Ok);
        }
        finally
        {
            if (administratorPassword is not null) Array.Clear(administratorPassword);
        }
    }

    public async Task<N9MaintenanceReport> HideApplicationsAsync(IReadOnlyList<string> packages, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (packages.Count == 0 || packages.Any(package => N9AppCatalog.DeadServiceApps.All(app => app.Package != package)))
                throw new ArgumentException("Seules les applications des services disparus peuvent être masquées.", nameof(packages));
            var backup = "/var/lib/resurectphone/maintenance/" + Guid.NewGuid().ToString("N");
            var script = BuildHideApplicationsScript(backup, packages);
            var report = await WithMaintenanceClientAsync((client, _) => WithAdministratorAsync(client, administratorPassword, async password =>
            {
                var result = await RunMaintenanceScriptAsync(client, script, password, cancellationToken);
                if (result.Status != 0)
                    throw new N9MaintenanceFailureException("Les applications n’ont pas pu être retirées du menu.\n" + LimitOutput(result.Output), backup);
                return new N9MaintenanceReport("Retirées du menu du N9", LimitOutput(result.Output) + "\nSauvegarde : " + backup, BackupPath: backup);
            }, cancellationToken), cancellationToken);
            var fingerprint = _pairingStore.TryLoad()?.HostKeySha256;
            if (fingerprint is not null)
            {
                var names = string.Join(", ", packages.Select(package => N9AppCatalog.DeadServiceApps.First(app => app.Package == package).Name));
                try { await new N9SettingsHistory(fingerprint).SaveAsync("n9.hide-apps", backup, "Applications retirées du menu : " + names, CancellationToken.None); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
                { return report with { Detail = report.Detail + "\nL’historique local n’a pas pu être enregistré. Conservez le chemin : " + backup }; }
            }
            return report;
        }
        finally
        {
            if (administratorPassword is not null) Array.Clear(administratorPassword);
        }
    }

    /// <summary>
    /// Moves the menu entries (.desktop files) of the packages into the backup folder. The packages
    /// stay installed, so the Harmattan meta-package and APT keep working. restore.sh puts the files back.
    /// </summary>
    internal static string BuildHideApplicationsScript(string backup, IEnumerable<string> packages)
    {
        const string restore = """
            if [ -f ./hidden.list ]; then
                while IFS= read -r target; do
                    name=$(basename "$target")
                    if [ -f "./$name" ]; then cp -p "./$name" "$target"; fi
                done < ./hidden.list
            fi
            """;
        var list = string.Join(' ', packages.Select(Quote));
        var mutate = "changed=1\n: > \"$backup/hidden.list\"\nfor p in " + list + "; do\n" +
            "  dpkg-query -W -f='${Status}' \"$p\" 2>/dev/null | grep -q 'install ok installed' || { echo \"$p : non installé\"; continue; }\n" +
            "  found=0\n" +
            "  for f in $(dpkg -L \"$p\" | grep -E '^/usr/share/applications/[^/]+[.]desktop$'); do\n" +
            "    test -f \"$f\" || continue\n" +
            "    test ! -L \"$f\"\n" +
            "    cp -p \"$f\" \"$backup/$(basename \"$f\")\"\n" +
            "    printf '%s\\n' \"$f\" >> \"$backup/hidden.list\"\n" +
            "    rm -f \"$f\"\n" +
            "    found=1\n" +
            "  done\n" +
            "  if [ \"$found\" = 1 ]; then echo \"$p : retiré du menu\"; else echo \"$p : déjà absent du menu\"; fi\n" +
            "done\n";
        return BackupPreamble(backup, restore) + SettingsRollback + "\n" + mutate +
            "finished=1\nprintf 'RESURECTPHONE_BACKUP=%s\\n' \"$backup\"\n";
    }

    private static async Task<string> DownloadCatalogPackageAsync(N9CatalogPackage package, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ResurectPhone", "N9", "Downloads");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, package.Package + "-" + Regex.Replace(package.Version, "[^A-Za-z0-9.+-]", "_") + "-armel.deb");
        if (File.Exists(path) && new FileInfo(path).Length == package.Size &&
            Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path, cancellationToken))) == package.Sha256)
            return path;
        var bytes = await CatalogClient.GetByteArrayAsync(package.Url, cancellationToken);
        if (bytes.LongLength != package.Size || Convert.ToHexString(SHA256.HashData(bytes)) != package.Sha256)
            throw new InvalidDataException("Le paquet " + package.Package + " a changé depuis sa vérification. Installation interrompue.");
        await File.WriteAllBytesAsync(path, bytes, cancellationToken);
        return path;
    }
}
