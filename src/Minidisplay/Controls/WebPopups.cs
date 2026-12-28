using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Minidisplay.Native;

namespace Minidisplay.Controls;

/// <summary>
/// Demandes de nouvelle fenêtre d'une page. Une connexion (Google, Apple…) s'ouvre dans une vraie fenêtre, posée sur
/// l'écran de Minidisplay : la page d'origine reste en place et reçoit la réponse. Les autres liens du même site restent
/// dans la tuile, ceux d'un autre site vont dans le navigateur de l'utilisateur.
/// </summary>
internal static class WebPopups
{
    private static readonly string[] SignInHosts =
    {
        "accounts.google.com", "appleid.apple.com", "idmsa.apple.com", "www.facebook.com", "m.facebook.com",
        "accounts.spotify.com", "login.live.com", "login.microsoftonline.com", "www.amazon.fr", "api-auth.soundcloud.com",
        "secure.soundcloud.com", "login.tidal.com"
    };

    public static async void Handle(FrameworkElement owner, CoreWebView2 core,
                                    CoreWebView2NewWindowRequestedEventArgs e, Func<Uri, bool> isOwnSite)
    {
        e.Handled = true;
        bool web = Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) &&
                   (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        var features = e.WindowFeatures;

        // Une fenêtre de connexion : taille demandée, adresse vide remplie ensuite par script, ou fournisseur connu
        bool popup = features.HasSize || features.HasPosition || e.Uri is "about:blank" or "" ||
                     (web && SignInHosts.Contains(uri!.Host, StringComparer.OrdinalIgnoreCase));
        if (!popup)
        {
            if (!web) return;
            if (isOwnSite(uri!)) core.Navigate(uri!.AbsoluteUri);
            else try { Process.Start(new ProcessStartInfo(uri!.AbsoluteUri) { UseShellExecute = true }); } catch { /* sans navigateur */ }
            return;
        }

        var deferral = e.GetDeferral();
        Window? window = null;
        try
        {
            var view = new WebView2();
            window = BuildWindow(owner, view);
            window.Show();
            await view.EnsureCoreWebView2Async(core.Environment);
            view.CoreWebView2.WindowCloseRequested += (_, _) => window.Close();
            e.NewWindow = view.CoreWebView2;      // conserve le lien avec la page d'origine (window.opener)
        }
        catch (Exception ex)
        {
            Services.ErrorLog.Write("Fenêtre de connexion impossible", ex);
            window?.Close();
        }
        finally { deferral.Complete(); }
    }

    private static Window BuildWindow(FrameworkElement owner, WebView2 view)
    {
        var close = new Button { Content = "Fermer la fenêtre", Padding = new Thickness(14, 2, 14, 2), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 14, 4) };
        var root = new DockPanel();
        DockPanel.SetDock(close, Dock.Top);
        root.Children.Add(close);
        root.Children.Add(view);

        var window = new Window
        {
            Title = "Minidisplay - connexion", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, Topmost = true, WindowStartupLocation = WindowStartupLocation.Manual,
            Width = 800, Height = 400, Content = root, Background = new SolidColorBrush(Color.FromRgb(0x17, 0x18, 0x1D))
        };
        close.Click += (_, _) => window.Close();
        window.Closed += (_, _) => view.Dispose();

        // Au centre de l'écran où se trouve la tuile, sur toute sa hauteur utile (au pixel près, comme la fenêtre principale)
        window.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            var screen = Services.MonitorService.Resolve(Services.Settings.Current.MonitorDevice);
            int width = Math.Min(900, screen.Width), height = screen.Height - 5;
            NativeMethods.SetWindowPos(handle, NativeMethods.HWND_TOPMOST,
                screen.X + (screen.Width - width) / 2, screen.Y + 5, width, height, NativeMethods.SWP_SHOWWINDOW);
        };
        return window;
    }
}
