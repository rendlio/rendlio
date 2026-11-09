using Rendlio.Ir;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07 §10.4 over <c>spec/fixtures/PNG/pattern-naming</c> — the two questions the fixture exists
/// for: what the default pattern calls each page of a multi-page document, and what a pattern
/// without <c>{page}</c> earns against one.
/// </summary>
/// <remarks>
/// <para>
/// Both read the page count out of the committed <c>input.ir.json</c> rather than restating it, so
/// a fixture edited down to two pages reddens here instead of quietly asserting a smaller rule than
/// the one the README describes. That is also why <see cref="Fixture_IsTheDocumentItsReadmeDescribes"/>
/// exists: the two below would still pass over a document whose pages had lost what tells them
/// apart, and a naming rule asserted over indistinguishable pages promises nothing.
/// </para>
/// <para>
/// The rest of §10.4 — the other token spellings, the single-page branch, the unpadded page number,
/// the unknown-token refusal — needs no document and is in <see cref="PngNamePatternTests"/>.
/// </para>
/// </remarks>
public sealed class PngNamePatternFixtureTests
{
    /// <summary>
    /// The stem the fixture's README states. It carries a hyphen because the default pattern joins
    /// the stem to the page number with one, so a stem being split rather than substituted shows.
    /// </summary>
    private const string Stem = "quarterly-report";

    [Fact]
    public void Fixture_IsTheDocumentItsReadmeDescribes()
    {
        // Three pages so that {page} and {pages} differ on two of them, and page k carrying k marks
        // so that the file named for page k can be opened and counted once a rasteriser exists.
        DocumentIr document = SpecFixtures.PatternNamingDocument();

        Assert.Equal(3, document.Pages.Count);

        for (int index = 0; index < document.Pages.Count; index++)
        {
            IrPage page = document.Pages[index];

            Assert.Equal(216d, page.WidthPt);
            Assert.Equal(144d, page.HeightPt);

            // One opaque white background (FS-07 §10.2) plus one mark per page number.
            Assert.Equal(index + 2, page.Ops.Count);

            IrFillRectOp background = Assert.IsType<IrFillRectOp>(page.Ops[0]);
            Assert.Equal(new IrRect(0, 0, 216, 144), background.Rect);
            Assert.Equal(0xFFFFFFFFu, background.Rgba);

            for (int mark = 0; mark < index + 1; mark++)
            {
                IrFillRectOp square = Assert.IsType<IrFillRectOp>(page.Ops[mark + 1]);
                Assert.Equal(new IrRect(36 + (54 * mark), 54, 36, 36), square.Rect);
                Assert.Equal(0x4472C4FFu, square.Rgba);
            }
        }
    }

    [Fact]
    public void DefaultPattern_NamesEveryPageOfTheFixture()
    {
        int pages = SpecFixtures.PatternNamingDocument().Pages.Count;

        Assert.True(
            PngNamePattern.TryExpand(
                PngNamePattern.DefaultPattern,
                Stem,
                pages,
                out IReadOnlyList<string>? names,
                out PngNamePatternError? error),
            error?.Message);

        Assert.Equal(
            ["quarterly-report-1.png", "quarterly-report-2.png", "quarterly-report-3.png"],
            names);
    }

    [Fact]
    public void PatternWithoutThePageToken_IsInvalidInputForTheFixture()
    {
        // FS-07 §10.4's one stated refusal, over the document that makes it apply: three pages and
        // a pattern that names one file. FS-10 §4 maps it to exit 3 — the mapping is that front's,
        // and what reaches it is this code.
        int pages = SpecFixtures.PatternNamingDocument().Pages.Count;

        Assert.False(
            PngNamePattern.TryExpand(
                "{stem}.png",
                Stem,
                pages,
                out IReadOnlyList<string>? names,
                out PngNamePatternError? error));

        Assert.Null(names);
        Assert.NotNull(error);
        Assert.Equal(PngNamePatternErrorCode.MissingPageToken, error.Code);

        // The refusal has to be actionable on its own line (FS-10 §4): how many pages are at stake
        // and what to write. A code with a message that named neither would still pass everything
        // above it.
        Assert.Contains("3 pages", error.Message, StringComparison.Ordinal);
        Assert.Contains(PngNamePattern.PageToken, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryPatternTheReadmeTabulates_ExpandsTheWayItSays()
    {
        // The README is the fixture's statement of intent, and a table in it that had drifted from
        // the rule would mislead every later reader of the fixture. These are its rows.
        int pages = SpecFixtures.PatternNamingDocument().Pages.Count;
        string readme = SpecFixtures.ReadText(SpecFixtures.PatternNaming + "/README.md");

        (string Pattern, string[] Names)[] rows =
        [
            (PngNamePattern.DefaultPattern, ["quarterly-report-1.png", "quarterly-report-2.png", "quarterly-report-3.png"]),
            ("p{page}.png", ["p1.png", "p2.png", "p3.png"]),
            ("{stem}-{page}-of-{pages}.png",
                ["quarterly-report-1-of-3.png", "quarterly-report-2-of-3.png", "quarterly-report-3-of-3.png"]),
        ];

        foreach ((string pattern, string[] expected) in rows)
        {
            Assert.True(
                PngNamePattern.TryExpand(pattern, Stem, pages, out IReadOnlyList<string>? names, out PngNamePatternError? error),
                error?.Message);
            Assert.Equal(expected, names);

            Assert.Contains("`" + pattern + "`", readme, StringComparison.Ordinal);
            foreach (string name in expected)
            {
                Assert.Contains("`" + name + "`", readme, StringComparison.Ordinal);
            }
        }
    }
}
