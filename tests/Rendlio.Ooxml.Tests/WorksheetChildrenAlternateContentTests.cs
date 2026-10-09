using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §2.3's markup-compatibility filter composed with §3's two sibling-owned children —
/// <c>mergeCells</c> (§4.7) and the six print elements (§4.10), which
/// <see cref="WorksheetChildren"/> claims out of the streamed pass's default arm.
/// </summary>
/// <remarks>
/// <para><c>AlternateContentTests</c> pins which branch wins, and
/// <c>AlternateContentNavigationTests</c> pins that the splice is invisible to the navigation
/// primitives — <see cref="System.Xml.XmlReader.Skip"/> and
/// <see cref="System.Xml.XmlReader.ReadSubtree"/> — which the filter does not override and rebuilds
/// out of <see cref="System.Xml.XmlReader.Depth"/>. Neither side runs a reader that <em>claims</em>
/// an element inside a branch: these two children are the first ones that consume a subtree of
/// their own and then hand the cursor back, and <see cref="WorksheetChildren.Read"/>'s contract —
/// "has consumed the element and left the reader on its end tag" — is a statement about a depth the
/// filter is rewriting for as long as the branch is open. The composition was covered by neither
/// suite, so it is covered here.</para>
/// <para>§2.3 makes an <c>mc:AlternateContent</c> ordinary in-contract input rather than a hostile
/// shape, which is why every assertion below is about the model and not about a warning: a rejected
/// <c>mc:Choice</c> with an <c>mc:Fallback</c> beside it is not a deviation and reports nothing.</para>
/// </remarks>
public sealed class WorksheetChildrenAlternateContentTests
{
    /// <summary>
    /// A prefix <see cref="TestPackage.WithWorksheetBody"/> declares and
    /// <see cref="OoxmlNamespaces.Understood"/> does not hold, so a <c>mc:Choice</c> requiring it
    /// is rejected and the <c>mc:Fallback</c> beside it carries the content.
    /// </summary>
    private const string Unsatisfiable = "foo";

    /// <summary>
    /// A prefix the same root declares and <see cref="OoxmlNamespaces.Understood"/> does hold, so
    /// a <c>mc:Choice</c> requiring it wins and the <c>mc:Fallback</c> beside it is never read.
    /// </summary>
    private const string Satisfiable = "mc";

    [Fact]
    public void Merges_inside_a_taken_fallback_reach_the_sheet()
    {
        // The plain case first, because everything below assumes it: §4.7's element is claimed from
        // inside a spliced branch exactly as it is claimed at the top level. The rejected branch's
        // range is the assertion's other half — a filter that let both branches through would leave
        // two accepted merges rather than one.
        WorksheetRunResult run = Run(Alternate(Unsatisfiable, Merges("A1:B2"), Merges("C3:D4")));

        A1Text.Ranges(run.Only.Sheet.Merges).ShouldBe(["C3:D4"]);
        run.Has(ParseWarnings.OverlappingMergedRange).ShouldBeFalse();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Print_markup_inside_a_taken_fallback_reaches_the_carrier()
    {
        // §4.10's carrier assembled entirely from inside a branch, including the one member read out
        // of an element's *text* rather than an attribute: XmlText.Read is the primitive
        // AlternateContentNavigationTests does not cover, and a header the file states is the
        // difference between FS-03 §11.1 tokenising something and tokenising nothing.
        WorksheetRunResult run = Run(
            Alternate(
                Unsatisfiable,
                """<pageMargins left="9"/><pageSetup orientation="portrait" scale="10"/>""",
                """<pageMargins left="0.5"/><pageSetup orientation="landscape" scale="85"/>"""
                    + "<headerFooter><oddHeader>&amp;CFallback</oddHeader></headerFooter>"));

        PrintSettings print = run.Only.Sheet.Print.ShouldNotBeNull();
        print.PageMargins.ShouldNotBeNull().Left.ShouldBe(0.5);
        print.PageSetup.ShouldNotBeNull().Orientation.ShouldBe("landscape");
        print.PageSetup.ShouldNotBeNull().Scale.ShouldBe(85);
        print.HeaderFooter.ShouldNotBeNull().OddHeader.ShouldBe("&CFallback");
    }

    [Fact]
    public void An_understood_choice_wins_and_its_children_are_the_ones_read()
    {
        // The other direction, so neither test above can pass by reading whichever branch comes
        // last: the same two children, with the branch that wins swapped.
        WorksheetRunResult run = Run(
            Alternate(
                Satisfiable,
                Merges("C3:D4") + """<pageSetup scale="42"/>""",
                Merges("A1:B2") + """<pageSetup scale="7"/>"""));

        A1Text.Ranges(run.Only.Sheet.Merges).ShouldBe(["C3:D4"]);
        run.Only.Sheet.Print.ShouldNotBeNull().PageSetup.ShouldNotBeNull().Scale.ShouldBe(42);
    }

    [Fact]
    public void A_claimed_child_ending_a_branch_leaves_the_pass_on_the_next_sibling()
    {
        // The composition this file exists for. `mergeCells` is the branch's *last* element, so the
        // cursor the merge reader hands back is one the filter is about to splice out; the pass then
        // has to arrive at the two children written after the wrapper. A claiming reader that
        // returned one node early or one node late would drop them — or walk into the wrapper's tail
        // and read it as the sheet's own content.
        //
        // Both readers are asserted on both sides of the boundary: the carrier is assembled from a
        // `pageMargins` inside the branch and a `printOptions` outside it, and the accepted merges
        // hold one range from each side, in document order.
        WorksheetRunResult run = Run(
            Alternate(Unsatisfiable, Merges("E5:F6"), """<pageMargins left="0.25"/>""" + Merges("A1:B2"))
                + """<printOptions gridLines="1"/>"""
                + Merges("C3:D4"));

        PrintSettings print = run.Only.Sheet.Print.ShouldNotBeNull();
        print.PageMargins.ShouldNotBeNull().Left.ShouldBe(0.25);
        print.PrintOptions.ShouldNotBeNull().Gridlines.ShouldBe(true);
        A1Text.Ranges(run.Only.Sheet.Merges).ShouldBe(["A1:B2", "C3:D4"]);
    }

    [Fact]
    public void The_overlap_rule_is_spent_across_a_splice_boundary()
    {
        // §4.7's rule is stated against "a previously accepted merge" on this sheet, and
        // WorksheetChildren holds one reader per worksheet part precisely so that set spans the
        // whole document. A branch boundary is the one place that could quietly reset it — the
        // overlap below is observable only if the range accepted before the wrapper is still in the
        // set when the branch's element is read.
        WorksheetRunResult run = Run(
            Merges("A1:B2") + Alternate(Unsatisfiable, Merges("X1:X1"), Merges("B2:C3")));

        A1Text.Ranges(run.Only.Sheet.Merges).ShouldBe(["A1:B2"]);
        run.Count(ParseWarnings.OverlappingMergedRange).ShouldBe(1);

        // The warning quotes the @ref the file wrote inside the branch, not the one it rejected.
        run.Warning(ParseWarnings.OverlappingMergedRange).Message
            .ShouldBe("Overlapping merged range B2:C3 dropped.");
    }

    [Fact]
    public void The_fitToPage_grandchild_is_read_inside_a_taken_branch()
    {
        // §3's `sheetPr/pageSetUpPr/@fitToPage`, which the pass reads itself — matched by
        // `Inside("sheetPr")` against the depth-1 element it last opened. A splice rewrites the
        // depth that bookkeeping runs on, and this flag is the one member of §4.10's carrier that
        // does not come from the print reader at all, so it is the member a confused open-child
        // would lose without anything else on the carrier changing.
        WorksheetRunResult run = Run(
            Alternate(
                Unsatisfiable,
                """<sheetPr><pageSetUpPr fitToPage="0"/></sheetPr>""",
                """<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>"""));

        run.Only.Sheet.Print.ShouldNotBeNull();
        run.FitToPage.ShouldBe(true);
    }

    /// <summary>One <c>mc:AlternateContent</c> with a <c>mc:Choice</c> and a <c>mc:Fallback</c>.</summary>
    /// <param name="requires">
    /// The <c>@Requires</c> prefix — <see cref="Unsatisfiable"/> to have the Fallback carry the
    /// content, <see cref="Satisfiable"/> to have the Choice win.
    /// </param>
    /// <param name="choice">The Choice's content.</param>
    /// <param name="fallback">The Fallback's content.</param>
    /// <returns>The markup, as a child of the <c>worksheet</c> element.</returns>
    private static string Alternate(string requires, string choice, string fallback) =>
        $"""<mc:AlternateContent><mc:Choice Requires="{requires}">{choice}</mc:Choice>"""
        + $"<mc:Fallback>{fallback}</mc:Fallback></mc:AlternateContent>";

    /// <summary>One <c>mergeCells</c> element, with a truthful <c>@count</c>.</summary>
    /// <param name="references">The <c>@ref</c> of each child, in document order.</param>
    /// <returns>The markup.</returns>
    private static string Merges(params string[] references) =>
        $"""<mergeCells count="{references.Length}">"""
        + string.Concat(references.Select(static reference => $"""<mergeCell ref="{reference}"/>"""))
        + "</mergeCells>";

    private static WorksheetRunResult Run(string worksheetBody) =>
        WorksheetRun.Build(TestPackage.WithWorksheetBody("<sheetData/>" + worksheetBody));
}
