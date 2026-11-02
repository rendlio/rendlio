using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §4's range statistics for one rule: the numeric cached values its range union covers, and
/// everything §4, §5.5 and §5.6 derive from them.
/// </summary>
/// <remarks>
/// <para><b>One domain, computed once.</b> §4 opens "all statistics for a rule are computed once
/// over the union of that rule's ranges, intersected with the sheet's used range, using numeric
/// cached values only (Text/Boolean/Error/Blank excluded), hidden cells included". Every member
/// below is read off that one walk, so a rule that needs both a mean and a percentile pays for its
/// domain once — which is what makes the per-rule slot in §7's pipeline
/// (<c>r.Stats = Lazy(ComputeStats(r))</c>) worth having. Which cells the domain holds, and the used
/// range it is clipped to, are <see cref="CfDomain"/>'s: one per sheet, shared by every rule.</para>
/// <para><b>Hidden rows and columns are in.</b> Nothing here reads
/// <see cref="Row.Hidden"/> or <see cref="ColumnSpan.Hidden"/>, which is FS-04 §3's rule stated
/// once: "hidden cells are excluded from rendering but their cached values ARE included in all
/// range statistics (§4)". The exclusion belongs to the render front, not to this walk.</para>
/// <para><b>Streaming, as §8 requires.</b> "Statistics use streaming single-pass algorithms except
/// percentile/top10/duplicates, which may buffer at most the capped domain."
/// <see cref="Mean"/> and <see cref="StandardDeviation"/> come off a Welford pass — one addition
/// per value, no running sum to overflow on a domain of four million cells — and
/// <see cref="Min"/>/<see cref="Max"/> off the same loop.</para>
/// <para><b>The buffer is the domain's, not the percentile's.</b> The one list this type keeps holds
/// the domain's values, which is the buffer §8's exception allows to all three of its named
/// consumers: §4's <see cref="Percentile"/> here, and §5.4's duplicate/unique and §5.5's top10 in
/// their own children, each of which needs the values themselves and not a summary of them. It is
/// filled by the same pass and sorted only when a percentile is asked for, so a rule that reads only
/// the streaming members never pays an <c>n log n</c> sort — it does still pay the buffer, which is
/// the shape §8 sanctions rather than an oversight.</para>
/// <para><b>Undefined is <see langword="null"/>, never <see cref="double.NaN"/>.</b> §4 makes the
/// sample standard deviation "undefined for n&lt;2 → rule matches nothing", and a NaN returned in
/// its place would flow through §5.6's comparison as a silent false rather than as a fact a caller
/// can see. The same goes for an empty domain, where §4's min, max and mean have no value at all.
/// </para>
/// </remarks>
public sealed class CfRangeStatistics
{
    private readonly List<double> _values;
    private readonly Lazy<List<double>> _ascending;

    private CfRangeStatistics(
        long domainCells,
        List<double> values,
        double min,
        double max,
        double mean,
        double sumOfSquares)
    {
        DomainCells = domainCells;
        _values = values;

        // Sorted in place. The model order §8 asks the streaming pass to consume has been consumed
        // by the time anything can ask for a percentile, and no member exposes the values in any
        // order — so the buffer is sorted rather than copied, which is what keeps "buffer at most
        // the capped domain" to one buffer. Lazy because a rule that needs only a mean (§5.6) must
        // not pay an n log n sort over four million cells for a percentile nobody asks for.
        _ascending = new Lazy<List<double>>(() =>
        {
            values.Sort();
            return values;
        });

        if (values.Count == 0)
        {
            return;
        }

        Min = min;
        Max = max;
        Mean = mean;
        StandardDeviation = values.Count >= 2 ? Math.Sqrt(sumOfSquares / (values.Count - 1)) : null;
    }

    /// <summary>
    /// How many cells §4's domain holds — the union of the rule's ranges intersected with the
    /// sheet's used range, counted once each however many ranges cover them.
    /// </summary>
    /// <remarks>
    /// The quantity FS-04 §8 caps ("max 4 000 000 cells in one rule's statistics domain"). It counts
    /// <em>cells</em>, not values: a domain of forty cells holding two numbers is 40 here and 2 in
    /// <see cref="Count"/>, which is the pair §8's cap and §5.5's <c>n</c> respectively need. A caps
    /// child metering a rule reads <see cref="CfDomain.CellsFor"/> instead — the same number, and
    /// the point of it is that it is available before this object exists.
    /// </remarks>
    public long DomainCells { get; }

    /// <summary>§4's <c>n</c>: how many numeric cached values the domain holds.</summary>
    public int Count => _values.Count;

    /// <summary>§4's <c>min(V)</c>, or <see langword="null"/> when the domain holds no number.</summary>
    public double? Min { get; }

    /// <summary>§4's <c>max(V)</c>, or <see langword="null"/> when the domain holds no number.</summary>
    public double? Max { get; }

    /// <summary>§4's <c>mean(V) = Σv / n</c>, or <see langword="null"/> when <c>n</c> is zero.</summary>
    public double? Mean { get; }

    /// <summary>
    /// §4's <c>stddev(V) = sqrt(Σ(v−mean)² / (n−1))</c> — the <b>sample</b> standard deviation — or
    /// <see langword="null"/> where §4 calls it undefined.
    /// </summary>
    /// <remarks>
    /// "Undefined for n&lt;2 → rule matches nothing". The null is that sentence: §5.6's
    /// <c>aboveAverage</c> with a <c>@stdDev</c> has no threshold to compare against and matches no
    /// cell, which a caller can only do if it is told rather than handed a number.
    /// </remarks>
    public double? StandardDeviation { get; }

    /// <summary>
    /// §4's <c>V</c> sorted ascending — the buffer §8's exception allows, handed to the one section
    /// that needs an order statistic rather than a summary.
    /// </summary>
    /// <remarks>
    /// <para>§5.5's <c>top10</c> is the caller: its threshold is "the <c>k</c>-th element" of a
    /// sorted <c>V</c>, which no member above can answer — and §8 names <c>top10</c> in the same
    /// buffering exception as <see cref="Percentile"/>, so it is entitled to <em>this</em> buffer
    /// and not to one of its own. Sorting is the <see cref="Lazy{T}"/> <see cref="Percentile"/>
    /// forces, so a rule that asks both pays for one sort.</para>
    /// <para><b>Sorted, not stable, and that is enough.</b> Every cached value is finite (FS-01
    /// §4.3), so <c>double</c> is totally ordered here and the sorted <em>sequence</em> is a
    /// function of the multiset alone — which is what FS-00 §3 R4 asks of it. Which cell a value
    /// came from is not recorded and §5.5 never asks: its answer is a threshold, compared against
    /// each cell's own value.</para>
    /// </remarks>
    internal IReadOnlyList<double> Ascending => _ascending.Value;

    /// <summary>
    /// §4's <c>percentile(V, p)</c> — <c>PERCENTILE.INC</c> — or <see langword="null"/> when the
    /// domain holds no number.
    /// </summary>
    /// <param name="percentile">The percentile, 0 to 100 inclusive.</param>
    /// <returns>The interpolated value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="percentile"/> is outside 0–100, or is not a number.
    /// </exception>
    /// <remarks>
    /// §4 in full: "sort V ascending as v[0..n−1]; <c>r = p/100 × (n−1)</c>; <c>i = floor(r)</c>;
    /// <c>f = r − i</c>; result <c>= v[i] + f × (v[i+1] − v[i])</c> (<c>f=0</c> → <c>v[i]</c>)".
    /// The <c>f=0</c> arm is not an optimisation: at <c>p = 100</c> it is what keeps
    /// <c>v[i+1]</c> off the end of the array, and at <c>n = 1</c> it is the whole answer.
    /// <para>The 0–100 domain is a precondition rather than a clamp. §4 states the arithmetic and
    /// no range for <c>p</c>, and outside 0–100 it indexes past the array on one side or the other
    /// — so the refusal is made where a <c>percentile</c> cfvo is read (<see cref="CfCfvo"/>,
    /// FS-04 W2505 and OPEN-24) and this method is left total over what §4 defines.</para>
    /// </remarks>
    public double? Percentile(double percentile)
    {
        if (!double.IsFinite(percentile) || percentile < 0 || percentile > 100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(percentile),
                percentile,
                "FS-04 §4's percentile(V, p) is defined for p in 0–100; a cfvo outside it is refused "
                + "with W2505 rather than clamped.");
        }

        List<double> ascending = _ascending.Value;
        if (ascending.Count == 0)
        {
            return null;
        }

        double rank = percentile / 100d * (ascending.Count - 1);
        int index = (int)Math.Floor(rank);
        double fraction = rank - index;

        return fraction == 0
            ? ascending[index]
            : ascending[index] + (fraction * (ascending[index + 1] - ascending[index]));
    }

    /// <summary>
    /// Computes a rule's statistics over one sheet.
    /// </summary>
    /// <param name="sheet">The sheet, from the FS-01 §4.1 model.</param>
    /// <param name="ranges">The rule's range union, in document order (FS-04 §2).</param>
    /// <param name="domainCells">
    /// The size of the rule's domain, already measured by <see cref="CfDomain.CellsFor"/> — the
    /// number this reports as <see cref="DomainCells"/>.
    /// </param>
    /// <returns>The statistics.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="sheet"/> or <paramref name="ranges"/> is null.
    /// </exception>
    /// <remarks>
    /// <para><b>One pass, bounded by the ranges.</b> The walk starts at the first row the union
    /// reaches and stops at the last, and inside each row at the union's first and last column —
    /// found by binary search over FS-01 §4.1's sparse ascending lists
    /// (<see cref="CfSparseList.LowerBound"/>), which builds no index for a sheet that may carry no
    /// rule at all. So a rule whose <c>@sqref</c> is one cell costs one cell and not a sheet, which
    /// is what makes §8's caps hold for a file that states 65 536 rules of a one-cell domain over a
    /// four-million cell sheet: each of those caps passes, and the walks behind them must not
    /// multiply.</para>
    /// <para>The bounding rectangle is a superset of the union, so
    /// <see cref="CfRanges.Contains(IReadOnlyList{CellRange}, CellRef)"/> still decides every cell —
    /// the bound moves no value into or out of <c>V</c>, and the order the values arrive in is
    /// unchanged.</para>
    /// <para><b>The intersection with the used range is
    /// <paramref name="domainCells"/>' business alone.</b> A cell that holds a cached value is
    /// inside the used range by construction, so clipping cannot drop a value — which is why the
    /// clip is applied to the rectangle by <see cref="CfDomain"/> and not to this walk.</para>
    /// </remarks>
    internal static CfRangeStatistics Compute(
        Sheet sheet,
        IReadOnlyList<CellRange> ranges,
        long domainCells)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(ranges);

        List<double> values = [];
        int count = 0;
        double min = 0;
        double max = 0;
        double mean = 0;
        double sumOfSquares = 0;

        if (CfRanges.BoundingBox(ranges) is CellRange span)
        {
            // Model order — FS-01 §4.1 makes the rows sparse and ascending and each row's cells
            // sparse and ascending by column — which is what makes the Welford result a function of
            // the input bytes alone (FS-00 §3 R4). Summation in a different order would answer
            // differently in the last bits.
            IReadOnlyList<Row> rows = sheet.Rows;
            int firstRow = CfSparseList.LowerBound(
                rows.Count,
                index => rows[index].Index1.CompareTo(span.From.Row1));

            for (int at = firstRow; at < rows.Count && rows[at].Index1 <= span.To.Row1; at++)
            {
                IReadOnlyList<Cell> cells = rows[at].Cells;
                int firstCell = CfSparseList.LowerBound(
                    cells.Count,
                    index => cells[index].Ref.Col1.CompareTo(span.From.Col1));

                for (int on = firstCell; on < cells.Count && cells[on].Ref.Col1 <= span.To.Col1; on++)
                {
                    Cell cell = cells[on];

                    // §4: "using numeric cached values only (Text/Boolean/Error/Blank excluded)".
                    if (cell.Value is not CellValue.Number number
                        || !CfRanges.Contains(ranges, cell.Ref))
                    {
                        continue;
                    }

                    double value = number.Value;
                    values.Add(value);

                    // IEEE-754 min/max, §4's own words. Every cached value is finite — FS-01 §4.3
                    // refuses a <v> that does not round-trip as one — so neither the NaN nor the
                    // infinity arm of the IEEE rules is reachable from a parsed workbook.
                    min = count == 0 ? value : Math.Min(min, value);
                    max = count == 0 ? value : Math.Max(max, value);

                    // Welford. `delta * (value - mean)` after the mean has moved is the update that
                    // keeps the accumulator non-negative and bounded by the data, where Σv and Σv²
                    // would both overflow well inside §8's four-million-cell cap.
                    count++;
                    double delta = value - mean;
                    mean += delta / count;
                    sumOfSquares += delta * (value - mean);
                }
            }
        }

        return new CfRangeStatistics(domainCells, values, min, max, mean, sumOfSquares);
    }
}
