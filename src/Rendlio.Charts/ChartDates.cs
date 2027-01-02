namespace Rendlio.Charts;

/// <summary>One major step along a date axis: every so many days, months or years.</summary>
/// <param name="Count">How many, at least one.</param>
/// <param name="Unit">Of what.</param>
internal readonly record struct DateStep(int Count, TimeUnit Unit);

/// <summary>
/// FS-05 §5.2: a date axis as the time scale it is — one slot a day, a month or a year from its first date to
/// its last, whether a point stands there or not.
/// </summary>
/// <remarks>
/// Measured on more than a hundred of Excel's own date axes. A point stands in the slot of its date, two of one date in one
/// slot, and points are joined in the order of their dates, whatever order the cells have.
/// </remarks>
internal sealed class DateAxis
{
    /// <summary>31 December 2024.</summary>
    private const double TuesdayDecember31 = 45_657.0;

    /// <summary>The first serial that is no date any more: 1 January 10000.</summary>
    private const double EndOfDates = 2_958_466.0;

    /// <summary>The day the 1904 system counts from, in the 1900 system.</summary>
    private const int Epoch1904 = 1462;

    private readonly bool _date1904;
    private readonly int _firstDay;

    private DateAxis(TimeUnit unit, int firstDay, int first, int count, IReadOnlyList<int> units, bool date1904)
    {
        Unit = unit;
        _firstDay = firstDay;
        First = first;
        Count = count;
        Units = units;
        _date1904 = date1904;
    }

    /// <summary>What one slot is.</summary>
    internal TimeUnit Unit { get; }

    /// <summary>
    /// The axis's first date: the first point's own day on an axis of days, and the first of its month or 1 January of its
    /// year on one of months or years, whatever day of it the point has (measured).
    /// </summary>
    internal double FirstDay => _firstDay;

    /// <summary>
    /// The date by whose label Excel decides between days, months and years: a Tuesday, 31 December, whatever year the axis
    /// is in (measured, FS-05 §5.2). Which year's it is is not known, and makes no digit wider.
    /// </summary>
    internal double Sample => TuesdayDecember31 - (_date1904 ? Epoch1904 : 0);

    /// <summary>The number of the first slot's day, month or year.</summary>
    internal int First { get; }

    /// <summary>How many slots the axis has.</summary>
    internal int Count { get; }

    /// <summary>The slot of every point, by its place in the order of dates; past either end for one the axis's own bounds leave out.</summary>
    internal IReadOnlyList<int> Units { get; }

    /// <summary>Whether a number is a date the calendar has.</summary>
    internal static bool IsDate(double? serial) => serial is >= 0.0 and < EndOfDates;

    /// <summary>The scale over some dates, or <see langword="null"/> when there is none among them.</summary>
    /// <param name="axis">The <c>c:dateAx</c>: its base unit and its own ends.</param>
    /// <param name="dates">The points' dates, ascending.</param>
    /// <param name="others">Dates that stand on the axis besides: a scatter's x values.</param>
    /// <param name="date1904">The workbook's epoch.</param>
    internal static DateAxis? Of(ChartAxis axis, IReadOnlyList<double> dates, IEnumerable<double> others, bool date1904)
    {
        double[] all = [.. dates.Concat(others.Where(static one => IsDate(one)))];
        if (all.Length == 0)
        {
            return null;
        }

        TimeUnit unit = axis.BaseTimeUnit ?? Finest(dates);
        double low = Bound(axis.Scaling.Min) ?? all.Min();
        double high = Bound(axis.Scaling.Max) ?? all.Max();
        int first = Number(low, unit, date1904);
        int last = Math.Max(first, Number(high, unit, date1904));
        return new DateAxis(
            unit,
            Begin(low, unit, date1904),
            first,
            last - first + 1,
            [.. dates.Select(one => Number(one, unit, date1904) - first)],
            date1904);

        static double? Bound(double? stated) => IsDate(stated) ? stated : null;
    }

    /// <summary>Which slot a date stands in, counted from the axis's first; a number outside the calendar has the slot of its nearer end.</summary>
    internal int SlotOf(double serial) => Number(Math.Clamp(serial, 0.0, EndOfDates - 1.0), Unit, _date1904) - First;

    /// <summary>The first day of the month or the year a date stands for on an axis of those, and the date itself on one of days.</summary>
    internal double BeginOf(double serial) => Unit == TimeUnit.Days || !IsDate(serial) ? serial : Begin(serial, Unit, _date1904);

    /// <summary>
    /// The base unit of an axis that states none: the widest that keeps the two nearest dates apart (measured on
    /// days, weeks, months and years).
    /// </summary>
    private static TimeUnit Finest(IReadOnlyList<double> dates)
    {
        double least = double.PositiveInfinity;
        for (int at = 1; at < dates.Count; at++)
        {
            double gap = Math.Floor(dates[at]) - Math.Floor(dates[at - 1]);
            least = gap > 0.0 ? Math.Min(least, gap) : least;
        }

        return least switch
        {
            double.PositiveInfinity or < 28.0 => TimeUnit.Days,
            < 365.0 => TimeUnit.Months,
            _ => TimeUnit.Years,
        };
    }

    /// <summary>
    /// The unit the axis writes by itself (measured, FS-05 §5.2). An axis of days writes days while it has fewer than
    /// fifteen for each of its labels that would fit, months while it has fewer than half a year, and else years.
    /// </summary>
    /// <param name="labels">How many labels would fit, by the label of <see cref="Sample"/>.</param>
    internal TimeUnit UnitFor(int labels) => Unit != TimeUnit.Days ? Unit
        : Count < ChartDefaults.DaysALabel * labels ? TimeUnit.Days
        : Count < ChartDefaults.HalfYearALabel * labels ? TimeUnit.Months
        : TimeUnit.Years;

    /// <summary>
    /// The least step of a unit that leaves no more labels than there is room for: of days one, two, or whole weeks.
    /// </summary>
    /// <param name="unit">The unit.</param>
    /// <param name="labels">How many labels the axis has room for.</param>
    internal DateStep StepFor(TimeUnit unit, int labels)
    {
        double needed = Count / (labels * Slots(new DateStep(1, unit)));
        return new DateStep(unit == TimeUnit.Days && needed > 2.0 ? 7 * Whole(needed / 7.0) : Whole(needed), unit);
    }

    /// <summary>How many of a unit the axis has, from its first date on.</summary>
    /// <param name="unit">The unit, no finer than the axis's own.</param>
    internal int CountOf(TimeUnit unit) => unit == Unit ? Count : Marks(new DateStep(1, unit), Count - 1).Count();

    /// <summary>The steps an axis takes by itself in that step's unit, the finest first, up to that one.</summary>
    /// <param name="step">The step.</param>
    internal IEnumerable<DateStep> Finer(DateStep step)
    {
        for (int count = 1; count < step.Count; count = Unit == TimeUnit.Days && step.Unit == TimeUnit.Days && count > 1 ? (count / 7 * 7) + 7 : count + 1)
        {
            yield return step with { Count = count };
        }
    }

    /// <summary>The step a file states, held to whole units no finer than the axis's own.</summary>
    internal DateStep StepOf(double count, TimeUnit? unit) =>
        unit is { } stated && stated > Unit ? new DateStep(Whole(count), stated) : new DateStep(Whole(count), Unit);

    /// <summary>How many slots a step is long, taken over the years.</summary>
    internal double Slots(DateStep step) => step.Count * (Unit, step.Unit) switch
    {
        (TimeUnit.Days, TimeUnit.Months) => DaysAMonth,
        (TimeUnit.Days, TimeUnit.Years) => DaysAYear,
        (TimeUnit.Months, TimeUnit.Years) => 12.0,
        _ => 1.0,
    };

    private const double DaysAYear = 365.25;

    private const double DaysAMonth = DaysAYear / 12.0;

    /// <summary>The slots the axis's major marks stand before, from its first date on, and the date of each.</summary>
    /// <param name="step">The step.</param>
    /// <param name="last">The last slot a mark may stand before.</param>
    internal IEnumerable<(int Slot, double Serial)> Marks(DateStep step, int last)
    {
        // Every step goes from the mark before it: the tenth of a month is followed by the tenth of the next.
        double serial = _firstDay;
        while (IsDate(serial) && SlotOf(serial) is var slot && slot <= last)
        {
            yield return (slot, serial);
            serial = step.Unit switch
            {
                TimeUnit.Days => serial + step.Count,
                TimeUnit.Months => Shifted(serial, step.Count, _date1904),
                _ => Shifted(serial, step.Count * 12L, _date1904),
            };
        }
    }

    /// <summary>The number of the day, the month or the year a serial falls in.</summary>
    private static int Number(double serial, TimeUnit unit, bool date1904)
    {
        if (unit == TimeUnit.Days)
        {
            return (int)Math.Floor(serial);
        }

        DateTime date = Date(serial, date1904);
        return unit == TimeUnit.Months ? (date.Year * 12) + date.Month - 1 : date.Year;
    }

    /// <summary>The first day of the day, the month or the year a serial falls in.</summary>
    private static int Begin(double serial, TimeUnit unit, bool date1904)
    {
        if (unit == TimeUnit.Days)
        {
            return (int)Math.Floor(serial);
        }

        DateTime date = Date(serial, date1904);
        return (int)Serial(new DateTime(date.Year, unit == TimeUnit.Years ? 1 : date.Month, 1, 0, 0, 0, DateTimeKind.Unspecified), date1904);
    }

    /// <summary>
    /// The same day so many months on, or the last one of a month that has no such day — and from the last day of a month
    /// always the last of the other, so that 30 January, 28 February is followed by 31 March (measured).
    /// </summary>
    private static double Shifted(double serial, long months, bool date1904)
    {
        DateTime date = Date(serial, date1904);
        long number = (date.Year * 12L) + date.Month - 1 + months;
        if (number >= 10_000L * 12L)
        {
            return EndOfDates;
        }

        DateTime on = date.AddMonths((int)months);
        return Serial(date.Day == DaysIn(date) ? on.AddDays(DaysIn(on) - on.Day) : on, date1904);

        static int DaysIn(DateTime day) => DateTime.DaysInMonth(day.Year, day.Month);
    }

    /// <summary>
    /// A serial's day in the calendar. The 1900 system has a 29 February 1900, its day 60, which no calendar has: it is
    /// taken for the first of March, and the days before it are counted from a day later. Its day 0 is in January 1900 too.
    /// </summary>
    private static DateTime Date(double serial, bool date1904)
    {
        double day = Math.Floor(serial) + (date1904 ? Epoch1904 : 0);
        return Start.AddDays(Math.Min(day < 60.0 ? Math.Max(day, 1.0) + 1.0 : day, EndOfDates - 1.0));
    }

    private static double Serial(DateTime date, bool date1904)
    {
        double day = (date - Start).TotalDays;
        return (day <= 60.0 ? day - 1.0 : day) - (date1904 ? Epoch1904 : 0);
    }

    private static readonly DateTime Start = new(1899, 12, 30, 0, 0, 0, DateTimeKind.Unspecified);

    private static int Whole(double count) => (int)Math.Clamp(Math.Ceiling(count - 1e-9), 1.0, 1_000_000.0);
}

/// <summary>FS-05 §5.2: the points of a chart on a date axis, put into the order of their dates before anything else looks at them.</summary>
internal static class DateOrder
{
    /// <summary>The dates the categories state, by point, or <see langword="null"/> when they are none.</summary>
    /// <param name="series">The series on the axis, in document order: the first one with categories speaks for all.</param>
    /// <returns>The points that have a date, ascending by it, points of one date in the file's order.</returns>
    internal static IReadOnlyList<(int Idx, double Serial)>? Of(IEnumerable<ChartSeries> series)
    {
        foreach (ChartSeries one in series)
        {
            if (one.Categories is not { HasCache: true } stated)
            {
                continue;
            }

            if (!stated.IsNumeric || stated.MultiLevel)
            {
                return null;
            }

            var dates = new SortedDictionary<int, double>();
            foreach (CachePoint point in stated.Points)
            {
                if (point is { Idx: >= 0 and var idx, Number: { } serial } && DateAxis.IsDate(serial))
                {
                    dates[idx] = serial;
                }
            }

            return dates.Count == 0 ? null : [.. dates.OrderBy(static one => Math.Floor(one.Value)).Select(static one => (one.Key, one.Value))];
        }

        return null;
    }

    /// <summary>A series with everything that names a point by its index naming it by its place in the order instead.</summary>
    /// <param name="one">The series.</param>
    /// <param name="places">Each point's place; one that is not in it has no date and is no point of the axis.</param>
    internal static ChartSeries Apply(ChartSeries one, IReadOnlyDictionary<NumberKey, int> places) => one with
    {
        Categories = Apply(one.Categories, places),
        Values = Apply(one.Values, places),
        LabelRange = Apply(one.LabelRange, places),
        Points =
        [
            .. one.Points.Where(point => point.Idx is { } idx && places.ContainsKey(idx))
                .Select(point => point with { Idx = places[point.Idx!.Value] }),
        ],
        Labels = one.Labels is not { Points.Count: > 0 } labels ? one.Labels : labels with
        {
            Points =
            [
                .. labels.Points.Where(point => places.ContainsKey(point.Idx))
                    .Select(point => point with { Idx = places[point.Idx] }),
            ],
        },
    };

    private static DataRef? Apply(DataRef? data, IReadOnlyDictionary<NumberKey, int> places) => data is null ? null : data with
    {
        PtCount = places.Count,
        FirstFormat = data.FirstFormat,
        Points =
        [
            .. data.Points.Where(point => point.Idx is { } idx && places.ContainsKey(idx))
                .Select(point => point with { Idx = places[point.Idx!.Value] }),
        ],
    };
}
