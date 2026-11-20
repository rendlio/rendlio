using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The regeneration entry point for <c>spec/fixtures/LAY/rotation-stacked</c>, and the checks that
/// keep the committed workbook, its golden and <see cref="StackedFixtures"/> in step.
/// </summary>
/// <remarks>
/// <para>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set — the same switch and the same
/// reason as <see cref="RotationFixtureRegeneration"/>: a self-updating oracle proves nothing.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~StackedFixtureRegeneration</code>
/// then review the diff, re-probe <c>spec/excel-verdicts.json</c> for the workbook, and commit.
/// <b><c>-f net10.0</c> is not optional</b>: this project multi-targets, and without it two test
/// hosts write one <c>input.xlsx</c> concurrently with two runtimes' deflate tables.
/// </para>
/// <para>
/// <b>The golden is written from the workbook just written</b>, through the real FS-01 parse and the
/// engine, so <c>expected.ir.json</c> can never describe a declaration the committed bytes do not
/// carry. It is the canonical IR of FS-08 §6 and holds §12's layer 1, its clip frame and layer 6 —
/// which here means <c>text</c> ops and FS-06 §8's decoration <c>fillRect</c>s interleaved after the
/// runs they cross.
/// </para>
/// </remarks>
public sealed class StackedFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_stacked_fixture_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in StackedFixtures.All)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in StackedFixtures.All)
        {
            Directory.CreateDirectory(RepoPaths.Fixture(fixture));
            File.WriteAllBytes(RepoPaths.FixtureFile(fixture, "input.xlsx"), StackedFixtures.Workbook(fixture));
            File.WriteAllBytes(LayoutEngineRun.GoldenPath(fixture), LayoutEngineRun.Layout(fixture).Canonical);
        }
    }

    /// <summary>The committed bytes are the generator's, byte for byte.</summary>
    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in StackedFixtures.All)
        {
            string path = RepoPaths.FixtureFile(fixture, "input.xlsx");
            File.Exists(path).ShouldBeTrue(fixture);
            File.ReadAllBytes(path).ShouldBe(StackedFixtures.Workbook(fixture), fixture);
        }
    }

    /// <summary>The committed golden is the canonical IR the engine produces from the committed workbook.</summary>
    [Theory]
    [InlineData(StackedFixtures.RotationStacked)]
    public void The_committed_golden_is_the_canonical_IR_of_the_committed_workbook(string fixture)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);
        byte[] golden = File.ReadAllBytes(LayoutEngineRun.GoldenPath(fixture));

        run.Canonical.ShouldBe(golden, fixture);

        // The golden is its own canonical form and a valid IR 1.0 document (FS-08 §6, §7) — which is
        // what proves every text op's fontId addresses a face the document declares, and every
        // decoration rect a finite rectangle FS-08 §7 accepts.
        IrJson.WriteUtf8(IrJson.ReadUtf8(golden)).ShouldBe(golden, fixture);
        IrValidator.Validate(run.Result.Ir).Errors.ShouldBeEmpty(fixture);
    }

    /// <summary>
    /// Two runs over the committed workbook serialize to the same bytes — FS-03 §1's determinism, and
    /// the double-run IR diff this front's DoD asks for.
    /// </summary>
    /// <remarks>
    /// §8.6's stacked branch has its own reason for wanting it beside the angled fixtures'. A stack
    /// is shaped cluster by cluster, so it makes one HarfBuzz call per grapheme cluster where a
    /// horizontal line makes one per run, and FS-06 §9's baseline is <c>k × pitch</c> from a first
    /// baseline rather than an accumulation — a run that carried a pen or a memo between clusters,
    /// or between cells, would drift here first and by the smallest amount. Both runs build their own
    /// font resolver, so this also pins that the <c>IrFontId</c>s a run assigns depend on the order
    /// the cells ask and not on anything carried between runs.
    /// </remarks>
    [Theory]
    [InlineData(StackedFixtures.RotationStacked)]
    public void Two_runs_over_one_workbook_serialize_alike(string fixture) =>
        LayoutEngineRun.Layout(fixture).Canonical.ShouldBe(LayoutEngineRun.Layout(fixture).Canonical, fixture);

    /// <summary>The fixture declares the sheets its <see cref="StackedFixtures.SheetNames"/> row names.</summary>
    [Fact]
    public void The_declared_sheet_names_are_the_workbooks_own()
    {
        foreach (string fixture in StackedFixtures.All)
        {
            StackedFixtures.Worksheets(fixture).Select(static sheet => sheet.Name)
                .ShouldBe(StackedFixtures.SheetNames(fixture), fixture);
        }
    }

    /// <summary>
    /// Every <c>cellXfs</c> and <c>fonts</c> index the generator names resolves, through the real
    /// FS-01 style read, to the record it declared beside the markup.
    /// </summary>
    /// <remarks>
    /// The declaration is two spellings of one thing — a record and an element — and this is what
    /// keeps them one. Without it the markup could state <c>u val="singleAccounting"</c> while the
    /// record declared <c>Single</c>, and every assertion below would pass by asserting the wrong
    /// kind consistently.
    /// </remarks>
    [Fact]
    public void Every_declared_format_and_font_is_what_the_style_read_resolves()
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(StackedFixtures.RotationStacked);

        IReadOnlyList<CellFormat> formats = StackedFixtures.Formats();
        for (int index = 0; index < formats.Count; index++)
        {
            parse.Styles.Resolve(index).ShouldBe(formats[index], $"cellXfs[{index}]");
        }

        IReadOnlyList<FontRecord> fonts = StackedFixtures.FontRecords();
        for (int index = 0; index < fonts.Count; index++)
        {
            parse.Styles.ResolveFont(index).ShouldBe(fonts[index], $"fonts[{index}]");
        }
    }

    /// <summary>The named <c>…Xf</c> and <c>…Font</c> constants address the rows they claim to.</summary>
    /// <remarks>
    /// Both arrays are positional, so a row inserted above one of these would renumber every cell
    /// that addresses it and the workbook would still be valid markup. This is the one assertion that
    /// would notice.
    /// </remarks>
    [Fact]
    public void Each_named_index_states_what_its_name_claims()
    {
        IReadOnlyList<FontRecord> fonts = StackedFixtures.FontRecords();

        Decoration(fonts, StackedFixtures.PlainFont).ShouldBe((UnderlineKind.None, false));
        Decoration(fonts, StackedFixtures.SingleFont).ShouldBe((UnderlineKind.Single, false));
        Decoration(fonts, StackedFixtures.AccountingFont).ShouldBe((UnderlineKind.SingleAccounting, false));
        Decoration(fonts, StackedFixtures.StrikeFont).ShouldBe((UnderlineKind.None, true));

        IReadOnlyList<CellFormat> formats = StackedFixtures.Formats();

        Shape(formats, StackedFixtures.StackedXf)
            .ShouldBe((255, HorizontalAlignment.General, VerticalAlignment.Top, 0, false, StackedFixtures.PlainFont));
        Shape(formats, StackedFixtures.StackedCenterXf)
            .ShouldBe((255, HorizontalAlignment.Center, VerticalAlignment.Top, 0, false, StackedFixtures.PlainFont));
        Shape(formats, StackedFixtures.StackedRightXf)
            .ShouldBe((255, HorizontalAlignment.Right, VerticalAlignment.Top, 0, false, StackedFixtures.PlainFont));
        Shape(formats, StackedFixtures.StackedMiddleXf)
            .ShouldBe((255, HorizontalAlignment.General, VerticalAlignment.Center, 0, false, StackedFixtures.PlainFont));
        Shape(formats, StackedFixtures.StackedBottomXf)
            .ShouldBe((255, HorizontalAlignment.General, VerticalAlignment.Bottom, 0, false, StackedFixtures.PlainFont));
        Shape(formats, StackedFixtures.StackedIndentXf)
            .ShouldBe((255, HorizontalAlignment.Left, VerticalAlignment.Top, StackedFixtures.IndentUnits, false, StackedFixtures.PlainFont));
        Shape(formats, StackedFixtures.UnderlineXf)
            .ShouldBe((0, HorizontalAlignment.General, VerticalAlignment.Top, 0, false, StackedFixtures.SingleFont));
        Shape(formats, StackedFixtures.AccountingIndentXf)
            .ShouldBe((0, HorizontalAlignment.Left, VerticalAlignment.Top, StackedFixtures.IndentUnits, false, StackedFixtures.AccountingFont));
        Shape(formats, StackedFixtures.StrikeXf)
            .ShouldBe((0, HorizontalAlignment.General, VerticalAlignment.Top, 0, false, StackedFixtures.StrikeFont));
        Shape(formats, StackedFixtures.StackedUnderlineXf)
            .ShouldBe((255, HorizontalAlignment.General, VerticalAlignment.Top, 0, false, StackedFixtures.SingleFont));
        Shape(formats, StackedFixtures.WrappedUnderlineXf)
            .ShouldBe((0, HorizontalAlignment.General, VerticalAlignment.Top, 0, true, StackedFixtures.SingleFont));

        // Index 0 is the Normal xf every unstyled cell takes, and states no alignment at all.
        Shape(formats, 0)
            .ShouldBe((0, HorizontalAlignment.General, VerticalAlignment.Bottom, 0, false, StackedFixtures.PlainFont));
    }

    private static (UnderlineKind Underline, bool Strike) Decoration(IReadOnlyList<FontRecord> fonts, int index) =>
        (fonts[index].Underline, fonts[index].Strike);

    private static (int TextRotation, HorizontalAlignment Horizontal, VerticalAlignment Vertical, int Indent, bool WrapText, int FontId)
        Shape(IReadOnlyList<CellFormat> formats, int index) =>
        (formats[index].Alignment.TextRotation,
            formats[index].Alignment.Horizontal,
            formats[index].Alignment.Vertical,
            formats[index].Alignment.Indent,
            formats[index].Alignment.WrapText,
            formats[index].FontId);
}
