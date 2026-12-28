using System.IO;
using System.Text.Json;

namespace Minidisplay.Services;

/// <summary>Réglages enregistrés dans %APPDATA%\Minidisplay\settings.json</summary>
public class Settings
{
    /// <summary>Nom de l'écran cible (ex. \\.\DISPLAY2). Vide = détection auto (1920x450).</summary>
    public string? MonitorDevice { get; set; }

    /// <summary>L'écran cible a déjà été trouvé une fois : s'il disparaît, Minidisplay se réduit au lieu d'en couvrir un autre.</summary>
    public bool ScreenKnown { get; set; }

    /// <summary>Installer sans demander une nouvelle version trouvée au démarrage.</summary>
    public bool AutoUpdate { get; set; }

    /// <summary>Ordre des icônes de la barre, tel que rangé à la souris (vide : épinglées puis en cours).</summary>
    public List<string> TaskbarOrder { get; set; } = new();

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

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Minidisplay", "settings.json");

    public static Settings Current { get; private set; } = Load();

    private static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
                s.Pinned ??= new();
                s.CustomMusic ??= new();
                s.WebTiles ??= new();
                s.TaskbarOrder ??= new();
                return s;
            }
        }
        catch (Exception ex)
        {
            // Fichier abîmé : on le met de côté avant de repartir des valeurs par défaut, pour pouvoir le récupérer
            var copy = Path.ChangeExtension(FilePath, $".abime-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            try { File.Copy(FilePath, copy, overwrite: true); } catch { /* illisible */ }
            ErrorLog.Write($"Réglages illisibles, valeurs par défaut reprises. Copie : {copy}", ex);
        }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            // Écriture à côté puis remplacement : une coupure ne laisse jamais un fichier à moitié écrit
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex) { ErrorLog.Write("Réglages non enregistrés", ex); }
    }
}
