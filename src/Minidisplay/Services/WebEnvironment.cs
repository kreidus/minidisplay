using System.IO;
using Microsoft.Web.WebView2.Core;

namespace Minidisplay.Services;

/// <summary>
/// Environnement WebView2 partagé par les modules web (YouTube Music, Discord) :
/// un seul processus navigateur et un seul profil (connexions conservées entre deux lancements), donc moins de mémoire.
/// Les options doivent être identiques pour tous les modules, sinon WebView2 refuse de partager le profil.
/// </summary>
public static class WebEnvironment
{
    private static Task<CoreWebView2Environment>? _env;

    public static Task<CoreWebView2Environment> GetAsync()
    {
        if (_env is { IsFaulted: true }) _env = null;
        return _env ??= CreateAsync();
    }

    /// <summary>Le processus navigateur a disparu : les prochaines pages repartent d'un environnement neuf.</summary>
    public static void Reset() => _env = null;

    private static Task<CoreWebView2Environment> CreateAsync()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Minidisplay", "WebView2");
        // --disable-gpu : pas de processus graphique accéléré (≈ 100 Mo économisés) ; l'autoplay permet la voix et la musique sans clic préalable
        var options = new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required --disable-gpu");
        return CoreWebView2Environment.CreateAsync(null, dir, options);
    }
}
