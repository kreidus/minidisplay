using System.Windows;
using Minidisplay.Services;

namespace Minidisplay;

public partial class App : Application
{
    private void OnStartup(object sender, StartupEventArgs e)
    {
        // Instance élevée lancée par le menu des options : installe ou retire le service des températures, sans fenêtre
        var elevated = e.Args.FirstOrDefault(a => a is "--install-sensors" or "--uninstall-sensors" or "--update-pawnio");
        if (elevated != null)
        {
            Shutdown(SensorServiceInstaller.RunElevated(elevated));
            return;
        }

        // Rendu logiciel : évite de charger les pilotes graphiques (≈150 Mo) pour une interface aussi simple
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

        ThemeService.Start();
        new MainWindow().Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ThemeService.Stop();
        base.OnExit(e);
    }
}
