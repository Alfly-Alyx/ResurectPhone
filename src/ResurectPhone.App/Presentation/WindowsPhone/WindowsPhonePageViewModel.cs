using ResurectPhone.Core.Devices;
using ResurectPhone.Core.Discovery;
using ResurectPhone.Core.Recovery;

namespace ResurectPhone.App.Presentation.WindowsPhone;

public sealed record PlannedFeature(string Title, string Description, string Status);

/// <summary>Windows Phone: only the detection exists today. The screen says so plainly (rule 6).</summary>
public sealed class WindowsPhonePageViewModel : PageViewModel
{
    private static readonly IReadOnlySet<PhonePlatform> Platforms =
        new HashSet<PhonePlatform> { PhonePlatform.WindowsPhone, PhonePlatform.Windows10Mobile };

    private readonly IPhoneDiscoveryService _discovery;
    private string _phoneTitle = "Aucun Windows Phone détecté";
    private string _phoneDetail = "Branchez le téléphone en USB et déverrouillez-le, puis cliquez sur « Rechercher ».";
    private StatusTone _tone = StatusTone.Neutral;

    public WindowsPhonePageViewModel(IPhoneDiscoveryService discovery)
        : base("Windows Phone", "ResurectPhone reconnaît aujourd’hui un Windows Phone branché. Les réparations sont en préparation.")
    {
        _discovery = discovery;
        SearchCommand = new AsyncRelayCommand(SearchAsync);
        Planned = RecoveryCatalog.ForPlatforms(Platforms)
            .Where(feature => feature.Id != "device.identity")
            .Select(feature => new PlannedFeature(feature.Title, feature.Description,
                feature.Availability == RecoveryAvailability.Planned ? "Prévu" : "En cours d’étude"))
            .ToArray();
    }

    public AsyncRelayCommand SearchCommand { get; }
    public IReadOnlyList<PlannedFeature> Planned { get; }
    public string PhoneTitle { get => _phoneTitle; private set => SetField(ref _phoneTitle, value); }
    public string PhoneDetail { get => _phoneDetail; private set => SetField(ref _phoneDetail, value); }
    public StatusTone PhoneTone { get => _tone; private set => SetField(ref _tone, value); }

    private async Task SearchAsync()
    {
        PhoneTitle = "Recherche…";
        PhoneTone = StatusTone.Working;
        try
        {
            var phones = await _discovery.DiscoverAsync();
            var phone = phones.FirstOrDefault(candidate => Platforms.Contains(candidate.Platform));
            if (phone is null)
            {
                PhoneTitle = "Aucun Windows Phone détecté";
                PhoneDetail = "Branchez le téléphone en USB et déverrouillez-le, puis réessayez.";
                PhoneTone = StatusTone.Attention;
                return;
            }
            PhoneTitle = phone.DisplayName;
            var detail = string.Join(" · ", new[] { phone.SystemName, phone.SystemVersion, phone.BuildNumber }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
            PhoneDetail = (detail.Length == 0 ? "Téléphone reconnu par Windows." : detail) +
                " L’identification détaillée du modèle reste à développer.";
            PhoneTone = StatusTone.Success;
        }
        catch (Exception)
        {
            PhoneTitle = "Recherche impossible";
            PhoneDetail = "Windows n’a pas permis de consulter les appareils. Rebranchez le téléphone, puis réessayez.";
            PhoneTone = StatusTone.Critical;
        }
    }
}
