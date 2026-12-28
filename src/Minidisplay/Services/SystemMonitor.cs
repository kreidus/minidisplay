using System.Runtime.InteropServices;
using Microsoft.Win32;
using Minidisplay.Native;

namespace Minidisplay.Services;

public record SystemSnapshot(
    double CpuLoad, double? CpuGhz, double? CpuTempC,
    double GpuLoad, double GpuMemGb, double? GpuTempC,
    double RamUsedGb, double RamTotalGb);

/// <summary>
/// Mesures du PC lues directement dans Windows (aucune application tierce) :
/// charge CPU (GetSystemTimes), RAM (GlobalMemoryStatusEx) et compteurs de performance (PDH) pour
/// la fréquence, le GPU et les zones thermiques ACPI quand le PC en publie.
/// </summary>
public sealed class SystemMonitor : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] private struct FILETIME { public uint Low, High; public ulong Value => ((ulong)High << 32) | Low; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);

    private readonly PdhQuery _pdh = new();
    private readonly SensorClient _sensors = new();
    private readonly IntPtr _cFreq, _cPerf, _cGpuEngine, _cGpuShared, _cGpuDedicated, _cThermal;
    private ulong _prevIdle, _prevKernel, _prevUser;

    private readonly bool _discrete;      // carte dédiée : charge et mémoire sont les siennes, pas celles de la puce intégrée
    public string CpuName { get; }
    public string GpuName { get; }

    public SystemMonitor()
    {
        _cFreq = _pdh.Add(@"\Processor Information(_Total)\Processor Frequency");
        _cPerf = _pdh.Add(@"\Processor Information(_Total)\% Processor Performance");
        _cGpuEngine = _pdh.Add(@"\GPU Engine(*)\Utilization Percentage");
        _cGpuShared = _pdh.Add(@"\GPU Adapter Memory(*)\Shared Usage");
        _cGpuDedicated = _pdh.Add(@"\GPU Adapter Memory(*)\Dedicated Usage");
        _cThermal = _pdh.Add(@"\Thermal Zone Information(*)\Temperature");

        _pdh.Collect();                       // première mesure : les compteurs « par seconde » ont besoin de deux points
        GetSystemTimes(out var i, out var k, out var u);
        _prevIdle = i.Value; _prevKernel = k.Value; _prevUser = u.Value;

        CpuName = ReadCpuName();
        var adapter = ReadGpu();
        GpuName = adapter?.Name ?? "";
        _discrete = adapter != null && GpuPicker.IsDiscrete(adapter.Name);
    }

    private static string ReadCpuName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            var name = (key?.GetValue("ProcessorNameString") as string) ?? "";
            name = name.Replace("(R)", "").Replace("(TM)", "").Replace("Intel Core", "Core").Replace("AMD ", "").Replace("Processor", "");
            return System.Text.RegularExpressions.Regex.Replace(name, @"\s+", " ").Trim();
        }
        catch { return ""; }
    }

    /// <summary>Carte graphique affichée : la carte dédiée s'il y en a une (voir GpuPicker).</summary>
    private static GpuAdapter? ReadGpu()
    {
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (cls == null) return null;
            var adapters = new List<GpuAdapter>();
            foreach (var sub in cls.GetSubKeyNames().Where(n => n.All(char.IsDigit)))
            {
                try
                {
                    using var k = cls.OpenSubKey(sub);
                    if (k?.GetValue("DriverDesc") is not string desc) continue;
                    long memory = k.GetValue("HardwareInformation.qwMemorySize") is long m ? m : 0;
                    adapters.Add(new GpuAdapter(desc.Replace("(R)", "").Replace("(TM)", "").Trim(), memory));
                }
                catch { /* sous-clé protégée */ }
            }
            return GpuPicker.Pick(adapters);
        }
        catch { return null; }
    }

    public SystemSnapshot Read()
    {
        _pdh.Collect();

        // --- CPU : charge ---
        GetSystemTimes(out var i, out var k, out var u);
        ulong dIdle = i.Value - _prevIdle, dKernel = k.Value - _prevKernel, dUser = u.Value - _prevUser;
        _prevIdle = i.Value; _prevKernel = k.Value; _prevUser = u.Value;
        ulong total = dKernel + dUser;                      // le temps « kernel » inclut le temps d'inactivité
        double cpu = total == 0 ? 0 : Math.Clamp((1.0 - (double)dIdle / total) * 100.0, 0, 100);

        // --- CPU : fréquence (fréquence nominale × % de performance) ---
        double? ghz = null;
        var freq = _pdh.Read(_cFreq);
        var perf = _pdh.Read(_cPerf, noCap100: true);
        if (freq.Count > 0 && perf.Count > 0 && freq[0].Value > 0)
            ghz = freq[0].Value * (perf[0].Value / 100.0) / 1000.0;

        // --- GPU : charge = moteur le plus occupé (somme des processus sur un même moteur) ---
        var dedicated = _pdh.Read(_cGpuDedicated);
        // La carte dédiée est celle dont la mémoire dédiée est la plus utilisée (instances « luid_…_phys_0 »)
        string? luid = _discrete && dedicated.Count > 0 && dedicated.Max(x => x.Value) > 64 << 20 ? dedicated.MaxBy(x => x.Value).Instance : null;
        var perEngine = new Dictionary<string, double>();
        foreach (var (name, value) in _pdh.Read(_cGpuEngine))
        {
            if (luid != null && !name.Contains(luid, StringComparison.OrdinalIgnoreCase)) continue;
            int idx = name.IndexOf("luid_", StringComparison.Ordinal);
            string key = idx >= 0 ? name[idx..] : name;
            perEngine[key] = perEngine.GetValueOrDefault(key) + value;
        }
        double gpu = perEngine.Count == 0 ? 0 : Math.Clamp(perEngine.Values.Max(), 0, 100);

        // --- GPU : mémoire (celle de la carte dédiée ; sinon dédiée + partagée) ---
        double gpuMem = luid != null
            ? dedicated.Where(x => x.Instance == luid).Sum(x => x.Value)
            : dedicated.Sum(x => x.Value) + _pdh.Read(_cGpuShared).Sum(x => x.Value);


        // --- Températures : service Minidisplay.Sensors s'il est installé, sinon zones thermiques ACPI si le PC en publie (kelvins) ---
        var sensors = _sensors.Read();
        double? tempC = sensors?.CpuTempC;
        if (tempC == null)
        {
            var zones = _pdh.Read(_cThermal).Where(z => z.Value > 200).ToList();
            if (zones.Count > 0) tempC = zones.Max(z => z.Value) - 273.15;
        }

        // --- RAM ---
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        GlobalMemoryStatusEx(ref mem);
        double totalGb = mem.ullTotalPhys / 1073741824.0;
        double usedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0;

        return new SystemSnapshot(cpu, ghz, tempC, gpu, gpuMem / 1073741824.0, sensors?.GpuTempC, usedGb, totalGb);
    }

    public void Dispose() => _pdh.Dispose();
}
