using System.Collections.Immutable;

namespace Rendlio.Model;

/// <summary>
/// The dash patterns of DrawingML's <c>a:prstDash</c> (FS-19 §5.1), for a shape's outline and a chart's
/// lines alike.
/// </summary>
/// <remarks>
/// Read off desktop Excel: thirty-three readings, eleven presets at three line widths, every length a whole
/// multiple of the width.
/// </remarks>
public static class DrawingMlDashes
{
    /// <summary>The eleven patterns, in multiples of the drawn line width.</summary>
    /// <remarks>
    /// <c>solid</c> is among them with an empty one: a preset the table did not hold at all would be
    /// indistinguishable here from one outside <c>ST_PresetLineDashVal</c>.
    /// </remarks>
    private static readonly Dictionary<string, ImmutableArray<double>> Patterns = new(StringComparer.Ordinal)
    {
        ["solid"] = [],
        ["dot"] = [1.0, 3.0],
        ["dash"] = [4.0, 3.0],
        ["lgDash"] = [8.0, 3.0],
        ["dashDot"] = [4.0, 3.0, 1.0, 3.0],
        ["lgDashDot"] = [8.0, 3.0, 1.0, 3.0],
        ["lgDashDotDot"] = [8.0, 3.0, 1.0, 3.0, 1.0, 3.0],
        ["sysDash"] = [3.0, 1.0],
        ["sysDot"] = [1.0, 1.0],
        ["sysDashDot"] = [3.0, 1.0, 1.0, 1.0],
        ["sysDashDotDot"] = [3.0, 1.0, 1.0, 1.0, 1.0, 1.0],
    };

    /// <summary>One preset's pattern: lengths drawn and left out in turn, in multiples of the drawn width.</summary>
    /// <param name="preset">The <c>a:prstDash/@val</c> value, or <see langword="null"/>.</param>
    /// <param name="multiples">The pattern; empty for <c>solid</c>.</param>
    /// <returns><see langword="false"/> for a value outside <c>ST_PresetLineDashVal</c>.</returns>
    public static bool TryPattern(string? preset, out ImmutableArray<double> multiples)
    {
        multiples = [];
        return preset is not null && Patterns.TryGetValue(preset, out multiples);
    }
}
