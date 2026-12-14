using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace Minidisplay.Services;

public class StartAppVm : INotifyPropertyChanged
{
    public required string Name { get; init; }
    public required string Path { get; init; }

    private ImageSource? _icon;
    public ImageSource? Icon
    {
        get => _icon;
        set { _icon = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon))); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Liste les applications du menu Démarrer (raccourcis .lnk) pour le sélecteur d'épinglage.</summary>
public static class StartMenuApps
{
    private static readonly string[] Excluded =
        { "uninstall", "désinstall", "desinstall", "readme", "documentation", "manual", "manuel", "aide ", "help", "licen" };

    public static List<StartAppVm> List()
    {
        var folders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs)
        };
        var byName = new Dictionary<string, StartAppVm>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders.Where(Directory.Exists))
        {
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(folder, "*.lnk", SearchOption.AllDirectories); }
            catch { continue; }
            foreach (var f in files)
            {
                var name = System.IO.Path.GetFileNameWithoutExtension(f);
                if (Excluded.Any(x => name.Contains(x, StringComparison.OrdinalIgnoreCase))) continue;
                byName.TryAdd(name, new StartAppVm { Name = name, Path = f });
            }
        }
        return byName.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Exécutable visé par un raccourci (null si introuvable, ex. application du Store).</summary>
    public static string? ResolveTarget(string lnkPath)
    {
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return null;
            dynamic shell = Activator.CreateInstance(type)!;
            dynamic shortcut = shell.CreateShortcut(lnkPath);
            string target = shortcut.TargetPath;
            return string.IsNullOrWhiteSpace(target) ? null : target;
        }
        catch { return null; }
    }
}
