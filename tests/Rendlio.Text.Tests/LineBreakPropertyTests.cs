namespace Rendlio.Text.Tests;

/// <summary>
/// <see cref="LineBreakProperty"/> — the committed <c>Line_Break</c> table UAX&#160;#14's rules are
/// asked of.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is a census, and it is what makes the table reviewable.</b> Two thousand five hundred
/// ranges cannot be read line by line, so what is asserted instead is the shape they add up to: the
/// whole code space covered exactly once, and, for every one of the 43 classes, how many ranges it
/// owns and how many code points those ranges hold. A mistyped digit moves one of 86 numbers a
/// suite reads, rather than silently widening or narrowing a rule that then shows up as a row
/// height a year later. Same instrument, and the same reason, as <see cref="BidiClassTests"/>'s.
/// </para>
/// <para>
/// <b>The numbers are the derivation's, not this pipeline's.</b> They come from laying
/// <c>LineBreak.txt</c> over its own <c>@missing</c> default and applying LB1, which is a
/// calculation anyone can repeat from the four files
/// <see cref="LineBreakProperty.SourceUrl"/> and its three companions name — every one pinned by
/// digest in that type. Regenerating the table means moving these numbers in the same commit.
/// </para>
/// <para>
/// <b>What a census cannot see</b> is whether a particular character is in the right class, so the
/// rows below it name the ones the rules turn on and check each against the annex by hand.
/// </para>
/// </remarks>
public sealed class LineBreakPropertyTests
{
    /// <summary>One past the last Unicode code point.</summary>
    private const int CodeSpace = 0x110000;

    /// <summary>
    /// Every class, the number of maximal ranges it owns, and the number of code points in them.
    /// </summary>
    public static TheoryData<string, int, int> Census => new()
    {
        { "AK",    20,      293 },
        { "AL",   591,   925244 },
        { "AP",     4,        5 },
        { "AS",     7,      120 },
        { "B2",     2,        3 },
        { "BA",   108,      266 },
        { "BB",    25,       55 },
        { "BK",     2,        4 },
        { "CB",     1,        1 },
        { "CL",    89,       97 },
        { "CM",   327,     2620 },
        { "CP",     2,        2 },
        { "CR",     1,        1 },
        { "EB",    40,      134 },
        { "EM",     1,        5 },
        { "EX",    25,       40 },
        { "GL",    17,       32 },
        { "H2",   399,      399 },
        { "H3",   399,    10773 },
        { "HL",    10,       75 },
        { "HY",     1,        1 },
        { "ID",   182,   172568 },
        { "IN",     4,        6 },
        { "IS",    10,       13 },
        { "JL",     2,      125 },
        { "JT",     2,      137 },
        { "JV",     2,       95 },
        { "LF",     1,        1 },
        { "NL",     1,        1 },
        { "NS",    43,       93 },
        { "NU",    64,      624 },
        { "OP",    92,       95 },
        { "PO",    25,       38 },
        { "PR",    25,       67 },
        { "QU",    13,       39 },
        { "RI",     1,       26 },
        { "SP",     1,        1 },
        { "SY",     1,        1 },
        { "VF",     1,        2 },
        { "VI",     6,        6 },
        { "WJ",     2,        2 },
        { "ZW",     1,        1 },
        { "ZWJ",    1,        1 },
    };

    /// <summary>
    /// The characters the rules are written about, each with the class the annex gives it.
    /// </summary>
    /// <remarks>
    /// Chosen so that every row would fail differently. Two pairs are the ones a
    /// General_Category-derived table would fuse — U+002D against U+2011, both <c>Pd</c> and
    /// opposite classes, and U+0020 against U+00A0, both <c>Zs</c> and likewise — and six are LB1's
    /// own resolutions, which no listing states outright: the two Thai characters that split
    /// <c>SA</c>, the small kana that is <c>CJ</c>, the section sign that is <c>AI</c>, the lone
    /// surrogate, and an unassigned code point.
    /// </remarks>
    public static TheoryData<int, string, string> Characters => new()
    {
        { 0x0009, "BA", "CHARACTER TABULATION — a break opportunity, unlike the SP below" },
        { 0x000A, "LF", "LINE FEED — LB5's hard break, and FS-03 §8.5 step 1's" },
        { 0x000B, "BK", "LINE TABULATION — a hard break that is not U+000A" },
        { 0x000D, "CR", "CARRIAGE RETURN — LB5 keeps it with a following LF" },
        { 0x0020, "SP", "SPACE — LB18 breaks after it" },
        { 0x002D, "HY", "HYPHEN-MINUS — Pd, and a break opportunity" },
        { 0x002F, "SY", "SOLIDUS — LB21b holds it to a following Hebrew letter" },
        { 0x0028, "OP", "LEFT PARENTHESIS — LB30's own example" },
        { 0x0029, "CP", "RIGHT PARENTHESIS — the closing half of it" },
        { 0x0030, "NU", "DIGIT ZERO — the number pattern's core" },
        { 0x0024, "PR", "DOLLAR SIGN — the prefix the pattern allows before it" },
        { 0x0025, "PO", "PERCENT SIGN — and the postfix after it" },
        { 0x0085, "NL", "NEXT LINE — LB5's third hard break, a C1 control" },
        { 0x00A0, "GL", "NO-BREAK SPACE — LB12 holds across it" },
        { 0x2011, "GL", "NON-BREAKING HYPHEN — Pd like U+002D and the opposite class" },
        { 0x2028, "BK", "LINE SEPARATOR" },
        { 0x2029, "BK", "PARAGRAPH SEPARATOR" },
        { 0x200B, "ZW", "ZERO WIDTH SPACE — LB8 breaks after it through spaces" },
        { 0x200D, "ZWJ", "ZERO WIDTH JOINER — LB8a holds the emoji sequence together" },
        { 0x2060, "WJ", "WORD JOINER — LB11 holds both sides" },
        { 0x0301, "CM", "COMBINING ACUTE ACCENT — LB9 folds it into its base" },
        { 0x05D0, "HL", "HEBREW LETTER ALEF — HL, not AL: LB21a and LB21b are about it" },
        { 0x4E2D, "ID", "CJK UNIFIED IDEOGRAPH-4E2D — ID, so LB31 breaks beside it" },
        { 0x3041, "NS", "HIRAGANA LETTER SMALL A — LB1 resolves CJ to NS" },
        { 0x0E01, "AL", "THAI CHARACTER KO KAI — SA with no Mn/Mc, so LB1 gives AL" },
        { 0x0E31, "CM", "THAI CHARACTER MAI HAN-AKAT — SA that is Mn, so LB1 gives CM" },
        { 0x2E80, "ID", "CJK RADICAL REPEAT — AI would be wrong; this one really is ID" },
        { 0x00A7, "AL", "SECTION SIGN — AI in the listing, and LB1 resolves it to AL" },
        { 0xD800, "AL", "a lone high surrogate — SG, which LB1 resolves to AL" },
        { 0x0378, "AL", "an unassigned code point — XX, which LB1 resolves to AL" },
        { 0x10FFFF, "AL", "the last code point, unassigned and therefore AL" },
        { 0xFFFC, "CB", "OBJECT REPLACEMENT CHARACTER — the one LB1 leaves unresolved" },
        { 0xAC00, "H2", "HANGUL SYLLABLE GA — an LV syllable" },
        { 0xAC01, "H3", "HANGUL SYLLABLE GAG — the LVT beside it" },
        { 0x1F1E6, "RI", "REGIONAL INDICATOR SYMBOL LETTER A — LB30a counts these" },
        { 0x1F3FB, "EM", "EMOJI MODIFIER FITZPATRICK TYPE-1-2 — LB30b's right-hand side" },
        { 0x261D, "EB", "WHITE UP POINTING INDEX — an emoji base, its left-hand side" },
    };

    [Theory]
    [MemberData(nameof(Characters))]
    public void The_characters_the_rules_are_written_about_have_the_class_the_annex_gives_them(
        int codePoint,
        string expected,
        string why)
    {
        LineBreakProperty.Of(codePoint).ToString().ShouldBe(expected, why);
    }

    [Theory]
    [MemberData(nameof(Census))]
    public void Each_class_owns_the_ranges_and_the_code_points_the_derivation_gave_it(
        string name,
        int ranges,
        int codePoints)
    {
        (int observedRanges, int observedCodePoints) = Measure(Enum.Parse<LineBreakClass>(name));

        observedRanges.ShouldBe(ranges, name);
        observedCodePoints.ShouldBe(codePoints, name);
    }

    /// <summary>
    /// The table is a total function: every code point has a class, and the ranges the census
    /// counted add up to <see cref="LineBreakProperty.RangeCount"/>.
    /// </summary>
    /// <remarks>
    /// The per-class rows above could each be right while the table as a whole had a hole in it —
    /// a class this suite does not name would go uncounted. This walks the code space once and
    /// counts every transition, so the sum is checked against the constant the type publishes and
    /// against the sum of the rows.
    /// </remarks>
    [Fact]
    public void The_table_tiles_the_whole_code_space()
    {
        int ranges = 1;
        LineBreakClass previous = LineBreakProperty.Of(0);
        for (int codePoint = 1; codePoint < CodeSpace; codePoint++)
        {
            LineBreakClass current = LineBreakProperty.Of(codePoint);
            if (current != previous)
            {
                ranges++;
                previous = current;
            }
        }

        ranges.ShouldBe(LineBreakProperty.RangeCount);
        Census.Sum(static row => (int)row[1]!).ShouldBe(LineBreakProperty.RangeCount);
        Census.Sum(static row => (int)row[2]!).ShouldBe(CodeSpace);
    }

    /// <summary>
    /// The census names every class the enum declares, and the enum declares every class the table
    /// uses.
    /// </summary>
    /// <remarks>
    /// The half that stops the census rotting: a class added to the enum and forgotten here would
    /// leave the rows above summing correctly — the totality test reads the constant, not the rows
    /// — while nothing measured the new one.
    /// </remarks>
    [Fact]
    public void The_census_names_every_class_the_enum_declares()
    {
        Census.Select(static row => (string)row[0]!)
            .Order(StringComparer.Ordinal)
            .ShouldBe(Enum.GetNames<LineBreakClass>().Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// The three side tables the rules consult beyond the class, censused the same way.
    /// </summary>
    /// <remarks>
    /// Each is small enough that its total is a fact about Unicode a reader can check: 29 East
    /// Asian parentheses and brackets LB30 stands aside for, 1,496 reserved emoji slots LB30b
    /// treats as bases already, and the 12 + 10 quotation marks LB15a and LB15b divide the class
    /// <c>QU</c>'s 39 code points into — the remaining 17 being neither initial nor final, which is
    /// why those two rules cannot be written in terms of the class alone.
    /// </remarks>
    [Fact]
    public void The_side_tables_hold_what_the_derivation_put_in_them()
    {
        Count(LineBreakProperty.IsEastAsianOpenOrClose).ShouldBe(29);
        Count(LineBreakProperty.IsUnassignedPictographic).ShouldBe(1496);
        Count(LineBreakProperty.IsInitialQuotation).ShouldBe(12);
        Count(LineBreakProperty.IsFinalQuotation).ShouldBe(10);

        // Every one of the four is a subset of the class it refines — LB30's of OP/CP, LB15a's and
        // LB15b's of QU — and the two quotation halves are disjoint.
        for (int codePoint = 0; codePoint < CodeSpace; codePoint++)
        {
            if (LineBreakProperty.IsEastAsianOpenOrClose(codePoint))
            {
                LineBreakProperty.Of(codePoint).ShouldBeOneOf(LineBreakClass.OP, LineBreakClass.CP);
            }

            bool initial = LineBreakProperty.IsInitialQuotation(codePoint);
            if (initial || LineBreakProperty.IsFinalQuotation(codePoint))
            {
                LineBreakProperty.Of(codePoint).ShouldBe(LineBreakClass.QU);
                (initial && LineBreakProperty.IsFinalQuotation(codePoint)).ShouldBeFalse();
            }
        }
    }

    /// <summary>
    /// The four Unicode files the tables were derived from are named and pinned.
    /// </summary>
    /// <remarks>
    /// Provenance that lives only in prose is provenance nothing checks. These are the strings a
    /// re-derivation compares its downloads against, so they are held to their shape — a digest
    /// that is 64 lower-case hex characters, and a URL under the version the tables claim.
    /// </remarks>
    [Fact]
    public void The_source_files_are_pinned_by_version_and_digest()
    {
        string[] urls =
        [
            LineBreakProperty.SourceUrl,
            LineBreakProperty.GeneralCategorySourceUrl,
            LineBreakProperty.EastAsianWidthSourceUrl,
            LineBreakProperty.EmojiDataSourceUrl,
        ];

        string[] digests =
        [
            LineBreakProperty.SourceSha256,
            LineBreakProperty.GeneralCategorySourceSha256,
            LineBreakProperty.EastAsianWidthSourceSha256,
            LineBreakProperty.EmojiDataSourceSha256,
        ];

        foreach (string url in urls)
        {
            url.ShouldStartWith(
                "https://www.unicode.org/Public/" + LineBreakProperty.UnicodeVersion + "/ucd/");
        }

        foreach (string digest in digests)
        {
            digest.Length.ShouldBe(64, digest);
            digest.ShouldAllBe(character => (character >= '0' && character <= '9') || (character >= 'a' && character <= 'f'));
        }

        digests.Distinct(StringComparer.Ordinal).Count().ShouldBe(digests.Length);

        // The version is BidiClass's, which is the whole reason it is stated: FS-06 §6.2's
        // itemization, §6.3's detection and §12's breaking must be answering about one Unicode.
        LineBreakProperty.UnicodeVersion.ShouldBe(BidiClass.UnicodeVersion);
    }

    private static (int Ranges, int CodePoints) Measure(LineBreakClass cls)
    {
        int ranges = 0;
        int codePoints = 0;
        bool inside = false;
        for (int codePoint = 0; codePoint < CodeSpace; codePoint++)
        {
            if (LineBreakProperty.Of(codePoint) == cls)
            {
                codePoints++;
                if (!inside)
                {
                    ranges++;
                    inside = true;
                }
            }
            else
            {
                inside = false;
            }
        }

        return (ranges, codePoints);
    }

    private static int Count(Func<int, bool> predicate)
    {
        int total = 0;
        for (int codePoint = 0; codePoint < CodeSpace; codePoint++)
        {
            if (predicate(codePoint))
            {
                total++;
            }
        }

        return total;
    }
}
