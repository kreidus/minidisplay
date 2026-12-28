using System.IO;
using System.Text.Json;

namespace Minidisplay.Services;

/// <summary>Réglages enregistrés dans %APPDATA%\Minidisplay\settings.json</summary>
public class Settings
{
    /// <summary>Nom de l'écran cible (ex. \\.\DISPLAY2). Vide = détection auto (1920x450).</summary>
    public string? MonitorDevice { get; set; }

    /// <summary>Chemins des exécutables épinglés dans la barre.</summary>
    public List<string> Pinned { get; set; } = new() { @"C:\Windows\explorer.exe" };

    /// <summary>Tuiles affichées, dans l'ordre, avec leur largeur. Vide = disposition par défaut.</summary>
    public List<TileSlot>? Tiles { get; set; }

    /// <summary>Service de musique choisi (voir MusicServices). Vide = YouTube Music.</summary>
    public string? MusicService { get; set; }

    /// <summary>Services de musique ajoutés par leur adresse.</summary>
    public List<WebSite> CustomMusic { get; set; } = new();

    /// <summary>Tuiles web créées par l'utilisateur.</summary>
    public List<WebSite> WebTiles { get; set; } = new();

    /// <summary>Affiche les zones masquées par la coque (aide au réglage).</summary>
    public bool ShowSafeAreas { get; set; }

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Minidisplay", "settings.json");

    public static Settings Current { get; private set; } = Load();

    private static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { /* fichier corrompu : valeurs par défaut */ }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* non bloquant */ }
    }
}
