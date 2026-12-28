namespace Minidisplay.Services;

/// <summary>
/// Ordre des icônes de la barre choisi à la souris. Les icônes rangées gardent leur place les unes par rapport aux
/// autres ; les nouvelles venues se mettent à la fin. Une application fermée retrouve sa place à sa réouverture.
/// </summary>
public static class TaskbarOrder
{
    /// <summary>Classe les clés présentes (dans leur ordre par défaut) selon l'ordre enregistré.</summary>
    public static List<string> Apply(IReadOnlyList<string> present, IReadOnlyList<string> saved)
    {
        var here = present.ToHashSet();
        var result = saved.Where(here.Contains).Distinct().ToList();
        var placed = result.ToHashSet();
        result.AddRange(present.Where(placed.Add));
        return result;
    }

    /// <summary>Nouvel ordre à enregistrer après un déplacement, sans oublier la place des applications absentes.</summary>
    public static List<string> Merge(IReadOnlyList<string> visible, IReadOnlyList<string> saved)
    {
        var result = visible.ToList();
        for (int i = 0; i < saved.Count; i++)
        {
            if (result.Contains(saved[i])) continue;
            // Replacée juste après celle qui la précédait
            int after = -1;
            for (int j = i - 1; j >= 0 && after < 0; j--) after = result.IndexOf(saved[j]);
            result.Insert(after + 1, saved[i]);
        }
        return result;
    }

    /// <summary>Les clés liées à une fenêtre ou à un processus n'ont pas de sens au prochain lancement.</summary>
    public static bool IsDurable(string key) =>
        !key.StartsWith("hwnd:", StringComparison.Ordinal) && !key.StartsWith("pid:", StringComparison.Ordinal);
}
