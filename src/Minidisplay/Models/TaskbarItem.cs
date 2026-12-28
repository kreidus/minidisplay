using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace Minidisplay.Models;

public record WindowInfo(IntPtr Handle, string Title, uint ProcessId);

/// <summary>Un bouton de la barre : application épinglée et/ou en cours d'exécution.</summary>
public class TaskbarItem : INotifyPropertyChanged
{
    public required string Key { get; init; }

    /// <summary>Chemin de l'exécutable (applications classiques).</summary>
    public string? ExePath { get; init; }

    /// <summary>AppUserModelID (applications du Store).</summary>
    public string? Aumid { get; init; }

    /// <summary>Valeur enregistrée dans la liste des épinglés.</summary>
    public string? PinEntry => Aumid != null ? "aumid:" + Aumid : ExePath;

    public string Name { get; set; } = "";

    private ImageSource? _icon;
    public ImageSource? Icon { get => _icon; set => Set(ref _icon, value); }

    private bool _pinned;
    public bool IsPinned { get => _pinned; set => Set(ref _pinned, value); }

    private bool _active;
    public bool IsActive { get => _active; set => Set(ref _active, value); }

    private bool _dragged;
    /// <summary>En train d'être déplacée à la souris.</summary>
    public bool IsDragged { get => _dragged; set => Set(ref _dragged, value); }

    private List<WindowInfo> _windows = new();
    public List<WindowInfo> Windows
    {
        get => _windows;
        set { _windows = value; OnChanged(); OnChanged(nameof(IsRunning)); OnChanged(nameof(ToolTip)); }
    }

    public bool IsRunning => _windows.Count > 0;

    public string ToolTip => _windows.Count switch
    {
        0 => Name,
        1 => string.IsNullOrWhiteSpace(_windows[0].Title) ? Name : _windows[0].Title,
        _ => $"{Name} ({_windows.Count} fenêtres)"
    };

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
    private void Set<T>(ref T field, T value, [CallerMemberName] string? n = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnChanged(n);
    }
}
