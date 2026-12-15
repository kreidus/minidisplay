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
/// Module YouTube Music : un lecteur web (WebView2) connecté au compte de l'utilisateur.
/// La page est lue par script (titre, pochette, position) et pilotée par script (lecture, suivant, position).
/// </summary>
public partial class MusicCard : UserControl
{
    private const string HomeUrl = "https://music.youtube.com";

    // Lit l'état du lecteur dans la page : métadonnées standard (mediaSession) + élément <video>.
    private const string ReadScript = @"(() => {
        if (!location.host.includes('music.youtube.com')) return null;
        const m = navigator.mediaSession && navigator.mediaSession.metadata;
        const v = document.querySelector('video');
        const art = m && m.artwork && m.artwork.length ? m.artwork[m.artwork.length - 1].src : '';
        const p = document.getElementById('movie_player');
        const vol = p && p.getVolume ? p.getVolume() : (v ? v.volume * 100 : -1);
        const muted = p && p.isMuted ? p.isMuted() : (v ? v.muted : false);
        return {
            vol: vol, muted: muted,
            has: !!(m && m.title),
            title: m ? (m.title || '') : '', artist: m ? (m.artist || '') : '', album: m ? (m.album || '') : '',
            art: art,
            playing: v ? !v.paused : false,
            pos: v && isFinite(v.currentTime) ? v.currentTime : 0,
            dur: v && isFinite(v.duration) ? v.duration : 0
        };
    })()";

    private const string PlayScript = @"(() => {
        const b = document.querySelector('ytmusic-player-bar #play-pause-button');
        if (b) b.click(); else { const v = document.querySelector('video'); if (v) { v.paused ? v.play() : v.pause(); } }
    })()";
    // Volume : on passe par le lecteur de YouTube Music (movie_player) pour rester synchronisé avec son propre curseur.
    private const string MuteScript = @"(() => {
        const p = document.getElementById('movie_player');
        if (p && p.isMuted) { p.isMuted() ? p.unMute() : p.mute(); }
        else { const v = document.querySelector('video'); if (v) v.muted = !v.muted; }
    })()";
    private static string VolumeScript(int percent) => @"(() => {
        const p = document.getElementById('movie_player');
        if (p && p.setVolume) { p.setVolume(" + percent + @"); if (" + percent + @" > 0 && p.isMuted()) p.unMute(); }
        else { const v = document.querySelector('video'); if (v) { v.volume = " + percent + @" / 100; v.muted = false; } }
    })()";

    private const string NextScript = "document.querySelector('ytmusic-player-bar .next-button')?.click()";
    private const string PrevScript = "document.querySelector('ytmusic-player-bar .previous-button')?.click()";

    /// <summary>Déclenché quand on entre / sort du mode « Parcourir » (la fenêtre doit alors pouvoir prendre le focus clavier).</summary>
    public event Action<bool>? BrowseModeChanged;

    private bool _browse;
    private bool _ready;
    private bool _busy;
    private bool _canSeek;
    private double _duration;
    private string? _artUrl;

    public MusicCard()
    {
        InitializeComponent();
        SetBrowse(false);
        ShowIdle("Chargement du lecteur…");

        Loaded += async (_, _) => await InitWebAsync();

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        timer.Tick += async (_, _) => await PollAsync();
        timer.Start();
    }

    // ---------- Lecteur web ----------

    private async Task InitWebAsync()
    {
        try
        {
            // Le profil (connexion Google comprise) est conservé entre deux lancements ; l'environnement est partagé avec Discord
            var env = await Services.WebEnvironment.GetAsync();
            await Web.EnsureCoreWebView2Async(env);

            var core = Web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.NewWindowRequested += (_, e) => { e.Handled = true; core.Navigate(e.Uri); };   // pas de fenêtres supplémentaires
            Web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x17, 0x18, 0x1D);
            core.Navigate(HomeUrl);
            _ready = true;
            ApplyWebState();

            // Nettoyage périodique de la mémoire (premier passage une fois la page chargée)
            var trim = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            trim.Tick += (_, _) => { trim.Interval = TimeSpan.FromMinutes(2); TrimMemory(); };
            trim.Start();
        }
        catch (Exception ex)
        {
            ShowIdle("Lecteur indisponible : " + ex.Message);
        }
    }

    private async Task PollAsync()
    {
        if (!_ready || _busy) return;
        _busy = true;
        try
        {
            string json = await Web.CoreWebView2.ExecuteScriptAsync(ReadScript);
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
    /// En vue « Lecture en cours » le lecteur n'est pas affiché : on le masque et on lui demande de limiter sa mémoire.
    /// La musique continue de jouer (comme un onglet en arrière-plan). En mode « Parcourir » il redevient normal.
    /// </summary>
    private void ApplyWebState()
    {
        bool background = !_browse;
        Web.Visibility = background ? Visibility.Hidden : Visibility.Visible;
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

    private Task Run(string script) => _ready ? Web.CoreWebView2.ExecuteScriptAsync(script) : Task.CompletedTask;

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

    // ---------- Volume ----------

    private bool _settingVolume;
    private DateTime _volClosedAt = DateTime.MinValue;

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

    private async void Mute_Click(object sender, RoutedEventArgs e) { await Run(MuteScript); await PollAsync(); }

    private void VolButton_Click(object sender, RoutedEventArgs e)
    {
        // Un clic sur le bouton alors que le slider est ouvert le referme : on ne le rouvre pas aussitôt
        if (VolPopup.IsOpen || (DateTime.Now - _volClosedAt).TotalMilliseconds < 250) return;
        VolPopup.IsOpen = true;
    }

    private void VolPopup_Closed(object? sender, EventArgs e) => _volClosedAt = DateTime.Now;

    private async void VolSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_settingVolume) return;
        int percent = (int)Math.Round(e.NewValue);
        VolText.Text = VolPopupText.Text = percent + "%";
        await Run(VolumeScript(percent));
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

    private async void Prev_Click(object sender, RoutedEventArgs e) { await Run(PrevScript); await PollAsync(); }
    private async void Next_Click(object sender, RoutedEventArgs e) { await Run(NextScript); await PollAsync(); }
    private async void Play_Click(object sender, RoutedEventArgs e) { await Run(PlayScript); await PollAsync(); }

    private async void Bar_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_canSeek || BarHit.ActualWidth <= 0) return;
        double ratio = Math.Clamp(e.GetPosition(BarHit).X / BarHit.ActualWidth, 0, 1);
        double target = _duration * ratio;
        await Run("(() => { const v = document.querySelector('video'); if (v) v.currentTime = " +
                  target.ToString("0.###", CultureInfo.InvariantCulture) + "; })()");
        await PollAsync();
    }
}
