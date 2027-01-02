using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Charts;

/// <summary>
/// One series' plotted values, held as the sparse set FS-05 §2 describes rather than as one slot per
/// category.
/// </summary>
/// <remarks>
/// <para>
/// <b>Sparse because <c>c:ptCount</c> is a count the file DECLARES and nothing in the part pays
/// for.</b> §2 makes a cache "<c>c:ptCount</c> and sparse <c>c:pt idx</c> entries", so
/// <c>&lt;c:ptCount val="200000000"/&gt;</c> with three <c>c:pt</c> children is two kilobytes of
/// markup describing two hundred million categories. A slot-per-category array of those is 3.2 GB
/// per series before a single bar is drawn — an amplification FS-05 <b>Open 15</b> does not cover,
/// because its reasoning is about <em>reading</em> a hundred million <c>c:pt</c> elements, which
/// FS-12 §5's byte caps do bound. Holding the points instead means the declared count costs one
/// <see cref="int"/> and the geometry loop runs once per point that exists.
/// </para>
/// <para>
/// <b>§6's <c>zero</c> is a flag rather than a fill.</b> "Zero substituted for the blank" over a
/// declared count is the same amplification by another name, and a bar of value zero runs from
/// <c>y(clamp(0))</c> to <c>y(clamp(0))</c> — a rectangle with no extent, which paints nothing. So
/// the substitution is carried here and <c>ChartPlanBuilder.PaintSeries</c> emits nothing for a bar
/// with no extent, which is the same page and a shorter IR.
/// </para>
/// </remarks>
internal sealed class SeriesValues
{
    private readonly (int Slot, double Value)[] _points;

    /// <summary>Creates one series' values.</summary>
    /// <param name="points">The cached points, ascending by slot and each slot stated once.</param>
    /// <param name="slotCount">§2's <c>n</c> — how many categories the plot has.</param>
    /// <param name="blanksAreZero">§6's <c>zero</c>: a slot no point names plots as 0.</param>
    internal SeriesValues((int Slot, double Value)[] points, int slotCount, bool blanksAreZero)
    {
        _points = points;
        SlotCount = slotCount;
        BlanksAreZero = blanksAreZero;
    }

    /// <summary>An empty series, for one whose cache is absent (§2's no-data series).</summary>
    internal static SeriesValues None { get; } = new([], 0, false);

    /// <summary>Its points of <c>#N/A</c>, where a line runs on over them.</summary>
    internal PassedPoints Passed { get; init; } = PassedPoints.None;

    /// <summary>§2's <c>n</c>.</summary>
    internal int SlotCount { get; }

    /// <summary>§6's <c>zero</c>.</summary>
    internal bool BlanksAreZero { get; }

    /// <summary>The cached points, ascending by slot.</summary>
    internal IReadOnlyList<(int Slot, double Value)> Points => _points;

    /// <summary>Whether any slot of this series is blank — so §6's <c>zero</c> has something to fill.</summary>
    internal bool HasBlanks => _points.Length < SlotCount;

    /// <summary>
    /// Every value §5 scales the axis to: the cached points, plus a zero when §6's <c>zero</c> is in
    /// force and some slot is blank.
    /// </summary>
    internal IEnumerable<double> Plotted
    {
        get
        {
            foreach ((int _, double value) in _points)
            {
                yield return value;
            }

            if (BlanksAreZero && HasBlanks)
            {
                yield return 0.0;
            }
        }
    }
}

/// <summary>
/// The points of a line that hold <c>#N/A</c>, over which it runs on as if the cells were not there (FS-05 §6, measured).
/// </summary>
/// <param name="at">Which they are, in any order.</param>
internal sealed class PassedPoints(IEnumerable<int> at)
{
    private readonly int[] _at = [.. new SortedSet<int>(at)];

    /// <summary>A line without one.</summary>
    internal static PassedPoints None { get; } = new([]);

    /// <summary>How many there are.</summary>
    internal int Count => _at.Length;

    /// <summary>Whether a point is one of them.</summary>
    /// <param name="point">The point.</param>
    internal bool Has(long point) => First(point) is var i && i < _at.Length && _at[i] == point;

    /// <summary>Whether nothing but such points stands between two others.</summary>
    /// <param name="from">The one before them.</param>
    /// <param name="to">The one after.</param>
    internal bool Fill(int from, int to) => First(to) - First(from + 1L) == to - from - 1L;

    /// <summary>The stretches from one point to another that such points leave, each with its two ends.</summary>
    /// <param name="from">The first point.</param>
    /// <param name="to">The last.</param>
    internal IEnumerable<(long First, long Last)> Between(long from, long to)
    {
        for (int i = First(from); i < _at.Length && _at[i] <= to; i++)
        {
            if (_at[i] > from)
            {
                yield return (from, _at[i] - 1L);
            }

            from = _at[i] + 1L;
        }

        if (from <= to)
        {
            yield return (from, to);
        }
    }

    /// <summary>Where the first of them stands that is not before a point.</summary>
    private int First(long point)
    {
        if (point > int.MaxValue)
        {
            return _at.Length;
        }

        int i = Array.BinarySearch(_at, (int)point);
        return i < 0 ? ~i : i;
    }
}

/// <summary>
/// One plot's category labels, read on demand rather than materialised one string per slot.
/// </summary>
/// <remarks>
/// Same reason as <see cref="SeriesValues"/>: §2's <c>"1".."n"</c> fallback over a declared count is
/// <c>n</c> string allocations for markup that paid for none of them. The stated labels are bounded
/// by the <c>c:pt</c> elements the part carries; everything else is produced when it is asked for.
/// </remarks>
internal sealed class CategoryLabels
{
    /// <summary>The one error a cache of numbers keeps, as an axis writes it.</summary>
    private const string NotAvailable = "#N/A";

    private readonly IReadOnlyDictionary<int, string> _stated;
    private readonly int _named;

    private CategoryLabels(IReadOnlyDictionary<int, string> stated, int count, int named, bool hasOuterLevels)
    {
        _stated = stated;
        _named = named;
        Count = count;
        HasOuterLevels = hasOuterLevels;
    }

    /// <summary>A plot with no categories.</summary>
    internal static CategoryLabels None { get; } = new(new SortedDictionary<int, string>(), 0, 0, hasOuterLevels: false);

    /// <summary>Whether these are the innermost of more levels of names than are drawn, and the others are left out (§2).</summary>
    internal bool HasOuterLevels { get; }

    /// <summary>The names round these, where the chart has them in several levels (§5.3).</summary>
    internal CategoryLevels Outer { get; private init; } = CategoryLevels.None;

    /// <summary>§2's <c>n</c>.</summary>
    internal int Count { get; }

    /// <summary>How many have a name of any level, where each is asked for with those of all its levels (<see cref="InFull"/>).</summary>
    private int? NamedInFull { get; init; }

    /// <summary>How many of them have a name.</summary>
    internal int Named => Math.Max(_named, NamedInFull ?? _stated.Values.Count(static name => name.Length > 0));

    /// <summary>
    /// How many names every n-th makes, and how many of those are there. A cell that is empty, or whose formula returns
    /// nothing, has none; one with a blank has one (measured).
    /// </summary>
    /// <param name="step">Every how many-th is drawn.</param>
    internal (int All, int There) Counted(int step)
    {
        int all = Math.Max(1, ((Count - 1) / step) + 1);
        return (all, _named > 0 ? all : Math.Clamp(_stated.Keys.Count(slot => slot % step == 0), 1, all));
    }

    /// <summary>The first and the last of every n-th that are there, or of all slots where none is.</summary>
    /// <param name="step">Every how many-th is drawn.</param>
    internal (int First, int Last) Ends(int step)
    {
        (int first, int last) = (int.MaxValue, -1);
        if (_named == 0)
        {
            foreach (int slot in _stated.Keys.Where(slot => slot % step == 0))
            {
                (first, last) = (Math.Min(first, slot), Math.Max(last, slot));
            }
        }

        return last < 0 ? (0, (Count - 1) / step * step) : (first, last);
    }

    /// <summary>Whether there are categories and the file names none of them.</summary>
    internal bool AreEmpty => Count > 0 && Named == 0;

    /// <summary>
    /// The label for one slot: the cache's, nothing for an empty cell, and §2's <c>"1".."n"</c> where no cells are named for
    /// the categories (measured).
    /// </summary>
    /// <param name="slot">The slot, 0-based.</param>
    /// <returns>The label.</returns>
    internal string this[int slot] => NamedInFull is null ? Own(slot) : Whole(slot);

    /// <summary>A category's own name, without those of the levels round it.</summary>
    private string Own(int slot) =>
        _stated.TryGetValue(slot, out string? stated) ? stated : slot < _named ? Ordinal(slot) : string.Empty;

    /// <summary>Of every n-th label alone: those between them take no part in how these are set (measured).</summary>
    /// <param name="step">Every how many-th is drawn.</param>
    internal CategoryLabels Drawn(int step) => step <= 1
        ? this
        : new CategoryLabels(
            _stated.Where(one => one.Key % step == 0).ToDictionary(),
            Count,
            _named == 0 ? 0 : ((_named - 1) / step * step) + 1,
            HasOuterLevels);

    /// <summary>The same labels on an axis that goes on past the last category, for a scatter's points: nothing is written there (measured).</summary>
    /// <param name="count">How many slots the axis has to have.</param>
    internal CategoryLabels Extended(int count) => count <= Count ? this : new CategoryLabels(_stated, count, _named, HasOuterLevels) { Outer = Outer };

    /// <summary>What a legend or a data label calls a category: its name with those of all its levels (§5.3).</summary>
    /// <param name="slot">The slot, 0-based.</param>
    internal string Whole(int slot) => Outer.Whole(slot, Own(slot));

    /// <summary>The same labels, each with the names of all its levels in one line, for a chart that has no rows for them (§5.3).</summary>
    /// <remarks>A name is put together when it is asked for: a part declares a million categories, and a radar names a hundred.</remarks>
    internal CategoryLabels InFull() => Outer.Count == 0 ? this : new CategoryLabels(_stated, Count, _named, HasOuterLevels)
    {
        Outer = Outer,
        NamedInFull = Outer.Begun(_stated),
    };

    /// <summary>The same labels with the names of all their levels in one, for an axis that says so (§5.3).</summary>
    internal CategoryLabels Stacked()
    {
        return new CategoryLabels(Outer.Stacked(_stated), Count, _named, HasOuterLevels);
    }

    /// <summary>
    /// §2's category labels: strings from a <c>strCache</c>, numbers formatted per their
    /// <c>formatCode</c>, nothing for a slot that cache does not name (measured), and <c>"1".."n"</c>
    /// where the chart names no cells for them.
    /// </summary>
    /// <param name="series">The plot's series, in document order.</param>
    /// <param name="count">§2's <c>n</c>.</param>
    /// <param name="format">
    /// How a numeric cached category is turned into text — FS-02's engine, as the caller composed it.
    /// </param>
    /// <param name="onAxis">
    /// Whether they stand on an axis, where <c>#N/A</c> among numbers is written out: beside a point, and in a pie's legend,
    /// it is no name (measured).
    /// </param>
    /// <returns>The labels.</returns>
    /// <remarks>
    /// The <em>first</em> series with a cache of categories is the one read, be all its cells empty; one whose names have
    /// no cache is passed over for a later one that has names (§2, measured).
    /// </remarks>
    internal static CategoryLabels Of(
        IReadOnlyList<ChartSeries> series,
        int count,
        Func<double, string?, string> format,
        bool onAxis = false)
    {
        DataRef? categories = series.Select(static one => one.Categories).FirstOrDefault(static one => one is { HasCache: true });
        var labels = new Dictionary<int, string>();
        if (categories is not null)
        {
            foreach (CachePoint point in categories.Points)
            {
                if (point.Idx is not { } index || index < 0 || index >= count)
                {
                    continue;
                }

                // Excel keeps no point for a formula that returns nothing; other programs write one without a text.
                if (point.Text is { Length: > 0 } text)
                {
                    labels[index] = text;
                }
                else if (point.Number is { } number && double.IsFinite(number))
                {
                    labels[index] = format(number, point.FormatCode ?? categories.FormatCode);
                }
                else if (onAxis && point.NotAvailable)
                {
                    labels[index] = NotAvailable;
                }
            }
        }

        CategoryLevels outer = categories is null ? CategoryLevels.None : CategoryLevels.Of(categories, count);
        return new CategoryLabels(labels, count, series.Any(PlottedData.NamesCells) ? 0 : count, categories?.MultiLevel == true && outer.Count == 0) { Outer = outer };
    }

    /// <summary>
    /// The widest label, for §4 step 4's band and §5's label-skipping formula.
    /// </summary>
    /// <param name="measure">How a label is measured, in points.</param>
    /// <returns>The widest, in points; zero when there are no labels.</returns>
    /// <remarks>
    /// <b>Bounded by the labels the file states, not by <c>n</c>.</b> Measuring every ordinal of a
    /// declared two hundred million would be the allocation this type exists to avoid, spent in the
    /// shaper instead of the heap. So the stated labels are all measured — there are at most as many
    /// as the part carries <c>c:pt</c> elements — and the ordinal fallback contributes at most
    /// eleven more: <c>Ordinal(n − 1)</c>, and the same-digit numbers of that many digits, one per
    /// decimal digit. A shaped run's advance is the sum of its glyphs' advances, so <c>d</c> copies
    /// of the widest digit is at least as wide as any <c>d</c>-digit ordinal.
    /// <para>
    /// <b>An upper bound, and not in general a label the axis carries.</b> Over 1 048 576 slots the
    /// candidate measured is <c>"9999999"</c>, while every seven-digit ordinal on that axis begins
    /// <c>10</c>. For a face whose digits share an advance — the tabular figures the bundled faces
    /// have — the bound is the widest label exactly; for a proportional one it is wider than any of
    /// them. Erring wide costs a slightly larger band and a slightly coarser skip, never a missing
    /// band, which is why the bound is taken rather than the labels enumerated.
    /// </para>
    /// </remarks>
    internal double Widest(Func<string, double> measure)
    {
        double widest = 0.0;
        foreach (string label in _stated.Values)
        {
            widest = Math.Max(widest, measure(label));
        }

        if (_named == 0)
        {
            return widest;
        }

        string longest = Ordinal(_named - 1);
        widest = Math.Max(widest, measure(longest));
        for (char digit = '0'; digit <= '9'; digit++)
        {
            widest = Math.Max(widest, measure(new string(digit, longest.Length)));
        }

        return widest;
    }

    /// <summary>Whether something holds of every label: of those the file states, and of the longest ordinal in place of the rest.</summary>
    /// <param name="holds">What is asked of a label.</param>
    internal bool All(Func<string, bool> holds) =>
        _stated.Values.All(holds) && (_named == 0 || holds(Ordinal(_named - 1)));

    /// <summary>§2's <c>"1".."n"</c> fallback label for one slot.</summary>
    private static string Ordinal(int slot) =>
        (slot + 1).ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// One series as §3 plots it: its name, its colour, and the values §2 read out of its cache.
/// </summary>
/// <param name="Index">
/// The series' position among every <c>c:ser</c> of the plot area, in document order — §7's
/// <c>j</c>, read across a combo's chart-type children (FS-05 <c>OPEN-35</c>(c)).
/// </param>
/// <param name="Name">§2's name, with its <c>"SeriesN"</c> fallback already applied.</param>
/// <param name="Values">The cached points, sparse — see <see cref="SeriesValues"/>.</param>
/// <param name="Color">§7's colour for it, with any <c>c:spPr</c> solidFill already applied.</param>
/// <param name="Outline">
/// §3.1's "no outline by default; <c>c:spPr/a:ln</c> honoured when explicit" — the line the file
/// states, or <see langword="null"/>.
/// </param>
/// <param name="HasCache">
/// <see langword="false"/> for §2's no-data series: it occupies a legend entry and a colour slot and
/// plots nothing (W4001).
/// </param>
internal sealed record PlottedSeries(
    int Index,
    string Name,
    SeriesValues Values,
    Rgba Color,
    LineStyle? Outline,
    bool HasCache)
{
    /// <summary>
    /// What §3.2, §8 and §9 draw for a line series beyond its values — its stroke and its markers —
    /// or <see langword="null"/> for a series of a family that has neither (§3.1's bars).
    /// </summary>
    internal LineLook? Line { get; init; }

    /// <summary>
    /// Whether the series' own <c>c:spPr</c> fill is <c>a:noFill</c>, which states that nothing is
    /// painted: §3.1's bar and §3.4's polygon are not, and neither is §9's square sample
    /// (FS-05 <c>OPEN-37</c>(i)). <see cref="Color"/> is then the series' colour slot alone, which
    /// an explicit outline that states no colour of its own still takes.
    /// </summary>
    internal bool NoFill { get; init; }

    /// <summary>
    /// The gradient, pattern or picture its bars or areas are filled with (§7.1), or <see langword="null"/> for a
    /// series in its colour.
    /// </summary>
    internal FillStyle? RichFill { get; init; }

    /// <summary>
    /// Whether the series' negative bars are turned: hollow or in <see cref="Inverted"/>, or their fill the other way
    /// round (§3.1, §7.1).
    /// </summary>
    internal bool InvertNegative { get; init; }

    /// <summary>The colour the file gives those bars, or <see langword="null"/>.</summary>
    internal Rgba? Inverted { get; init; }

    /// <summary>The outline it gives them, or <see langword="null"/>.</summary>
    internal LineStyle? InvertedOutline { get; init; }

    /// <summary>The outline the series states, as its file has it: the edge of a hollow bar goes by it (§3.1).</summary>
    internal LineStyle? StatedLine { get; init; }

    /// <summary>What such a bar is filled with: white, or a pattern the other way round in black and white (§7.2).</summary>
    internal Rgba NegativeFill { get; init; } = Rgba.White;

    /// <summary>
    /// What each point is drawn with where the series' colours vary by point (§7), which is what §9's legend
    /// then lists; <see langword="null"/> for a series of one colour.
    /// </summary>
    internal Func<int, LegendItem>? Varied { get; init; }

    /// <summary>What §9's legend calls the points of a scatter: their x values, or <see langword="null"/> where those are no numbers.</summary>
    internal CategoryLabels? PointNames { get; init; }

    /// <summary>What a <c>c:dPt</c> states for its own bar, by point, or <see langword="null"/> for no such point.</summary>
    internal IReadOnlyDictionary<NumberKey, PointLook>? PointLooks { get; init; }

    /// <summary>Where the series stands in its plot's stack, or <see langword="null"/> for one that stacks nothing (<see cref="Stacks"/>).</summary>
    internal SeriesStack? Stack { get; init; }

    /// <summary>What a line runs through: its values, or the tops of its stack.</summary>
    internal SeriesValues Drawn => Stack?.Tops ?? Values;

    /// <summary>Whether one of its bars stands for <c>#N/A</c>, which the axis counts as a zero (§6).</summary>
    internal bool HasZeroBars { get; init; }

    /// <summary>The series as the file states it, which its data labels are read from.</summary>
    internal ChartSeries? Stated { get; init; }

    /// <summary>
    /// A scatter series' (x, y) points, or <see langword="null"/> for a series of a family §3.5 does
    /// not draw — whose values are <see cref="Values"/>, one per category slot.
    /// </summary>
    internal ScatterValues? Scatter { get; init; }
}

/// <summary>One bar's own look, from its <c>c:dPt</c> (§7); what it does not state is the series'.</summary>
/// <param name="Color">Its fill's colour, or <see langword="null"/> when it states none.</param>
/// <param name="NoFill">Whether its fill is <c>a:noFill</c>, or <see langword="null"/> when it states no fill.</param>
/// <param name="Line">Its outline, or <see langword="null"/> when it states none.</param>
internal sealed record PointLook(Rgba? Color, bool? NoFill, LineStyle? Line)
{
    /// <summary>The gradient, pattern or picture its fill is, or <see langword="null"/>.</summary>
    internal FillStyle? RichFill { get; init; }

    /// <summary>Whether it is turned when it is negative, which a point with a <c>c:dPt</c> says for itself (§3.1).</summary>
    internal bool InvertNegative { get; init; }

    /// <summary>As <see cref="PlottedSeries.StatedLine"/>, of the point.</summary>
    internal LineStyle? StatedLine { get; init; }
}

/// <summary>
/// One scatter series' plotted points, (x, y) pairs in document <c>idx</c> order, held as the sparse
/// set FS-05 §2 describes rather than one entry per declared point.
/// </summary>
/// <remarks>
/// <para>
/// <b>Points in <c>idx</c> order, not x order.</b> §3.5 says so in as many words — "points sorted by
/// document idx (not by x)" — and it is what makes a series whose x values double back draw a line
/// that doubles back with them.
/// </para>
/// <para>
/// <b>A blank on either side is a blank point</b> (FS-05 <c>OPEN-39</c>(l)). §6 states what a blank
/// does to "line/scatter polylines" in terms of a point's value, and a scatter point has two: a
/// point is plotted only where both its x and its y are numbers, and every other <c>idx</c> below
/// <see cref="Count"/> is a blank that §6's rule then answers for.
/// </para>
/// <para>
/// <b>§6's <c>zero</c> over an ordinal x is a flag rather than a fill</b>, for the reason
/// <see cref="SeriesValues"/>' remarks give: a declared <c>c:ptCount</c> nothing in the part pays
/// for would otherwise be one substituted point each. Over a numeric x the substitutions are bounded
/// by the x cache's own points, so they are held like any other.
/// </para>
/// </remarks>
internal sealed class ScatterValues
{
    private readonly (int Idx, double X, double Y)[] _points;
    private readonly ValueRange? _allX;
    private readonly ValueRange? _allY;

    /// <summary>Creates one series' points.</summary>
    /// <param name="points">The plotted points, ascending by <c>idx</c> and each <c>idx</c> once.</param>
    /// <param name="count">§2's <c>n</c> for this series — how many points its caches declare.</param>
    /// <param name="ordinal">Whether x is §3.5's ordinal fallback, <c>idx + 1</c>.</param>
    /// <param name="ordinalZeros">
    /// §6's <c>zero</c> over an ordinal x: every <c>idx</c> below <paramref name="count"/> that
    /// <paramref name="points"/> does not hold plots at <c>(idx + 1, 0)</c>.
    /// </param>
    /// <param name="allX">What its x numbers span, whether a y stands beside them or not.</param>
    /// <param name="allY">The same of its y numbers.</param>
    internal ScatterValues(
        (int Idx, double X, double Y)[] points,
        long count,
        bool ordinal,
        bool ordinalZeros,
        ValueRange? allX,
        ValueRange? allY)
    {
        _points = points;
        _allX = allX;
        _allY = allY;
        Count = count;
        Ordinal = ordinal;
        OrdinalZeros = ordinalZeros;
    }

    /// <summary>An empty series, for one whose y cache is absent (§2's no-data series).</summary>
    internal static ScatterValues None { get; } = new([], 0, false, false, null, null);

    /// <summary>§2's <c>n</c>: the larger of the two caches' declared counts.</summary>
    internal long Count { get; }

    /// <summary>Whether x is §3.5's ordinal fallback — <c>idx + 1</c> — rather than the x cache.</summary>
    internal bool Ordinal { get; }

    /// <summary>
    /// §6's <c>zero</c> over an ordinal x: every <c>idx</c> below <see cref="Count"/> that
    /// <see cref="Points"/> does not hold plots at <c>(idx + 1, 0)</c>.
    /// </summary>
    internal bool OrdinalZeros { get; }

    /// <summary>The plotted points held explicitly, ascending by <c>idx</c>.</summary>
    internal IReadOnlyList<(int Idx, double X, double Y)> Points => _points;

    /// <summary>Whether §6's <c>zero</c> substitutes a point the explicit list does not hold.</summary>
    internal bool HasOrdinalZeros => OrdinalZeros && _points.Length < Count;

    /// <summary>Its points whose y is <c>#N/A</c>, where a line runs on over them.</summary>
    internal PassedPoints Passed { get; init; } = PassedPoints.None;

    /// <summary>Whether one of those is a zero on the axis, as under <c>zero</c> it is, though none is drawn (measured).</summary>
    internal bool PassesZero { get; init; }

    /// <summary>
    /// What §5 scales the horizontal axis to: the least and the greatest x, whether a y stands beside them or not. Excel
    /// draws a sheet whose x column is filled in ahead of its y column over the whole of the x (measured).
    /// </summary>
    internal IEnumerable<double> PlottedX => _points.Any(static point => point.X == 0.0) ? Ends(_allX).Append(0.0) : Ends(_allX);

    /// <summary>The same for the vertical axis. A zero that §6 substituted counts on both.</summary>
    internal IEnumerable<double> PlottedY => PassesZero || HasOrdinalZeros || _points.Any(static point => point.Y == 0.0) ? Ends(_allY).Append(0.0) : Ends(_allY);

    private static IEnumerable<double> Ends(ValueRange? all) => all is { } range ? [range.Min, range.Max] : [];
}

/// <summary>§3.2's stroke for one line series.</summary>
/// <param name="Color">§7's series colour, as the line is drawn in it.</param>
/// <param name="WidthPt">§7's width, or the one the series' own <c>a:ln</c> states.</param>
internal readonly record struct LineStroke(Rgba Color, double WidthPt)
{
    /// <summary>Its dash pattern, in line widths, or <see langword="null"/> (<see cref="LineStyle.Dash"/>).</summary>
    internal IReadOnlyList<double>? Dash { get; init; }

    /// <summary>Whether that is one of the named patterns, which make every sample of a legend longer (§9).</summary>
    internal bool PresetDash { get; init; }

    /// <summary>Whether its ends are cut square at the last point rather than rounded over it.</summary>
    internal bool FlatEnds { get; init; }
}

/// <summary>One marker §8 draws: its symbol, its side/diameter and its paint.</summary>
/// <param name="Symbol">The symbol, never <see cref="MarkerSymbol.None"/>.</param>
/// <param name="SizePt">§8's side/diameter, in points.</param>
/// <param name="Paint">Its fill and pen.</param>
internal sealed record SeriesMarker(MarkerSymbol Symbol, double SizePt, MarkerPaint Paint)
{
    /// <summary>What the legend's sample is filled with where that is not the marker's own fill (§7.2), or <see langword="null"/>.</summary>
    internal Rgba? SampleFill { get; init; }
}

/// <summary>What §3.2, §8 and §9 draw for one line series beyond its values.</summary>
/// <param name="Stroke">
/// The polyline's stroke, or <see langword="null"/> when the series' own <c>a:ln</c> states
/// <c>a:noFill</c> — a series drawn as markers alone.
/// </param>
/// <param name="Marker">
/// The series' own marker, which §9's legend sample carries too, or <see langword="null"/> when its
/// symbol is <c>none</c>.
/// </param>
/// <param name="Points">
/// What a <c>c:dPt</c> changes, keyed by the point each names. Bounded by the <c>c:dPt</c> elements the
/// series carries, never by its declared point count.
/// </param>
internal sealed record LineLook(
    LineStroke? Stroke,
    SeriesMarker? Marker,
    IReadOnlyDictionary<NumberKey, LinePointLook> Points)
{
    /// <summary>Whether the stroke is §3.6's curve through the points rather than straight segments.</summary>
    internal bool Smooth { get; init; }

    /// <summary>What each point of a series whose colours vary is drawn with (§7), or <see langword="null"/>.</summary>
    internal Func<int, LinePointLook>? Varied { get; init; }

    /// <summary>Whether any point has a marker.</summary>
    internal bool HasMarkers => Marker is not null || Points.Values.Any(static point => point.Marker is not null);

    /// <summary>Whether every segment is drawn with <see cref="Stroke"/>.</summary>
    internal bool OneStroke => Varied is null && Points.Values.All(point => point.Stroke == Stroke);

    /// <summary>What one point is drawn with: the segment that leads to it, and its marker.</summary>
    /// <param name="point">The point's index.</param>
    internal LinePointLook At(int point) =>
        Points.TryGetValue(point, out LinePointLook own) ? own
        : Varied is { } varied ? varied(point)
        : new LinePointLook(Stroke, Marker);
}

/// <summary>One point of a line: the segment that leads to it from the point before, and its marker (FS-05 §7).</summary>
/// <param name="Stroke">The segment's stroke, or <see langword="null"/> for none.</param>
/// <param name="Marker">The marker, or <see langword="null"/> for none.</param>
internal readonly record struct LinePointLook(LineStroke? Stroke, SeriesMarker? Marker);

/// <summary>
/// FS-05 §2's series extraction and §6's blank handling, over the model §1–§2 built.
/// </summary>
/// <remarks>
/// <b>No reference is followed here.</b> Every number and every label is a point of the model: one of
/// the cells', where the host read them (FS-11 §3.6), or else one of the file's own copy. A series
/// that has neither is not an error and not a zero: it is §2's no-data series, which
/// <see cref="PlottedSeries.HasCache"/> carries and the caller reports with W4001.
/// </remarks>
internal static class PlottedData
{
    /// <summary>§2's fallback series name, 1-based.</summary>
    /// <param name="index">The series' position in document order, 0-based.</param>
    /// <returns>The name.</returns>
    internal static string FallbackName(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"Series{index + 1}");

    /// <summary>
    /// Whether a series takes the names of its categories from cells, be they all empty. Excel writes no cache for names
    /// that are formulas which all give <c>""</c>: beside values that have one, a reference without one is that, and not
    /// a chart that was saved without what it shows (§2, measured).
    /// </summary>
    /// <param name="series">The series.</param>
    internal static bool NamesCells(ChartSeries series) => series is { Categories.HasCache: true } or { Categories: not null, Values.HasCache: true };

    /// <summary>
    /// §2's category count: as many as the longest series has values — a name beyond those makes none
    /// (measured) — clamped to what a <c>c:numRef</c> range can address. Only where no series has a cache of its
    /// values do the names count.
    /// </summary>
    /// <param name="series">The plot's series, in document order.</param>
    /// <returns>The count and whether the clamp bit.</returns>
    /// <remarks>
    /// <b>The clamp is FS-05 <c>OPEN-32</c>(n)'s documented fallback.</b> §2 states no bound on
    /// <c>c:ptCount</c> and FS-05 <b>Open 15</b> records that FS-12 §5 caps nothing in a chart at
    /// all. <see cref="ChartDefaults.MaxCategorySlots"/> is the format's own column height, which is
    /// the most cells a <c>c:numRef</c> range can address, so no cache a producer wrote can reach
    /// it and a cache that declares more is describing a range no workbook has. The caller reports
    /// the clamp rather than swallowing it.
    /// </remarks>
    internal static (int Count, bool Clamped) CategoryCount(IReadOnlyList<ChartSeries> series)
    {
        long count = series.Select(static one => Length(one.Values)).DefaultIfEmpty().Max();
        if (count == 0)
        {
            // Names are of one cell at least, so an axis over an empty one has a slot, and its two marks (measured).
            count = series.Select(static one => NamesCells(one) ? Math.Max(1, Length(one.Categories)) : 0).DefaultIfEmpty().Max();
        }

        return count > ChartDefaults.MaxCategorySlots
            ? (ChartDefaults.MaxCategorySlots, true)
            : ((int)count, false);
    }

    /// <summary>
    /// §6's reading of one series' cached values.
    /// </summary>
    /// <param name="values">The series' <c>c:val</c> cache, or <see langword="null"/>.</param>
    /// <param name="categoryCount">§2's <c>n</c>.</param>
    /// <param name="blanks">The chart's <c>c:dispBlanksAs</c>, already defaulted by the caller.</param>
    /// <param name="passOver">Whether what is plotted is a line that runs on over <c>#N/A</c>.</param>
    /// <returns>The points, and §6's blank rule.</returns>
    /// <remarks>
    /// <para><b>A missing <c>idx</c> is a gap, and so is an error.</b> §2 makes a cache
    /// "<c>ptCount</c> + sparse <c>c:pt idx</c>", so a category no point names is blank; §6's last
    /// sentence makes an error cached value a blank point. A point whose <c>@idx</c> is unreadable
    /// keeps its value and states no index (FS-05 Open 16(e)), so it names no category and is not
    /// placed — the alternative, placing it at 0, would put two such points in one slot.</para>
    /// <para><b>§6's <c>zero</c> does not reach a series with no cache.</b> §2 says such a series
    /// "occupies a legend entry and a colour slot but <em>plots nothing</em>", and §6's <c>zero</c>
    /// rule is about a blank point <em>inside</em> a cache — there are no points inside a cache that
    /// is not there. Zero-filling one would make §11's S7 false and put a degenerate bar in every
    /// slot. The <c>HasCache</c> test in the guard below is the whole of that rule: what carries it
    /// is <see cref="SeriesValues.None"/>, whose <see cref="SeriesValues.BlanksAreZero"/> is
    /// <see langword="false"/>, and not a second parameter saying the same thing.</para>
    /// <para><b><c>span</c> is a line/scatter rule.</b> §6 states it for those two families and makes it a
    /// <c>gap</c> for a bar plot, which is what it is here, and a <c>zero</c> for an area, which asks for that.</para>
    /// </remarks>
    internal static SeriesValues Values(
        DataRef? values,
        int categoryCount,
        DisplayBlanks blanks,
        bool passOver = false)
    {
        if (values is not { HasCache: true } cache || categoryCount <= 0)
        {
            return SeriesValues.None;
        }

        var points = new SortedDictionary<int, double>();
        foreach (CachePoint point in cache.Points)
        {
            if (point.Idx is not { } index || index < 0 || index >= categoryCount)
            {
                continue;
            }

            if (point.Number is { } number && double.IsFinite(number))
            {
                points[index] = number;
            }
        }

        var ordered = new (int Slot, double Value)[points.Count];
        int at = 0;
        foreach ((int slot, double value) in points)
        {
            ordered[at++] = (slot, value);
        }

        return new SeriesValues(ordered, categoryCount, blanks == DisplayBlanks.Zero)
        {
            Passed = passOver ? PassedOver(cache, points, categoryCount) : PassedPoints.None,
        };
    }

    /// <summary>The points of <c>#N/A</c> in a cache, but for one the cache states a number for as well.</summary>
    private static PassedPoints PassedOver(DataRef cache, SortedDictionary<int, double> numbers, long count) => new(
        from point in cache.Points
        where point.NotAvailable && point.Idx is { } index && index >= 0 && index < count && !numbers.ContainsKey(index)
        select point.Idx!.Value);

    /// <summary>How many categories one cache accounts for: its stated count, or its widest index.</summary>
    /// <remarks>
    /// <c>c:ptCount</c> is what §2 names, and a cache that states none still accounts for the points
    /// it holds — a producer that omitted the attribute has not said its series is empty. Widened to
    /// <see cref="long"/> so a <c>ptCount</c> of <c>int.MaxValue</c> beside a stated index cannot
    /// overflow the maximum its caller takes.
    /// </remarks>
    private static long Length(DataRef? reference)
    {
        if (reference is not { HasCache: true })
        {
            return 0;
        }

        long count = reference.PtCount is { } stated && stated > 0 ? stated : 0;
        foreach (CachePoint point in reference.Points)
        {
            if (point.Idx is { } index && index >= count)
            {
                count = (long)index + 1;
            }
        }

        return count;
    }

    /// <summary>
    /// §3.5's reading of one scatter series: x from <c>c:xVal</c>, y from <c>c:yVal</c>, paired by
    /// <c>idx</c>, with §6's blank rule applied.
    /// </summary>
    /// <param name="xValues">The series' <c>c:xVal</c>, or <see langword="null"/> when absent.</param>
    /// <param name="yValues">The series' <c>c:yVal</c>, or <see langword="null"/> when absent.</param>
    /// <param name="blanks">The chart's <c>c:dispBlanksAs</c>, already defaulted by the caller.</param>
    /// <param name="ordinalAxis">
    /// Whether the plot's horizontal axis is a category or date axis, whose x is the ordinal
    /// <c>1 … n</c> whatever the cache holds — FS-05 <c>OPEN-39</c>(g).
    /// </param>
    /// <param name="passOver">Whether the line runs on over a y of <c>#N/A</c>.</param>
    /// <returns>The points, and §6's blank rule; <see cref="ScatterValues.None"/> for no y cache.</returns>
    /// <remarks>
    /// <para>
    /// <b>The y cache is the value cache.</b> §2's no-data series is "a series with no value cache",
    /// and a scatter series' plotted value is its y — its x is a position. So a series whose
    /// <c>c:yVal</c> carries no cache is §2's no-data series (the caller's W4001), and one whose
    /// <c>c:xVal</c> carries none is §3.5's "missing" arm instead: ordinal x, W4009.
    /// </para>
    /// <para>
    /// <b>§3.5's ordinal fallback.</b> "X from <c>c:xVal</c> numCache; strCache or missing → ordinal
    /// 1..n" — so a string cache, a multi-level one (whose leaf is strings, §2), a reference with no
    /// cache and an absent element all give point <c>idx</c> the x <c>idx + 1</c>. A numeric cache
    /// (<c>c:numRef</c>, and <c>c:numLit</c> per FS-05 Open 16(c)) gives each point its own cached
    /// value, and a point whose x did not parse is a blank, as §6's last sentence makes an error value.
    /// </para>
    /// <para>
    /// <b>§6's three arms</b> (FS-05 <c>OPEN-39</c>(l)). <c>gap</c> and <c>span</c> plot exactly the
    /// points with both sides numeric and leave the joining to the painter. <c>zero</c> substitutes 0
    /// for a blank on either side (measured): over an ordinal x that is every <c>idx</c> below <c>n</c>, carried as
    /// <see cref="ScatterValues.OrdinalZeros"/>; over a numeric x every point is held here, and points next to each
    /// other with neither number, which all stand at zero and zero, are one.
    /// </para>
    /// </remarks>
    internal static ScatterValues ScatterPoints(
        DataRef? xValues,
        DataRef? yValues,
        DisplayBlanks blanks,
        bool ordinalAxis,
        bool passOver = false)
    {
        if (yValues is not { HasCache: true } yCache)
        {
            return ScatterValues.None;
        }

        long count = Math.Max(Length(xValues), Length(yValues));
        SortedDictionary<int, double> ys = Numbers(yCache);
        bool zero = blanks == DisplayBlanks.Zero;
        PassedPoints passed = passOver ? PassedOver(yCache, ys, count) : PassedPoints.None;

        if (ordinalAxis || !IsNumericX(xValues))
        {
            var ordinal = new (int Idx, double X, double Y)[ys.Count];
            int at = 0;
            foreach ((int idx, double y) in ys)
            {
                ordinal[at++] = (idx, idx + 1.0, y);
            }

            // The places of an ordinal x run from 1 to n, whichever of them has a y: its two ends are all §5 needs,
            // and they alone keep the scale's cost off the declared count.
            return new ScatterValues(
                ordinal, count, ordinal: true, ordinalZeros: zero, count > 0 ? new ValueRange(1.0, count) : null, ValueRange.Of(ys.Values))
            {
                Passed = passed,
            };
        }

        SortedDictionary<int, double> xs = Numbers(xValues!);
        var points = new List<(int Idx, double X, double Y)>(Math.Min(xs.Count, ys.Count));
        if (!zero)
        {
            foreach ((int idx, double x) in xs)
            {
                if (ys.TryGetValue(idx, out double y))
                {
                    points.Add((idx, x, y));
                }
            }
        }
        else
        {
            long next = 0;
            foreach (int idx in new SortedSet<int>([.. xs.Keys.Where(idx => !passed.Has(idx)), .. ys.Keys]))
            {
                Hole(idx);
                points.Add((idx, xs.GetValueOrDefault(idx), ys.GetValueOrDefault(idx)));
                next = idx + 1L;
            }

            Hole(count);

            void Hole(long end)
            {
                foreach ((long first, _) in passed.Between(next, end - 1L))
                {
                    points.Add(((int)Math.Min(first, int.MaxValue), 0.0, 0.0));
                }
            }
        }

        return new ScatterValues(
            [.. points], count, ordinal: false, ordinalZeros: false, ValueRange.Of(xs.Values), ValueRange.Of(ys.Values))
        {
            Passed = passed,
            PassesZero = zero && passed.Count > 0,
        };
    }

    /// <summary>
    /// Whether a series' x is its own cache rather than §3.5's ordinal fallback: a numeric cache that
    /// is present.
    /// </summary>
    /// <param name="xValues">The series' <c>c:xVal</c>, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for a present <c>c:numCache</c> or <c>c:numLit</c>.</returns>
    internal static bool IsNumericX(DataRef? xValues) =>
        xValues is { HasCache: true, IsNumeric: true, MultiLevel: false };

    /// <summary>The finite numbers one cache states, by <c>idx</c>; the last of two for one index wins.</summary>
    private static SortedDictionary<int, double> Numbers(DataRef cache)
    {
        var numbers = new SortedDictionary<int, double>();
        foreach (CachePoint point in cache.Points)
        {
            if (point.Idx is { } index && index >= 0 && point.Number is { } number && double.IsFinite(number))
            {
                numbers[index] = number;
            }
        }

        return numbers;
    }
}
