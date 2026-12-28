using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Minidisplay.Services;

public enum SensorServiceState { NotInstalled, Stopped, Running }

/// <summary>État des composants qui tournent dans le service : le pilote PawnIO (via winget) et la bibliothèque LibreHardwareMonitor.</summary>
public sealed record ComponentStatus(string? PawnIoInstalled, string? PawnIoAvailable, string? LibraryBundled, string? LibraryLatest)
{
    /// <summary>Une version plus récente de PawnIO existe dans winget.</summary>
    public bool PawnIoUpdate => PawnIoInstalled != null && PawnIoAvailable != null;

    /// <summary>Une version plus récente de LibreHardwareMonitor existe sur NuGet (à intégrer par une nouvelle version de Minidisplay).</summary>
    public bool LibraryUpdate =>
        Version.TryParse(LibraryLatest, out var latest) && Version.TryParse(LibraryBundled, out var current) && latest > current;
}

/// <summary>
/// Installe / désinstalle le service « Minidisplay Sensors » (lecture des températures).
/// L'application reste en mode normal : pour installer, elle relance son propre exécutable avec les droits
/// administrateur (fenêtre UAC) et l'argument --install-sensors ou --uninstall-sensors. Cette instance élevée
/// n'ouvre aucune fenêtre, fait le travail puis se ferme.
/// </summary>
public static class SensorServiceInstaller
{
    public const string ServiceName = "MinidisplaySensors";
    private const string PawnIoId = "namazso.PawnIO";

    private const string Resource = "sensors/Minidisplay.Sensors.exe";      // le service, intégré à Minidisplay.exe
    private const string ExeName = "Minidisplay.Sensors.exe";

    public static bool SourceAvailable => typeof(SensorServiceInstaller).Assembly.GetManifestResourceInfo(Resource) != null;

    private static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Minidisplay", "Sensors");
    // Écrit par l'instance élevée : un dossier réservé aux administrateurs, pour qu'on ne puisse pas y glisser un lien
    private static string LogPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Minidisplay", "sensors-install.log");

    // ---------- Côté application (mode normal) ----------

    /// <summary>Version du service livré avec cette application.</summary>
    public static Version? BundledVersion => Version.TryParse(Metadata("SensorsVersion"), out var v) ? new Version(v.Major, v.Minor, Math.Max(v.Build, 0), 0) : null;

    private static string? Metadata(string key) => typeof(SensorServiceInstaller).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value;

    /// <summary>Version du service installé (lue dans Program Files, lisible sans droits particuliers).</summary>
    public static Version? InstalledVersion => ReadVersion(Path.Combine(InstallDir, ExeName));

    /// <summary>Vrai si un service est installé et que l'application en embarque une version plus récente.</summary>
    public static bool UpdateAvailable(SensorServiceState state)
    {
        if (state == SensorServiceState.NotInstalled) return false;
        var bundled = BundledVersion;
        if (bundled == null) return false;               // rien à installer
        var installed = InstalledVersion;
        return installed == null || bundled > installed; // fichiers installés illisibles : on propose de réparer
    }

    // ---------- Mises à jour des composants du service (PawnIO, LibreHardwareMonitor) ----------

    private static readonly Regex VersionRx = new(@"\d+(?:\.\d+)+", RegexOptions.Compiled);

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Minidisplay");   // aucune donnée personnelle dans la requête
        return http;
    }

    /// <summary>Bloquant (winget + réseau) : à appeler hors du thread de l'interface. N'installe rien.</summary>
    public static ComponentStatus CheckComponents()
    {
        var (pawnInstalled, pawnAvailable) = CheckPawnIo();
        return new ComponentStatus(pawnInstalled, pawnAvailable, BundledLibraryVersion(), LatestLibraryVersion());
    }

    /// <summary>
    /// Versions de PawnIO vues par winget. Seules les commandes « list » sont utilisées :
    /// elles ne modifient rien (contrairement à « winget upgrade --id », qui installerait la mise à jour).
    /// </summary>
    private static (string? Installed, string? Available) CheckPawnIo()
    {
        try
        {
            var (_, listed) = Run("winget.exe", $"list --id {PawnIoId} --exact --accept-source-agreements", 60_000);
            var installed = VersionsOnPawnIoLine(listed).FirstOrDefault();
            if (installed == null) return (null, null);          // PawnIO absent

            var (_, upgrades) = Run("winget.exe", $"list --upgrade-available --id {PawnIoId} --exact --accept-source-agreements", 60_000);
            // Ligne présente seulement s'il y a une mise à jour : « Nom  ID  Version  Disponible  Source »
            var versions = VersionsOnPawnIoLine(upgrades).ToList();
            return (installed, versions.Count >= 2 ? versions[1] : null);
        }
        catch { return (null, null); }                           // winget introuvable ou hors ligne
    }

    private static IEnumerable<string> VersionsOnPawnIoLine(string wingetOutput)
    {
        var line = wingetOutput.Split('\n').FirstOrDefault(l => l.Contains(PawnIoId, StringComparison.OrdinalIgnoreCase));
        return line == null ? Enumerable.Empty<string>() : VersionRx.Matches(line).Select(m => m.Value);
    }

    private static string? BundledLibraryVersion() => Metadata("LhmVersion");

    private static string? LatestLibraryVersion()
    {
        try
        {
            using var http = CreateHttp();
            using var doc = JsonDocument.Parse(http.GetStringAsync("https://api.nuget.org/v3-flatcontainer/librehardwaremonitorlib/index.json").GetAwaiter().GetResult());
            return doc.RootElement.GetProperty("versions").EnumerateArray()
                .Select(v => v.GetString() ?? "")
                .Where(v => v.Length > 0 && !v.Contains('-'))     // versions stables seulement
                .Select(v => Version.TryParse(v, out var ver) ? ver : null)
                .Where(v => v != null).Max()?.ToString();
        }
        catch { return null; }
    }

    private static Version? ReadVersion(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            return Version.TryParse(FileVersionInfo.GetVersionInfo(path).FileVersion, out var v) ? v : null;
        }
        catch { return null; }
    }

    public static SensorServiceState GetState()
    {
        var (code, output) = Run("sc.exe", $"query {ServiceName}", 10_000);
        if (code != 0) return SensorServiceState.NotInstalled;
        return output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase) ? SensorServiceState.Running : SensorServiceState.Stopped;
    }

    /// <summary>Lance l'installation ou la désinstallation avec élévation (UAC) et attend la fin.</summary>
    public static Task<(bool Ok, string Message)> RunElevatedAsync(bool install) =>
        RunElevatedAsync(install ? "--install-sensors" : "--uninstall-sensors");

    /// <summary>Met à jour le pilote PawnIO (winget) avec élévation, en arrêtant puis relançant le service.</summary>
    public static Task<(bool Ok, string Message)> UpdatePawnIoAsync() => RunElevatedAsync("--update-pawnio");

    private static Task<(bool Ok, string Message)> RunElevatedAsync(string arg) => Task.Run(() =>
    {
        try
        {
            string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Chemin de l'application introuvable");
            // Lancé par « dotnet Minidisplay.dll » : on relance dotnet avec la DLL
            if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                arg = $"\"{Path.Combine(AppContext.BaseDirectory, "Minidisplay.dll")}\" {arg}";

            using var p = Process.Start(new ProcessStartInfo(exe, arg) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })
                          ?? throw new InvalidOperationException("Le processus n'a pas démarré");
            p.WaitForExit();

            var notes = ReadLogNotes();
            if (p.ExitCode == 0)
                return (true, notes.Length == 0 ? "" : notes);
            return (false, notes.Length == 0 ? $"L'opération a échoué (code {p.ExitCode})." : notes);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return (false, "Autorisation refusée : rien n'a été modifié.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    });

    /// <summary>Erreurs et avertissements écrits par l'instance élevée.</summary>
    private static string ReadLogNotes()
    {
        try
        {
            var lines = File.ReadAllLines(LogPath)
                .Where(l => l.Contains("ERREUR") || l.Contains("AVERTISSEMENT"))
                .Select(l => l[(l.IndexOf(' ') + 1)..].Trim());   // sans l'heure
            return string.Join("\n", lines);
        }
        catch { return ""; }
    }

    // ---------- Côté instance élevée (aucune fenêtre) ----------

    /// <summary>Appelé au démarrage avec --install-sensors / --uninstall-sensors. Renvoie le code de sortie du processus.</summary>
    public static int RunElevated(string arg)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.WriteAllText(LogPath, "", Encoding.UTF8);
        }
        catch { /* le journal est facultatif */ }

        if (!IsAdministrator())
        {
            Log("ERREUR : droits administrateur manquants.");
            return 5;
        }

        try
        {
            switch (arg)
            {
                case "--install-sensors": Install(); break;
                case "--uninstall-sensors": Uninstall(); break;
                case "--update-pawnio": UpdatePawnIo(); break;
                default: throw new InvalidOperationException("Opération inconnue : " + arg);
            }
            return 0;
        }
        catch (Exception ex)
        {
            Log("ERREUR : " + ex.Message);
            return 1;
        }
    }

    private static bool IsAdministrator()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static void Install()
    {
        if (!SourceAvailable) throw new InvalidOperationException("Le service n'est pas inclus dans cette version de Minidisplay.");

        StopAndDelete();

        // Écrit directement dans Program Files, depuis l'exe en cours d'exécution : le service (compte système) ne doit
        // pas exécuter de code d'un dossier modifiable par l'utilisateur, et rien ne transite par un tel dossier
        Log("Copie du service vers " + InstallDir);
        DeleteDirectory(InstallDir);
        ExtractService(Path.Combine(InstallDir, ExeName));

        EnsurePawnIo();

        string bin = Path.Combine(InstallDir, ExeName);
        Check(Run("sc.exe", $"create {ServiceName} binPath= \"\\\"{bin}\\\"\" start= auto obj= LocalSystem DisplayName= \"Minidisplay Sensors\"", 15_000), "Création du service");
        Run("sc.exe", $"description {ServiceName} \"Lit les températures CPU/GPU et les publie en lecture seule pour Minidisplay.\"", 10_000);
        Run("sc.exe", $"failure {ServiceName} reset= 86400 actions= restart/5000/restart/30000//", 10_000);
        Check(Run("sc.exe", $"start {ServiceName}", 20_000), "Démarrage du service");

        for (int i = 0; i < 20 && GetState() != SensorServiceState.Running; i++) Thread.Sleep(500);
        if (GetState() != SensorServiceState.Running) throw new InvalidOperationException("Le service est installé mais ne démarre pas.");
        Log("Service démarré.");
    }

    private static void Uninstall()
    {
        StopAndDelete();
        DeleteDirectory(InstallDir);
        Log("Service désinstallé (le pilote PawnIO est conservé).");
    }

    /// <summary>Le pilote est utilisé par le service : on arrête le service, on met à jour avec winget, puis on le relance.</summary>
    private static void UpdatePawnIo()
    {
        bool wasRunning = GetState() == SensorServiceState.Running;
        if (wasRunning)
        {
            Log("Arrêt du service pour mettre à jour le pilote");
            Run("sc.exe", $"stop {ServiceName}", 15_000);
            for (int i = 0; i < 30 && GetState() == SensorServiceState.Running; i++) Thread.Sleep(500);
        }

        try
        {
            Log("Mise à jour du pilote PawnIO avec winget...");
            var (code, output) = Run("winget.exe", $"upgrade --id {PawnIoId} --exact --silent --accept-package-agreements --accept-source-agreements", 240_000);
            if (code != 0) throw new InvalidOperationException($"winget a échoué (code {code}) {output.Trim()}");
            Log("Pilote PawnIO mis à jour.");
        }
        catch (Win32Exception)
        {
            throw new InvalidOperationException("winget est introuvable.");
        }
        finally
        {
            if (wasRunning)
            {
                Run("sc.exe", $"start {ServiceName}", 20_000);
                Log("Service relancé.");
            }
        }
    }

    private static void StopAndDelete()
    {
        if (GetState() == SensorServiceState.NotInstalled) return;

        Log("Arrêt du service existant");
        Run("sc.exe", $"stop {ServiceName}", 15_000);
        for (int i = 0; i < 30 && GetState() == SensorServiceState.Running; i++) Thread.Sleep(500);

        Run("sc.exe", $"delete {ServiceName}", 15_000);
        for (int i = 0; i < 20 && GetState() != SensorServiceState.NotInstalled; i++) Thread.Sleep(500);
    }

    /// <summary>Pilote open source nécessaire à la lecture des températures du processeur. Son absence n'empêche pas l'installation.</summary>
    private static void EnsurePawnIo()
    {
        try
        {
            var (code, output) = Run("winget.exe", $"list --id {PawnIoId} --exact --accept-source-agreements", 60_000);
            if (code == 0 && output.Contains("PawnIO", StringComparison.OrdinalIgnoreCase))
            {
                Log("Pilote PawnIO déjà installé.");
                return;
            }

            Log("Installation du pilote PawnIO avec winget...");
            var (icode, ioutput) = Run("winget.exe", $"install --id {PawnIoId} --exact --silent --accept-package-agreements --accept-source-agreements", 240_000);
            if (icode == 0) Log("Pilote PawnIO installé.");
            else Log($"AVERTISSEMENT : PawnIO n'a pas pu être installé (winget code {icode}). Seules les températures GPU seront lues.");
        }
        catch (Win32Exception)
        {
            Log("AVERTISSEMENT : winget est introuvable. Installe PawnIO à la main pour lire la température du processeur.");
        }
    }

    // ---------- Utilitaires ----------

    private static void Check((int Code, string Output) result, string step)
    {
        if (result.Code != 0) throw new InvalidOperationException($"{step} : échec (code {result.Code}) {result.Output.Trim()}");
    }

    private static (int Code, string Output) Run(string file, string args, int timeoutMs)
    {
        using var p = Process.Start(new ProcessStartInfo(file, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        })!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs))
        {
            try { p.Kill(true); } catch { }
            return (-1, "délai dépassé");
        }
        p.WaitForExit();
        return (p.ExitCode, stdout.Result + stderr.Result);
    }

    private static void DeleteDirectory(string dir)
    {
        for (int i = 0; i < 10 && Directory.Exists(dir); i++)
        {
            try { Directory.Delete(dir, true); }
            catch { Thread.Sleep(500); }   // fichiers encore verrouillés par le service qui s'arrête
        }
        if (Directory.Exists(dir)) throw new IOException("Impossible de supprimer " + dir);
    }

    private static void ExtractService(string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using var source = typeof(SensorServiceInstaller).Assembly.GetManifestResourceStream(Resource)!;
        using var target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
        source.CopyTo(target);
    }

    private static void Log(string message)
    {
        try { File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss} {message}{Environment.NewLine}", Encoding.UTF8); }
        catch { }
    }
}
