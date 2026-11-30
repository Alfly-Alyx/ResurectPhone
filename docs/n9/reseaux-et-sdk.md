# Réseaux et accès SDK du Nokia N9

## Commandes

Ouvrir **Nokia N9 → Réseaux et SDK → Gérer les réseaux et le SDK** après connexion.
Le bouton **Connexion Wi-Fi…** accepte l’adresse IPv4 locale affichée par SDK Connectivity. La clé du PC est réutilisée et l’empreinte du téléphone est vérifiée. Une première connexion demande l’accord de l’utilisateur et le mot de passe SDK, puis la clé permet les connexions suivantes. Par Wi-Fi, ResurectPhone consulte le téléphone ; toute opération administrateur (`devel-su`) est refusée tant que le N9 n’est pas relié en USB. L’adresse enregistrée est réutilisée au prochain lancement ; le branchement USB reprend la liaison USB.

La fenêtre permet de :

- lire les profils enregistrés et rechercher les réseaux à portée ;
- connecter un profil, activer son automatisme Harmattan ou le remettre en connexion manuelle ;
- **forcer la reconnexion** avec un service sur le N9, autonome lorsque le PC est fermé ;
- déconnecter le réseau après désactivation de son automatisme ;
- **activer** l’accès sans mot de passe, limité au câble USB, ou le **désactiver** ;
- restaurer une sauvegarde depuis l’historique.

Changer de réseau et déconnecter nécessitent une liaison USB pour pouvoir vérifier le résultat. Les réglages d’automatisme et l’accès sans mot de passe demandent des droits administrateur : ils exigent donc aussi le câble USB. La création de nouveaux profils reste à effectuer sur le téléphone. Les mots de passe Wi-Fi ne sont pas lus ni exportés.

## Fonctionnement

Le composant Python 2.6 utilise libconnsettings, ICD2 et libconic. Il modifie `autoconnect` pour le seul profil choisi, ajoute le Wi-Fi à la politique globale si nécessaire et limite l’intervalle de recherche à 60 secondes. Les autres types de connexion autorisés sont conservés. Le mode forcé réessaie avec un délai de 30 à 300 secondes. Il respecte le mode avion et le Wi-Fi éteint, ne coupe pas un autre Wi-Fi connecté et ne demande pas de connexion mobile de secours.

Le paquet `resurectphone-n9-network` installe un service Upstart repris au démarrage de la session. Les réglages restent sous `.config/resurectphone` et `.cache/resurectphone` sur le N9. Une sauvegarde des seuls réglages concernés accompagne chaque changement d’automatisme ; les erreurs déclenchent une restauration.

L’accès sans mot de passe utilise le compagnon `resurectphone-n9` version 0.1.2. Son surveillant maintient vide le mot de passe développeur lorsque SDK Connectivity le régénère. Il n’est accepté que depuis le sous-réseau USB `192.168.2.0/24` ; depuis toute autre adresse, une clé est exigée. L’ancien mode « USB et Wi-Fi » a été supprimé le 30 novembre 2026 : il ouvrait une session développeur à tout appareil du réseau, et donc root avec le mot de passe d’origine `rootme`. Le script refuse désormais `usb-wifi`, et toute nouvelle préparation USB referme un accès réseau laissé par une ancienne version. La fenêtre signale cet ancien état s’il est encore présent.

**Désactiver** arrête le surveillant, retire le bloc SSH géré par ResurectPhone et la ligne `PermitEmptyPasswords yes`, puis remplace un mot de passe développeur vide par `*`, qui refuse tout mot de passe sans bloquer les clés. SDK Connectivity redonne un mot de passe temporaire à sa prochaine ouverture. Le paquet reste installé mais inactif.

Chaque modification sauvegarde la configuration SSH et le mot de passe développeur précédent sur le téléphone. Le logiciel valide la configuration effective, recharge SSH, puis vérifie par USB qu’une connexion sans mot de passe est acceptée (activation) ou refusée (désactivation). En cas d’erreur, une restauration est tentée. L’historique fournit aussi un retour arrière volontaire ; une restauration ne rouvre jamais l’accès réseau sans mot de passe.

Point à vérifier sur le matériel : si le réseau Wi-Fi utilise lui-même `192.168.2.0/24`, un appareil de ce réseau entre dans la plage USB. OpenSSH 5.1 d’Harmattan ne permet pas de filtrer par interface locale.

## Essais du 29 septembre 2026

- Lecture réelle des deux profils et du profil connecté sur le N9 PR1.3 par sa clé existante. Les deux réglages `autoconnect` étaient désactivés, la politique globale automatique autorisée, l’intervalle à 300 secondes et l’économie d’énergie inactive.
- Lecture réussie après passage du composant sur une connexion D-Bus privée.
- Compilation Release ; 93 tests .NET et 6 tests Python réussis. Couverture du retour arrière après erreur, conservation de la politique mobile, mode avion, profils manuels, adresses SDK et protection du compagnon.
- Syntaxe du script SDK contrôlée avec Bash ; lancement de l’application confirmé. L’arbre d’accessibilité de l’accueil est lisible, mais la capture visuelle Windows a expiré et le clic a échoué (`coordinate input geometry is unavailable`). La nouvelle fenêtre réseau n’est pas validée visuellement.

**Les nouvelles modifications réseau et SDK Wi-Fi ne sont pas encore validées sur le téléphone.** Le N9 a cessé de répondre en Wi-Fi avant leur application ; aucun adaptateur USB N9 n’était présent. Restent : installation réelle du compagnon Wi-Fi, application/restauration, coupure/reconnexion, SDK Wi-Fi sans clé ni mot de passe et persistance après redémarrage. Les essais USB antérieurs ne valident pas ces nouveaux essais.

## Sources techniques

- [Documentation réseau Nokia Harmattan, archive](https://katastrophos.net/harmattan-dev/html/guide/html/Developer_Library_Developing_for_Harmattan_Network_connectivity_in_Harmattan_applications.html)
- [Sources ICD2](https://github.com/maemo-leste/icd2)
- [Sources libconic](https://github.com/maemo-leste/libconic)

Les signatures natives ont été confrontées aux en-têtes du SDK Harmattan (`libconnsettings0-dev` et `libconic-dev`) et aux bibliothèques du N9.
