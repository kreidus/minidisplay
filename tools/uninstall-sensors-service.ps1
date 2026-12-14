# Désinstalle le service « Minidisplay Sensors » et supprime ses fichiers.
# Le pilote PawnIO n'est pas touché (pour le retirer : winget uninstall --id namazso.PawnIO).

$ErrorActionPreference = 'Stop'
$ServiceName = 'MinidisplaySensors'
$InstallDir  = Join-Path $env:ProgramFiles 'Minidisplay\Sensors'

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) {
    $exe = (Get-Process -Id $PID).Path
    Start-Process $exe -Verb RunAs -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"")
    exit
}

try {
    if (Get-Service $ServiceName -ErrorAction SilentlyContinue) {
        Stop-Service $ServiceName -Force -ErrorAction SilentlyContinue
        sc.exe delete $ServiceName | Out-Null
        Write-Host "Service supprimé."
        Start-Sleep -Seconds 2
    } else {
        Write-Host "Le service n'est pas installé."
    }
    if (Test-Path $InstallDir) {
        Remove-Item $InstallDir -Recurse -Force
        Write-Host "Fichiers supprimés."
    }
}
catch {
    Write-Host "ERREUR : $($_.Exception.Message)" -ForegroundColor Red
}
Write-Host ""
Read-Host "Appuie sur Entrée pour fermer"
