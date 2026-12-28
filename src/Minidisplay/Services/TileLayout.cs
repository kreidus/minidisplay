namespace Minidisplay.Services;

/// <summary>Une tuile affichée : son type et sa largeur en pourcentage de la zone des modules.</summary>
public sealed class TileSlot
{
    public string Id { get; set; } = "";
    public int Width { get; set; }

    public TileSlot() { }
    public TileSlot(string id, int width) { Id = id; Width = width; }
}

/// <summary>Un type de tuile du catalogue. Une nouvelle tuile s'ajoute ici et dans la fabrique de MainWindow.</summary>
public sealed record TileType(string Id, string Name, string Glyph);

/// <summary>
/// Disposition des tuiles : liste ordonnée, largeurs en pourcentages multiples de 5, total 100.
/// Toutes les opérations renvoient une nouvelle liste valide (au moins une tuile, chacune une seule fois).
/// </summary>
public static class TileLayout
{
    public const int Step = 5;
    public const int MinWidth = 20;

    /// <summary>Au-delà, les tuiles passeraient sous la largeur minimale.</summary>
    public const int MaxTiles = 100 / MinWidth;

    private static readonly TileType[] BuiltIn =
    {
        new("music", "Musique", "\uE8D6"),
        new("discord", "Discord", "\uE8F2"),
        new("system", "Système", "\uE950"),
    };

    /// <summary>Tuiles web de l'utilisateur, ajoutées au catalogue.</summary>
    public static List<TileType> Custom { get; } = new();

    public static IEnumerable<TileType> Catalog => BuiltIn.Concat(Custom);

    public static TileType TypeOf(string id) => Catalog.First(t => t.Id == id);

    public static List<TileSlot> Default() => new() { new("music", 25), new("discord", 50), new("system", 25) };

    /// <summary>Répare une liste lue dans les réglages (types inconnus, doublons, largeurs incohérentes).</summary>
    public static List<TileSlot> Normalize(IEnumerable<TileSlot>? slots)
    {
        var list = (slots ?? Enumerable.Empty<TileSlot>())
            .Where(s => s != null && Catalog.Any(t => t.Id == s.Id))
            .GroupBy(s => s.Id).Select(g => new TileSlot(g.Key, g.First().Width))
            .Take(MaxTiles).ToList();
        if (list.Count == 0) return Default();
        Fit(list);
        return list;
    }

    public static List<TileSlot> Remove(List<TileSlot> slots, string id)
    {
        var list = Copy(slots);
        if (list.Count > 1) list.RemoveAll(s => s.Id == id);
        Fit(list);
        return list;
    }

    /// <summary>Ajoute à droite avec une part égale ; les autres tuiles sont réduites en proportion.</summary>
    public static List<TileSlot> Add(List<TileSlot> slots, string id)
    {
        var list = Copy(slots);
        if (list.Count >= MaxTiles || list.Any(s => s.Id == id) || Catalog.All(t => t.Id != id)) return list;
        int share = 100 / (list.Count + 1);
        foreach (var s in list) s.Width = s.Width * (100 - share) / 100;
        list.Add(new TileSlot(id, share));
        Fit(list);
        return list;
    }

    public static List<TileSlot> Move(List<TileSlot> slots, string id, int index)
    {
        var list = Copy(slots);
        var item = list.FirstOrDefault(s => s.Id == id);
        if (item == null) return list;
        list.Remove(item);
        list.Insert(Math.Clamp(index, 0, list.Count), item);
        return list;
    }

    /// <summary>Déplace la frontière entre les tuiles <paramref name="boundary"/> et la suivante : les autres ne bougent pas.</summary>
    public static List<TileSlot> Resize(List<TileSlot> slots, int boundary, double leftWidth)
    {
        var list = Copy(slots);
        if (boundary < 0 || boundary >= list.Count - 1) return list;
        int pair = list[boundary].Width + list[boundary + 1].Width;
        int left = Math.Clamp(Snap(leftWidth), MinWidth, pair - MinWidth);
        list[boundary].Width = left;
        list[boundary + 1].Width = pair - left;
        return list;
    }

    public static List<TileSlot> Equal(List<TileSlot> slots)
    {
        var list = Copy(slots);
        foreach (var s in list) s.Width = 100 / list.Count;
        Fit(list);
        return list;
    }

    /// <summary>Donne la grande part à une tuile (50 % à trois, 65 % à deux), le reste à parts égales.</summary>
    public static List<TileSlot> Emphasize(List<TileSlot> slots, string id)
    {
        var list = Copy(slots);
        if (list.Count < 2 || list.All(s => s.Id != id)) return list;
        int big = list.Count == 2 ? 65 : 50;
        foreach (var s in list) s.Width = s.Id == id ? big : (100 - big) / (list.Count - 1);
        Fit(list);
        return list;
    }

    private static List<TileSlot> Copy(IEnumerable<TileSlot> slots) => slots.Select(s => new TileSlot(s.Id, s.Width)).ToList();

    private static int Snap(double width) => (int)Math.Round(width / Step, MidpointRounding.AwayFromZero) * Step;

    /// <summary>Ramène les largeurs à un total de 100, par pas de 5, sans descendre sous le minimum.</summary>
    private static void Fit(List<TileSlot> list)
    {
        double total = list.Sum(s => (double)Math.Max(s.Width, 1));
        foreach (var s in list) s.Width = Math.Max(MinWidth, Snap(Math.Max(s.Width, 1) * 100 / total));

        // Écart dû aux arrondis : pris (ou donné) 5 % par 5 % à la tuile la plus large (la plus étroite)
        int diff;
        while ((diff = 100 - list.Sum(s => s.Width)) != 0)
        {
            var target = diff < 0 ? list.MaxBy(s => s.Width)! : list.MinBy(s => s.Width)!;
            target.Width += Math.Sign(diff) * Step;
        }
    }
}
