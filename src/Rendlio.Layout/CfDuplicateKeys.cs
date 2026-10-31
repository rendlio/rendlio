using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5.4's key counts for one rule: how often each cached value occurs in that rule's own
/// range union.
/// </summary>
/// <remarks>
/// <para><b>Per rule, because the scope is per rule.</b> §5.4 says "scope: the rule's own range
/// union" — two <c>duplicateValues</c> rules over different unions count differently over the same
/// sheet, so the counts belong to the rule and not to the sheet.</para>
/// <para><b>Built on first use.</b> FS-04 §7's pipeline holds a rule's statistics as
/// <c>Lazy(ComputeStats(r))</c> and this is the same bargain: a rule whose range covers no rendered
/// cell never pays for the scan, and a sheet with no <c>duplicateValues</c> rule never builds an
/// index at all. <see cref="Lazy{T}"/> rather than a null check, so the map is published safely
/// however many threads share an evaluator.</para>
/// <para><b>Determinism.</b> The counts are a pure function of the sheet's cached values and the
/// rule's ranges; nothing here reads a clock, the network or the ambient culture (FS-00 §3 R4).
/// The one culture-sensitive conversion, <c>G15</c>, is pinned to
/// <see cref="CultureInfo.InvariantCulture"/> by §5.4 itself.</para>
/// </remarks>
internal sealed class CfDuplicateKeys
{
    /// <summary>§5.4's prefix for a Text cell's key.</summary>
    private const string TextPrefix = "T:";

    /// <summary>§5.4's prefix for a Number cell's key.</summary>
    private const string NumberPrefix = "N:";

    /// <summary>§5.4's whole key for a Boolean cell — the prefix and the literal together.</summary>
    private const string TrueKey = "B:TRUE";

    /// <inheritdoc cref="TrueKey"/>
    private const string FalseKey = "B:FALSE";

    /// <summary>
    /// §5.4's 15-significant-digit numeric equality, which is what makes <c>0.1+0.2</c> key the
    /// same as <c>0.3</c>.
    /// </summary>
    private const string NumberFormat = "G15";

    private readonly Lazy<Dictionary<string, int>> _counts;

    /// <summary>Creates the index for one rule.</summary>
    /// <param name="sheet">The sheet the rule is on.</param>
    /// <param name="ranges">The rule's range union, in document order.</param>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    internal CfDuplicateKeys(Sheet sheet, IReadOnlyList<CellRange> ranges)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(ranges);
        _counts = new Lazy<Dictionary<string, int>>(() => Count(sheet, ranges));
    }

    /// <summary>How many cells of the scope carry a value keying alike (§5.4).</summary>
    /// <param name="value">The cell's cached value — the anchor cell's, for a merged region (§3).</param>
    /// <returns>
    /// The count, or zero for a value §5.4 never counts. A cell inside the scope counts itself, so
    /// a countable value is never answered zero.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    internal int CountOf(CellValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return KeyOf(value) is string key && _counts.Value.TryGetValue(key, out int count) ? count : 0;
    }

    /// <summary>
    /// §5.4's key for one cached value, or <see langword="null"/> for a value the section never
    /// counts.
    /// </summary>
    /// <param name="value">The cached value.</param>
    /// <returns>The key, or <see langword="null"/> for Blank and Error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <remarks>
    /// <para><b>The prefixes are how "Number never equals Text" is enforced</b> — Open 4's
    /// documented fallback, which §5.4 states as <c>"1" ≠ 1</c>. They are §5.4's own spelling, kept
    /// rather than replaced by three separate maps so that the code and the section read alike.</para>
    /// <para><b>The text key is <em>not</em> folded here.</b> §5.4: "the text key is a sketch of
    /// 'group case-insensitively', not an instruction to materialise a folded string — group
    /// through the shared comparer instead". The map below is built with
    /// <see cref="CfTextFold.Comparer"/>, which does the folding at lookup time; materialising it
    /// with <c>ToUpperInvariant</c> would make duplicate detection depend on whether the host
    /// runtime was built with ICU or globalization-invariant, against FS-00 §3 R4 (FS-04 OPEN-12).
    /// Folding the whole key rather than its tail is harmless: the three prefixes are ASCII and
    /// distinct under the fold, and <c>G15</c> writes an exponent's <c>E</c> in one case only.</para>
    /// <para><b>Blank and Error key to nothing</b>, because §5.4 says they "are never counted and
    /// never match" — the two halves of one sentence, and both fall out of a null key: the value is
    /// not counted into the map, and a lookup for it is not attempted.</para>
    /// </remarks>
    internal static string? KeyOf(CellValue value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return value switch
        {
            CellValue.Text text => TextPrefix + CfCellText.Flatten(text.Value),
            CellValue.Number number => NumberPrefix
                + number.Value.ToString(NumberFormat, CultureInfo.InvariantCulture),
            CellValue.Boolean boolean => boolean.Value ? TrueKey : FalseKey,
            _ => null,
        };
    }

    /// <summary>
    /// Counts the scope's keys.
    /// </summary>
    /// <remarks>
    /// <para><b>Walks the sheet's cells, not the union's addresses.</b> A <c>@sqref</c> may name a
    /// whole column, so enumerating the union would visit a million addresses to find ten values.
    /// §5.4 licenses the other direction outright — "Blank and Error cells are never counted and
    /// never match, so intersecting with the used range is an optimisation, not semantics" — and a
    /// cell FS-01 §4.1 did not materialise is Blank. Hidden rows and columns are still here, which
    /// is what §3's "their cached values ARE included" asks for: nothing in the model marks a cell
    /// hidden, only its row or column, and neither is consulted.</para>
    /// <para>§8 caps a rule's domain at four million cells and names duplicates in its buffering
    /// exception, so the map is bounded by that cap: at most one entry per distinct key, and a
    /// distinct key needs a cell.</para>
    /// </remarks>
    private static Dictionary<string, int> Count(Sheet sheet, IReadOnlyList<CellRange> ranges)
    {
        var counts = new Dictionary<string, int>(CfTextFold.Comparer);
        foreach (Row row in sheet.Rows)
        {
            foreach (Cell cell in row.Cells)
            {
                if (CfRanges.Contains(ranges, cell.Ref) && KeyOf(cell.Value) is string key)
                {
                    counts[key] = counts.GetValueOrDefault(key) + 1;
                }
            }
        }

        return counts;
    }
}
