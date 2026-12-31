using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The regeneration entry point for the three FS-03 §11 fixtures, and the checks that keep the
/// committed workbooks, their goldens and <see cref="HeaderFooterFixtures"/> in step.
/// </summary>
/// <remarks>
/// <para>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set — the same switch, and the same
/// reason, as <see cref="PaginationFixtureRegeneration"/>: a self-updating oracle proves nothing.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --filter FullyQualifiedName~HeaderFooterFixtureRegeneration</code>
/// then review the diff, re-probe <c>spec/excel-verdicts.json</c> for any workbook whose bytes moved,
/// and commit.
/// </para>
/// <para>
/// <b>The golden is written from the workbook just written</b>, through the real FS-01 parse and the
/// engine, so <c>expected.ir.json</c> can never describe a declaration the committed bytes do not
/// carry. Unlike the §6 goldens these are not layer-1-only pages: a header or a footer is on every page
/// with a header or footer, so the golden pins each run's glyphs, position, size, colour and font.
/// </para>
/// <para>
/// <b>These pages are not h/f-only, and the premise that they were has expired.</b> It was true while
/// §12's body layers were unimplemented, and it is what let these goldens be minted before §8 landed.
/// The three workbooks put descriptive labels in their cells, so RE-622's layer 6 now draws inside
/// the body clip on every page and the goldens were regenerated over it. A golden here therefore
/// moves whenever a body layer lands — layers 3, 4 and 7 are still to come — which is not churn but
/// the point: it is what makes it a full-IR golden rather than a header/footer one.
/// </para>
/// </remarks>
public sealed class HeaderFooterFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_header_footer_fixtures_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in HeaderFooterFixtures.All)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in HeaderFooterFixtures.All)
        {
            Directory.CreateDirectory(RepoPaths.Fixture(fixture));
            File.WriteAllBytes(RepoPaths.FixtureFile(fixture, "input.xlsx"), HeaderFooterFixtures.Workbook(fixture));
            File.WriteAllBytes(LayoutEngineRun.GoldenPath(fixture), LayoutEngineRun.Layout(fixture).Canonical);
        }
    }

    /// <summary>The committed bytes are the generator's, byte for byte.</summary>
    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in HeaderFooterFixtures.All)
        {
            string path = RepoPaths.FixtureFile(fixture, "input.xlsx");
            File.Exists(path).ShouldBeTrue(fixture);
            File.ReadAllBytes(path).ShouldBe(HeaderFooterFixtures.Workbook(fixture), fixture);
        }
    }

    /// <summary>Every committed golden is the canonical IR the engine produces from the committed workbook.</summary>
    [Theory]
    [InlineData(HeaderFooterFixtures.FieldCodes)]
    [InlineData(HeaderFooterFixtures.Variants)]
    [InlineData(HeaderFooterFixtures.AlignMargins)]
    public void The_committed_golden_is_the_canonical_IR_of_the_committed_workbook(string fixture)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);
        byte[] golden = File.ReadAllBytes(LayoutEngineRun.GoldenPath(fixture));

        run.Canonical.ShouldBe(golden, fixture);

        // The golden is its own canonical form and a valid IR 1.0 document (FS-08 §6, §7), and it
        // is not a layer-1-only page: a header or a footer is in it.
        IrJson.WriteUtf8(IrJson.ReadUtf8(golden)).ShouldBe(golden, fixture);
        IrValidator.Validate(run.Result.Ir).Errors.ShouldBeEmpty(fixture);
        run.Result.Ir.Pages.ShouldAllBe(static page => page.Ops.Count > PageAssembly.FrameOpCount);
        run.Result.Ir.Fonts.ShouldNotBeEmpty(fixture);
    }

    /// <summary>Every fixture directory carries the files <c>gen-features</c> REG004 and REG005 look for.</summary>
    [Fact]
    public void Every_fixture_directory_is_complete()
    {
        foreach (string fixture in HeaderFooterFixtures.All)
        {
            File.Exists(RepoPaths.FixtureFile(fixture, "input.xlsx")).ShouldBeTrue(fixture);
            File.Exists(RepoPaths.FixtureFile(fixture, "README.md")).ShouldBeTrue(fixture);
            File.Exists(RepoPaths.FixtureFile(fixture, "expected.ir.json")).ShouldBeTrue(fixture);
        }
    }

    /// <summary>The declaration and the parse agree on what each workbook holds — the header/footer facts above all.</summary>
    [Theory]
    [InlineData(HeaderFooterFixtures.FieldCodes)]
    [InlineData(HeaderFooterFixtures.Variants)]
    [InlineData(HeaderFooterFixtures.AlignMargins)]
    public void The_parsed_workbook_is_the_declared_one(string fixture)
    {
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(fixture);
        IReadOnlyList<Sheet> declared = HeaderFooterFixtures.Worksheets(fixture);

        run.ParseReport.Warnings.ShouldBeEmpty(fixture);
        run.Workbook.Sheets.Select(static sheet => sheet.Name).ShouldBe(HeaderFooterFixtures.SheetNames(fixture));
        run.Workbook.DefinedNames.Select(static name => (name.Name, name.LocalSheetId, name.Text))
            .ShouldBe(HeaderFooterFixtures.DefinedNames(fixture).Select(static name => (name.Name, name.LocalSheetId, name.Text)));

        for (int index = 0; index < declared.Count; index++)
        {
            Sheet parsed = run.Workbook.Sheets[index];
            parsed.Rows.Select(static row => row.Index1).ShouldBe(declared[index].Rows.Select(static row => row.Index1), fixture);
            parsed.Format.DefaultRowHeightPt.ShouldBe(HeaderFooterFixtures.DefaultRowHeightPt);

            PrintSettings print = parsed.Print.ShouldNotBeNull(fixture);
            PrintSettings expected = declared[index].Print!;
            print.PageSetup!.PaperSize.ShouldBe(9);
            print.PageSetup.FirstPageNumber.ShouldBe(expected.PageSetup!.FirstPageNumber);
            print.PageSetup.UseFirstPageNumber.ShouldBe(expected.PageSetup.UseFirstPageNumber);
            print.PageMargins.ShouldBe(expected.PageMargins);

            // The whole carrier, string for string — the raw strings are the fixture's subject, and
            // §11.1 rule 9's line break has to have survived the round trip as a LF.
            print.HeaderFooter.ShouldBe(expected.HeaderFooter, fixture);
        }
    }
}
