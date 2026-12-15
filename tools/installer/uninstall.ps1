<#
  Désinstalle Minidisplay (copié dans le dossier d'installation par le programme d'installation).
  Compatible Windows PowerShell 5.1.
#>
param(
    [string]$TargetDir = $PSScriptRoot,
    [switch]$NoShortcuts,     # tests : ne touche ni au raccourci ni au registre
    [switch]$Quiet,           # pas de question : conserve les données et le service
    [switch]$RemoveService,   # avec -Quiet : retire aussi le service des températures (autorisation Windows requise)
    [switch]$RemoveData       # supprime aussi les réglages et les connexions (%APPDATA%\Minidisplay)
)

$ErrorActionPreference = 'Stop'
$AppName = 'Minidisplay'
$ExePath = Join-Path $TargetDir 'Minidisplay.exe'

function Say($text, $color = 'Gray') { Write-Host $text -ForegroundColor $color }
function Ask($question) {
    if ($Quiet) { return $null }
    return (Read-Host "  $question")
}

try {
    Say ''
    Say "  Désinstallation de $AppName" 'Cyan'
    Say '  ---------------------------'

    # 1) Fermeture de l'application
    $running = Get-Process -Name 'Minidisplay' -ErrorAction SilentlyContinue | Where-Object {
        try { $_.Path -eq $ExePath } catch { $false }
    }
    if ($running) { $running | Stop-Process -Force; $running | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue }

    # 2) Service des températures (installé depuis le menu des options, hors du dossier de l'application)
    if (Get-Service -Name 'MinidisplaySensors' -ErrorAction SilentlyContinue) {
        $answer = Ask 'Désinstaller aussi le service des températures ? (O/n)'
        if ($RemoveService -or (-not $Quiet -and ($answer -eq '' -or $answer -match '^[oOyY]'))) {
            if (Test-Path $ExePath) {
                Say '  Retrait du service des températures (autorisation Windows requise)...'
                try { Start-Process -FilePath $ExePath -ArgumentList '--uninstall-sensors' -Verb RunAs -Wait }
                catch { Say '  Autorisation refusée : le service est conservé.' 'Yellow' }
            }
        }
    }

    # 3) Raccourci et entrée « Applications installées »
    if (-not $NoShortcuts) {
        Remove-Item (Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\$AppName.lnk") -Force -ErrorAction SilentlyContinue
        Remove-Item "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$AppName" -Recurse -Force -ErrorAction SilentlyContinue
    }

    # 4) Données utilisateur : réglages et connexions (YouTube Music, Discord)
    $data = Join-Path $env:APPDATA 'Minidisplay'
    if (Test-Path $data) {
        $remove = $RemoveData
        if (-not $Quiet -and -not $RemoveData) {
            $answer = Ask 'Supprimer aussi les réglages et les connexions enregistrées (YouTube Music, Discord) ? (o/N)'
            $remove = ($answer -match '^[oOyY]')
        }
        if ($remove) { Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue; Say '  Données supprimées.' }
        else { Say "  Données conservées : $data" }
    }

    # 5) Fichiers : tout sauf ce script, qui s'efface en dernier par une commande détachée
    Get-ChildItem -Path $TargetDir -Force | Where-Object { $_.FullName -ne $PSCommandPath } |
        Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    $cmd = "ping -n 3 127.0.0.1 >nul & rd /s /q `"$TargetDir`""
    Start-Process -FilePath 'cmd.exe' -ArgumentList '/c', $cmd -WindowStyle Hidden

    Say ''
    Say "  $AppName est désinstallé." 'Cyan'
    if (-not $Quiet) { Write-Host ''; [void](Read-Host 'Appuie sur Entrée pour fermer') }
    exit 0
}
catch {
    Say "  ERREUR : $($_.Exception.Message)" 'Red'
    if (-not $Quiet) { [void](Read-Host 'Appuie sur Entrée pour fermer') }
    exit 1
}
