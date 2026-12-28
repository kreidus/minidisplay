using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;

namespace Minidisplay.Controls;

/// <summary>
/// Une page web qui remplit toute la tuile : Discord (client web officiel) ou un site ajouté par l'utilisateur.
/// Les contrôles sont ceux de la page. La connexion à chaque site est conservée.
/// </summary>
public partial class WebCard : UserControl
{
    private const string DiscordUrl = "https://discord.com/app";
    private const double Zoom = 0.8;                       // les tuiles sont basses : on réduit un peu l'interface

    private readonly string _homeUrl;
    private readonly bool _discord;                        // seul Discord reçoit micro, caméra et notifications d'office

    public static WebCard Discord() => new(DiscordUrl, discord: true);
    public static WebCard Site(string url) => new(url, discord: false);
    private const double InnerRadius = 11;                 // rayon du cadre (12) moins l'épaisseur de la bordure (1)

#if DEBUG
    // Aide au développement : permet de charger une page de test locale à la place de Discord
    private static readonly string? DebugUrl = Environment.GetEnvironmentVariable("MINIDISPLAY_DISCORD_URL");
#endif

    // Quand l'utilisateur CLIQUE dans un champ de saisie, on prévient Minidisplay : la fenêtre (qui ne prend jamais le focus
    // d'habitude) doit alors pouvoir le prendre pour le clavier. On n'écoute pas « focusin » : Discord donne le focus au champ
    // de lui-même (changement de salon) et Minidisplay le redonne à la page, ce qui ferait reprendre le focus en boucle.
    private const string TypingScript = @"
        document.addEventListener('pointerdown', e => {
            const t = e.target && e.target.closest ? e.target.closest('input, textarea, [contenteditable=""""], [contenteditable=""true""], [contenteditable=""plaintext-only""], [role=""textbox""]') : null;
            if (t && e.isTrusted) window.chrome.webview.postMessage('typing');
        }, true);";

    /// <summary>L'utilisateur a cliqué dans un champ de saisie : la fenêtre doit pouvoir prendre le focus clavier.</summary>
    public event Action? TypingStarted;

    private bool _ready;

    private WebCard(string url, bool discord)
    {
        (_homeUrl, _discord) = (url, discord);
        InitializeComponent();
        Web.HostResized += ApplyRoundClip;
        Loaded += async (_, _) => { if (!_started) { _started = true; await InitWebAsync(); } };
    }

    private bool _started;
    private bool _disposed;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    private bool IsCursorOverPage() =>
        Web.Handle != IntPtr.Zero && GetCursorPos(out var p) && GetWindowRect(Web.Handle, out var r) &&
        p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;

    /// <summary>Tuile retirée : la page est fermée (un salon vocal en cours est quitté).</summary>
    public void Dispose()
    {
        _disposed = true;
        _ready = false;
        Web.Dispose();
    }

    /// <summary>Donne le focus clavier à la page (après que la fenêtre a été activée).</summary>
    public void FocusWeb() => Web.Focus();

    // ---------- Client web ----------

    private async Task InitWebAsync()
    {
        try
        {
            var env = await Services.WebEnvironment.GetAsync();
            if (_disposed) return;
            await Web.EnsureCoreWebView2Async(env);
            if (_disposed) return;
            var core = Web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            Web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x1E, 0x1F, 0x22);
            Web.ZoomFactor = Zoom;

            await core.AddScriptToExecuteOnDocumentCreatedAsync(TypingScript);
            core.WebMessageReceived += (_, e) =>
            {
                // Une page peut envoyer n'importe quoi, quand elle veut : on n'écoute que « typing » pendant que la souris
                // est sur la tuile, pour qu'elle ne puisse pas prendre le clavier toute seule
                if (e.WebMessageAsJson == "\"typing\"" && IsCursorOverPage()) TypingStarted?.Invoke();
            };

            if (_discord) core.PermissionRequested += OnPermissionRequested;   // ailleurs, WebView2 demande à l'utilisateur
            core.NewWindowRequested += (_, e) => WebPopups.Handle(this, core, e, IsOwnSite);
            core.ProcessFailed += (_, e) => OnProcessFailed(e.ProcessFailedKind);

            string url = _homeUrl;
#if DEBUG
            if (_discord && !string.IsNullOrEmpty(DebugUrl)) url = DebugUrl;
#endif
            core.Navigate(url);
            _ready = true;
            ApplyRoundClip();
        }
        catch (Exception ex)
        {
            Content = new TextBlock
            {
                Text = "Page indisponible : " + ex.Message, Margin = new Thickness(20),
                TextWrapping = TextWrapping.Wrap, Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush")
            };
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

    private bool IsOwnSite(Uri uri) => _discord
        ? IsDiscordHost(uri.AbsoluteUri)
        : uri.Host.Equals(new Uri(_homeUrl).Host, StringComparison.OrdinalIgnoreCase);

    /// <summary>La page ne répond plus : la tuile doit être recréée.</summary>
    public event Action? Failed;

    private void OnProcessFailed(CoreWebView2ProcessFailedKind kind)
    {
        Services.ErrorLog.Write((_discord ? "Discord : " : "Tuile web : ") + kind);
        if (_disposed) return;
        if (kind == CoreWebView2ProcessFailedKind.RenderProcessExited) Web.CoreWebView2.Reload();
        else if (kind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
        {
            _ready = false;
            Dispatcher.BeginInvoke(() => Failed?.Invoke());
        }
    }

    // ---------- Angles arrondis ----------

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseW, int ellipseH);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

    /// <summary>
    /// Le client web est une fenêtre native carrée (WPF ne peut pas la découper) : on lui applique une région arrondie
    /// de même rayon que le cadre, ce qui masque la page sur les quelques pixels des angles.
    /// </summary>
    private void ApplyRoundClip()
    {
        if (!_ready) return;
        IntPtr hwnd = Web.Handle;
        if (hwnd == IntPtr.Zero || !GetClientRect(hwnd, out var r)) return;
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        if (w <= 0 || h <= 0) return;

        double scale = Web.ActualWidth > 0 ? w / Web.ActualWidth : 1;     // pixels physiques par unité WPF
        int diameter = (int)Math.Round(2 * InnerRadius * scale);
        SetWindowRgn(hwnd, CreateRoundRectRgn(0, 0, w + 1, h + 1, diameter, diameter), true);   // la fenêtre devient propriétaire de la région
    }
}
