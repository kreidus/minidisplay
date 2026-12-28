using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Minidisplay.Models;

namespace Minidisplay;

/// <summary>Réorganisation des icônes de la barre : on en saisit une et on la glisse à sa nouvelle place.</summary>
public partial class MainWindow
{
    private TaskbarItem? _dragItem;
    private Point _dragStart;
    private bool _dragging;

    private void InitTaskbarDrag()
    {
        TaskbarList.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _dragItem = (e.OriginalSource as FrameworkElement)?.DataContext as TaskbarItem;
            _dragStart = e.GetPosition(TaskbarList);
        };
        TaskbarList.PreviewMouseMove += TaskbarDragMove;
        TaskbarList.PreviewMouseLeftButtonUp += (_, _) => EndTaskbarDrag();
        TaskbarList.LostMouseCapture += (_, e) => { if (e.OriginalSource == TaskbarList) EndTaskbarDrag(); };
    }

    private void TaskbarDragMove(object sender, MouseEventArgs e)
    {
        if (_dragItem == null || e.LeftButton != MouseButtonState.Pressed) return;
        double x = e.GetPosition(TaskbarList).X;

        if (!_dragging)
        {
            if (Math.Abs(x - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance) return;
            _dragging = true;
            _taskbar.Frozen = true;             // l'actualisation ne doit pas remettre les icônes en place en plein geste
            _dragItem.IsDragged = true;
            TaskbarList.CaptureMouse();         // le bouton perd la capture : relâcher ne comptera pas comme un clic
        }

        int current = _taskbar.Items.IndexOf(_dragItem);
        if (current < 0) return;
        int target = current;
        while (target < _taskbar.Items.Count - 1 && x > CenterOf(target + 1)) target++;
        while (target > 0 && x < CenterOf(target - 1)) target--;
        if (target != current)
        {
            _taskbar.Items.Move(current, target);
            TaskbarList.UpdateLayout();
        }
        e.Handled = true;
    }

    private double CenterOf(int index)
    {
        if (TaskbarList.ItemContainerGenerator.ContainerFromIndex(index) is not ContentPresenter item) return double.NaN;
        return item.TranslatePoint(new Point(item.ActualWidth / 2, 0), TaskbarList).X;
    }

    private void EndTaskbarDrag()
    {
        var item = _dragItem;
        _dragItem = null;
        if (!_dragging || item == null) return;

        _dragging = false;
        item.IsDragged = false;
        TaskbarList.ReleaseMouseCapture();
        _taskbar.SaveOrder();
        _taskbar.Frozen = false;
    }
}
