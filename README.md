# Minidisplay

Tableau de bord plein écran pour un petit écran secondaire **1920×450** sous Windows : des tuiles modulables et une barre
des tâches dédiée.

![Minidisplay : tuiles système, musique et messagerie au-dessus de la barre des tâches](docs/apercu.png)

*Capture d'illustration : tout ce qu'elle affiche est fictif.*

## Fonctions

**Tuiles**

| Tuile | Contenu |
|---|---|
| Musique | Lecteur intégré : YouTube Music, Spotify, Deezer, Apple Music, Amazon Music, SoundCloud, Tidal, Qobuz ou un service ajouté par son adresse. Pochette, titre, progression, commandes et volume. |
| Discord | Le client web de Discord, avec le micro et la caméra pour les salons vocaux. |
| Système | Charge, fréquence et température du processeur et de la carte graphique, mémoire utilisée. |
| Tuiles web | N'importe quelle page, ajoutée par son nom et son adresse. |

- Ordre, largeurs et présence de chaque tuile réglables (5 tuiles au maximum).
- Pleine largeur d'un clic, les autres tuiles continuant de fonctionner.
- Disposition mémorisée.

**Barre des tâches dédiée** : applications ouvertes et épinglées, rangées dans l'ordre de ton choix, horloge, menu des
options (écran cible, épingles, lancement avec Windows, mise à jour, réduction, redémarrage et arrêt du PC).

L'écran visé est celui choisi dans les options, sinon le premier écran en 1920×450. Des marges évitent les zones
masquées par le cadre de l'écran (5 px en haut, environ 10 px dans les angles). Si cet écran est débranché ou éteint, Minidisplay
se réduit dans la barre des tâches, puis revient avec lui.

## Télécharger

Télécharge **Minidisplay.exe** depuis la [dernière version](https://github.com/kreidus/minidisplay/releases/latest),
range-le dans un dossier à toi (par exemple `Documents\Minidisplay`), puis lance-le. Aucune installation.

**Prérequis**

- Windows 11 (ou Windows 10) 64 bits
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/), déjà présent sur Windows 11

Le fichier n'est pas signé numériquement : au premier lancement, Windows SmartScreen peut afficher un avertissement
(**Informations complémentaires**, puis **Exécuter quand même**).

**Lancement avec Windows** : menu des options > « Lancer avec Windows ».

**Mise à jour** : quand une version plus récente est publiée, une pastille apparaît sur le bouton des options. Menu des
options > « Mise à jour de Minidisplay » télécharge le nouvel exe, vérifie son empreinte, remplace l'ancien et
redémarre. L'option « Installer au démarrage » le fait sans demander. Les réglages et les connexions sont conservés.

**Depuis une version 1.1.x installée par zip** : désinstalle-la d'abord (Paramètres Windows > Applications), sans
supprimer les réglages, puis lance le nouvel exe.

**Désinstallation** : décoche « Lancer avec Windows », désinstalle le service des températures depuis le menu, quitte,
puis supprime l'exe et, si tu veux effacer les réglages, le dossier `%APPDATA%\Minidisplay`.

## Utilisation

| Pour | Faire |
|---|---|
| Changer de service de musique | Cliquer sur son nom en haut de la tuile |
| Se connecter ou choisir un titre | « Parcourir », puis « Lecture en cours » |
| Agrandir une tuile | Son bouton à gauche de la barre ; un second clic revient à la disposition |
| Déplacer, redimensionner, retirer une tuile | Menu des options > « Organiser les tuiles » |
| Ajouter ou supprimer une tuile web | Menu des options > « Ajouter une tuile web » |
| Changer l'ordre des icônes de la barre | Glisser une icône à sa nouvelle place |

## Températures (facultatif)

Minidisplay fonctionne sans droits administrateur. La lecture des températures en demande : elle est confiée à un
service Windows séparé, `MinidisplaySensors`, qui s'appuie sur
[LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) et le pilote PawnIO.

Pour l'installer : menu des options > « Service des températures » > « Installer le service ». Une autorisation
Windows est demandée. Sans le service, la température affiche « –°C ».

## Limites connues

- Les services de musique protégés par DRM peuvent ne pas lire leurs titres dans le lecteur intégré.
- Le titre et les commandes dépendent de ce que chaque site expose.
- Une connexion qui s'ouvre dans une fenêtre séparée peut échouer.

## Données

Les réglages et les sessions web sont enregistrés localement dans `%APPDATA%\Minidisplay`. Au démarrage puis toutes les
12 heures, Minidisplay demande à GitHub la dernière version publiée. Si le service des températures est installé, il
vérifie aussi les versions de ses composants (winget et NuGet).

## Composants tiers

Les bibliothèques redistribuées et leurs licences sont listées dans [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Compiler

Avec le [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) :

```powershell
dotnet run --project src\Minidisplay
```

Construire l'exe unique, service des températures compris (`Minidisplay-build\Minidisplay.exe`) :

```powershell
dotnet publish src\Minidisplay -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o Minidisplay-build
```

Publier une version : GitHub la compile et crée une release **en brouillon**, à relire puis publier.

```powershell
git tag v1.2.0
git push origin v1.2.0
```

| Dossier | Contenu |
|---|---|
| `src/Minidisplay` | L'application (WPF, .NET 10) |
| `src/Minidisplay.Sensors` | Le service des températures, intégré à l'exe |
| `tools` | Installation du service depuis le code source (développement) |
| `maquette` | Maquette de l'interface et source de la capture d'illustration |
| `docs` | Images de ce fichier |
