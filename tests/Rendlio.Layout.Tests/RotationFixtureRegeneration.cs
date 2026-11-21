using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The regeneration entry point for the two FS-03 §8.6 fixtures, and the checks that keep the
/// committed workbooks, their goldens and <see cref="RotationFixtures"/> in step.
/// </summary>
/// <remarks>
/// <para>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set — the same switch, and the same
/// reason, as <see cref="WrapShrinkFixtureRegeneration"/>: a self-updating oracle proves nothing.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~RotationFixtureRegeneration</code>
/// then review the diff, re-probe <c>spec/excel-verdicts.json</c> for any workbook whose bytes moved,
/// and commit. <b><c>-f net10.0</c> is not optional</b>: this project multi-targets, and without it
/// two test hosts write one <c>input.xlsx</c> concurrently with two runtimes' deflate tables.
/// </para>
/// <para>
/// <b>The golden is written from the workbook just written</b>, through the real FS-01 parse and the
/// engine, so <c>expected.ir.json</c> can never describe a declaration the committed bytes do not
/// carry. It is the canonical IR of FS-08 §6 and holds §12's layer 1, its clip frame and layer 6.
/// Both are goldens of the <b>flattened</b> page: §8.6 step 5 turns each angled run into one
/// <c>fillPath</c> of that run's glyph outlines and the sheet raises <b>W3017</b> once, so an
/// angled cell contributes path coordinates and only an unrotated control is still a <c>text</c>
/// op. That is why these two are the largest goldens in <c>LAY/</c> — the size half of FS-03's
/// OPEN-12 — and why a change to <see cref="Rendlio.Text.GlyphOutlineSource"/>, to a bundled
/// face's bytes, or to the shaper's placement moves them where a change to §8.6's arithmetic
/// alone would not.
/// </para>
/// </remarks>
public sealed class RotationFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_rotation_fixtures_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in RotationFixtures.All)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in RotationFixtures.All)
        {
            Directory.CreateDirectory(RepoPaths.Fixture(fixture));
            File.WriteAllBytes(RepoPaths.FixtureFile(fixture, "input.xlsx"), RotationFixtures.Workbook(fixture));
            File.WriteAllBytes(LayoutEngineRun.GoldenPath(fixture), LayoutEngineRun.Layout(fixture).Canonical);
        }
    }

    /// <summary>The committed bytes are the generator's, byte for byte.</summary>
    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in RotationFixtures.All)
        {
            string path = RepoPaths.FixtureFile(fixture, "input.xlsx");
            File.Exists(path).ShouldBeTrue(fixture);
            File.ReadAllBytes(path).ShouldBe(RotationFixtures.Workbook(fixture), fixture);
        }
    }

    /// <summary>Every committed golden is the canonical IR the engine produces from the committed workbook.</summary>
    [Theory]
    [InlineData(RotationFixtures.Rotation45)]
    [InlineData(RotationFixtures.RotationWrap)]
    public void The_committed_golden_is_the_canonical_IR_of_the_committed_workbook(string fixture)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);
        byte[] golden = File.ReadAllBytes(LayoutEngineRun.GoldenPath(fixture));

        run.Canonical.ShouldBe(golden, fixture);

        // The golden is its own canonical form and a valid IR 1.0 document (FS-08 §6, §7) — which is
        // what proves every text op's fontId addresses a face the document declares.
        IrJson.WriteUtf8(IrJson.ReadUtf8(golden)).ShouldBe(golden, fixture);
        IrValidator.Validate(run.Result.Ir).Errors.ShouldBeEmpty(fixture);
    }

    /// <summary>
    /// Two runs over one committed workbook serialize to the same bytes — FS-03 §1's determinism, and
    /// the double-run IR diff §8.6's DoD asks for.
    /// </summary>
    /// <remarks>
    /// §8.6's own reason for it is the angle: <c>cos</c> and <c>sin</c> reach the emitted geometry,
    /// and a run that took them from the platform's C runtime rather than from
    /// <see cref="DegreeTrig"/> would be free to differ between hosts. This assertion cannot see
    /// across hosts — <c>DegreeTrigTests</c> is what holds the table itself — but it does see a
    /// second reading inside one, which is where a memoised or carried-over angle would show.
    /// </remarks>
    [Theory]
    [InlineData(RotationFixtures.Rotation45)]
    [InlineData(RotationFixtures.RotationWrap)]
    public void Two_runs_over_one_workbook_serialize_alike(string fixture)
    {
        // Both runs build their own font resolver, so this also pins that the IrFontIds a run
        // assigns depend on the order the cells ask and not on anything carried between runs.
        LayoutEngineRun.Layout(fixture).Canonical.ShouldBe(LayoutEngineRun.Layout(fixture).Canonical, fixture);
    }

    /// <summary>Each fixture declares the sheets its <see cref="RotationFixtures.SheetNames"/> row names.</summary>
    [Fact]
    public void The_declared_sheet_names_are_the_workbooks_own()
    {
        foreach (string fixture in RotationFixtures.All)
        {
            RotationFixtures.Worksheets(fixture).Select(static sheet => sheet.Name)
                .ShouldBe(RotationFixtures.SheetNames(fixture), fixture);
        }
    }

    /// <summary>
    /// Every <c>cellXfs</c> index the generator names resolves, through the real FS-01 style read, to
    /// the <see cref="CellFormat"/> it declared beside the markup.
    /// </summary>
    /// <remarks>
    /// The declaration is two spellings of one thing — a record and an <c>xf</c> element — and this
    /// is what keeps them one. Without it a fixture could state <c>textRotation="91"</c> in the
    /// markup, declare 90 in the record, and pass every assertion below by asserting the wrong angle
    /// consistently.
    /// </remarks>
    [Fact]
    public void Every_declared_cell_format_is_what_the_style_read_resolves()
    {
        // One fixture is enough: both share the styles part.
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(RotationFixtures.Rotation45);
        IReadOnlyList<CellFormat> declared = RotationFixtures.Formats();

        for (int index = 0; index < declared.Count; index++)
        {
            parse.Styles.Resolve(index).ShouldBe(declared[index], $"cellXfs[{index}]");
        }
    }

    /// <summary>The named <c>…Xf</c> constants address the rows they claim to.</summary>
    /// <remarks>
    /// <c>RotationFixtures.CellFormats</c> is positional, so a row inserted above one of these would
    /// renumber every cell that addresses it and every sheet would still write valid markup. This is
    /// the one assertion that would notice.
    /// </remarks>
    [Fact]
    public void Each_named_index_states_the_rotation_its_name_claims()
    {
        IReadOnlyList<CellFormat> formats = RotationFixtures.Formats();

        Alignment(formats, RotationFixtures.UprightXf).ShouldBe((0, false));
        Alignment(formats, RotationFixtures.Rotate45Xf).ShouldBe((45, false));
        Alignment(formats, RotationFixtures.Rotate90Xf).ShouldBe((90, false));
        Alignment(formats, RotationFixtures.Rotate91Xf).ShouldBe((91, false));
        Alignment(formats, RotationFixtures.Rotate180Xf).ShouldBe((180, false));
        Alignment(formats, RotationFixtures.Rotate45WrapXf).ShouldBe((45, true));
        Alignment(formats, RotationFixtures.WrapXf).ShouldBe((0, true));

        // Index 0 is the Normal xf every unstyled cell takes, and states no alignment at all.
        Alignment(formats, 0).ShouldBe((0, false));
        formats[0].Alignment.Vertical.ShouldBe(VerticalAlignment.Bottom);

        // And the angled rows are addressed in the order AngledRotations lists them, which is what
        // lets a test walk the two lists together.
        RotationFixtures.AngledXfs
            .Select(index => formats[index].Alignment.TextRotation)
            .ShouldBe(RotationFixtures.AngledRotations);
    }

    private static (int TextRotation, bool WrapText) Alignment(IReadOnlyList<CellFormat> formats, int index) =>
        (formats[index].Alignment.TextRotation, formats[index].Alignment.WrapText);
}
