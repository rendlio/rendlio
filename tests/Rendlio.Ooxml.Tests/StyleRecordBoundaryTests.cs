using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The edges of FS-01 §6.4's and §6.6's record readers: the ambient culture, the numeric domain of
/// <c>font/sz/@val</c>, and the first-wins branches <see cref="StyleTableReaderTests"/> reaches
/// only for the members that take <c>??=</c>.
/// </summary>
/// <remarks>
/// <para><b>Why the culture cases are here at all.</b> <c>StyleTableReader</c>'s size read is the
/// second hand-rolled <c>xsd:double</c> in this assembly — <see cref="RichTextReader"/> carries the
/// twin for the same attribute on an <c>rPr</c>, which FS-01 OPEN-32 (b) and OPEN-24 (a) tie
/// together — and only the rich-text copy had a fractional value in a test. Two copies of one parse
/// are free to drift, and the drift is invisible to every integer size the fixtures state:
/// <c>11</c> and <c>12</c> read identically through the invariant culture and through de-DE, so a
/// copy that reached for the ambient culture would pass the whole suite and turn <c>11.5</c> into
/// <c>115</c> on a German machine.</para>
/// <para>FS-01 §7 forbids locale reads and FS-00 §3 R4 makes determinism a product feature, so the
/// tokens matter as much as the numbers: every enum the record readers match is matched
/// <em>ordinally and case-sensitively</em>, which tr-TR's dotless-i rule is the standard way to
/// falsify.</para>
/// </remarks>
public sealed class StyleRecordBoundaryTests
{
    private const string Fills = """<fills count="1"><fill><patternFill patternType="none"/></fill></fills>""";

    /// <summary>The face a font writes when the test needs to see whether a scheme replaced it.</summary>
    private const string StatedFace = "RendlioStatedFace";

    /// <summary>The theme's <c>a:majorFont</c> latin typeface.</summary>
    private const string MajorLatin = "RendlioBoundaryMajor";

    /// <summary>The theme's <c>a:minorFont</c> latin typeface.</summary>
    private const string MinorLatin = "RendlioBoundaryMinor";

    /// <summary>
    /// The east-asian and complex-script faces, which §6.4 hands to the text module at M5: a reader
    /// that selected one comes back holding this string.
    /// </summary>
    private const string ScriptDecoy = "RendlioBoundaryScriptDecoy";

    private const string ThemePart = "xl/theme/theme1.xml";

    private const string ThemeContentType = "application/vnd.openxmlformats-officedocument.theme+xml";

    /// <summary>The cultures FS-12's own surface tests use, for the reasons they give there.</summary>
    public static TheoryData<string> Cultures { get; } = new("de-DE", "tr-TR", "ar-SA");

    [Theory]
    [MemberData(nameof(Cultures))]
    public void A_fractional_font_size_reads_the_same_under_any_current_culture(string culture)
    {
        // "11.5" is 11.5 through the invariant culture and 115 through de-DE, which is the whole
        // bug this pins: the decimal point is a group separator there. FS-01 §7 forbids the locale
        // read, so the two readings have to be the same record.
        FontRecord invariant = Invariant(static () => Font("""<sz val="11.5"/>"""));
        FontRecord underCulture = Under(culture, static () => Font("""<sz val="11.5"/>"""));

        underCulture.SizePt.ShouldBe(11.5d);
        underCulture.ShouldBe(invariant);

        // Stated the other way round too, because a size that survived a round trip through a
        // group separator would be a whole number and nothing above would say so.
        underCulture.SizePt.ShouldNotBe(115d);
    }

    [Theory]
    [InlineData("de-DE", "11,5")]
    [InlineData("de-DE", "1.048.576")]
    [InlineData("ar-SA", "١١")]
    public void A_size_a_foreign_culture_would_accept_is_still_out_of_set(string culture, string value)
    {
        // The mirror of the case above, and the half a culture-reading implementation would pass
        // silently. "11,5" is a well-formed double in de-DE and "١١" is one in ar-SA;
        // §6.4 reads neither, so each is W2010 and the record states no size (OPEN-32 (b)), which for the
        // first font means 11 pt.
        StyleRunResult run = Under(
            culture,
            () => Run(Fonts(FormattableString.Invariant($"""<sz val="{value}"/>"""))));

        run.Table.ResolveFont(0).SizePt.ShouldBe(11.0);
        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain("font/sz/@val");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("-11.5")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("1e400")]
    [InlineData("")]
    [InlineData("eleven")]
    [InlineData("11pt")]
    public void A_size_that_is_not_a_positive_finite_number_states_no_size(string value)
    {
        // §6.4 gives `sz` a size in points, and OPEN-32 (b) reads anything else as stating none
        // rather than as carrying a number the file cannot have meant. All three arms of the guard
        // are here: the parse itself, the finiteness check (NaN and both infinities, which an
        // overflowing exponent also produces), and the positivity check. A first font that states no
        // size has 11 pt.
        StyleRunResult run = Run(Fonts(FormattableString.Invariant($"""<sz val="{value}"/>""")));

        run.Table.ResolveFont(0).SizePt.ShouldBe(11.0, value);
        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(1, value);
        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain("font/sz/@val");
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Every_token_the_record_readers_match_is_matched_ordinally(string culture)
    {
        // tr-TR is the falsifier for a token match that went through the ambient culture's casing
        // rules: `i` upper-cases to a dotted capital there, so `thin`, `singleAccounting`,
        // `distributed` and `justify` are exactly the tokens such a comparison stops matching.
        StyleRunResult run = Under(culture, static () => Run(
            """<fonts count="1"><font><u val="singleAccounting"/><vertAlign val="superscript"/><i/>"""
            + """<family val="2"/><charset val="204"/></font></fonts>"""
            + Fills
            + """<borders count="1"><border><left style="thin"/><right style="mediumDashDotDot"/>"""
            + """<top style="slantDashDot"/></border></borders>"""
            + StylePackage.CellFormats(
                """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0">"""
                + """<alignment horizontal="distributed" vertical="justify" readingOrder="2"/></xf>""")
            + StylePackage.NormalStyle));

        FontRecord font = run.Table.ResolveFont(0);
        font.Underline.ShouldBe(UnderlineKind.SingleAccounting);
        font.VertAlign.ShouldBe(VertAlignKind.Superscript);
        font.Italic.ShouldBeTrue();
        font.Family.ShouldBe(2);
        font.Charset.ShouldBe(204);

        BorderRecord border = run.Table.ResolveBorder(0);
        border.Left.Style.ShouldBe(BorderStyle.Thin);
        border.Right.Style.ShouldBe(BorderStyle.MediumDashDotDot);
        border.Top.Style.ShouldBe(BorderStyle.SlantDashDot);

        CellAlignment alignment = run.Table.Resolve(0).Alignment;
        alignment.Horizontal.ShouldBe(HorizontalAlignment.Distributed);
        alignment.Vertical.ShouldBe(VerticalAlignment.Justify);
        alignment.ReadingOrder.ShouldBe(TextReadingOrder.RightToLeft);

        // Nothing was defaulted on the way, which is what makes the assertions above readings
        // rather than coincidences.
        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(0);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void A_token_that_differs_only_in_case_is_still_out_of_set(string culture)
    {
        // The other half: the lexical spaces §6.4 and §6.6 quote are case-sensitive, so an
        // upper-cased token is a value outside the declared set and takes W2010 with the schema
        // default. Under tr-TR a case-insensitive invariant comparison would accept `THIN` while a
        // culture-sensitive one would refuse it — asserting the refusal pins the ordinal read
        // without depending on which of the two a regression reached for.
        StyleRunResult run = Under(culture, static () => Run(
            """<fonts count="1"><font><u val="SINGLE"/></font></fonts>"""
            + Fills
            + """<borders count="1"><border><left style="THIN"/></border></borders>"""
            + StylePackage.CellFormats(1)));

        // W2010's fallback is the schema default rather than a lenient re-read: `u` present is
        // single (§6.4), and a side stating no style Rendlio can read draws nothing (§6.6).
        run.Table.ResolveFont(0).Underline.ShouldBe(UnderlineKind.Single);
        run.Table.ResolveBorder(0).Left.Style.ShouldBe(BorderStyle.None);

        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(2);
        foreach (string attribute in (string[])["font/u/@val", "border/left/@style"])
        {
            run.Warnings.ShouldContain(
                warning => string.Equals(warning.Code, ParseWarnings.UnknownEnumValue, StringComparison.Ordinal)
                    && warning.Message.Contains(attribute, StringComparison.Ordinal),
                attribute);
        }
    }

    [Fact]
    public void A_scheme_stated_twice_takes_the_first_even_when_the_first_selects_no_face()
    {
        // The one §6.4 member whose first-wins rule cannot be spelled `??=`: `scheme` reads a
        // nullable value, so a first element stating `none` — which selects no theme face and is
        // recorded as no scheme at all — is indistinguishable from "not seen yet" unless the reader
        // tracks the element separately. A `??=` here would let the second element through, replace
        // the typeface, and change the face the text module resolves with no warning at all.
        FontRecord noneFirst = Font(
            $"""<name val="{StatedFace}"/><scheme val="none"/><scheme val="major"/>""",
            withTheme: true);

        noneFirst.Scheme.ShouldBeNull();
        noneFirst.Name.ShouldBe(StatedFace);

        // And the ordinary shape of the same rule, which the theme makes visible twice over.
        FontRecord majorFirst = Font(
            $"""<name val="{StatedFace}"/><scheme val="major"/><scheme val="minor"/>""",
            withTheme: true);

        majorFirst.Scheme.ShouldBe(FontScheme.Major);
        majorFirst.Name.ShouldBe(MajorLatin);
        majorFirst.Name.ShouldNotBe(MinorLatin);
    }

    [Fact]
    public void The_scheme_replaces_the_typeface_whichever_order_the_font_states_them()
    {
        // §6.4's replacement is applied to the finished record rather than as the walk passes the
        // elements, so `scheme` before `name` and `name` before `scheme` are the same font. The
        // fixture states only the second order; a reader that replaced the face in place would pass
        // that one and lose to this one.
        FontRecord schemeFirst = Font($"""<scheme val="major"/><name val="{StatedFace}"/>""", withTheme: true);
        FontRecord nameFirst = Font($"""<name val="{StatedFace}"/><scheme val="major"/>""", withTheme: true);

        schemeFirst.Name.ShouldBe(MajorLatin);
        schemeFirst.ShouldBe(nameFirst);

        // The latin face and nothing else: the theme states the same decoy for `a:ea` and `a:cs`,
        // which are the text module's at M5.
        schemeFirst.Name.ShouldNotBe(ScriptDecoy);
    }

    [Fact]
    public void A_font_child_stated_twice_takes_the_first_for_the_members_that_carry_a_default()
    {
        // The rest of §6.4's first-wins rule, on the children whose first statement is the schema
        // default: a reader holding `bool` rather than `bool?` would read `<b val="0"/><b/>` as
        // bold, because "false" and "not seen" would be the same state. Same shape for `vertAlign`
        // at `baseline` and for the two hints §6.4 keeps uninterpreted at 0.
        FontRecord font = Font(
            """<b val="0"/><b/><i/><i val="0"/><strike val="false"/><strike val="1"/>"""
            + """<vertAlign val="baseline"/><vertAlign val="superscript"/>"""
            + """<family val="0"/><family val="5"/><charset val="0"/><charset val="204"/>""");

        font.Bold.ShouldBeFalse();
        font.Italic.ShouldBeTrue();
        font.Strike.ShouldBeFalse();
        font.VertAlign.ShouldBe(VertAlignKind.Baseline);
        font.Family.ShouldBe(0);
        font.Charset.ShouldBe(0);
    }

    [Fact]
    public void A_border_side_stating_two_colours_takes_the_first()
    {
        // §6.6's side declares `color` at most once, and the side is walked by the same helper the
        // records are, so the rule has to hold one level further down as well.
        StyleRunResult run = Run(
            """<fonts count="1"><font/></fonts>"""
            + Fills
            + """<borders count="1"><border><left style="thin">"""
            + """<color rgb="FF102030"/><color rgb="FF405060"/></left></border></borders>"""
            + StylePackage.CellFormats(1));

        run.Table.ResolveBorder(0).Left.ShouldBe(new BorderEdge(BorderStyle.Thin, Rgba.FromRgb(0x102030u)));
        run.Count(ParseWarnings.InvalidColour).ShouldBe(0);
    }

    /// <summary>Runs one style part and returns the whole outcome.</summary>
    private static StyleRunResult Run(string styleSheetBody) => StyleRun.Build(StylePackage.With(styleSheetBody));

    /// <summary>The single font record a <c>font</c> body parses to, with or without a theme.</summary>
    private static FontRecord Font(string fontChildren, bool withTheme = false)
    {
        string body = Fonts(fontChildren);
        byte[] container = withTheme ? WithTheme(body) : StylePackage.With(body);
        return StyleRun.Build(container).Table.ResolveFont(0);
    }

    /// <summary>A one-record <c>fonts</c> table, with the tables an <c>xf</c> needs beside it.</summary>
    private static string Fonts(string fontChildren) =>
        FormattableString.Invariant($"""<fonts count="1"><font>{fontChildren}</font></fonts>""")
        + Fills
        + """<borders count="1"><border/></borders>"""
        + StylePackage.CellFormats(1);

    /// <summary>
    /// <see cref="StylePackage.With"/>'s package with a theme part beside it, so §6.4's scheme
    /// replacement has a <c>fontScheme</c> to select from.
    /// </summary>
    private static byte[] WithTheme(string styleSheetBody) => TestPackage.Of(
        (
            "[Content_Types].xml",
            TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
                ("/xl/styles.xml", StylePackage.StylesContentType),
                ("/" + ThemePart, ThemeContentType))),
        ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
        ("xl/workbook.xml", TestPackage.Workbook()),
        (
            "xl/_rels/workbook.xml.rels",
            TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                Rel.Office("rId2", "styles", "styles.xml"),
                Rel.Office("rId3", "theme", "theme/theme1.xml"))),
        ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()),
        ("xl/styles.xml", StyleSheet(styleSheetBody)),
        (ThemePart, Theme()));

    /// <summary>The <c>styleSheet</c> envelope, without the foreign namespace no case here needs.</summary>
    private static string StyleSheet(string body) => FormattableString.Invariant(
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{OoxmlNamespaces.SpreadsheetMl}">{body}</styleSheet>""");

    /// <summary>A theme whose <c>fontScheme</c> states a latin face and two script decoys.</summary>
    private static string Theme() => FormattableString.Invariant(
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><a:theme xmlns:a="{OoxmlNamespaces.DrawingMl}" name="Boundary"><a:themeElements><a:clrScheme name="Boundary"/><a:fontScheme name="Boundary"><a:majorFont><a:latin typeface="{MajorLatin}"/><a:ea typeface="{ScriptDecoy}"/><a:cs typeface="{ScriptDecoy}"/></a:majorFont><a:minorFont><a:latin typeface="{MinorLatin}"/><a:ea typeface="{ScriptDecoy}"/><a:cs typeface="{ScriptDecoy}"/></a:minorFont></a:fontScheme><a:fmtScheme name="Boundary"/></a:themeElements></a:theme>""");

    /// <summary>Runs <paramref name="read"/> with the invariant culture ambient.</summary>
    private static T Invariant<T>(Func<T> read) => Under(CultureInfo.InvariantCulture, read);

    /// <summary>Runs <paramref name="read"/> with <paramref name="culture"/> ambient.</summary>
    private static T Under<T>(string culture, Func<T> read) => Under(new CultureInfo(culture), read);

    private static T Under<T>(CultureInfo culture, Func<T> read)
    {
        // Set and restored around the read, the shape LimitsSurfaceTests uses: CurrentCulture is
        // per-thread, so a test that left one behind would leak into whatever xUnit ran next on
        // that thread.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            return read();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
