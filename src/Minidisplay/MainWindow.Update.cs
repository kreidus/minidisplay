using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Minidisplay.Services;

namespace Minidisplay;

/// <summary>
/// Mise à jour de Minidisplay : recherche au démarrage puis toutes les 12 h. Installation sur demande, ou dès le
/// démarrage si l'option est cochée (jamais en cours de route : elle couperait la musique ou un appel).
/// </summary>
public partial class MainWindow
{
    private AppRelease? _release;
    private bool _updateChecking;
    private bool _updateInstalling;
    private bool _updateChecked;          // GitHub a répondu à la dernière recherche

    private void InitUpdates()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromHours(12) };
        timer.Tick += (_, _) => _ = CheckUpdateAsync();
        timer.Start();
        _ = StartupUpdateAsync();
    }

    private async Task StartupUpdateAsync()
    {
        await CheckUpdateAsync();
        if (Settings.Current.AutoUpdate && _release != null && AppUpdater.Supported) await InstallUpdateAsync();
    }

    private async Task CheckUpdateAsync()
    {
        if (_updateChecking || _updateInstalling) return;
        _updateChecking = true;
        ApplyUpdateIndicators();
        try
        {
            _release = await Task.Run(AppUpdater.CheckAsync);
            _updateChecked = true;
        }
        catch (Exception ex)
        {
            // Pas de réseau, ou GitHub indisponible : on garde ce qu'on savait
            ErrorLog.Write("Recherche de mise à jour : " + ex.Message);
            _updateChecked = _release != null;
        }
        _updateChecking = false;
        ApplyUpdateIndicators();
    }

    /// <summary>Texte de l'entrée du menu, contenu de la page et pastille sur le bouton options.</summary>
    private void ApplyUpdateIndicators()
    {
        UpdateStatus.Text = _release != null ? $"{_release.Version} disponible" : AppUpdater.Current.ToString();
        if (_release != null) UpdateStatus.Foreground = UpdateBrush;
        else UpdateStatus.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        ApplyBadge();

        if (_updateInstalling) return;       // la page affiche la progression
        UpdateInfo.Text = _updateChecking ? $"Version installée : {AppUpdater.Current}.\nRecherche sur GitHub…"
            : _release != null
                ? $"La version {_release.Version} est disponible ({_release.Size / 1048576} Mo). Tu as la {AppUpdater.Current}."
                  + (AppUpdater.Supported
                      ? "\nMinidisplay se remplace puis redémarre. Les réglages et les connexions sont conservés."
                      : "\nCette copie est une compilation de développement : télécharge la version depuis la page GitHub.")
                : _updateChecked ? $"Version {AppUpdater.Current} : Minidisplay est à jour."
                : $"Version installée : {AppUpdater.Current}.\nImpossible d'interroger GitHub pour le moment.";

        UpdateAction.Visibility = _release != null ? Visibility.Visible : Visibility.Collapsed;
        UpdateActionText.Text = _release == null ? "" : AppUpdater.Supported ? $"Installer la version {_release.Version}" : "Ouvrir la page de téléchargement";
        UpdateRecheck.IsEnabled = !_updateChecking;
        AutoUpdateCheck.Visibility = Settings.Current.AutoUpdate ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AutoUpdate_Click(object sender, RoutedEventArgs e)
    {
        Settings.Current.AutoUpdate = !Settings.Current.AutoUpdate;
        Settings.Current.Save();
        ApplyUpdateIndicators();
    }

    private void UpdateEntry_Click(object sender, RoutedEventArgs e)
    {
        PageMain.Visibility = Visibility.Collapsed;
        PageUpdate.Visibility = Visibility.Visible;
        ApplyUpdateIndicators();
    }

    private async void UpdateRecheck_Click(object sender, RoutedEventArgs e)
    {
        UpdateResult.Visibility = Visibility.Collapsed;
        await CheckUpdateAsync();
    }

    private void UpdateNotes_Click(object sender, RoutedEventArgs e) => OpenPage(_release?.PageUrl ?? AppUpdater.ReleasesPage);

    private void OpenPage(string url)
    {
        Flyout.IsOpen = false;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { /* sans navigateur */ }
    }

    private async void UpdateAction_Click(object sender, RoutedEventArgs e)
    {
        if (_release == null || _updateInstalling) return;
        if (!AppUpdater.Supported) { OpenPage(_release.PageUrl); return; }
        await InstallUpdateAsync();
    }

    private async Task InstallUpdateAsync()
    {
        if (_release == null || _updateInstalling) return;

        _updateInstalling = true;
        UpdateAction.IsEnabled = UpdateRecheck.IsEnabled = false;
        UpdateResult.Visibility = Visibility.Collapsed;
        UpdateActionText.Text = "Téléchargement…";
        try
        {
            await AppUpdater.InstallAsync(_release, new Progress<int>(p =>
                UpdateActionText.Text = p < 100 ? $"Téléchargement… {p} %" : "Vérification et préparation…"));
            Application.Current.Shutdown();      // la nouvelle version attend cette fermeture pour s'afficher
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Mise à jour impossible", ex);
            _updateInstalling = false;
            UpdateAction.IsEnabled = UpdateRecheck.IsEnabled = true;
            ApplyUpdateIndicators();
            UpdateResult.Text = "La mise à jour a échoué : " + ex.Message;
            UpdateResult.Foreground = (Brush)FindResource("AccentBrush");
            UpdateResult.Visibility = Visibility.Visible;
        }
    }
}
