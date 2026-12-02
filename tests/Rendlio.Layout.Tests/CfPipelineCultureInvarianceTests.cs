using System.Globalization;
using System.Text;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-00 §3 R4 over FS-04 §7: neither the canonical bytes §7's paint produces, nor the display string
/// its <c>numFmt</c> wiring prints, nor W2509 moves with the host's ambient culture.
/// </summary>
/// <remarks>
/// <para><b>The gap this file closes.</b> Every other front of FS-04 carries a culture class —
/// <see cref="CfCompositionCultureInvarianceTests"/> for §6, <see cref="CfDataBarCultureInvarianceTests"/>
/// for §5.9, <see cref="CfTwinMergeCultureInvarianceTests"/> for §1, and
/// <c>CfEvaluatorTests.Evaluating_under_any_current_culture_changes_nothing</c> for §3 and §5. §7 is
/// the integrator and had none, so the three things it is the first to produce were the three nothing
/// held under a foreign culture: the painted document, <see cref="CfDisplayFormat"/>, and W2509.</para>
/// <para><b>Why each of the three is not already covered.</b> §6's class renders its display strings
/// through a hand-built <see cref="NumberFormatEngine"/> at <see cref="CultureSpec.EnUs"/> — not
/// through <see cref="CfDisplayFormat"/>, which is this front's own type and carries a compile memo,
/// the workbook's palette and its date system, each of them a place an ambient culture can enter that
/// a raw engine call has not got. <see cref="CfPipelineIrTests"/> paints and serialises but compares a
/// run against a second run of its own, so a culture that moved both moves them together. And W2509 is
/// raised for a range shape no fixture in <see cref="CfFixtureNames.All"/> states, which leaves the §3
/// sweep true of it and vacuously so.</para>
/// <para><b>Two kinds of hostile culture, as the sibling files use them.</b> The <b>synthetic</b> one
/// clones the invariant culture and gives it a comma decimal separator, a dot group separator and a
/// negative sign of <c>!</c> — no real locale spells a minus that way, so a leaked sign is visible
/// rather than merely plausible. The <b>real</b> trio <c>tr-TR</c>/<c>de-DE</c>/<c>ar-SA</c> is the ICU
/// build the Linux runner has and this box does not (row 3 of <c>docs/DEVELOPMENT.md</c> §6), and
/// <c>ar-SA</c> is the one that would print a location's row number in Arabic-Indic digits. Each
/// carries the self-check that stops it decaying into a no-op under invariant globalization — and it
/// is that self-check, not an assumption about a locale, that establishes each is hostile: <c>ar-SA</c>
/// separates a fraction with <c>U+066B</c> and can select Arabic-Indic digits, but .NET substitutes
/// digits only where a formatter asks it to.</para>
/// <para>Every assertion compares a culture-scoped run against the <em>invariant</em> one, so this
/// file states one thing — "the culture changes nothing" — and never a second copy of §7's rules.
/// <see cref="CfPipelineIrTests"/>, <see cref="CfCellPaintTests"/>, <see cref="CfDisplayFormatTests"/>
/// and <see cref="CfWholeColumnRangeTests"/> own those.</para>
/// </remarks>
public sealed class CfPipelineCultureInvarianceTests
{
    /// <summary>A4 in points, as <see cref="CfPipelineIrTests"/>' injected page is.</summary>
    private const double PageWidthPt = 595.276;

    /// <summary>A4 in points; see <see cref="PageWidthPt"/>.</summary>
    private const double PageHeightPt = 841.89;

    /// <summary>A cell's width in points — Excel's default column.</summary>
    private const double CellWidthPt = 48.0;

    /// <summary>A cell's height in points — Excel's default row.</summary>
    private const double CellHeightPt = 14.4;

    /// <summary>One grid border's inset from the cell box to FS-03 §8.1's interior.</summary>
    private const double BorderInsetPt = 0.75;

    /// <summary>B1's display text under its base <c>General</c>, through this front's wiring.</summary>
    private const string BaseDisplay = "1234.5";

    /// <summary>B1's display text under the <c>0.00%</c> its rule claims.</summary>
    private const string ClaimedDisplay = "123450.00%";

    /// <summary>W2509's message, verbatim from FS-04's table — the template has no hole.</summary>
    private const string WholeColumnMessage = "Whole-column CF range evaluated over rendered cells only";

    /// <summary>The location W2509 carries for the whole column below, as FS-09 §2 spells one.</summary>
    private const string WholeColumnLocation = "C1:C1048576";

    /// <summary>Every fixture FS-04's evaluation front asserts against.</summary>
    public static TheoryData<string, string?> Fixtures
    {
        get
        {
            // CF/defined-name-today and CF/cellis-computed each declare two sheets and every other
            // fixture declares one, so the sweep unit is a (fixture, sheet) pair rather than an id —
            // CfFixtureNames.AllSheets's own remarks say why. A null sheet does NOT mean "the only
            // one there is": it means "not named here", and CfRun.Of resolves it through
            // CfFixtureNames.EvaluatedSheetOf, which names CF/cellis-computed's rule sheet.
            TheoryData<string, string?> data = [];
            foreach ((string fixture, string? sheet) in CfFixtureNames.AllSheets)
            {
                data.Add(fixture, sheet);
            }

            return data;
        }
    }

    /// <summary>The six fixtures whose rules claim a fill, a bar or an icon — the ones that paint.</summary>
    private static IReadOnlyList<string> Visual =>
    [
        CfFixtureNames.ColorScale,
        CfFixtureNames.DataBarClassic,
        CfFixtureNames.DataBarX14,
        CfFixtureNames.IconSetsAll,
        CfFixtureNames.DxfMerge,
        CfFixtureNames.PriorityStop,
    ];

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_painted_canonical_IR_is_byte_identical_under_a_comma_decimal_culture(
        string fixture,
        string? sheet)
    {
        // The whole front in one claim: parse, §7's walk, §6 step 3's composition, §7's paint order
        // and FS-08 §6's canonical writer, run once as the host is and once under a culture that
        // spells every number differently. A coordinate, a colour channel or a display string that
        // reached a `ToString()` without a culture argument lands in these bytes.
        string invariantText = Text(fixture, sheet);
        string invariantBytes = Digest(fixture, sheet);

        (string Text, string Bytes) other =
            InCommaDecimalCulture(() => (Text(fixture, sheet), Digest(fixture, sheet)));

        // The text first, so a failure is readable — a base64 mismatch names nothing a reader can act
        // on. Then the bytes, which is the claim FS-08 §6 makes about the encoding as well.
        other.Text.ShouldBe(invariantText, customMessage: fixture);
        other.Bytes.ShouldBe(invariantBytes, customMessage: fixture);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void The_painted_canonical_IR_is_byte_identical_under_a_real_foreign_culture(string culture)
    {
        // Real ICU rather than a hand-built NumberFormatInfo, because the ICU build on the Linux
        // runner is not the one on this box. A coordinate formatted through any of the three leaves
        // the canonical JSON holding a separator no reader of FS-08 §6 would admit — ar-SA's is
        // U+066B, which is not even a character a lenient parser would recover a number from.
        //
        // The six that paint rather than all twenty, because the claim is about the ops and the other
        // fourteen are matcher and refusal fixtures whose paint is legitimately empty — those are
        // swept by the theory above, which runs every one of them.
        string invariant = Painted();

        InCulture(culture, Painted).ShouldBe(invariant, customMessage: culture);
    }

    [Fact]
    public void The_numFmt_wirings_display_strings_are_the_same_under_a_comma_decimal_culture()
    {
        // The facet the parent grades CRITICAL, through the type this front introduced rather than
        // through a raw engine call. §6's class renders with `new NumberFormatEngine()` directly, so
        // the memo key CfDisplayFormat builds, the palette it hands over and the date system it binds
        // are all outside its reach — and a culture entering any of the three changes a numeric token
        // (C-TEXT-NUM) and, through the width, the page count.
        string invariant = Displays();

        // Non-vacuity, and the pair that shows a decimal separator leaking: 1234.5 under General and
        // under the 0.00% its rule claims. A comma reaching either reads out as `1234,5`/`123450,00%`.
        invariant.ShouldContain($"B1 base='{BaseDisplay}' claimed='{ClaimedDisplay}'");

        InCommaDecimalCulture(Displays).ShouldBe(invariant);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void The_numFmt_wirings_display_strings_are_the_same_under_a_real_foreign_culture(string culture)
    {
        // tr-TR is the one to watch on this path: it parts i from I, and every code this fixture
        // carries — `0.000`, `#,##0.00`, `0.00%` — is a string the wiring keys its compile memo on
        // before FS-02 folds it.
        string invariant = Displays();

        InCulture(culture, Displays).ShouldBe(invariant, customMessage: culture);
    }

    [Fact]
    public void W2509_reads_the_same_under_a_comma_decimal_culture()
    {
        // The code this front owns. Its message has no hole, so what a culture could move is the
        // location — FS-09 §2's range, built from two row numbers and two column letters — and the
        // severity's own spelling. Both are asserted verbatim rather than against the invariant run,
        // because "the same as itself" is also true of two identically-broken renderings.
        ReportWarning warning = InCommaDecimalCulture(WholeColumnWarning);

        warning.Code.ShouldBe(CfWarnings.WholeColumnRange);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe(WholeColumnMessage);

        string location = warning.Location.ShouldNotBeNull().Ref.ShouldNotBeNull();

        location.ShouldBe(WholeColumnLocation);

        // The sign this culture spells `!`, which no locale does — so a number that reached the
        // location through the ambient culture is visible here as itself and not as a plausible
        // alternative spelling.
        location.ShouldNotContain("!");
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void W2509_reads_the_same_under_a_real_foreign_culture(string culture)
    {
        // The location is the member with numbers in it, and a report whose ranges read differently
        // on two machines is not a contract — WarningMessageTable's own remarks make that sentence
        // load-bearing. An operator grepping the report for a column has to find it either way.
        ReportWarning warning = InCulture(culture, WholeColumnWarning);

        warning.Message.ShouldBe(WholeColumnMessage, customMessage: culture);
        warning.Location.ShouldNotBeNull().Ref.ShouldBe(WholeColumnLocation, customMessage: culture);
    }

    /// <summary>The six painting fixtures' canonical text and bytes, as one description.</summary>
    /// <remarks>
    /// Non-vacuous by construction: each of the six is asserted to have painted something before its
    /// bytes join the description, so a paint pass that emitted nothing at all could not leave two
    /// equal descriptions behind.
    /// </remarks>
    private static string Painted()
    {
        var text = new StringBuilder();
        foreach (string fixture in Visual)
        {
            DocumentIr document = Paint(fixture);

            document.Pages.ShouldHaveSingleItem().Ops.ShouldNotBeEmpty(fixture);

            text.Append(CultureInfo.InvariantCulture, $"{fixture}\n{IrJson.Write(document)}\n");
            text.Append(CultureInfo.InvariantCulture, $"{Convert.ToBase64String(IrJson.WriteUtf8(document))}\n");
        }

        return text.ToString();
    }

    /// <summary>Every cell of <c>CF/dxf-merge</c>, before and after §6's claim, through the wiring.</summary>
    /// <remarks>
    /// The base code and the composed one for each cell, so a culture reaching either the ladder that
    /// resolves a claim or the engine that prints it lands here. The whole sheet rather than the two
    /// cells the constants name, because a leak is not obliged to pick the cell a test chose.
    /// </remarks>
    private static string Displays()
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.DxfMerge);
        var display = new CfDisplayFormat(run.Styles, CultureSpec.EnUs, DateSystem.Date1900);

        var text = new StringBuilder();
        int cells = 0;

        foreach (Row row in run.Sheet.Rows)
        {
            foreach (Cell cell in row.Cells)
            {
                string reference = cell.Ref.ToA1();
                string @base = CfDisplayFormat.FixedText(
                    display.Format(cell.Value, display.CompiledFor(run.BaseAt(reference))));
                string claimed = CfDisplayFormat.FixedText(
                    display.Format(cell.Value, display.CompiledFor(run.ComposedAt(reference))));

                text.Append(CultureInfo.InvariantCulture, $"{reference} base='{@base}' claimed='{claimed}'\n");
                cells++;
            }
        }

        // The fixture's own count, as §6's culture class states it: a sheet that lost its rows would
        // otherwise leave every comparison above true of nothing.
        cells.ShouldBe(5);

        return text.ToString();
    }

    /// <summary>
    /// The one W2509 a rule with a whole-column <c>@sqref</c> raises — the shape
    /// <see cref="CfWholeColumnRangeTests"/> builds, re-ranged off a real parse so that only the
    /// attribute the code is about differs from the committed file.
    /// </summary>
    private static ReportWarning WholeColumnWarning()
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        CfRule rule = run.Rules.First(static candidate =>
            candidate.Type == CfRuleType.NotContainsBlanks && candidate.DxfId == 0) with
        {
            Priority = 1,
            Ranges = [new CellRange(new CellRef(1, 3), new CellRef(CellRef.MaxRow, 3))],
        };

        var report = new ReportBuilder(CfWarnings.Messages);

        CfEvaluator.Create(
            run.Sheet with
            {
                ConditionalFormatting = [new CfBlock([.. rule.Ranges], [rule], Pivot: false)],
            },
            run.Styles,
            report,
            CfRun.Context,
            CfRun.Limits);

        return CfRun.Seal(report).Warnings
            .Where(static warning =>
                string.Equals(warning.Code, CfWarnings.WholeColumnRange, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
    }

    /// <summary>One fixture's painted document in FS-08 §6's canonical text.</summary>
    private static string Text(string fixture, string? sheet = null) => IrJson.Write(Paint(fixture, sheet));

    /// <summary>One fixture's painted document as its canonical bytes, base64 for comparison.</summary>
    /// <remarks>
    /// Base64 rather than the <c>byte[]</c> itself so that the comparison is a single string equality
    /// whose failure Shouldly can print — the bytes are the claim (FS-08 §6: UTF-8, no BOM), and equal
    /// text over unequal bytes would still be a drift.
    /// </remarks>
    private static string Digest(string fixture, string? sheet = null) =>
        Convert.ToBase64String(IrJson.WriteUtf8(Paint(fixture, sheet)));

    /// <summary>
    /// FS-04 §7 end to end for one fixture, onto an injected grid — the same seam
    /// <see cref="CfPipelineIrTests"/> takes while FS-03's pagination is absent, and stated
    /// independently here so that the comparison is between two runs of <em>this</em> grid.
    /// </summary>
    private static DocumentIr Paint(string fixture, string? sheet = null)
    {
        DateOnly? reference = string.Equals(fixture, CfFixtureNames.TimePeriod, StringComparison.Ordinal)
            ? CfFixtureNames.TimePeriodReference
            : null;

        CfRunResult run = CfRun.Of(fixture, referenceDate: reference, sheetName: sheet);
        var report = new ReportBuilder(CfRun.Messages);
        var pipeline = CfSheetEvaluation.Create(
            run.Sheet,
            run.Styles,
            report,
            new CfEvaluationContext(
                reference ?? CfReferenceDate.DeterministicReferenceDate,
                DateSystem.Date1900),
            CfRun.Limits);

        List<IrOp> ops = [];
        IEnumerable<CellRef> addresses = run.Sheet.Rows
            .SelectMany(static row => row.Cells)
            .Select(static cell => cell.Ref);

        foreach (CfResolvedCell resolved in pipeline.Walk(addresses))
        {
            IrRect cell = Box(resolved.Cell);

            ops.AddRange(CfCellPaint.Build(
                cell,
                Interior(cell),
                CfComposition.Compose(resolved.Facets, run.BaseAt(resolved.Cell.ToA1()), run.Styles),
                resolved.Facets,
                VerticalAlignment.Bottom).InPaintOrder);
        }

        return new DocumentIr(
            IrJson.IrVersion,
            new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
            [],
            [],
            [new IrPage(PageWidthPt, PageHeightPt, ops)]);
    }

    /// <summary>A cell's rectangle on the injected grid — a pure function of the address.</summary>
    private static IrRect Box(CellRef cell) => new(
        (cell.Col1 - 1) * CellWidthPt,
        (cell.Row1 - 1) * CellHeightPt,
        CellWidthPt,
        CellHeightPt);

    /// <summary>FS-03 §8.1's interior of a cell box — inside the grid borders on all four sides.</summary>
    private static IrRect Interior(IrRect cell) => new(
        cell.X + BorderInsetPt,
        cell.Y + BorderInsetPt,
        cell.W - (2 * BorderInsetPt),
        cell.H - (2 * BorderInsetPt));

    /// <summary>Runs <paramref name="body"/> under a real named culture, then restores it.</summary>
    private static T InCulture<T>(string culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // The control the sibling files need for the same reason: under InvariantGlobalization
            // setting the culture does nothing at all, and a test that then compares two identical
            // runs passes forever. None of the three separates fractions with a dot.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldNotBe("1.5", customMessage: culture);

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// Runs <paramref name="body"/> with a comma-decimal current culture, then restores it.
    /// <see cref="CultureInfo.CurrentCulture"/> is ambient to this execution context only, so a
    /// concurrently running test collection is unaffected.
    /// </summary>
    private static T InCommaDecimalCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CommaDecimalCulture();

            // Self-check: if the culture ever stops being hostile these tests become no-ops, and a
            // no-op that asserts equality between two identical runs passes forever.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5");
            (-2.5).ToString(CultureInfo.CurrentCulture).ShouldBe("!2,5");
            double.Parse("1234.5", CultureInfo.CurrentCulture).ShouldBe(12345.0);

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>The hostile culture: comma fractions, dot groups, and foreign signs.</summary>
    private static CultureInfo CommaDecimalCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "!";
        culture.NumberFormat.PositiveSign = "?";
        return culture;
    }
}
