using System.Windows;
using Microsoft.Web.WebView2.Wpf;

namespace Minidisplay.Controls;

/// <summary>
/// WebView2 qui signale le moment où sa fenêtre native vient d'être déplacée ou redimensionnée. L'événement SizeChanged
/// arrive avant : un découpage calculé à ce moment-là garderait l'ancienne taille.
/// </summary>
public sealed class ClippedWebView2 : WebView2
{
    public event Action? HostResized;

    protected override void OnWindowPositionChanged(Rect rcBoundingBox)
    {
        base.OnWindowPositionChanged(rcBoundingBox);
        HostResized?.Invoke();
    }
}
