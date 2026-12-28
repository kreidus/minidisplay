using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Minidisplay.Controls;
using Minidisplay.Services;

namespace Minidisplay;

/// <summary>Tuiles modulables : création / retrait, ordre et largeurs, pleine largeur, mode « Organiser ».</summary>
public partial class MainWindow
{
    private const double TileGap = 4;
    private const double Offscreen = 2000;     // bien plus que la hauteur de la fenêtre

    private readonly Dictionary<string, FrameworkElement> _tiles = new();
    private List<TileSlot> _layout = new();
    private SystemCard? _system;      // conservé quand la tuile est retirée : seule sa mesure est arrêtée
    private string? _fullTile;

    private void InitTiles()
    {
        Editor.Closed += CloseEditor;
        Form.Closed += CloseForm;
        RefreshCatalog();
        _layout = TileLayout.Normalize(Settings.Current.Tiles);
        ApplyLayout();
    }

    private FrameworkElement CreateTile(string id)
    {
        switch (id)
        {
            case "music":
                var music = new MusicCard();
                music.BrowseModeChanged += on => { _musicBrowse = on; UpdateInteractive(); };
                music.AddServiceRequested += OpenMusicForm;
                music.Failed += () => Recreate("music", music);
                return music;

            case "discord":
                return Recoverable("discord", Typable(WebCard.Discord()));

            case "system":
                _system ??= new SystemCard();
                _system.Start();
                return _system;

            default:
                return Recoverable(id, Typable(WebCard.Site(Settings.Current.WebTiles.First(s => s.Id == id).Url)));
        }
    }

    private WebCard Recoverable(string id, WebCard card)
    {
        card.Failed += () => Recreate(id, card);
        return card;
    }

    private readonly List<DateTime> _recreations = new();

    /// <summary>Le navigateur intégré s'est arrêté : les tuiles concernées sont reconstruites (10 fois par 5 minutes au plus).</summary>
    private void Recreate(string id, FrameworkElement failed)
    {
        if (!_tiles.TryGetValue(id, out var tile) || tile != failed) return;
        _recreations.RemoveAll(t => DateTime.UtcNow - t > TimeSpan.FromMinutes(5));
        if (_recreations.Count >= 10) return;
        _recreations.Add(DateTime.UtcNow);

        Services.WebEnvironment.Reset();
        DestroyTile(id);
        ApplyLayout();
    }

    private WebCard Typable(WebCard card)
    {
        card.TypingStarted += () =>
        {
            if (_webTyping) return;      // déjà actif : on ne reprend pas le focus à chaque clic
            _webTyping = true; UpdateInteractive(); card.FocusWeb();
        };
        return card;
    }

    /// <summary>Arrête une tuile retirée et libère sa mémoire (page web fermée, mesures suspendues).</summary>
    private void DestroyTile(string id)
    {
        var tile = _tiles[id];
        _tiles.Remove(id);
        TilesHost.Children.Remove(tile);

        switch (tile)
        {
            case MusicCard music: music.Dispose(); _musicBrowse = false; break;
            case WebCard web: web.Dispose(); _webTyping = false; break;
            case SystemCard system: system.Stop(); break;
        }
        if (_hwnd != IntPtr.Zero) UpdateInteractive();
    }

    /// <summary>
    /// Applique la disposition. Les tuiles restent enfants de la même grille : changer l'ordre ne modifie que leur colonne
    /// (les pages web ne sont pas rechargées). En pleine largeur, les autres sont mises de côté et continuent de fonctionner.
    /// </summary>
    private void ApplyLayout()
    {
        foreach (var id in _tiles.Keys.Where(id => _layout.All(s => s.Id != id)).ToList()) DestroyTile(id);
        if (_fullTile != null && (_layout.Count < 2 || _layout.All(s => s.Id != _fullTile))) _fullTile = null;

        TilesHost.ColumnDefinitions.Clear();
        for (int i = 0; i < _layout.Count; i++)
        {
            var slot = _layout[i];
            if (!_tiles.TryGetValue(slot.Id, out var tile))
            {
                _tiles[slot.Id] = tile = CreateTile(slot.Id);
                TilesHost.Children.Add(tile);
            }

            if (i > 0) TilesHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_fullTile == null ? TileGap : 0) });
            double weight = _fullTile == null ? slot.Width : slot.Id == _fullTile ? 1 : 0;
            TilesHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
            bool aside = weight == 0;
            Grid.SetColumn(tile, aside ? 0 : 2 * i);
            Grid.SetColumnSpan(tile, aside ? 2 * _layout.Count - 1 : 1);
            Park(tile, aside);
        }
        BuildTileButtons();
    }

    /// <summary>
    /// Met un élément de côté en le déplaçant sous la fenêtre. On ne le masque pas : une page web masquée se met en pause
    /// sur certains services (coupure du son).
    /// </summary>
    private static void Park(FrameworkElement element, bool aside) =>
        element.Margin = aside ? new Thickness(0, Offscreen, 0, -Offscreen) : new Thickness(0);

    /// <summary>Un bouton par tuile à gauche de la barre : pleine largeur, puis retour à la disposition.</summary>
    private void BuildTileButtons()
    {
        TileButtons.Children.Clear();
        if (_layout.Count < 2) return;

        // Les couleurs sont liées aux ressources du thème : elles suivent le passage clair / sombre
        var separator = new Border { Width = 1, Height = 20, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        separator.SetResourceReference(Border.BackgroundProperty, "LineBrush");
        TileButtons.Children.Add(separator);

        foreach (var slot in _layout)
        {
            var type = TileLayout.TypeOf(slot.Id);
            bool full = _fullTile == slot.Id;
            var glyph = new TextBlock
            {
                Text = type.Glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 17,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            glyph.SetResourceReference(TextBlock.ForegroundProperty, full ? "AccentBrush" : "TextBrush");
            var button = new Button
            {
                Style = (Style)FindResource("TbButton"),
                ToolTip = full ? "Revenir à la disposition" : type.Name + " en pleine largeur",
                Content = new Grid { Width = 34, Height = 34, Children = { glyph } }
            };
            System.Windows.Automation.AutomationProperties.SetName(button, type.Name + " en pleine largeur");
            if (full) button.SetResourceReference(BackgroundProperty, "Card2Brush");

            string id = slot.Id;
            button.Click += (_, _) => { _fullTile = _fullTile == id ? null : id; ApplyLayout(); };
            TileButtons.Children.Add(button);
        }
    }

    // ---------- Sites ajoutés par l'utilisateur ----------

    private static void RefreshCatalog()
    {
        TileLayout.Custom.Clear();
        TileLayout.Custom.AddRange(Settings.Current.WebTiles.Select(s => new TileType(s.Id, s.Name, "\uE774")));
    }

    private void AddWebTile_Click(object sender, RoutedEventArgs e) => OpenForm(
        "Ajouter une tuile web", "TUILES WEB", () => Settings.Current.WebTiles, AddWebTile, DeleteWebTile);

    private void OpenMusicForm() => OpenForm(
        "Ajouter un service de musique", "SERVICES AJOUTÉS", () => Settings.Current.CustomMusic, AddMusicService, DeleteMusicService);

    private void OpenForm(string title, string listTitle, Func<IEnumerable<WebSite>> sites,
                          Func<string, string, string?> add, Action<string> delete)
    {
        Flyout.IsOpen = false;
        if (Editor.Visibility == Visibility.Visible) CloseEditor(null);

        Form.Open(title, listTitle, sites, add, delete);
        Park(TilesHost, true);                           // les fenêtres des pages web ne doivent pas rester devant
        TileButtons.IsEnabled = false;
        Form.Visibility = Visibility.Visible;

        _formOpen = true;
        UpdateInteractive();                             // saisie au clavier
        Dispatcher.BeginInvoke(Form.FocusFirstField, System.Windows.Threading.DispatcherPriority.Input);
    }

    private void CloseForm()
    {
        Form.Visibility = Visibility.Collapsed;
        Park(TilesHost, false);
        TileButtons.IsEnabled = true;
        _formOpen = false;
        UpdateInteractive();
    }

    private static string NewId(string prefix) => prefix + ":" + Guid.NewGuid().ToString("N")[..8];

    private string? AddWebTile(string name, string url)
    {
        var site = new WebSite(NewId("web"), name, url);
        Settings.Current.WebTiles.Add(site);
        RefreshCatalog();
        bool room = _layout.Count < TileLayout.MaxTiles;
        if (room) SetLayout(TileLayout.Add(_layout, site.Id));
        Settings.Current.Save();
        return room ? null : $"Enregistrée, mais {TileLayout.MaxTiles} tuiles sont déjà affichées : retire-en une dans « Organiser ».";
    }

    private void DeleteWebTile(string id)
    {
        Settings.Current.WebTiles.RemoveAll(s => s.Id == id);
        var remaining = _layout.Where(s => s.Id != id).ToList();
        RefreshCatalog();
        SetLayout(remaining);
        Settings.Current.Save();
    }

    private void SetLayout(List<TileSlot> layout)
    {
        _layout = TileLayout.Normalize(layout);
        Settings.Current.Tiles = _layout;
        ApplyLayout();
    }

    private MusicCard? Music => _tiles.GetValueOrDefault("music") as MusicCard;

    private string? AddMusicService(string name, string url)
    {
        var site = new WebSite(NewId("music"), name, url);
        Settings.Current.CustomMusic.Add(site);
        Settings.Current.MusicService = site.Id;
        Settings.Current.Save();
        Music?.SelectService(site.Id);
        return null;
    }

    private void DeleteMusicService(string id)
    {
        Settings.Current.CustomMusic.RemoveAll(s => s.Id == id);
        if (Settings.Current.MusicService == id) Music?.SelectService(MusicServices.BuiltIn[0].Id);
        Settings.Current.Save();
    }

    // ---------- Mode « Organiser » ----------

    private void Organize_Click(object sender, RoutedEventArgs e)
    {
        Flyout.IsOpen = false;
        if (_formOpen) CloseForm();
        _fullTile = null;
        ApplyLayout();

        Park(TilesHost, true);                           // les fenêtres des pages web ne doivent pas rester devant
        TileButtons.IsEnabled = false;
        Editor.Open(_layout);
        Editor.Visibility = Visibility.Visible;
    }

    private void CloseEditor(List<Services.TileSlot>? result)
    {
        Editor.Visibility = Visibility.Collapsed;
        Park(TilesHost, false);
        TileButtons.IsEnabled = true;
        if (result == null) return;

        SetLayout(result);
        Settings.Current.Save();
    }
}
