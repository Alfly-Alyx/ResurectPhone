using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using ResurectPhone.Core.NokiaN9;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace ResurectPhone.Infrastructure.Windows.NokiaN9;

public sealed partial class N9SshConnectionService
{
    public string? SavedAddress => _pairingStore.TryLoad()?.Host;

    internal static bool IsLocalAddress(string address)
    {
        if (!IPAddress.TryParse(address, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var bytes = ip.GetAddressBytes();
        return bytes[0] == 10 || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
            (bytes[0] == 192 && bytes[1] == 168);
    }

    public async Task<N9ConnectionStatus> ConnectAtAddressAsync(string address, string? temporaryPassword = null,
        Func<N9HostKeyIdentity, bool>? approveHostKey = null, bool allowPairing = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(temporaryPassword)) temporaryPassword = null;
        if (!IsLocalAddress(address)) throw new N9ConnectionException("Saisissez l’adresse IPv4 locale affichée par SDK Connectivity.");
        await _maintenanceLock.WaitAsync(cancellationToken);
        try
        {
            var saved = _pairingStore.TryLoad();
            var pairing = saved is null ? null : saved with { Host = address };
            if (pairing is not null && temporaryPassword is null)
            {
                using var known = new SshClient(CreateKeyConnectionInfo(pairing));
                PinHostKey(known, pairing);
                try
                {
                    await ConnectAsync(known, cancellationToken);
                    var status = await ProbeAsync(known, cancellationToken);
                    if (!status.IsHarmattan) throw new N9ConnectionException("Le téléphone n’a pas confirmé Harmattan.");
                    _pairingStore.Save(pairing);
                    return status with { IsPaired = true };
                }
                catch (N9ConnectionException error) when (error.InnerException is SshAuthenticationException)
                {
                    // Reading never re-pairs: installing a new key is a change on the phone.
                    if (!allowPairing)
                        throw new N9AuthenticationRequiredException(
                            "Le N9 a refusé la clé de ce PC. Cliquez sur « Connecter le N9 » pour l’appairer de nouveau.", error);
                }
            }
            if (!allowPairing)
                throw new N9AuthenticationRequiredException(
                    "Ce PC n’est pas encore appairé avec le N9. Cliquez sur « Connecter le N9 » pour l’autoriser.");
            var auth = temporaryPassword is null ? (AuthenticationMethod)new NoneAuthenticationMethod(DefaultUserName)
                : new PasswordAuthenticationMethod(DefaultUserName, temporaryPassword);
            using var client = new SshClient(new ConnectionInfo(address, DefaultPort, DefaultUserName, auth)
            { Timeout = ConnectionTimeout, RetryAttempts = 1, Encoding = Encoding.UTF8 });
            N9HostKeyIdentity? accepted = null;
            client.HostKeyReceived += (_, args) =>
            {
                var identity = ToIdentity(args);
                args.CanTrust = pairing is not null
                    ? identity.Algorithm == pairing.HostKeyName && identity.Sha256Fingerprint == pairing.HostKeySha256
                    : approveHostKey?.Invoke(identity) == true;
                if (args.CanTrust) accepted = identity;
            };
            try { await ConnectAsync(client, cancellationToken); }
            catch (N9ConnectionException error) when (error.InnerException is SshAuthenticationException)
            { throw new N9AuthenticationRequiredException("Saisissez une fois le mot de passe actuel de SDK Connectivity pour enregistrer ce PC.", error); }
            var probe = await ProbeAsync(client, cancellationToken);
            if (!probe.IsHarmattan || accepted is null) throw new N9ConnectionException("L’identité du N9 n’a pas été confirmée.");
            return await CompletePairingAsync(client, accepted, probe, cancellationToken);
        }
        finally { _maintenanceLock.Release(); }
    }

    public async Task<N9MaintenanceReport> SetUsbPasswordlessAsync(bool enabled, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await WithMaintenanceClientAsync((client, pairing) => WithAdministratorAsync(client, administratorPassword, async password =>
            {
                using var resource = typeof(N9SshConnectionService).Assembly.GetManifestResourceStream("ResurectPhone.N9SdkSetup")!;
                using var reader = new StreamReader(resource);
                var script = "set -- " + (enabled ? "usb" : "disable") + "\n" + await reader.ReadToEndAsync(cancellationToken);
                if (enabled)
                    await ReleasePackageManagerAsync(client, password, cancellationToken);
                var result = await RunMaintenanceScriptAsync(client, script, password, cancellationToken);
                RequireSuccess(result, enabled
                    ? "L’activation de l’accès USB sans mot de passe a échoué."
                    : "La désactivation de l’accès sans mot de passe a échoué.");
                var marker = enabled ? "RESURECTPHONE_USB_READY" : "RESURECTPHONE_USB_DISABLED";
                var match = Regex.Match(result.Output, @"(?m)^RESURECTPHONE_BACKUP=(/var/lib/resurectphone/backups/usb-[0-9]+-[0-9]+)\r?$");
                if (!match.Success || !result.Output.Contains(marker, StringComparison.Ordinal))
                    throw new N9ConnectionException("La sauvegarde de l’accès SDK n’a pas été confirmée.");
                var original = match.Groups[1].Value;
                var backup = "/var/lib/resurectphone/maintenance/" + Guid.NewGuid().ToString("N");
                try
                {
                    RequireSuccess(await RunMaintenanceScriptAsync(client, BackupPreamble(backup, "sh " + original + "/restore.sh"), password, cancellationToken),
                        "L’enregistrement du retour arrière a échoué.");
                    await new N9SettingsHistory(pairing.HostKeySha256).SaveAsync("n9.networks", backup,
                        enabled ? "Accès USB sans mot de passe activé" : "Accès sans mot de passe désactivé", cancellationToken);
                    // Administrator operations only run over USB, so this probe uses the USB link.
                    var anonymousAllowed = await CanConnectAnonymouslyAsync(pairing, cancellationToken);
                    if (anonymousAllowed != enabled)
                        throw new N9ConnectionException(enabled
                            ? "La connexion USB sans mot de passe n’a pas été confirmée."
                            : "Le N9 accepte encore une connexion sans mot de passe.");
                }
                catch
                {
                    RequireSuccess(await RunMaintenanceScriptAsync(client, "sh " + original + "/restore.sh", password, CancellationToken.None),
                        "La restauration automatique de l’accès SDK a échoué. Sauvegarde : " + original);
                    throw;
                }
                return enabled
                    ? new N9MaintenanceReport("Accès SDK sans mot de passe : USB uniquement",
                        "Un PC branché en USB peut ouvrir une session développeur sans mot de passe. Par Wi-Fi, une clé enregistrée reste nécessaire et aucune opération administrateur n’est possible.", BackupPath: backup)
                    : new N9MaintenanceReport("Accès sans mot de passe désactivé",
                        "Le compte développeur n’accepte plus de mot de passe vide. Les PC déjà appairés gardent leur clé. SDK Connectivity redonnera un mot de passe temporaire à sa prochaine ouverture.", BackupPath: backup);
            }, cancellationToken), cancellationToken);
        }
        finally { if (administratorPassword is not null) Array.Clear(administratorPassword); }
    }
}
