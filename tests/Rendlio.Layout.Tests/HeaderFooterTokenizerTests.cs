using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="HeaderFooterTokenizer"/> against FS-03 §11.1's nine rules and §11.2's field codes — one
/// assertion per rule, the edges §11.1 does not word (OPEN-37), and the three report entries the
/// tokenizer owns.
/// </summary>
public sealed class HeaderFooterTokenizerTests
{
    private static readonly ReportLocation AtSheet = ReportLocation.ForSheet("S");

    [Fact]
    public void A_string_with_no_marker_is_a_center_section()
    {
        // Rule 1: "initial = center — a string with no marker is a center section".
        TokenizedHeaderFooter tokens = Tokenize("Quarterly");

        tokens.Left.ShouldBeEmpty();
        tokens.Right.ShouldBeEmpty();
        tokens.Center.ShouldBe([new HeaderFooterTextToken("Quarterly")]);
    }

    [Fact]
    public void Markers_switch_sections_and_a_repeated_marker_appends()
    {
        // Rule 1: "&L, &C, &R switch the current section … Later repeats of a marker append to that
        // section." Lower-case markers are the same markers (case-insensitive on the code letter).
        TokenizedHeaderFooter tokens = Tokenize("&LA&cB&RC&lD&CE");

        tokens.Left.ShouldBe([new HeaderFooterTextToken("A"), new HeaderFooterTextToken("D")]);
        tokens.Center.ShouldBe([new HeaderFooterTextToken("B"), new HeaderFooterTextToken("E")]);
        tokens.Right.ShouldBe([new HeaderFooterTextToken("C")]);
    }

    [Theory]
    [InlineData("&LA&CB&RC", "Left Center Right")]
    [InlineData("&RA&P&LB&RC&CD", "Right Left Center")]
    [InlineData("A&LB", "Center Left")]
    [InlineData("&C&LA&CB", "Left Center")]
    [InlineData("&C&B&14&K00B050&\"Arial,Bold\"&LA&R&D", "Left Right")]
    [InlineData("&C &L&G", "Center Left")]
    [InlineData("&R\n&LA", "Right Left")]
    [InlineData("&L&C&R", "")]
    public void The_sections_stand_in_the_order_the_string_writes_in_them(string text, string order)
    {
        // §11.4: the first text of a footer is the first of its string. A marker and codes alone write nothing.
        string.Join(' ', Tokenize(text).Order).ShouldBe(order);
    }

    [Fact]
    public void A_doubled_ampersand_is_one_literal_ampersand()
    {
        // Rule 2.
        Tokenize("Tom && Jerry &&&& co").Center.ShouldBe([new HeaderFooterTextToken("Tom & Jerry && co")]);
    }

    [Theory]
    [InlineData("&\"Cambria,Bold\"", "Cambria", true, false)]
    [InlineData("&\"Cambria,Italic\"", "Cambria", false, true)]
    [InlineData("&\"Cambria,Bold Italic\"", "Cambria", true, true)]
    [InlineData("&\"Cambria,bold italic\"", "Cambria", true, true)]
    [InlineData("&\"Cambria,Regular\"", "Cambria", false, false)]
    [InlineData("&\"Cambria,Condensed\"", "Cambria", false, false)]
    [InlineData("&\"Cambria\"", "Cambria", false, false)]
    [InlineData("&\"-,Bold\"", "-", true, false)]
    [InlineData("&\"+,Italic\"", "+", false, true)]
    [InlineData("&\",Bold\"", null, true, false)]
    public void A_quoted_family_and_style_is_a_font_change(string text, string? family, bool bold, bool italic)
    {
        // Rule 3: Style ∈ {Regular, Bold, Italic, Bold Italic}, unknown → Regular; "-" and "+" are the
        // theme's, which HeaderFooterResolution puts a name to. A missing style is an unknown one (OPEN-37), and so is a case difference not:
        // the four names are matched without regard to case, like every code letter.
        Tokenize(text).Center.ShouldBe([new HeaderFooterFontToken(family, bold, italic)]);
    }

    [Fact]
    public void A_font_change_with_no_closing_quote_is_rule_8_with_a_quote_kept()
    {
        // OPEN-37: &" with no closing quote is &x with x = the quote — the ampersand goes, the
        // quote and everything after it stay literal.
        Tokenize("&\"Cambria,Bold").Center.ShouldBe([new HeaderFooterTextToken("\"Cambria,Bold")]);
    }

    [Theory]
    [InlineData("&8x", 8, "x")]
    [InlineData("&12x", 12, "x")]
    [InlineData("&409x", 409, "x")]
    [InlineData("&1234", 123, "4")]
    [InlineData("&0x", 1, "x")]
    [InlineData("&999x", 409, "x")]
    public void One_to_three_digits_are_a_size_read_greedily_and_clamped(string text, int size, string rest)
    {
        // Rule 4: "& followed by 1–3 digits → font size in pt, clamp 1–409"; the fourth digit is
        // text, and 0 and 999 clamp to the two bounds.
        Tokenize(text).Center.ShouldBe([new HeaderFooterSizeToken(size), new HeaderFooterTextToken(rest)]);
    }

    [Theory]
    [InlineData('B', "Bold")]
    [InlineData('b', "Bold")]
    [InlineData('I', "Italic")]
    [InlineData('U', "Underline")]
    [InlineData('E', "DoubleUnderline")]
    [InlineData('S', "Strikethrough")]
    [InlineData('X', "Superscript")]
    [InlineData('Y', "Subscript")]
    public void Each_of_the_seven_toggles_is_a_toggle_token(char letter, string toggle)
    {
        // Rule 5. Whether they flip, and X/Y's exclusion, is the composer's state and is asserted in
        // HeaderFooterComposerTests; the tokenizer's job is to name them.
        Tokenize("&" + letter).Center.ShouldBe([new HeaderFooterToggleToken(Enum.Parse<HeaderFooterToggle>(toggle))]);
    }

    [Theory]
    [InlineData("&KFF0000", 0xFF, 0x00, 0x00)]
    [InlineData("&kff0000", 0xFF, 0x00, 0x00)]
    [InlineData("&K1A2B3C", 0x1A, 0x2B, 0x3C)]
    public void K_plus_six_hex_digits_is_an_sRGB_colour(string text, int r, int g, int b)
    {
        // Rule 6, first half; opaque (FS-00 §6: colours are sRGB).
        Tokenize(text).Center.ShouldBe([new HeaderFooterColorToken(Rgba.FromRgb((byte)r, (byte)g, (byte)b))]);
    }

    [Theory]
    [InlineData("&K04-024", 4, -24)]
    [InlineData("&K04+024", 4, 24)]
    [InlineData("&K00+000", 0, 0)]
    [InlineData("&K11-100", 11, -100)]
    [InlineData("&K12-050", 0, -50)]
    [InlineData("&K99+050", 0, 50)]
    [InlineData("&K04-101", 4, 0)]
    [InlineData("&k04-024", 4, -24)]
    public void K_with_two_digits_a_sign_and_three_digits_is_a_theme_colour_and_its_tint(string text, int theme, int tint)
    {
        // Rule 6: a number past the theme's twelve is the first, a tint past the whole is none.
        Tokenize(text + "Page").Center.ShouldBe([new HeaderFooterThemeColorToken(theme, tint), new HeaderFooterTextToken("Page")]);
    }

    [Theory]
    [InlineData("&KGGGGGG", 0x10, 0x10, 0x10)]
    [InlineData("&KZZ00FF", 0x33, 0x00, 0xFF)]
    [InlineData("&KZZ9z01", 0x33, 0xD3, 0x01)]
    [InlineData("&K1c344a", 0x3C, 0x34, 0x6A)]
    public void K_with_six_letters_or_digits_is_read_as_hexadecimal_even_where_it_is_none(string text, int r, int g, int b)
    {
        // Excel's own colours, and it reads a small letter as another digit than the capital.
        Tokenize(text + "x").Center.ShouldBe([new HeaderFooterColorToken(Rgba.FromRgb((byte)r, (byte)g, (byte)b)), new HeaderFooterTextToken("x")]);
    }

    [Theory]
    [InlineData("&K04-02 after", "04-02 after")]
    [InlineData("&K04024- after", "04024- after")]
    [InlineData("&K#FF0000 after", "#FF0000 after")]
    public void Any_other_K_is_dropped_alone_and_the_colour_stays(string text, string rest)
    {
        // Rule 6's last case, and nothing to report: Excel prints the same text.
        ReportBuilder report = LayoutReport.Builder();

        HeaderFooterTokenizer.Tokenize(text, report, AtSheet).Center.ShouldBe([new HeaderFooterTextToken(rest)]);
        CompatibilityReport built = LayoutReport.Seal(report);
        built.Warnings.ShouldBeEmpty();
        built.Features.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("&KZZ&P", "ZZ")]
    [InlineData("&K9", "9")]
    public void K_with_fewer_than_six_characters_left_goes_back_to_black(string text, string rest)
    {
        IReadOnlyList<HeaderFooterToken> tokens = Tokenize(text).Center;

        tokens[0].ShouldBe(new HeaderFooterColorToken(HeaderFooterComposer.DefaultColor));
        tokens[1].ShouldBe(new HeaderFooterTextToken(rest));
        tokens.Count.ShouldBe(text.EndsWith("&P", StringComparison.Ordinal) ? 3 : 2);
    }

    [Fact]
    public void Two_codes_side_by_side_are_two_codes()
    {
        // The code of the colour takes its own six characters and none of the next code.
        Tokenize("&K04-024&Bdark&K1C344A&12x").Center.ShouldBe(
        [
            new HeaderFooterThemeColorToken(4, -24),
            new HeaderFooterToggleToken(HeaderFooterToggle.Bold),
            new HeaderFooterTextToken("dark"),
            new HeaderFooterColorToken(Rgba.FromRgb(0x1C, 0x34, 0x4A)),
            new HeaderFooterSizeToken(12),
            new HeaderFooterTextToken("x"),
        ]);
    }

    [Theory]
    [InlineData("&P", "PageNumber", 0)]
    [InlineData("&p", "PageNumber", 0)]
    [InlineData("&P+1", "PageNumber", 1)]
    [InlineData("&P-12", "PageNumber", -12)]
    [InlineData("&P+0", "PageNumber", 0)]
    [InlineData("&N", "PageCount", 0)]
    [InlineData("&D", "Date", 0)]
    [InlineData("&T", "Time", 0)]
    [InlineData("&F", "FileName", 0)]
    [InlineData("&A", "SheetName", 0)]
    public void Every_M1_field_code_is_a_field_token(string text, string field, int offset)
    {
        // Rule 7 / §11.2's M1 rows.
        Tokenize(text).Center.ShouldBe([new HeaderFooterFieldToken(Enum.Parse<HeaderFooterField>(field), offset)]);
    }

    [Fact]
    public void A_page_offset_reads_its_digits_greedily_and_a_sign_without_digits_is_text()
    {
        // §11.2: "&P+n / &P-n (digits greedily)". "&P+" with no digit after it is a bare &P followed
        // by a literal plus, and an offset past the int range is capped rather than wrapped.
        Tokenize("&P+123 &P+x &P-99999999999").Center.ShouldBe(
        [
            new HeaderFooterFieldToken(HeaderFooterField.PageNumber, 123),
            new HeaderFooterTextToken(" "),
            new HeaderFooterFieldToken(HeaderFooterField.PageNumber),
            new HeaderFooterTextToken("+x "),
            new HeaderFooterFieldToken(HeaderFooterField.PageNumber, -int.MaxValue),
        ]);
    }

    [Fact]
    public void The_path_field_is_kept_as_a_token_and_reported_as_the_M4_gap_it_is()
    {
        // §11.2: "&Z file path — M4; until then expands to empty + W3020 warn", with the
        // F-LAY-hf-path flag (G1 criterion 2).
        ReportBuilder report = LayoutReport.Builder();
        TokenizedHeaderFooter tokens = HeaderFooterTokenizer.Tokenize("&Z&Z", report, AtSheet);

        tokens.Center.ShouldBe(
        [
            new HeaderFooterFieldToken(HeaderFooterField.Path),
            new HeaderFooterFieldToken(HeaderFooterField.Path),
        ]);

        CompatibilityReport built = LayoutReport.Seal(report);
        IReadOnlyList<ReportWarning> warnings = built.Warnings(LayoutWarnings.PathFieldEmpty);
        warnings.Count.ShouldBe(2);
        warnings[0].Message.ShouldBe("The &Z field (the folder of the workbook) prints nothing");
        warnings[0].Severity.ShouldBe(WarningSeverity.Warn);

        FeatureEntry entry = built.Feature(Features.F_LAY_HfPath, FeatureStatus.Unsupported).ShouldNotBeNull();
        entry.Count.ShouldBe(2);
        entry.Detail.ShouldBe(HeaderFooterTokenizer.PathFieldDetail);
    }

    [Fact]
    public void The_picture_field_is_a_token_and_nothing_is_said_of_it_here()
    {
        // What it stands for is asked of the sheet, not of the string (HeaderFooterResolutionTests).
        ReportBuilder report = LayoutReport.Builder();

        HeaderFooterTokenizer.Tokenize("&G", report, AtSheet).Center.ShouldBe([new HeaderFooterFieldToken(HeaderFooterField.Picture)]);
        LayoutReport.Seal(report).Features.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("&Qq", "Qq")]
    [InlineData("&%", "%")]
    [InlineData("a& b", "a b")]
    [InlineData("&ü", "ü")]
    public void Any_other_escape_drops_the_ampersand_and_keeps_the_character(string text, string expected)
    {
        // Rule 8: "Any other &x → drop the &, keep x (lenient, matches observed Excel tolerance)" —
        // the FS states the rule, so nothing is reported for it.
        ReportBuilder report = LayoutReport.Builder();

        HeaderFooterTokenizer.Tokenize(text, report, AtSheet).Center.ShouldBe([new HeaderFooterTextToken(expected)]);
        LayoutReport.Seal(report).Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_trailing_lone_ampersand_is_dropped()
    {
        // OPEN-37: rule 8 with no x to keep.
        Tokenize("end&").Center.ShouldBe([new HeaderFooterTextToken("end")]);
        Tokenize("&").IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void An_escaped_line_feed_is_still_a_line_break()
    {
        // Rule 8 hands the character back to the ordinary path, so rule 9 sees it.
        Tokenize("a&\nb").Center.ShouldBe(
        [
            new HeaderFooterTextToken("a"),
            HeaderFooterLineBreakToken.Instance,
            new HeaderFooterTextToken("b"),
        ]);
    }

    [Fact]
    public void A_carriage_return_is_a_line_break_as_a_line_feed_is_and_the_two_together_are_two()
    {
        // Rule 9, off Excel's page.
        Tokenize("&L\r&1#one\r\ntwo").Left.ShouldBe(
        [
            HeaderFooterLineBreakToken.Instance,
            new HeaderFooterSizeToken(1),
            new HeaderFooterTextToken("#one"),
            HeaderFooterLineBreakToken.Instance,
            HeaderFooterLineBreakToken.Instance,
            new HeaderFooterTextToken("two"),
        ]);
    }

    [Fact]
    public void A_literal_line_feed_inside_a_section_is_a_line_break()
    {
        // Rule 9: "Literal LF inside a section = line break (multi-line sections)". Text tokens never
        // span one, and an empty line between two breaks is two consecutive break tokens.
        Tokenize("&Lone\ntwo\n\nfour").Left.ShouldBe(
        [
            new HeaderFooterTextToken("one"),
            HeaderFooterLineBreakToken.Instance,
            new HeaderFooterTextToken("two"),
            HeaderFooterLineBreakToken.Instance,
            HeaderFooterLineBreakToken.Instance,
            new HeaderFooterTextToken("four"),
        ]);
    }

    [Fact]
    public void The_empty_string_and_a_string_of_markers_alone_tokenise_to_nothing()
    {
        // §11.3: "Empty string = no header/footer".
        Tokenize(string.Empty).ShouldBeSameAs(TokenizedHeaderFooter.Empty);
        Tokenize("&L&C&R").IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void A_whole_header_tokenises_in_one_pass_in_string_order()
    {
        // The shape Excel writes: three sections, formatting and fields interleaved with text.
        TokenizedHeaderFooter tokens = Tokenize("&L&\"Cambria,Bold\"&14Title&C&BPage &P of &N&B&R&D &T");

        tokens.Left.ShouldBe(
        [
            new HeaderFooterFontToken("Cambria", true, false),
            new HeaderFooterSizeToken(14),
            new HeaderFooterTextToken("Title"),
        ]);
        tokens.Center.ShouldBe(
        [
            new HeaderFooterToggleToken(HeaderFooterToggle.Bold),
            new HeaderFooterTextToken("Page "),
            new HeaderFooterFieldToken(HeaderFooterField.PageNumber),
            new HeaderFooterTextToken(" of "),
            new HeaderFooterFieldToken(HeaderFooterField.PageCount),
            new HeaderFooterToggleToken(HeaderFooterToggle.Bold),
        ]);
        tokens.Right.ShouldBe(
        [
            new HeaderFooterFieldToken(HeaderFooterField.Date),
            new HeaderFooterTextToken(" "),
            new HeaderFooterFieldToken(HeaderFooterField.Time),
        ]);
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        ReportBuilder report = LayoutReport.Builder();

        Should.Throw<ArgumentNullException>(() => HeaderFooterTokenizer.Tokenize(null!, report, AtSheet));
        Should.Throw<ArgumentNullException>(() => HeaderFooterTokenizer.Tokenize("x", null!, AtSheet));
        Should.Throw<ArgumentNullException>(() => HeaderFooterTokenizer.Tokenize("x", report, null!));
        Should.Throw<ArgumentOutOfRangeException>(() => TokenizedHeaderFooter.Empty.Of((HeaderFooterSection)7));
    }

    private static TokenizedHeaderFooter Tokenize(string text) =>
        HeaderFooterTokenizer.Tokenize(text, LayoutReport.Builder(), AtSheet);
}
