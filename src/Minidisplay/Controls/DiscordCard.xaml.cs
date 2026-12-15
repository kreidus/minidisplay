using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;

namespace Minidisplay.Controls;

/// <summary>
/// Module Discord : le client web officiel (discord.com/app) dans un WebView2, connecté au compte de l'utilisateur.
/// La page remplit toute la carte ; les contrôles (micro, casque, salons...) sont ceux de Discord lui-même.
/// Les notifications sont laissées à WebView2 / Windows.
/// </summary>
public partial class DiscordCard : UserControl
{
    private const string HomeUrl = "https://discord.com/app";
    private const double Zoom = 0.8;                       // la carte fait ~950 px de large : on réduit un peu l'interface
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

    public DiscordCard()
    {
        InitializeComponent();
        Loaded += async (_, _) => await InitWebAsync();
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
            core.NewWindowRequested += OnNewWindowRequested;

            string url = HomeUrl;
#if DEBUG
            if (!string.IsNullOrEmpty(DebugUrl)) url = DebugUrl;
#endif
            core.Navigate(url);
            _ready = true;
            ApplyRoundClip();
        }
        catch (Exception ex)
        {
            Content = new TextBlock
            {
                Text = "Discord indisponible : " + ex.Message, Margin = new Thickness(20),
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

    // ---------- Angles arrondis ----------

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseW, int ellipseH);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

    private void Web_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyRoundClip();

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
