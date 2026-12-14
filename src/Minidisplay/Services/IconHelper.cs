using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Minidisplay.Native;

namespace Minidisplay.Services;

public static class IconHelper
{
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")]
    private static extern IntPtr GetClassLongPtr(IntPtr hWnd, int index);

    private static ImageSource? FromHIcon(IntPtr hIcon)
    {
        if (hIcon == IntPtr.Zero) return null;
        try
        {
            var src = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        catch { return null; }
    }

    /// <summary>Icône 64 px (avec transparence) d'un élément du shell : fichier, raccourci ou "shell:AppsFolder\AUMID".</summary>
    private static ImageSource? FromShell(string parsingName)
    {
        var hbm = ShellInterop.GetIconBitmap(parsingName, 64);
        if (hbm == IntPtr.Zero) return null;
        try
        {
            var src = Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        catch { return null; }
        finally { ShellInterop.DeleteObject(hbm); }
    }

    /// <summary>Application du Store (WhatsApp, Paramètres…) identifiée par son AppUserModelID.</summary>
    public static ImageSource? FromAumid(string aumid) => FromShell(@"shell:AppsFolder\" + aumid);

    /// <summary>Icône d'un exécutable ou d'un raccourci.</summary>
    public static ImageSource? FromPath(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        return FromShell(path) ?? FromExe(path);
    }

    /// <summary>Icône 32 px via SHGetFileInfo (repli).</summary>
    public static ImageSource? FromExe(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        var info = new NativeMethods.SHFILEINFO();
        var res = NativeMethods.SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info),
            NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON);
        if (res == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;
        try { return FromHIcon(info.hIcon); }
        finally { NativeMethods.DestroyIcon(info.hIcon); }
    }

    /// <summary>Icône fournie par la fenêtre elle-même (dernier recours).</summary>
    public static ImageSource? FromWindow(IntPtr hwnd)
    {
        const uint WM_GETICON = 0x007F;
        const uint SMTO_ABORTIFHUNG = 0x0002;
        foreach (var kind in new[] { 1 /* big */, 2 /* small2 */, 0 /* small */ })
        {
            SendMessageTimeout(hwnd, WM_GETICON, (IntPtr)kind, IntPtr.Zero, SMTO_ABORTIFHUNG, 100, out var h);
            var img = FromHIcon(h);
            if (img != null) return img;
        }
        return FromHIcon(GetClassLongPtr(hwnd, -14 /* GCLP_HICON */));
    }
}
