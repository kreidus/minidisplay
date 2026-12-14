using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace Minidisplay.Controls;

/// <summary>
/// Module Discord : le client web officiel (discord.com/app) dans un WebView2, connecté au compte de l'utilisateur.
/// Il apporte les serveurs, le texte et la voix ; Minidisplay y ajoute les notifications (barre du haut, pastille de
/// messages non lus) et des boutons micro / casque / quitter le salon qui pilotent l'interface de Discord.
/// </summary>
public partial class DiscordCard : UserControl
{
    private const string HomeUrl = "https://discord.com/app";
    private const double Zoom = 0.8;                       // la carte fait ~950 px de large : on réduit un peu l'interface
    private static readonly TimeSpan NotifDuration = TimeSpan.FromSeconds(8);

#if DEBUG
    // Aide au développement : permet de charger une page de test locale à la place de Discord
    private static readonly string? DebugUrl = Environment.GetEnvironmentVariable("MINIDISPLAY_DISCORD_URL");
#endif

    // Retrouve, dans l'interface de Discord, les boutons micro / casque (interrupteurs) et « se déconnecter ».
    // Les noms de classes de Discord changent souvent : on s'appuie sur les rôles et les libellés d'accessibilité (FR/EN).
    private const string Finder = @"
        const sw = [...document.querySelectorAll('button[role=""switch""]')];
        const lab = b => (b.getAttribute('aria-label') || '').toLowerCase();
        const isDeaf = b => /casque|deafen|sourdine|headset|écouteur/.test(lab(b));
        const isMute = b => /micro|mute|muet/.test(lab(b)) && !isDeaf(b);
        let mic = sw.find(isMute), deaf = sw.find(isDeaf);
        if (!mic && !deaf && sw.length >= 2) { mic = sw[0]; deaf = sw[1]; }
        const leave = [...document.querySelectorAll('button[aria-label]')]
            .find(b => /^(disconnect|se déconnecter|déconnecter)/i.test(b.getAttribute('aria-label')));
    ";

    // (localhost : uniquement pour la page de test des versions de développement)
    private const string ReadScript = "(() => { if (!location.host.endsWith('discord.com') && location.hostname !== 'localhost') return null;" + Finder + @"
        return {
            mic: !!mic, deaf: !!deaf, voice: !!leave,
            muted: mic ? mic.getAttribute('aria-checked') === 'true' : false,
            deafened: deaf ? deaf.getAttribute('aria-checked') === 'true' : false
        };
    })()";

    private const string MicScript = "(() => {" + Finder + " if (mic) mic.click(); })()";
    private const string DeafScript = "(() => {" + Finder + " if (deaf) deaf.click(); })()";
    private const string LeaveScript = "(() => {" + Finder + " if (leave) leave.click(); })()";

    // Quand l'utilisateur CLIQUE dans un champ de saisie, on prévient Minidisplay : la fenêtre (qui ne prend jamais le focus
    // d'habitude) doit alors pouvoir le prendre pour le clavier. On n'écoute pas « focusin » : Discord donne le focus au champ
    // de lui-même (changement de salon) et Minidisplay le redonne à la page, ce qui ferait reprendre le focus en boucle.
    private const string TypingScript = @"
        document.addEventListener('pointerdown', e => {
            const t = e.target && e.target.closest ? e.target.closest('input, textarea, [contenteditable=""""], [contenteditable=""true""], [contenteditable=""plaintext-only""], [role=""textbox""]') : null;
            if (t && e.isTrusted) window.chrome.webview.postMessage('typing');
        }, true);";

    /// <summary>Un champ de saisie vient de recevoir le focus : la fenêtre doit pouvoir prendre le focus clavier.</summary>
    public event Action? TypingStarted;

    private static readonly Brush DangerBrush = new SolidColorBrush(Color.FromRgb(0xF0, 0x47, 0x47));

    private bool _ready;
    private bool _busy;
    private readonly DispatcherTimer _notifTimer = new();

    public DiscordCard()
    {
        InitializeComponent();
        Loaded += async (_, _) => await InitWebAsync();

        _notifTimer.Tick += (_, _) => { _notifTimer.Stop(); NotifBar.Visibility = Visibility.Collapsed; };

        var poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        poll.Tick += async (_, _) => await PollAsync();
        poll.Start();
    }

    /// <summary>Donne le focus clavier à la page (après que la fenêtre a été activée).</summary>
    public void FocusWeb() => Web.Focus();

    // ---------- Client web ----------

    private async Task InitWebAsync()
    {
        try
        {
            await Web.EnsureCoreWebView2Async(await Services.WebEnvironment.GetAsync());
            var core = Web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            Web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x1E, 0x1F, 0x22);
            Web.ZoomFactor = Zoom;

            await core.AddScriptToExecuteOnDocumentCreatedAsync(TypingScript);
            core.WebMessageReceived += (_, e) =>
            {
                if (e.TryGetWebMessageAsString() == "typing") TypingStarted?.Invoke();
            };

            core.PermissionRequested += OnPermissionRequested;
            core.NotificationReceived += OnNotificationReceived;
            core.DocumentTitleChanged += (_, _) => UpdateUnread(core.DocumentTitle);
            core.NewWindowRequested += OnNewWindowRequested;

            string url = HomeUrl;
#if DEBUG
            if (!string.IsNullOrEmpty(DebugUrl)) url = DebugUrl;
#endif
            core.Navigate(url);
            _ready = true;
        }
        catch (Exception ex)
        {
            NotifText.Text = "Discord indisponible : " + ex.Message;
            NotifBar.Visibility = Visibility.Visible;
        }
    }

    private static bool IsDiscordHost(string uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u)) return false;
#if DEBUG
        if (!string.IsNullOrEmpty(DebugUrl) && u.IsLoopback) return true;
#endif
        return u.Host == "discord.com" || u.Host.EndsWith(".discord.com", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>La voix et les notifications ne marchent que si on autorise micro, caméra et notifications — uniquement pour Discord.</summary>
    private static void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        if (!IsDiscordHost(e.Uri)) return;
        if (e.PermissionKind is CoreWebView2PermissionKind.Microphone or CoreWebView2PermissionKind.Camera
            or CoreWebView2PermissionKind.Notifications)
            e.State = CoreWebView2PermissionState.Allow;
    }

    /// <summary>Les liens vers des sites extérieurs s'ouvrent dans le navigateur de l'utilisateur ; Discord reste dans la carte.</summary>
    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (IsDiscordHost(e.Uri)) { Web.CoreWebView2.Navigate(e.Uri); return; }
        if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp))
        {
            try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch { /* sans navigateur */ }
        }
    }

    // ---------- Notifications et messages non lus ----------

    private void OnNotificationReceived(object? sender, CoreWebView2NotificationReceivedEventArgs e)
    {
        e.Handled = true;                               // pas de notification Windows : on l'affiche dans la carte
        var n = e.Notification;
        string title = n.Title ?? "", body = n.Body ?? "";
        n.ReportShown();
        Dispatcher.BeginInvoke(() => ShowNotification(title, body));
    }

    private void ShowNotification(string title, string body)
    {
        body = Regex.Replace(body, @"\s+", " ").Trim();
        if (body.Length > 160) body = body[..160] + "…";
        NotifText.Inlines.Clear();
        NotifText.Inlines.Add(new System.Windows.Documents.Run(title) { FontWeight = FontWeights.SemiBold });
        if (body.Length > 0)
            NotifText.Inlines.Add(new System.Windows.Documents.Run("  " + body) { Foreground = (Brush)FindResource("MutedBrush") });
        NotifBar.Visibility = Visibility.Visible;
        _notifTimer.Interval = NotifDuration;
        _notifTimer.Stop();
        _notifTimer.Start();
    }

    /// <summary>Discord indique les messages non lus dans le titre de la page : « (3) Discord… » (mentions) ou « • Discord… ».</summary>
    private void UpdateUnread(string title)
    {
        var m = Regex.Match(title ?? "", @"^\((\d+)\)");
        if (m.Success) { UnreadText.Text = m.Groups[1].Value; UnreadPill.Visibility = Visibility.Visible; }
        else if ((title ?? "").StartsWith('•')) { UnreadText.Text = "•"; UnreadPill.Visibility = Visibility.Visible; }
        else UnreadPill.Visibility = Visibility.Collapsed;
    }

    // ---------- Contrôles vocaux ----------

    private async Task PollAsync()
    {
        if (!_ready || _busy) return;
        _busy = true;
        try
        {
            string json = await Web.CoreWebView2.ExecuteScriptAsync(ReadScript);
            if (string.IsNullOrEmpty(json) || json == "null") { ApplyVoice(false, false, false, false, false); return; }
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            ApplyVoice(r.GetProperty("mic").GetBoolean(), r.GetProperty("deaf").GetBoolean(), r.GetProperty("voice").GetBoolean(),
                       r.GetProperty("muted").GetBoolean(), r.GetProperty("deafened").GetBoolean());
        }
        catch { /* page en cours de chargement */ }
        finally { _busy = false; }
    }

    private void ApplyVoice(bool mic, bool deaf, bool voice, bool muted, bool deafened)
    {
        // Pas de boutons vocaux tant que l'interface de Discord ne les expose pas (page de connexion, chargement)
        MicButton.Visibility = mic ? Visibility.Visible : Visibility.Collapsed;
        DeafButton.Visibility = deaf ? Visibility.Visible : Visibility.Collapsed;
        MicButton.IsEnabled = mic;
        DeafButton.IsEnabled = deaf;
        LeaveButton.Visibility = voice ? Visibility.Visible : Visibility.Collapsed;

        MicGlyph.Text = muted ? "" : "";
        MicGlyph.Foreground = muted ? DangerBrush : (Brush)FindResource("TextBrush");
        MicButton.ToolTip = muted ? "Réactiver le micro" : "Couper le micro";

        DeafGlyph.Foreground = deafened ? DangerBrush : (Brush)FindResource("TextBrush");
        DeafButton.ToolTip = deafened ? "Réactiver le casque" : "Couper le casque";
    }

    private Task Run(string script) => _ready ? Web.CoreWebView2.ExecuteScriptAsync(script) : Task.CompletedTask;

    private async void Mic_Click(object sender, RoutedEventArgs e) { await Run(MicScript); await Task.Delay(150); await PollAsync(); }
    private async void Deaf_Click(object sender, RoutedEventArgs e) { await Run(DeafScript); await Task.Delay(150); await PollAsync(); }
    private async void Leave_Click(object sender, RoutedEventArgs e) { await Run(LeaveScript); await Task.Delay(300); await PollAsync(); }
}
