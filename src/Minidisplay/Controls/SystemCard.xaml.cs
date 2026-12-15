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
    private readonly string _cpuTitle, _gpuTitle;
    private const string NoTempTip = "Température non disponible : installe le service des températures (menu des options) ou vérifie que ce matériel expose un capteur";

    public SystemCard()
    {
        InitializeComponent();

        try { _monitor = new SystemMonitor(); }
        catch { /* compteurs indisponibles : les lignes restent vides */ }

        _cpuTitle = "PROCESSEUR" + (string.IsNullOrEmpty(_monitor?.CpuName) ? "" : "  ·  " + _monitor!.CpuName);
        _gpuTitle = "GRAPHIQUE" + (string.IsNullOrEmpty(_monitor?.GpuName) ? "" : "  ·  " + _monitor!.GpuName);
        CpuRow.Title = _cpuTitle;
        GpuRow.Title = _gpuTitle;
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

            // En-tête : fréquence et mémoire vidéo à la suite du modèle ; seconde valeur (température, RAM) au niveau du %
            CpuRow.Title = _cpuTitle + (s.CpuGhz is double g ? "  ·  " + Num(g) + " GHz" : "");
            CpuRow.Update($"{s.CpuLoad:0} %", s.CpuTempC is double ct ? $"{ct:0}°C" : null, NoTempTip, _cpu);

            GpuRow.Title = _gpuTitle + "  ·  Mém. " + Num(s.GpuMemGb) + " Go";
            GpuRow.Update($"{s.GpuLoad:0} %", s.GpuTempC is double gt ? $"{gt:0}°C" : null, NoTempTip, _gpu);

            RamRow.Update($"{ramPct:0} %", $"{Num(s.RamUsedGb)} / {Num(s.RamTotalGb)} Go", null, _ram);
        }
        catch { /* mesure ratée : on garde l'affichage précédent */ }
        finally { _busy = false; }
    }
}
