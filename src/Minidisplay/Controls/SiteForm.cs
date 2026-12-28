using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Minidisplay.Services;

namespace Minidisplay.Controls;

/// <summary>
/// Saisie d'un site (nom et adresse) et liste des sites déjà ajoutés. Affiché à la place des tuiles : on ne peut rien
/// dessiner par-dessus les pages web. La fenêtre doit pouvoir prendre le focus clavier tant qu'il est ouvert.
/// </summary>
public sealed class SiteForm : UserControl
{
    private readonly TextBlock _title = new() { FontSize = 20, FontWeight = FontWeights.SemiBold };
    private readonly TextBox _name = Field();
    private readonly TextBox _url = Field();
    private readonly TextBlock _error = new() { FontSize = 13, Margin = new Thickness(0, 8, 0, 0), Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0x47, 0x47)) };
    private readonly TextBlock _listTitle = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
    private readonly StackPanel _list = new();

    private Func<string, string, string?> _add = (_, _) => null;
    private Func<IEnumerable<WebSite>> _sites = Enumerable.Empty<WebSite>;
    private Action<string> _delete = _ => { };

    public event Action? Closed;

    public SiteForm()
    {
        var root = new Grid { Margin = new Thickness(40, 24, 40, 16) };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });

        var form = new StackPanel();
        form.Children.Add(_title);
        form.Children.Add(Caption("Nom"));
        form.Children.Add(_name);
        form.Children.Add(Caption("Adresse (URL)"));
        form.Children.Add(_url);
        form.Children.Add(_error);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-2, 14, 0, 0) };
        buttons.Children.Add(TextButton("Ajouter", Submit, accent: true));
        buttons.Children.Add(TextButton("Fermer", () => Closed?.Invoke()));
        form.Children.Add(buttons);
        root.Children.Add(form);

        var side = new DockPanel();
        DockPanel.SetDock(_listTitle, Dock.Top);
        side.Children.Add(_listTitle);
        side.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Grid.SetColumn(side, 2);
        root.Children.Add(side);

        SetResourceReference(ForegroundProperty, "TextBrush");
        var card = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Child = root };
        card.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
        Content = card;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Submit(); }
            else if (e.Key == Key.Escape) { e.Handled = true; Closed?.Invoke(); }
        };
    }

    /// <param name="add">Enregistre le site ; renvoie un message s'il ne peut pas l'être.</param>
    public void Open(string title, string listTitle, Func<IEnumerable<WebSite>> sites, Func<string, string, string?> add, Action<string> delete)
    {
        _title.Text = title;
        _listTitle.Text = listTitle;
        (_sites, _add, _delete) = (sites, add, delete);
        _name.Text = _url.Text = _error.Text = "";
        FillList();
    }

    public void FocusFirstField() => Keyboard.Focus(_name);

    private void Submit()
    {
        var url = WebSite.NormalizeUrl(_url.Text);
        if (url == null) { _error.Text = "Adresse non valide. Exemple : https://www.exemple.fr"; return; }

        var name = _name.Text.Trim();
        if (name.Length == 0) name = new Uri(url).Host.Replace("www.", "");
        var problem = _add(name, url);
        if (problem != null) { _error.Text = problem; FillList(); return; }
        Closed?.Invoke();
    }

    private void FillList()
    {
        _list.Children.Clear();
        var sites = _sites().ToList();
        if (sites.Count == 0) _list.Children.Add(Muted("Aucun pour le moment.", 13));

        foreach (var site in sites)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var delete = TextButton("Supprimer", () => { _delete(site.Id); FillList(); });
            DockPanel.SetDock(delete, Dock.Right);
            row.Children.Add(delete);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = site.Name, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis });
            var url = Muted(site.Url, 11);
            url.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Children.Add(url);
            row.Children.Add(text);
            _list.Children.Add(row);
        }
    }

    private static TextBlock Muted(string text, double size)
    {
        var block = new TextBlock { Text = text, FontSize = size };
        block.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        return block;
    }

    private static TextBlock Caption(string text)
    {
        var block = Muted(text, 12);
        block.Margin = new Thickness(0, 12, 0, 4);
        return block;
    }

    private static TextBox Field()
    {
        var box = new TextBox { FontSize = 16, Height = 36, Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(1) };
        box.SetResourceReference(BackgroundProperty, "Card2Brush");
        box.SetResourceReference(ForegroundProperty, "TextBrush");
        box.SetResourceReference(BorderBrushProperty, "LineBrush");
        box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "TextBrush");
        return box;
    }

    private Button TextButton(string text, Action click, bool accent = false)
    {
        var label = new TextBlock { Text = text, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var face = new Border { Height = 32, MinWidth = 90, CornerRadius = new CornerRadius(5), Padding = new Thickness(12, 0, 12, 0), Child = label };
        face.SetResourceReference(Border.BackgroundProperty, accent ? "AccentBrush" : "Card2Brush");
        if (accent) label.Foreground = Brushes.White;

        var button = new Button { Height = 36, Padding = new Thickness(2), Content = face };
        button.SetResourceReference(StyleProperty, "FlyoutButton");
        button.Click += (_, _) => click();
        return button;
    }
}
