using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

public enum ImageUse
{
    /// <summary>What the phone runs today.</summary>
    Current,
    /// <summary>ResurectPhone can install it.</summary>
    Installable,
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
        ImageUse.Installable => "Installable",
        ImageUse.Information => "Information seulement",
        _ => "Autre système"
    };

    public StatusTone UseTone => Use switch
    {
        ImageUse.Current => StatusTone.Success,
        ImageUse.Installable => StatusTone.Working,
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
            "Ne rend pas le téléphone à jour en sécurité (correctifs de 2013). Son installation réinstalle tout le système et fait passer le N9 en mode ouvert ; comptes et contenus protégés peuvent être perdus. Pas encore essayée sur un N9 par ResurectPhone.",
            ImageUse.Installable, "Archive communautaire archive.org/n9-drivers-fw, sources harmattan/kernel-plus-harmattan", "2.6.32.61"),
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
            "Réinstaller la ROM efface applications et réglages (MyDocs est conservé). Pas encore essayé sur un N9 par ResurectPhone.",
            ImageUse.Installable, "Nokia, archive.org/n9-drivers-fw (empreinte SHA-1 vérifiée)", "DFL61_HARMATTAN_40.2012.21-3_PR_005"),
        new("ROM", "Harmattan PR1.3, autres variantes", "DFL61_HARMATTAN_40.2012.21-3_PR_0xx", "2012",
            "N9 RM-696 d’autres régions",
            "Même version du système ; seuls changent les langues, les applications d’opérateur et les réglages régionaux.",
            "Doit correspondre au code régional du téléphone. Non validées par ResurectPhone.",
            ImageUse.Information, "Table des variantes PR1.3 (archive.org/n9-drivers-fw)")
    ];

    private readonly string _kind;
    private readonly IN9FlashService? _flash;
    private IReadOnlyList<string> _checks = [];

    /// <param name="kind">"Noyau" or "ROM": each has its own screen.</param>
    public N9SystemImagesPageViewModel(string kind, N9Session session, IUserPrompts prompts, ActivityJournal journal, IN9FlashService? flash = null)
        : base(kind == "ROM" ? "ROM (système complet)" : "Noyaux", string.Empty, session, prompts, journal)
    {
        _kind = kind;
        _flash = flash;
        FactoryCommand = new AsyncRelayCommand(() => FlashAsync(N9FlashPlan.FactoryRom), () => _flash is not null && !IsBusy);
        KernelPlusCommand = new AsyncRelayCommand(() => FlashAsync(N9FlashPlan.KernelPlus), () => _flash is not null && !IsBusy);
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
    public bool IsRom => !IsKernel;
    public bool CanFlash => _flash is not null;
    public AsyncRelayCommand FactoryCommand { get; }
    public AsyncRelayCommand KernelPlusCommand { get; }

    /// <summary>Result of the last checks before flashing, one line each.</summary>
    public IReadOnlyList<string> Checks
    {
        get => _checks;
        private set
        {
            _checks = value;
            OnPropertyChanged();
        }
    }

    protected override void RaiseCommandStates()
    {
        FactoryCommand.RaiseCanExecuteChanged();
        KernelPlusCommand.RaiseCanExecuteChanged();
    }

    private async Task FlashAsync(N9FlashPlan plan)
    {
        if (_flash is not { } flash)
            return;
        int? battery = null;
        if (Session.Maintenance is IN9BatteryService batteries)
        {
            try { battery = await batteries.ReadBatteryPercentAsync(); }
            catch (Exception exception) when (exception is not OperationCanceledException) { battery = null; }
        }
        N9FlashReadiness? readiness = null;
        await RunAsync("Vérification des fichiers et de la batterie…", async () => readiness = await flash.CheckAsync(plan, battery));
        if (readiness is null)
            return;
        Checks = readiness.Checks.Select(check => (check.Passed ? "✓ " : "✗ ") + check.Check + " — " + check.Detail).ToArray();
        if (!readiness.Ready)
        {
            ShowMessage("Le flashage n’est pas possible pour l’instant : voir les vérifications ci-dessous.", StatusTone.Attention);
            return;
        }

        var summary = plan == N9FlashPlan.FactoryRom
            ? new ChangeSummary(
                "Réinstaller le système d’usine",
                "Le N9 est remis dans l’état de sa sortie d’usine Nokia (PR1.3), avec son noyau d’origine.",
                ["Le système complet est réécrit : applications installées et réglages hors /home sont effacés.",
                 "Le mode développeur, l’accès USB de ResurectPhone et les réparations (Internet, boutique, GPS…) disparaissent.",
                 "Photos, musique et documents (MyDocs) sont conservés.",
                 "Si le N9 était en mode ouvert (kernel-plus), il revient en mode normal."],
                ChangeRisk.High,
                "Si le téléphone s’éteint ou est débranché pendant l’écriture, il ne démarre plus tant qu’on ne recommence pas. Gardez le câble branché.",
                "Après le redémarrage : « Brancher le téléphone » pour remettre le mode développeur, puis « Remise en service complète ».",
                "Réinstaller",
                DoubleConfirmation: "J’ai compris que les applications et réglages du N9 seront effacés.")
            : new ChangeSummary(
                "Installer kernel-plus",
                "Le système Nokia est réinstallé, puis le noyau kernel-plus 2.6.32.61 est écrit à la place du noyau Nokia.",
                ["Le système complet est réécrit : applications installées et réglages hors /home sont effacés.",
                 "Le noyau kernel-plus remplace celui de Nokia : le N9 passe en « mode ouvert » et affiche un avertissement au démarrage.",
                 "Le mode développeur, l’accès USB de ResurectPhone et les réparations disparaissent.",
                 "Photos, musique et documents (MyDocs) sont conservés."],
                ChangeRisk.High,
                "Les données protégées par Aegis (comptes, contenus protégés) peuvent devenir inaccessibles. Si le téléphone s’éteint ou est débranché pendant l’écriture, il ne démarre plus tant qu’on ne recommence pas. Les modules de kernel-plus seront à installer après le redémarrage.",
                "« Revenir au noyau Nokia » réinstalle le système d’usine et le noyau d’origine.",
                "Installer kernel-plus",
                DoubleConfirmation: "J’ai compris que les applications et réglages du N9 seront effacés et que le N9 passera en mode ouvert.");
        if (!Prompts.ConfirmChange(summary))
            return;

        var progress = new Progress<N9OperationProgress>(step => ShowMessage(step.Message, StatusTone.Working));
        using var suspension = Session.SuspendDiscovery();
        await RunAsync("Préparez le N9 : il va falloir l’éteindre, puis le brancher.", async () =>
        {
            var report = await flash.FlashAsync(plan, progress);
            ReportChange(report.Summary, report.Detail);
            ShowMessage(report.Summary + ". Le N9 redémarre : remettez ensuite le mode développeur (« Brancher le téléphone »).", StatusTone.Success);
        });
    }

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
                ? "Votre N9 a le noyau d’origine de Nokia. Le changer n’est pas nécessaire pour le remettre en service. kernel-plus est la seule option installable pour Harmattan : son installation réinstalle aussi tout le système."
                : "Votre N9 a déjà le système final de Nokia (PR1.3). Aucune mise à jour n’existe : réinstaller la ROM sert à réparer un système abîmé ou à quitter kernel-plus.";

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
