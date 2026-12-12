using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The two FS-10 facts the layout stage receives on <see cref="RenderOptions"/> and did not
/// before: <c>--sheets</c> (FS-03 §4.3) and <c>--title</c> (FS-08 §3's <c>meta.title</c>, read by
/// FS-07 §9), over the committed LAY fixtures.
/// </summary>
/// <remarks>
/// Fixture-driven rather than model-driven because both are about the whole run: a selection is
/// a claim about which sheets and in what order, and a title is a claim about the document the
/// sheets were assembled into. The hand-built model case that belongs beside its neighbours — a
/// hidden sheet named explicitly (FS-10 <b>OPEN-18</b>) — is in <see cref="LayoutEngineTests"/>,
/// where the visibility rule already lives.
/// </remarks>
public sealed class Fs10OptionsFixtureTests
{
    /// <summary>Four sheets, all four printing one page, in this workbook order.</summary>
    private const string FourSheets = "LAY/paper-orientation";

    /// <summary>Four one-page sheets and no header or footer — so layer 8 is empty.</summary>
    private const string FourPages = PaginationFixtures.Centering;

    [Fact]
    public void A_selection_lays_out_the_named_sheets_and_considers_no_other()
    {
        // FS-03 §4.3: "sheet selection and order come from FS-10 (--sheets …)". One name, so one
        // page map — FS-09's sheets[] lists what the run considered, and the other three were not.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(FourSheets, Options(sheets: ["Default"]));

        run.Result.PageMaps.ShouldBe([new SheetPageMap(3, "Default", Printed: true, PageCount: 1)]);
        run.Result.Ir.Pages.Count.ShouldBe(1);

        // The filter runs before §5 resolves a page setup, which is what this warning shows: the
        // UnknownCode sheet's paperSize="99" is W3001 on every run that considers it, and this run
        // does not. A filter applied after pagination would leave the warning behind.
        run.LayoutWarnings.ShouldBeEmpty();
        run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
    }

    [Fact]
    public void A_selection_is_read_in_workbook_order_whatever_order_it_is_written_in()
    {
        // §4.3 gives FS-10 the order and then states it: "all visible worksheets in workbook order".
        // ExplicitDimensions is sheet 2 and Default is sheet 3, so a selection naming them the other
        // way round still lays them out in that order — the walk is over the workbook and asks each
        // sheet whether the selection names it, never the reverse.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(
            FourSheets,
            Options(sheets: ["Default", "ExplicitDimensions"]));

        run.Result.PageMaps.ShouldBe(
        [
            new SheetPageMap(2, "ExplicitDimensions", Printed: true, PageCount: 1),
            new SheetPageMap(3, "Default", Printed: true, PageCount: 1),
        ]);

        // ExplicitDimensions is A4 portrait and Default is Letter portrait (§5.1), so the page order
        // is visible in the IR itself and not only in the maps beside it.
        Math.Round(run.Result.Ir.Pages[0].WidthPt, 2).ShouldBe(595.28);
        run.Result.Ir.Pages[1].WidthPt.ShouldBe(612.0);

        // And the row that makes the paragraph above a documented fallback rather than a ruling
        // taken in a code comment: FS-10 OPEN-18's half (b), cited from RenderOptions.Sheets and
        // from LayoutEngine's selection line, the way its half (a) is cited from the hidden-sheet
        // test next door. The question is a real one — §4.3 hands FS-10 "selection AND order",
        // §2 spends the word "filter", and §7.1 echoes the names as given, so the order stays in a
        // run's identity while this stage discards it — and what the row states as the fallback is
        // what the assertions above measure the run doing.
        string row = LayoutEngineTests.Fs10OpenRow18;

        row.ShouldContain("Whether the order the names are written in is an order");
        row.ShouldContain("the list selects and never orders");
    }

    [Fact]
    public void A_selection_naming_every_sheet_is_byte_identical_to_no_selection_at_all()
    {
        // The null default is FS-03 §4.3's "all visible worksheets", so naming all of them has to
        // reach the same document — which is the assertion that keeps the filter a filter. It is
        // also what says the four goldens of this front are unmoved by this option existing: a
        // filter that dropped, reordered or duplicated a sheet fails here on the canonical bytes
        // rather than on a count.
        string[] all = ["A4Landscape", "UnknownCode", "ExplicitDimensions", "Default"];

        LayoutEngineRunResult unfiltered = LayoutEngineRun.Layout(FourSheets);
        LayoutEngineRunResult named = LayoutEngineRun.Layout(FourSheets, Options(sheets: all));

        unfiltered.Result.PageMaps.Select(static map => map.SheetName).ShouldBe(all);
        named.Canonical.ShouldBe(unfiltered.Canonical);

        // And the run this front already had: today's options carry no selection.
        LayoutEngineRun.Options.Sheets.ShouldBeNull();
    }

    [Fact]
    public void The_title_is_carried_into_meta_verbatim_and_a_null_one_stays_null()
    {
        // FS-08 §3's meta.title, which FS-07 §9 rule 1 uses verbatim when it is non-null and whose
        // null is that section's "use the filename stem". Nothing is resolved here — the option is
        // the request, so the stage's job is to carry it.
        LayoutEngineRunResult titled = LayoutEngineRun.Layout(FourPages, Options(title: "Q3"));

        titled.Result.Ir.Meta.Title.ShouldBe("Q3");
        IrJson.Write(titled.Result.Ir).ShouldContain("\"title\": \"Q3\"");

        LayoutEngineRunResult untitled = LayoutEngineRun.Layout(FourPages);

        untitled.Result.Ir.Meta.Title.ShouldBeNull();
        IrJson.Write(untitled.Result.Ir).ShouldContain("\"title\": null");
        LayoutEngineRun.Options.Title.ShouldBeNull();

        // An empty title is a title of no characters, not an absent one: FS-08 §3 gives null one
        // meaning and a string another, and folding "" into null would be this stage deciding a
        // question FS-07 §9 owns.
        LayoutEngineRun.Layout(FourPages, Options(title: string.Empty)).Result.Ir.Meta.Title.ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    public void The_two_options_reach_the_same_document_under_a_foreign_culture(string culture)
    {
        // FS-00 §3 R4 over the two rows this front adds, both at once: a selection is compared
        // against sheet names and a title is carried into meta. The two runs are compared against
        // each other, so this states "the culture changes nothing" and no second copy of any rule.
        RenderOptions options = Options(
            sheets: ["Default", "ExplicitDimensions"],
            title: "Q3");

        byte[] baseline = InCulture("en-US", () => LayoutEngineRun.Layout(FourSheets, options).Canonical);
        byte[] foreign = InCulture(culture, () => LayoutEngineRun.Layout(FourSheets, options).Canonical);

        foreign.ShouldBe(baseline);
    }

    /// <summary>Runs <paramref name="body"/> under a named culture, then restores the previous one.</summary>
    /// <param name="culture">The culture's name.</param>
    /// <param name="body">The run.</param>
    /// <returns>What <paramref name="body"/> returned.</returns>
    /// <remarks>
    /// The self-check is the one the sibling culture classes in this project carry and for their
    /// reason: <see cref="CultureInfo.CurrentCulture"/> is ambient to this execution context alone,
    /// so a concurrent collection is unaffected — but under an <c>InvariantGlobalization</c> build
    /// every named culture collapses to the invariant one and a test comparing two identical runs
    /// would pass forever. Asserting how each arm spells 1.5 is what stops that: this project opts
    /// out of the repo-wide setting (see its csproj), and this is where the opt-out is felt.
    /// </remarks>
    private static T InCulture<T>(string culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            if (string.Equals(culture, "en-US", StringComparison.Ordinal))
            {
                1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1.5");
            }
            else
            {
                1.5.ToString(CultureInfo.CurrentCulture).ShouldNotBe("1.5", customMessage: culture);
            }

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// The fixtures' standing options (<see cref="LayoutEngineRun.Options"/>) with one or more of
    /// the two later rows set.
    /// </summary>
    /// <remarks>
    /// Written out rather than expressed as a <c>with</c>: <see cref="RenderOptions"/> validates in
    /// its constructor, so its properties are get-only and a <c>with</c> would have to bypass the
    /// guard to exist.
    /// </remarks>
    /// <param name="sheets">FS-10's <c>--sheets</c>, or <see langword="null"/> for §4.3's default.</param>
    /// <param name="title">FS-10's <c>--title</c>, or <see langword="null"/>.</param>
    /// <returns>The options.</returns>
    private static RenderOptions Options(
        IReadOnlyList<string>? sheets = null,
        string? title = null) => new(
        LayoutEngineRun.Options.Deterministic,
        LayoutEngineRun.Options.ReferenceDateTime,
        LayoutEngineRun.Options.Culture,
        LayoutEngineRun.Options.InputFileName,
        sheets,
        title);
}
