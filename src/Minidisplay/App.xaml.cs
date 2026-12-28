using System.Windows;
using Minidisplay.Services;

namespace Minidisplay;

public partial class App : Application
{
    private const string InstanceName = @"Local\Minidisplay";
    private Mutex? _instance;
    private EventWaitHandle? _showRequest;
    private RegisteredWaitHandle? _showWait;

    private void OnStartup(object sender, StartupEventArgs e)
    {
        // Instance élevée lancée par le menu des options : installe ou retire le service des températures, sans fenêtre
        var elevated = e.Args.FirstOrDefault(a => a is "--install-sensors" or "--uninstall-sensors" or "--update-pawnio");
        if (elevated != null)
        {
            Shutdown(SensorServiceInstaller.RunElevated(elevated));
            return;
        }

        // Relancée après une mise à jour : on laisse l'ancienne version finir de se fermer
        int after = Array.IndexOf(e.Args, "--after-update");
        if (after >= 0 && after + 1 < e.Args.Length && int.TryParse(e.Args[after + 1], out int previous))
        {
            try { using var old = System.Diagnostics.Process.GetProcessById(previous); old.WaitForExit(20_000); }
            catch (ArgumentException) { /* déjà fermée */ }
        }

        // Rendu logiciel : évite de charger les pilotes graphiques (≈150 Mo) pour une interface aussi simple
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

        // Une erreur imprévue dans un bouton ou une page web ne doit pas fermer l'application
        DispatcherUnhandledException += (_, a) => { ErrorLog.Write("Erreur non gérée", a.Exception); a.Handled = true; };
        TaskScheduler.UnobservedTaskException += (_, a) => { ErrorLog.Write("Erreur de tâche", a.Exception); a.SetObserved(); };

        // Une seule instance : un second lancement ramène la première à l'écran puis se ferme
        _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Show");
        _instance = new Mutex(true, InstanceName, out bool first);
        if (!first)
        {
            _showRequest.Set();
            Shutdown();
            return;
        }

        AppUpdater.CleanUp();

        ThemeService.Start();
        var window = new MainWindow();
        window.Show();
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showRequest,
            (_, _) => Dispatcher.BeginInvoke(window.BringBack), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _showWait?.Unregister(null);
        ThemeService.Stop();
        base.OnExit(e);
    }
}
