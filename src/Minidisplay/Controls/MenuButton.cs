using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Minidisplay.Controls;

/// <summary>
/// Un bouton qui ouvre un menu (Popup avec StaysOpen=False) le ferme quand on reclique dessus. Sans cela, le menu se
/// ferme à l'appui puis le clic le rouvre : on rend donc le bouton inerte tant que son menu est ouvert. L'appui le ferme
/// comme n'importe quel clic à côté, et aucun clic n'atteint le bouton.
/// </summary>
internal static class MenuButton
{
    public static void Attach(ButtonBase button, Popup menu)
    {
        menu.Opened += (_, _) => button.IsHitTestVisible = false;
        // Rétabli après le traitement de l'appui qui vient de fermer le menu
        menu.Closed += (_, _) => button.Dispatcher.BeginInvoke(
            () => { if (!menu.IsOpen) button.IsHitTestVisible = true; }, DispatcherPriority.Background);
    }
}
