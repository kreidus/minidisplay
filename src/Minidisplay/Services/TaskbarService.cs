using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Minidisplay.Models;
using Minidisplay.Native;

namespace Minidisplay.Services;

/// <summary>Suit les fenêtres ouvertes et gère les boutons de la barre (épinglés + en cours).</summary>
public class TaskbarService
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);

    private class Group
    {
        public string? Exe;
        public string? Aumid;
        public List<WindowInfo> Wins = new();
    }

    public ObservableCollection<TaskbarItem> Items { get; } = new();

    /// <summary>Pendant un déplacement à la souris : la liste ne bouge plus toute seule.</summary>
    public bool Frozen { get; set; }

    private List<string> _order = new(Settings.Current.TaskbarOrder);

    /// <summary>Retient l'ordre actuel des icônes.</summary>
    public void SaveOrder()
    {
        _order = TaskbarOrder.Merge(Items.Select(i => i.Key).ToList(), _order);
        Settings.Current.TaskbarOrder = _order.Where(TaskbarOrder.IsDurable).ToList();
        Settings.Current.Save();
    }

    private const string AumidPrefix = "aumid:";
    private readonly Dictionary<string, TaskbarItem> _cache = new();
    private readonly List<string> _runningOrder = new();   // ordre d'apparition des applications non épinglées
    private readonly Dictionary<string, string> _nameCache = new();
    private readonly Dictionary<IntPtr, string?> _aumidCache = new();
    private readonly Dictionary<uint, string?> _pathCache = new();

    private static string Norm(string path) => path.ToLowerInvariant();

    /// <summary>Clé de regroupement correspondant à une entrée de la liste des épinglés.</summary>
    private static string KeyOfEntry(string entry) =>
        entry.StartsWith(AumidPrefix, StringComparison.OrdinalIgnoreCase)
            ? "app:" + entry[AumidPrefix.Length..].ToLowerInvariant()
            : Norm(entry);

    // ---------- Énumération ----------

    private static List<WindowInfo> EnumerateWindows(IntPtr self)
    {
        var result = new List<WindowInfo>();
        var cls = new StringBuilder(256);
        NativeMethods.EnumWindows((h, _) =>
        {
            if (h == self || !NativeMethods.IsWindowVisible(h)) return true;
            if (NativeMethods.GetWindow(h, NativeMethods.GW_OWNER) != IntPtr.Zero) return true;

            long ex = (long)NativeMethods.GetWindowLongPtr(h, NativeMethods.GWL_EXSTYLE);
            if ((ex & NativeMethods.WS_EX_TOOLWINDOW) != 0 && (ex & NativeMethods.WS_EX_APPWINDOW) == 0) return true;

            if (NativeMethods.DwmGetWindowAttribute(h, NativeMethods.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                return true;

            int len = NativeMethods.GetWindowTextLength(h);
            if (len == 0) return true;

            GetClassName(h, cls, cls.Capacity);
            if (cls.ToString() is "Progman" or "WorkerW") return true;

            var sb = new StringBuilder(len + 1);
            NativeMethods.GetWindowText(h, sb, sb.Capacity);
            NativeMethods.GetWindowThreadProcessId(h, out uint pid);
            result.Add(new WindowInfo(h, sb.ToString(), pid));
            return true;
        }, IntPtr.Zero);
        return result;
    }

    private string DisplayName(string exePath)
    {
        if (_nameCache.TryGetValue(exePath, out var n)) return n;
        string name;
        try
        {
            var desc = FileVersionInfo.GetVersionInfo(exePath).FileDescription;
            name = string.IsNullOrWhiteSpace(desc) ? Path.GetFileNameWithoutExtension(exePath) : desc.Trim();
        }
        catch { name = Path.GetFileNameWithoutExtension(exePath); }
        return _nameCache[exePath] = name;
    }

    /// <summary>AUMID de la fenêtre, sinon celui du processus (certaines applications ne le posent pas sur leurs fenêtres).</summary>
    private string? AumidOf(IntPtr hwnd, uint pid)
    {
        if (!_aumidCache.TryGetValue(hwnd, out var a))
            _aumidCache[hwnd] = a = ShellInterop.GetWindowAumid(hwnd) ?? NativeMethods.GetProcessAumid(pid);
        return a;
    }

    // ---------- Synchronisation ----------

    public void Refresh(IntPtr self)
    {
        if (Frozen) return;
        var windows = EnumerateWindows(self);
        var foreground = NativeMethods.GetForegroundWindow();

        var live = windows.Select(w => w.Handle).ToHashSet();
        foreach (var stale in _aumidCache.Keys.Where(h => !live.Contains(h)).ToList()) _aumidCache.Remove(stale);

        // Le chemin d'un processus ne change pas : on évite de le redemander à Windows toutes les 500 ms
        var pids = windows.Select(w => w.ProcessId).ToHashSet();
        foreach (var stale in _pathCache.Keys.Where(p => !pids.Contains(p)).ToList()) _pathCache.Remove(stale);

        // Regroupe les fenêtres par application
        var groups = new Dictionary<string, Group>();
        foreach (var w in windows)
        {
            if (!_pathCache.TryGetValue(w.ProcessId, out var exe))
                _pathCache[w.ProcessId] = exe = NativeMethods.GetProcessPath(w.ProcessId);
            string? aumid = null;
            bool uwpHost = exe != null && Path.GetFileName(exe).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);
            bool packaged = exe != null && exe.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase);
            if (uwpHost || packaged) aumid = AumidOf(w.Handle, w.ProcessId);

            string key;
            if (aumid != null) { key = "app:" + aumid.ToLowerInvariant(); exe = null; }
            else if (uwpHost) { key = "hwnd:" + w.Handle; exe = null; }
            else if (exe != null) key = Norm(exe);
            else key = "pid:" + w.ProcessId;

            if (!groups.TryGetValue(key, out var g)) groups[key] = g = new Group { Exe = exe, Aumid = aumid };
            g.Wins.Add(w);
        }

        var pinned = Settings.Current.Pinned;
        var pinnedKeys = pinned.Select(KeyOfEntry).ToList();

        // Ordre voulu : épinglés d'abord, puis les autres dans l'ordre d'apparition
        _runningOrder.RemoveAll(k => !groups.ContainsKey(k));
        foreach (var k in groups.Keys)
            if (!pinnedKeys.Contains(k) && !_runningOrder.Contains(k)) _runningOrder.Add(k);

        var desired = new List<string>(pinnedKeys.Distinct());
        desired.AddRange(_runningOrder);
        desired = TaskbarOrder.Apply(desired, _order);

        var items = new List<TaskbarItem>();
        foreach (var key in desired)
        {
            groups.TryGetValue(key, out var g);

            if (!_cache.TryGetValue(key, out var item))
            {
                string? entry = pinned.FirstOrDefault(p => KeyOfEntry(p) == key);
                bool entryIsAumid = entry != null && entry.StartsWith(AumidPrefix, StringComparison.OrdinalIgnoreCase);
                string? exe = g?.Exe ?? (entry != null && !entryIsAumid ? entry : null);
                string? aumid = g?.Aumid ?? (entryIsAumid ? entry![AumidPrefix.Length..] : null);

                item = new TaskbarItem { Key = key, ExePath = exe, Aumid = aumid };
                if (aumid != null)
                {
                    item.Name = ShellInterop.GetDisplayName(@"shell:AppsFolder\" + aumid) ?? g?.Wins.FirstOrDefault()?.Title ?? "Application";
                    item.Icon = IconHelper.FromAumid(aumid);
                }
                else if (exe != null)
                {
                    item.Name = DisplayName(exe);
                    item.Icon = IconHelper.FromPath(exe);
                }
                else item.Name = g?.Wins.FirstOrDefault()?.Title ?? "Application";

                item.Icon ??= g != null ? IconHelper.FromWindow(g.Wins[0].Handle) : null;
                _cache[key] = item;
            }

            item.IsPinned = pinnedKeys.Contains(key);
            item.Windows = g?.Wins ?? new List<WindowInfo>();
            item.IsActive = g != null && g.Wins.Any(w => w.Handle == foreground);
            items.Add(item);
        }

        // Ne reconstruit la collection que si l'ordre / le contenu a changé (évite le clignotement)
        if (!Items.Select(i => i.Key).SequenceEqual(items.Select(i => i.Key)))
        {
            Items.Clear();
            foreach (var i in items) Items.Add(i);
        }
        foreach (var stale in _cache.Keys.Except(desired).ToList()) _cache.Remove(stale);
    }

    // ---------- Actions ----------

    public static void ActivateWindow(IntPtr hwnd)
    {
        if (NativeMethods.IsIconic(hwnd)) NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
        // L'appui sur Alt autorise SetForegroundWindow depuis une fenêtre non active
        NativeMethods.keybd_event(NativeMethods.VK_MENU, 0, 0, UIntPtr.Zero);
        NativeMethods.SetForegroundWindow(hwnd);
        NativeMethods.keybd_event(NativeMethods.VK_MENU, 0, NativeMethods.KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    /// <summary>Clic gauche : lance, active, réduit ou passe à la fenêtre suivante.</summary>
    public void Click(TaskbarItem item)
    {
        if (!item.IsRunning)
        {
            Launch(item);
            return;
        }

        var fg = NativeMethods.GetForegroundWindow();
        var wins = item.Windows;
        int current = wins.FindIndex(w => w.Handle == fg);

        if (wins.Count == 1)
        {
            if (current == 0 && !NativeMethods.IsIconic(fg)) NativeMethods.ShowWindow(fg, NativeMethods.SW_MINIMIZE);
            else ActivateWindow(wins[0].Handle);
        }
        else
        {
            ActivateWindow(wins[(current + 1) % wins.Count].Handle);   // current = -1 -> première fenêtre
        }
    }

    private static void Launch(TaskbarItem item)
    {
        try
        {
            if (item.Aumid != null)
                Process.Start(new ProcessStartInfo("explorer.exe", @"shell:AppsFolder\" + item.Aumid) { UseShellExecute = true });
            else if (item.ExePath != null)
                Process.Start(new ProcessStartInfo(item.ExePath) { UseShellExecute = true });
        }
        catch { /* chemin invalide ou refusé */ }
    }

    public static void CloseWindows(TaskbarItem item)
    {
        foreach (var w in item.Windows)
            NativeMethods.PostMessage(w.Handle, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    public void TogglePin(TaskbarItem item, IntPtr self)
    {
        var entry = item.PinEntry;
        if (entry == null) return;
        var list = Settings.Current.Pinned;
        int idx = list.FindIndex(p => KeyOfEntry(p) == KeyOfEntry(entry));
        if (idx >= 0) list.RemoveAt(idx); else list.Add(entry);
        Settings.Current.Save();
        Refresh(self);
    }

    /// <summary>Ajoute un exécutable (ou raccourci) à la liste des épinglés.</summary>
    public void Pin(string entry, IntPtr self)
    {
        var list = Settings.Current.Pinned;
        if (list.Any(p => KeyOfEntry(p) == KeyOfEntry(entry))) return;
        list.Add(entry);
        Settings.Current.Save();
        Refresh(self);
    }

    public static void OpenWindowsStartMenu()
    {
        NativeMethods.keybd_event(NativeMethods.VK_LWIN, 0, 0, UIntPtr.Zero);
        NativeMethods.keybd_event(NativeMethods.VK_LWIN, 0, NativeMethods.KEYEVENTF_KEYUP, UIntPtr.Zero);
    }
}
