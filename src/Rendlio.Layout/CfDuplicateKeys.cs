using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5.4's question for one rule: whether another cell of the rule's own range union holds the same
/// value.
/// </summary>
/// <remarks>
/// <para><b>A cell is a duplicate when a <c>COUNTIF</c> over the range with its value counts more than
/// one</b>, measured on twenty-six pairs (build 16.0.20625,
/// <c>tools/oracle-probe/fs04-cf-paint-author.py</c>): a text that writes a number is that number, a text
/// with <c>*</c> or <c>?</c> is a pattern, an empty text finds a blank cell, an error finds the same error,
/// and a boolean nothing but its like. So the relation is not the same both ways round: beside <c>ab</c>
/// the cell <c>a*</c> is a duplicate and <c>ab</c> is not. And a cell counts itself only when it finds
/// itself: <c>a~*</c> looks for <c>a*</c>, so beside one of those it has counted one.</para>
/// <para><b>Per rule, because the scope is per rule.</b> Two <c>duplicateValues</c> rules over different
/// unions answer differently over the same sheet.</para>
/// <para><b>Built on first use</b>, like the statistics of FS-04 §7: a rule whose range covers no rendered
/// cell never pays for the scan. <see cref="Lazy{T}"/>, so that several threads may share an
/// evaluator.</para>
/// <para><b>Determinism.</b> A pure function of the sheet's cached values and the rule's ranges; nothing
/// here reads a clock, the network or the ambient culture (FS-00 §3 R4).</para>
/// </remarks>
internal sealed class CfDuplicateKeys
{
    /// <summary>
    /// How many characters a rule's patterns may be compared with. Patterns are compared with every
    /// distinct text of the range, and a file can make both as many as §8 allows cells.
    /// </summary>
    internal const long MaxPatternWork = 200_000_000;

    /// <summary>§5.4's prefix for a Text cell's key.</summary>
    private const string TextPrefix = "T:";

    /// <summary>§5.4's prefix for a Number cell's key.</summary>
    private const string NumberPrefix = "N:";

    /// <summary>§5.4's prefix for an Error cell's key.</summary>
    private const string ErrorPrefix = "E:";

    /// <summary>§5.4's whole key for a Boolean cell — the prefix and the literal together.</summary>
    private const string TrueKey = "B:TRUE";

    /// <inheritdoc cref="TrueKey"/>
    private const string FalseKey = "B:FALSE";

    /// <summary>
    /// §5.4's 15-significant-digit numeric equality, which is what makes <c>0.1+0.2</c> key the
    /// same as <c>0.3</c>.
    /// </summary>
    private const string NumberFormat = "G15";

    private readonly Lazy<Scope> _scope;

    /// <summary>Creates the index for one rule.</summary>
    /// <param name="sheet">The sheet the rule is on.</param>
    /// <param name="ranges">The rule's range union, in document order.</param>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    internal CfDuplicateKeys(Sheet sheet, IReadOnlyList<CellRange> ranges)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(ranges);
        _scope = new Lazy<Scope>(() => new Scope(sheet, ranges));
    }

    /// <summary>
    /// Whether <see cref="MaxPatternWork"/> has been spent, so that a pattern was taken for a text like
    /// any other.
    /// </summary>
    internal bool PatternsCut => _scope.IsValueCreated && _scope.Value.PatternsCut;

    /// <summary>Whether another cell of the scope holds the value of this one (§5.4).</summary>
    /// <param name="value">The cell's cached value — the anchor cell's, for a merged region (§3).</param>
    /// <returns>
    /// Whether one does, or <see langword="null"/> for a blank cell: it is neither a duplicate nor unique.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    internal bool? HasAnother(CellValue value) =>
        KeyOf(value) is string key ? _scope.Value.HasAnother(key) : null;

    /// <summary>§5.4's key for one cached value, or <see langword="null"/> for a blank one.</summary>
    /// <param name="value">The cached value.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <remarks>
    /// <para><b>The prefixes keep the kinds apart</b>: <c>TRUE</c> is no duplicate of the text
    /// <c>TRUE</c>, nor <c>#N/A</c> of its text. A text that writes a number has the number's
    /// (<see cref="CfNumberText"/>).</para>
    /// <para><b>The text key is <em>not</em> folded here.</b> The scope is grouped with
    /// <see cref="CfTextFold.Comparer"/>, which folds at lookup time; materialising a fold with
    /// <c>ToUpperInvariant</c> would make duplicate detection depend on whether the host runtime was
    /// built with ICU or globalization-invariant, against FS-00 §3 R4 (FS-04 OPEN-12). Folding the
    /// whole key rather than its tail is harmless: the prefixes are ASCII and distinct under the
    /// fold, and <c>G15</c> writes an exponent's <c>E</c> in one case only.</para>
    /// </remarks>
    internal static string? KeyOf(CellValue value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return value switch
        {
            CellValue.Text text => Flat(CfCellText.Flatten(text.Value)),
            CellValue.Number number => Of(number.Value),
            CellValue.Boolean boolean => boolean.Value ? TrueKey : FalseKey,
            CellValue.Error error => ErrorPrefix + (error.Literal ?? error.Value.ToString()),
            _ => null,
        };

        static string Flat(string text) => CfNumberText.Read(text) is double number ? Of(number) : TextPrefix + text;
        static string Of(double number) => NumberPrefix + number.ToString(NumberFormat, CultureInfo.InvariantCulture);
    }

    /// <summary>The rule's cells, grouped.</summary>
    private sealed class Scope
    {
        private readonly Dictionary<string, int> _counts = new(CfTextFold.Comparer);
        private readonly Dictionary<string, bool> _patterns = new(CfTextFold.Comparer);
        private readonly bool _hasBlank;
        private long _work;

        /// <remarks>
        /// Walks the sheet's cells and not the union's addresses: a <c>@sqref</c> may name a whole
        /// column. Whether a cell of the union is blank follows from the two counts. Hidden rows and
        /// columns are here, which is what §3 asks for.
        /// </remarks>
        internal Scope(Sheet sheet, IReadOnlyList<CellRange> ranges)
        {
            long filled = 0;
            foreach (Cell cell in CfRangeCells.In(sheet, ranges))
            {
                if (KeyOf(cell.Value) is string key)
                {
                    _counts[key] = _counts.GetValueOrDefault(key) + 1;
                    filled++;
                }
            }

            _hasBlank = CfRangeSweep.Cells(ranges) > filled;
        }

        internal bool PatternsCut { get; private set; }

        internal bool HasAnother(string key)
        {
            bool another = _counts.GetValueOrDefault(key) >= 2;
            if (!key.StartsWith(TextPrefix, StringComparison.Ordinal))
            {
                return another;
            }

            string text = key[TextPrefix.Length..];
            if (text.Length == 0)
            {
                return another || _hasBlank;
            }

            if (!CfWildcard.IsPattern(text))
            {
                return another;
            }

            lock (_patterns)
            {
                if (!_patterns.TryGetValue(key, out bool found))
                {
                    _patterns[key] = found = FindsTwo(text) ?? another;
                }

                return found;
            }
        }

        /// <summary>Whether a pattern describes two cells, its own counted like any other.</summary>
        /// <returns>Whether it does, or <see langword="null"/> when <see cref="MaxPatternWork"/> is spent.</returns>
        private bool? FindsTwo(string pattern)
        {
            long found = 0;
            foreach ((string other, int count) in _counts)
            {
                if (!other.StartsWith(TextPrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                string text = other[TextPrefix.Length..];
                _work += 1 + ((long)text.Length * pattern.Length);
                if (_work > MaxPatternWork)
                {
                    PatternsCut = true;
                    return null;
                }

                if (CfWildcard.Matches(text, pattern, anywhere: false) && (found += count) >= 2)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
