<#
  Installe Minidisplay pour l'utilisateur courant (aucun droit administrateur nécessaire).
  - copie l'application (runtime .NET inclus) dans %LOCALAPPDATA%\Programs\Minidisplay
  - vérifie / installe le runtime WebView2 (nécessaire aux modules YouTube Music et Discord)
  - crée un raccourci dans le menu Démarrer et une entrée « Applications installées »
  Compatible Windows PowerShell 5.1.
#>
param(
    [string]$SourceDir  = (Join-Path $PSScriptRoot 'app'),
    [string]$TargetDir  = (Join-Path $env:LOCALAPPDATA 'Programs\Minidisplay'),
    [string]$Version    = '1.0.0',
    [switch]$NoShortcuts,     # tests : ne crée ni raccourci ni entrée de registre
    [switch]$NoRegistry,
    [switch]$Quiet            # pas de question, pas de pause
)

$ErrorActionPreference = 'Stop'
$AppName = 'Minidisplay'
$ExePath = Join-Path $TargetDir 'Minidisplay.exe'

function Say($text, $color = 'Gray') { Write-Host $text -ForegroundColor $color }
function Pause-Close { if (-not $Quiet) { Write-Host ''; [void](Read-Host 'Appuie sur Entrée pour fermer') } }

function Get-WebView2Version {
    $guid = '{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
    foreach ($key in @("HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\$guid",
                       "HKLM:\SOFTWARE\Microsoft\EdgeUpdate\Clients\$guid",
                       "HKCU:\Software\Microsoft\EdgeUpdate\Clients\$guid")) {
        $pv = (Get-ItemProperty -Path $key -ErrorAction SilentlyContinue).pv
        if ($pv -and $pv -ne '0.0.0.0') { return $pv }
    }
    return $null
}

function Install-WebView2 {
    Say '  Le runtime WebView2 est absent : installation (une autorisation Windows peut être demandée)...' 'Yellow'
    $winget = Get-Command winget -ErrorAction SilentlyContinue
    if ($winget) {
        & winget install --id Microsoft.EdgeWebView2Runtime -e --silent --accept-package-agreements --accept-source-agreements | Out-Null
        if (Get-WebView2Version) { return $true }
    }
    # Repli : programme d'installation officiel de Microsoft (lien permanent)
    try {
        $tmp = Join-Path $env:TEMP 'MicrosoftEdgeWebview2Setup.exe'
        Invoke-WebRequest -Uri 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -OutFile $tmp -UseBasicParsing
        Start-Process -FilePath $tmp -ArgumentList '/silent', '/install' -Wait
        Remove-Item $tmp -Force -ErrorAction SilentlyContinue
    } catch { }
    return [bool](Get-WebView2Version)
}

try {
    Say ''
    Say "  Installation de $AppName $Version" 'Cyan'
    Say '  ----------------------------------'

    if (-not (Test-Path (Join-Path $SourceDir 'Minidisplay.exe'))) {
        throw "Fichiers introuvables dans $SourceDir. Extrais d'abord tout le contenu du zip, puis relance l'installation."
    }

    # 1) Runtime WebView2
    $wv = Get-WebView2Version
    if ($wv) { Say "  [1/4] Runtime WebView2 : présent ($wv)" 'Green' }
    elseif (Install-WebView2) { Say "  [1/4] Runtime WebView2 : installé ($(Get-WebView2Version))" 'Green' }
    else { Say '  [1/4] Runtime WebView2 introuvable : les modules YouTube Music et Discord ne s''afficheront pas. Installe-le depuis https://developer.microsoft.com/microsoft-edge/webview2/' 'Yellow' }

    # 2) Arrêt de l'instance déjà installée (mise à jour)
    $running = Get-Process -Name 'Minidisplay' -ErrorAction SilentlyContinue | Where-Object {
        try { $_.Path -eq $ExePath } catch { $false }
    }
    if ($running) {
        Say '  [2/4] Fermeture de Minidisplay en cours d''exécution...'
        $running | Stop-Process -Force
        $running | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue
    } else { Say '  [2/4] Aucune instance à fermer' 'Green' }

    # 3) Copie des fichiers (les réglages et les connexions sont dans %APPDATA%\Minidisplay : conservés)
    Say "  [3/4] Copie dans $TargetDir ..."
    if (Test-Path $TargetDir) { Remove-Item -Path $TargetDir -Recurse -Force }
    New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
    Copy-Item -Path (Join-Path $SourceDir '*') -Destination $TargetDir -Recurse -Force
    # retire la marque « téléchargé » que Windows ajoute aux fichiers d'un zip
    Get-ChildItem -Path $TargetDir -Recurse -File | Unblock-File -ErrorAction SilentlyContinue
    if (-not (Test-Path $ExePath)) { throw 'Minidisplay.exe introuvable après la copie.' }

    # 4) Raccourci et entrée « Applications installées »
    if (-not $NoShortcuts) {
        $programs = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
        $shell = New-Object -ComObject WScript.Shell
        $lnk = $shell.CreateShortcut((Join-Path $programs "$AppName.lnk"))
        $lnk.TargetPath = $ExePath
        $lnk.WorkingDirectory = $TargetDir
        $lnk.IconLocation = "$ExePath,0"
        $lnk.Description = 'Écran de contrôle Minidisplay'
        $lnk.Save()
    }
    if (-not $NoShortcuts -and -not $NoRegistry) {
        $key = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$AppName"
        New-Item -Path $key -Force | Out-Null
        $sizeKb = [int]((Get-ChildItem $TargetDir -Recurse -File | Measure-Object Length -Sum).Sum / 1KB)
        $values = @{
            DisplayName     = $AppName
            DisplayVersion  = $Version
            InstallLocation = $TargetDir
            DisplayIcon     = $ExePath
            UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $TargetDir 'uninstall.ps1')`""
        }
        foreach ($name in $values.Keys) { Set-ItemProperty -Path $key -Name $name -Value $values[$name] }
        Set-ItemProperty -Path $key -Name 'NoModify' -Value 1 -Type DWord
        Set-ItemProperty -Path $key -Name 'NoRepair' -Value 1 -Type DWord
        Set-ItemProperty -Path $key -Name 'EstimatedSize' -Value $sizeKb -Type DWord
    }
    Say '  [4/4] Raccourci du menu Démarrer et désinstallation : OK' 'Green'

    Say ''
    Say "  $AppName est installé." 'Cyan'
    Say '  Pour les températures CPU / GPU : ouvre le menu des options (bouton en bas à gauche de l''écran),'
    Say '  puis « Service des températures » > « Installer le service » (autorisation Windows requise).'

    if (-not $Quiet) {
        Write-Host ''
        $answer = Read-Host '  Lancer Minidisplay maintenant ? (O/n)'
        if ($answer -eq '' -or $answer -match '^[oOyY]') { Start-Process -FilePath $ExePath -WorkingDirectory $TargetDir }
    }
    Pause-Close
    exit 0
}
catch {
    Write-Host ''
    Say "  ERREUR : $($_.Exception.Message)" 'Red'
    Pause-Close
    exit 1
}
