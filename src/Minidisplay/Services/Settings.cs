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
