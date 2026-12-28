# Minidisplay

Tableau de bord plein écran pour un petit écran secondaire **1920×450** sous Windows : des tuiles modulables et une barre
des tâches dédiée.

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

**Barre des tâches dédiée** : applications ouvertes et épinglées, horloge, menu des options (écran cible, épingles,
réduction, redémarrage et arrêt du PC).

L'écran visé est celui choisi dans les options, sinon le premier écran en 1920×450. Des marges évitent les zones
masquées par le cadre de l'écran (5 px en haut, environ 10 px dans les angles).

## Installation

Il faut Windows 11 (ou Windows 10) 64 bits.

1. Télécharge `Minidisplay-<version>.zip` depuis la page [Releases](https://github.com/kreidus/minidisplay/releases).
2. Extrais **tout** le contenu du zip dans un dossier.
3. Lance `Installer.cmd`.

L'installation se fait pour ton compte, sans droits administrateur, dans `%LOCALAPPDATA%\Programs\Minidisplay`. Le
runtime .NET est inclus. Le runtime WebView2, présent sur Windows 11, est installé s'il manque.

Ni le zip ni l'application ne sont signés : Windows SmartScreen peut afficher un avertissement au premier lancement.

**Mise à jour** : relance `Installer.cmd` depuis la nouvelle version. Les réglages et les connexions sont conservés.

**Désinstallation** : Paramètres Windows > Applications > Minidisplay.

## Utilisation

| Pour | Faire |
|---|---|
| Changer de service de musique | Cliquer sur son nom en haut de la tuile |
| Se connecter ou choisir un titre | « Parcourir », puis « Lecture en cours » |
| Agrandir une tuile | Son bouton à gauche de la barre ; un second clic revient à la disposition |
| Déplacer, redimensionner, retirer une tuile | Menu des options > « Organiser les tuiles » |
| Ajouter ou supprimer une tuile web | Menu des options > « Ajouter une tuile web » |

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

Les réglages et les sessions web sont enregistrés localement dans `%APPDATA%\Minidisplay`.

## Composants tiers

Les bibliothèques redistribuées et leurs licences sont listées dans [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Compiler

Avec le [SDK .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0) :

```powershell
dotnet run --project src\Minidisplay
```

Construire l'archive d'installation (`dist\Minidisplay-<version>.zip`, PowerShell 7) :

```powershell
pwsh -File tools\build-installer.ps1
```

| Dossier | Contenu |
|---|---|
| `src/Minidisplay` | L'application (WPF, .NET 8) |
| `src/Minidisplay.Sensors` | Le service des températures |
| `tools` | Construction de l'archive et scripts d'installation |
| `maquette` | Maquette de l'interface |
