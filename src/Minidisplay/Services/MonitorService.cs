using Minidisplay.Native;

namespace Minidisplay.Services;

public record MonitorInfo(string Device, int X, int Y, int Width, int Height, bool IsPrimary)
{
    public override string ToString() =>
        $"{Device.TrimStart('\\', '.')}  {Width}×{Height}{(IsPrimary ? " (principal)" : "")}";
}

public static class MonitorService
{
    public static List<MonitorInfo> GetAll()
    {
        var list = new List<MonitorInfo>();
        NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref NativeMethods.RECT r, IntPtr d) =>
        {
            var info = new NativeMethods.MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFOEX>() };
            if (NativeMethods.GetMonitorInfo(h, ref info))
            {
                var m = info.rcMonitor;
                list.Add(new MonitorInfo(info.szDevice, m.Left, m.Top, m.Right - m.Left, m.Bottom - m.Top, (info.dwFlags & 1) != 0));
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>L'écran visé : celui choisi dans les réglages, sinon un 1920x450. Null s'il n'est pas là.</summary>
    public static MonitorInfo? FindTarget(string? preferredDevice)
    {
#if DEBUG
        // Aide aux tests : tant que ce fichier existe, l'écran cible est considéré comme débranché
        var flag = Environment.GetEnvironmentVariable("MINIDISPLAY_NO_SCREEN");
        if (!string.IsNullOrEmpty(flag) && System.IO.File.Exists(flag)) return null;
#endif
        var all = GetAll();
        return all.FirstOrDefault(m => m.Device == preferredDevice)
            ?? all.FirstOrDefault(m => m.Width == 1920 && m.Height == 450);
    }

    /// <summary>L'écran visé, sinon le premier non principal, sinon le principal.</summary>
    public static MonitorInfo Resolve(string? preferredDevice)
    {
        if (FindTarget(preferredDevice) is { } target) return target;
        var all = GetAll();
        return all.FirstOrDefault(m => !m.IsPrimary) ?? all.First();
    }
}
