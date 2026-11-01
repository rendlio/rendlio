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
/// below is read off that one walk, so a rule that needs both a mean and a percentile pays for the
/// sheet once — which is what makes the per-rule slot in §7's pipeline
/// (<c>r.Stats = Lazy(ComputeStats(r))</c>) worth having.</para>
/// <para><b>The used range is FS-01 §3's, not FS-03 §4.2's.</b> §3 of the parse module makes
/// <c>dimension</c> ignored and the used range "computed from actual cells", so it is the extent the
/// sheet's cells span and nothing else: a <c>@sqref</c> naming a whole column has a domain the size
/// of that column's slice of the extent rather than 1 048 576 cells. FS-03 §4.2's *trimmed* range is
/// a different set — its clause (d) counts a cell as significant when an evaluated CF rule formats
/// it, so a statistics domain defined against it would be defined in terms of its own output. §4
/// cites neither by name; FS-01 §3's is the one that is a function of the input alone.</para>
/// <para><b>Hidden rows and columns are in.</b> Nothing here reads
/// <see cref="Row.Hidden"/> or <see cref="ColumnSpan.Hidden"/>, which is FS-04 §3's rule stated
/// once: "hidden cells are excluded from rendering but their cached values ARE included in all
/// range statistics (§4)". The exclusion belongs to the render front, not to this walk.</para>
/// <para><b>Streaming, as §8 requires.</b> "Statistics use streaming single-pass algorithms except
/// percentile/top10/duplicates, which may buffer at most the capped domain."
/// <see cref="Mean"/> and <see cref="StandardDeviation"/> come off a Welford pass — one addition
/// per value, no running sum to overflow on a domain of four million cells — and
/// <see cref="Min"/>/<see cref="Max"/> off the same loop. <see cref="Percentile"/> is the stated
/// exception and reads the one buffer this type keeps.</para>
/// <para><b>Undefined is <see langword="null"/>, never <see cref="double.NaN"/>.</b> §4 makes the
/// sample standard deviation "undefined for n&lt;2 → rule matches nothing", and a NaN returned in
/// its place would flow through §5.6's comparison as a silent false rather than as a fact a caller
/// can see. The same goes for an empty domain, where §4's min, max and mean have no value at all.
/// </para>
/// </remarks>
public sealed class CfRangeStatistics
{
    private readonly double[] _values;
    private readonly Lazy<double[]> _ascending;

    private CfRangeStatistics(
        long domainCells,
        double[] values,
        double min,
        double max,
        double mean,
        double sumOfSquares)
    {
        DomainCells = domainCells;
        _values = values;

        // Sorted in place. The model order §8 asks the streaming pass to consume has been consumed
        // by the time anything can ask for a percentile, and no member exposes the values in any
        // order — so one buffer is kept rather than two, which is what "buffer at most the capped
        // domain" allows. Lazy because a rule that needs only a mean (§5.6) must not pay an
        // n log n sort over four million cells for a percentile nobody asks for.
        _ascending = new Lazy<double[]>(() =>
        {
            Array.Sort(values);
            return values;
        });

        if (values.Length == 0)
        {
            return;
        }

        Min = min;
        Max = max;
        Mean = mean;
        StandardDeviation = values.Length >= 2 ? Math.Sqrt(sumOfSquares / (values.Length - 1)) : null;
    }

    /// <summary>
    /// How many cells §4's domain holds — the union of the rule's ranges intersected with the
    /// sheet's used range, counted once each however many ranges cover them.
    /// </summary>
    /// <remarks>
    /// The quantity FS-04 §8 caps ("max 4 000 000 cells in one rule's statistics domain"), exposed
    /// so the caps child can meter a rule without walking its ranges a second time. It counts
    /// <em>cells</em>, not values: a domain of forty cells holding two numbers is 40 here and 2 in
    /// <see cref="Count"/>, which is the pair §8's cap and §5.5's <c>n</c> respectively need.
    /// Overlapping <c>@sqref</c> tokens are a union rather than a sum — §4 says "the union of that
    /// rule's ranges" — so a rule stating one range twice does not read as twice the domain.
    /// </remarks>
    public long DomainCells { get; }

    /// <summary>§4's <c>n</c>: how many numeric cached values the domain holds.</summary>
    public int Count => _values.Length;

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
    /// Computes a rule's statistics over one sheet.
    /// </summary>
    /// <param name="sheet">The sheet, from the FS-01 §4.1 model.</param>
    /// <param name="ranges">The rule's range union, in document order (FS-04 §2).</param>
    /// <returns>The statistics.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="sheet"/> or <paramref name="ranges"/> is null.
    /// </exception>
    /// <remarks>
    /// One pass over the sheet's cells, which does two things at once: it grows FS-01 §3's used
    /// range over <em>every</em> cell, and it feeds the accumulators from the cells the ranges
    /// cover. The intersection §4 states is therefore load-bearing for
    /// <see cref="DomainCells"/> alone — a cell that holds a cached value is inside the used range
    /// by construction, so intersecting cannot drop a value — and that is why it is applied to the
    /// rectangle and not to the walk.
    /// </remarks>
    public static CfRangeStatistics Compute(Sheet sheet, IReadOnlyList<CellRange> ranges)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(ranges);

        List<double> values = [];
        int count = 0;
        double min = 0;
        double max = 0;
        double mean = 0;
        double sumOfSquares = 0;

        bool anyCell = false;
        int top = 0;
        int bottom = 0;
        int left = 0;
        int right = 0;

        // Model order — FS-01 §4.1 makes the rows sparse and ascending and each row's cells sparse
        // and ascending by column — which is what makes the Welford result a function of the input
        // bytes alone (FS-00 §3 R4). Summation in a different order would answer differently in the
        // last bits.
        foreach (Row row in sheet.Rows)
        {
            foreach (Cell cell in row.Cells)
            {
                CellRef reference = cell.Ref;
                if (anyCell)
                {
                    top = Math.Min(top, reference.Row1);
                    bottom = Math.Max(bottom, reference.Row1);
                    left = Math.Min(left, reference.Col1);
                    right = Math.Max(right, reference.Col1);
                }
                else
                {
                    top = bottom = reference.Row1;
                    left = right = reference.Col1;
                    anyCell = true;
                }

                // §4: "using numeric cached values only (Text/Boolean/Error/Blank excluded)".
                if (cell.Value is not CellValue.Number number || !CfRanges.Contains(ranges, reference))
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

        long domain = anyCell
            ? UnionCells(ranges, new CellRange(new CellRef(top, left), new CellRef(bottom, right)))
            : 0;

        return new CfRangeStatistics(domain, [.. values], min, max, mean, sumOfSquares);
    }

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
    /// FS-04 W2505 and OPEN-13) and this method is left total over what §4 defines.</para>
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

        double[] ascending = _ascending.Value;
        if (ascending.Length == 0)
        {
            return null;
        }

        double rank = percentile / 100d * (ascending.Length - 1);
        int index = (int)Math.Floor(rank);
        double fraction = rank - index;

        return fraction == 0
            ? ascending[index]
            : ascending[index] + (fraction * (ascending[index + 1] - ascending[index]));
    }

    /// <summary>
    /// How many cells the union of <paramref name="ranges"/> covers inside <paramref name="used"/>.
    /// </summary>
    /// <remarks>
    /// A sweep over the row bands the clipped rectangles induce, merging each band's column spans —
    /// so a cell two <c>@sqref</c> tokens both name is counted once, which is what makes this the
    /// size of §4's <em>union</em> rather than the sum of its parts. Every count is a
    /// <see cref="long"/>: a whole sheet is 17 179 869 184 cells and an <see cref="int"/> would
    /// wrap on the way to §8's cap rather than trip it.
    /// </remarks>
    private static long UnionCells(IReadOnlyList<CellRange> ranges, CellRange used)
    {
        List<(int Top, int Bottom, int Left, int Right)> rectangles = [];
        foreach (CellRange range in ranges)
        {
            // Corners either way round, for the reason CfRanges.Contains compares them that way:
            // CellRange is a public struct a consumer can construct inverted, and a domain that
            // read From as the smaller corner would silently report an empty one.
            int top = Math.Max(Math.Min(range.From.Row1, range.To.Row1), used.From.Row1);
            int bottom = Math.Min(Math.Max(range.From.Row1, range.To.Row1), used.To.Row1);
            int left = Math.Max(Math.Min(range.From.Col1, range.To.Col1), used.From.Col1);
            int right = Math.Min(Math.Max(range.From.Col1, range.To.Col1), used.To.Col1);

            if (top <= bottom && left <= right)
            {
                rectangles.Add((top, bottom, left, right));
            }
        }

        if (rectangles.Count == 0)
        {
            return 0;
        }

        int[] bands =
        [
            .. rectangles.SelectMany(static rectangle => new[] { rectangle.Top, rectangle.Bottom + 1 })
                .Distinct()
                .Order(),
        ];

        long total = 0;
        for (int at = 0; at + 1 < bands.Length; at++)
        {
            total += (bands[at + 1] - bands[at]) * CoveredColumns(rectangles, bands[at]);
        }

        return total;
    }

    /// <summary>How many columns of one row the rectangles covering it span between them.</summary>
    private static long CoveredColumns(
        List<(int Top, int Bottom, int Left, int Right)> rectangles,
        int row)
    {
        List<(int Left, int Right)> spans =
        [
            .. rectangles.Where(rectangle => rectangle.Top <= row && row <= rectangle.Bottom)
                .Select(static rectangle => (rectangle.Left, rectangle.Right))
                .OrderBy(static span => span.Left),
        ];

        long covered = 0;
        int openLeft = 0;
        int openRight = 0;
        bool open = false;

        foreach ((int left, int right) in spans)
        {
            if (!open)
            {
                openLeft = left;
                openRight = right;
                open = true;
            }
            else if (left <= openRight + 1)
            {
                openRight = Math.Max(openRight, right);
            }
            else
            {
                covered += openRight - openLeft + 1;
                openLeft = left;
                openRight = right;
            }
        }

        return open ? covered + openRight - openLeft + 1 : covered;
    }
}
