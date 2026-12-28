# Composants tiers

`Minidisplay.exe` redistribue les composants ci-dessous, non modifiés. Chacun reste soumis à sa propre licence ; les
textes complets sont dans le dossier [`licenses`](licenses), joint à chaque release (`licenses.zip`).

| Composant | Version | Auteur | Licence | Source |
|---|---|---|---|---|
| Lanceur d'application .NET (le runtime .NET n'est pas inclus) | 10.0 | .NET Foundation, Microsoft | MIT ([texte](licenses/dotnet-LICENSE.txt), [composants inclus](licenses/dotnet-THIRD-PARTY-NOTICES.txt)) | [dotnet/runtime](https://github.com/dotnet/runtime) |
| Bibliothèques .NET (`Microsoft.Extensions.*`, `System.*`) | 10.x | Microsoft | MIT ([texte](licenses/dotnet-LICENSE.txt)) | [dotnet/runtime](https://github.com/dotnet/runtime) |
| Microsoft Edge WebView2 SDK | 1.0.4370.26 | Microsoft | BSD 3 clauses ([texte](licenses/WebView2-LICENSE.txt), [mentions](licenses/WebView2-NOTICE.txt)) | [aka.ms/webview](https://aka.ms/webview) |
| LibreHardwareMonitorLib | 0.9.6 | LibreHardwareMonitor | MPL 2.0 ([texte](licenses/MPL-2.0.txt), [mentions](licenses/LibreHardwareMonitor-THIRD-PARTY-NOTICES.txt)) | [v0.9.6](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/v0.9.6) |
| Modules PawnIO (inclus dans LibreHardwareMonitorLib) | ceux de LibreHardwareMonitor 0.9.6 | namazso et contributeurs | LGPL 2.1 ([texte](licenses/LGPL-2.1.txt)) | [namazso/PawnIO.Modules](https://github.com/namazso/PawnIO.Modules) |
| BlackSharp.Core | 1.0.7 | Florian K. | MPL 2.0 ([texte](licenses/MPL-2.0.txt)) | [Blacktempel/BlackSharp](https://github.com/Blacktempel/BlackSharp) |
| DiskInfoToolkit | 1.1.2 | Florian K. | MPL 2.0 ([texte](licenses/MPL-2.0.txt)) | [Blacktempel/DiskInfoToolkit](https://github.com/Blacktempel/DiskInfoToolkit) |
| RAMSPDToolkit-NDD | 1.4.2 | Florian K. | MPL 2.0 ([texte](licenses/MPL-2.0.txt)) | [Blacktempel/RAMSPDToolkit](https://github.com/Blacktempel/RAMSPDToolkit) |
| HidSharp | 2.6.4 | James F. Bellinger | Apache 2.0 ([mention](licenses/HidSharp-LICENSE.txt), [texte](licenses/Apache-2.0.txt)) | [software.seekye.com/hidsharp](https://software.seekye.com/hidsharp) |
| Mono.Posix.NETStandard | 1.0.0 | Microsoft, projet Mono | MIT et BSD ([texte](licenses/Mono-LICENSE.txt)) | [mono/mono](https://github.com/mono/mono) |

Le code source des bibliothèques sous MPL 2.0 et des modules sous LGPL 2.1 est disponible aux adresses indiquées. Ces
bibliothèques sont rangées dans l'exe : pour les remplacer par ta propre version, recompile Minidisplay depuis son code
source public.

Le pilote [PawnIO](https://pawnio.eu) n'est **pas** inclus : il est installé par `winget`, à ta demande, avec sa propre
licence. Les runtimes .NET et WebView2 ne sont pas inclus non plus.

YouTube Music, Spotify, Deezer, Apple Music, Amazon Music, SoundCloud, Tidal, Qobuz et Discord sont des marques de leurs
propriétaires. Minidisplay affiche leurs sites et n'est affilié à aucun d'eux.
