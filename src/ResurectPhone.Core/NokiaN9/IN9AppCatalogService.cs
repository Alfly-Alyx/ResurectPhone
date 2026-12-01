namespace ResurectPhone.Core.NokiaN9;

/// <summary>A package downloaded by the PC, checked against its size and SHA-256 before install.</summary>
public sealed record N9CatalogPackage(string Package, string Version, string Url, long Size, string Sha256);

/// <summary>An application that ResurectPhone can install, with every package it needs, in order.</summary>
public sealed record N9CatalogApp(
    string Id,
    string Name,
    string Kind,
    string Description,
    IReadOnlyList<N9CatalogPackage> Packages,
    string Source,
    string Limits,
    /// <summary>APT source added by the package and pointing to a dead server; removed after install.</summary>
    string? DeadSourceListToRemove = null)
{
    public string MainPackage => Packages[^1].Package;
}

/// <summary>A Nokia application whose online service has closed.</summary>
public sealed record N9DeadServiceApp(string Package, string Name, string Service);

/// <summary>State of a package on the phone: absent, installed and shown in the menu, or installed but hidden.</summary>
public sealed record N9PackageState(string Package, string? Version, bool HasLauncherEntry)
{
    public bool IsInstalled => Version is not null;
}

public static class N9AppCatalog
{
    private static readonly N9CatalogPackage PhoneMe = new(
        "cvm", "meego-mr2.b168+svn20547-20120818",
        "https://openrepos.net/sites/default/files/packages/2129/cvm_meego-mr2.b168%2Bsvn20547-20120818_armel.deb",
        5221696, "2BB2D20ACE82442A59E02F50760633C929CF35CC9CDC01959B77A841614086A8");

    public static IReadOnlyList<N9CatalogApp> Apps { get; } =
    [
        new("filemanager", "File Manager", "Gestionnaire de fichiers",
            "Parcourir, copier, déplacer, renommer, supprimer et partager les fichiers du téléphone.",
            [new("filemanager", "0.2.10", "https://openrepos.net/sites/default/files/packages/1873/filemanager_0.2.10_armel.deb",
                1701648, "7A1F3CE2AC7708015FF46BA7288A87C7604E28705B355B56758AFAED071A2525")],
            "OpenRepos, Sheerwater File Manager 0.2.10 (paquet d’origine conservé en 2014)",
            "Ancienne application de l’Ovi Store. Son dépôt d’origine a fermé : ResurectPhone retire la source APT qu’elle ajoute.",
            "/etc/apt/sources.list.d/filemanager.list"),
        new("operamini", "Opera Mini 8", "Navigateur Web",
            "Navigateur léger : les pages sont préparées par les serveurs d’Opera, ce qui ouvre des sites récents que le navigateur du N9 refuse.",
            [PhoneMe, new("operamini", "8.0.35626", "https://openrepos.net/sites/default/files/packages/16417/operamini_8.0.35626_armel.deb",
                338720, "8187E6A26C9C6C7C5BFA736F8F97F45845D5AD949135347F9680514A6E6D8496")],
            "OpenRepos : phoneME (machine Java) puis Opera Mini 8.0 empaqueté par WunderWungiel",
            "Application Java : 3D, GPS et lecture multimédia ne sont pas pris en charge par phoneME. Les pages passent par les serveurs d’Opera.")
    ];

    public static IReadOnlyList<N9DeadServiceApp> DeadServiceApps { get; } =
    [
        new("facebookqml", "Facebook", "Service Facebook pour Harmattan fermé"),
        new("twitter-qml", "Twitter", "Service Twitter pour Harmattan fermé"),
        new("ovistoreclient", "Nokia Store", "Boutique Nokia fermée")
    ];
}

public interface IN9AppCatalogService
{
    /// <summary>Reads, without changing anything, which packages are installed and shown in the menu.</summary>
    Task<IReadOnlyList<N9PackageState>> ReadPackageStatesAsync(IEnumerable<string> packages,
        CancellationToken cancellationToken = default);

    /// <summary>Downloads, checks and installs every package of the application, by USB.</summary>
    Task<N9MaintenanceReport> InstallCatalogAppAsync(string appId, IProgress<N9OperationProgress>? progress = null,
        char[]? administratorPassword = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes the menu entries of these applications, with a backup that puts them back.
    /// The packages stay installed, so that APT keeps its dependencies intact.
    /// </summary>
    Task<N9MaintenanceReport> HideApplicationsAsync(IReadOnlyList<string> packages, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default);
}
