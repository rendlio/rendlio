using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Every constant in <see cref="CfIconBox"/>, read back out of the FS-04 §5.10 sentence that states
/// it.
/// </summary>
/// <remarks>
/// <para>
/// The job <see cref="LayoutConstantsTests"/> does for FS-03's table, for the numbers that
/// deliberately did not go in it. <see cref="CfIconBox"/>'s own remarks say they live outside
/// <see cref="LayoutConstants"/> "because that type is FS-03's table and these are FS-04's" — a
/// correct division that also took them out of the one census in this assembly that holds a constant
/// to the document stating it. Six numbers place every CF icon the engine draws; five came off one
/// probe and one was never measured.
/// </para>
/// <para>
/// Until this class both sides of every assertion about them were transcriptions:
/// <see cref="CfIconBoxTests"/> spells the probe's readings as literals, and
/// <c>CfIconContactSheetTests</c> keeps a third copy of the 12 pt side for the sheet it draws. A pair
/// of numbers that agree with each other satisfies all of it, whatever §5.10 says. So each value is
/// parsed out of §5.10 here instead: a constant nudged to make a rendered page look better fails,
/// and so does an FS edit whose code has not followed.
/// </para>
/// <para>
/// That second direction is the live one. The text gap is the one number in the paragraph nobody
/// measured — <see cref="CfIconBox.TextGapPt"/>'s remarks say it "must not be tuned" and cite the
/// open row carrying it — and what a <c>top</c>- or <c>center</c>-aligned glyph does in a row too
/// short for its box is open too. Both are expected to move when a probe reaches them, and moving
/// one in the FS alone leaves the engine rendering against superseded prose with every other gate in
/// the tree green.
/// </para>
/// <para>
/// <b>No open-decision id is written down below.</b> This front's rows have been renumbered on every
/// replay, so each number is read out of the document that prints it, for the reason
/// <see cref="Fs04FixtureWiringTests"/> gives at length: an id spelled into an assertion addresses
/// whichever row later takes it.
/// </para>
/// </remarks>
public sealed class CfIconBoxFsContractTests
{
    private const string Fs04 = "docs/FS/FS-04-conditional-formatting.md";
    private const string BoxSource = "src/Rendlio.Layout/CfIconBox.cs";

    /// <summary>
    /// The constants §5.10 states outright, as opposed to <see cref="CfIconBox.TextShiftPt"/>, which
    /// the section derives from two of them. Backs the census below, and is a field rather than an
    /// argument written at the call site because CA1861 is on.
    /// </summary>
    private static readonly string[] StatedConstants =
    [
        nameof(CfIconBox.BottomInsetPt),
        nameof(CfIconBox.HeightClampPt),
        nameof(CfIconBox.LeadingInsetPt),
        nameof(CfIconBox.SidePt),
        nameof(CfIconBox.TextGapPt),
        nameof(CfIconBox.TopInsetPt),
    ];

    [Fact]
    public void The_side_and_the_height_clamp_are_the_numbers_section_5_10_prints()
    {
        // §5.10 states one number for the width and the same one as the ceiling on the height, with
        // the clamp beside it: "a box **12 pt wide** and `min(12 pt, cellHeight − 0.72 pt)` tall".
        // Both spellings of the side are read, because the sentence parses just as well with the two
        // disagreeing — and a box that took its width from one and its height ceiling from the other
        // would be square in a tall row and not in a short one, which no assertion on one row height
        // can see.
        string rendering = Rendering();

        Match width = Regex.Match(rendering, @"box \*\*(?<value>[0-9.]+) pt wide\*\*", RegexOptions.None);
        width.Success.ShouldBeTrue();
        CfIconBox.SidePt.ShouldBe(Number(width.Groups["value"].Value), LayoutConstants.Eps);

        // The minus is matched as "not a digit" rather than spelled: FS-04 writes U+2212 here, and an
        // editor that normalised it to a hyphen would be a change to the prose and not to the rule.
        Match clamp = Regex.Match(
            rendering,
            @"min\((?<side>[0-9.]+) pt, cellHeight [^0-9]{1,4}(?<clamp>[0-9.]+) pt\)",
            RegexOptions.None);
        clamp.Success.ShouldBeTrue();
        CfIconBox.SidePt.ShouldBe(Number(clamp.Groups["side"].Value), LayoutConstants.Eps);
        CfIconBox.HeightClampPt.ShouldBe(Number(clamp.Groups["clamp"].Value), LayoutConstants.Eps);

        // The width's exemption from the clamp is prose, not a number, and it is the whole reason the
        // box is not a square. Three of §5.10's four constants were wrong before the probe and this
        // is the one that was wrong in kind rather than in value, so it is pinned as text.
        rendering.ShouldContain("the width does not clamp", Case.Sensitive);
    }

    [Fact]
    public void The_leading_inset_is_the_number_section_5_10_prints()
    {
        // "Leading inset **0.9 pt**." — one sentence, one number, and the pre-probe reading was 1.5,
        // so this is a value that has already moved once in this section's history.
        Match inset = Regex.Match(
            Rendering(),
            @"Leading inset \*\*(?<value>[0-9.]+) pt\*\*",
            RegexOptions.None);

        inset.Success.ShouldBeTrue();
        CfIconBox.LeadingInsetPt.ShouldBe(Number(inset.Groups["value"].Value), LayoutConstants.Eps);
    }

    [Fact]
    public void The_two_vertical_insets_are_the_numbers_section_5_10_prints()
    {
        // §5.10 hands vertical placement to the cell's own `@vertical` and states an inset for two of
        // the five values. Both are read from the one sentence that carries them, and the third arm
        // is asserted as text because `center` has no inset to state — it is the box centred in the
        // cell, and a constant appearing for it would mean the section had been rewritten.
        string rendering = Rendering();

        Match bottom = Regex.Match(
            rendering,
            @"puts the glyph's bottom edge (?<value>[0-9.]+) pt above the cell's bottom edge",
            RegexOptions.None);
        bottom.Success.ShouldBeTrue();
        CfIconBox.BottomInsetPt.ShouldBe(Number(bottom.Groups["value"].Value), LayoutConstants.Eps);

        Match top = Regex.Match(
            rendering,
            @"puts its top edge (?<value>[0-9.]+) pt below the cell's top",
            RegexOptions.None);
        top.Success.ShouldBeTrue();
        CfIconBox.TopInsetPt.ShouldBe(Number(top.Groups["value"].Value), LayoutConstants.Eps);

        rendering.ShouldContain("`center` centres it in the cell", Case.Sensitive);

        // And the reason the other two `ST_VerticalAlignment` values need no inset of their own,
        // which is a claim about FS-03 that CfIconBox.Of relies on for two of its five arms.
        rendering.ShouldContain("makes `justify` and `distributed` M4", Case.Sensitive);
    }

    [Fact]
    public void The_overhang_and_the_window_it_happens_in_are_what_the_constants_predict()
    {
        // §5.10 states three figures that are not constants but consequences of them: the height at
        // which the clamp stops biting, the overhang under `bottom` wherever it does, and the height
        // above which there is none. CfIconBox.Of reproduces all three from the arithmetic rather
        // than special-casing the short row — its own remarks say so — so these are the assertions
        // that catch a constant moved in the FS with the derived sentences left behind, which is the
        // half of an amendment a reader of one paragraph would not notice.
        string rendering = Rendering();

        Match active = Regex.Match(rendering, @"cellHeight < (?<value>[0-9.]+) pt", RegexOptions.None);
        active.Success.ShouldBeTrue();
        Number(active.Groups["value"].Value)
            .ShouldBe(CfIconBox.SidePt + CfIconBox.HeightClampPt, LayoutConstants.Eps);

        Match overhang = Regex.Match(
            rendering,
            @"\*\*(?<value>[0-9.]+) pt above the cell's top edge\*\*",
            RegexOptions.None);
        overhang.Success.ShouldBeTrue();
        double stated = Number(overhang.Groups["value"].Value);
        stated.ShouldBe(CfIconBox.BottomInsetPt - CfIconBox.HeightClampPt, LayoutConstants.Eps);

        Match window = Regex.Match(
            rendering,
            @"between (?<from>[0-9.]+) and (?<to>[0-9.]+) pt it overhangs",
            RegexOptions.None);
        window.Success.ShouldBeTrue();
        Number(window.Groups["from"].Value)
            .ShouldBe(CfIconBox.SidePt + CfIconBox.HeightClampPt, LayoutConstants.Eps);
        Number(window.Groups["to"].Value)
            .ShouldBe(CfIconBox.SidePt + CfIconBox.BottomInsetPt, LayoutConstants.Eps);

        // Then the box itself, at the two row heights §5.10 names as the ones it was measured at —
        // read out of the document too, so the assertion follows the evidence rather than a pair of
        // heights transcribed here. This is the one place the FS's number meets the running code.
        Match measured = Regex.Match(
            rendering,
            @"at both (?<a>[0-9.]+) pt and (?<b>[0-9.]+) pt the placed box began",
            RegexOptions.None);
        measured.Success.ShouldBeTrue();

        foreach (string group in (string[])["a", "b"])
        {
            double height = Number(measured.Groups[group].Value);
            IrRect cell = new(100, 50, 48, height);
            IrRect box = CfIconBox.Of(cell, VerticalAlignment.Bottom);

            (cell.Y - box.Y).ShouldBe(stated, LayoutConstants.Eps, $"row height {measured.Groups[group].Value} pt");
        }
    }

    [Fact]
    public void The_text_gap_is_the_number_section_5_10_prints_and_still_cites_the_row_it_did_not_measure()
    {
        // The gap between the icon box and left-aligned text, and the one constant of the paragraph
        // no probe has reached. Three things are pinned together because they are one fact split
        // across three places: §5.10's number, the open row that says it is unmeasured, and the
        // sentence CfIconBox quotes verbatim as its reason for refusing to tune it. Settle the row
        // and all three move; move the number alone and this reddens.
        string rendering = Rendering();

        Match gap = Regex.Match(
            rendering,
            @"left-aligned text shifts right by the box width \+ (?<value>[0-9.]+) pt",
            RegexOptions.None);
        gap.Success.ShouldBeTrue();
        CfIconBox.TextGapPt.ShouldBe(Number(gap.Groups["value"].Value), LayoutConstants.Eps);

        // The row is found by the marker §5.10 carries rather than by its number, which is this
        // front's standing rule: the id has moved on every replay and an assertion spelling one
        // addresses whichever row later takes it.
        int row = CitedNumber(rendering, "carried forward as Open ");
        OpenRow(row).ShouldContain(
            $"box width + {Text(CfIconBox.TextGapPt)} pt",
            Case.Sensitive,
            customMessage: "the open row and §5.10 have to state one gap between them");

        // CfIconBox quotes §5.10 to justify a constant it will not let be tuned. A reworded section
        // would leave that justification quoting prose no document contains, which is exactly the
        // shape of a stale citation nothing else here can see. The source side is read with its doc
        // comment unwrapped, because the quotation spans two `///` lines there and the sentence is
        // the unit being compared, not the line the compiler sees.
        string quoted = $"carried forward as Open {row.ToString(CultureInfo.InvariantCulture)} "
            + "rather than presented as a reading";
        rendering.ShouldContain(quoted, Case.Sensitive);
        Unwrapped(RepoPaths.Text(BoxSource)).ShouldContain(
            quoted,
            Case.Sensitive,
            customMessage: $"{BoxSource} quotes this sentence as the reason the gap may not be tuned");
    }

    [Fact]
    public void Every_constant_the_type_holds_is_one_section_5_10_states_or_derives_from_them()
    {
        // The census, and the reason this class does not go stale the way a hand-written list does:
        // a seventh number added to CfIconBox has to be classified here, and being classified as
        // stated means §5.10 has to print it. Read off the type rather than the file, so a constant
        // introduced in a partial or a nested block is still counted.
        string[] literals =
        [
            .. typeof(CfIconBox)
                .GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(static field => field.IsLiteral)
                .Select(static field => field.Name)
                .Order(StringComparer.Ordinal),
        ];

        literals.ShouldBe([.. StatedConstants.Append(nameof(CfIconBox.TextShiftPt)).Order(StringComparer.Ordinal)]);

        // Every stated one appears in §5.10's rendering prose as a point value. Weaker than the
        // sentence-scoped regexes above and deliberately kept: those name the six numbers this class
        // knows about, and this one is what a seventh has to satisfy without anybody editing it.
        string rendering = Rendering();
        foreach (string name in StatedConstants)
        {
            double value = (double)typeof(CfIconBox)
                .GetField(name, BindingFlags.Static | BindingFlags.NonPublic)
                .ShouldNotBeNull()
                .GetRawConstantValue()
                .ShouldNotBeNull();

            rendering.ShouldContain($"{Text(value)} pt", Case.Sensitive, customMessage: name);
        }
    }

    /// <summary>FS-04 §5.10, from its heading to the section that follows it.</summary>
    private static string Rendering()
    {
        string document = RepoPaths.Text(Fs04);

        int start = document.IndexOf("\n### 5.10 iconSet", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, "FS-04 has no §5.10 heading");

        int end = document.IndexOf("\n## 6. ", start, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }

    /// <summary>The open-decisions row with a given number.</summary>
    private static string OpenRow(int number)
    {
        string prefix = string.Create(CultureInfo.InvariantCulture, $"| {number} |");

        return Array.Find(
                RepoPaths.Lines(Fs04),
                line => line.StartsWith(prefix, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"FS-04 has no open-decision row {number}.");
    }

    /// <summary>The single open-decision number a document cites after a marker.</summary>
    private static int CitedNumber(string document, string marker)
    {
        int at = document.IndexOf(marker, StringComparison.Ordinal);
        at.ShouldBeGreaterThanOrEqualTo(0, marker);
        document.IndexOf(marker, at + marker.Length, StringComparison.Ordinal)
            .ShouldBe(-1, $"'{marker}' should be written exactly once, and carry the row's number");

        int start = at + marker.Length;
        int end = start;
        while (end < document.Length && char.IsAsciiDigit(document[end]))
        {
            end++;
        }

        end.ShouldBeGreaterThan(start, $"'{marker}' is written without a row number after it");
        return int.Parse(document[start..end], CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A source file with its doc-comment wrapping removed: <c>///</c> markers dropped and every run
    /// of whitespace collapsed, so a sentence quoted across two lines reads as one.
    /// </summary>
    /// <param name="source">The file's text.</param>
    /// <returns>The text as one line per sentence's worth of prose.</returns>
    private static string Unwrapped(string source) =>
        Regex.Replace(Regex.Replace(source, @"^\s*///", string.Empty, RegexOptions.Multiline), @"\s+", " ");

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>A point value as FS-04 prints it — invariant, and no trailing zeros.</summary>
    private static string Text(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
