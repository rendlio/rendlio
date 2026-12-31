using System.Xml;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.12: the pictures of a sheet's headers and footers, out of the VML part its <c>legacyDrawingHF</c> names.
/// </summary>
public sealed class HeaderPictureReaderTests
{
    private const string Vml = "xl/drawings/vmlDrawing1.vml";
    private const string Image = "xl/media/image1.png";

    [Fact]
    public void A_shape_is_the_picture_of_the_place_its_id_names()
    {
        IReadOnlyList<HeaderFooterPicture> pictures = Parse(
            Shape("LH") + Shape("cfEven") + Shape("RHFIRST") + Shape("_x0000_s1025") + Shape("LHODD") + Shape("LH", "width:1pt"));

        pictures.Select(static picture => picture.Place).ShouldBe(["LH", "CFEVEN", "RHFIRST"]);
        pictures[0].ShouldBe(new HeaderFooterPicture("LH", 60.0, 30.0, PictureSource.Embedded, Image));
        HeaderPictureReader.Places.Count.ShouldBe(18);
    }

    [Theory]
    [InlineData("width:60pt;height:30pt", 60.0, 30.0)]
    [InlineData("position:absolute; WIDTH : 80px ;height:2in", 60.0, 144.0)]
    [InlineData("width:2.54cm;height:25.4mm", 72.0, 72.0)]
    [InlineData("width:3pc;height:40", 36.0, 30.0)]
    [InlineData("height:1e21pt;width:-5pt", 0.0, 20_000.0)]
    [InlineData("width:0;height:NaN", 0.0, Unstated)]
    [InlineData("width:1e999pt;height:Infinitypt", Unstated, Unstated)]
    [InlineData("width:5em;height:", Unstated, Unstated)]
    [InlineData("margin-width:5pt;;:;width", Unstated, Unstated)]
    [InlineData(null, Unstated, Unstated)]
    public void The_size_is_what_the_style_states_and_never_out_of_bounds(string? style, double widthPt, double heightPt)
    {
        HeaderFooterPicture picture = Parse(Shape("LH", style)).ShouldHaveSingleItem();

        picture.WidthPt.ShouldBe(widthPt, tolerance: 1e-9);
        picture.HeightPt.ShouldBe(heightPt, tolerance: 1e-9);
    }

    [Theory]
    [InlineData("cropleft=\"16384f\" cropbottom=\".5\"", 25_000, 0, 0, 50_000)]
    [InlineData("croptop=\"-6554f\"", 0, -10_001, 0, 0)]
    [InlineData("cropright=\"1e21\" croptop=\"-1e21f\"", 0, -1_000_000, 1_000_000, 0)]
    [InlineData("cropleft=\"NaN\" cropright=\"f\"", 0, 0, 0, 0)]
    public void What_is_cut_off_is_a_fraction_of_the_source(string crops, int left, int top, int right, int bottom)
    {
        PictureCrop expected = new(left, top, right, bottom);

        Parse(Shape("LH", image: crops)).ShouldHaveSingleItem().Crop
            .ShouldBe(expected == default ? null : expected);
    }

    [Theory]
    [InlineData("grayscale=\"t\"", true, null, 0, 0)]
    [InlineData("grayscale=\"t\" bilevel=\"t\"", false, 50_000, 0, 0)]
    [InlineData("gain=\"19661f\" blacklevel=\"22938f\"", false, null, 70_001, -70_000)]
    [InlineData("gain=\"2\" blacklevel=\"-.1\"", false, null, -20_000, 50_000)]
    [InlineData("gain=\"1e300\" blacklevel=\"1e300\"", false, null, 100_000, 99_999)]
    [InlineData("gain=\"-4\"", false, null, 0, -100_000)]
    public void The_effects_on_its_colours_are_the_ones_a_blip_has(string effects, bool grey, int? twoLevels, int bright, int contrast)
    {
        PictureRecolour recolour = Parse(Shape("LH", image: effects)).ShouldHaveSingleItem()
            .Constructs.ShouldNotBeNull().Recolour.ShouldNotBeNull();

        recolour.Greyscale.ShouldBe(grey);
        recolour.ShouldBe(new PictureRecolour(
            null,
            grey,
            twoLevels,
            bright == 0 && contrast == 0 ? null : new PictureLuminance(bright, contrast)));
    }

    [Fact]
    public void A_colour_that_is_made_transparent_keeps_its_channels()
    {
        Parse(Shape("LH", image: "chromakey=\"#FF0080\"")).ShouldHaveSingleItem()
            .Constructs.ShouldNotBeNull().Recolour.ShouldNotBeNull()
            .Key.ShouldBe(new PictureColourKey(Rgba.FromRgb(0xFF0080), new Rgba(0xFF008000)));
    }

    [Theory]
    [InlineData("stroked=\"t\"", "", "v:shape/@stroked")]
    [InlineData("filled=\"true\"", "", "v:shape/@filled")]
    [InlineData("", "gamma=\".5\"", "v:imagedata/@gamma")]
    [InlineData("", "chromakey=\"red\"", "v:imagedata/@chromakey")]
    public void Markup_that_is_not_drawn_is_named(string shape, string image, string expected)
    {
        Parse(Shape("LH", image: image, shape: shape)).ShouldHaveSingleItem()
            .Constructs.ShouldNotBeNull().Elements.ShouldBe([expected]);
    }

    [Fact]
    public void A_shape_without_an_image_has_no_source_and_the_shapes_after_it_are_read()
    {
        IReadOnlyList<HeaderFooterPicture> pictures = Parse(
            "<v:shape id=\"LH\"/><v:shape id=\"CH\"><v:textbox/></v:shape><v:group>" + Shape("RH") + "</v:group>");

        pictures.Select(static picture => (picture.Place, picture.Source)).ShouldBe(
            [("LH", PictureSource.None), ("CH", PictureSource.None), ("RH", PictureSource.Embedded)]);
    }

    [Theory]
    [InlineData("../media/image1.png", false, PictureSource.Embedded, Image)]
    [InlineData("../media/image2.png", false, PictureSource.Dangling, null)]
    [InlineData("file:///C:/logo.png", true, PictureSource.Linked, null)]
    public void The_image_is_found_through_the_parts_own_relationships(string target, bool external, PictureSource source, string? part)
    {
        WorksheetRunResult run = Read(
            Document(Shape("LH")),
            TestPackage.Rels(Rel.Office("rId1", "image", target) with { External = external }));

        HeaderFooterPicture picture = run.Only.Sheet.HeaderPictures.ShouldHaveSingleItem();
        (picture.Source, picture.ImagePartName).ShouldBe((source, part));
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Without_relationships_an_id_leads_nowhere()
    {
        Read(Document(Shape("LH")), relationships: null)
            .Only.Sheet.HeaderPictures.ShouldHaveSingleItem().Source.ShouldBe(PictureSource.Dangling);
    }

    [Theory]
    [InlineData("<xml><v:shape", ParseWarnings.MalformedOptionalPart)]
    [InlineData("<?xml version=\"1.0\" encoding=\"windows-1252\"?><xml/>", ParseWarnings.MalformedOptionalPart)]
    [InlineData(null, null)]
    public void A_part_that_cannot_be_read_costs_the_logos_and_not_the_workbook(string? content, string? warning)
    {
        WorksheetRunResult run = Read(content, relationships: null);

        run.Fault.ShouldBeNull();
        run.Only.Sheet.HeaderPictures.Count.ShouldBe(18);
        run.Only.Sheet.HeaderPictures.ShouldAllBe(static picture => picture.Source == PictureSource.Dangling);
        run.Warnings.Select(static one => one.Code).ShouldBe(warning is null ? [] : [warning]);
    }

    [Fact]
    public void A_sheet_that_names_no_part_has_no_pictures()
    {
        WorksheetRun.Build(Package(string.Empty, Document(Shape("LH")), relationships: null))
            .Only.Sheet.HeaderPictures.ShouldBeEmpty();
    }

    private const double Unstated = 1000.0 * 72.0 / 168.0;

    private static string Shape(string id, string? style = "width:60pt;height:30pt", string image = "", string shape = "") =>
        $"""<v:shape id="{id}"{(style is null ? string.Empty : $" style=\"{style}\"")} {shape}><v:imagedata o:relid="rId1" {image}/></v:shape>""";

    private static string Document(string shapes) =>
        $"""<xml xmlns:v="urn:schemas-microsoft-com:vml" xmlns:o="urn:schemas-microsoft-com:office:office">{shapes}</xml>""";

    private static IReadOnlyList<HeaderFooterPicture> Parse(string shapes)
    {
        using var reader = XmlReader.Create(new StringReader(Document(shapes)));
        return HeaderPictureReader.Parse(reader, static _ => (PictureSource.Embedded, Image));
    }

    private static WorksheetRunResult Read(string? vml, string? relationships) =>
        WorksheetRun.Build(Package("""<legacyDrawingHF r:id="rIdH"/>""", vml, relationships));

    private static byte[] Package(string element, string? vml, string? relationships) => TestPackage.Of(
    [
        (
            "[Content_Types].xml",
            TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType))),
        ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
        ("xl/workbook.xml", TestPackage.Workbook()),
        ("xl/_rels/workbook.xml.rels", TestPackage.Rels(Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"))),
        ("xl/worksheets/sheet1.xml", TestPackage.Worksheet("<sheetData/>" + element)),
        ("xl/worksheets/_rels/sheet1.xml.rels", TestPackage.Rels(Rel.Office("rIdH", "vmlDrawing", "../drawings/vmlDrawing1.vml"))),
        (Image, "not looked at here"),
        .. vml is null ? [] : new[] { (Vml, vml) },
        .. relationships is null ? [] : new[] { ("xl/drawings/_rels/vmlDrawing1.vml.rels", relationships) },
    ]);
}
