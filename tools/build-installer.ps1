<#
  Construit l'archive d'installation : dist\Minidisplay-<version>.zip
  - publie l'application et le service des températures avec le runtime .NET inclus (aucun .NET à installer)
  - ajoute le script d'installation (Installer.cmd + install.ps1) et un LISEZMOI
  Usage : pwsh -File tools\build-installer.ps1            (-SkipPublish réutilise la dernière publication)
#>
param(
    [string]$Configuration = 'Release',
    [string]$OutDir,
    [switch]$SkipPublish
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $OutDir) { $OutDir = Join-Path $root 'dist' }
$staging = Join-Path $OutDir 'staging'
$package = Join-Path $staging 'package'
$app = Join-Path $package 'app'

# Version : lue dans le projet
[xml]$proj = Get-Content (Join-Path $root 'src\Minidisplay\Minidisplay.csproj') -Raw
$version = ($proj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1)
if (-not $version) { $version = '1.0.0' }
Write-Host "Version : $version"

if (-not $SkipPublish) {
    if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
    New-Item -ItemType Directory -Path $app -Force | Out-Null

    Write-Host '== Publication de l''application'
    dotnet publish (Join-Path $root 'src\Minidisplay') -c $Configuration -r win-x64 --self-contained true `
        -p:DebugType=None -p:DebugSymbols=false -o $app
    if ($LASTEXITCODE -ne 0) { throw 'La publication de l''application a échoué.' }

    Write-Host '== Publication du service des températures'
    dotnet publish (Join-Path $root 'src\Minidisplay.Sensors') -c $Configuration -r win-x64 --self-contained true `
        -p:DebugType=None -p:DebugSymbols=false -o (Join-Path $app 'Sensors')
    if ($LASTEXITCODE -ne 0) { throw 'La publication du service a échoué.' }
}
if (-not (Test-Path (Join-Path $app 'Minidisplay.exe'))) { throw "Publication introuvable dans $app" }

# Licences des composants redistribués : à la racine du zip et dans l'application installée
foreach ($dest in $package, $app) {
    Copy-Item (Join-Path $root 'THIRD-PARTY-NOTICES.md') $dest -Force
    Copy-Item (Join-Path $root 'licenses') $dest -Recurse -Force
}

# Les scripts sont lus par Windows PowerShell 5.1 : BOM UTF-8 indispensable pour les accents
function Copy-WithBom($from, $to) {
    [IO.File]::WriteAllText($to, [IO.File]::ReadAllText($from, [Text.Encoding]::UTF8), (New-Object Text.UTF8Encoding($true)))
}
Copy-WithBom (Join-Path $PSScriptRoot 'installer\install.ps1')   (Join-Path $package 'install.ps1')
Copy-WithBom (Join-Path $PSScriptRoot 'installer\uninstall.ps1') (Join-Path $app 'uninstall.ps1')

$installerCmd = "@echo off`r`nchcp 65001 >nul`r`npowershell.exe -NoProfile -ExecutionPolicy Bypass -File `"%~dp0install.ps1`" -Version `"$version`"`r`n"
[IO.File]::WriteAllText((Join-Path $package 'Installer.cmd'), $installerCmd, (New-Object Text.ASCIIEncoding))

$readme = @"
Minidisplay $version
====================

INSTALLATION
1. Extrais TOUT le contenu de ce zip dans un dossier (clic droit > Extraire tout).
   Ne lance pas Installer.cmd depuis l'intérieur du zip.
2. Double-clique sur Installer.cmd et suis les indications.
   L'installation se fait pour ton compte, sans droits administrateur :
   dossier %LOCALAPPDATA%\Programs\Minidisplay, raccourci dans le menu Démarrer.

CE QUI EST INCLUS
- Le runtime .NET : rien d'autre à installer pour l'application.
- Le runtime WebView2 (tuiles musique, Discord et web) : déjà présent sur Windows 11 ;
  sinon l'installation le télécharge et l'installe (connexion Internet nécessaire).

TEMPÉRATURES CPU / GPU (facultatif)
Dans l'application : bouton des options (en bas à gauche de l'écran), « Service des températures »,
« Installer le service ». Une autorisation administrateur Windows est demandée une seule fois.

MISE À JOUR
Extrais la nouvelle version et relance Installer.cmd : les réglages et les connexions sont conservés.
Une pastille orange sur le bouton des options signale un service des températures à mettre à jour.

DÉSINSTALLATION
Paramètres Windows > Applications > Minidisplay, ou uninstall.ps1 dans le dossier d'installation.

Remarque : le zip et l'application ne sont pas signés numériquement, Windows (SmartScreen) peut donc
afficher un avertissement au premier lancement.
"@
[IO.File]::WriteAllText((Join-Path $package 'LISEZMOI.txt'), $readme, (New-Object Text.UTF8Encoding($true)))

# Archive
Write-Host '== Archive'
$zip = Join-Path $OutDir "Minidisplay-$version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($package, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

$size = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host ''
Write-Host "Archive : $zip ($size Mo)"
Write-Host "SHA-256 : $((Get-FileHash $zip -Algorithm SHA256).Hash)"
