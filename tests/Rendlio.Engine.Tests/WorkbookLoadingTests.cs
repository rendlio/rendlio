using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-00 §3 stages 1–2 as the shared loader runs them, held to the one thing no pipeline test can
/// see on its own: that the tables it hands back beside the model are the tables the rest of the
/// tree already reads.
/// </summary>
/// <remarks>
/// <para>
/// The sequence itself is asserted by its consumers — <see cref="WorkbookInspectionTests"/> drives
/// it through <see cref="ConversionEngine.Convert"/> and <c>PARSE/cli-diagnose</c>'s committed
/// report is its byte-level oracle. What is left over, and what is here, is the half of the loader
/// a diagnose discards: the style table and the theme, which <see cref="WorkbookInspection"/> never
/// reads and which the layout stage takes as its own inputs.
/// </para>
/// <para>
/// <b>The comparison is against the other reader, not against a transcription.</b> The golden-IR
/// path builds its style table in <c>tests/Rendlio.Layout.Tests/LayoutFixtureRun.cs</c>, from the
/// same two <c>Rendlio.Ooxml</c> calls in the same order; that project references no engine
/// assembly, so those two calls are made again below rather than borrowed. A hand-written table of
/// expected numbers would pass whichever reader changed.
/// </para>
/// </remarks>
public sealed class WorkbookLoadingTests
{
    /// <summary>
    /// Three fonts, a workbook number format and twenty-nine <c>cellXfs</c> — enough shape that
    /// "the same table" is a claim, and nothing like <see cref="StyleTable.Synthetic"/>'s one slot.
    /// </summary>
    private const string StyledFixture = "LAY/indent-units";

    /// <summary>
    /// FS-01 §6.4's theme fixture: three of its font records take their typeface from the theme's
    /// <c>fontScheme</c>, and its <c>a:ea</c> / <c>a:cs</c> faces are decoys. See its README.
    /// </summary>
    private const string ThemedFixture = "STY/fonts-theme-scheme";

    [Fact]
    public void The_loader_hands_back_the_style_table_the_layout_path_reads()
    {
        StyleTable loaded = Load(StyledFixture).Styles;
        StyleTable layout = LayoutPathStyles(StyledFixture);

        loaded.FontCount.ShouldBe(layout.FontCount);
        loaded.FontCount.ShouldBe(3, "the fixture's styles.xml declares three, and Synthetic has one.");
        loaded.Fonts.ShouldBe(layout.Fonts);
        loaded.NormalStyle.ShouldBe(layout.NormalStyle);
        loaded.NormalStyle.ShouldBe(new NamedCellStyle("Normal", 0, StyleTable.NormalBuiltInId));
        loaded.DefaultFontId.ShouldBe(layout.DefaultFontId);
        loaded.CellFormats.Count.ShouldBe(layout.CellFormats.Count);
    }

    [Fact]
    public void The_theme_reaches_the_style_read_and_leaves_with_the_model()
    {
        LoadedWorkbook loaded = Load(ThemedFixture);

        loaded.Theme.ShouldNotBeNull("the fixture carries xl/theme/theme1.xml.");

        // FS-01 §6.4: `scheme` replaces the typeface with the theme's major/minor *latin* face. It
        // can only do that if the theme was read first and handed to the style reader — which is
        // the one ordering in the loader's sequence that a font name can falsify. Records 1 and 2
        // each state a competing `name` of their own, so a loader that read the styles with no
        // theme comes back holding "RendlioStatedFace"; one that took the wrong slot comes back
        // holding the "RendlioScriptDecoy" the theme's ea/cs faces are.
        loaded.Styles.Fonts[1].Name.ShouldBe("RendlioMajorLatin");
        loaded.Styles.Fonts[2].Name.ShouldBe("RendlioMinorLatin");
        loaded.Styles.Fonts.ShouldNotContain(font => font.Name == "RendlioScriptDecoy");
    }

    [Fact]
    public void The_model_is_the_whole_workbook_and_the_formula_facts_come_with_it()
    {
        LoadedWorkbook loaded = Load(StyledFixture);

        // `ReadWithParts` names the sheets; their rows exist only because the loader went on to
        // stream each worksheet part, so a sequence that stopped at the workbook part comes back
        // with sheets and no content.
        loaded.Workbook.Sheets.ShouldNotBeEmpty();
        loaded.Workbook.Sheets[0].Rows.ShouldNotBeEmpty();

        loaded.WorkbookPart.ShouldBe("xl/workbook.xml");
        loaded.Formulas.RecalcMode.ShouldBe(RecalcMode.Off, "FS-11 §2.1: M1 reads cached values.");
    }

    [Fact]
    public void The_package_survives_the_load_because_the_caller_owns_it()
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(Input(StyledFixture), governor);

        WorkbookLoading.Load(package, governor, new ReportBuilder(EngineWarnings.Messages));

        // The loader is handed a container it does not own, so that a pipeline with more to read
        // out of it keeps the handle it already has rather than walking the same bytes twice. Only
        // a caller can observe that, and only after the call returns, so it is pinned here instead
        // of left to the prose. Both probes throw ObjectDisposedException on a disposed package
        // (GuardedPackage.TryGetPart, .OpenPart) — that is what makes them discriminating: a loader
        // that grew a `using` of its own reds this test rather than the pipeline that adopts it.
        package.TryGetPart("xl/workbook.xml", out OpcPart? part).ShouldBeTrue();

        using MemoryStream bytes = package.OpenPart(part.ShouldNotBeNull());
        bytes.Length.ShouldBeGreaterThan(0, "the part is still readable, not merely still named.");
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(Input(StyledFixture), governor);
        var report = new ReportBuilder(EngineWarnings.Messages);

        Should.Throw<ArgumentNullException>(() => WorkbookLoading.Load(null!, governor, report));
        Should.Throw<ArgumentNullException>(() => WorkbookLoading.Load(package, null!, report));
        Should.Throw<ArgumentNullException>(() => WorkbookLoading.Load(package, governor, null!));
    }

    private static string Input(string fixture) =>
        Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    private static LoadedWorkbook Load(string fixture)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(Input(fixture), governor);

        return WorkbookLoading.Load(package, governor, new ReportBuilder(EngineWarnings.Messages));
    }

    /// <summary>
    /// The two calls <c>LayoutFixtureRun.Parse</c> makes to build the table the LAY goldens are
    /// resolved against, in its order: theme first, then styles against it.
    /// </summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The style table that path produces.</returns>
    private static StyleTable LayoutPathStyles(string fixture)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(Input(fixture), governor);

        var report = new ReportBuilder(EngineWarnings.Messages);
        var graph = OpcPartGraph.Build(package, governor, report);
        ResolvedTheme? theme = ThemeReader.Read(package, graph, governor, report);

        return StyleTableReader.Read(package, graph, governor, report, theme);
    }
}
