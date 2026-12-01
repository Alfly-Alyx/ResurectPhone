using System.Collections.ObjectModel;
using ResurectPhone.App.Presentation.Android;
using ResurectPhone.App.Presentation.N9;
using ResurectPhone.App.Presentation.WindowsPhone;
using ResurectPhone.Core.Android;
using ResurectPhone.Core.Discovery;
using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation;

public enum PhoneFamily
{
    None,
    NokiaN9,
    Android,
    WindowsPhone
}

/// <summary>An entry of the navigation pane: a screen, or a small section title.</summary>
public sealed class NavItem
{
    private readonly Func<PageViewModel>? _factory;
    private PageViewModel? _page;

    public NavItem(string title, string glyph, Func<PageViewModel> factory)
    {
        Title = title;
        Glyph = glyph;
        _factory = factory;
    }

    private NavItem(string title)
    {
        Title = title;
        Glyph = string.Empty;
        IsHeader = true;
    }

    public static NavItem Header(string title) => new(title);

    public string Title { get; }
    public string Glyph { get; }
    public bool IsHeader { get; }
    public PageViewModel Page => _page ??= _factory!();
}

public sealed class HomePageViewModel(ShellViewModel shell) : PageViewModel(
    "Bienvenue dans ResurectPhone", "Quel téléphone voulez-vous remettre en service ?")
{
    public N9Session N9 => shell.N9;

    public RelayCommand OpenN9Command { get; } = new(() => shell.OpenFamily(PhoneFamily.NokiaN9));
    public RelayCommand OpenAndroidCommand { get; } = new(() => shell.OpenFamily(PhoneFamily.Android));
    public RelayCommand OpenWindowsPhoneCommand { get; } = new(() => shell.OpenFamily(PhoneFamily.WindowsPhone));
}

/// <summary>
/// The main window: one screen at a time, chosen in a short navigation pane. Each phone family
/// shows only its own screens. Every function is visible: there is no separate expert mode.
/// The window always opens on the home screen, even when a phone is plugged in.
/// </summary>
public sealed class ShellViewModel : ObservableObject
{
    private readonly NavItem _home;
    private readonly NavItem _journal;
    private readonly IReadOnlyList<NavItem> _n9Items;
    private readonly IReadOnlyList<NavItem> _androidItems;
    private readonly IReadOnlyList<NavItem> _windowsPhoneItems;
    private readonly N9ApplicationsPageViewModel _n9Applications;
    private readonly Dictionary<string, NavItem> _n9FunctionItems = [];
    private PhoneFamily _family;
    private NavItem? _selectedItem;
    private PageViewModel _currentPage;

    public ShellViewModel(
        IPhoneDiscoveryService discovery,
        N9Session n9,
        IUserPrompts prompts,
        ActivityJournal journal,
        IAndroidTaskManagerService android,
        IAndroidTaskManagerInteraction androidInteraction)
    {
        N9 = n9;
        Journal = journal;
        _home = new NavItem("Accueil", "", () => new HomePageViewModel(this));
        _journal = new NavItem("Journal", "", () => new JournalPageViewModel(journal, prompts));

        NavItem Function(N9Function function)
        {
            var item = new NavItem(function.Title, function.Glyph,
                () => new N9FunctionPageViewModel(function, n9, prompts, journal));
            _n9FunctionItems[function.Id] = item;
            return item;
        }

        _n9Applications = new N9ApplicationsPageViewModel(n9, prompts, journal);
        _n9Items =
        [
            new NavItem("Brancher le téléphone", "", () => new N9ConnectPageViewModel(n9, prompts, journal, Flash)),
            new NavItem("État du téléphone", "", () => new N9StatusPageViewModel(n9, prompts, journal, OpenN9Function)),
            new NavItem("Remise en service complète", "", () => new N9RenewalPageViewModel(n9, prompts, journal)),
            NavItem.Header("Réparer une fonction"),
            new NavItem("Appels et SMS", "", () => new N9CellularPageViewModel(n9, prompts, journal)),
            new NavItem("Date et heure", "", () => new N9TimePageViewModel(n9, prompts, journal)),
            .. N9Functions.Repairs.Select(Function),
            NavItem.Header("Gérer"),
            new NavItem("Applications", "", () => _n9Applications),
            new NavItem("Ajouter ou retirer", "", () => new N9AddAppsPageViewModel(n9, prompts, journal)),
            new NavItem("Réseaux Wi-Fi", "", () => new N9WifiPageViewModel(n9, prompts, journal)),
            new NavItem("Accès et sécurité", "", () => new N9AccessPageViewModel(n9, prompts, journal)),
            new NavItem("Revenir en arrière", "", () => new N9UndoPageViewModel(n9, prompts, journal)),
            NavItem.Header("Système"),
            new NavItem("Noyaux", "", () => new N9SystemImagesPageViewModel("Noyau", n9, prompts, journal, Flash)),
            new NavItem("ROM", "\uE7F8", () => new N9SystemImagesPageViewModel("ROM", n9, prompts, journal, Flash)),
            .. N9Functions.SystemFunctions.Select(Function)
        ];
        _androidItems =
        [
            new NavItem("Gestionnaire des tâches", "", () => new AndroidTaskManagerPageViewModel(android, androidInteraction, journal))
        ];
        _windowsPhoneItems =
        [
            new NavItem("Windows Phone", "", () => new WindowsPhonePageViewModel(discovery))
        ];

        _currentPage = _home.Page;
        _selectedItem = _home;
        RebuildNavigation();
        // Detection never changes the screen: the home screen shows that a N9 is plugged in.
        n9.N9Detected += (_, _) =>
            journal.Add(StatusTone.Neutral, "Nokia N9 détecté sur le câble USB", "Lecture seule : rien n’a été modifié.");
    }

    public N9Session N9 { get; }
    public ActivityJournal Journal { get; }

    /// <summary>Nokia flasher for the ROM and kernel screens; absent in tests.</summary>
    public IN9FlashService? Flash { get; init; }

    /// <summary>False with the « --sans-detection » option: nothing is read from a phone until the user asks.</summary>
    public bool AutomaticDetection { get; init; } = true;
    public ObservableCollection<NavItem> NavItems { get; } = [];

    public PhoneFamily Family
    {
        get => _family;
        private set
        {
            if (SetField(ref _family, value))
            {
                OnPropertyChanged(nameof(IsN9Family));
                OnPropertyChanged(nameof(FamilyTitle));
                OnPropertyChanged(nameof(HasFamily));
            }
        }
    }

    public bool HasFamily => Family != PhoneFamily.None;
    public bool IsN9Family => Family == PhoneFamily.NokiaN9;

    public string FamilyTitle => Family switch
    {
        PhoneFamily.NokiaN9 => "Nokia N9",
        PhoneFamily.Android => "Android",
        PhoneFamily.WindowsPhone => "Windows Phone",
        _ => string.Empty
    };

    public NavItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (value is null || value.IsHeader || ReferenceEquals(value, _selectedItem))
                return;
            _selectedItem = value;
            OnPropertyChanged();
            if (ReferenceEquals(value, _home))
                Family = PhoneFamily.None;
            ShowPage(value.Page);
            if (ReferenceEquals(value, _home))
                RebuildNavigation();
        }
    }

    public PageViewModel CurrentPage
    {
        get => _currentPage;
        private set => SetField(ref _currentPage, value);
    }

    public void OpenFamily(PhoneFamily family)
    {
        Family = family;
        RebuildNavigation();
        var first = family switch
        {
            PhoneFamily.NokiaN9 => _n9Items[N9.IsReady ? 1 : 0],
            PhoneFamily.Android => _androidItems[0],
            PhoneFamily.WindowsPhone => _windowsPhoneItems[0],
            _ => _home
        };
        _selectedItem = null;
        SelectedItem = first;
    }

    /// <summary>Called by the window timer. Detection only reads (rule 1).</summary>
    public Task AutoDiscoverAsync() =>
        Family is PhoneFamily.None or PhoneFamily.NokiaN9 ? N9.AutoDiscoverN9Async() : Task.CompletedTask;

    public void Shutdown() => CurrentPage.OnHidden();

    private void OpenN9Function(N9Function function)
    {
        if (_n9FunctionItems.TryGetValue(function.Id, out var item))
            SelectedItem = item;
    }

    private async void ShowPage(PageViewModel page)
    {
        if (!ReferenceEquals(CurrentPage, page))
            CurrentPage.OnHidden();
        CurrentPage = page;
        try
        {
            await page.OnShownAsync();
        }
        catch (Exception exception)
        {
            Journal.Add(StatusTone.Critical, page.Title + " : erreur à l’ouverture", exception.Message);
        }
    }

    private void RebuildNavigation()
    {
        var items = new List<NavItem> { _home };
        var family = Family switch
        {
            PhoneFamily.NokiaN9 => _n9Items,
            PhoneFamily.Android => _androidItems,
            PhoneFamily.WindowsPhone => _windowsPhoneItems,
            _ => []
        };
        items.AddRange(family);
        items.Add(_journal);

        var selected = _selectedItem;
        NavItems.Clear();
        foreach (var item in items)
            NavItems.Add(item);
        _selectedItem = selected is not null && items.Contains(selected) ? selected : _home;
        OnPropertyChanged(nameof(SelectedItem));
    }
}
