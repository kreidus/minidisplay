using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Minidisplay.Services;

namespace Minidisplay.Controls;

/// <summary>Module Système : CPU, GPU et mémoire, lus directement dans Windows.</summary>
public partial class SystemCard : UserControl
{
    private const int Samples = 60;

    private readonly SystemMonitor? _monitor;
    private readonly List<double> _cpu = new(), _gpu = new(), _ram = new();
    private bool _busy;

    public SystemCard()
    {
        InitializeComponent();

        try { _monitor = new SystemMonitor(); }
        catch { /* compteurs indisponibles : les lignes restent vides */ }

        CpuRow.Title = "PROCESSEUR" + (string.IsNullOrEmpty(_monitor?.CpuName) ? "" : "  ·  " + _monitor!.CpuName);
        GpuRow.Title = "GRAPHIQUE" + (string.IsNullOrEmpty(_monitor?.GpuName) ? "" : "  ·  " + _monitor!.GpuName);
        RamRow.Title = "MÉMOIRE";

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += async (_, _) => await TickAsync();
        timer.Start();
    }

    private static void Push(List<double> list, double value)
    {
        list.Add(value);
        if (list.Count > Samples) list.RemoveAt(0);
    }

    private static string Num(double v, string fmt = "0.0") => v.ToString(fmt, CultureInfo.CurrentCulture);

    private async Task TickAsync()
    {
        if (_monitor == null || _busy) return;
        _busy = true;
        try
        {
            var s = await Task.Run(_monitor.Read);       // la lecture ne bloque pas l'interface

            Push(_cpu, s.CpuLoad);
            Push(_gpu, s.GpuLoad);
            double ramPct = s.RamTotalGb > 0 ? s.RamUsedGb / s.RamTotalGb * 100 : 0;
            Push(_ram, ramPct);

            CpuRow.Update($"{s.CpuLoad:0} %",
                s.CpuGhz is double g ? Num(g) + " GHz" : "",
                s.CpuTempC is double ct ? $"{ct:0}°C" : null, _cpu);

            GpuRow.Update($"{s.GpuLoad:0} %",
                "Mém. " + Num(s.GpuMemGb) + " Go",
                s.GpuTempC is double gt ? $"{gt:0}°C" : null, _gpu);

            RamRow.Update($"{ramPct:0} %",
                $"{Num(s.RamUsedGb)} / {Num(s.RamTotalGb)} Go",
                null, _ram);
            RamRow.HideTemp();
        }
        catch { /* mesure ratée : on garde l'affichage précédent */ }
        finally { _busy = false; }
    }
}
