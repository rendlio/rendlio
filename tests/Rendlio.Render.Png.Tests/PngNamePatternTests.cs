using System.Globalization;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07 §10.4's naming rule, over the whole of its input: a pattern, a stem and a page count.
/// </summary>
/// <remarks>
/// The two rows the fixture owns are in <see cref="PngNamePatternFixtureTests"/>. Everything here
/// is either a branch §10.4 states and no document is needed to reach, or one of the three
/// questions §10.4 does not answer — where the assertion pins the documented fallback in force
/// <em>and</em> the FS row that keeps it open, so closing one without the other reddens.
/// </remarks>
public sealed class PngNamePatternTests
{
    private const string Stem = "book";

    [Theory]
    [InlineData(1, "book-1.png")]
    [InlineData(2, "book-2.png")]
    [InlineData(9, "book-9.png")]
    [InlineData(10, "book-10.png")]
    [InlineData(100, "book-100.png")]
    public void PageToken_IsTheDecimalPageNumberAndNothingElse(int page, string expected)
    {
        // FS-07 OPEN-10's documented fallback: §10.4 says "1-based page number" and fixes no width,
        // so page 9 of 100 is `9`. The literal reading, and the cost of it is right here — these
        // names sort 1, 10, 100, 2 in every file browser, which is why the row is open rather than
        // closed by the reading.
        Assert.True(
            PngNamePattern.TryExpand(PngNamePattern.DefaultPattern, Stem, 100, out IReadOnlyList<string>? names, out _));

        Assert.NotNull(names);
        Assert.Equal(expected, names[page - 1]);
        Assert.DoesNotContain(names, name => name.Contains("-0", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(1, "book-1-of-1.png")]
    [InlineData(7, "book-1-of-7.png")]
    [InlineData(150, "book-1-of-150.png")]
    public void PagesToken_IsTheDocumentsPageCount(int pageCount, string expectedFirstName)
    {
        Assert.True(
            PngNamePattern.TryExpand(
                "{stem}-{page}-of-{pages}.png",
                Stem,
                pageCount,
                out IReadOnlyList<string>? names,
                out _));

        Assert.NotNull(names);
        Assert.Equal(pageCount, names.Count);
        Assert.Equal(expectedFirstName, names[0]);
        Assert.All(
            names,
            name => Assert.EndsWith(
                "-of-" + pageCount.ToString(CultureInfo.InvariantCulture) + ".png",
                name,
                StringComparison.Ordinal));
    }

    [Fact]
    public void StemToken_MayAppearMoreThanOnceAndInAnyOrder()
    {
        // Nothing in §10.4 makes a token positional or single-use, and a substitution that walked
        // the pattern once per token rather than once per character would quietly disagree.
        Assert.True(
            PngNamePattern.TryExpand("{page}/{stem}/{stem}-{pages}", Stem, 2, out IReadOnlyList<string>? names, out _));

        Assert.Equal(["1/book/book-2", "2/book/book-2"], names);
    }

    [Fact]
    public void SinglePageDocument_AcceptsAPatternWithoutThePageToken()
    {
        // The branch a reader assumes away, and it is stated rather than inferred: §10.4 conditions
        // its refusal on "a pattern lacking {page} WITH A MULTI-PAGE DOCUMENT", so one page and one
        // name is exactly what it admits. `rendlio sheets convert one-sheet.xlsx -o out --format png
        // --png-pattern "sheet.png"` writes `sheet.png`.
        Assert.True(
            PngNamePattern.TryExpand("sheet.png", Stem, 1, out IReadOnlyList<string>? names, out PngNamePatternError? error),
            error?.Message);

        Assert.Equal(["sheet.png"], names);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(500)]
    public void MultiPageDocument_RefusesAPatternWithoutThePageToken(int pageCount)
    {
        // §10.4's one stated refusal. FS-10 §4 maps it to exit 3.
        Assert.False(
            PngNamePattern.TryExpand("{stem}-of-{pages}.png", Stem, pageCount, out IReadOnlyList<string>? names, out PngNamePatternError? error));

        Assert.Null(names);
        Assert.NotNull(error);
        Assert.Equal(PngNamePatternErrorCode.MissingPageToken, error.Code);
        Assert.Contains(
            pageCount.ToString(CultureInfo.InvariantCulture) + " pages",
            error.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void PagesToken_DoesNotSatisfyTheRefusalItLooksLike()
    {
        // {pages} is not {page} with an s: the first is the same on every page and cannot name one.
        // A reader — or a matcher testing the shorter token first — could have them the other way
        // round, and every other assertion here would still pass.
        Assert.False(
            PngNamePattern.TryExpand("{pages}.png", Stem, 4, out _, out PngNamePatternError? error));
        Assert.NotNull(error);
        Assert.Equal(PngNamePatternErrorCode.MissingPageToken, error.Code);

        Assert.True(
            PngNamePattern.TryExpand("{page}.png", Stem, 4, out IReadOnlyList<string>? names, out _));
        Assert.Equal(["1.png", "2.png", "3.png", "4.png"], names);
    }

    [Theory]
    [InlineData("{sheet}-{page}.png", "{sheet}")]
    [InlineData("{Page}.png", "{Page}")]
    [InlineData("{PAGES}.png", "{PAGES}")]
    [InlineData("{ page }.png", "{ page }")]
    [InlineData("{}-{page}.png", "{}")]
    [InlineData("{page.png", "{page.png")]
    [InlineData("{stem}-{page}.png{", "{")]
    public void UnknownToken_IsRefusedAndQuotedBack(string pattern, string quoted)
    {
        // FS-07 OPEN-9's documented fallback. §10.4 lists three tokens and says nothing about a
        // fourth; a `{` that opens none of them is refused rather than kept as text, because a
        // refusal reverses into acceptance without breaking a promise while a literal reading that
        // later narrowed would break every name already in use — and because `{Page}` is a typo
        // whose literal reading a user meets as a file named after it.
        //
        // The case rows are also what pins the match as ORDINAL: under an ignore-case comparison
        // {Page} and {PAGES} would both be accepted, and under a Turkish one so would {PAGE}.
        Assert.False(
            PngNamePattern.TryExpand(pattern, Stem, 3, out IReadOnlyList<string>? names, out PngNamePatternError? error));

        Assert.Null(names);
        Assert.NotNull(error);
        Assert.Equal(PngNamePatternErrorCode.UnknownToken, error.Code);
        Assert.Contains("'" + quoted + "'", error.Message, StringComparison.Ordinal);
        Assert.Contains(PngNamePattern.StemToken, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownToken_IsRefusedBeforeTheMissingPageToken()
    {
        // Both faults at once. The token is the earlier one and the one whose remedy is not "add a
        // token you may have been trying to write", so it is the one reported.
        Assert.False(PngNamePattern.TryExpand("{sheet}.png", Stem, 5, out _, out PngNamePatternError? error));

        Assert.NotNull(error);
        Assert.Equal(PngNamePatternErrorCode.UnknownToken, error.Code);
    }

    [Fact]
    public void UnknownToken_IsRefusedOnASinglePageDocumentToo()
    {
        // The firing control for the row above: a single page is what §10.4 admits without {page},
        // so a refusal that arrived only through the multi-page rule would leave OPEN-9's fallback
        // untested and this pattern accepted.
        Assert.False(PngNamePattern.TryExpand("{sheet}.png", Stem, 1, out _, out PngNamePatternError? error));

        Assert.NotNull(error);
        Assert.Equal(PngNamePatternErrorCode.UnknownToken, error.Code);
    }

    [Theory]
    [InlineData("{sheet}-{page}.png")]
    [InlineData("{Page}.png")]
    [InlineData("{page.png")]
    [InlineData("{stem}-{page}.png{")]
    public void Check_RefusesAnUnknownTokenInTheWordsTheExpansionUses(string pattern)
    {
        Assert.False(PngNamePattern.TryExpand(pattern, Stem, 3, out _, out PngNamePatternError? expansion));

        PngNamePatternError? check = PngNamePattern.Check(pattern);

        Assert.NotNull(check);
        Assert.NotNull(expansion);
        Assert.Equal(expansion.Code, check.Code);
        Assert.Equal(expansion.Message, check.Message);
    }

    [Theory]
    [InlineData(PngNamePattern.DefaultPattern)]
    [InlineData("{stem}-{page}-of-{pages}.png")]
    [InlineData("sheet.png")]
    [InlineData("{pages}.png")]
    [InlineData("}{page}}.png")]
    [InlineData("")]
    public void Check_AcceptsWhatOnlyADocumentCouldRefuse(string pattern)
    {
        // Without {page} a pattern is right for one page and wrong for two, and nobody has counted
        // the pages yet. A refusal here would take `sheet.png` from a workbook of one page.
        Assert.Null(PngNamePattern.Check(pattern));
    }

    [Theory]
    [InlineData("}{page}.png", "}1.png")]
    [InlineData("{page}}.png", "1}.png")]
    [InlineData("pages/{page}.png", "pages/1.png")]
    [InlineData("pages\\{page}.png", "pages\\1.png")]
    [InlineData("../{page}.png", "../1.png")]
    [InlineData("/tmp/{page}.png", "/tmp/1.png")]
    [InlineData("{page}", "1")]
    [InlineData("", "")]
    public void ExpansionIsTextual_AndLeavesEveryOtherCharacterAlone(string pattern, string expectedFirstName)
    {
        // FS-07 OPEN-11's documented fallback. A `}` outside a token closes nothing and is ordinary
        // text; so is a separator, a rooted path, a `..` segment, and the empty pattern. None of
        // them is judged here, and the reason is not modesty: `\` separates on Windows and is an
        // ordinary name character on Linux, so a refusal written into this front would make the
        // engine's answer depend on its host (FS-00 §3 R4). A name becomes a path at FS-12 §10's
        // single write site, and that is where the question belongs.
        Assert.True(
            PngNamePattern.TryExpand(pattern, Stem, 1, out IReadOnlyList<string>? names, out PngNamePatternError? error),
            error?.Message);

        Assert.Equal([expectedFirstName], names);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(11)]
    [InlineData(250)]
    public void NoTwoPagesOfOneDocumentAreEverHandedTheSameName(int pageCount)
    {
        // The property that makes the collision half of OPEN-11 a closed question rather than an
        // open one: {page} is injective over the pages and every other segment is constant, so an
        // expansion that succeeds cannot collide with itself — case-folded either, since decimal
        // digits fold to themselves. FS-12 §10's case-insensitive rule still owns the comparison
        // against whatever else is in the destination directory.
        Assert.True(
            PngNamePattern.TryExpand("{stem}-{page}-of-{pages}.PNG", Stem, pageCount, out IReadOnlyList<string>? names, out _));

        Assert.NotNull(names);
        Assert.Equal(pageCount, names.Count);
        Assert.Equal(pageCount, names.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(pageCount, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Names_AreInPageOrder()
    {
        Assert.True(PngNamePattern.TryExpand("{page}", Stem, 12, out IReadOnlyList<string>? names, out _));

        Assert.Equal(
            [.. Enumerable.Range(1, 12).Select(page => page.ToString(CultureInfo.InvariantCulture))],
            names);
    }

    [Fact]
    public void DefaultPattern_IsTheOneFS10Publishes()
    {
        Assert.Equal("{stem}-{page}.png", PngNamePattern.DefaultPattern);
        Assert.Equal(PngNamePattern.StemToken + "-" + PngNamePattern.PageToken + ".png", PngNamePattern.DefaultPattern);
    }

    [Fact]
    public void ArgumentsAreValidatedAtTheBoundary()
    {
        Assert.Throws<ArgumentNullException>(() => PngNamePattern.TryExpand(null!, Stem, 1, out _, out _));
        Assert.Throws<ArgumentNullException>(() => PngNamePattern.TryExpand(PngNamePattern.DefaultPattern, null!, 1, out _, out _));
        Assert.Throws<ArgumentNullException>(() => PngNamePattern.Check(null!));

        // A document with no printed page is not a naming question — FS-12 §10 would have nothing
        // to promote — so it is an engine defect (FS-00 §8 exit 5), never a refusal a user could
        // act on. Returning `false` here would have handed it to FS-10 §4's exit-3 row instead.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PngNamePattern.TryExpand(PngNamePattern.DefaultPattern, Stem, 0, out _, out _));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PngNamePattern.TryExpand(PngNamePattern.DefaultPattern, Stem, -1, out _, out _));
    }

    [Fact]
    public void EmptyStem_IsSubstitutedRatherThanRefused()
    {
        // The stem is the caller's value, not this front's: §10.4 defines the token and FS-10 §2
        // defines where the stem comes from, and neither gives this rule a way to know whether an
        // empty one is a bug upstream. It substitutes what it is handed.
        Assert.True(PngNamePattern.TryExpand(PngNamePattern.DefaultPattern, string.Empty, 2, out IReadOnlyList<string>? names, out _));

        Assert.Equal(["-1.png", "-2.png"], names);
    }

    [Fact]
    public void RefusalMessage_IsTheClauseFS10ComposesARefusalFrom()
    {
        // FS-10 §4's line is `'--png-pattern X' is not accepted: <why>` — ConvertOptionsReader
        // prefixes the flag and the value, so a message that repeated either would read twice, and
        // one that started with a capital would read as a sentence spliced into a clause.
        Assert.False(PngNamePattern.TryExpand("{stem}.png", Stem, 2, out _, out PngNamePatternError? missing));
        Assert.False(PngNamePattern.TryExpand("{sheet}.png", Stem, 2, out _, out PngNamePatternError? unknown));

        Assert.NotNull(missing);
        Assert.NotNull(unknown);

        foreach (PngNamePatternError error in new[] { missing, unknown })
        {
            Assert.DoesNotContain("--png-pattern", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("\n", error.Message, StringComparison.Ordinal);
            Assert.False(char.IsUpper(error.Message[0]), error.Message);
            Assert.Equal(error.Message, error.ToString());
        }
    }
}
