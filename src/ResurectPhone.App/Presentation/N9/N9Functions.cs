namespace ResurectPhone.App.Presentation.N9;

public enum N9FunctionKind
{
    /// <summary>Diagnose, then one action run by <c>ExecuteActionAsync</c>.</summary>
    Standard,
    /// <summary>Choice between MeeShop and Warehouse.</summary>
    Store,
    /// <summary>Kernel preparation (download, backup, copy; no flashing).</summary>
    Kernel,
    /// <summary>Nine groups of developer tools, one chosen at a time.</summary>
    DeveloperTools
}

public sealed record N9AppShortcut(string Label, string ApplicationId);

/// <summary>
/// A repair function, described for a non-expert: the problem it solves, what changes on the
/// phone, the risk, the way back and what was really tried on a N9.
/// </summary>
public sealed record N9Function(
    string Id,
    string Title,
    string Problem,
    string Description,
    string ActionLabel,
    IReadOnlyList<string> Changes,
    ChangeRisk Risk,
    string RiskText,
    string Rollback,
    string Tested,
    string Glyph,
    N9FunctionKind Kind = N9FunctionKind.Standard,
    bool IsExpert = false,
    IReadOnlyList<N9AppShortcut>? Shortcuts = null,
    /// <summary>Feature ids whose saved settings this screen can restore.</summary>
    IReadOnlyList<string>? BackupFeatureIds = null)
{
    public ChangeSummary ToChangeSummary(string? confirmLabel = null, IReadOnlyList<string>? extraChanges = null) => new(
        Title,
        Description,
        extraChanges is null ? Changes : [.. Changes, .. extraChanges],
        Risk,
        RiskText,
        Rollback,
        confirmLabel ?? ActionLabel);
}

public static class N9Functions
{
    public static N9Function Internet { get; } = new(
        "n9.internet",
        "Internet et sites sécurisés",
        "Le navigateur et les applications n’ouvrent plus les sites en https.",
        "Ajoute au N9 le chiffrement TLS 1.2 et des certificats à jour, puis vérifie qu’une connexion sécurisée fonctionne.",
        "Installer le correctif Internet",
        [
            "16 paquets du correctif communautaire TLS 1.2 (WunderWungiel 0.0.2) sont installés à la place des bibliothèques réseau de Nokia.",
            "Les certificats de sécurité sont mis à jour.",
            "L’heure du téléphone est corrigée si elle est fausse."
        ],
        ChangeRisk.Moderate,
        "Le système réseau du téléphone est modifié. Les fichiers sont téléchargés et vérifiés sur le PC avant l’installation.",
        "Les paquets Nokia d’origine sont conservés sur le PC. « Revenir en arrière » les réinstalle.",
        "Installation, vérification et retour arrière réussis sur un N9 le 26/09/2026. La navigation sur des sites réels n’a pas été essayée.",
        "",
        Shortcuts: [new("Ouvrir le navigateur", "browser")],
        BackupFeatureIds: ["n9.internet"]);

    public static N9Function Repositories { get; } = new(
        "n9.repositories",
        "Sources de téléchargement",
        "Le N9 ne trouve plus ses mises à jour ni ses applications : les serveurs de Nokia ont fermé.",
        "Remplace les adresses de téléchargement disparues par des miroirs vérifiés, puis actualise la liste des applications disponibles.",
        "Réparer les sources",
        [
            "Les adresses des sources de téléchargement du N9 sont remplacées par des miroirs vérifiés.",
            "Les anciennes adresses connues de N9 RepoMirror sont désactivées.",
            "La liste des applications disponibles est actualisée par le câble USB."
        ],
        ChangeRisk.Low,
        "Aucune application n’est installée ni mise à jour par cette étape.",
        "Les fichiers de sources sont sauvegardés sur le téléphone. « Revenir en arrière » les remet.",
        "Application, restauration et réapplication réussies sur un N9 le 26/09/2026.",
        "",
        BackupFeatureIds: ["n9.repositories"]);

    public static N9Function Dependencies { get; } = new(
        "n9.dependencies",
        "Applications Nokia bloquantes",
        "Les installations échouent à cause d’applications Nokia incomplètes (Facebook, Twitter…).",
        "Réinstalle les versions Nokia compatibles des applications qui bloquent les installations.",
        "Réparer",
        [
            "Les applications Nokia manquantes sont réinstallées dans leur version d’origine (par exemple facebookqml et twitter-qml)."
        ],
        ChangeRisk.Low,
        "Seules des versions Nokia d’origine sont installées. Les services Facebook et Twitter ne reviennent pas.",
        "Les paquets ajoutés peuvent être retirés depuis « Applications ».",
        "Réparation réussie sur un N9 PR1.3 variante 005 le 26/09/2026. Limitée aux versions Nokia reconnues.",
        "");

    public static N9Function Store { get; } = new(
        "n9.alternative-stores",
        "Boutique d’applications",
        "Le Nokia Store a fermé : il n’est plus possible d’installer des applications depuis le téléphone.",
        "Installe une boutique communautaire qui donne accès aux applications OpenRepos. Les sources de téléchargement et les applications Nokia bloquantes sont réparées d’abord si besoin.",
        "Installer la boutique",
        [
            "La boutique choisie est téléchargée par le PC, vérifiée, puis installée sur le N9.",
            "Les sources de téléchargement sont réparées si nécessaire.",
            "Les applications Nokia bloquantes sont réparées si nécessaire."
        ],
        ChangeRisk.Low,
        "Une application est ajoutée. Warehouse installe aussi le correctif Internet.",
        "La boutique se retire depuis « Applications ». Les sources se restaurent depuis « Revenir en arrière ».",
        "MeeShop GUI 0.8 et Warehouse 0.1.9 installés et lancés sur un N9 le 26/09/2026. L’installation d’une application depuis la boutique n’a pas été essayée.",
        "",
        N9FunctionKind.Store,
        Shortcuts: [new("Ouvrir la boutique", "store")],
        BackupFeatureIds: ["n9.repositories", "n9.internet"]);

    public static N9Function Gps { get; } = new(
        "n9.gps",
        "GPS, Cartes et Drive",
        "La localisation est très lente et Cartes ou Drive réclament un compte Nokia qui n’existe plus.",
        "Utilise un serveur d’assistance GPS en service et supprime les demandes de compte Nokia dans Cartes et Drive.",
        "Réparer GPS et Cartes",
        [
            "Le serveur d’assistance GPS supl.nokia.com est remplacé par supl.google.com.",
            "Les demandes de connexion au compte Nokia sont désactivées dans Cartes et Drive."
        ],
        ChangeRisk.Low,
        "Seuls trois fichiers de réglages sont modifiés. Aucun compte personnel n’est supprimé.",
        "Les réglages sont sauvegardés sur le téléphone. « Revenir en arrière » les remet à l’identique.",
        "Application, restauration et réapplication réussies sur un N9 le 26/09/2026. Une position GPS en extérieur n’a pas été essayée.",
        "",
        Shortcuts: [new("Ouvrir Cartes", "maps"), new("Ouvrir Drive", "drive")],
        BackupFeatureIds: ["n9.gps", "n9.account"]);

    public static N9Function Account { get; } = new(
        "n9.account",
        "Demandes du compte Nokia",
        "Cartes et Drive demandent sans cesse de se connecter au compte Nokia.",
        "Désactive uniquement ces demandes dans Cartes et Drive. « GPS, Cartes et Drive » le fait déjà.",
        "Supprimer les demandes",
        [
            "Les demandes de connexion au compte Nokia sont désactivées dans Cartes et Drive."
        ],
        ChangeRisk.Low,
        "Deux fichiers de réglages sont modifiés. Aucun compte personnel n’est supprimé.",
        "Les réglages sont sauvegardés sur le téléphone. « Revenir en arrière » les remet à l’identique.",
        "Compris dans l’essai GPS et Cartes du 26/09/2026.",
        "",
        Shortcuts: [new("Ouvrir Cartes", "maps")],
        BackupFeatureIds: ["n9.account", "n9.gps"]);

    public static N9Function Kernel { get; } = new(
        "n9.firmware",
        "Noyau kernel-plus (préparation)",
        "Préparer l’installation d’un noyau amélioré, sans encore l’installer.",
        "Télécharge kernel-plus et la ROM de récupération adaptée à votre N9, sauvegarde le noyau actuel et copie les fichiers dans un dossier du téléphone. Le noyau actif n’est pas changé.",
        "Télécharger, sauvegarder et copier",
        [
            "Environ 1,2 Go sont téléchargés sur le PC (ROM de récupération Nokia et kernel-plus).",
            "Le noyau actuel et ses modules sont sauvegardés sur le PC.",
            "Les fichiers sont copiés dans MyDocs/ResurectPhone/Kernels sur le N9."
        ],
        ChangeRisk.Low,
        "Aucun flashage : le téléphone démarre toujours avec le noyau Nokia.",
        "Il suffit de supprimer le dossier MyDocs/ResurectPhone/Kernels du N9. La sauvegarde du noyau reste sur le PC.",
        "Préparation réussie sur un N9 variante 005 le 26/09/2026. Le flashage n’est pas encore proposé.",
        "",
        N9FunctionKind.Kernel,
        IsExpert: true);

    public static N9Function DeveloperTools { get; } = new(
        "n9.devtools",
        "Outils développeur",
        "Ajouter au N9 des outils d’analyse et de mise au point.",
        "Installe à la demande l’un des neuf ensembles d’outils prévus par Nokia pour le mode développeur.",
        "Installer ces outils",
        [
            "Les paquets de l’ensemble choisi sont installés depuis les sources de téléchargement.",
            "Les sources de téléchargement et les applications Nokia bloquantes sont réparées si nécessaire."
        ],
        ChangeRisk.Low,
        "Seuls des paquets sont ajoutés. Une simulation préalable vérifie qu’aucun composant du système n’est retiré.",
        "Les outils se retirent depuis « Applications ».",
        "Les neuf ensembles ont été installés sur un N9 le 26/09/2026.",
        "",
        N9FunctionKind.DeveloperTools,
        IsExpert: true);

    public static IReadOnlyList<N9Function> Repairs { get; } = [Internet, Store, Gps, Account, Repositories, Dependencies];

    public static IReadOnlyList<N9Function> ExpertFunctions { get; } = [Kernel, DeveloperTools];

    public static IReadOnlyList<(string Id, string Title, string Description)> DeveloperToolGroups { get; } =
    [
        ("n9.devtools.debugging", "Débogage", "GDB et GDB Server, scripts de débogage Maemo."),
        ("n9.devtools.networking", "Réseau", "tcpdump pour analyser le trafic réseau."),
        ("n9.devtools.resources", "Analyse des ressources", "Valgrind, mesure de la mémoire, xrestop."),
        ("n9.devtools.power", "Analyse de l’énergie", "Nokia Energy Profiler et ses greffons."),
        ("n9.devtools.performance", "Performances", "oprofile, htop, xresponse."),
        ("n9.devtools.tracing", "Traçage", "strace, latrace, functracer."),
        ("n9.devtools.test-automation", "Automatisation des tests", "xnee, sp-stress."),
        ("n9.devtools.utilities", "Utilitaires", "wget, nano, x11-utils."),
        ("n9.devtools.logging", "Journalisation", "klogd, sp-timestamp.")
    ];
}
