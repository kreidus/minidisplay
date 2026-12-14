using System.Runtime.InteropServices;

namespace Minidisplay.Native;

[ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItem
{
    void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
    void GetParent(out IShellItem ppsi);
    [PreserveSig] int GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string name);
    void GetAttributes(uint mask, out uint attrs);
    void Compare(IShellItem psi, uint hint, out int order);
}

[ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItemImageFactory
{
    [PreserveSig] int GetImage(SIZE size, uint flags, out IntPtr phbm);
}

[ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPropertyStore
{
    void GetCount(out uint count);
    void GetAt(uint index, out PROPERTYKEY key);
    void GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
    void SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);
    void Commit();
}

[StructLayout(LayoutKind.Sequential)] internal struct SIZE { public int cx, cy; }
[StructLayout(LayoutKind.Sequential)] internal struct PROPERTYKEY { public Guid fmtid; public uint pid; }
[StructLayout(LayoutKind.Sequential)] internal struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p1; public IntPtr p2; }

internal static class ShellInterop
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out object ppv);

    [DllImport("shell32.dll", PreserveSig = false)]
    private static extern void SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out object ppv);

    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PROPVARIANT pv);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);

    private static readonly Guid IID_IShellItem = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");
    private static readonly Guid IID_IPropertyStore = new("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99");

    private static IShellItem? Open(string parsingName)
    {
        try
        {
            var iid = IID_IShellItem;
            SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out var obj);
            return (IShellItem)obj;
        }
        catch { return null; }
    }

    /// <summary>Handle HBITMAP (32 bits, avec alpha) de l'icône d'un élément du shell. À libérer avec DeleteObject.</summary>
    public static IntPtr GetIconBitmap(string parsingName, int size)
    {
        var item = Open(parsingName);
        if (item is not IShellItemImageFactory factory) return IntPtr.Zero;
        try
        {
            const uint SIIGBF_ICONONLY = 0x4;
            return factory.GetImage(new SIZE { cx = size, cy = size }, SIIGBF_ICONONLY, out var hbm) == 0 ? hbm : IntPtr.Zero;
        }
        catch { return IntPtr.Zero; }
        finally { Marshal.ReleaseComObject(item); }
    }

    public static string? GetDisplayName(string parsingName)
    {
        var item = Open(parsingName);
        if (item == null) return null;
        try { return item.GetDisplayName(0 /* SIGDN_NORMALDISPLAY */, out var name) == 0 ? name : null; }
        catch { return null; }
        finally { Marshal.ReleaseComObject(item); }
    }

    /// <summary>AppUserModelID d'une fenêtre (identifie les applications du Store, WhatsApp, Paramètres…).</summary>
    public static string? GetWindowAumid(IntPtr hwnd)
    {
        try
        {
            var iid = IID_IPropertyStore;
            SHGetPropertyStoreForWindow(hwnd, ref iid, out var obj);
            var store = (IPropertyStore)obj;
            try
            {
                var key = new PROPERTYKEY { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
                store.GetValue(ref key, out var pv);
                string? s = pv.vt == 31 /* VT_LPWSTR */ ? Marshal.PtrToStringUni(pv.p1) : null;
                PropVariantClear(ref pv);
                return string.IsNullOrEmpty(s) ? null : s;
            }
            finally { Marshal.ReleaseComObject(store); }
        }
        catch { return null; }
    }
}
