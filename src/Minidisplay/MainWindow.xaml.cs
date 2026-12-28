using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Minidisplay.Models;
using Minidisplay.Native;
using Minidisplay.Services;

namespace Minidisplay;

public partial class MainWindow : Window
{
    private readonly TaskbarService _taskbar = new();
    private readonly ObservableCollection<StartAppVm> _apps = new();
    private bool _appsLoaded;
    private IntPtr _hwnd;
    private IntPtr _foregroundAtOpen;
    private MonitorInfo _monitor = MonitorService.Resolve(Settings.Current.MonitorDevice);

    public MainWindow()
    {
        InitializeComponent();
        TaskbarList.ItemsSource = _taskbar.Items;
        InitTaskbarDrag();
        // La fenêtre ne prend jamais le focus, sauf pour le mode « Parcourir » de la musique ou pour taper au clavier
        InitTiles();
        Controls.MenuButton.Attach(OptionsButton, Flyout);
        Deactivated += (_, _) => { if (_webTyping) { _webTyping = false; UpdateInteractive(); } };
        _armTimer.Tick += (_, _) => DisarmPower();
        AppList.ItemsSource = _apps;

        var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        clock.Tick += (_, _) => UpdateClock();
        clock.Start();
        UpdateClock();

        var refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        refresh.Tick += (_, _) =>
        {
            _taskbar.Refresh(_hwnd);
            // Le menu se ferme dès qu'une autre fenêtre prend le focus
            if (Flyout.IsOpen && NativeMethods.GetForegroundWindow() != _foregroundAtOpen) Flyout.IsOpen = false;
        };
        refresh.Start();

        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) =>
            Dispatcher.BeginInvoke(() => PositionOnMonitor(Settings.Current.MonitorDevice));

        // Au démarrage : le service des températures et ses composants (pilote PawnIO, bibliothèque) sont-ils à jour ? Pastille sur le bouton options sinon.
        _ = StartupSensorsCheckAsync();
        InitUpdates();
    }

    // ---------- Fenêtre plein écran sur l'écran cible ----------

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;

        // Pas d'activation au clic, pas d'entrée dans Alt+Tab
        var ex = (long)NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE);
        ex |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, (IntPtr)ex);

        // Différé : si l'écran cible est absent au démarrage, la réduction doit venir après l'affichage de la fenêtre
        if (MonitorService.FindTarget(Settings.Current.MonitorDevice) != null) PositionOnMonitor(Settings.Current.MonitorDevice);
        else Dispatcher.BeginInvoke(() => PositionOnMonitor(Settings.Current.MonitorDevice), DispatcherPriority.ApplicationIdle);
        _taskbar.Refresh(_hwnd);
    }

    /// <summary>
    /// En temps normal la fenêtre ne prend jamais le focus (elle ne perturbe pas l'écran de travail).
    /// En mode « Parcourir » du lecteur web, elle doit pouvoir le prendre pour la saisie clavier (connexion, recherche).
    /// </summary>
    private bool _musicBrowse;
    private bool _webTyping;     // saisie dans Discord ou une tuile web
    private bool _formOpen;      // saisie d'une adresse
    private void UpdateInteractive() => SetInteractive(_musicBrowse || _webTyping || _formOpen);

    private void SetInteractive(bool interactive)
    {
        _interactive = interactive;
        var ex = (long)NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE);
        ex = interactive ? ex & ~NativeMethods.WS_EX_NOACTIVATE : ex | NativeMethods.WS_EX_NOACTIVATE;
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, (IntPtr)ex);
        if (interactive) TaskbarService.ActivateWindow(_hwnd);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        // WPF vient de redimensionner la fenêtre : on la remet au pixel près
        Dispatcher.BeginInvoke(() => PositionOnMonitor(_monitor.Device));
    }

    // ---------- Réduction dans la barre des tâches Windows ----------

    private bool _reduced;        // fenêtre réduite : elle a un bouton dans la barre Windows et ne se replace pas sur l'écran
    private bool _interactive;    // mode « Parcourir » du lecteur : la fenêtre peut prendre le focus
    private bool _noScreen;       // réduite d'elle-même parce que l'écran cible a disparu : elle reviendra avec lui
    private bool _anyScreen;      // restaurée à la main sans l'écran cible : on accepte un autre écran

    /// <summary>
    /// Masque Minidisplay sans le fermer (la musique continue, le service reste lu). La fenêtre devient une fenêtre
    /// normale réduite : un bouton apparaît dans la barre des tâches Windows, un clic dessus la ramène sur l'écran.
    /// </summary>
    private void Reduce_Click(object sender, RoutedEventArgs e) => Reduce(noScreen: false);

    private void Reduce(bool noScreen)
    {
        Flyout.IsOpen = false;
        _reduced = true;
        _noScreen = noScreen;
        Title = "Minidisplay";

        var ex = (long)NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE);
        ex = (ex & ~(NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE)) | NativeMethods.WS_EX_APPWINDOW;
        NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_HIDE);       // le style n'est pris en compte qu'à la ré-apparition
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, (IntPtr)ex);
        NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_SHOWMINNOACTIVE);
    }

    /// <summary>Second lancement de l'application : on ramène la fenêtre si elle était réduite.</summary>
    public void BringBack()
    {
        if (_reduced) WindowState = WindowState.Normal;     // OnStateChanged la replace sur l'écran
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        // Restaurée depuis la barre des tâches Windows : on la remet comme avant sur l'écran cible
        if (_reduced && WindowState != WindowState.Minimized)
            Dispatcher.BeginInvoke(() =>
            {
                if (_reduced && _noScreen) _anyScreen = true;     // demandée par l'utilisateur : on l'affiche là où c'est possible
                RestoreOnDisplay();
            });
    }

    private void RestoreOnDisplay()
    {
        if (!_reduced) return;
        _reduced = false;
        _noScreen = false;

        var ex = (long)NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE);
        ex = (ex & ~NativeMethods.WS_EX_APPWINDOW) | NativeMethods.WS_EX_TOOLWINDOW;
        ex = _interactive ? ex & ~NativeMethods.WS_EX_NOACTIVATE : ex | NativeMethods.WS_EX_NOACTIVATE;
        NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_HIDE);
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, (IntPtr)ex);
        PositionOnMonitor(Settings.Current.MonitorDevice);
    }

    private void PositionOnMonitor(string? device)
    {
        var target = MonitorService.FindTarget(device);
        if (_reduced)
        {
            // Réduite à la demande : on ne la ramène pas. Réduite faute d'écran : elle revient quand il revient.
            if (_noScreen && target != null)
            {
                WindowState = WindowState.Normal;     // OnStateChanged ne doit pas croire à une demande de l'utilisateur
                _noScreen = false;
                RestoreOnDisplay();
            }
            return;
        }

        if (target != null)
        {
            _anyScreen = false;
            if (!Settings.Current.ScreenKnown) { Settings.Current.ScreenKnown = true; Settings.Current.Save(); }
        }
        else if (!_anyScreen && (Settings.Current.ScreenKnown || device != null))
        {
            Reduce(noScreen: true);     // jamais par-dessus un écran de travail sans qu'on le demande
            return;
        }

        _monitor = target ?? MonitorService.Resolve(device);
        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST,
            _monitor.X, _monitor.Y, _monitor.Width, _monitor.Height,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
        ApplyScale();
    }

    /// <summary>Le contenu est dessiné en pixels physiques : on annule la mise à l'échelle DPI de WPF.</summary>
    private void ApplyScale()
    {
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Root.Width = _monitor.Width;
        Root.Height = _monitor.Height;
        Root.LayoutTransform = new ScaleTransform(1 / scale, 1 / scale);
        FlyoutRoot.LayoutTransform = new ScaleTransform(1 / scale, 1 / scale);
    }

    // ---------- Horloge ----------

    private void UpdateClock()
    {
        var now = DateTime.Now;
        ClockTime.Text = now.ToString("HH:mm");
        ClockDate.Text = now.ToString("ddd dd/MM/yyyy");
    }

    // ---------- Barre des tâches ----------

    private void Item_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is TaskbarItem item)
        {
            _taskbar.Click(item);
            Dispatcher.BeginInvoke(() => _taskbar.Refresh(_hwnd), DispatcherPriority.Background);
        }
    }

    private void Item_RightUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not TaskbarItem item) return;
        e.Handled = true;

        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };

        foreach (var w in item.Windows)
        {
            var title = w.Title.Length > 60 ? w.Title[..60] + "…" : w.Title;
            var mi = new MenuItem { Header = title };
            var handle = w.Handle;
            mi.Click += (_, _) => TaskbarService.ActivateWindow(handle);
            menu.Items.Add(mi);
        }
        if (item.IsRunning) menu.Items.Add(new Separator());

        if (item.PinEntry != null)
        {
            var pin = new MenuItem { Header = item.IsPinned ? "Désépingler de la barre" : "Épingler à la barre" };
            pin.Click += (_, _) => _taskbar.TogglePin(item, _hwnd);
            menu.Items.Add(pin);
        }
        if (item.IsRunning)
        {
            var close = new MenuItem { Header = item.Windows.Count > 1 ? "Fermer toutes les fenêtres" : "Fermer la fenêtre" };
            close.Click += (_, _) => TaskbarService.CloseWindows(item);
            menu.Items.Add(close);
        }
        if (menu.Items.Count > 0) menu.IsOpen = true;
    }

    // ---------- Menu d'options ----------

    private void OptionsButton_Click(object sender, RoutedEventArgs e)
    {
        ShowMainPage();
        _foregroundAtOpen = NativeMethods.GetForegroundWindow();
        Flyout.IsOpen = true;
    }

    private void ShowMainPage()
    {
        DisarmPower();
        PagePicker.Visibility = Visibility.Collapsed;
        PageSensors.Visibility = Visibility.Collapsed;
        PageUpdate.Visibility = Visibility.Collapsed;
        PageMain.Visibility = Visibility.Visible;
        ApplyUpdateIndicators();
        // Proposé seulement quand l'application tourne depuis son propre exe (pas « dotnet Minidisplay.dll »)
        AutoStartButton.IsEnabled = !string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase);
        AutoStartCheck.Visibility = AutoStart.Enabled ? Visibility.Visible : Visibility.Collapsed;
        _ = RefreshSensorsStateAsync();
        ScreenList.Visibility = Visibility.Collapsed;
        ScreenChevron.Text = "\uE70D";
    }

    private void AutoStart_Click(object sender, RoutedEventArgs e)
    {
        try { AutoStart.Enabled = !AutoStart.Enabled; }
        catch (Exception ex) { ErrorLog.Write("Lancement avec Windows", ex); }
        AutoStartCheck.Visibility = AutoStart.Enabled ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ScreenToggle_Click(object sender, RoutedEventArgs e)
    {
        bool open = ScreenList.Visibility != Visibility.Visible;
        ScreenList.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        ScreenChevron.Text = open ? "\uE70E" : "\uE70D";
        if (open) BuildScreenList();
    }

    private void BuildScreenList()
    {
        ScreenList.Children.Clear();
        foreach (var mon in MonitorService.GetAll())
        {
            var device = mon.Device;
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            if (mon.Device == _monitor.Device)
                row.Children.Add(new TextBlock { Text = "\uE73E", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("AccentBrush") });
            var label = new TextBlock { Text = mon.ToString(), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(label, 1);
            row.Children.Add(label);

            var btn = new Button { Style = (Style)FindResource("FlyoutButton"), Height = 34, Content = row };
            btn.Click += (_, _) =>
            {
                Settings.Current.MonitorDevice = device;
                Settings.Current.Save();
                PositionOnMonitor(device);
                BuildScreenList();
            };
            ScreenList.Children.Add(btn);
        }
    }

    private void Quit_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();

    // ---------- Arrêt et redémarrage du PC ----------

    private enum PowerAction { None, Restart, Shutdown }

    private static readonly Brush DangerBrush = new SolidColorBrush(Color.FromRgb(0xF0, 0x47, 0x47));
    private readonly DispatcherTimer _armTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private PowerAction _armed = PowerAction.None;

    private void Restart_Click(object sender, RoutedEventArgs e) => PowerClick(PowerAction.Restart);
    private void Shutdown_Click(object sender, RoutedEventArgs e) => PowerClick(PowerAction.Shutdown);

    /// <summary>Premier clic : le bouton passe en « Confirmer ? » (rouge) pendant 4 s. Second clic : l'action est lancée.</summary>
    private void PowerClick(PowerAction action)
    {
        if (_armed != action)
        {
            _armed = action;
            UpdatePowerButtons();
            _armTimer.Stop();
            _armTimer.Start();
            return;
        }
        DisarmPower();
        Flyout.IsOpen = false;
        RunPower(action);
    }

    private void DisarmPower()
    {
        _armTimer.Stop();
        _armed = PowerAction.None;
        UpdatePowerButtons();
    }

    private void UpdatePowerButtons()
    {
        void Apply(TextBlock glyph, TextBlock text, string normal, bool armed)
        {
            text.Text = armed ? "Confirmer ?" : normal;
            if (armed) { glyph.Foreground = DangerBrush; text.Foreground = DangerBrush; }
            else { glyph.ClearValue(TextBlock.ForegroundProperty); text.ClearValue(TextBlock.ForegroundProperty); }
        }
        Apply(RestartGlyph, RestartText, "Redémarrer", _armed == PowerAction.Restart);
        Apply(ShutdownGlyph, ShutdownText, "Arrêter", _armed == PowerAction.Shutdown);
    }

    /// <summary>Arrêt / redémarrage normal de Windows : les programmes ouverts sont prévenus (pas de fermeture forcée).</summary>
    private static void RunPower(PowerAction action)
    {
        string args = action == PowerAction.Shutdown ? "/s /t 0" : "/r /t 0";
#if DEBUG
        // Aide aux tests : trace la commande au lieu de l'exécuter
        if (Environment.GetEnvironmentVariable("MINIDISPLAY_DRY_RUN") == "1")
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "minidisplay-power.log"), $"{DateTime.Now:O} shutdown.exe {args}{Environment.NewLine}");
            return;
        }
#endif
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown.exe", args) { UseShellExecute = false, CreateNoWindow = true }); }
        catch { /* commande indisponible : rien à faire */ }
    }

    // ---------- Service des températures ----------

    private enum SensorsMode { Install, Update, Uninstall }

    private static readonly Brush UpdateBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0xA5, 0x24));

    private SensorServiceState _sensorsState = SensorServiceState.NotInstalled;
    private bool _sensorsUpdate;
    private ComponentStatus? _components;
    private bool _componentsChecking;
    private bool _sensorsBusy;

    /// <summary>Une mise à jour est à faire : le service lui-même ou le pilote PawnIO.</summary>
    private bool AnySensorsUpdate => _sensorsUpdate || (_components?.PawnIoUpdate ?? false);

    /// <summary>Action principale de la page : installer, mettre à jour, ou désinstaller si tout est à jour.</summary>
    private SensorsMode PrimaryMode =>
        _sensorsState == SensorServiceState.NotInstalled ? SensorsMode.Install
        : _sensorsUpdate ? SensorsMode.Update
        : SensorsMode.Uninstall;

    /// <summary>
    /// Lit l'état du service et compare sa version à celle livrée avec l'application (rapide, refait à l'ouverture du menu).
    /// </summary>
    private async Task RefreshSensorsStateAsync()
    {
        var (state, update) = await Task.Run(() =>
        {
            var s = SensorServiceInstaller.GetState();
            return (s, SensorServiceInstaller.UpdateAvailable(s));
        });
        _sensorsState = state;
        _sensorsUpdate = update;
        if (state == SensorServiceState.NotInstalled) _components = null;
        ApplySensorsIndicators();
    }

    /// <summary>
    /// Vérifie les composants du service (pilote PawnIO via winget, bibliothèque LibreHardwareMonitor via NuGet).
    /// Plus lent (réseau) : fait au démarrage et à l'ouverture de la page, jamais en bloquant l'interface. N'installe rien.
    /// </summary>
    private async Task RefreshComponentsAsync()
    {
        if (_componentsChecking || _sensorsState == SensorServiceState.NotInstalled) return;
        _componentsChecking = true;
        try
        {
            _components = await Task.Run(SensorServiceInstaller.CheckComponents);
        }
        finally { _componentsChecking = false; }
        ApplySensorsIndicators();
        if (PageSensors.Visibility == Visibility.Visible) UpdateSensorsPage();
    }

    /// <summary>Au démarrage de Minidisplay : service à jour ? pilote à jour ?</summary>
    private async Task StartupSensorsCheckAsync()
    {
        await RefreshSensorsStateAsync();
        await RefreshComponentsAsync();
    }

    /// <summary>Texte de l'entrée du menu et pastille orange sur le bouton options.</summary>
    private void ApplySensorsIndicators()
    {
        bool update = AnySensorsUpdate;
        SensorsStatus.Text = update ? "Mise à jour" : _sensorsState switch
        {
            SensorServiceState.Running => "Actif",
            SensorServiceState.Stopped => "Arrêté",
            _ => "Non installé"
        };
        if (update) SensorsStatus.Foreground = UpdateBrush;
        else SensorsStatus.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        ApplyBadge();
    }

    /// <summary>Pastille orange : le service des températures ou l'application a une mise à jour.</summary>
    private void ApplyBadge() =>
        OptionsBadge.Visibility = AnySensorsUpdate || _release != null ? Visibility.Visible : Visibility.Collapsed;

    private async void SensorsEntry_Click(object sender, RoutedEventArgs e)
    {
        PageMain.Visibility = Visibility.Collapsed;
        PageSensors.Visibility = Visibility.Visible;
        SensorsResult.Visibility = Visibility.Collapsed;
        await RefreshSensorsStateAsync();
        UpdateSensorsPage();
        _ = RefreshComponentsAsync();                 // affiche « vérification en cours… » puis le résultat
    }

    private static string Fmt(Version? v) => v == null ? "?" : $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}";

    /// <summary>Lignes d'état des composants (pilote, bibliothèque).</summary>
    private string ComponentsText()
    {
        if (_sensorsState == SensorServiceState.NotInstalled) return "";
        if (_components == null) return _componentsChecking ? "Vérification des composants…" : "";

        var c = _components;
        string pawn = c.PawnIoInstalled == null
            ? "Pilote PawnIO : non détecté (la température du processeur ne sera pas lue)."
            : c.PawnIoUpdate
                ? $"Pilote PawnIO : {c.PawnIoInstalled} → {c.PawnIoAvailable} disponible."
                : $"Pilote PawnIO : {c.PawnIoInstalled}, à jour.";
        string lib = c.LibraryBundled == null
            ? ""
            : c.LibraryUpdate
                ? $"\nBibliothèque LibreHardwareMonitor : {c.LibraryBundled}, version {c.LibraryLatest} disponible (à intégrer dans une prochaine version de Minidisplay)."
                : c.LibraryLatest == null
                    ? $"\nBibliothèque LibreHardwareMonitor : {c.LibraryBundled} (vérification en ligne impossible)."
                    : $"\nBibliothèque LibreHardwareMonitor : {c.LibraryBundled}, à jour.";
        return pawn + lib;
    }

    private void UpdateSensorsPage()
    {
        SensorsAction2.Visibility = Visibility.Collapsed;
        SensorsActionPawn.Visibility = (_components?.PawnIoUpdate ?? false) && _sensorsState != SensorServiceState.NotInstalled
            ? Visibility.Visible : Visibility.Collapsed;
        SensorsComponents.Text = ComponentsText();
        SensorsComponents.Visibility = SensorsComponents.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        switch (PrimaryMode)
        {
            case SensorsMode.Install:
                SensorsInfo.Text = "Installe un service Windows (compte système) qui lit les températures CPU et GPU, plus le pilote open source PawnIO via winget. Windows demandera une autorisation administrateur. Minidisplay reste en mode normal.";
                SensorsActionGlyph.Text = "";
                SensorsActionText.Text = "Installer le service";
                SensorsAction.IsEnabled = SensorServiceInstaller.SourceAvailable;
                if (!SensorServiceInstaller.SourceAvailable)
                    ShowSensorsResult("Fichiers du service introuvables : recompile l'application.", error: true);
                break;

            case SensorsMode.Update:
                SensorsInfo.Text = $"Une nouvelle version du service est disponible ({Fmt(SensorServiceInstaller.InstalledVersion)} → {Fmt(SensorServiceInstaller.BundledVersion)}). La mise à jour redémarre le service et demande une autorisation administrateur.";
                SensorsActionGlyph.Text = "";
                SensorsActionText.Text = "Mettre à jour le service";
                SensorsAction.IsEnabled = true;
                SensorsAction2.Visibility = Visibility.Visible;
                break;

            default:
                SensorsInfo.Text = (_sensorsState == SensorServiceState.Running
                    ? "Le service est actif : les températures CPU et GPU s'affichent dans le module Système. "
                    : "Le service est installé mais arrêté. Redémarre le PC ou désinstalle-le puis réinstalle-le. ")
                    + $"Version {Fmt(SensorServiceInstaller.InstalledVersion)}, à jour.";
                SensorsActionGlyph.Text = "";
                SensorsActionText.Text = "Désinstaller le service";
                SensorsAction.IsEnabled = true;
                break;
        }
    }

    private void ShowSensorsResult(string text, bool error)
    {
        SensorsResult.Text = text;
        SensorsResult.Foreground = (Brush)FindResource(error ? "AccentBrush" : "TextBrush");
        SensorsResult.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void SensorsAction_Click(object sender, RoutedEventArgs e) => await RunSensorsAsync(PrimaryMode);

    private async void SensorsAction2_Click(object sender, RoutedEventArgs e) => await RunSensorsAsync(SensorsMode.Uninstall);

    private async void SensorsActionPawn_Click(object sender, RoutedEventArgs e)
    {
        if (_sensorsBusy) return;
        _sensorsBusy = true;
        SensorsAction.IsEnabled = SensorsAction2.IsEnabled = SensorsActionPawn.IsEnabled = false;
        SensorsActionPawnText.Text = "Mise à jour du pilote en cours…";
        ShowSensorsResult("Valide la fenêtre d'autorisation de Windows. Le service est arrêté puis relancé pendant la mise à jour.", error: false);

        var (ok, message) = await SensorServiceInstaller.UpdatePawnIoAsync();
        _components = null;
        await RefreshSensorsStateAsync();
        _sensorsBusy = false;
        SensorsAction.IsEnabled = SensorsAction2.IsEnabled = SensorsActionPawn.IsEnabled = true;
        SensorsActionPawnText.Text = "Mettre à jour le pilote PawnIO";

        ReopenSensorsPage();
        UpdateSensorsPage();
        string head = ok ? "Pilote PawnIO mis à jour. Le service a été relancé." : "La mise à jour du pilote a échoué.";
        ShowSensorsResult(string.IsNullOrEmpty(message) ? head : head + "\n" + message, error: !ok);
        _ = RefreshComponentsAsync();                 // recontrôle les versions après la mise à jour
    }

    /// <summary>La fenêtre d'autorisation de Windows a pu fermer le menu : on le rouvre sur la page du service.</summary>
    private void ReopenSensorsPage()
    {
        if (Flyout.IsOpen) return;
        PageUpdate.Visibility = Visibility.Collapsed;
        PageMain.Visibility = Visibility.Collapsed;
        PagePicker.Visibility = Visibility.Collapsed;
        PageSensors.Visibility = Visibility.Visible;
        _foregroundAtOpen = NativeMethods.GetForegroundWindow();
        Flyout.IsOpen = true;
    }

    private async Task RunSensorsAsync(SensorsMode mode)
    {
        if (_sensorsBusy) return;
        _sensorsBusy = true;

        // Installer et mettre à jour font la même chose côté système : arrêt, copie, recréation et démarrage du service
        bool install = mode != SensorsMode.Uninstall;
        SensorsAction.IsEnabled = SensorsAction2.IsEnabled = SensorsActionPawn.IsEnabled = false;
        SensorsActionGlyph.Text = "";
        SensorsActionText.Text = mode switch
        {
            SensorsMode.Install => "Installation en cours…",
            SensorsMode.Update => "Mise à jour en cours…",
            _ => "Désinstallation en cours…"
        };
        ShowSensorsResult("Valide la fenêtre d'autorisation de Windows. Cela peut prendre une minute.", error: false);

        var (ok, message) = await SensorServiceInstaller.RunElevatedAsync(install);
        await RefreshSensorsStateAsync();
        _sensorsBusy = false;
        SensorsAction2.IsEnabled = SensorsActionPawn.IsEnabled = true;

        ReopenSensorsPage();
        UpdateSensorsPage();
        string head = (ok, mode) switch
        {
            (true, SensorsMode.Install) => "Service installé. Les températures apparaissent dans quelques secondes.",
            (true, SensorsMode.Update) => "Service mis à jour. Les températures reviennent dans quelques secondes.",
            (true, _) => "Service désinstallé.",
            (false, SensorsMode.Install) => "L'installation a échoué.",
            (false, SensorsMode.Update) => "La mise à jour a échoué.",
            _ => "La désinstallation a échoué."
        };
        ShowSensorsResult(string.IsNullOrEmpty(message) ? head : head + "\n" + message, error: !ok);
        _ = RefreshComponentsAsync();
    }

    // ---------- Épingler une application ----------

    private async void PinApp_Click(object sender, RoutedEventArgs e)
    {
        PageMain.Visibility = Visibility.Collapsed;
        PagePicker.Visibility = Visibility.Visible;
        if (_appsLoaded) return;
        _appsLoaded = true;

        var list = await Task.Run(StartMenuApps.List);
        foreach (var a in list) _apps.Add(a);

        // Les icônes sont chargées en arrière-plan pour ne pas figer le menu
        _ = Task.Run(() =>
        {
            foreach (var a in list)
            {
                var icon = IconHelper.FromPath(a.Path);
                Dispatcher.BeginInvoke(() => a.Icon = icon);
            }
        });
    }

    private void Back_Click(object sender, RoutedEventArgs e) => ShowMainPage();

    private void AppItem_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is StartAppVm app) PinPath(app.Path);
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        Flyout.IsOpen = false;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Épingler une application",
            Filter = "Applications et raccourcis (*.exe;*.lnk)|*.exe;*.lnk|Tous les fichiers (*.*)|*.*"
        };
        if (dlg.ShowDialog() == true) PinPath(dlg.FileName);
    }

    private void PinPath(string path)
    {
        string entry = path;
        if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            var target = StartMenuApps.ResolveTarget(path);
            if (!string.IsNullOrEmpty(target) && File.Exists(target)) entry = target;   // sinon on épingle le raccourci
        }
        _taskbar.Pin(entry, _hwnd);
        Flyout.IsOpen = false;
    }
}
