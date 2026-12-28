namespace Minidisplay.Services;

/// <summary>Un site web nommé : service de musique ou tuile web.</summary>
public sealed class WebSite
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";

    public WebSite() { }
    public WebSite(string id, string name, string url) { Id = id; Name = name; Url = url; }

    /// <summary>
    /// Adresse saisie par l'utilisateur : « https:// » est ajouté s'il manque. Null si ce n'est pas une adresse web
    /// (seuls http et https sont acceptés).
    /// </summary>
    public static string? NormalizeUrl(string? input)
    {
        var text = input?.Trim() ?? "";
        if (text.Length == 0 || text.Any(char.IsWhiteSpace)) return null;
        // Sans « http(s):// » : les appareils du réseau local sont le plus souvent en http, le reste en https
        if (!text.Contains("://")) text = (IsLocal(text.Split('/', ':')[0]) ? "http://" : "https://") + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
        if (!uri.Host.Contains('.') && uri.Host != "localhost") return null;
        return uri.AbsoluteUri;
    }

    /// <summary>localhost, nom en « .local » ou adresse IP privée.</summary>
    private static bool IsLocal(string host)
    {
        if (host == "localhost" || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)) return true;
        var p = host.Split('.').Select(x => int.TryParse(x, out var n) ? n : -1).ToArray();
        if (p.Length != 4 || p.Any(n => n < 0 || n > 255)) return false;
        return p[0] == 10 || p[0] == 127 || (p[0] == 192 && p[1] == 168) || (p[0] == 172 && p[1] is >= 16 and <= 31);
    }
}

/// <summary>Services de musique proposés d'office par la tuile Musique.</summary>
public static class MusicServices
{
    public static readonly IReadOnlyList<WebSite> BuiltIn = new WebSite[]
    {
        new("ytmusic", "YouTube Music", "https://music.youtube.com"),
        new("spotify", "Spotify", "https://open.spotify.com"),
        new("deezer", "Deezer", "https://www.deezer.com"),
        new("apple", "Apple Music", "https://music.apple.com"),
        new("amazon", "Amazon Music", "https://music.amazon.fr"),
        new("soundcloud", "SoundCloud", "https://soundcloud.com"),
        new("tidal", "Tidal", "https://listen.tidal.com"),
        new("qobuz", "Qobuz", "https://play.qobuz.com"),
    };

    public static IEnumerable<WebSite> All => BuiltIn.Concat(Settings.Current.CustomMusic);

    public static WebSite Current => All.FirstOrDefault(s => s.Id == Settings.Current.MusicService) ?? BuiltIn[0];
}
