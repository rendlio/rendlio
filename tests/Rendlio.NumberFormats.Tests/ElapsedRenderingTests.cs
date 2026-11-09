using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §10.5 and §10.6, the parts <c>spec/fixtures/NUM/{elapsed,subseconds,date1904}</c> cannot
/// reach: the rules that need a culture other than en-US, the readings §10.5 rules 5 and 7 ship
/// while OPEN-22 is owed, rule 6's rejection, and the boundaries of the arithmetic.
/// </summary>
/// <remarks>
/// §18 rows 32, 33, 34 and 36, rule 1 at each of its three units, rule 2's modulo chain, rule 3's
/// zero-pad and rule 4's two halves are asserted by those three fixtures and their shared driver,
/// so they are deliberately not repeated here — a second copy of an expectation is a second thing
/// to keep in step.
/// </remarks>
public sealed class ElapsedRenderingTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    // ---- §10.5 rules 1 and 2: one count, read at three scales ----

    /// <summary>
    /// Rule 2's fields are rule 1's counts reduced, and the reduction is what a plain token would
    /// have produced on its own: <c>[h]:mm:ss</c>, <c>[m]:ss</c> and <c>[s]</c> over one value agree
    /// on every field they share. Without this the three units could each be right alone and
    /// disagree about the same second.
    /// </summary>
    [Fact]
    public void The_three_units_of_rule_1_agree_on_the_fields_they_share()
    {
        // 1.3628125 days = 117 747 s = 32:42:27.
        const double Value = 1.3628125;

        Render("[h]:mm:ss", Value, date1904: false).Segments.ShouldBe([new OutText("32:42:27")]);
        Render("[m]:ss", Value, date1904: false).Segments.ShouldBe([new OutText("1962:27")]);
        Render("[s]", Value, date1904: false).Segments.ShouldBe([new OutText("117747")]);

        // And the same three fields through the plain spellings, which rule 5 sends to §10.2 step 4:
        // the elapsed hours modulo the day is the hour of day, so one arithmetic answers both.
        Render("hh:mm:ss", Value, date1904: false).Segments.ShouldBe([new OutText("08:42:27")]);
    }

    /// <summary>
    /// Rule 1 is the <b>first</b> elapsed token in source order, not the largest unit the section
    /// spells. Rule 2 then reduces every later one, which is the reading §10.5 rule 5 ships and
    /// OPEN-22 owns: <c>[mm]:[h]</c> counts all the minutes and reads the hours modulo the day.
    /// </summary>
    /// <param name="code">The format code.</param>
    /// <param name="expected">What rules 1 and 2 make of 1.3628125 days.</param>
    [Theory]
    [InlineData("[h]:[mm]", "32:42")]
    [InlineData("[h]:[mm]:[ss]", "32:42:27")]
    [InlineData("[mm]:[h]", "1962:8")]
    [InlineData("[s]:[mm]:[h]", "117747:42:8")]
    // A plain token before the first elapsed one is reduced too — it is not the absorbing one.
    [InlineData("h:[mm]", "8:1962")]
    public void Only_the_first_elapsed_token_absorbs(string code, string expected) =>
        Render(code, 1.3628125, date1904: false).Segments.ShouldBe([new OutText(expected)], code);

    /// <summary>
    /// Rule 3's pad is §4's run length and nothing else, so a one-letter form never pads and a
    /// two-letter one pads to two and then emits in full. Row 32 (<c>[h]:mm</c> on 1.5) and row 33
    /// (<c>[mm]:ss</c> on 0.75) are the fixture's; the boundary between padding and not is here.
    /// </summary>
    /// <param name="code">The format code.</param>
    /// <param name="value">The cached value.</param>
    /// <param name="expected">The rendering.</param>
    [Theory]
    [InlineData("[h]", 0.25, "6")]
    [InlineData("[hh]", 0.25, "06")]
    [InlineData("[hh]", 1.5, "36")]
    [InlineData("[m]", 0.001, "1")]
    [InlineData("[mm]", 0.001, "01")]
    [InlineData("[s]", 0.00001, "1")]
    [InlineData("[ss]", 0.00001, "01")]
    // Zero is the case a pad could hide: `[h]` on nothing is one digit, not none.
    [InlineData("[h]", 0, "0")]
    [InlineData("[hh]", 0, "00")]
    public void Rule_3_pads_to_the_run_length_and_no_further(
        string code,
        double value,
        string expected) =>
        Render(code, value, date1904: false).Segments.ShouldBe([new OutText(expected)], code);

    // ---- §10.5 rule 4: the sign, and the two systems ----

    /// <summary>
    /// Rule 4's 1904 half puts the minus ahead of the <b>whole</b> rendering, not in front of the
    /// first field — so a section opening with a literal still renders the minus first. That is the
    /// only reading of "emit `-` then rules 1–3 on |t|", and it is invisible in the fixture, whose
    /// codes all open with their elapsed token.
    /// </summary>
    [Fact]
    public void The_1904_minus_is_emitted_ahead_of_the_whole_rendering()
    {
        Render("\"T\"[h]:mm", -1.5, date1904: true).Segments.ShouldBe([new OutText("-T36:00")]);

        // And the magnitude behind it is |t|, so it matches the positive value exactly.
        Render("\"T\"[h]:mm", 1.5, date1904: true).Segments.ShouldBe([new OutText("T36:00")]);
    }

    /// <summary>
    /// A fill or a skip breaks the run in an elapsed section as it does anywhere else, and the minus
    /// belongs to the run before them rather than to the section as a whole.
    /// </summary>
    [Fact]
    public void A_fill_or_a_skip_breaks_the_run_around_the_sign() =>
        Render("[h]*-_)mm", -1.5, date1904: true).Segments.ShouldBe(
        [
            new OutText("-36"),
            new OutFill('-'),
            new OutSkip(')'),
            new OutText("00"),
        ]);

    /// <summary>
    /// Rule 4's 1900 half is §10.1 rule 1: hash fill, W2106, hash-eligible, class Date — the same
    /// report the date renderer makes, because it is the same decision. The value carries no
    /// argument, because W2106's published template has no hole.
    /// </summary>
    [Fact]
    public void A_negative_elapsed_value_under_1900_hashes_with_W2106()
    {
        FormatResult result = Render("[h]:mm", -1.5, date1904: false);

        result.Segments.ShouldBe([new OutFill('#')]);
        result.Class.ShouldBe(ValueClass.Date);
        result.NumericHashEligible.ShouldBeTrue();
        FormatDiagnostic diagnostic = result.Diagnostics.ShouldHaveSingleItem();
        diagnostic.Code.ShouldBe(NumberFormatWarnings.NegativeDateUnder1900);
        diagnostic.Kind.ShouldBe(DiagnosticKind.NegativeDateUnder1900);
        diagnostic.Status.ShouldBeNull();
        diagnostic.MessageArgs.ShouldBeEmpty();
    }

    /// <summary>
    /// The hash fill carries the section's colour here too — §14's override covers the whole cell
    /// text, the <c>#</c> fill included.
    /// </summary>
    [Fact]
    public void The_hash_fill_keeps_the_sections_colour() =>
        Render("[Red][h]:mm", -1.5, date1904: false).ColorOverride.ShouldBe(0xFF0000FFu);

    /// <summary>
    /// Rule 4's sign is the <b>value</b>'s and not §10.2 step 2's rounded count: a magnitude that
    /// rounds away to zero still prints the minus. Measured — RE-34 read <c>-0:00</c> back out of
    /// Excel for −1×10⁻⁷ under <c>[h]:mm</c> in a 1904 workbook
    /// (<c>docs/internal/oracle-probes/FS-01-open-4-10.md</c> §7.2).
    /// </summary>
    /// <remarks>
    /// The 1900 rows are the same reading reaching the other arm: rule 4's hashing half is read off
    /// <c>v</c> too, so −0.0003 hashes where a rule read off the rounded count would render
    /// <c>0:00</c>. Both halves are asserted rather than one skipped — the pair is the whole
    /// statement that step 2's count decides the magnitude and never the sign.
    /// </remarks>
    [Fact]
    public void The_sign_is_read_off_the_value_and_not_the_rounded_count()
    {
        // −0.0004 days is −34.56 s, which rounds to −1 minute; −0.0003 is −25.92 s and rounds to
        // none at all. Under 1904 both carry the sign, and only the magnitude differs.
        Render("[h]:mm", -0.0004, date1904: true).Segments.ShouldBe([new OutText("-0:01")]);
        Render("[h]:mm", -0.0003, date1904: true).Segments.ShouldBe([new OutText("-0:00")]);
        Render("[h]:mm", -1e-7, date1904: true).Segments.ShouldBe([new OutText("-0:00")]);

        // And a zero is not a negative zero: the sign is `v < 0`, which −0.0 is not.
        Render("[h]:mm", 0, date1904: true).Segments.ShouldBe([new OutText("0:00")]);
        Render("[h]:mm", -0.0, date1904: true).Segments.ShouldBe([new OutText("0:00")]);

        // Under 1900 the rounding is just as powerless: the count either side of the minute makes
        // no difference, because rule 4's other half asks the same question of `v`.
        Render("[h]:mm", -0.0004, date1904: false).Segments.ShouldBe([new OutFill('#')]);
        Render("[h]:mm", -0.0003, date1904: false).Segments.ShouldBe([new OutFill('#')]);

        // And the negative zero from that side too: it renders, so the gate really is `v < 0`.
        Render("[h]:mm", -0.0, date1904: false).Segments.ShouldBe([new OutText("0:00")]);
    }

    /// <summary>
    /// §6 step 2 decides which value an elapsed section is <em>applied</em> to, and rule 4 reads that
    /// value rather than the cell's. Under a two-or-three-section code step 2.2 hands the negative
    /// branch <c>|v|</c> and requires the section to supply its own sign — "no auto minus" — so rule
    /// 4 must not fire there at all: <c>[h]:mm;[Red]-[h]:mm</c> is the ordinary way to spell a
    /// negative duration, and it has to print once under 1900, where a one-section code hashes.
    /// </summary>
    /// <remarks>
    /// The 1904 row is the one that shows why this is not merely a missing render: rule 4's minus and
    /// the section's own literal would both fire, printing the sign twice — the double-count step
    /// 2.2's clause exists to prevent. §18 row 36 and the three fixtures are all one-section codes,
    /// where §6's value and the cell's are the same number, so nothing there can see this.
    /// </remarks>
    /// <param name="code">A multi-section code whose negative branch is an elapsed section.</param>
    /// <param name="date1904">The date system.</param>
    /// <param name="expected">What §6 step 2.2 plus §10.5 rules 1–3 render.</param>
    [Theory]
    [InlineData("[h]:mm;[h]:mm", false, "36:00")]
    [InlineData("[h]:mm;[h]:mm", true, "36:00")]
    [InlineData("[h]:mm;-[h]:mm", false, "-36:00")]
    [InlineData("[h]:mm;\"minus \"[h]:mm", true, "minus 36:00")]
    [InlineData("[h]:mm;[h]:mm;[h]:mm", false, "36:00")]
    [InlineData("[h]:mm:ss;[h]:mm:ss", false, "36:00:00")]
    public void An_elapsed_section_renders_the_value_S6_applied_it_to(
        string code,
        bool date1904,
        string expected)
    {
        FormatResult result = Render(code, -1.5, date1904);

        result.Segments.ShouldBe([new OutText(expected)], code);

        // And silently: rule 4 never ran, so there is no W2106 to report.
        result.Diagnostics.ShouldBeEmpty(code);
    }

    /// <summary>
    /// The same rule with the colour §6 carries out of the selected section, on the spelling the
    /// review named: <c>[h]:mm;[Red]-[h]:mm</c>. Separate from the theory above because the
    /// assertion is the override rather than the digits.
    /// </summary>
    [Fact]
    public void The_negative_branch_of_an_elapsed_code_keeps_its_own_colour_and_sign()
    {
        FormatResult result = Render("[h]:mm;[Red]-[h]:mm", -1.5, date1904: false);

        result.Segments.ShouldBe([new OutText("-36:00")]);
        result.ColorOverride.ShouldBe(0xFF0000FFu);
        result.Diagnostics.ShouldBeEmpty();
    }

    /// <summary>
    /// The control that keeps the theory above from passing for the wrong reason: a <b>one</b>-section
    /// code is §6 step 2.1, which hands the section the value as it stands, so rule 4 does fire and
    /// the 1900 half still hashes. Both readings agree on every positive value, and this is where
    /// they part.
    /// </summary>
    [Fact]
    public void A_one_section_elapsed_code_still_takes_rule_4()
    {
        Render("[h]:mm", -1.5, date1904: false).Diagnostics.ShouldHaveSingleItem()
            .Code.ShouldBe(NumberFormatWarnings.NegativeDateUnder1900);
        Render("[h]:mm", -1.5, date1904: true).Segments.ShouldBe([new OutText("-36:00")]);
    }

    /// <summary>
    /// §10.5 rule 4's 1904 arm, replayed cell by cell against the grid RE-34 read out of licensed
    /// Excel — <c>docs/internal/oracle-probes/FS-01-open-4-10.md</c> §7.2, at build
    /// 16.0.20326.20100. Rule 4 now calls both its arms Excel-verified and transcribes three of
    /// these strings into the FS; a transcription nothing runs is a claim, so all twenty-one
    /// elapsed cells of that grid are here, together with the 1900 control that makes the asymmetry
    /// observed rather than assumed.
    /// </summary>
    /// <remarks>
    /// The <c>0</c> row is the grid's own control and carries no sign, which is what says the minus
    /// is the value's and not the section's.
    /// </remarks>
    /// <param name="code">An elapsed code from the grid.</param>
    /// <param name="value">The cached value.</param>
    /// <param name="expected">What Excel printed for it under 1904.</param>
    [Theory]
    [InlineData("[h]:mm", -0.5, "-12:00")]
    [InlineData("[h]:mm", -1d, "-24:00")]
    [InlineData("[h]:mm", -1.5, "-36:00")]
    [InlineData("[h]:mm", -2.25, "-54:00")]
    [InlineData("[h]:mm", -1e-7, "-0:00")]
    [InlineData("[h]:mm", -36d, "-864:00")]
    [InlineData("[h]:mm", 0d, "0:00")]
    [InlineData("[h]:mm:ss", -0.5, "-12:00:00")]
    [InlineData("[h]:mm:ss", -1d, "-24:00:00")]
    [InlineData("[h]:mm:ss", -1.5, "-36:00:00")]
    [InlineData("[h]:mm:ss", -2.25, "-54:00:00")]
    [InlineData("[h]:mm:ss", -1e-7, "-0:00:00")]
    [InlineData("[h]:mm:ss", -36d, "-864:00:00")]
    [InlineData("[h]:mm:ss", 0d, "0:00:00")]
    [InlineData("[mm]:ss", -0.5, "-720:00")]
    [InlineData("[mm]:ss", -1d, "-1440:00")]
    [InlineData("[mm]:ss", -1.5, "-2160:00")]
    [InlineData("[mm]:ss", -2.25, "-3240:00")]
    [InlineData("[mm]:ss", -1e-7, "-00:00")]
    [InlineData("[mm]:ss", -36d, "-51840:00")]
    [InlineData("[mm]:ss", 0d, "00:00")]
    public void Rule_4_renders_the_1904_grid_the_way_Excel_printed_it(
        string code,
        double value,
        string expected)
    {
        FormatResult result = Render(code, value, date1904: true);

        result.Segments.ShouldBe([new OutText(expected)], code);
        result.Class.ShouldBe(ValueClass.Date, code);

        // Rule 4's 1904 arm is a rendering and not a deviation, so nothing is reported for it.
        result.Diagnostics.ShouldBeEmpty(code);

        // The 1900 column of the same grid: every negative hashes, under every elapsed code —
        // −1×10⁻⁷ included, which is the row that says rule 4's hashing half is read off `v` and
        // not off the count §10.2 step 2 made of it.
        FormatResult under1900 = Render(code, value, date1904: false);
        if (value < 0)
        {
            under1900.Segments.ShouldBe([new OutFill('#')], code);
            under1900.Diagnostics.ShouldHaveSingleItem().Code
                .ShouldBe(NumberFormatWarnings.NegativeDateUnder1900, code);
        }
    }

    /// <summary>
    /// §10.5 rule 4's hashing half has the same <b>subject</b> as its rendering one — <c>v</c>, and
    /// not the count §10.2 step 2 made of it. The −1×10⁻⁷ rows count <b>zero</b> units at the
    /// section's displayed unit, so a rule read off that count renders <c>0:00</c> for them; read
    /// off <c>v</c> they hash, which is what Excel did — the 1900 column of RE-34's grid
    /// hash-filled −1×10⁻⁷ under every elapsed code it carried
    /// (<c>docs/internal/oracle-probes/FS-01-open-4-10.md</c> §7.2).
    /// </summary>
    /// <remarks>
    /// <para>The <c>-0.4</c> row is the control that makes the claim the <em>subject</em> rather
    /// than a special case for small magnitudes: no elapsed code displays a unit as coarse as the
    /// day, so 0.4 days is 576 whole minutes and the count is nowhere near zero — yet the 1900
    /// answer is the same hash fill and the 1904 one a real duration. The count therefore decides
    /// the magnitude and never the sign, in both directions.</para>
    /// <para>One reading, reaching two renderers: the date side of it is
    /// <c>DateRenderingTests.Rule_1_is_read_off_the_value_and_not_off_step_2s_count</c>, where
    /// <c>-0.4</c> is the value that rounds away because a date-only code's unit <em>is</em> the
    /// day. <b>FS-02 OPEN-20</b> — narrowed to §10.2 step 2's non-negative arm — no longer owns
    /// either.</para>
    /// </remarks>
    /// <param name="code">An elapsed code from the grid.</param>
    /// <param name="value">A negative value, one rounding to no units and one to many.</param>
    /// <param name="renders1904">What rule 4's rendering half prints for the same value.</param>
    [Theory]
    [InlineData("[h]:mm", -1e-7, "-0:00")]
    [InlineData("[h]:mm:ss", -1e-7, "-0:00:00")]
    [InlineData("[mm]:ss", -1e-7, "-00:00")]
    [InlineData("[h]:mm", -0.4, "-9:36")]
    [InlineData("[mm]:ss", -0.4, "-576:00")]
    public void Rule_4s_1900_arm_reads_its_sign_off_the_value(
        string code,
        double value,
        string renders1904)
    {
        FormatResult result = Render(code, value, date1904: false);

        result.Segments.ShouldBe([new OutFill('#')], code);
        result.Class.ShouldBe(ValueClass.Date, code);
        result.NumericHashEligible.ShouldBeTrue(code);
        result.Diagnostics.ShouldHaveSingleItem().Code
            .ShouldBe(NumberFormatWarnings.NegativeDateUnder1900, code);

        // The 1904 arm of the same value is measured and reproduces, which is what says the
        // subject is `v` on both arms rather than something about tiny magnitudes.
        Render(code, value, date1904: true).Segments.ShouldBe([new OutText(renders1904)], code);
    }

    /// <summary>
    /// The <b>zero row</b> of the same 1900 grid, which is the only row of it that renders — and
    /// therefore the control that says rule 4's hashing half is gated on the sign rather than on a
    /// small magnitude. Excel printed these three
    /// (<c>docs/internal/oracle-probes/FS-01-open-4-10.md</c> §7.2, the 1900 table's `0` row).
    /// </summary>
    /// <remarks>
    /// The date half of the same row is
    /// <c>DateRenderingTests.The_1900_grids_zero_row_renders_under_every_date_code</c>. The theory
    /// above and <c>Rule_4_renders_the_1904_grid_the_way_Excel_printed_it</c> assert the grid's six
    /// negative rows in both systems and skip this one behind their <c>value &lt; 0</c> guard, so
    /// without this the 1900 column's only rendering cells would be unpinned.
    /// </remarks>
    /// <param name="code">An elapsed code from the grid.</param>
    /// <param name="expected">What Excel printed for zero under it in a 1900 workbook.</param>
    [Theory]
    [InlineData("[h]:mm", "0:00")]
    [InlineData("[h]:mm:ss", "0:00:00")]
    [InlineData("[mm]:ss", "00:00")]
    public void The_1900_grids_zero_row_renders_under_every_elapsed_code(
        string code,
        string expected)
    {
        FormatResult result = Render(code, 0d, date1904: false);

        result.Segments.ShouldBe([new OutText(expected)], code);
        result.Diagnostics.ShouldBeEmpty(code);

        // Negative zero is the same cell: `-0.0 < 0` is false, so nothing about it reaches rule 4.
        Render(code, -0.0, date1904: false).Segments.ShouldBe([new OutText(expected)], code);
    }

    // ---- §10.5 rule 7: what bounds an elapsed section ----

    /// <summary>
    /// Rule 7, both halves. §10.1 rule 6's 9999-12-31 bound is not reached from an elapsed section,
    /// because rule 6 words a serial with no <em>calendar date</em> and rule 6's rejection leaves an
    /// elapsed section with no calendar field to want one — so a serial the date renderer hashes
    /// renders here. What bounds it instead is a magnitude: <c>|v| &lt; 10⁷</c>, the range §10.2 step
    /// 2's arithmetic is exact over, which is why the edge below sits four orders of magnitude above
    /// the calendar one and is a bound of this module rather than of Excel (OPEN-22).
    /// </summary>
    /// <remarks>
    /// The two neighbouring values are the point: without them "past rule 6's bound it prints" and
    /// "past 10⁷ it hashes" are two claims with an unpinned gap between them, and rule 7's sentence
    /// would be checkable only against prose.
    /// </remarks>
    [Fact]
    public void Rule_7_bounds_an_elapsed_section_by_magnitude_not_by_the_calendar()
    {
        const double PastTheCalendar = 3_000_000;

        // The date section's answer, for contrast: past FS-01 §4.4's bound there is no date.
        Render("yyyy-mm-dd", PastTheCalendar, date1904: false).Segments
            .ShouldBe([new OutFill('#')]);

        Render("[h]", PastTheCalendar, date1904: false).Segments
            .ShouldBe([new OutText("72000000")]);
        Render("[h]", DateSerial.MaxSerial1900 + 1, date1904: false).Segments
            .ShouldBe([new OutText("71003184")]);

        // The magnitude edge itself, either side of 10⁷ days. 9 999 999 × 24 hours is not a number
        // the arithmetic struggles with — it is nine digits — so what stops the next one is the
        // exactness of `|v| × 86 400 000` at the finest unit, not this section's own width.
        Render("[h]", 9_999_999, date1904: false).Segments.ShouldBe([new OutText("239999976")]);

        FormatResult past = Render("[h]", 10_000_000, date1904: false);

        past.Segments.ShouldBe([new OutFill('#')]);
        past.Diagnostics.ShouldHaveSingleItem().Code
            .ShouldBe(NumberFormatWarnings.DateSerialOutOfRange);
    }

    /// <summary>
    /// What rule 7 does leave: a value §10.2 step 2's arithmetic cannot count at all is the hash
    /// fill and W2111 §10.1 rule 6 gives a serial it cannot map. Under 1900 a negative one is still
    /// rule 4's W2106, because rule 4 words the sign before anything else does.
    /// </summary>
    /// <param name="value">A value with no unit count.</param>
    /// <param name="date1904">The date system.</param>
    /// <param name="code">The W21xx code the value must report.</param>
    [Theory]
    [InlineData(1e15, false, "W2111")]
    [InlineData(1e15, true, "W2111")]
    [InlineData(-1e15, true, "W2111")]
    [InlineData(-1e15, false, "W2106")]
    public void A_value_with_no_unit_count_hashes(double value, bool date1904, string code)
    {
        FormatResult result = Render("[h]:mm", value, date1904);

        result.Segments.ShouldBe([new OutFill('#')]);
        result.Diagnostics.ShouldHaveSingleItem().Code.ShouldBe(code);
    }

    /// <summary>
    /// A non-finite value has no decimal expansion, so it has no unit count and no sign to read
    /// either: <see cref="DateSerial.DecomposeElapsed"/> answers
    /// <see cref="DateSerialStatus.OutOfRange"/> for −∞ as well as for +∞ and NaN, on <em>both</em>
    /// arms of rule 4. This is <c>DateRenderingTests.A_non_finite_value_has_no_serial</c>'s claim
    /// reaching the other decomposer, and it is what makes rule 4's gate on <c>v</c> deliberately
    /// the <b>second</b> question this function asks rather than the first.
    /// </summary>
    /// <remarks>
    /// Asked of the decomposer rather than through <c>Format</c>, which never gets this far: the
    /// engine refuses a non-finite Number at its own boundary, section-kind-independently, and
    /// FS-01 §4.3 keeps one from arriving there at all (W1019). Since RE-864 the gate is
    /// <c>v &lt; 0</c> rather than a test of step 2's count, and −∞ satisfies it — so a gate hoisted
    /// ahead of the decimal conversion would report W2106 for a value with no serial, and nothing
    /// else in this assembly would have moved.
    /// </remarks>
    /// <param name="value">A value with no decimal expansion.</param>
    /// <param name="negatable">Rule 4's flag — §5's <c>Elapsed1904Negatable</c>, i.e. the system.</param>
    [Theory]
    [InlineData(double.NaN, false)]
    [InlineData(double.NaN, true)]
    [InlineData(double.PositiveInfinity, false)]
    [InlineData(double.PositiveInfinity, true)]
    [InlineData(double.NegativeInfinity, false)]
    [InlineData(double.NegativeInfinity, true)]
    public void A_non_finite_value_has_no_elapsed_count(double value, bool negatable) =>
        DateSerial.DecomposeElapsed(value, DisplayUnit.Minute, negatable).Status
            .ShouldBe(DateSerialStatus.OutOfRange);

    // ---- §10.6, and the tokens rule 5 sends to §10.2 step 4 ----

    /// <summary>
    /// §10.6: the subsecond field emits the section culture's decimal separator, not a literal dot.
    /// The fixture is en-US and cannot see which one comes out, so that half is pinned here — on an
    /// elapsed section, where the seconds beside it are a count rather than a field of a clock.
    /// </summary>
    [Fact]
    public void A_subsecond_field_emits_the_section_cultures_separator()
    {
        Render("[ss].00", 0.75001, date1904: false).Segments
            .ShouldBe([new OutText("64800.86")]);

        RenderIn(Comma(), "[ss].00", 0.75001).Segments.ShouldBe([new OutText("64800,86")]);
    }

    /// <summary>
    /// §10.6's other half: with a subsecond token present the seconds do not round to an integer.
    /// 2.7 s prints <c>2.7</c>; a renderer rounding the seconds would print <c>3.7</c>, a whole
    /// second out, and one rounding them and then re-deriving the fraction would print <c>3.0</c>.
    /// </summary>
    /// <param name="code">The format code.</param>
    /// <param name="expected">The rendering of 2.7 s.</param>
    [Theory]
    [InlineData("[ss].0", "02.7")]
    [InlineData("hh:mm:ss.0", "00:00:02.7")]
    // The clamp end-to-end: §4 clamps a run longer than three to three (W2107) and the rendering
    // emits exactly three digits of the value it rounded at 10⁻³ s.
    [InlineData("hh:mm:ss.0000", "00:00:02.700")]
    [InlineData("[ss].0000", "02.700")]
    public void The_seconds_do_not_round_when_a_subsecond_field_is_present(
        string code,
        string expected) =>
        Render(code, 0.00003125, date1904: false).Segments
            .ShouldBe([new OutText(expected)], code);

    /// <summary>
    /// The W2107 the two clamped codes above must carry, so the rendering and the report are pinned
    /// together rather than the digits alone.
    /// </summary>
    /// <param name="code">A code spelling more than three subsecond digits.</param>
    [Theory]
    [InlineData("hh:mm:ss.0000")]
    [InlineData("[ss].0000")]
    public void A_clamped_subsecond_run_reports_W2107(string code)
    {
        CompiledFormat compiled = Compile(code, CultureSpec.EnUs, date1904: false);

        FormatDiagnostic diagnostic = compiled.Diagnostics.ShouldHaveSingleItem();
        diagnostic.Code.ShouldBe(NumberFormatWarnings.SubSecondClamped, code);
        diagnostic.Kind.ShouldBe(DiagnosticKind.SubSecondPrecisionClamped, code);
        diagnostic.Status.ShouldBeNull(code);
    }

    /// <summary>
    /// Rule 5's designator reading, which OPEN-22 owns: §10.4's <c>h12</c> is defined on <c>h24</c>
    /// and rule 1's absorbing count is not it, so an elapsed token is never 12-hour switched while
    /// the designator and a plain hour token beside it are. Nothing is lost either way — both
    /// numbers are the value — so there is no W-code to emit and none is.
    /// </summary>
    [Fact]
    public void An_elapsed_token_is_never_twelve_hour_switched()
    {
        // 1.75 days = 42 h elapsed, and 18:00 on the day.
        Render("[h]:mm AM/PM", 1.75, date1904: false).Segments
            .ShouldBe([new OutText("42:00 PM")]);
        Render("[h]:mm A/P", 1.75, date1904: false).Segments
            .ShouldBe([new OutText("42:00 P")]);

        // The plain hour beside it does switch, which is what makes the sentence above a difference
        // between the two spellings rather than a claim that §10.4 never runs here.
        Render("[h] h:mm AM/PM", 1.75, date1904: false).Segments
            .ShouldBe([new OutText("42 6:00 PM")]);
        Render("[h] h:mm", 1.75, date1904: false).Segments
            .ShouldBe([new OutText("42 18:00")]);
    }

    /// <summary>
    /// A <c>%</c> in an elapsed section emits its literal and scales nothing, for the reason it
    /// scales nothing in a date section: §10.2 step 2's formula reads <c>v</c>, and §4 puts the
    /// <c>%</c> at its position.
    /// </summary>
    [Fact]
    public void A_percent_in_an_elapsed_section_emits_its_literal_and_scales_nothing()
    {
        Compile("[h]%", CultureSpec.EnUs, date1904: false).Sections[0].Kind
            .ShouldBe(SectionKind.Elapsed);

        Render("[h]%", 1.5, date1904: false).Segments.ShouldBe([new OutText("36%")]);
    }

    // ---- §10.5 rule 6: the calendar fields an elapsed section may not carry ----

    /// <summary>
    /// Rule 6: a year, month, day-of-month or weekday token in an elapsed section is W2101 →
    /// General. Rule 1's first elapsed token has already counted those days into its own unit, so
    /// rendering the field too would show the same days twice with no W21xx code able to report it —
    /// the shape OPEN-15's rejections have, and OPEN-22 carries the probe.
    /// </summary>
    /// <param name="code">A code carrying both an elapsed token and a calendar field.</param>
    [Theory]
    [InlineData("[h] yyyy")]
    [InlineData("[h] yy")]
    [InlineData("[h] d")]
    [InlineData("[h] dd")]
    [InlineData("[h] ddd")]
    [InlineData("[h] dddd")]
    [InlineData("[h] mmm")]
    [InlineData("[h] mmmm")]
    [InlineData("[h] mmmmm")]
    // §10.3 makes this `mm` a month: the nearest field before it is a seconds token, not an hour,
    // and there is none after it. So the rejection reads the field §10.3 decided, not the spelling.
    [InlineData("[s]:mm")]
    [InlineData("yyyy [h]")]
    public void Rule_6_rejects_a_calendar_field_in_an_elapsed_section(string code)
    {
        CompiledFormat compiled = Compile(code, CultureSpec.EnUs, date1904: false);

        compiled.Sections[0].Kind.ShouldBe(SectionKind.General, code);
        compiled.Diagnostics.ShouldHaveSingleItem().Code
            .ShouldBe(NumberFormatWarnings.InvalidFormatCode, code);
    }

    /// <summary>
    /// The shapes rule 6 must not reach. The hour, minute, second and subsecond fields are the units
    /// rules 2 and 5 render, an <c>m</c> beside an elapsed hour is minutes and not a month (§10.3),
    /// a date section keeps every calendar field it ever had, and the fourth section of four is Text
    /// however it is spelled (§3's count table).
    /// </summary>
    /// <param name="code">A code rule 6 may not reject.</param>
    [Theory]
    [InlineData("[h]:mm:ss")]
    [InlineData("[h]:mm:ss.0")]
    [InlineData("[mm]:ss")]
    [InlineData("h:mm [h]")]
    [InlineData("[h]:mm AM/PM")]
    [InlineData("yyyy-mm-dd hh:mm:ss")]
    [InlineData("0;0;0;[h] yyyy")]
    public void Rule_6_reaches_neither_a_time_field_nor_a_date_section_nor_the_text_section(
        string code) =>
        Compile(code, CultureSpec.EnUs, date1904: false).Diagnostics.ShouldBeEmpty(code);

    /// <summary>
    /// And what rule 6 buys: <see cref="ElapsedRenderer"/> is total over the token stream a
    /// compiled elapsed section can hold. The sweep compiles every date field beside an elapsed
    /// token and asserts each code either renders or is rejected — never throws — because a token
    /// the renderer cannot switch over is the failure rule 6 exists to prevent.
    /// </summary>
    [Fact]
    public void Every_date_field_beside_an_elapsed_token_either_renders_or_is_rejected()
    {
        int rendered = 0;
        int rejected = 0;
        foreach (string field in Fields)
        {
            foreach (string code in new[] { "[h] " + field, field + " [h]", "[s]:" + field })
            {
                CompiledFormat compiled = Compile(code, CultureSpec.EnUs, date1904: false);
                FormatResult result = new NumberFormatEngine()
                    .Format(CellValue.ForNumber(1.5), compiled);

                if (compiled.Sections[0].Kind == SectionKind.General)
                {
                    compiled.Diagnostics.ShouldHaveSingleItem().Code
                        .ShouldBe(NumberFormatWarnings.InvalidFormatCode, code);
                    rejected++;
                    continue;
                }

                compiled.Sections[0].Kind.ShouldBe(SectionKind.Elapsed, code);
                result.Segments.ShouldNotBeEmpty(code);
                rendered++;
            }
        }

        // A sweep that only rejected, or only rendered, would say nothing about the split.
        rendered.ShouldBeGreaterThan(0);
        rejected.ShouldBeGreaterThan(0);
    }

    // ---- the seam: §10.2 step 1 is one function for both renderers ----

    /// <summary>
    /// §10.2 step 1 words one displayed unit per <b>section</b>, and §10.5's tokens are the same
    /// hour, minute and second fields seen from further up — so an elapsed token sets the unit
    /// exactly as its plain spelling would. Rounding is what makes that observable: the same value
    /// rounds to a different place under each code.
    /// </summary>
    /// <param name="code">The format code.</param>
    /// <param name="expected">What 1900-01-01 23:59:59.6 renders as.</param>
    [Theory]
    [InlineData("[ss].0", "172799.6")]
    [InlineData("[ss]", "172800")]
    [InlineData("[mm]", "2880")]
    [InlineData("[h]", "48")]
    // A bracketed token and a plain one of the same unit choose the same unit, so the pair below
    // rounds at the minute and the pair above it at the second.
    [InlineData("[h]:mm", "48:00")]
    [InlineData("[h]:mm:ss", "48:00:00")]
    public void The_displayed_unit_is_the_finest_the_section_shows_bracketed_or_not(
        string code,
        string expected)
    {
        // Serial 1 (1900-01-01) plus 86 399.6 / 86 400 of a day, to the fifteen digits decimal15
        // keeps — the same value §10.2 step 2's own example uses.
        const double Value = 1.99999537037037;

        Render(code, Value, date1904: false).Segments.ShouldBe([new OutText(expected)], code);
    }

    private static CompiledFormat Compile(string code, CultureSpec culture, bool date1904) =>
        new NumberFormatEngine().Compile(code, culture, date1904, Palette);

    private static FormatResult Render(string code, double value, bool date1904) =>
        RenderIn(CultureSpec.EnUs, code, value, date1904);

    private static FormatResult RenderIn(
        CultureSpec culture,
        string code,
        double value,
        bool date1904 = false)
    {
        var engine = new NumberFormatEngine();
        return engine.Format(
            CellValue.ForNumber(value),
            engine.Compile(code, culture, date1904, Palette));
    }

    /// <summary>
    /// en-US with a comma decimal separator. A fresh engine per render keeps the §5 memo out of it:
    /// the tag is still <c>en-US</c>, so a shared engine would hand back the other spec's program.
    /// </summary>
    private static CultureSpec Comma() => CultureSpec.EnUs with { DecimalSep = "," };

    /// <summary>
    /// Every date-field spelling §4's table admits outside the bracket forms, one per row of it, so
    /// the sweep above covers the whole vocabulary rather than the fields somebody remembered.
    /// </summary>
    private static IReadOnlyList<string> Fields =>
    [
        "y", "yy", "yyy", "yyyy",
        "m", "mm", "mmm", "mmmm", "mmmmm", "mmmmmm",
        "d", "dd", "ddd", "dddd", "ddddd",
        "h", "hh", "hhh",
        "s", "ss", "sss", "ss.0", "ss.000",
        "AM/PM", "am/pm", "A/P", "a/p",
    ];
}
