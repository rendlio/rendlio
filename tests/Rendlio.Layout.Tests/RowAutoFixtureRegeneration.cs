using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The regeneration entry point for <c>spec/fixtures/LAY/row-auto-metrics</c>, and the checks that
/// keep the committed workbook and <see cref="RowAutoFixtures"/> in step.
/// </summary>
/// <remarks>
/// <para>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set — the same switch, and the same
/// reason, as <see cref="WrapShrinkFixtureRegeneration"/>: a self-updating oracle proves nothing.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~RowAutoFixtureRegeneration</code>
/// then review the diff, re-probe <c>spec/excel-verdicts.json</c> because the bytes moved, and
/// commit. <b><c>-f net10.0</c> is not optional</b>: this project multi-targets, and without it two
/// test hosts write one <c>input.xlsx</c> concurrently with two runtimes' deflate tables.
/// </para>
/// <para>
/// <b>No golden is written, and that is the section's shape rather than a deferral.</b> FS-03 §3.2
/// step 4 is provisional under OPEN-3 and the FS states the expectation as "within ±0.75 pt"; a
/// golden is a byte comparison and cannot carry a tolerance. <see cref="RowAutoMetricsFixtureTests"/>
/// is the expectation, over the <see cref="SheetGrid"/> the section produces.
/// </para>
/// </remarks>
public sealed class RowAutoFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_row_auto_fixture_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            Directory.Exists(RepoPaths.Fixture(RowAutoFixtures.RowAutoMetrics)).ShouldBeTrue();
            return;
        }

        Directory.CreateDirectory(RepoPaths.Fixture(RowAutoFixtures.RowAutoMetrics));
        File.WriteAllBytes(
            RepoPaths.FixtureFile(RowAutoFixtures.RowAutoMetrics, "input.xlsx"),
            RowAutoFixtures.Workbook());
    }

    /// <summary>The committed bytes are the generator's, byte for byte.</summary>
    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        string path = RepoPaths.FixtureFile(RowAutoFixtures.RowAutoMetrics, "input.xlsx");

        File.Exists(path).ShouldBeTrue();
        File.ReadAllBytes(path).ShouldBe(RowAutoFixtures.Workbook());
    }

    /// <summary>The fixture declares the sheets its <see cref="RowAutoFixtures.SheetNames"/> row names.</summary>
    [Fact]
    public void The_declared_sheet_names_are_the_workbooks_own() =>
        RowAutoFixtures.Worksheets().Select(static sheet => sheet.Name)
            .ShouldBe(RowAutoFixtures.SheetNames);

    /// <summary>
    /// Every <c>cellXfs</c> index the generator names resolves, through the real FS-01 style read, to
    /// the <see cref="CellFormat"/> it declared beside the markup.
    /// </summary>
    /// <remarks>
    /// The declaration is two spellings of one thing — a record and an <c>xf</c> element — and this
    /// is what keeps them one. Without it a fixture could state <c>shrinkToFit="1"</c> in the markup,
    /// declare <c>WrapText</c> in the record, and pass every assertion below by asserting the wrong
    /// alignment consistently.
    /// </remarks>
    [Fact]
    public void Every_declared_cell_format_is_what_the_style_read_resolves()
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(RowAutoFixtures.RowAutoMetrics);
        IReadOnlyList<CellFormat> declared = RowAutoFixtures.Formats();

        for (int index = 0; index < declared.Count; index++)
        {
            parse.Styles.Resolve(index).ShouldBe(declared[index], $"cellXfs[{index}]");
        }
    }

    /// <summary>The named <c>…Xf</c> constants address the rows they claim to.</summary>
    /// <remarks>
    /// <c>RowAutoFixtures.CellFormats</c> is positional, so a row inserted above one of these would
    /// renumber every cell that addresses it and every sheet would still write valid markup. This is
    /// the one assertion that would notice.
    /// </remarks>
    [Fact]
    public void Each_named_index_states_what_its_name_claims()
    {
        IReadOnlyList<CellFormat> formats = RowAutoFixtures.Formats();

        // Index 0 is the Normal xf every unstyled cell takes: the Normal font, no alignment at all.
        formats[0].FontId.ShouldBe(0);
        Alignment(formats, 0).ShouldBe((false, false, 0));

        Alignment(formats, RowAutoFixtures.WrapXf).ShouldBe((true, false, 0));
        formats[RowAutoFixtures.WrapXf].FontId.ShouldBe(0);

        Alignment(formats, RowAutoFixtures.ShrinkXf).ShouldBe((false, true, 0));
        Alignment(formats, RowAutoFixtures.RotatedXf).ShouldBe((false, false, 45));
        Alignment(formats, RowAutoFixtures.StackedXf).ShouldBe((false, false, CellAlignment.StackedRotation));

        // The four probe rows address the four fonts of the grid, in the grid's own order.
        for (int font = 0; font < RowAutoFixtures.ProbeFonts.Count; font++)
        {
            (string family, double sizePt) = RowAutoFixtures.ProbeFonts[font];
            int fontId = formats[RowAutoFixtures.ProbeXf(font)].FontId;

            RowAutoFixtures.Fonts[fontId].ShouldBe((family, sizePt), $"probe font {font}");
            Alignment(formats, RowAutoFixtures.ProbeXf(font)).ShouldBe((false, false, 0), $"probe font {font}");
        }

        // The shrink row's font is the large one, which is what makes its assertion discriminating.
        RowAutoFixtures.Fonts[formats[RowAutoFixtures.ShrinkXf].FontId]
            .ShouldBe(("Calibri", RowAutoFixtures.ShrinkSizePt));
    }

    /// <summary>
    /// The probe grid the committed bytes carry is the one <see cref="RowAutoFixtures.ProbeRow"/>
    /// and <see cref="RowAutoFixtures.ProbeText"/> describe — one cell per row, and as many lines in
    /// it as the row's place in the grid says.
    /// </summary>
    /// <remarks>
    /// Read back through the real FS-01 parse rather than off the declaration, because OPEN-3's rig
    /// prints <em>these bytes</em>: a grid whose line counts were not what the table says would send
    /// a measurement of the wrong thing into an FS row.
    /// </remarks>
    [Fact]
    public void The_committed_probe_grid_is_the_families_sizes_and_line_counts_OPEN_3_asks_for()
    {
        Sheet probe = LayoutFixtureRun.Read(RowAutoFixtures.RowAutoMetrics)
            .Workbook.Sheets.Single(sheet => string.Equals(sheet.Name, RowAutoFixtures.ProbeSheet, StringComparison.Ordinal));

        probe.Rows.Count.ShouldBe(RowAutoFixtures.ProbeFonts.Count * RowAutoFixtures.ProbeLines);

        for (int font = 0; font < RowAutoFixtures.ProbeFonts.Count; font++)
        {
            for (int lines = 1; lines <= RowAutoFixtures.ProbeLines; lines++)
            {
                int index1 = RowAutoFixtures.ProbeRow(font, lines);
                Row row = probe.Rows.Single(candidate => candidate.Index1 == index1);

                // No stated height and no @customHeight: §3.2's own subject, and what makes every
                // height on this sheet the section's output rather than the file's.
                row.HeightPt.ShouldBeNull($"row {index1}");
                row.CustomHeight.ShouldBeFalse($"row {index1}");

                Cell cell = row.Cells.ShouldHaveSingleItem();
                cell.XfIndex.ShouldBe(RowAutoFixtures.ProbeXf(font), $"row {index1}");

                string text = cell.Value.ShouldBeOfType<CellValue.Text>().Value.Runs.ShouldHaveSingleItem().Text;
                text.ShouldBe(RowAutoFixtures.ProbeText(font, lines), $"row {index1}");
                text.Count(static character => character == '\n').ShouldBe(lines - 1, $"row {index1}");
            }
        }
    }

    private static (bool WrapText, bool ShrinkToFit, int TextRotation) Alignment(
        IReadOnlyList<CellFormat> formats,
        int index) =>
        (formats[index].Alignment.WrapText, formats[index].Alignment.ShrinkToFit, formats[index].Alignment.TextRotation);
}
