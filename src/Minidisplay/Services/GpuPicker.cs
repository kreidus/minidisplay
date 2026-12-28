using System.Text.RegularExpressions;

namespace Minidisplay.Services;

/// <summary>Une carte graphique vue par Windows et la mémoire qu'elle déclare (0 si inconnue).</summary>
public sealed record GpuAdapter(string Name, long MemoryBytes);

/// <summary>
/// Choisit la carte à afficher quand il y en a plusieurs (puce intégrée du processeur + carte dédiée) : la carte dédiée,
/// reconnue à son nom, puis celle qui déclare le plus de mémoire. La mémoire seule ne suffit pas : une puce intégrée
/// peut en déclarer autant qu'une carte dédiée, car elle compte la mémoire du PC. Les adaptateurs virtuels sont ignorés.
/// </summary>
public static class GpuPicker
{
    private static readonly string[] Virtual = { "DisplayLink", "Basic", "Remote", "Virtual", "Mirage", "Parsec", "Citrix", "Meta Monitor" };

    // NVIDIA ; Radeon RX / Pro ; Intel Arc de bureau ou de portable (A770, B580…), mais pas « Intel Arc Graphics » (intégrée)
    private static readonly Regex Discrete = new(@"NVIDIA|Radeon (RX|Pro|VII)\b|Arc (Pro )?[AB]\d{2,3}M?\b", RegexOptions.IgnoreCase);

    public static bool IsDiscrete(string name) => Discrete.IsMatch(name);

    public static GpuAdapter? Pick(IEnumerable<GpuAdapter> adapters) => adapters
        .Where(a => !string.IsNullOrWhiteSpace(a.Name) && !Virtual.Any(v => a.Name.Contains(v, StringComparison.OrdinalIgnoreCase)))
        .OrderByDescending(a => IsDiscrete(a.Name))
        .ThenByDescending(a => a.MemoryBytes)
        .FirstOrDefault();
}
