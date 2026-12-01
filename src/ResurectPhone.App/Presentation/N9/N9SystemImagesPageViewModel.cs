using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

public enum ImageUse
{
    /// <summary>What the phone runs today.</summary>
    Current,
    /// <summary>ResurectPhone can download, check and prepare it.</summary>
    Prepared,
    /// <summary>Exists, but nothing installable is published or validated.</summary>
    Information,
    /// <summary>Another system, not an update of Harmattan.</summary>
    OtherSystem
}

/// <summary>A kernel or a ROM, described against the one on the phone.</summary>
public sealed record SystemImage(
    string Kind,
    string Name,
    string Version,
    string Date,
    string ForSystem,
    string WhatChanges,
    string Caution,
    ImageUse Use,
    string Source,
    /// <summary>Matches the phone when its kernel version or build starts with this text.</summary>
    string? MatchesPhone = null)
{
    public string UseText => Use switch
    {
        ImageUse.Current => "Votre version d’origine",
        ImageUse.Prepared => "Préparation disponible",
        ImageUse.Information => "Information seulement",
        _ => "Autre système"
    };

    public StatusTone UseTone => Use switch
    {
        ImageUse.Current => StatusTone.Success,
        ImageUse.Prepared => StatusTone.Working,
        ImageUse.Information => StatusTone.Neutral,
        _ => StatusTone.Attention
    };
}

public sealed record SystemImageRow(SystemImage Image, bool IsOnPhone)
{
    public string Kind => Image.Kind;
    public string Name => Image.Name;
    public string Version => Image.Version;
    public string Date => Image.Date;
    public string ForSystem => Image.ForSystem;
    public string WhatChanges => Image.WhatChanges;
    public string Caution => Image.Caution;
    public string Source => Image.Source;
    public string UseText => IsOnPhone ? "Installé sur votre N9" : Image.UseText;
    public StatusTone UseTone => IsOnPhone ? StatusTone.Success : Image.UseTone;
}

/// <summary>"Noyaux et ROM": what exists for the N9, compared with what the phone runs. Reading only.</summary>
public sealed class N9SystemImagesPageViewModel : N9PageViewModel
{
    public static IReadOnlyList<SystemImage> Catalogue { get; } =
    [
        new("Noyau", "Noyau Nokia Harmattan", "2.6.32.54-dfl61-20121301", "2012",
            "Harmattan PR1.3 (N9 RM-696)",
            "Le noyau livré par Nokia avec PR1.3. Référence de comparaison.",
            "Aucune : c’est celui d’origine. ResurectPhone le sauvegarde avant toute préparation.",
            ImageUse.Current, "Nokia", "2.6.32.54"),
        new("Noyau", "kernel-plus", "2.6.32.61 (archive 20131128)", "novembre 2013",
            "Harmattan PR1.3 (N9 RM-696)",
            "Même famille que le noyau Nokia, avec les correctifs 2.6.32.55 à 2.6.32.61. Ajoute la lecture de supports exFAT et NTFS, NFS et le partage de connexion (NAT). Livré avec 99 modules.",
            "Ne rend pas le téléphone à jour en sécurité (correctifs de 2013). Peut contourner des contrôles Aegis et demander de reconfigurer les comptes. Pas encore installé ni démarré sur un N9 par ResurectPhone : seule la préparation est proposée.",
            ImageUse.Prepared, "Archive communautaire archive.org/n9-drivers-fw, sources harmattan/kernel-plus-harmattan", "2.6.32.61"),
        new("Noyau", "kernel-plus r7 (hurrian)", "2.6.32.61", "avril 2014",
            "Harmattan PR1.3 (configuration RM-696)",
            "Suite des sources kernel-plus avec une configuration propre au N9.",
            "Sources seulement : aucune image installable publiée.",
            ImageUse.Information, "github.com/hurrian/kernel-plus-harmattan"),
        new("Noyau", "Noyau Nemo / Mer", "3.5.3", "2016",
            "Nemo Mobile (pas Harmattan)",
            "Noyau plus récent, prévu pour un autre système.",
            "Non validé avec Harmattan PR1.3 : risque de téléphone qui ne démarre plus.",
            ImageUse.OtherSystem, "github.com/nemomobile/kernel-adaptation-n950-n9"),
        new("Noyau", "Noyau postmarketOS", "4.17-rc4", "2018 (archivé)",
            "postmarketOS (pas Harmattan)",
            "Linux récent, avec un autre système complet.",
            "Port archivé, non distribué comme mise à jour. Remplace Harmattan.",
            ImageUse.OtherSystem, "postmarketOS, device/archived/linux-nokia-n9"),
        new("Noyau", "Noyau Nitdroid", "2.6.35.9", "2011",
            "Android (Nitdroid)",
            "Noyau d’un port Android pour le N9.",
            "Pour Android, pas pour Harmattan.",
            ImageUse.OtherSystem, "github.com/Nitdroid-Reborn/kernel-n9"),
        new("ROM", "Harmattan PR1.3, variante 005", "DFL61_HARMATTAN_40.2012.21-3_PR_005", "2012",
            "N9 RM-696 dont le code régional correspond à la variante 005",
            "Système Nokia complet, version finale. ResurectPhone télécharge et vérifie cette ROM de récupération (1,2 Go) pour pouvoir réinstaller le système d’origine.",
            "Le flashage n’est pas encore proposé. Un flashage complet efface les données du téléphone.",
            ImageUse.Prepared, "Nokia, archive.org/n9-drivers-fw (empreinte SHA-1 vérifiée)", "DFL61_HARMATTAN_40.2012.21-3_PR_005"),
        new("ROM", "Harmattan PR1.3, autres variantes", "DFL61_HARMATTAN_40.2012.21-3_PR_0xx", "2012",
            "N9 RM-696 d’autres régions",
            "Même version du système ; seuls changent les langues, les applications d’opérateur et les réglages régionaux.",
            "Doit correspondre au code régional du téléphone. Non validées par ResurectPhone.",
            ImageUse.Information, "Table des variantes PR1.3 (archive.org/n9-drivers-fw)")
    ];

    private readonly string _kind;

    /// <param name="kind">"Noyau" or "ROM": each has its own screen.</param>
    public N9SystemImagesPageViewModel(string kind, N9Session session, IUserPrompts prompts, ActivityJournal journal)
        : base(kind == "ROM" ? "ROM (système complet)" : "Noyaux", string.Empty, session, prompts, journal)
    {
        _kind = kind;
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(N9Session.Device))
            {
                OnPropertyChanged(nameof(Images));
                OnPropertyChanged(nameof(PhoneSummary));
                OnPropertyChanged(nameof(Advice));
            }
        };
    }

    public bool IsKernel => _kind == "Noyau";

    /// <summary>What a kernel, or a ROM, is, in two sentences.</summary>
    public string Explanation => IsKernel
        ? "Le noyau est le cœur du système : il fait marcher le matériel (écran, radio, stockage). En changer peut ajouter des pilotes ; un noyau incompatible empêche le téléphone de démarrer, d’où l’essai sans installation avant toute installation."
        : "La ROM est le système complet : noyau, applications et réglages. La réinstaller remet le téléphone à neuf et efface ses données. Elle doit correspondre au modèle et au code régional du téléphone.";

    /// <summary>The answer to « should I change something? », for this phone.</summary>
    public string Advice => Session.Device is not { } device
        ? string.Empty
        : device.SystemBuild != "DFL61_HARMATTAN_40.2012.21-3_PR_005" || !device.KernelVersion.StartsWith("2.6.32.54", StringComparison.Ordinal)
            ? "Votre N9 n’a pas la combinaison testée (PR1.3 variante 005, noyau 2.6.32.54) : ResurectPhone ne propose rien pour lui."
            : IsKernel
                ? "Votre N9 a le noyau d’origine de Nokia. Le changer n’est pas nécessaire pour le remettre en service. kernel-plus est la seule option prévue pour Harmattan."
                : "Votre N9 a déjà le système final de Nokia (PR1.3). Aucune mise à jour n’existe : réinstaller la ROM ne sert qu’à réparer un système abîmé.";

    public string PhoneSummary => Session.Device is { } device
        ? IsKernel ? $"Noyau de votre N9 : {device.KernelVersion}" : $"Système de votre N9 : {device.SystemBuild} (code régional {device.SalesCode})"
        : "Branchez le N9 pour comparer avec votre téléphone.";

    public IReadOnlyList<SystemImageRow> Images => Rows(_kind);

    private IReadOnlyList<SystemImageRow> Rows(string kind)
    {
        var device = Session.Device;
        bool OnPhone(SystemImage image) => device is not null && image.MatchesPhone is { } prefix &&
            ((kind == "Noyau" && device.KernelVersion.StartsWith(prefix, StringComparison.Ordinal)) ||
             (kind == "ROM" && device.SystemBuild == prefix));
        return Catalogue.Where(image => image.Kind == kind).Select(image => new SystemImageRow(image, OnPhone(image))).ToArray();
    }
}
