using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Minidisplay.Services;

/// <summary>Une version plus récente publiée sur GitHub.</summary>
public sealed record AppRelease(Version Version, string PageUrl, string ExeUrl, long Size, string Sha256);

/// <summary>
/// Met à jour Minidisplay depuis les releases GitHub du projet : télécharge Minidisplay.exe à côté de l'exe en cours,
/// vérifie son empreinte SHA-256, échange les deux fichiers et redémarre. Windows permet de renommer un exe en cours
/// d'exécution : l'ancien devient « .old » et est effacé au lancement suivant. La recherche ne transmet que le nom
/// « Minidisplay ».
/// </summary>
public static class AppUpdater
{
    private const string Repository = "kreidus/minidisplay";
    private const string AssetName = "Minidisplay.exe";
    public const string ReleasesPage = "https://github.com/" + Repository + "/releases";

    public static Version Current { get; } = Trim(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0));

    /// <summary>Seul un Minidisplay.exe publié se met à jour lui-même (pas une compilation de développement).</summary>
    public static bool Supported
    {
        get
        {
            if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase)) return false;
#if DEBUG
            return TestUrl != null;
#else
            return true;
#endif
        }
    }

#if DEBUG
    // Aide aux tests : fausse release servie en local
    private static string? TestUrl => Environment.GetEnvironmentVariable("MINIDISPLAY_UPDATE_URL") is { Length: > 0 } url ? url : null;
#endif

    private static string Target => Environment.ProcessPath ?? throw new InvalidOperationException("Chemin de l'application introuvable");
    private static string NewPath => Target + ".new";
    private static string OldPath => Target + ".old";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Minidisplay");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    private static Version Trim(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    private static string ApiUrl
    {
        get
        {
#if DEBUG
            if (TestUrl != null) return TestUrl;
#endif
            return "https://api.github.com/repos/" + Repository + "/releases/latest";
        }
    }

    private static bool IsTrustedDownload(string url)
    {
#if DEBUG
        if (TestUrl != null && url.StartsWith("http://localhost:", StringComparison.Ordinal)) return true;
#endif
        return url.StartsWith("https://github.com/" + Repository + "/releases/download/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>La version plus récente que celle-ci, ou null si l'application est à jour. Lève si GitHub ne répond pas.</summary>
    public static async Task<AppRelease?> CheckAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(ApiUrl, timeout.Token));
        var release = doc.RootElement;

        string tag = release.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var parsed)) return null;
        var version = Trim(parsed);
        if (version <= Current) return null;

        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (!string.Equals(asset.GetProperty("name").GetString(), AssetName, StringComparison.OrdinalIgnoreCase)) continue;
            string url = asset.GetProperty("browser_download_url").GetString() ?? "";
            string digest = asset.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
            if (!IsTrustedDownload(url) || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) return null;
            string page = release.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
            if (!page.StartsWith(ReleasesPage, StringComparison.OrdinalIgnoreCase)) page = ReleasesPage;
            return new AppRelease(version, page, url, asset.GetProperty("size").GetInt64(), digest[7..]);
        }
        return null;     // release sans Minidisplay.exe : rien à proposer
    }

    /// <summary>
    /// Télécharge et vérifie la nouvelle version, la met à la place de l'exe en cours et la lance. L'appelant doit
    /// fermer l'application juste après : la nouvelle instance attend sa fin avant de s'afficher.
    /// </summary>
    public static async Task InstallAsync(AppRelease release, IProgress<int> progress)
    {
        var part = NewPath + ".part";
        try
        {
            using (var response = await Http.GetAsync(release.ExeUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                await using var source = await response.Content.ReadAsStreamAsync();
                await using var target = File.Create(part);
                var buffer = new byte[128 * 1024];
                long total = 0;
                int read, last = -1;
                while ((read = await source.ReadAsync(buffer)) > 0)
                {
                    total += read;
                    if (total > release.Size) throw new InvalidDataException("Le fichier reçu est plus gros qu'annoncé.");
                    await target.WriteAsync(buffer.AsMemory(0, read));
                    int percent = (int)(total * 100 / Math.Max(release.Size, 1));
                    if (percent != last) progress.Report(last = percent);
                }
            }

            string hash;
            await using (var stream = File.OpenRead(part))
                hash = Convert.ToHexString(await SHA256.HashDataAsync(stream));
            if (!hash.Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("L'empreinte du fichier reçu ne correspond pas à celle annoncée par GitHub.");
            File.Move(part, NewPath, overwrite: true);
        }
        finally
        {
            try { File.Delete(part); } catch { /* déjà déplacé, ou dossier protégé */ }
        }

        if (File.Exists(OldPath)) File.Delete(OldPath);
        File.Move(Target, OldPath);
        try
        {
            File.Move(NewPath, Target);
            var start = new ProcessStartInfo(Target) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Target)! };
            start.ArgumentList.Add("--after-update");
            start.ArgumentList.Add(Environment.ProcessId.ToString());
            using var process = Process.Start(start) ?? throw new InvalidOperationException("La nouvelle version n'a pas démarré.");
        }
        catch
        {
            // On remet l'ancienne version en place : l'application reste utilisable
            File.Move(OldPath, Target, overwrite: true);
            throw;
        }
    }

    /// <summary>Efface ce qu'une mise à jour précédente a laissé.</summary>
    public static void CleanUp()
    {
        if (Environment.ProcessPath == null) return;
        foreach (var file in new[] { OldPath, NewPath, NewPath + ".part" })
            try { File.Delete(file); } catch { /* encore utilisé, ou absent */ }
    }
}
