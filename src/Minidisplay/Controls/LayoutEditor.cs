using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Minidisplay.Services;

namespace Minidisplay.Controls;

/// <summary>
/// Mode « Organiser » : les tuiles sont représentées par des blocs (les pages web sont des fenêtres natives sur lesquelles
/// on ne peut rien dessiner). On glisse un bloc pour changer l'ordre, les poignées pour changer les largeurs.
/// Rien n'est appliqué aux vraies tuiles avant « Terminé ».
/// </summary>
public sealed class LayoutEditor : UserControl
{
    private const double HandleWidth = 16;

    private List<TileSlot> _slots = new();
    private readonly StackPanel _presets = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _actions = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Grid _blocks = new() { Margin = new Thickness(0, 8, 0, 0) };
    private readonly Dictionary<string, (Border Block, TextBlock Percent)> _views = new();
    private string? _dragId;

    /// <summary>Fin du mode : la nouvelle disposition, ou null si l'utilisateur annule.</summary>
    public event Action<List<TileSlot>?>? Closed;

    public LayoutEditor()
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
        root.RowDefinitions.Add(new RowDefinition());

        var bar = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.Children.Add(_presets);
        Grid.SetColumn(_actions, 1);
        bar.Children.Add(_actions);
        root.Children.Add(bar);

        Grid.SetRow(_blocks, 1);
        root.Children.Add(_blocks);
        Content = root;
    }

    public void Open(IEnumerable<TileSlot> current)
    {
        _slots = TileLayout.Normalize(current);
        Rebuild();
    }

    // ---------- Construction ----------

    private Button TextButton(string text, Action click, bool accent = false)
    {
        // Le style du bouton n'a pas de fond (il gère le survol) : le fond permanent est porté par le contenu
        var label = new TextBlock { Text = text, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var face = new Border { Height = 30, CornerRadius = new CornerRadius(5), Padding = new Thickness(12, 0, 12, 0), Child = label };
        face.SetResourceReference(Border.BackgroundProperty, accent ? "AccentBrush" : "Card2Brush");
        if (accent) label.Foreground = Brushes.White;

        var button = new Button
        {
            Style = (Style)FindResource("FlyoutButton"), Height = 34, Padding = new Thickness(2),
            Margin = new Thickness(2, 0, 2, 0), Content = face
        };
        button.Click += (_, _) => click();
        return button;
    }

    private static TextBlock Label(string text, double size, string brush, FontWeight? weight = null)
    {
        var label = new TextBlock { Text = text, FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, FontWeight = weight ?? FontWeights.Normal };
        label.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return label;
    }

    /// <summary>Reconstruit la barre et les blocs (après un ajout ou un retrait).</summary>
    private void Rebuild()
    {
        _presets.Children.Clear();
        if (_slots.Count > 1)
        {
            _presets.Children.Add(TextButton("Parts égales", () => SetSlots(TileLayout.Equal(_slots))));
            foreach (var slot in _slots)
            {
                string id = slot.Id;
                _presets.Children.Add(TextButton(TileLayout.TypeOf(id).Name + " large", () => SetSlots(TileLayout.Emphasize(_slots, id))));
            }
        }

        _actions.Children.Clear();
        foreach (var type in TileLayout.Catalog.Where(t => _slots.Count < TileLayout.MaxTiles && _slots.All(s => s.Id != t.Id)))
        {
            string id = type.Id;
            _actions.Children.Add(TextButton("+ " + type.Name, () => { _slots = TileLayout.Add(_slots, id); Rebuild(); }));
        }
        _actions.Children.Add(TextButton("Annuler", () => Closed?.Invoke(null)));
        _actions.Children.Add(TextButton("Terminé", () => Closed?.Invoke(_slots), accent: true));

        _blocks.Children.Clear();
        _blocks.ColumnDefinitions.Clear();
        _views.Clear();

        for (int i = 0; i < _slots.Count; i++)
        {
            if (i > 0)
            {
                _blocks.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(HandleWidth) });
                var handle = BuildHandle(i - 1);
                Grid.SetColumn(handle, 2 * i - 1);
                _blocks.Children.Add(handle);
            }
            _blocks.ColumnDefinitions.Add(new ColumnDefinition());
            _blocks.Children.Add(BuildBlock(_slots[i].Id));
        }
        Refresh();
    }

    private Border BuildBlock(string id)
    {
        var type = TileLayout.TypeOf(id);
        var percent = Label("", 15, "MutedBrush");

        var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var glyph = Label(type.Glyph, 44, "TextBrush");
        glyph.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        center.Children.Add(glyph);
        center.Children.Add(Label(type.Name, 22, "TextBrush", FontWeights.SemiBold));
        center.Children.Add(percent);
        center.Children.Add(Label("Glisser pour déplacer", 12, "MutedBrush"));

        var content = new Grid();
        content.Children.Add(center);
        if (_slots.Count > 1)
        {
            var remove = TextButton("✕", () => { _slots = TileLayout.Remove(_slots, id); Rebuild(); });
            remove.HorizontalAlignment = HorizontalAlignment.Right;
            remove.VerticalAlignment = VerticalAlignment.Top;
            remove.Width = 42;
            remove.Margin = new Thickness(0, 8, 8, 0);
            remove.ToolTip = "Retirer la tuile " + type.Name;
            content.Children.Add(remove);
        }

        var block = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), Cursor = Cursors.SizeAll, Child = content };
        block.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        block.SetResourceReference(Border.BorderBrushProperty, "LineBrush");

        block.MouseLeftButtonDown += (_, _) =>
        {
            _dragId = id;
            block.CaptureMouse();
            block.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        };
        block.MouseMove += (_, e) => { if (_dragId == id && block.IsMouseCaptured) DragBlock(id, e.GetPosition(_blocks).X); };
        block.MouseLeftButtonUp += (_, _) => block.ReleaseMouseCapture();
        block.LostMouseCapture += (_, _) =>
        {
            _dragId = null;
            block.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
        };

        _views[id] = (block, percent);
        return block;
    }

    private Border BuildHandle(int boundary)
    {
        var grip = new Border { Width = 4, Height = 64, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center };
        grip.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        var handle = new Border { Background = Brushes.Transparent, Cursor = Cursors.SizeWE, Child = grip };

        handle.MouseLeftButtonDown += (_, _) => handle.CaptureMouse();
        handle.MouseLeftButtonUp += (_, _) => handle.ReleaseMouseCapture();
        handle.MouseMove += (_, e) =>
        {
            if (!handle.IsMouseCaptured) return;
            double usable = _blocks.ActualWidth - HandleWidth * (_slots.Count - 1);
            if (usable <= 0) return;
            double before = _slots.Take(boundary).Sum(s => s.Width);
            double x = e.GetPosition(_blocks).X - HandleWidth * boundary - HandleWidth / 2;
            SetSlots(TileLayout.Resize(_slots, boundary, x / usable * 100 - before));
        };
        return handle;
    }

    // ---------- Mise à jour ----------

    /// <summary>Le bloc glissé prend la place d'un voisin dès que le pointeur dépasse la moitié de celui-ci.</summary>
    private void DragBlock(string id, double x)
    {
        int index = _slots.FindIndex(s => s.Id == id);
        double usable = _blocks.ActualWidth - HandleWidth * (_slots.Count - 1);
        double Left(int i) => _slots.Take(i).Sum(s => s.Width) / 100.0 * usable + HandleWidth * i;
        double Middle(int i) => Left(i) + _slots[i].Width / 200.0 * usable;

        if (index + 1 < _slots.Count && x > Middle(index + 1)) SetSlots(TileLayout.Move(_slots, id, index + 1));
        else if (index > 0 && x < Middle(index - 1)) SetSlots(TileLayout.Move(_slots, id, index - 1));
    }

    private void SetSlots(List<TileSlot> slots)
    {
        _slots = slots;
        Refresh();
    }

    /// <summary>Replace les blocs sans les recréer (un glissement en cours garde la souris).</summary>
    private void Refresh()
    {
        for (int i = 0; i < _slots.Count; i++)
        {
            var (block, percent) = _views[_slots[i].Id];
            Grid.SetColumn(block, 2 * i);
            _blocks.ColumnDefinitions[2 * i].Width = new GridLength(_slots[i].Width, GridUnitType.Star);
            percent.Text = _slots[i].Width + " %";
        }
    }
}
