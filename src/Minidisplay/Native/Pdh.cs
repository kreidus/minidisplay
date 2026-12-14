using System.Runtime.InteropServices;

namespace Minidisplay.Native;

/// <summary>
/// Accès aux compteurs de performance Windows (PDH) avec les noms anglais : fonctionne quelle que soit
/// la langue du système (les noms français « Informations sur le processeur » etc. ne sont pas utilisés).
/// </summary>
internal sealed class PdhQuery : IDisposable
{
    private const uint PDH_FMT_DOUBLE = 0x00000200;
    private const uint PDH_FMT_NOCAP100 = 0x00008000;
    private const uint PDH_MORE_DATA = 0x800007D2;

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PdhItem
    {
        [FieldOffset(0)] public IntPtr Name;
        [FieldOffset(8)] public uint Status;
        [FieldOffset(16)] public double Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bufferSize, ref uint itemCount, IntPtr buffer);

    private IntPtr _query;

    public PdhQuery()
    {
        if (PdhOpenQueryW(null, IntPtr.Zero, out _query) != 0) _query = IntPtr.Zero;
    }

    /// <summary>Ajoute un compteur (chemin anglais, instance * autorisée). Retourne 0 si le compteur n'existe pas.</summary>
    public IntPtr Add(string englishPath) =>
        _query != IntPtr.Zero && PdhAddEnglishCounterW(_query, englishPath, IntPtr.Zero, out var c) == 0 ? c : IntPtr.Zero;

    public void Collect()
    {
        if (_query != IntPtr.Zero) PdhCollectQueryData(_query);
    }

    /// <summary>Valeurs (instance → valeur) d'un compteur. Vide si aucune instance n'est disponible.</summary>
    public List<(string Instance, double Value)> Read(IntPtr counter, bool noCap100 = false)
    {
        var result = new List<(string, double)>();
        if (counter == IntPtr.Zero) return result;

        uint format = PDH_FMT_DOUBLE | (noCap100 ? PDH_FMT_NOCAP100 : 0);
        uint size = 0, count = 0;
        uint status = PdhGetFormattedCounterArrayW(counter, format, ref size, ref count, IntPtr.Zero);
        if (status != PDH_MORE_DATA || size == 0) return result;

        IntPtr buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            status = PdhGetFormattedCounterArrayW(counter, format, ref size, ref count, buffer);
            if (status != 0) return result;
            int stride = Marshal.SizeOf<PdhItem>();
            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<PdhItem>(buffer + i * stride);
                if (item.Status != 0 && item.Status != 0x00000001 /* PDH_CSTATUS_NEW_DATA */) continue;
                result.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value));
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return result;
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero) { PdhCloseQuery(_query); _query = IntPtr.Zero; }
    }
}
