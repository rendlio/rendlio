using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §11.5 and §11.1 rule 6: what a <c>&amp;G</c> and a theme colour of a header stand for, and what is said
/// about each.
/// </summary>
public sealed class HeaderFooterResolutionTests : IDisposable
{
    private const string Part = "xl/media/image1.png";

    private static readonly ReportLocation AtSheet = ReportLocation.ForSheet("Sheet1");
    private static readonly ReportLocation AtPicture = ReportLocation.ForObject("Sheet1", "LH");

    private readonly ResourceGovernor _governor = new(ResourceLimits.Defaults, CancellationToken.None);

    /// <inheritdoc/>
    public void Dispose() => _governor.Dispose();

    [Fact]
    public void The_first_G_of_a_section_is_its_picture_and_every_other_one_is_gone()
    {
        (TokenizedHeaderFooter tokens, CompatibilityReport report) = Resolve("&La&Gb&Gc&C&G", Picture("LH"));

        tokens.Left.Count.ShouldBe(4);
        tokens.Left[0].ShouldBe(new HeaderFooterTextToken("a"));
        tokens.Left[1].ShouldBeOfType<HeaderFooterPictureToken>().Plan.ShouldNotBeNull();
        tokens.Left.Skip(2).ShouldBe([new HeaderFooterTextToken("b"), new HeaderFooterTextToken("c")]);
        tokens.Center.ShouldBeEmpty();
        tokens.Order.ShouldBe([HeaderFooterSection.Left, HeaderFooterSection.Center]);

        report.Feature(Features.F_LAY_HfPicture, FeatureStatus.Rendered).ShouldNotBeNull().Locations.ShouldBe([AtPicture]);
        report.Feature(Features.F_LAY_HfPicture, FeatureStatus.Skipped).ShouldNotBeNull().Locations.ShouldBe([AtSheet]);
        report.Warnings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Odd", false, "LH")]
    [InlineData("Odd", true, "LF")]
    [InlineData("Even", false, "LHEVEN")]
    [InlineData("Even", true, "LFEVEN")]
    [InlineData("First", false, "LHFIRST")]
    [InlineData("First", true, "LFFIRST")]
    public void A_picture_belongs_to_one_section_of_one_band_of_one_variant(string variant, bool footer, string place)
    {
        HeaderFooterVariant which = Enum.Parse<HeaderFooterVariant>(variant);
        HeaderFooterPicture[] all = [.. ((string[])["LH", "LF", "LHEVEN", "LFEVEN", "LHFIRST", "LFFIRST"]).Select(Picture)];

        (TokenizedHeaderFooter tokens, _) = Resolve("&L&G", all, Media(), which, footer);

        tokens.Left.ShouldHaveSingleItem().ShouldBeOfType<HeaderFooterPictureToken>().Picture.Place.ShouldBe(place);
        HeaderFooterResolution.PlaceOf(HeaderFooterSection.Center, footer, which).ShouldBe("C" + place[1..]);
        HeaderFooterResolution.PlaceOf(HeaderFooterSection.Right, footer, which).ShouldBe("R" + place[1..]);
    }

    [Theory]
    [InlineData(PictureSource.Linked, null, "it is a link to a file outside the workbook")]
    [InlineData(PictureSource.Dangling, null, "the workbook does not hold it, or the part that names it cannot be read")]
    [InlineData(PictureSource.Embedded, "xl/media/image9.wmf", "'xl/media/image9.wmf' is a kind of image that is not drawn, or it cannot be read")]
    public void A_picture_that_cannot_be_drawn_keeps_its_room_and_says_why(PictureSource source, string? part, string reason)
    {
        (TokenizedHeaderFooter tokens, CompatibilityReport report) =
            Resolve("&L&G", Picture("LH") with { Source = source, ImagePartName = part });

        HeaderFooterPictureToken token = tokens.Left.ShouldHaveSingleItem().ShouldBeOfType<HeaderFooterPictureToken>();
        token.Plan.ShouldBeNull();
        token.Picture.WidthPt.ShouldBe(60.0);

        FeatureEntry entry = report.Feature(Features.F_LAY_HfPicture, FeatureStatus.Unsupported).ShouldNotBeNull();
        entry.Locations.ShouldBe([AtPicture]);
        ReportWarning warning = report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(LayoutWarnings.HeaderFooterPictureNotRendered);
        warning.Message.ShouldBe($"Header/footer picture (&G) not rendered: {reason}");
        warning.Location.ShouldBe(AtPicture);
    }

    [Fact]
    public void A_picture_whose_bytes_do_not_decode_is_lost_where_they_have_to_be_read()
    {
        var media = new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase)
        {
            [Part] = new MediaImage(Part, "png", new byte[] { 0x89, 0x50, 0x4E, 0x47 }, 2, 2, HasAlpha: false),
        };

        (_, CompatibilityReport report) = Resolve(
            "&L&G",
            [Picture("LH") with { Crop = new PictureCrop(50_000, 0, 0, 0) }],
            media);

        report.Feature(Features.F_LAY_HfPicture, FeatureStatus.Unsupported).ShouldNotBeNull();
        report.Warnings(LayoutWarnings.HeaderFooterPictureNotRendered).ShouldHaveSingleItem();
    }

    [Fact]
    public void Markup_that_is_not_drawn_is_named_and_the_picture_is_drawn_without_it()
    {
        (TokenizedHeaderFooter tokens, CompatibilityReport report) = Resolve(
            "&L&G",
            Picture("LH") with { Constructs = new PictureConstructs(["v:shape/@stroked"]) });

        tokens.Left[0].ShouldBeOfType<HeaderFooterPictureToken>().Plan.ShouldNotBeNull();
        report.Feature(Features.F_LAY_HfPicture, FeatureStatus.Approximated).ShouldNotBeNull();
        report.Feature(Features.F_LAY_HfPicture, FeatureStatus.Rendered).ShouldBeNull();
        report.Warnings.ShouldHaveSingleItem().Message.ShouldContain("v:shape/@stroked");
    }

    [Theory]
    [InlineData(PictureSource.None, 0)]
    [InlineData(PictureSource.Embedded, 100_000)]
    public void A_shape_that_shows_nothing_of_a_picture_prints_nothing_as_in_Excel(PictureSource source, int cropped)
    {
        (_, CompatibilityReport report) = Resolve(
            "&L&G",
            Picture("LH") with { Source = source, Crop = new PictureCrop(cropped, 0, 0, 0) });

        report.Feature(Features.F_LAY_HfPicture, FeatureStatus.Skipped).ShouldNotBeNull();
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_theme_colour_is_the_workbooks_own_with_its_tint_as_a_cells()
    {
        ReportBuilder report = LayoutReport.Builder();
        var resolution = new HeaderFooterResolution(Sources(Media()), SvgHarness.Theme(accent1: 0x4472C4u), report);

        TokenizedHeaderFooter tokens = resolution.Resolve(
            TestSheets.Of(),
            HeaderFooterVariant.Odd,
            footer: false,
            HeaderFooterTokenizer.Tokenize("&K04-024&Ba", report, AtSheet));

        // 4472C4, a quarter darker: 305498 on Excel's own page of such a header.
        tokens.Center.ShouldBe(
        [
            new HeaderFooterColorToken(Rgba.FromRgb(0x30, 0x56, 0x99)),
            new HeaderFooterToggleToken(HeaderFooterToggle.Bold),
            new HeaderFooterTextToken("a"),
        ]);
        LayoutReport.Seal(report).Features.ShouldBeEmpty();
    }

    [Fact]
    public void A_theme_colour_without_a_theme_is_black_and_the_report_says_so()
    {
        (TokenizedHeaderFooter tokens, CompatibilityReport report) = Resolve("&K04-024a");

        tokens.Center[0].ShouldBe(new HeaderFooterColorToken(Rgba.Black));
        FeatureEntry entry = report.Feature(Features.F_LAY_Hf, FeatureStatus.Approximated).ShouldNotBeNull();
        entry.Detail.ShouldBe(HeaderFooterResolution.ThemeColorMissingDetail);
        entry.Locations.ShouldBe([AtSheet]);
    }

    [Theory]
    [InlineData("Georgia", "Verdana")]
    [InlineData(null, null)]
    public void A_dash_is_the_themes_body_typeface_and_a_plus_its_heading_typeface(string? body, string? heading)
    {
        // Rule 3, measured: beside a first font of Arial the text after `-` prints in the theme's Georgia. A theme
        // without typefaces leaves the default family, which is the first font's.
        ReportBuilder report = LayoutReport.Builder();
        var theme = new ResolvedTheme(new Rgba?[ResolvedTheme.SlotCount], heading, body);
        TokenizedHeaderFooter tokens = new HeaderFooterResolution(Sources(Media()), theme, report).Resolve(
            TestSheets.Of(),
            HeaderFooterVariant.Odd,
            footer: false,
            HeaderFooterTokenizer.Tokenize("&\"-,Bold\"&\"+,Italic\"&\"Arial,Regular\"", report, AtSheet));

        tokens.Center.ShouldBe(
        [
            new HeaderFooterFontToken(body, Bold: true, Italic: false) { OfTheme = true },
            new HeaderFooterFontToken(heading, Bold: false, Italic: true) { OfTheme = true },
            new HeaderFooterFontToken("Arial", Bold: false, Italic: false),
        ]);
        LayoutReport.Seal(report).Features.ShouldBeEmpty();
    }

    private static HeaderFooterPicture Picture(string place) => new(place, 60.0, 30.0, PictureSource.Embedded, Part);

    private static IReadOnlyDictionary<string, MediaImage> Media() => PictureFramePainterTests.Media(Part);

    private PictureSources Sources(IReadOnlyDictionary<string, MediaImage> media) =>
        new(new ImageTable(media), new SvgPictureTranslations(null, _governor, SvgLimits.Defaults), _governor);

    private (TokenizedHeaderFooter Tokens, CompatibilityReport Report) Resolve(string text, params HeaderFooterPicture[] pictures) =>
        Resolve(text, pictures, Media());

    private (TokenizedHeaderFooter Tokens, CompatibilityReport Report) Resolve(
        string text,
        IReadOnlyList<HeaderFooterPicture> pictures,
        IReadOnlyDictionary<string, MediaImage> media,
        HeaderFooterVariant variant = HeaderFooterVariant.Odd,
        bool footer = false)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        TokenizedHeaderFooter tokens = new HeaderFooterResolution(Sources(media), theme: null, report).Resolve(
            TestSheets.Of() with { HeaderPictures = pictures },
            variant,
            footer,
            HeaderFooterTokenizer.Tokenize(text, report, AtSheet));
        return (tokens, LayoutReport.Seal(report));
    }
}
