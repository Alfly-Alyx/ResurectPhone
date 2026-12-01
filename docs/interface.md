# Interface de ResurectPhone

Version du 1er décembre 2026 (branche `refonte-interface`). L’interface suit la
règle 5 de [OBJECTIFS.md](OBJECTIFS.md) : un non-expert est guidé pas à pas,
voit l’état du téléphone en mots simples et connaît le risque et le retour
arrière avant chaque action.

## Principes

- **Un écran par tâche.** La fenêtre principale ne contient que la navigation
  et l’écran courant. Chaque écran a son modèle (`Presentation/…PageViewModel.cs`)
  et sa vue (`Views/…View.xaml`). Il n’y a plus de fenêtre de maintenance
  générique ni de modèle de vue central.
- **Un seul état de connexion N9**, explicite (`N9LinkState`) : non branché,
  autorisation à donner, autorisation refusée, préparation à terminer,
  connexion, prêt par câble, prêt par Wi-Fi (consultation), erreur. Il est
  porté par `N9Session` et affiché en permanence dans un bandeau coloré, avec
  au plus une action proposée (« Autoriser ce PC… », « Réessayer »…).
- **Récapitulatif avant toute écriture** (`ChangeSummary`, fenêtre
  `ConfirmChangeDialog`) : ce qui change, ce qui ne change pas, le niveau de
  risque, le retour arrière. « Annuler » est le bouton par défaut : la touche
  Entrée ne modifie jamais le téléphone. Une suppression forcée demande en
  plus de cocher une case.
- **Lecture seule par défaut.** La détection et les écrans « État du
  téléphone », « Vérifier le téléphone » ne font que lire. Les boutons
  d’action restent grisés tant que le N9 n’est pas relié par câble, avec la
  raison affichée.
- **Pas de mode expert.** Toutes les fonctions sont visibles. Le noyau
  kernel-plus et les outils développeur sont rangés dans la rubrique
  « Système » ; l’installation d’un `.deb` et la suppression en ignorant les
  dépendances sont dans « Autres opérations » de l’écran Applications, avec
  leur récapitulatif (case à cocher en plus pour la suppression forcée).
- **Ouverture sur l’accueil.** Le logiciel s’ouvre toujours sur l’accueil,
  même avec un N9 branché : la carte Nokia N9 indique « Branché : cliquez
  pour commencer ». La détection lit le téléphone sans changer d’écran.
- **Journal.** Chaque action et chaque erreur sont notées en clair dans
  l’écran Journal et dans `%LOCALAPPDATA%\ResurectPhone\journal.txt`, que
  l’utilisateur peut enregistrer pour une demande d’aide. Aucun mot de passe
  n’y figure. Une erreur inattendue est notée au lieu de fermer l’application.

## Écrans

| Famille | Écran | Rôle |
| --- | --- | --- |
| — | Accueil | Choisir le téléphone ; état réel de chaque famille (« Réparations disponibles », « Détection seulement ») |
| Nokia N9 | Brancher le téléphone | Quatre étapes : mode développeur, câble en « Mode SDK », autorisation de ce PC, prêt ; connexion Wi-Fi en consultation |
| Nokia N9 | État du téléphone | Identité et tableau de santé (vert, orange, rouge) lu sans modification, bouton « Ouvrir » vers la réparation |
| Nokia N9 | Remise en service complète | Sources, applications Nokia bloquantes, Internet, boutique, GPS : une seule confirmation, arrêt au premier échec, mot de passe administrateur demandé une seule fois |
| Nokia N9 | Internet, Boutique, GPS, Compte Nokia, Sources, Applications Nokia bloquantes | Une réparation par écran : problème, ce qui change, risque, retour arrière, ce qui a été essayé sur un N9, vérification, action, sauvegardes |
| Nokia N9 | Applications | Rechercher, sauvegarder, supprimer (sauvegarde d’abord), réinstaller une sauvegarde, installer un .deb, suppression en ignorant les dépendances |
| Nokia N9 | Réseaux Wi-Fi | Réseaux enregistrés, connexion, automatique, reconnexion forcée, manuelle |
| Nokia N9 | Accès et sécurité | Autorisation de ce PC, accès sans mot de passe par USB (préparer, désactiver, fermer l’ancien accès réseau) |
| Nokia N9 | Revenir en arrière | Toutes les sauvegardes de réglages du téléphone, et le dossier des applications sauvegardées |
| Nokia N9 (Système) | Noyau kernel-plus, Outils développeur | Préparation du noyau sans flashage ; neuf ensembles d’outils |
| Android | Gestionnaire des tâches | Processus en temps réel, libération de la mémoire après confirmation |
| Windows Phone | Windows Phone | Détection ; fonctions prévues présentées comme telles |
| Toutes | Journal | Historique en clair, enregistrable |

Les textes des réparations (problème, changements, risque, retour arrière,
essais réels) sont rassemblés dans `Presentation/N9/N9Functions.cs`.

## Lancer sans toucher au téléphone

`ResurectPhone.exe --sans-detection` désactive la détection automatique :
rien n’est lu sur un téléphone tant que l’utilisateur ne clique pas. Utile
pour regarder l’interface avec un N9 branché.

Pour obtenir des captures de tous les écrans avec un N9 simulé :

```powershell
$env:RESURECTPHONE_CAPTURES = "$env:TEMP\captures"; $env:RESURECTPHONE_THEME = "Windows10"; dotnet test tests/ResurectPhone.App.Tests --filter ScreenCaptures
```

## Tests

`tests/ResurectPhone.App.Tests` vérifie sur un N9 simulé que la détection ne
fait que lire, qu’un refus de récapitulatif ne modifie rien, que la remise en
service suit l’ordre prévu et s’arrête au premier échec, que les écrans de
lecture n’écrivent jamais, que toutes les fonctions sont visibles et que le
branchement d’un N9 laisse la fenêtre sur l’accueil.

## Reste à faire

- Vérifier l’interface avec le N9 réel pendant la séance d’essais.
- Enchaîner la remise en service complète sur un N9 réel (chaque étape a été
  essayée séparément le 26/09/2026).
- Critères de santé plus précis pour la boutique, les sources et le compte
  Nokia (aujourd’hui affichés en neutre avec le résumé du diagnostic).
- Schémas illustrés pour le « Mode SDK » et le mode développeur du N9.
