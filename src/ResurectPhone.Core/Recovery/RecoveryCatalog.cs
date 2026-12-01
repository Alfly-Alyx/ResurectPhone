using ResurectPhone.Core.Devices;
using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.Core.Recovery;

public static class RecoveryCatalog
{
    private static readonly IReadOnlySet<PhonePlatform> N9 =
        new HashSet<PhonePlatform> { PhonePlatform.MeeGoHarmattan };

    private static readonly IReadOnlySet<PhonePlatform> WindowsPhone =
        new HashSet<PhonePlatform> { PhonePlatform.WindowsPhone, PhonePlatform.Windows10Mobile };

    private static readonly IReadOnlySet<PhonePlatform> Android =
        new HashSet<PhonePlatform> { PhonePlatform.Android };

    public static IReadOnlyList<RecoveryFeature> Features { get; } =
    [
        new(
            "device.identity",
            RecoveryArea.Device,
            "Identifier le téléphone",
            "Lire le modèle, le système, la version, le build et le code produit sans modifier l’appareil.",
            new HashSet<PhonePlatform> { PhonePlatform.Android, PhonePlatform.MeeGoHarmattan, PhonePlatform.WindowsPhone, PhonePlatform.Windows10Mobile },
            RecoveryRisk.ReadOnly,
            RecoveryAvailability.Researching,
            PhoneCapability.ReadIdentity),
        new(
            "android.task-manager",
            RecoveryArea.TaskManager,
            "Gestionnaire des tâches",
            "Suivre en temps réel les processus Android et les ressources réellement accessibles par ADB, sans accès root.",
            Android,
            RecoveryRisk.ReadOnly,
            RecoveryAvailability.Ready,
            PhoneCapability.ReadProcesses),
        new(
            "android.memory-release",
            RecoveryArea.TaskManager,
            "Libérer la mémoire vive",
            "Demander à Android de fermer les applications d’arrière-plan autorisées, puis mesurer la mémoire réellement récupérée.",
            Android,
            RecoveryRisk.ReversibleChange,
            RecoveryAvailability.Ready,
            PhoneCapability.ManageProcesses),
        new(
            "n9.firmware",
            RecoveryArea.Firmware,
            "ROM et noyaux Harmattan",
            "Télécharger kernel-plus et la ROM de récupération adaptée, sauvegarder le noyau actuel et transférer les fichiers dans un dossier dédié.",
            N9,
            RecoveryRisk.FirmwareChange,
            RecoveryAvailability.Researching,
            PhoneCapability.ReadFirmware),
        new(
            "n9.repositories",
            RecoveryArea.StoresAndApplications,
            "Dépôts et mises à jour",
            "Configurer les miroirs Harmattan et SDK vérifiés, puis actualiser leurs index par USB.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.ManageRepositories),
        new(
            "n9.dependencies",
            RecoveryArea.StoresAndApplications,
            "Réparer les dépendances",
            "Rétablir les applications Nokia manquantes dans leurs versions compatibles pour débloquer les installations.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Ready,
            PhoneCapability.InstallPackages),
        new(
            "n9.nokia-store",
            RecoveryArea.StoresAndApplications,
            "Nokia Store d’origine",
            "Installer MeeShop pour retrouver une boutique d’applications, le service Nokia Store d’origine étant fermé.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.InstallPackages),
        new(
            "n9.alternative-stores",
            RecoveryArea.StoresAndApplications,
            "Boutiques alternatives",
            "Choisir MeeShop ou Warehouse : téléchargement par le PC, préparation des prérequis et installation sur le N9.",
            N9,
            RecoveryRisk.ReversibleChange,
            RecoveryAvailability.Planned,
            PhoneCapability.InstallPackages),
        new(
            "n9.package-backup",
            RecoveryArea.StoresAndApplications,
            "Sauvegarde des applications (.deb)",
            "Sauvegarder une application sur le PC et la réinstaller lorsque son paquet original est disponible.",
            N9,
            RecoveryRisk.ReadOnly,
            RecoveryAvailability.Researching,
            PhoneCapability.ReadApplications),
        new(
            "n9.package-install",
            RecoveryArea.StoresAndApplications,
            "Installer un paquet .deb",
            "Choisir un fichier .deb sur le PC, vérifier sa compatibilité et l’installer sur le N9.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.InstallPackages),
        new(
            "n9.networks", RecoveryArea.Networks, "Wi-Fi et accès SDK",
            "Connecter les réseaux enregistrés, forcer leur reconnexion et choisir l’accès SDK sans mot de passe par USB ou Wi-Fi.",
            N9, RecoveryRisk.ReversibleChange, RecoveryAvailability.Ready),
        new(
            "n9.internet",
            RecoveryArea.Internet,
            "Navigation Internet",
            "Installer le correctif TLS 1.2 et les certificats pour Harmattan PR1.3, avec paquets Nokia de restauration.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.ManageCertificates),
        new(
            "n9.gps",
            RecoveryArea.Navigation,
            "GPS, Cartes et Drive",
            "Remettre en service la localisation, l’assistance GPS et les applications de navigation Nokia.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.ManageNavigation),
        new(
            "n9.account",
            RecoveryArea.NokiaAccount,
            "Compte Nokia",
            "Désactiver les demandes de compte Nokia dans Cartes et Drive avec sauvegarde et retour arrière.",
            N9,
            RecoveryRisk.ReversibleChange,
            RecoveryAvailability.Planned),
        new(
            "n9.cleanup",
            RecoveryArea.Cleanup,
            "Applications devenues inutilisables",
            "Repérer les applications dépendant de services disparus, les sauvegarder, puis proposer une suppression normale ou forcée, après confirmation, sans toucher aux paquets essentiels.",
            N9,
            RecoveryRisk.ReversibleChange,
            RecoveryAvailability.Planned,
            PhoneCapability.ReadApplications),
        new(
            "n9.devtools.debugging",
            RecoveryArea.DeveloperTools,
            "Débogage",
            "Installer à la demande les outils de débogage du N9, notamment GDB et GDB Server.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.InstallPackages,
            N9MaintenanceCatalog.DeveloperPackages["n9.devtools.debugging"]),
        new(
            "n9.devtools.networking",
            RecoveryArea.DeveloperTools,
            "Réseau",
            "Installer à la demande les outils de diagnostic et d’analyse réseau disponibles pour Harmattan.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.InstallPackages,
            N9MaintenanceCatalog.DeveloperPackages["n9.devtools.networking"]),
        new(
            "n9.devtools.resources",
            RecoveryArea.DeveloperTools,
            "Analyse des ressources",
            "Mesurer la mémoire utilisée et examiner la répartition des ressources du système.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.InstallPackages,
            N9MaintenanceCatalog.DeveloperPackages["n9.devtools.resources"]),
        new(
            "n9.devtools.power",
            RecoveryArea.DeveloperTools,
            "Analyse de l’énergie",
            "Installer Nokia Energy Profiler et les outils associés d’analyse de la consommation.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.InstallPackages,
            N9MaintenanceCatalog.DeveloperPackages["n9.devtools.power"]),
        new(
            "n9.devtools.performance",
            RecoveryArea.DeveloperTools,
            "Performances",
            "Mesurer les performances, la charge et l’endurance du téléphone.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.InstallPackages,
            N9MaintenanceCatalog.DeveloperPackages["n9.devtools.performance"]),
        new(
            "n9.devtools.tracing",
            RecoveryArea.DeveloperTools,
            "Traçage",
            "Installer les traceurs système et applicatifs prévus pour Harmattan.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.InstallPackages,
            N9MaintenanceCatalog.DeveloperPackages["n9.devtools.tracing"]),
        new(
            "n9.devtools.test-automation",
            RecoveryArea.DeveloperTools,
            "Automatisation des tests",
            "Installer à la demande les composants d’automatisation et de pilotage des tests.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.InstallPackages,
            N9MaintenanceCatalog.DeveloperPackages["n9.devtools.test-automation"]),
        new(
            "n9.devtools.utilities",
            RecoveryArea.DeveloperTools,
            "Utilitaires",
            "Ajouter les utilitaires Harmattan proposés avec le mode développeur.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.InstallPackages,
            N9MaintenanceCatalog.DeveloperPackages["n9.devtools.utilities"]),
        new(
            "n9.devtools.logging",
            RecoveryArea.DeveloperTools,
            "Journalisation",
            "Installer les outils de collecte et de consultation des journaux du N9.",
            N9,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.InstallPackages,
            N9MaintenanceCatalog.DeveloperPackages["n9.devtools.logging"]),
        new(
            "windows-phone.alternative-stores",
            RecoveryArea.StoresAndApplications,
            "Boutiques alternatives",
            "Embarquer dans ResurectPhone les paquets des boutiques validées et permettre leur installation hors connexion en un clic sur les appareils compatibles.",
            WindowsPhone,
            RecoveryRisk.SystemChange,
            RecoveryAvailability.Researching,
            PhoneCapability.InstallPackages),
        new(
            "lumia.wpinternals",
            RecoveryArea.WindowsInternals,
            "Windows Internals",
            "Préparer les outils avancés uniquement pour un appareil Windows Phone et un état système compatibles.",
            WindowsPhone,
            RecoveryRisk.FirmwareChange,
            RecoveryAvailability.Planned,
            PhoneCapability.FlashFirmware),
        new(
            "lumia.android",
            RecoveryArea.AlternativeSystem,
            "Android sur Windows Phone",
            "Évaluer le projet Android existant et proposer son installation uniquement sur les appareils Windows Phone compatibles.",
            WindowsPhone,
            RecoveryRisk.FirmwareChange,
            RecoveryAvailability.Researching,
            PhoneCapability.InstallAlternativeSystem)
    ];

    public static IReadOnlyList<RecoveryFeature> ForArea(RecoveryArea area) =>
        Features.Where(feature => feature.Area == area).ToArray();

    public static IReadOnlyList<RecoveryFeature> ForPlatforms(IReadOnlySet<PhonePlatform> platforms) =>
        Features.Where(feature => feature.SupportedPlatforms.Any(platforms.Contains)).ToArray();

    public static IReadOnlyList<RecoveryFeature> ForAreaAndPlatforms(
        RecoveryArea area,
        IReadOnlySet<PhonePlatform> platforms) =>
        Features.Where(feature =>
            feature.Area == area && feature.SupportedPlatforms.Any(platforms.Contains)).ToArray();

    public static IReadOnlyList<RecoveryFeature> CompatibleWith(DetectedPhone phone) =>
        Features.Where(feature => feature.Supports(phone)).ToArray();
}
