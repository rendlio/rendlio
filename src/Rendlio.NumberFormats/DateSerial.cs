namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §10.2 step 1's finest displayed unit <c>u</c>, expressed as the whole number of such units
/// in a day. Step 2 rounds the value to a multiple of it before anything is decomposed, which is
/// what makes 23:59:59.6 under <c>hh:mm</c> roll to the next day instead of printing 23:59.
/// </summary>
/// <remarks>
/// <para>The count is carried factored — <c>UnitsPerDay = CoarseFactor × 10^PowerOfTen</c> — because
/// <see cref="Decimal15"/> shifts by powers of ten for free and only the small left-over factor
/// (24, 144 or 864) needs a real multiply. Nothing else reads the two parts.</para>
/// <para>Subsecond digits are the same unit seen from the other end: a section displaying n of them
/// counts 10ⁿ ticks to the second, and every field of §10.2 step 4 is then an integer division of
/// that tick count.</para>
/// </remarks>
/// <param name="CoarseFactor">The non-power-of-ten part of <see cref="UnitsPerDay"/>.</param>
/// <param name="PowerOfTen">The power-of-ten part's exponent.</param>
/// <param name="SubSecondDigits">
/// How many fractional-second digits the section displays: 0–3 (§4's <c>s.0</c> row clamps above 3).
/// </param>
internal readonly record struct DisplayUnit(int CoarseFactor, int PowerOfTen, int SubSecondDigits)
{
    /// <summary>Whole days — §10.2 step 1's date-only fallback, <c>u = 86400 s</c>.</summary>
    internal static DisplayUnit Day => new(1, 0, 0);

    /// <summary>Hours — <c>u = 3600 s</c>.</summary>
    internal static DisplayUnit Hour => new(24, 0, 0);

    /// <summary>Minutes — <c>u = 60 s</c>.</summary>
    internal static DisplayUnit Minute => new(144, 1, 0);

    /// <summary>Seconds — <c>u = 1 s</c>.</summary>
    internal static DisplayUnit Second => new(864, 2, 0);

    /// <summary>Fractional seconds — <c>u = 10⁻ⁿ s</c>.</summary>
    /// <param name="digits">n, the subsecond token's digit count.</param>
    /// <returns>The unit.</returns>
    internal static DisplayUnit SubSecond(int digits) => new(864, 2 + digits, digits);

    /// <summary>How many of this unit fit in a day.</summary>
    internal int UnitsPerDay => CoarseFactor * Pow10(PowerOfTen);

    /// <summary>How many subsecond ticks fit in a second: 10ⁿ, and 1 when none are displayed.</summary>
    internal long TicksPerSecond => Pow10(SubSecondDigits);

    /// <summary>How many subsecond ticks fit in a day.</summary>
    internal long TicksPerDay => 86_400 * TicksPerSecond;

    private static int Pow10(int exponent)
    {
        int value = 1;
        for (int step = 0; step < exponent; step++)
        {
            value *= 10;
        }

        return value;
    }
}

/// <summary>Why a serial has no calendar date (FS-02 §10.1, FS-01 §4.4).</summary>
internal enum DateSerialStatus
{
    /// <summary>The serial maps to a date the renderer can print.</summary>
    Mapped,

    /// <summary>
    /// The serial is negative under the <b>1900</b> system — §10.1 rule 1, hash fill and
    /// <see cref="NumberFormatWarnings.NegativeDateUnder1900"/>.
    /// </summary>
    /// <remarks>
    /// The 1904 system never reaches this. §10.1 rule 7 and §10.5 rule 4 both <em>render</em> a
    /// negative value there, behind a leading <c>-</c>, so both decomposers hand
    /// <see cref="DateSerial.Units(double, DisplayUnit)"/> the magnitude on that arm and this
    /// status means the 1900 system on its own — which is what lets
    /// <see cref="DateRenderer.HashFill"/> tell W2106 from W2111 without being told the system.
    /// </remarks>
    Negative,

    /// <summary>
    /// The serial is past FS-01 §4.4's 9999-12-31 bound, so that normative mapping — the one §10.1
    /// restates — returns <c>InvalidDate</c> for it. OPEN-19.
    /// </summary>
    OutOfRange,
}

/// <summary>
/// One serial, decomposed (FS-02 §10.1 and §10.2). Every field is already rounded and reduced:
/// the renderer reads them and does no arithmetic of its own.
/// </summary>
/// <param name="Status">Whether the fields below mean anything.</param>
/// <param name="Negative">
/// Whether §10.1 rule 7's leading <c>-</c> is owed — true only under the 1904 system, because the
/// 1900 system's negative values never reach a rendering at all. The fields below are then the
/// date of <c>|S|</c>, exactly as <see cref="ElapsedParts.Negative"/> leaves its counts unsigned.
/// </param>
/// <param name="Year">The proleptic-Gregorian year, 1900–9999 (1904–9999 under the 1904 system).</param>
/// <param name="Month">The month, 1–12.</param>
/// <param name="Day">
/// The day of the month, 1–31 — or <c>0</c> for §10.1 rule 2's fictitious 1900-01-00, which is the
/// one date whose day token renders a zero.
/// </param>
/// <param name="Weekday">
/// The weekday as an index into a Sunday-first <see cref="CultureSpec.DayNames"/>, taken from
/// §10.1's per-system table rather than computed from the date — serials 0 and 60 name no real day.
/// </param>
/// <param name="Hour24">The hour, 0–23. §10.4 turns it into a 12-hour hour at the token.</param>
/// <param name="Minute">The minute, 0–59.</param>
/// <param name="Second">The second, 0–59.</param>
/// <param name="SubSecond">
/// The fractional second as an integer count of 10⁻ⁿ s, where n is the section's subsecond digit
/// count; zero when the section displays none (§10.2 step 4, §10.6).
/// </param>
internal readonly record struct DateSerialParts(
    DateSerialStatus Status,
    bool Negative,
    int Year,
    int Month,
    int Day,
    int Weekday,
    int Hour24,
    int Minute,
    int Second,
    long SubSecond);

/// <summary>
/// §10.2 step 2's rounded count of the section's displayed unit, before step 3 splits it into a
/// serial and a day fraction. §10.5 rules 1–3 read the count whole — the first elapsed token
/// absorbs every unit above its own — so the two decompositions branch here rather than one
/// re-deriving the other's arithmetic.
/// </summary>
/// <param name="Status">
/// <see cref="DateSerialStatus.Mapped"/> when <paramref name="Units"/> means anything.
/// </param>
/// <param name="Units">The signed count of the section's displayed unit.</param>
internal readonly record struct UnitCount(DateSerialStatus Status, long Units);

/// <summary>
/// One value, decomposed for FS-02 §10.5. The three counts are rule 1's absorbing totals —
/// <c>floor(t × 24)</c>, <c>floor(t × 1440)</c>, <c>floor(t × 86400)</c> — and rule 2's
/// modulo-their-parent fields are those same counts reduced at the token, which is what keeps one
/// arithmetic for both rules.
/// </summary>
/// <remarks>
/// Every count is of <c>|t|</c>: rule 4 moves the sign out in front of the whole rendering, so the
/// counts never carry one and <paramref name="Negative"/> is what the renderer emits it from.
/// </remarks>
/// <param name="Status">Whether the fields below mean anything.</param>
/// <param name="Negative">
/// Whether rule 4's leading <c>-</c> is owed — true only under the 1904 system, because the 1900
/// system's negative values never reach a rendering at all.
/// </param>
/// <param name="Hours">Elapsed whole hours, <c>floor(|t| × 24)</c>.</param>
/// <param name="Minutes">Elapsed whole minutes, <c>floor(|t| × 1440)</c>.</param>
/// <param name="Seconds">Elapsed whole seconds, <c>floor(|t| × 86400)</c>.</param>
/// <param name="SubSecond">
/// The fractional second as an integer count of 10⁻ⁿ s, where n is the section's subsecond digit
/// count; zero when the section displays none (§10.2 step 4, §10.6).
/// </param>
internal readonly record struct ElapsedParts(
    DateSerialStatus Status,
    bool Negative,
    long Hours,
    long Minutes,
    long Seconds,
    long SubSecond);

/// <summary>
/// FS-02 §10.1's serial mapping and §10.2's rounding and decomposition — the single function both
/// date systems go through.
/// </summary>
/// <remarks>
/// <para><b>Integer arithmetic on the serial, and nothing else.</b> The calendar is proleptic
/// Gregorian computed from a day count; there is no <c>DateTime</c>, no <c>Calendar</c>, no time
/// zone and no clock anywhere in it, because FS-00 §3 R4 makes the rendered date a function of the
/// workbook alone. The decimal half — §10.2 step 2's round-before-decompose — runs on
/// <see cref="Decimal15"/> for the same reason §7 does: a double multiply by 86 400 would put a
/// binary rounding in front of Excel's decimal one.</para>
/// <para><b>The two systems differ in three places and agree everywhere else</b>: the epoch the day
/// count is measured from, the weekday table, and the 1900 system's leap-bug ladder. Keeping them
/// in one function is FS-02 §10.1's own shape and is what stops the 1904 half drifting while only
/// the 1900 half has fixtures.</para>
/// </remarks>
internal static class DateSerial
{
    /// <summary>
    /// The largest 1900-system serial that maps to a date: 9999-12-31 (FS-01 §4.4). Past it that
    /// normative mapping returns <c>InvalidDate</c>, and §10.1 rule 4's unbounded
    /// <c>1899-12-30 + serial</c> would otherwise run on into years no year token can print.
    /// </summary>
    internal const long MaxSerial1900 = 2_958_465;

    /// <summary>The same bound in the 1904 system, 1 462 days earlier: 9999-12-31 (FS-01 §4.4).</summary>
    internal const long MaxSerial1904 = 2_957_003;

    /// <summary>
    /// §10.1 rule 5's weekday table <c>[Sat,Sun,Mon,Tue,Wed,Thu,Fri][serial mod 7]</c>, written as
    /// indices into a Sunday-first <see cref="CultureSpec.DayNames"/>. Excel believes 1900-01-01
    /// (serial 1) was a Sunday; from serial 61 on the table coincides with the real weekday.
    /// </summary>
    private static readonly int[] Weekday1900 = [6, 0, 1, 2, 3, 4, 5];

    /// <summary>
    /// §10.1's 1904 table <c>[Fri,Sat,Sun,Mon,Tue,Wed,Thu][serial mod 7]</c>, same indexing. Serial
    /// 0 is 1904-01-01, which really was a Friday, so this one is the real weekday throughout.
    /// </summary>
    private static readonly int[] Weekday1904 = [5, 6, 0, 1, 2, 3, 4];

    /// <summary>§10.1 rule 2's epoch: <c>1899-12-31 + serial</c> for serials 1–59.</summary>
    private static readonly long Epoch1900Early = DaysFromCivil(1899, 12, 31);

    /// <summary>§10.1 rule 4's epoch: <c>1899-12-30 + serial</c> for serials past 60.</summary>
    private static readonly long Epoch1900Late = DaysFromCivil(1899, 12, 30);

    /// <summary>The 1904 system's epoch: <c>1904-01-01 + serial</c>.</summary>
    private static readonly long Epoch1904 = DaysFromCivil(1904, 1, 1);

    /// <summary>
    /// Above this many decimal places the value is rejected before §10.2's multiply rather than
    /// after.
    /// </summary>
    /// <remarks>
    /// <para><b>Two independent reasons, and the two callers lean on different ones.</b> For a date
    /// section 10⁷ is the first power of ten above <see cref="MaxSerial1900"/>, so the value is past
    /// both systems' bounds whatever the rounding does. For an elapsed section that reason does not
    /// apply at all — §10.5 rule 7 says rule 6's calendar bound is not reached from there — and what
    /// holds is the second one: the count is exact only while <c>|v| × 86 400 000</c>, the finest
    /// unit's units-per-day, stays inside <see cref="Decimal15"/>'s fifteen digits, and 10⁷ is the
    /// largest power of ten that does. That is the bound §10.5 rule 7 states, and it is the
    /// arithmetic's rather than Excel's — <b>OPEN-22</b>.</para>
    /// <para>The gate is deliberately <em>not</em> varied by unit even though a coarse unit could
    /// count further: one bound is one thing to reason about, and a unit-dependent ceiling would make
    /// the same value renderable under <c>[h]</c> and hashed under <c>[h]:mm:ss.000</c> with no FS
    /// sentence behind either.</para>
    /// </remarks>
    private const int MagnitudeLimit = 7;

    /// <summary>
    /// §10.2 in full: round at the section's finest displayed unit, split the result into a serial
    /// and a day fraction, and map the serial through §10.1.
    /// </summary>
    /// <param name="value">The cell's cached value, in days.</param>
    /// <param name="unit">The section's finest displayed unit (§10.2 step 1).</param>
    /// <param name="date1904">The workbook's date system.</param>
    /// <returns>
    /// The decomposition, or a <see cref="DateSerialParts.Status"/> saying why there is none.
    /// </returns>
    /// <remarks>
    /// <para><b>The sign is read off <paramref name="value"/> itself, ahead of step 2 — on both
    /// arms.</b> Rule 1 and rule 7 ask the same question of the serial the cell carries and part
    /// only on the answer, so neither is read off step 2's rounded count: Excel prints
    /// <c>-1/1/1904</c> for −1×10⁻⁷ under <c>m/d/yyyy</c> and hash-fills the same value under 1900,
    /// and a rounding that takes the magnitude to zero takes neither the minus nor the refusal with
    /// it. Both halves are measured — RE-34's 7×7 grid in each system,
    /// <c>docs/internal/oracle-probes/FS-01-open-4-10.md</c> §7.2. What §10.2 step 2 still ships
    /// unmeasured is its <em>non-negative</em> arm's day-level rounding, and that alone is
    /// <b>OPEN-20</b>.</para>
    /// </remarks>
    internal static DateSerialParts Decompose(double value, DisplayUnit unit, bool date1904)
    {
        // §10.1 rule 1 and rule 7 read this one bit and part on the date system: under 1904 the
        // sign comes out ahead of the whole rendering and the rest of §10 runs on |v| — §10.5 rule
        // 4's own shape, reaching date sections — while under 1900 the value renders nothing.
        bool negative = value < 0;

        // The 1900 arm hands `Units` the value as it stands, which is what keeps its magnitude
        // early-out answering rule 1 rather than rule 6 for a negative past 10⁷: rule 1's case is
        // the sign, whatever the magnitude, and W2106 is not W2111.
        UnitCount count = Units(negative && date1904 ? -value : value, unit);
        if (count.Status != DateSerialStatus.Mapped)
        {
            return new DateSerialParts { Status = count.Status };
        }

        if (negative && !date1904)
        {
            // Rule 1, asked about `v` and not about step 2's count. Measured: the 1900 control
            // hash-filled every negative it was given, −1×10⁻⁷ included, and step 2 rounds that
            // one to zero at every unit — so a rule 1 read off the rounded serial prints
            // 1900-01-00 for a value Excel refuses.
            return new DateSerialParts { Status = DateSerialStatus.Negative };
        }

        // Every negative is answered above, so the count from here down is non-negative: step 3's
        // floor is plain division and no serial reaches §10.1's ladder that rule 1 owns.
        long units = count.Units;
        long serial;
        long unitsIntoDay;
        if (negative && unit.UnitsPerDay == 1)
        {
            // Rule 7's arm, and only ever that: the 1900 half of `negative` returned above, so
            // reaching here with one means a 1904 workbook without re-reading `date1904`.
            //
            // Rule 7's serial is §10.1's own floor(|S|), not step 2's nearer day: measured, −1.5
            // prints the date of serial 1 and −0.5 the date of serial 0, where rounding to the
            // nearer day would print serials 2 and 1. A date-only section displays nothing below
            // the day for step 2's rounding to carry into, which is the reason step 2 gives for
            // existing — and nothing sub-day is read out of the parts either, so the count into
            // the day is zero rather than the remainder of a rounding this branch did not do. The
            // non-negative arm keeps step 2 as written (unmeasured, OPEN-20), so the two arms
            // differ at this one unit until that row is settled. `count` is still what bounds this
            // branch: |v| past 10⁷ answered OutOfRange above.
            serial = WholeDays(-value);
            unitsIntoDay = 0;
        }
        else
        {
            // §10.2 step 3. `floor` and `/` agree here because `units` is non-negative, which is
            // rule 1's doing: the population the two operators disagree over is exactly the one it
            // refused above.
            serial = units / unit.UnitsPerDay;
            unitsIntoDay = units - (serial * unit.UnitsPerDay);
        }

        if (serial > (date1904 ? MaxSerial1904 : MaxSerial1900))
        {
            return new DateSerialParts { Status = DateSerialStatus.OutOfRange };
        }

        // §10.2 step 4, counted in the section's subsecond ticks so every field is a division.
        long ticksPerSecond = unit.TicksPerSecond;
        long ticks = unitsIntoDay * (unit.TicksPerDay / unit.UnitsPerDay);

        (int year, int month, int day) = Civil(serial, date1904);
        return new DateSerialParts(
            DateSerialStatus.Mapped,
            negative,
            year,
            month,
            day,
            (date1904 ? Weekday1904 : Weekday1900)[(int)(serial % 7)],
            (int)(ticks / (3600 * ticksPerSecond)),
            (int)(ticks / (60 * ticksPerSecond) % 60),
            (int)(ticks / ticksPerSecond % 60),
            ticks % ticksPerSecond);
    }

    /// <summary>
    /// §10.5 rules 1 and 4: round at the section's finest displayed unit as §10.2 step 2 says, take
    /// the sign out in front, and count the whole magnitude in hours, minutes and seconds.
    /// </summary>
    /// <remarks>
    /// <para><b>§10.2 step 3's mapping through §10.1 is not run, and rule 6's bound therefore is not
    /// reached.</b> §10.5 rule 6 leaves an elapsed section with no calendar field to render, so the
    /// serial step 3 would take is a value nothing in the section can display: §10.1 rule 6 words a
    /// serial with <em>no calendar date</em> and gives as its reason a year no year token could
    /// print, and rules 1–3 print their count past that bound. What bounds it instead is
    /// <see cref="MagnitudeLimit"/>'s magnitude gate — the range §10.2 step 2's arithmetic is exact
    /// over — and past it the value is <see cref="DateSerialStatus.OutOfRange"/>, the same treatment
    /// §10.1 rule 6 gives a serial it cannot map. §10.5 rule 7 states both halves; OPEN-22 owns what
    /// Excel does.</para>
    /// <para>Rule 4's two halves are the sign: under 1900 a negative value is §10.1 rule 1's hash
    /// fill and never renders, so it is reported as <see cref="DateSerialStatus.Negative"/> here;
    /// under 1904 the magnitude renders behind a <c>-</c>.</para>
    /// </remarks>
    /// <param name="value">The cell's cached value, in days.</param>
    /// <param name="unit">The section's finest displayed unit (§10.2 step 1).</param>
    /// <param name="negatable">
    /// Rule 4's choice, as FS-02 §5 precomputes it in
    /// <see cref="FormatSection.Elapsed1904Negatable"/>: whether a negative value renders behind a
    /// <c>-</c> rather than hashing. It is the flag rather than the date system because §5 declares
    /// the flag for exactly this decision — on an elapsed section the two are the same bit, and
    /// taking the one §5 published is what keeps it from being a field nothing reads.
    /// </param>
    /// <returns>
    /// The decomposition, or a <see cref="ElapsedParts.Status"/> saying why there is none.
    /// </returns>
    internal static ElapsedParts DecomposeElapsed(double value, DisplayUnit unit, bool negatable)
    {
        // Rule 4's sign is read off `value` itself, ahead of step 2's rounding, for the reason
        // Decompose reads rule 1's and rule 7's off it: measured, −1×10⁻⁷ prints `-0:00` under
        // `[h]:mm` in a 1904 workbook and hash-fills in a 1900 one, so a count that rounds to zero
        // carries neither the minus nor the refusal away with it. Rules 1–3 then run on |t|.
        bool negative = value < 0;

        // As in Decompose: the hashing arm hands `Units` the value as it stands, so the magnitude
        // early-out still answers rule 4's 1900 half for a negative past 10⁷.
        UnitCount count = Units(negative && negatable ? -value : value, unit);
        if (count.Status != DateSerialStatus.Mapped)
        {
            return new ElapsedParts { Status = count.Status };
        }

        if (negative && !negatable)
        {
            // Rule 4's other half: a negative value under the 1900 system is §10.1 rule 1's hash
            // fill and never renders, and rule 1 is asked about `t` rather than about the count
            // step 2 made of it.
            return new ElapsedParts { Status = DateSerialStatus.Negative };
        }

        // The multiply below cannot overflow: MagnitudeLimit bounds it at |t| × TicksPerDay
        // ≤ 10⁷ × 8.64 × 10⁷.
        long magnitude = count.Units;
        long ticksPerSecond = unit.TicksPerSecond;
        long ticks = magnitude * (unit.TicksPerDay / unit.UnitsPerDay);

        return new ElapsedParts(
            DateSerialStatus.Mapped,
            negative,
            ticks / (3600 * ticksPerSecond),
            ticks / (60 * ticksPerSecond),
            ticks / ticksPerSecond,
            ticks % ticksPerSecond);
    }

    /// <summary>
    /// §10.2 step 1: the finest unit any token in the section displays, elapsed tokens included —
    /// §10.2 words one unit per <em>section</em>, and §10.5's are the same hour, minute and second
    /// fields seen from further up. Only the display decides it, which is what makes step 2's
    /// rounding visible rather than academic.
    /// </summary>
    /// <param name="tokens">The section's tokens.</param>
    /// <returns>The unit.</returns>
    internal static DisplayUnit FinestUnit(FormatToken[] tokens)
    {
        bool second = false;
        bool minute = false;
        bool hour = false;
        foreach (FormatToken token in tokens)
        {
            if (token is not DateToken field)
            {
                continue;
            }

            switch (field.Field)
            {
                case DateField.SubSecond:
                    // Nothing a date or elapsed section can display is finer, so the scan stops
                    // here — and there is no second subsecond field to reach: the compiler rejects
                    // a section carrying one (OPEN-15), which is what makes stopping at the first
                    // token the section's unit rather than one of two answers.
                    return DisplayUnit.SubSecond(field.Length);

                case DateField.Second or DateField.ElapsedSecond:
                    second = true;
                    break;

                case DateField.Minute or DateField.ElapsedMinute:
                    minute = true;
                    break;

                case DateField.Hour or DateField.ElapsedHour:
                    hour = true;
                    break;

                default:
                    break;
            }
        }

        return second ? DisplayUnit.Second
            : minute ? DisplayUnit.Minute
            : hour ? DisplayUnit.Hour
            : DisplayUnit.Day;
    }

    /// <summary>
    /// §10.2 step 2, exactly: <c>t = roundHalfAway(v × 86400 / u) × u / 86400</c>, held as the
    /// integer count of units rather than as <c>t</c> itself, so everything downstream is integer
    /// arithmetic.
    /// </summary>
    /// <param name="value">The cell's cached value, in days.</param>
    /// <param name="unit">The section's finest displayed unit (§10.2 step 1).</param>
    /// <returns>The count, or a status saying why there is none.</returns>
    private static UnitCount Units(double value, DisplayUnit unit)
    {
        if (!Decimal15.TryFromDouble(value, out Decimal15 exact))
        {
            // Not finite, so it has no decimal expansion and no place on a calendar. Nothing
            // reaches this through Format, which refuses a non-finite Number at the module
            // boundary, before any section dispatch and whatever the section kind (and FS-01
            // §4.3 keeps such a `v` from arriving there at all: Text(raw) + W1019). The branch is
            // this decomposer's own domain completeness — a value with no decimal expansion lies
            // outside every serial either system can represent — and claims nothing about Format.
            return new UnitCount(DateSerialStatus.OutOfRange, 0);
        }

        if (exact.MagnitudeExponent >= MagnitudeLimit)
        {
            return new UnitCount(
                exact.IsNegative ? DateSerialStatus.Negative : DateSerialStatus.OutOfRange,
                0);
        }

        Decimal15 scaled = exact
            .MultiplyByInteger(unit.CoarseFactor)
            .MultiplyByPowerOfTen(unit.PowerOfTen)
            .RoundToFractionDigits(0);

        // The false branch is unreachable while MagnitudeLimit holds: |v| < 10⁷ and the largest
        // unit count is 86 400 000 per day, so the product is below 10¹⁵. Answered rather than
        // asserted, because the alternative to a status here is a wrong date.
        return scaled.TryToInt64(out long units)
            ? new UnitCount(DateSerialStatus.Mapped, units)
            : new UnitCount(DateSerialStatus.OutOfRange, 0);
    }

    /// <summary>
    /// The proleptic-Gregorian date a day count names, days measured from 1970-01-01. Howard
    /// Hinnant's shift-the-year-to-March algorithm, which is exact over the whole
    /// <see cref="long"/> range and needs no leap-year special cases.
    /// </summary>
    /// <param name="days">Days since 1970-01-01.</param>
    /// <returns>The date.</returns>
    internal static (int Year, int Month, int Day) CivilFromDays(long days)
    {
        long shifted = days + 719_468;
        long era = (shifted >= 0 ? shifted : shifted - 146_096) / 146_097;
        long dayOfEra = shifted - (era * 146_097);
        long yearOfEra =
            (dayOfEra - (dayOfEra / 1460) + (dayOfEra / 36_524) - (dayOfEra / 146_096)) / 365;
        long year = yearOfEra + (era * 400);
        long dayOfYear = dayOfEra - ((365 * yearOfEra) + (yearOfEra / 4) - (yearOfEra / 100));
        long marchMonth = ((5 * dayOfYear) + 2) / 153;
        long day = dayOfYear - (((153 * marchMonth) + 2) / 5) + 1;
        long month = marchMonth < 10 ? marchMonth + 3 : marchMonth - 9;
        return ((int)(year + (month <= 2 ? 1 : 0)), (int)month, (int)day);
    }

    /// <summary>
    /// The inverse of <see cref="CivilFromDays(long)"/>: the day count of a calendar date. The
    /// three epochs §10.1 names are derived through it rather than written as constants, so the
    /// dates in the FS text are the dates in the code.
    /// </summary>
    /// <param name="year">The proleptic-Gregorian year.</param>
    /// <param name="month">The month, 1–12.</param>
    /// <param name="day">The day of the month.</param>
    /// <returns>Days since 1970-01-01.</returns>
    internal static long DaysFromCivil(int year, int month, int day)
    {
        long shiftedYear = year - (month <= 2 ? 1 : 0);
        long era = (shiftedYear >= 0 ? shiftedYear : shiftedYear - 399) / 400;
        long yearOfEra = shiftedYear - (era * 400);
        long dayOfYear = (((153 * (month > 2 ? month - 3 : month + 9)) + 2) / 5) + day - 1;
        long dayOfEra = (yearOfEra * 365) + (yearOfEra / 4) - (yearOfEra / 100) + dayOfYear;
        return (era * 146_097) + dayOfEra - 719_468;
    }

    /// <summary>§10.1's ladder: the calendar date a non-negative, in-range serial names.</summary>
    private static (int Year, int Month, int Day) Civil(long serial, bool date1904)
    {
        if (date1904)
        {
            return CivilFromDays(Epoch1904 + serial);
        }

        return serial switch
        {
            // Rule 2's day zero: year 1900, month 1, and a day token that renders `0`. It is not
            // 1899-12-31 — Excel shows it as the 0th of January — so it is named here rather than
            // reached through the epoch.
            0 => (1900, 1, 0),

            // Rule 3's fictitious 1900-02-29, the leap day 1900 never had.
            60 => (1900, 2, 29),

            // Rule 2 for 1–59 (1900-01-01 … 1900-02-28) and rule 4 past 60, where the one-day-later
            // epoch is exactly the leap bug: everything from 1900-03-01 on is the real Gregorian
            // date one behind the naive count.
            < 60 => CivilFromDays(Epoch1900Early + serial),
            _ => CivilFromDays(Epoch1900Late + serial),
        };
    }

    /// <summary>
    /// §10.1's own <c>floor(serial)</c>, for rule 7's date-only arm.
    /// </summary>
    /// <param name="magnitude">
    /// A finite, non-negative value inside <see cref="MagnitudeLimit"/>'s bound.
    /// </param>
    /// <returns>The whole days in it.</returns>
    /// <remarks>
    /// Taken on the 15-digit decimal §10.2's arithmetic runs over rather than on the double:
    /// <see cref="Math.Floor(double)"/> answers a day early for a value a hair below an integer,
    /// where Excel's own fifteen significant digits make it that integer. Reached only after
    /// <see cref="Units(double, DisplayUnit)"/> answered <see cref="DateSerialStatus.Mapped"/>, so
    /// the conversion is total here and the integer part is at most seven digits.
    /// </remarks>
    private static long WholeDays(double magnitude)
    {
        long days = 0;
        foreach (char digit in Decimal15.FromDouble(magnitude).IntegerDigits())
        {
            days = (days * 10) + (digit - '0');
        }

        return days;
    }
}
