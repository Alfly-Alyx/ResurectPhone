# Objectifs de ResurectPhone

Version du 30 novembre 2026. Ce document fixe ce que le logiciel doit faire et
les règles qu’il ne doit jamais enfreindre. Il fait référence pour toute
évolution. Le nom « ResurectPhone » et le style visuel inspiré d’AndroLink sont
provisoires et peuvent changer.

## Mission

Redonner vie aux Windows Phone et au Nokia N9, dont les services d’origine ont
fermé, avec une trousse d’outils qui automatise les tâches de modification.
Son public est un utilisateur non expert. Il doit pouvoir remettre son
téléphone en service sans connaître les commandes, les dépôts, SSH ou le
flashage.

## Fonctions visées

### Nokia N9 (MeeGo Harmattan PR1.3)

- Identifier le téléphone : modèle, variante, version du système, noyau.
- Remettre en service Internet : correctif TLS 1.2, certificats, heure.
- Rétablir l’installation d’applications : dépôts et miroirs, réparation des
  dépendances Nokia, boutiques MeeShop et Warehouse.
- Sauvegarder, installer et supprimer des applications (.deb), avec retour
  arrière.
- Remettre en service le GPS, Cartes et Drive, et neutraliser les demandes du
  compte Nokia disparu.
- Gérer les réseaux Wi-Fi enregistrés.
- Installer à la demande les outils développeur.
- Débrider le N9 pour qu’AndroLink puisse l’utiliser sans le SDK (voir les
  règles).
- Flasher le noyau (par exemple kernel-plus) et la ROM complète, avec
  sauvegarde et récupération.

### Windows Phone

- Identifier réellement l’appareil et son état.
- Proposer les outils avancés (Windows Phone Internals) uniquement sur un
  appareil compatible.
- Installer hors connexion les boutiques alternatives validées.
- Évaluer, puis proposer sur les appareils compatibles, l’installation
  d’Android.

### Android

- Détecter le téléphone par ADB et lire son identité.
- Suivre les processus en temps réel, sans accès root.
- Libérer la mémoire vive après confirmation, en mesurant le gain.

## Règles

1. **Aucune configuration sans l’accord de l’utilisateur.** Brancher un
   téléphone n’est jamais un accord. La détection et la connexion automatiques
   se limitent à la lecture. Toute écriture sur le téléphone (paquet, réglage,
   clé, mot de passe, script, flashage) part d’une action explicite de
   l’utilisateur. Elle est précédée d’un récapitulatif de ce qui va changer.
2. **L’accès root de ResurectPhone passe uniquement par USB.** Aucune opération
   administrateur ne passe par le Wi-Fi ou un autre réseau. Le logiciel ne
   laisse sur le téléphone aucun accès sans mot de passe joignable depuis le
   réseau. Une connexion Wi-Fi peut servir à consulter le téléphone, jamais à
   le modifier en root.
3. **Débridage du N9 pour AndroLink, sans le SDK.** Sur accord de
   l’utilisateur et par USB, ResurectPhone prépare le N9 pour qu’AndroLink s’y
   connecte sans l’application SDK Connectivity ni son mot de passe temporaire.
   AndroLink n’utilise root que pour les fonctions qui en ont réellement
   besoin. Toutes les autres passent par le compte utilisateur ordinaire
   (moindre privilège, fonction par fonction). Quand root est nécessaire,
   l’accès reste limité à l’USB (règle 2). Le débridage s’annule complètement
   par un retour arrière.
4. **Le flashage de la ROM et du noyau est autorisé.** Il exige au préalable :
   la vérification du modèle et de la variante, un contrôle d’intégrité des
   fichiers, une batterie suffisante et la sauvegarde de l’existant. Un essai
   sans écriture doit précéder l’écriture quand c’est possible, par exemple un
   démarrage du noyau en mémoire. Une double confirmation est demandée quand
   des données peuvent être perdues.
5. **Une interface claire pour un non-expert.** Elle guide pas à pas et
   montre l’état du téléphone en mots simples. Elle propose un parcours de
   remise en service complète. Toutes les fonctions restent visibles, sans
   mode expert séparé (décision d’Alyx du 1er décembre 2026) : les fonctions
   techniques sont rangées dans leur propre rubrique. Au lancement, le
   logiciel s’ouvre sur l’accueil. Avant chaque action, elle indique son risque et comment revenir en
   arrière.
6. **Toujours pouvoir revenir en arrière.** Toute modification garde une
   sauvegarde, accessible même après la fermeture du logiciel. Le logiciel
   affiche ce qui marche réellement et ce qui est seulement prévu.

## Hors objectifs

- Recréer les services en ligne disparus (Nokia Store, compte Nokia,
  Facebook, Twitter).
- Redistribuer des fichiers dont la licence ne le permet pas.

## Documents associés

- [État des fonctions N9 et essais matériels](n9/maintenance-audit.md)
- [Noyaux et accès USB](n9/kernel-et-usb.md)
- [Réseaux et SDK](n9/reseaux-et-sdk.md)
