using LibreHardwareMonitor.Hardware;

namespace Minidisplay.Sensors;

/// <summary>Une carte graphique et ses températures.</summary>
public sealed record GpuInfo(string Name, string Vendor, double? TempC, double? HotspotC);

/// <summary>Mesures publiées vers Minidisplay (lecture seule). Les valeurs absentes sont null.</summary>
public sealed record SensorSnapshot(
    int Version,
    DateTime TimeUtc,
    string? CpuName,
    double? CpuTempC,
    double? GpuTempC,
    double? GpuHotspotC,
    List<GpuInfo> Gpus,
    List<string> Diagnostics);

/// <summary>
/// Lit les températures avec LibreHardwareMonitor : processeurs Intel et AMD, cartes Nvidia, AMD et Intel.
/// À n'utiliser que depuis un seul thread (la bibliothèque n'est pas thread-safe).
/// </summary>
public sealed class SensorReader : IDisposable
{
    private readonly Computer _computer = new() { IsCpuEnabled = true, IsGpuEnabled = true };
    private readonly ILogger _log;

    public SensorReader(ILogger log)
    {
        _log = log;
        _computer.Open();

        foreach (var hw in All(_computer.Hardware))
        {
            int temps = hw.Sensors.Count(s => s.SensorType == SensorType.Temperature);
            _log.LogInformation("Matériel détecté : {Type} « {Name} » ({Temps} capteurs de température)", hw.HardwareType, hw.Name, temps);
        }
    }

    private static IEnumerable<IHardware> All(IEnumerable<IHardware> list)
    {
        foreach (var hw in list)
        {
            yield return hw;
            foreach (var sub in All(hw.SubHardware)) yield return sub;
        }
    }

    private static bool Valid(ISensor s) => s.Value is float v && v > 0 && v < 150;

    private static List<ISensor> Temps(IHardware hw) =>
        All(new[] { hw }).SelectMany(h => h.Sensors)
                         .Where(s => s.SensorType == SensorType.Temperature && Valid(s)).ToList();

    private static double? Pick(List<ISensor> temps, params string[] namesInOrder)
    {
        foreach (var wanted in namesInOrder)
        {
            var hit = temps.FirstOrDefault(s => s.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase));
            if (hit?.Value is float v) return v;
        }
        return null;
    }

    public SensorSnapshot Read()
    {
        string? cpuName = null;
        double? cpuTemp = null;
        var gpus = new List<GpuInfo>();

        foreach (var hw in _computer.Hardware)
        {
            hw.Update();
            foreach (var sub in hw.SubHardware) sub.Update();

            switch (hw.HardwareType)
            {
                case HardwareType.Cpu when cpuTemp == null:
                {
                    cpuName ??= hw.Name;
                    var t = Temps(hw);
                    // Intel : « CPU Package » (ou « Core Max »). AMD : « Core (Tctl/Tdie) », « CPU Package », « CCD… ».
                    cpuTemp = Pick(t, "CPU Package", "Tctl", "Tdie", "Core Max", "Core Average")
                              ?? (t.Count > 0 ? t.Max(s => s.Value!.Value) : null);
                    break;
                }
                case HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel:
                {
                    var t = Temps(hw);
                    double? core = Pick(t, "GPU Core", "Core") ?? (t.Count > 0 ? t.Max(s => s.Value!.Value) : null);
                    double? hot = Pick(t, "Hot Spot", "Hotspot");
                    string vendor = hw.HardwareType switch
                    {
                        HardwareType.GpuNvidia => "Nvidia",
                        HardwareType.GpuAmd => "AMD",
                        _ => "Intel"
                    };
                    gpus.Add(new GpuInfo(hw.Name, vendor, core, hot));
                    break;
                }
            }
        }

        // Carte principale : une carte dédiée (Nvidia / AMD) qui mesure sa température passe avant le GPU intégré Intel
        var main = gpus.FirstOrDefault(g => g.Vendor != "Intel" && g.TempC != null)
                   ?? gpus.FirstOrDefault(g => g.TempC != null);

        return new SensorSnapshot(1, DateTime.UtcNow, cpuName, cpuTemp, main?.TempC, main?.HotspotC, gpus, Inventory());
    }

    /// <summary>Inventaire de ce que la bibliothèque voit (pour comprendre une température absente).</summary>
    private List<string> Inventory()
    {
        var lines = new List<string>();
        foreach (var hw in All(_computer.Hardware))
        {
            var byType = hw.Sensors.GroupBy(s => s.SensorType).Select(g => $"{g.Key}:{g.Count()}");
            var temps = hw.Sensors.Where(s => s.SensorType == SensorType.Temperature)
                                  .Select(s => $"{s.Name}={(s.Value is float v ? v.ToString("0.#") : "null")}");
            lines.Add($"{hw.HardwareType} « {hw.Name} » capteurs [{string.Join(", ", byType)}] températures [{string.Join(", ", temps)}]");
        }
        return lines;
    }

    public void Dispose() => _computer.Close();
}
