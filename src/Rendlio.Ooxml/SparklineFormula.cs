using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-04 §9.1's <c>xm:f</c> grammar: <b>one optionally sheet-qualified rectangle</b>, parsed as a
/// reference and never evaluated (ADR-002).
/// </summary>
/// <remarks>
/// <para><b>Built on FS-01 §4.6's grammar, not beside it.</b> The qualified form — <c>Sheet1!A1:F1</c>,
/// <c>'Odd name'!A1:F1</c> — is exactly that section's <c>ref</c> production, quoted sheet names and
/// <c>$</c> markers included, and <see cref="DefinedNameGrammar"/> already implements it against a
/// specification. A second reference parser would be a second place for "what is a sheet name"
/// to be answered.</para>
/// <para><b>Two narrowings this section makes, and why each is a narrowing rather than a widening.</b>
/// §4.6's production admits a comma-separated <em>union</em> and admits whole-row and whole-column
/// areas; §9.1 admits neither. A union names no single rectangle for §9.3 to walk in reading order,
/// and a whole-column area would make §9.4's <c>n</c> 1 048 576 — a slot narrower than any device
/// can resolve, from data the file did not mean to plot. Both are refused here rather than clamped,
/// which is what §9.1's "anything else … is not a range this module resolves" says and what §9.6's
/// <c>unsupported</c> occurrence then reports.</para>
/// <para><b>The unqualified form is this section's own.</b> §4.6 <em>requires</em> the <c>sheet '!'</c>
/// prefix, so <c>A1:F1</c> fails its grammar; §9.1 admits it and reads it as the sparkline's own
/// sheet. That is the one production not delegated below.</para>
/// <para>No whitespace production, in either arm — §4.6 admits none and this adds none. A caller
/// that trims its element text is trimming XML whitespace, which is a different thing.</para>
/// </remarks>
internal static class SparklineFormula
{
    /// <summary>
    /// Parses an <c>xm:f</c>.
    /// </summary>
    /// <param name="formula">The element's text content, verbatim.</param>
    /// <param name="sheet">
    /// The sheet the range is on, or <see langword="null"/> when the reference states none — which
    /// §9.1 reads as the sparkline's own sheet — and also when the text does not match at all.
    /// </param>
    /// <param name="source">
    /// The rectangle, or <see langword="null"/> when the text is outside §9.1's grammar.
    /// </param>
    /// <returns>Whether the text matched.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="formula"/> is null.</exception>
    internal static bool Parse(string formula, out string? sheet, out CellRange? source)
    {
        ArgumentNullException.ThrowIfNull(formula);

        sheet = null;
        source = null;
        if (formula.Length == 0)
        {
            return false;
        }

        // The unqualified arm first, because it is the cheap one and because a bare `A1:F1` is not
        // a §4.6 ref at all — running it through that grammar would only fail more slowly.
        if (!formula.Contains('!', StringComparison.Ordinal))
        {
            if (!A1Reference.TryParseRectangle(formula, out CellRange bare))
            {
                return false;
            }

            source = bare;
            return true;
        }

        if (!DefinedNameGrammar.TryParse(formula, out IReadOnlyList<NameArea>? areas)
            || areas.Count != 1
            || areas[0].Kind != NameAreaKind.Rectangle)
        {
            return false;
        }

        sheet = areas[0].Sheet;
        source = areas[0].Range;
        return true;
    }
}
