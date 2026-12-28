# Composants tiers

L'archive d'installation de Minidisplay redistribue les composants ci-dessous, non modifiés. Chacun reste soumis à sa
propre licence ; les textes complets sont dans le dossier [`licenses`](licenses).

| Composant | Version | Auteur | Licence | Source |
|---|---|---|---|---|
| Runtime .NET et Windows Desktop (WPF) | 8.0.34 | .NET Foundation, Microsoft | MIT ([texte](licenses/dotnet-LICENSE.txt), [WPF](licenses/dotnet-windowsdesktop-LICENSE.txt), [composants inclus](licenses/dotnet-THIRD-PARTY-NOTICES.txt)) | [dotnet/runtime](https://github.com/dotnet/runtime/tree/v8.0.34), [dotnet/wpf](https://github.com/dotnet/wpf) |
| Bibliothèques .NET (`Microsoft.Extensions.*`, `System.*`) | 8.x et 10.x | Microsoft | MIT ([texte](licenses/dotnet-LICENSE.txt)) | [dotnet/runtime](https://github.com/dotnet/runtime) |
| Microsoft Edge WebView2 SDK | 1.0.4370.26 | Microsoft | BSD 3 clauses ([texte](licenses/WebView2-LICENSE.txt), [mentions](licenses/WebView2-NOTICE.txt)) | [aka.ms/webview](https://aka.ms/webview) |
| LibreHardwareMonitorLib | 0.9.6 | LibreHardwareMonitor | MPL 2.0 ([texte](licenses/MPL-2.0.txt), [mentions](licenses/LibreHardwareMonitor-THIRD-PARTY-NOTICES.txt)) | [v0.9.6](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/v0.9.6) |
| Modules PawnIO (inclus dans LibreHardwareMonitorLib) | ceux de LibreHardwareMonitor 0.9.6 | namazso et contributeurs | LGPL 2.1 ([texte](licenses/LGPL-2.1.txt)) | [namazso/PawnIO.Modules](https://github.com/namazso/PawnIO.Modules) |
| BlackSharp.Core | 1.0.7 | Florian K. | MPL 2.0 ([texte](licenses/MPL-2.0.txt)) | [Blacktempel/BlackSharp](https://github.com/Blacktempel/BlackSharp) |
| DiskInfoToolkit | 1.1.2 | Florian K. | MPL 2.0 ([texte](licenses/MPL-2.0.txt)) | [Blacktempel/DiskInfoToolkit](https://github.com/Blacktempel/DiskInfoToolkit) |
| RAMSPDToolkit-NDD | 1.4.2 | Florian K. | MPL 2.0 ([texte](licenses/MPL-2.0.txt)) | [Blacktempel/RAMSPDToolkit](https://github.com/Blacktempel/RAMSPDToolkit) |
| HidSharp | 2.6.4 | James F. Bellinger | Apache 2.0 ([mention](licenses/HidSharp-LICENSE.txt), [texte](licenses/Apache-2.0.txt)) | [software.seekye.com/hidsharp](https://software.seekye.com/hidsharp) |
| Mono.Posix.NETStandard, MonoPosixHelper | 1.0.0 | Microsoft, projet Mono | MIT et BSD ([texte](licenses/Mono-LICENSE.txt)) | [mono/mono](https://github.com/mono/mono) |

Les bibliothèques sous MPL 2.0 et les modules sous LGPL 2.1 sont des fichiers séparés ou des ressources de ces
bibliothèques : leur code source est disponible aux adresses indiquées, et tu peux les remplacer par ta propre version.

Le pilote [PawnIO](https://pawnio.eu) n'est **pas** inclus dans l'archive : il est installé par `winget`, à ta demande,
avec sa propre licence. Le runtime WebView2 n'est pas inclus non plus.

YouTube Music, Spotify, Deezer, Apple Music, Amazon Music, SoundCloud, Tidal, Qobuz et Discord sont des marques de leurs
propriétaires. Minidisplay affiche leurs sites et n'est affilié à aucun d'eux.
