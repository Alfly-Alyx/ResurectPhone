using ResurectPhone.Core.NokiaN9;
using ResurectPhone.Core.Recovery;
using ResurectPhone.Infrastructure.Windows.NokiaN9;

namespace ResurectPhone.App.Presentation;

public interface IN9PairingInteraction
{
    string? RequestTemporaryPassword();
    string? RequestWifiAddress(string? savedAddress);

    char[]? RequestAdministratorPassword();

    byte[] ReadUsbSetupScript();

    void ShowMaintenance(RecoveryFeature feature, IN9MaintenanceService service);

    bool ConfirmHostKey(N9HostKeyIdentity identity);

    bool ConfirmForgetPairing();

    /// <summary>Asks before installing this PC's key on the phone.</summary>
    bool ConfirmPairing();

    /// <summary>Asks before the USB preparation (root script, or copy of the script to the phone).</summary>
    bool ConfirmUsbPreparation(bool phoneIsPaired);

    N9UsbSetupStageResult TryStageUsbSetupScript();

    void ExportUsbSetupScript();
}
