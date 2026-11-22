using System.Globalization;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// The substitution one layer below FS-07 §10.4's branches: that a token is replaced everywhere it
/// is written rather than once, that two tokens back to back stay two tokens, that a stem which
/// spells a token is substituted as text rather than read as one, which brace an unknown run is
/// quoted back from, and that the ambient culture reaches none of it.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PngNamePatternTests"/> covers what §10.4 states and the three questions it leaves
/// open; <see cref="PngNamePatternFixtureTests"/> covers the two the fixture exists for. Every
/// pattern in either of them writes literal text between its tokens and writes <c>{page}</c> at
/// most once, and every stem in either is plain text — so the reader that splits a pattern into
/// segments is never handed the shapes below, and a substitution that replaced only a token's
/// first occurrence, that supplied a separator of its own between two adjacent ones, or that
/// re-read its own output would pass both classes whole.
/// </para>
/// </remarks>
public sealed class PngNamePatternSubstitutionTests
{
    private const string Stem = "book";

    [Fact]
    public void ATokenIsSubstitutedEverywhereItIsWritten_NotOnlyTheFirstTime()
    {
        // `{stem}` twice is pinned already, and `{stem}` is the token that pins it least: it is the
        // same string on every page, so replacing only its first occurrence gives one wrong name
        // repeated. `{page}` is where a substitute-once bug does damage — a second `{page}` left
        // as its own text is the same trailing text on every page, so the names stop differing
        // anywhere and every page of the document collides, which is the one outcome §10.4's
        // refusal exists to prevent. Nothing here writes any token once.
        Assert.True(
            PngNamePattern.TryExpand(
                "{page}/{stem}-{page}-of-{pages}-{pages}.png",
                Stem,
                3,
                out IReadOnlyList<string>? names,
                out PngNamePatternError? error),
            error?.Message);

        Assert.Null(error);
        Assert.Equal(
            ["1/book-1-of-3-3.png", "2/book-2-of-3-3.png", "3/book-3-of-3-3.png"],
            names);
    }

    [Theory]
    [InlineData("{stem}{page}", "book1")]
    [InlineData("{page}{pages}", "13")]
    [InlineData("{page}{page}", "11")]
    [InlineData("{stem}{page}{pages}.png", "book13.png")]
    public void TokensWrittenBackToBackStayTwoTokens(string pattern, string expectedFirstName)
    {
        // Nothing in §10.4 makes a separator part of a token, so the literal between two of them
        // may be empty — the one segment length the reader is never asked for anywhere else, and
        // the shape in which a reader that consumed one character too many or too few would put
        // the neighbouring token's brace into the file name instead of dropping it.
        Assert.True(
            PngNamePattern.TryExpand(pattern, Stem, 3, out IReadOnlyList<string>? names, out PngNamePatternError? error),
            error?.Message);

        Assert.NotNull(names);
        Assert.Equal(3, names.Count);
        Assert.Equal(expectedFirstName, names[0]);
    }

    [Theory]
    [InlineData("{page}")]
    [InlineData("{pages}")]
    [InlineData("{stem}")]
    [InlineData("{sheet}")]
    public void AStemThatSpellsATokenIsSubstitutedAsText_NotRescanned(string stem)
    {
        // The stem is the one segment whose text this rule does not choose. FS-10 §2 makes it the
        // input file name's stem, and `{page}.xlsx` is a legal file name on both platforms, so a
        // stem that spells a token is ordinary user data — it has already been read as a name by
        // the time it arrives, and re-reading it here would expand a brace the user typed into
        // their own file name.
        //
        // `TryExpand` reads the PATTERN once into segments and appends the stem into the result,
        // so nothing it produces is scanned again. The shape this rule is most naturally rewritten
        // into does the opposite: `pattern.Replace(StemToken, stem).Replace(PageToken, number)` is
        // shorter, reads the same, and re-reads its own output — for stem `{page}` it returns
        // `1-1.png` and `2-2.png`, which is the stem silently deleted from every name of the
        // document. Every other stem in this assembly is plain text (`book`, `quarterly-report`),
        // so that rewrite would pass all three classes whole. The `{sheet}` row is the same
        // property from the other side: an unknown token is refused in a PATTERN, and must NOT be
        // refused when it is merely what the file was called.
        Assert.True(
            PngNamePattern.TryExpand(
                "{stem}-{page}.png",
                stem,
                2,
                out IReadOnlyList<string>? names,
                out PngNamePatternError? error),
            error?.Message);

        Assert.Null(error);
        Assert.Equal([stem + "-1.png", stem + "-2.png"], names);
    }

    [Fact]
    public void AnUnknownRunIsQuotedBackFromItsOwnBrace_EvenWhenALaterTokensBraceClosesIt()
    {
        // The third branch of the quote-back, and the only one nothing reaches: `{sheet}` closes
        // itself and `{page.png` never closes, while here the `}` the run ends at belongs to a
        // token that would have been valid on its own. Quoting to it names the thing the user
        // typed rather than one brace of it, and `{page}` being present in the pattern does not
        // make `{sheet{page}` a token — so this is still the unknown-token refusal and not the
        // missing-`{page}` one, on a pattern that contains the very text the other refusal asks
        // for.
        Assert.False(
            PngNamePattern.TryExpand(
                "{sheet{page}.png",
                Stem,
                3,
                out IReadOnlyList<string>? names,
                out PngNamePatternError? error));

        Assert.Null(names);
        Assert.NotNull(error);
        Assert.Equal(PngNamePatternErrorCode.UnknownToken, error.Code);
        Assert.Contains("'{sheet{page}'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheOutParametersAreExclusive()
    {
        // What the [NotNullWhen] attributes promise a consumer, on the half nothing asserts. Every
        // refusal in this assembly pins `names` null; no acceptance pins `error` null, and a caller
        // that logged whatever `error` held whenever it was non-null would report a refusal that
        // never happened.
        Assert.True(
            PngNamePattern.TryExpand(
                PngNamePattern.DefaultPattern,
                Stem,
                2,
                out IReadOnlyList<string>? names,
                out PngNamePatternError? error));

        Assert.NotNull(names);
        Assert.Null(error);
    }

    [Fact]
    public void TheAmbientCultureCannotReachTheExpansion()
    {
        // FS-00 §3 R4: one pattern and one document give one set of names on every host.
        //
        // The culture is a CLONE of the invariant one rather than a named culture, and that is
        // forced rather than chosen. `Directory.Build.props` sets `InvariantGlobalization` for
        // every executable in this tree, so this test host runs with `System.Globalization.Invariant`
        // and `PredefinedCulturesOnly` both true (its own `runtimeconfig.json` carries them), and
        // `new CultureInfo("de-DE")` here would not merely be un-hostile — it would not be
        // constructible. A clone needs no ICU data and stays hostile, which is why
        // `tests/Rendlio.Harness/HostileNumberCulture.cs` is built the same way — though that
        // project now sets `InvariantGlobalization=false` for FS-13 §3 step 5a's NFC, so its clone
        // is a preference and this one is a necessity — and why
        // `Rendlio.Cli.Tests.PageSelectionTests` declines to move `CurrentCulture` at all.
        //
        // The self-check is what keeps this honest, and it states exactly how far the guard
        // reaches: the culture demonstrably bites INTEGER formatting, which is the only formatting
        // this rule performs. It cannot fire on today's code — `int.ToString()` consults no
        // `NumberFormatInfo` field for a value that is not negative, and neither a page number nor
        // a page count ever is — so what is written here is a guard armed for the next number this
        // rule formats, not a defect caught. FS-07 OPEN-10 names that next number: padding `{page}`
        // to the width of `{pages}` is one of the two ways out the row lists, and a width applied
        // through the ambient culture is precisely what every other assertion in this assembly
        // would let past. The `1200` row is already live against the narrower version of the same
        // slip — a count formatted `"N0"` reads `1.200` under this culture and `1,200` under the
        // invariant one, and neither is what the refusal is asserted to say.
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = HostileNumbers();

            Assert.Equal("1,5", 1.5.ToString(CultureInfo.CurrentCulture));
            Assert.Equal("!2", (-2).ToString(CultureInfo.CurrentCulture));

            Assert.True(
                PngNamePattern.TryExpand(
                    "{stem}-{page}-of-{pages}.png",
                    Stem,
                    12,
                    out IReadOnlyList<string>? names,
                    out PngNamePatternError? accepted),
                accepted?.Message);

            Assert.NotNull(names);
            Assert.Equal("book-1-of-12.png", names[0]);
            Assert.Equal("book-12-of-12.png", names[11]);

            Assert.False(PngNamePattern.TryExpand("{stem}.png", Stem, 1200, out _, out PngNamePatternError? refused));

            Assert.NotNull(refused);
            Assert.Contains("1200 pages", refused.Message, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>A clone of the invariant culture that formats numbers differently from it.</summary>
    /// <returns>The culture.</returns>
    private static CultureInfo HostileNumbers()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "!";
        culture.NumberFormat.PositiveSign = "?";
        return culture;
    }
}
