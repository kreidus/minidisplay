# Installe le service « Minidisplay Sensors » (lecture des températures CPU / GPU, en administrateur).
# À lancer une seule fois : clic droit > Exécuter avec PowerShell, ou   pwsh -File .\tools\install-sensors-service.ps1
# Le script demande l'élévation (UAC) lui-même. Minidisplay, lui, reste en mode normal.

$ErrorActionPreference = 'Stop'
$ServiceName = 'MinidisplaySensors'
$InstallDir  = Join-Path $env:ProgramFiles 'Minidisplay\Sensors'
$Project     = Join-Path $PSScriptRoot '..\src\Minidisplay.Sensors'

# --- Élévation ---------------------------------------------------------------------------
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) {
    Write-Host "Demande des droits administrateur..."
    $exe = (Get-Process -Id $PID).Path
    Start-Process $exe -Verb RunAs -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"")
    exit
}

try {
    # --- Pilote PawnIO (lecture des températures du processeur) --------------------------
    # Pilote open source signé, nécessaire à LibreHardwareMonitor pour lire les registres du processeur.
    $pawn = winget list --id namazso.PawnIO --exact --accept-source-agreements 2>&1 | Out-String
    if ($pawn -notmatch 'PawnIO') {
        Write-Host ""
        Write-Host "Le pilote PawnIO n'est pas installé. Sans lui, seules les températures GPU seront lues."
        $rep = Read-Host "Installer PawnIO avec winget ? (O/n)"
        if ($rep -eq '' -or $rep -match '^[oOyY]') {
            winget install --id namazso.PawnIO --exact --accept-package-agreements --accept-source-agreements
        }
    } else {
        Write-Host "Pilote PawnIO déjà installé."
    }

    # --- Arrêt d'une version précédente ---------------------------------------------------
    if (Get-Service $ServiceName -ErrorAction SilentlyContinue) {
        Write-Host "Arrêt du service existant..."
        Stop-Service $ServiceName -Force -ErrorAction SilentlyContinue
        sc.exe delete $ServiceName | Out-Null
        Start-Sleep -Seconds 2
    }

    # --- Publication dans Program Files (dossier réservé aux administrateurs) ---------------
    # Le service tourne en compte système : il ne doit pas exécuter de code situé dans un dossier modifiable par l'utilisateur.
    Write-Host "Compilation et copie vers $InstallDir ..."
    # Sans -r win-x64 : avec un identifiant d'exécution, les fichiers sont aplatis et LibreHardwareMonitor échoue
    # au démarrage (ArgumentNullException 'identity' dans Mutexes.Open).
    dotnet publish $Project -c Release -o $InstallDir | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "La compilation du service a échoué." }

    # --- Création du service ------------------------------------------------------------------
    $bin = Join-Path $InstallDir 'Minidisplay.Sensors.exe'
    sc.exe create $ServiceName binPath= "`"$bin`"" start= auto obj= LocalSystem DisplayName= "Minidisplay Sensors" | Out-Null
    sc.exe description $ServiceName "Lit les températures CPU/GPU et les publie en lecture seule pour Minidisplay." | Out-Null
    sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/30000// | Out-Null
    Start-Service $ServiceName

    Start-Sleep -Seconds 3
    $svc = Get-Service $ServiceName
    Write-Host ""
    Write-Host "Service '$ServiceName' : $($svc.Status) (démarrage automatique)."
    Write-Host "Relance Minidisplay : les températures apparaissent dans quelques secondes."
}
catch {
    Write-Host ""
    Write-Host "ERREUR : $($_.Exception.Message)" -ForegroundColor Red
}
Write-Host ""
Read-Host "Appuie sur Entrée pour fermer"
