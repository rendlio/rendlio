using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Every number in <see cref="LayoutConstants"/>, read back out of the FS-03 sentence that states it.
/// </summary>
/// <remarks>
/// <para>
/// Some of them are provisional under an FS-03 OPEN row and must not be tuned — how many is
/// <see cref="ProvisionalMembers"/>'s census below rather than a number in this paragraph, which was
/// stale — and that makes the
/// direction of these tests unusual and deliberate: they are not asserting that the values are
/// <em>right</em> — nobody knows that yet, which is what the OPEN rows are for — but that they are
/// the values FS-03 currently publishes. A constant nudged to make a golden IR or a rendered page
/// look better is the exact failure CONTRIBUTING.md's first hard rule forbids, and it would otherwise leave
/// no trace: the golden would agree with the nudge.
/// </para>
/// <para>
/// So each value is parsed out of the document rather than duplicated here. A change that moves a
/// number without moving FS-03's prose fails; so does an FS edit whose code has not followed; and a
/// measurement that legitimately settles a row lands as one change to both, which is what the FS asks
/// for.
/// </para>
/// </remarks>
public sealed class LayoutConstantsTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";
    private const string ConstantsSource = "src/Rendlio.Layout/LayoutConstants.cs";

    /// <summary>How many members of the class are provisional under an OPEN row.</summary>
    private const int ProvisionalMembers = 4;

    /// <summary>How many are FS-stated with no row questioning them.</summary>
    private const int SettledMembers = 9;

    /// <summary>
    /// How many were provisional and have since been read off the oracle rig. A third category and
    /// not a merge into <see cref="SettledMembers"/>, because what a later change owes them differs:
    /// an FS-stated number moves by amending FS-03, a measured one only by taking another reading.
    /// </summary>
    private const int MeasuredMembers = 4;

    /// <summary>
    /// The marker each provisional member's remarks carry, with the OPEN number it cites. Both halves
    /// are read: the count is a census of the class, and the numbers are checked against FS-03's own
    /// register, so a citation cannot dangle and cannot quietly land on a neighbouring row.
    /// </summary>
    private static readonly Regex ProvisionalMarker = new(
        @"Provisional under FS-03 OPEN-(?<number>[0-9]+), and may not be tuned",
        RegexOptions.None);

    /// <summary>
    /// The marker a member carries once its row has reported, with the row it was measured under.
    /// Deliberately not a substring of <see cref="ProvisionalMarker"/>'s phrase — that one requires
    /// the leading "Provisional under", so a measured member cannot be counted twice.
    /// </summary>
    private static readonly Regex MeasuredMarker = new(
        @"Measured under FS-03 OPEN-(?<number>[0-9]+), and may not be tuned without a further reading",
        RegexOptions.None);

    /// <summary>The marker the FS-stated members carry instead.</summary>
    private static readonly Regex SettledMarker = new(
        @"FS-stated, not provisional",
        RegexOptions.None);

    /// <summary>
    /// An <c>Open decisions</c> row of FS-03: <c>| OPEN-n | question | discovery task |</c>, struck
    /// or not. The convention on resolving a row is to keep its number in the register and strike
    /// it — <c>| ~~OPEN-51~~ **RESOLVED** (RE-1163) |</c>, the form FS-06, FS-08 and FS-10 already
    /// carry — so the strike markers and whatever names the change are admitted in the first cell.
    /// A register read without the struck rows would report a hole where a settled decision sits,
    /// and would call every citation of that row dead; FS-02's <c>CitableOpenRow</c> reads its own
    /// register the same way, and for the same reason.
    /// </summary>
    private static readonly Regex OpenRow = new(
        @"^\|\s*~{0,2}OPEN-(?<number>[0-9]+)~{0,2}[^|]*\|(?<question>[^|]*)\|(?<task>[^|]*)\|",
        RegexOptions.Multiline);

    [Fact]
    public void EPS_is_the_tolerance_FS03_states_and_states_only_once()
    {
        // §1 fixes it as part of the determinism contract and §6.3 restates it in the algorithm that
        // leans on it hardest. Both sites are read, and they have to agree: a pagination epsilon that
        // differed from the module-wide one would move page breaks for one reason in one section.
        string[] stated =
        [
            .. Regex.Matches(RepoPaths.Text(Fs03), @"EPS = (?<value>[0-9.]+) pt", RegexOptions.None)
                .Select(static match => match.Groups["value"].Value)
                .Distinct(StringComparer.Ordinal),
        ];

        stated.ShouldHaveSingleItem();
        LayoutConstants.Eps.ShouldBe(Number(stated[0]));

        // Non-vacuity: the pattern has to have found the two sites, not one lucky one.
        Regex.Count(RepoPaths.Text(Fs03), @"EPS = [0-9.]+ pt", RegexOptions.None)
            .ShouldBeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public void The_gridline_colour_and_width_are_section_7s_provisional_pair()
    {
        // §7 states both in one sentence and OPEN-5 settles both with one measurement, which is why
        // they are asserted together. §7 also names the member by its full C# spelling — "the
        // constant lives in one place (LayoutConstants.GridlineRgba)" — so the document is making a
        // claim about this code that the code can honour or break.
        string gridlines = Section(RepoPaths.Text(Fs03), "## 7. ", "## 8. ");

        Match colour = Regex.Match(
            gridlines,
            @"sRGB \((?<r>[0-9]+),(?<g>[0-9]+),(?<b>[0-9]+)\)",
            RegexOptions.None);
        colour.Success.ShouldBeTrue();

        LayoutConstants.GridlineRgba.ShouldBe(Rgba.FromRgb(
            Channel(colour, "r"),
            Channel(colour, "g"),
            Channel(colour, "b")));
        LayoutConstants.GridlineRgba.IsOpaque.ShouldBeTrue();

        Match width = Regex.Match(gridlines, @"width \*\*(?<value>[0-9.]+) pt\*\*", RegexOptions.None);
        width.Success.ShouldBeTrue();
        LayoutConstants.GridlineWidthPt.ShouldBe(Number(width.Groups["value"].Value));

        gridlines.ShouldContain(
            $"{nameof(LayoutConstants)}.{nameof(LayoutConstants.GridlineRgba)}",
            customMessage: "FS-03 §7 names the single home of the gridline colour by its C# "
                + "spelling; a rename here has to move the sentence too.");
    }

    [Fact]
    public void The_two_cell_insets_are_the_numbers_section_8_1_prints()
    {
        // FS-stated, no OPEN row — but still the two numbers every content-layout child measures
        // from, so an inner box that is 1 px narrower shifts every glyph on every page by the same
        // amount, which is the kind of error a golden IR encodes rather than catches.
        string innerBox = Section(RepoPaths.Text(Fs03), "### 8.1 ", "### 8.2 ");

        Match horizontal = Regex.Match(
            innerBox,
            @"Horizontal text insets: \*\*(?<value>[0-9.]+) pt \((?<px>[0-9]+) px\) on each side\*\*",
            RegexOptions.None);
        horizontal.Success.ShouldBeTrue();
        LayoutConstants.HorizontalTextInsetPt.ShouldBe(Number(horizontal.Groups["value"].Value));

        Match vertical = Regex.Match(
            innerBox,
            @"Vertical insets: \*\*(?<value>[0-9.]+) pt \((?<px>[0-9]+) px\)\*\*",
            RegexOptions.None);
        vertical.Success.ShouldBeTrue();
        LayoutConstants.VerticalTextInsetPt.ShouldBe(Number(vertical.Groups["value"].Value));

        // §8.1 states each inset per side and then prints the doubled figure in the formula beside
        // it. Both have to follow from the constant, or a child reading the formula and a child
        // reading the sentence lay text out in different places.
        innerBox.ShouldContain($"wIn = w − {Text(LayoutConstants.HorizontalTextInsetPt * 2)}");
        innerBox.ShouldContain($"hIn = h − {Text(LayoutConstants.VerticalTextInsetPt * 2)}");
    }

    [Fact]
    public void The_indent_unit_is_section_8_4s_multiple_of_the_space_advance()
    {
        // OPEN-2's row recorded competing hypotheses (2× space advance, 3× space advance,
        // MDW-based), and the measurement of 2026-11-28 replaced the FORM of this constant as well
        // as its value: 3 ×, and on the workbook's Normal font rather than the cell's. What follows
        // pins the multiplier, which is the half §8.4 states as a number; the face is the other half
        // and is pinned by IndentUnitsFixtureTests and by nothing here.
        Match stated = Regex.Match(
            Section(RepoPaths.Text(Fs03), "### 8.4 ", "### 8.5 "),
            @"1 indent unit = (?<value>[0-9.]+) × the advance of U\+0020",
            RegexOptions.None);

        stated.Success.ShouldBeTrue();
        LayoutConstants.IndentSpaceAdvances.ShouldBe(Number(stated.Groups["value"].Value));
    }

    [Fact]
    public void The_indent_clamp_is_the_range_section_8_4_opens_with()
    {
        // FS-stated, no OPEN row: §8.4's first sentence gives the range, and OPEN-2 is about the
        // width of one unit rather than how many a cell may state. Read as a count of units, which
        // is what the attribute stores and what the clamp is applied to before the multiplication.
        Match stated = Regex.Match(
            Section(RepoPaths.Text(Fs03), "### 8.4 ", "### 8.5 "),
            @"`alignment/@indent` \(clamp 0–(?<value>[0-9]+)\)",
            RegexOptions.None);

        stated.Success.ShouldBeTrue();
        LayoutConstants.MaxIndentUnits.ShouldBe(Integer(stated.Groups["value"].Value));
    }

    [Fact]
    public void The_auto_row_height_padding_and_quantum_come_out_of_section_3_2s_formula()
    {
        // §3.2 step 4 is one expression carrying both numbers, and OPEN-3 settles both, so they are
        // read out of the expression itself rather than out of the prose gloss beside it.
        Match formula = Regex.Match(
            Section(RepoPaths.Text(Fs03), "### 3.2 ", "### 3.3 "),
            @"RoundUpToMultipleOf\(\(contentH \+ (?<padding>[0-9.]+)\), (?<quantum>[0-9.]+)\)",
            RegexOptions.None);

        formula.Success.ShouldBeTrue();
        LayoutConstants.AutoRowHeightPaddingPt.ShouldBe(Number(formula.Groups["padding"].Value));
        LayoutConstants.AutoRowHeightQuantumPt.ShouldBe(Number(formula.Groups["quantum"].Value));
    }

    [Fact]
    public void The_shrink_to_fit_floor_and_quantum_come_out_of_section_8_7_step_3()
    {
        // Both provisional under OPEN-4, both in the same step, and the floor is stated as a size
        // rather than as a ratio — §8.7 step 2 searches a scale factor and step 3 bounds the result
        // of applying it, so a floor read as a ratio would behave differently at every font size.
        string shrink = Section(RepoPaths.Text(Fs03), "### 8.7 ", "### 8.8 ");

        Match floor = Regex.Match(shrink, @"final size ≥ (?<value>[0-9.]+) pt", RegexOptions.None);
        floor.Success.ShouldBeTrue();
        LayoutConstants.ShrinkToFitFloorPt.ShouldBe(Number(floor.Groups["value"].Value));

        // The quantum is read as a PERCENT because that is the form OPEN-4's rig run gave it: a
        // step of the cell's own size rather than a length in points, so the same rule holds at
        // 11 pt and at 72 pt. The floor is still a size, and still provisional -- the two halves of
        // this step are no longer in the same state and the regexes say so.
        Match quantum = Regex.Match(
            shrink,
            @"Quantize the final size \*\*down\*\* to (?<value>[0-9.]+) % steps",
            RegexOptions.None);
        quantum.Success.ShouldBeTrue();
        (LayoutConstants.ShrinkToFitQuantumFraction * 100.0).ShouldBe(Number(quantum.Groups["value"].Value));
    }

    [Fact]
    public void The_four_grid_metric_constants_of_section_2_3_and_2_4_are_the_numbers_it_prints()
    {
        // §2.3 step 2 is one sentence carrying three of them, and they are read out of it rather
        // than out of the worked example beside it: the example (8×7+5 = 61 → 64) would be
        // satisfied by several wrong triples, and it is the RULE that has to be encoded.
        string defaults = Section(RepoPaths.Text(Fs03), "### 2.3 ", "### 2.4 ");

        Match basis = Regex.Match(
            defaults,
            @"`base = sheetFormatPr/@baseColWidth` \(default \*\*(?<value>[0-9]+)\*\*\)",
            RegexOptions.None);
        basis.Success.ShouldBeTrue();
        LayoutConstants.DefaultBaseColumnWidthChars.ShouldBe(Integer(basis.Groups["value"].Value));

        Match padding = Regex.Match(
            defaults,
            @"`rawPx = base \* MDW \+ (?<value>[0-9]+)`",
            RegexOptions.None);
        padding.Success.ShouldBeTrue();
        LayoutConstants.ColumnPaddingPx.ShouldBe(Integer(padding.Groups["value"].Value));

        Match quantum = Regex.Match(
            defaults,
            @"`defaultPx = RoundUpToMultipleOf\(rawPx, (?<value>[0-9]+)\)`",
            RegexOptions.None);
        quantum.Success.ShouldBeTrue();
        LayoutConstants.DefaultColumnWidthQuantumPx.ShouldBe(Integer(quantum.Groups["value"].Value));

        // And the asymmetry the two branches carry, which is the thing a later tidy-up would erase:
        // §2.3 step 1 states that its path has neither the rounding nor the padding, and says the
        // asymmetry belongs to the file format. If that sentence goes, the constants above stop
        // meaning what GridMath.DefaultColumnWidthPx does with them.
        defaults.ShouldContain("**No** multiple-of-8 rounding on this path");
        defaults.ShouldContain("deliberately contains no +5 padding");

        Match clamp = Regex.Match(
            Section(RepoPaths.Text(Fs03), "### 2.4 ", "## 3. "),
            @"Clamp stored widths to \[0, (?<value>[0-9.]+)\] character units before conversion",
            RegexOptions.None);
        clamp.Success.ShouldBeTrue();
        LayoutConstants.MaxColumnWidthChars.ShouldBe(Number(clamp.Groups["value"].Value));
    }

    [Fact]
    public void The_row_height_clamp_is_the_range_section_3_1_states()
    {
        // Points, not pixels: §3.1's first bullet is emphatic that row heights are stored directly
        // in points, and this is the one length in the module that needs no conversion. A ceiling
        // read as pixels would be 409.5 px = 307.125 pt and would silently shorten every tall row.
        Match stated = Regex.Match(
            Section(RepoPaths.Text(Fs03), "### 3.1 ", "### 3.2 "),
            @"`row/@ht` \(double, clamp to \[0, (?<value>[0-9.]+)\]\)",
            RegexOptions.None);

        stated.Success.ShouldBeTrue();
        LayoutConstants.MaxRowHeightPt.ShouldBe(Number(stated.Groups["value"].Value));
    }

    [Fact]
    public void The_class_holds_seventeen_members_and_says_which_four_are_still_provisional()
    {
        // The class documents its own arithmetic ("Four of these seventeen values are provisional…"),
        // and prose that counts is prose that goes stale the moment a member is added. So the counts
        // are read off the type and off the file, and the sentence has to agree with both — which
        // also makes it impossible to add a constant here without classifying it.
        FieldInfo[] literals =
        [
            .. typeof(LayoutConstants)
                .GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(static field => field.IsLiteral),
        ];
        PropertyInfo[] properties = typeof(LayoutConstants)
            .GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        int members = literals.Length + properties.Length;
        members.ShouldBe(ProvisionalMembers + MeasuredMembers + SettledMembers);

        string source = RepoPaths.Text(ConstantsSource);
        ProvisionalMarker.Count(source).ShouldBe(ProvisionalMembers);
        MeasuredMarker.Count(source).ShouldBe(MeasuredMembers);
        SettledMarker.Count(source).ShouldBe(SettledMembers);

        source.ShouldContain("Four of these seventeen values are still provisional");
        source.ShouldContain("Four more were provisional and are now measured");
        source.ShouldContain("The other nine");
    }

    [Fact]
    public void Every_OPEN_row_the_class_cites_exists_and_FS03s_register_is_contiguous()
    {
        // A citation that dangles is a discovery task nobody can find; worse, a citation that has
        // shifted by one lands on somebody else's row and reads as deliberate. FS-03's register is
        // read as the oracle, and contiguity is what stops the next writer reusing a number.
        MatchCollection rows = OpenRow.Matches(RepoPaths.Text(Fs03));
        int[] numbers =
        [
            .. rows.Select(static row => int.Parse(row.Groups["number"].Value, CultureInfo.InvariantCulture))
                .Order(),
        ];

        numbers.ShouldBe(Enumerable.Range(1, numbers.Length));

        // Every row carries a question and a discovery task, or the OPEN mechanism is a parking lot.
        foreach (Match row in rows)
        {
            row.Groups["question"].Value.Trim().ShouldNotBeEmpty();
            row.Groups["task"].Value.Trim().ShouldNotBeEmpty();
        }

        int[] cited =
        [
            .. ProvisionalMarker.Matches(RepoPaths.Text(ConstantsSource))
                .Select(static match => int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture))
                .Distinct()
                .Order(),
        ];

        // OPEN-3 (both auto-height members), OPEN-4 (the floor) and OPEN-57 (§8.1's hinting budget)
        // are what is still open here.
        cited.ShouldBe([3, 4, 57]);
        cited.Except(numbers).ShouldBeEmpty();

        // A measured member's citation has to resolve too, and against the same register — a row
        // that reported is still a row, and FS-03 keeps it in place rather than deleting it.
        int[] measured =
        [
            .. MeasuredMarker.Matches(RepoPaths.Text(ConstantsSource))
                .Select(static match => int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture))
                .Distinct()
                .Order(),
        ];

        measured.ShouldBe([2, 4, 5]);
        measured.Except(numbers).ShouldBeEmpty();
    }

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    private static int Integer(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    private static byte Channel(Match match, string group) =>
        byte.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);

    /// <summary>A point value as FS-03 prints it — invariant, and no trailing zeros.</summary>
    private static string Text(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    private static string Section(string document, string from, string to)
    {
        int start = document.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, from);
        int end = document.IndexOf(to, start, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }
}
