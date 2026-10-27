using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>What one LAY fixture's parse-then-measure produced.</summary>
/// <param name="Sheet">The sheet, as FS-01 §4.1 built it from the committed bytes.</param>
/// <param name="Grid">The FS-03 §2/§3.1 grid over that sheet.</param>
internal sealed record LayGridRunResult(Sheet Sheet, SheetGrid Grid);

/// <summary>
/// Parses a committed LAY fixture through the real FS-01 front and hands the sheet to FS-03 §2/§3.1.
/// </summary>
/// <remarks>
/// <para>The stages are the engine's, in the engine's order (FS-00 §3), and are
/// <c>CfRun</c>'s — one committed workbook is opened the same way whichever front consumes it. It is
/// spelled out again rather than shared because the two runners end at different stages, and
/// because <c>CfRun</c> composes FS-04's message table, whose codes cannot be raised here; the same
/// split, for the same reason, as <c>Rendlio.Ooxml.Tests.WorksheetRun</c>.</para>
/// <para>One sheet per fixture, so the runner takes the first worksheet part rather than threading
/// the <c>r:id</c> that binds a sheet to its part — again <c>CfRun</c>'s shortcut and
/// <c>WorksheetRun</c>'s.</para>
/// </remarks>
internal static class LayGridRun
{
    /// <summary>The Normal font every LAY fixture declares (FS-03 §2.1 step 2's one M1 row).</summary>
    /// <remarks>
    /// That every committed package really declares it is not assumed here: it is pinned per fixture
    /// by <c>Rendlio.Ooxml.Tests.LayoutFixtureTests</c>, which reads <c>cellStyles</c> through to
    /// font 0. This constant is the other end of that pin.
    /// </remarks>
    internal const string NormalFamily = "Calibri";

    /// <summary>The Normal size every LAY fixture declares, in points.</summary>
    internal const double NormalSizePt = 11.0;

    /// <summary>
    /// The message tables a parse of these workbooks can raise: FS-12's guards, FS-01's parse and
    /// style codes, and FS-02's (FS-01 §6.3 can raise W2103 on ordinary input).
    /// </summary>
    internal static WarningMessageTable Messages { get; } = SecurityWarnings.Messages
        .Combine(ParseWarnings.Messages)
        .Combine(NumberFormatMessages.Messages);

    /// <summary>Parses a fixture and measures its grid.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="columns">Width of the rectangle to describe, from column 1.</param>
    /// <param name="rows">Height of the rectangle to describe, from row 1.</param>
    /// <returns>The outcome.</returns>
    internal static LayGridRunResult Of(string fixture, int columns, int rows)
    {
        string path = LayoutRepoPaths.FixtureInput(fixture);
        var builder = new ReportBuilder(Messages);

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(path, governor);

        var graph = OpcPartGraph.Build(package, governor, builder);
        WorkbookModel workbook = WorkbookReader.Read(package, graph, governor, builder);
        ResolvedTheme? theme = ThemeReader.Read(package, graph, governor, builder);
        _ = StyleTableReader.Read(package, graph, governor, builder, theme);

        var strings = new RichTextReader(builder, theme, IndexedPalette.Default);
        IReadOnlyList<RichText> table = SharedStringReader.Read(package, graph, governor, builder, strings);

        OpcPart part = graph.OfRole(PartRole.Worksheet)
            .Select(static entry => entry.Part)
            .OfType<OpcPart>()
            .ToList()
            .ShouldHaveSingleItem();

        Sheet sheet = WorksheetReader.Read(
            package,
            graph,
            governor,
            builder,
            UsedRangeBudget.For(ResourceLimits.Defaults),
            workbook.Sheets.ToList().ShouldHaveSingleItem(),
            part,
            theme,
            palette: null,
            table,
            strings,
            workbook.DateSystem);

        // The resolved face is handed in rather than resolved from the parsed styles because
        // SheetGridBuilder takes it as a parameter: FS-06 owns resolution and FS-03 §2.1 consumes
        // the result. Carlito is what FS-06 §3 substitutes for Calibri, and it is the face every
        // measured expectation in this project is taken over (MdwCalibrationTests).
        SheetGrid grid = SheetGridBuilder.Build(
            sheet,
            new CellRange(new CellRef(1, 1), new CellRef(rows, columns)),
            MdwCalibrationTests.Font(requested: NormalFamily, used: "Carlito"),
            NormalSizePt,
            builder);

        return new LayGridRunResult(sheet, grid);
    }

    /// <summary>Seals a report, so a run can assert on what the parse and the measure recorded.</summary>
    /// <param name="builder">The accumulator.</param>
    /// <param name="container">The bytes the run opened.</param>
    /// <returns>The sealed report.</returns>
    internal static CompatibilityReport Seal(ReportBuilder builder, byte[] container) =>
        builder.Build(new ReportEnvelope(
            new EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(
                Convert.ToHexString(SHA256.HashData(container)).ToLowerInvariant(),
                container.Length,
                "input.xlsx"),
            new JsonObject { ["deterministic"] = true },
            ReportMode.Diagnose,
            PageCount: 0,
            new FormulaReport(0, 0, RecalcMode.Off, null),
            Timings.Zero,
            TerminalCondition.None));
}

/// <summary>
/// The five committed <c>spec/fixtures/LAY/</c> workbooks measured end to end — bytes through
/// <c>WorksheetReader</c> into <see cref="SheetGridBuilder"/> — against the metrics FS-03 §2.2,
/// §2.3, §2.4, §3.1 and §3.3 state.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this adds over <see cref="SheetGridTests"/>.</b> That class reads each fixture twice: it
/// walks the committed markup and pins it, then hands the builder a <see cref="Sheet"/> written out
/// by hand. <c>Rendlio.Ooxml.Tests.LayoutFixtureTests</c> covers the other half, asserting what
/// <c>WorksheetReader</c> reads those same bytes back as. Both halves are literals, and they agree
/// because one author wrote them from one reading of the bytes — nothing makes them keep agreeing.
/// A change to the reader that altered a stored width, dropped a <c>cols</c> span or re-ordered
/// them would have to be caught by the Ooxml half alone, and a change to either set of literals
/// alone leaves the pair silently describing two different workbooks.
/// </para>
/// <para>
/// This class removes the seam: the model is the one FS-01 actually produced, so the expectation
/// below is the whole chain. It is the FS's own numbers on the left and a committed workbook on the
/// right, with no hand-written model in between.
/// </para>
/// <para>
/// It could not be written until this project referenced <c>Rendlio.Ooxml</c> — FS-04 §3's
/// evaluation front added that edge for the CF fixtures, which is what makes the composition
/// reachable from here. The <see cref="SheetGridBuilder"/> half comes through the
/// <c>InternalsVisibleTo</c> grant this assembly already holds.
/// </para>
/// <para>
/// The expected values are deliberately the same ones <see cref="SheetGridTests"/> asserts. That is
/// the point: same expectations, different route to the model, so a disagreement between the reader
/// and the hand-built model shows up here as a metric that moved.
/// </para>
/// </remarks>
public sealed class LayFixtureGridTests
{
    /// <summary>Excel's MDW for (Calibri, 11, regular) — FS-03 §2.1 step 2's one M1 row.</summary>
    private const int MdwPx = 7;

    /// <summary>§2.3 branch 2's default at MDW 7: <c>8×7+5 = 61 → 64 px → 48 pt</c>.</summary>
    private const double DerivedDefaultWidthPt = 48.0;

    [Fact]
    public void ColWidthMdw_reaches_56_25_points_from_the_committed_bytes()
    {
        // §2.2's worked example, end to end: the stored width 10.7109375 is read off the package by
        // WorksheetReader and lands as 75 px → 56.25 pt. Column B states nothing, so it takes
        // §2.3 branch 2's derived default in the same grid.
        SheetGrid grid = LayGridRun.Of("LAY/col-width-mdw", columns: 2, rows: 1).Grid;

        grid.MdwPx.ShouldBe(MdwPx);
        grid.DefaultColWidthPt.ShouldBe(DerivedDefaultWidthPt);
        grid.Cols.ShouldBe([
            new ColMetric(1, 56.25, Hidden: false),
            new ColMetric(2, DerivedDefaultWidthPt, Hidden: false),
        ]);
    }

    [Fact]
    public void ColDefaultBase_reaches_48_points_from_the_committed_bytes()
    {
        // §2.3 branch 2, end to end. The fixture is two absences — no @defaultColWidth, no
        // @baseColWidth — so what is being measured is that the reader hands the builder a
        // SheetFormat with BOTH of them null, not merely that the arithmetic is right.
        SheetGrid grid = LayGridRun.Of("LAY/col-default-base", columns: 2, rows: 1).Grid;

        grid.DefaultColWidthPt.ShouldBe(DerivedDefaultWidthPt);
        grid.Cols.ShouldBe([
            new ColMetric(1, DerivedDefaultWidthPt, Hidden: false),
            new ColMetric(2, DerivedDefaultWidthPt, Hidden: false),
        ]);
    }

    [Fact]
    public void ColDefaultExplicit_reaches_52_5_points_from_the_committed_bytes()
    {
        // §2.3 branch 1, end to end: @defaultColWidth="10" → px(10) = 70 → 52.5 pt, with neither
        // the +5 padding nor the rounding to a multiple of 8 that branch 2 applies. 48 and 52.5
        // are the two branches' answers, and this fixture and the one above separate them across
        // the whole chain rather than only inside the arithmetic.
        SheetGrid grid = LayGridRun.Of("LAY/col-default-explicit", columns: 2, rows: 1).Grid;

        grid.DefaultColWidthPt.ShouldBe(52.5);
        grid.Cols.ShouldBe([
            new ColMetric(1, 52.5, Hidden: false),
            new ColMetric(2, 52.5, Hidden: false),
        ]);
    }

    [Fact]
    public void ColHiddenOutline_reaches_the_six_metrics_from_the_committed_bytes()
    {
        // §2.4, end to end, and the one fixture whose answer depends on the ORDER the reader
        // returns the spans in. The package states a span covering E:F at width 255 and then two
        // narrower spans, one per column, that must win; a reader that sorted or de-duplicated the
        // spans would give column 6 the width 1338.75 pt instead of 63 pt, and column 5 a width
        // instead of 0. That is exactly what a hand-built model cannot catch.
        SheetGrid grid = LayGridRun.Of("LAY/col-hidden-outline", columns: 6, rows: 1).Grid;

        grid.Cols.ShouldBe([
            new ColMetric(1, 63.0, Hidden: false),
            new ColMetric(2, 0.0, Hidden: true),
            new ColMetric(3, 0.0, Hidden: true),
            new ColMetric(4, 63.0, Hidden: false),
            new ColMetric(5, 0.0, Hidden: true),
            new ColMetric(6, 63.0, Hidden: false),
        ]);

        // Stated as the thing it is not, so the tie-break cannot pass by coincidence.
        grid.Cols.ShouldAllBe(column => column.WidthPt != 1338.75);
    }

    [Fact]
    public void RowHeights_reaches_the_six_metrics_from_the_committed_bytes()
    {
        // §3.1 and §3.3, end to end. Rows 4 and 6 are the ones that are NOT in the file: they exist
        // in the grid only because @zeroHeight="1" reached the builder, which means the reader has
        // to have carried the flag off sheetFormatPr and to have left the two rows sparse. Row 5
        // states @ht="40" and @hidden="1" together, so the height it does not get is the evidence
        // that @hidden was read.
        LayGridRunResult run = LayGridRun.Of("LAY/row-heights", columns: 1, rows: 6);

        run.Grid.DefaultRowHeightPt.ShouldBe(15.0);
        run.Grid.Rows.ShouldBe([
            new RowMetric(1, 30.0, Hidden: false, AutoGrown: false),
            new RowMetric(2, 24.0, Hidden: false, AutoGrown: false),
            new RowMetric(3, 15.0, Hidden: false, AutoGrown: false),
            new RowMetric(4, 0.0, Hidden: true, AutoGrown: false),
            new RowMetric(5, 0.0, Hidden: true, AutoGrown: false),
            new RowMetric(6, 0.0, Hidden: true, AutoGrown: false),
        ]);

        // The sparseness the three zero-height rows rest on: rows 4 and 6 must be absent from the
        // model the reader produced, or their heights would be an entry's rather than @zeroHeight's.
        run.Sheet.Rows.Select(static row => row.Index1).ShouldBe([1, 2, 3, 5]);

        // §3.2's seam is still open: nothing in §3.1 grows a row.
        run.Grid.Rows.ShouldAllBe(row => !row.AutoGrown);
    }
}
