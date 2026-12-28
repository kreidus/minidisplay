using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace Minidisplay.Controls;

/// <summary>
/// Module Musique : le lecteur web (WebView2) d'un service de musique, connecté au compte de l'utilisateur.
/// La page est lue par script (titre, pochette, position) et pilotée par script (lecture, suivant, position).
/// </summary>
public partial class MusicCard : UserControl
{
    /// <summary>Déclenché quand on entre / sort du mode « Parcourir » (la fenêtre doit alors pouvoir prendre le focus clavier).</summary>
    public event Action<bool>? BrowseModeChanged;

    private bool _browse;
    private bool _ready;
    private bool _busy;
    private bool _canSeek;
    private double _duration;
    private double _position;
    private string? _artUrl;

    public MusicCard()
    {
        InitializeComponent();
        MenuButton.Attach(ServiceButton, ServicePopup);
        MenuButton.Attach(VolButton, VolPopup);
        SetBrowse(false);
        ShowServiceName();
        ShowIdle("Chargement du lecteur…");

        Loaded += async (_, _) => { if (!_started) { _started = true; await InitWebAsync(); } };
        PlayerView.SizeChanged += (_, _) => Arrange();

        _poll.Tick += async (_, _) => await PollAsync();
        _poll.Start();
    }

    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private DispatcherTimer? _trim;
    private bool _started;
    private bool _disposed;

    /// <summary>Tuile retirée : la lecture s'arrête et la page web est fermée.</summary>
    public void Dispose()
    {
        _disposed = true;
        _ready = false;
        _poll.Stop();
        _trim?.Stop();
        VolPopup.IsOpen = false;
        Web.Dispose();
    }

    /// <summary>Tuile large : pochette à gauche, texte et commandes à droite. Sinon pochette au-dessus.</summary>
    private void Arrange()
    {
        double width = PlayerView.ActualWidth, height = PlayerView.ActualHeight;
        if (width <= 0 || height <= 0) return;
        bool wide = width > height * 2.5;     // en dessous, le texte à côté de la pochette serait tronqué

        PlayerView.ColumnDefinitions[0].Width = wide ? GridLength.Auto : new GridLength(0);
        PlayerView.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
        PlayerView.RowDefinitions[2].Height = wide ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;

        Grid.SetColumn(CoverBox, 0);
        Grid.SetColumnSpan(CoverBox, wide ? 1 : 2);
        Grid.SetRowSpan(CoverBox, wide ? 3 : 1);
        CoverBox.Width = wide ? height : double.NaN;
        CoverBox.Margin = new Thickness(0, 0, wide ? 28 : 0, 0);

        Grid.SetColumn(ProgressRow, wide ? 1 : 0);
        Grid.SetColumnSpan(ProgressRow, wide ? 1 : 2);
        Grid.SetRow(ProgressRow, 1);
        ProgressRow.Margin = new Thickness(0, wide ? 16 : 6, 0, 0);

        Grid.SetColumn(InfoRow, wide ? 1 : 0);
        Grid.SetColumnSpan(InfoRow, wide ? 1 : 2);
        Grid.SetRow(InfoRow, wide ? 0 : 2);
        InfoRow.VerticalAlignment = wide ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        InfoRow.Margin = new Thickness(0, 4, 0, 0);

        TitleText.FontSize = wide ? 30 : 20;
        ArtistText.FontSize = wide ? 20 : 15;
    }

    // ---------- Lecteur web ----------

    private async Task InitWebAsync()
    {
        try
        {
            // Le profil (connexion Google comprise) est conservé entre deux lancements ; l'environnement est partagé avec Discord
            var env = await Services.WebEnvironment.GetAsync();
            if (_disposed) return;
            await Web.EnsureCoreWebView2Async(env);
            if (_disposed) return;

            var core = Web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.NewWindowRequested += (_, e) => WebPopups.Handle(this, core, e,
                u => u.Host.Equals(new Uri(Services.MusicServices.Current.Url).Host, StringComparison.OrdinalIgnoreCase));
            core.ProcessFailed += (_, e) => OnProcessFailed(e.ProcessFailedKind);
            Web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x17, 0x18, 0x1D);
            await core.AddScriptToExecuteOnDocumentCreatedAsync(MusicScripts.Hook);
            if (_disposed) return;
            core.Navigate(Services.MusicServices.Current.Url);
            _ready = true;
            ApplyWebState();

            // Nettoyage périodique de la mémoire (premier passage une fois la page chargée)
            var trim = _trim = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            trim.Tick += (_, _) => { trim.Interval = TimeSpan.FromMinutes(2); TrimMemory(); };
            trim.Start();
        }
        catch (Exception ex)
        {
            ShowIdle("Lecteur indisponible : " + ex.Message);
        }
    }

    /// <summary>La page ne répond plus : la tuile doit être recréée.</summary>
    public event Action? Failed;

    private void OnProcessFailed(CoreWebView2ProcessFailedKind kind)
    {
        Services.ErrorLog.Write("Lecteur de musique : " + kind);
        if (_disposed) return;
        if (kind == CoreWebView2ProcessFailedKind.RenderProcessExited) Web.CoreWebView2.Reload();
        else if (kind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
        {
            _ready = false;
            Dispatcher.BeginInvoke(() => Failed?.Invoke());
        }
    }

    private async Task PollAsync()
    {
        if (!_ready || _busy) return;
        _busy = true;
        try
        {
            string json = await Web.CoreWebView2.ExecuteScriptAsync(MusicScripts.Read);
            if (string.IsNullOrEmpty(json) || json == "null") { ApplyVolume(-1, false); ShowIdle(); return; }

            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            ApplyVolume(r.GetProperty("vol").GetDouble(), r.GetProperty("muted").GetBoolean());
            if (!r.GetProperty("has").GetBoolean()) { ShowIdle(); return; }

            Apply(
                r.GetProperty("title").GetString() ?? "",
                r.GetProperty("artist").GetString() ?? "",
                r.GetProperty("album").GetString() ?? "",
                r.GetProperty("art").GetString() ?? "",
                r.GetProperty("playing").GetBoolean(),
                r.GetProperty("pos").GetDouble(),
                r.GetProperty("dur").GetDouble());
        }
        catch { /* page en cours de chargement */ }
        finally { _busy = false; }
    }

    /// <summary>
    /// En vue « Lecture en cours » le lecteur est réduit à 2x2 px et on lui demande de limiter sa mémoire. Il n'est jamais
    /// masqué : certains services se mettent alors en pause (et aucun son ne se charge dans une page jamais affichée).
    /// </summary>
    private void ApplyWebState()
    {
        bool background = !_browse;
        if (_ready)
            Web.CoreWebView2.MemoryUsageTargetLevel = background
                ? CoreWebView2MemoryUsageTargetLevel.Low
                : CoreWebView2MemoryUsageTargetLevel.Normal;
    }

    /// <summary>Libère la mémoire inutilisée de Minidisplay et des processus du lecteur web.</summary>
    private void TrimMemory()
    {
        try
        {
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            Native.NativeMethods.TrimWorkingSet(Environment.ProcessId);
            if (_ready)
                foreach (var info in Web.CoreWebView2.Environment.GetProcessInfos())
                    Native.NativeMethods.TrimWorkingSet(info.ProcessId);
        }
        catch { /* non bloquant */ }
    }

    private async Task Run(string script)
    {
        if (!_ready) return;
        try { await Web.CoreWebView2.ExecuteScriptAsync(script); }
        catch (Exception ex) { Services.ErrorLog.Write("Commande du lecteur", ex); }
    }

    // ---------- Affichage ----------

    private static string Format(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    private void ShowIdle(string? message = null)
    {
        TitleText.Text = message ?? "Aucune lecture en cours";
        ArtistText.Text = message == null ? "Utilise « Parcourir » pour choisir un titre" : "";
        SetArt(null);
        PlayGlyph.Text = "";
        PlayButton.IsEnabled = PrevButton.IsEnabled = NextButton.IsEnabled = false;
        BarHit.Visibility = Visibility.Hidden;
        PosText.Text = DurText.Text = "";
        BarFill.Width = 0;
        _canSeek = false;
        _progress.Reset();             // le prochain titre repart de zéro
    }

    // Au changement de titre, la barre repart de 0:00 au lieu de montrer l'ancienne progression
    private readonly Services.TrackProgress _progress = new();

    private void Apply(string title, string artist, string album, string art, bool playing, double pos, double dur)
    {
        TitleText.Text = title;
        ArtistText.Text = artist;
        SetArt(art);

        PlayGlyph.Text = playing ? "" : "";
        PlayButton.IsEnabled = PrevButton.IsEnabled = NextButton.IsEnabled = true;

        if (_progress.Update(title + "\u0001" + artist, pos, dur, DateTime.UtcNow))
        {
            _duration = 0;
            _canSeek = false;
            BarHit.Visibility = Visibility.Visible;
            PosText.Text = Format(0);
            DurText.Text = "";
            BarFill.Width = 0;
            return;
        }

        _position = pos;
        _duration = dur;
        _canSeek = dur > 0;
        BarHit.Visibility = _canSeek ? Visibility.Visible : Visibility.Hidden;
        PosText.Text = _canSeek ? Format(pos) : "";
        DurText.Text = _canSeek ? Format(dur) : "";
        BarFill.Width = _canSeek ? BarHit.ActualWidth * Math.Clamp(pos / dur, 0, 1) : 0;
    }

    private void SetArt(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            _artUrl = null;
            ArtBrush.ImageSource = null;
            ArtGlyph.Visibility = Visibility.Visible;
            return;
        }
        if (url == _artUrl) return;
        _artUrl = url;

        // Demande une version plus grande de la pochette (…=w60-h60 → …=w400-h400)
        var big = Regex.Replace(url, @"=w\d+-h\d+", "=w400-h400");
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(big);
            image.EndInit();
            ArtBrush.ImageSource = image;
            ArtGlyph.Visibility = Visibility.Collapsed;
        }
        catch { ArtGlyph.Visibility = Visibility.Visible; }
    }

    // ---------- Choix du service ----------

    /// <summary>L'utilisateur veut ajouter un service par son adresse.</summary>
    public event Action? AddServiceRequested;

    private void ShowServiceName() => ServiceName.Text = Services.MusicServices.Current.Name.ToUpper(CultureInfo.CurrentCulture);

    private void Service_Click(object sender, RoutedEventArgs e)
    {
        ServiceList.Children.Clear();
        string current = Services.MusicServices.Current.Id;
        foreach (var site in Services.MusicServices.All)
        {
            var row = ServiceRow(site.Id == current ? "\uE73E" : "", site.Name);
            row.Click += (_, _) => { ServicePopup.IsOpen = false; SelectService(site.Id); };
            ServiceList.Children.Add(row);
        }
        var add = ServiceRow("\uE710", "Ajouter par son adresse…");
        add.Click += (_, _) => { ServicePopup.IsOpen = false; AddServiceRequested?.Invoke(); };
        ServiceList.Children.Add(add);

        double scale = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
        ServiceMenu.LayoutTransform = new System.Windows.Media.ScaleTransform(1 / scale, 1 / scale);
        ServicePopup.IsOpen = true;
    }

    private Button ServiceRow(string glyph, string name)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Style = (Style)FindResource("Glyph"), Text = glyph, Width = 26, FontSize = 13 });
        content.Children.Add(new TextBlock { Text = name, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
        return new Button { Style = (Style)FindResource("FlyoutButton"), Height = 30, Content = content };
    }

    /// <summary>Change de service : la page est remplacée (la connexion à chaque service est conservée).</summary>
    public void SelectService(string id)
    {
        Services.Settings.Current.MusicService = id;
        Services.Settings.Current.Save();
        ShowServiceName();
        ApplyVolume(-1, false);
        ShowIdle();
        if (_ready) Web.CoreWebView2.Navigate(Services.MusicServices.Current.Url);
    }

    // ---------- Volume ----------
    private bool _settingVolume;

    /// <summary>Met à jour les boutons et le slider d'après le lecteur (vol = -1 : page sans lecteur).</summary>
    private void ApplyVolume(double vol, bool muted)
    {
        bool ok = vol >= 0;
        MuteButton.IsEnabled = VolButton.IsEnabled = ok;
        string text = ok ? $"{(int)Math.Round(vol)}%" : "–";
        VolText.Text = text;
        VolPopupText.Text = text;
        MuteGlyph.Text = muted || vol == 0 ? "" : vol < 50 ? "" : "";
        MuteButton.ToolTip = muted ? "Réactiver le son" : "Couper le son";

        // Pendant qu'on déplace le curseur, on ne le réécrit pas
        if (ok && !VolSlider.IsMouseCaptureWithin)
        {
            _settingVolume = true;
            VolSlider.Value = vol;
            _settingVolume = false;
        }
    }

    private async void Mute_Click(object sender, RoutedEventArgs e) { await Run(MusicScripts.Mute); await PollAsync(); }

    private void VolButton_Click(object sender, RoutedEventArgs e) => VolPopup.IsOpen = true;

    private async void VolSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_settingVolume) return;
        int percent = (int)Math.Round(e.NewValue);
        VolText.Text = VolPopupText.Text = percent + "%";
        await Run(MusicScripts.Volume(percent));
    }

    // ---------- Mode « Parcourir » ----------

    private void SetBrowse(bool on)
    {
        _browse = on;
        PlayerView.Visibility = on ? Visibility.Collapsed : Visibility.Visible;

        if (on)
        {
            Web.ClearValue(WidthProperty);
            Web.ClearValue(HeightProperty);
            Web.HorizontalAlignment = HorizontalAlignment.Stretch;
            Web.VerticalAlignment = VerticalAlignment.Stretch;
        }
        else
        {
            Web.Width = Web.Height = 2;
            Web.HorizontalAlignment = HorizontalAlignment.Left;
            Web.VerticalAlignment = VerticalAlignment.Bottom;
        }

        ToggleGlyph.Text = on ? "" : "";
        ToggleText.Text = on ? "Lecture en cours" : "Parcourir";
        BackNavButton.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ApplyWebState();
        BrowseModeChanged?.Invoke(on);
        if (on) Web.Focus();
    }

    private void Toggle_Click(object sender, RoutedEventArgs e) => SetBrowse(!_browse);

    private void BackNav_Click(object sender, RoutedEventArgs e)
    {
        if (_ready && Web.CoreWebView2.CanGoBack) Web.CoreWebView2.GoBack();
    }

    // ---------- Commandes ----------

    private async void Prev_Click(object sender, RoutedEventArgs e) { await Run(MusicScripts.Previous); await PollAsync(); }
    private async void Next_Click(object sender, RoutedEventArgs e) { await Run(MusicScripts.Next); await PollAsync(); }
    private async void Play_Click(object sender, RoutedEventArgs e) { await Run(MusicScripts.Play); await PollAsync(); }

    private async void Bar_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_canSeek || BarHit.ActualWidth <= 0) return;
        double ratio = Math.Clamp(e.GetPosition(BarHit).X / BarHit.ActualWidth, 0, 1);
        double delta = _duration * ratio - _position;
        await Run(MusicScripts.Seek(delta, _duration * ratio));
        await PollAsync();
    }
}
