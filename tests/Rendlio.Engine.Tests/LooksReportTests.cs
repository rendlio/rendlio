using System.Globalization;
using Rendlio.Ir;
using Rendlio.Layout;
using Rendlio.Ooxml;
using Rendlio.Report;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// What the report says of the effects and the picture fills of FS-19 §6 and §4.2, one shape to a workbook, and what a file
/// whose numbers are beyond all measure does to them. What they look like is <see cref="LooksConversionTests"/>'.
/// </summary>
public sealed class LooksReportTests
{
    private const string Solid = """<a:solidFill><a:srgbClr val="4472C4"/></a:solidFill>""";
    private const string NoFill = "<a:noFill/>";
    private const string Shadow = """<a:outerShdw blurRad="50800" dist="50800" dir="2700000"><a:srgbClr val="000000"/></a:outerShdw>""";
    private const string Mirror = """<a:reflection stA="50000" endPos="50000" sy="-100000" algn="bl" rotWithShape="0"/>""";
    private const string Words = "<xdr:txBody><a:bodyPr/><a:p><a:r><a:rPr lang=\"en-US\"><a:latin typeface=\"Arial\"/></a:rPr><a:t>Text</a:t></a:r></a:p></xdr:txBody>";
    private const string Scene = """<a:scene3d><a:camera prst="orthographicFront"/><a:lightRig rig="threePt" dir="t"/></a:scene3d>""";
    private const string Whole = "<a:stretch><a:fillRect/></a:stretch>";

    /// <summary>
    /// An effect that is drawn is nothing to report, and one that is not is one <c>approximated</c> and one W4205,
    /// however many there are.
    /// </summary>
    /// <param name="fill">The shape's fill.</param>
    /// <param name="effects">What stands after its line.</param>
    /// <param name="text">Its text body.</param>
    /// <param name="lost">Whether something is missing on the page.</param>
    [Theory]
    [InlineData(Solid, "<a:effectLst>" + Shadow + "</a:effectLst>", "", false)]
    [InlineData(Solid, "<a:effectLst>" + Shadow + "</a:effectLst>", Words, false)]
    [InlineData(Solid, "<a:effectLst>" + Mirror + "</a:effectLst>", "", false)]
    [InlineData(Solid, """<a:effectLst><a:glow rad="63500"><a:srgbClr val="FF0000"/></a:glow><a:softEdge rad="12700"/></a:effectLst>""", "", false)]
    [InlineData(Solid, Scene, "", false)]
    [InlineData(Solid, Scene + """<a:sp3d extrusionH="63500" z="12700" prstMaterial="plastic"><a:bevelT prst="artDeco"/><a:bevelB/></a:sp3d>""", Words, false)]
    [InlineData(Solid, """<a:sp3d contourW="12700" prstMaterial="metal"><a:bevelT/></a:sp3d>""", "", false)]
    [InlineData(Solid, Scene + """<a:sp3d prstMaterial="metal"/>""", "", true)]
    [InlineData(Solid, Scene + """<a:sp3d contourW="12700"><a:bevelT/></a:sp3d>""", "", true)]
    [InlineData(Solid, Scene + """<a:sp3d prstMaterial="flat"><a:bevelT/></a:sp3d>""", "", true)]
    [InlineData(Solid, """<a:scene3d><a:camera prst="isometricTopUp"/><a:lightRig rig="threePt" dir="t"/></a:scene3d>""", "", true)]
    [InlineData(Solid, """<a:scene3d><a:camera prst="orthographicFront"><a:rot lat="0" lon="0" rev="1200000"/></a:camera><a:lightRig rig="threePt" dir="t"/></a:scene3d>""", "", true)]
    [InlineData(Solid, """<a:effectLst><a:blur rad="12700"/></a:effectLst>""", "", true)]
    [InlineData(Solid, """<a:effectLst><a:blur rad="12700"/><a:fillOverlay blend="over"><a:noFill/></a:fillOverlay></a:effectLst><a:sp3d><a:bevelT/></a:sp3d>""", "", true)]
    [InlineData(Solid, """<a:effectLst><a:prstShdw prst="shdw13" dist="50800"><a:srgbClr val="000000"/></a:prstShdw></a:effectLst>""", "", true)]
    [InlineData(Solid, """<a:effectLst><a:reflection stA="50000" sx="50000" sy="-100000"/></a:effectLst>""", "", true)]
    [InlineData(Solid, "<a:effectDag/>", "", true)]
    [InlineData(Solid, "<a:effectLst>" + Mirror + "</a:effectLst>", Words, false)]
    [InlineData(NoFill, "<a:effectLst>" + Shadow + "</a:effectLst>", Words, false)]
    [InlineData(NoFill, "<a:effectLst>" + Shadow + "</a:effectLst>", "", false)]
    public void An_effect_that_is_not_drawn_is_reported_once(string fill, string effects, string text, bool lost)
    {
        using ConversionRunResult run = Convert(Shape(fill + "<a:ln><a:noFill/></a:ln>" + effects, text));

        run.Outcome.Failure.ShouldBeNull();
        run.Report.Warnings.Count(static warning => warning.Code == ShapeWarnings.EffectsNotRendered).ShouldBe(lost ? 1 : 0);
        run.Report.Features
            .Where(static entry => entry.Id == Features.F_LAY_Shape || entry.Id == Features.F_LAY_Textbox)
            .Count(static entry => entry.Status == FeatureStatus.Approximated)
            .ShouldBe(lost ? 1 : 0);
        run.Outcome.ExitCode.ShouldBe(lost ? 1 : 0);
    }

    /// <summary>The effects of a whole group are not its members', and the group says that they are missing.</summary>
    [Fact]
    public void The_effects_of_a_group_are_reported_as_missing()
    {
        const string place = """<a:xfrm><a:off x="0" y="0"/><a:ext cx="1270000" cy="1270000"/><a:chOff x="0" y="0"/><a:chExt cx="1270000" cy="1270000"/></a:xfrm>""";
        using ConversionRunResult run = Convert(
            $"""<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="3" name="Group"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr>{place}<a:effectLst>{Shadow}</a:effectLst></xdr:grpSpPr>{Shape(Solid)}</xdr:grpSp>""");

        run.Report.Warnings.ShouldHaveSingleItem(ShapeWarnings.EffectsNotRendered);
        run.Outcome.ExitCode.ShouldBe(1);
    }

    /// <summary>A picture fill is drawn and nothing to report; one whose picture is not in the file is missing, and W4204 says so.</summary>
    /// <param name="blip">The fill's <c>a:blip</c>.</param>
    /// <param name="drawn">Whether the page has the picture.</param>
    [Theory]
    [InlineData("""<a:blip r:embed="rId1"/>""", true)]
    [InlineData("""<a:blip r:embed="rId7"/>""", false)]
    [InlineData("""<a:blip r:link="rId1"/>""", false)]
    [InlineData("<a:blip/>", false)]
    public void A_picture_fill_without_its_picture_is_reported(string blip, bool drawn)
    {
        using ConversionRunResult run = Convert(Shape("<a:blipFill>" + blip + Whole + "</a:blipFill>"), emitIr: true);

        run.Outcome.Failure.ShouldBeNull();
        Page(run).Ops.OfType<IrImageOp>().Count().ShouldBe(drawn ? 1 : 0);
        run.Report.Warnings.Count(static warning => warning.Code == ShapeWarnings.PictureFillNotRendered).ShouldBe(drawn ? 0 : 1);
        Approximated(run, Features.F_LAY_Shape).ShouldBe(drawn ? 0 : 1);
        run.Outcome.ExitCode.ShouldBe(drawn ? 0 : 1);
    }

    /// <summary>
    /// A picture fill that is drawn without one of its blip's effects, or from the raster beside an SVG, is an
    /// approximation, and the report has it.
    /// </summary>
    /// <param name="inside">What stands in the <c>a:blip</c>.</param>
    /// <param name="feature">The entry that says so.</param>
    [Theory]
    [InlineData("""<a:duotone><a:srgbClr val="000000"/><a:srgbClr val="FFFFFF"/></a:duotone>""", Features.F_LAY_Shape)]
    [InlineData("""<a:extLst><a:ext uri="{96DAC541-7B7A-43D3-8B79-37D633B846F1}"><asvg:svgBlip xmlns:asvg="http://schemas.microsoft.com/office/drawing/2016/SVG/main" r:embed="rId1"/></a:ext></a:extLst>""", Features.F_IMG_Svg)]
    public void What_is_missing_of_a_picture_fill_is_reported(string inside, string feature)
    {
        using ConversionRunResult run = Convert(
            Shape("""<a:blipFill><a:blip r:embed="rId1">""" + inside + "</a:blip>" + Whole + "</a:blipFill>"), emitIr: true);

        Page(run).Ops.OfType<IrImageOp>().Count().ShouldBe(1);
        Approximated(run, feature).ShouldBe(1);
        run.Outcome.ExitCode.ShouldBe(1);
    }

    private static int Approximated(ConversionRunResult run, string feature) =>
        run.Report.Features.Count(entry => entry.Id == feature && entry.Status == FeatureStatus.Approximated);

    /// <summary>
    /// Every number of an effect and of a tile at the end of its range: the page is drawn or a limit ends the run, and
    /// never a fault of the program's own.
    /// </summary>
    /// <param name="look">The shape's fill, line and effects.</param>
    [Theory]
    [InlineData(Solid + """<a:effectLst><a:outerShdw blurRad="9223372036854775807" dist="9223372036854775807" dir="21599999" sx="2147483647" sy="-2147483648" kx="5399999" ky="-5399999"><a:srgbClr val="000000"/></a:outerShdw></a:effectLst>""")]
    [InlineData(Solid + """<a:effectLst><a:outerShdw blurRad="-1" dist="-1" dir="-2147483648" sx="0" sy="0"><a:srgbClr val="000000"/></a:outerShdw></a:effectLst>""")]
    [InlineData(Solid + """<a:effectLst><a:glow rad="9223372036854775807"><a:srgbClr val="FF0000"/></a:glow></a:effectLst>""")]
    [InlineData(Solid + """<a:effectLst><a:softEdge rad="9223372036854775807"/></a:effectLst>""")]
    [InlineData(Solid + """<a:effectLst><a:innerShdw blurRad="9223372036854775807" dist="9223372036854775807"><a:srgbClr val="FF0000"/></a:innerShdw></a:effectLst>""")]
    [InlineData(Solid + """<a:effectLst><a:reflection blurRad="9223372036854775807" dist="9223372036854775807" stA="2147483647" endPos="-5" sy="-2147483648"/></a:effectLst>""")]
    [InlineData(Solid + """<a:ln w="20116800"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln><a:effectLst><a:outerShdw blurRad="1" dist="1"><a:srgbClr val="000000"/></a:outerShdw><a:glow rad="1"><a:srgbClr val="FF0000"/></a:glow></a:effectLst>""")]
    [InlineData(Solid + """<a:ln w="20116800" cmpd="tri"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:miter lim="2147483647"/></a:ln>""")]
    [InlineData(Solid + """<a:scene3d><a:camera prst="orthographicFront"/><a:lightRig rig="threePt" dir="t"><a:rot lat="21599999" lon="-21599999" rev="2147483647"/></a:lightRig></a:scene3d><a:sp3d extrusionH="9223372036854775807"><a:bevelT w="9223372036854775807" h="9223372036854775807"/></a:sp3d>""")]
    [InlineData(Solid + Scene + """<a:sp3d><a:bevelT w="1" h="9223372036854775807" prst="riblet"/></a:sp3d>""")]
    [InlineData("""<a:noFill/><a:ln w="20116800"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln>""" + Scene + """<a:sp3d><a:bevelT w="27273042316900" h="1"/></a:sp3d>""")]
    [InlineData("""<a:blipFill><a:blip r:embed="rId1"/><a:tile tx="9223372036854775807" ty="-9223372036854775808" sx="1" sy="1"/></a:blipFill>""")]
    [InlineData("""<a:blipFill><a:blip r:embed="rId1"/><a:tile sx="2147483647" sy="-2147483648"/></a:blipFill>""")]
    [InlineData("""<a:blipFill><a:blip r:embed="rId1"/><a:tile sx="0" sy="0"/></a:blipFill>""")]
    [InlineData("""<a:blipFill><a:blip r:embed="rId1"/><a:srcRect l="-2147483648" r="-2147483648"/><a:stretch><a:fillRect l="-2147483648" t="2147483647" r="2147483647" b="-2147483648"/></a:stretch></a:blipFill>""")]
    public void Numbers_beyond_all_measure_end_no_conversion_with_a_fault(string look)
    {
        foreach (string size in (string[])["1270000", "9223372036854775807"])
        {
            using ConversionRunResult run = Convert(Shape(look), size, emitIr: true);

            if (run.Outcome.Failure is { } failure)
            {
                failure.ShouldBeOfType<ResourceLimitException>(failure.ToString());
                run.Report.Result.ExitCode.ShouldBe(4);
            }
            else
            {
                IrValidator.Validate(IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)))).IsValid.ShouldBeTrue();
            }
        }
    }

    /// <summary>
    /// A path of a body that is not painted may lie anywhere. Here it lies further off than the whole numbers of a pixel go, on either
    /// side of the shape, and .NET 8 makes another number of such a one than .NET 10.
    /// </summary>
    /// <param name="x">Where its first corner is, in widths of the shape.</param>
    /// <param name="y">And how far down, in heights of it.</param>
    [Theory]
    [InlineData(1, 2147483647)]
    [InlineData(2147483647, 2147483647)]
    [InlineData(1, 27000000000000)]
    [InlineData(1, -2147483647)]
    [InlineData(-2147483647, 1)]
    [InlineData(1, -27000000000000)]
    public void A_part_of_a_body_that_lies_far_away_is_no_fault(long x, long y)
    {
        const string box = """<a:path w="1" h="1"><a:moveTo><a:pt x="0" y="0"/></a:moveTo><a:lnTo><a:pt x="1" y="0"/></a:lnTo><a:lnTo><a:pt x="1" y="1"/></a:lnTo><a:lnTo><a:pt x="0" y="1"/></a:lnTo><a:close/></a:path>""";
        string far = string.Create(
            CultureInfo.InvariantCulture,
            $"""<a:path w="1" h="1" stroke="0"><a:moveTo><a:pt x="{x}" y="{y}"/></a:moveTo><a:lnTo><a:pt x="{x - 10}" y="{y}"/></a:lnTo><a:lnTo><a:pt x="{x - 10}" y="{y - 10}"/></a:lnTo></a:path>""");
        string shape = Shape(Solid + "<a:ln><a:noFill/></a:ln>" + Scene + """<a:sp3d><a:bevelT w="127000" h="127000"/></a:sp3d>""")
            .Replace("""<a:prstGeom prst="rect"><a:avLst/></a:prstGeom>""", $"<a:custGeom><a:pathLst>{box}{far}</a:pathLst></a:custGeom>", StringComparison.Ordinal);

        using ConversionRunResult run = Convert(shape, emitIr: true);

        run.Outcome.Failure.ShouldBeNull();
        Page(run).Ops.OfType<IrImageOp>().ShouldHaveSingleItem();
    }

    /// <summary>
    /// The pixels of effects are counted over the workbook, before they are painted: a file of a few kilobytes that
    /// asks for more ends at the limit, as with its edited pictures. No two of its shapes are the same.
    /// </summary>
    [Fact]
    public void A_sheet_full_of_shadows_ends_at_the_limit_on_edited_pixels()
    {
        const string large = "3000000";
        string shapes = string.Concat(Enumerable.Range(12_700, 12).Select(static distance =>
            Shape(Solid + $"""<a:effectLst><a:innerShdw blurRad="12700" dist="{distance}"><a:srgbClr val="FF0000"/></a:innerShdw></a:effectLst>""")));
        string group = $"""<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="3" name="Group"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="{large}" cy="{large}"/><a:chOff x="0" y="0"/><a:chExt cx="1270000" cy="1270000"/></a:xfrm></xdr:grpSpPr>{shapes}</xdr:grpSp>""";

        using ConversionRunResult run = HostileWorkbookTests.Convert(
            Sheet, drawing: Anchor(group, large), limits: ResourceLimits.Defaults with { MaxEditedPixels = 4_000_000 });

        run.Outcome.Failure.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(LimitKind.EditedPixels);
        run.Report.Result.ExitCode.ShouldBe(4);
        run.Report.Warnings.ShouldHaveSingleItem(SecurityWarnings.EditedPixelsExceeded).Message.ShouldStartWith("Edited pictures and painted effects total ");
    }

    /// <summary>
    /// The pixels of a run's effects are given back when they are painted, but for those that the shadow of the shape
    /// shows as well: they are kept until it is painted, and so they count four times more.
    /// </summary>
    /// <param name="look">The effects of the shape.</param>
    /// <param name="ends">Whether the limit ends the conversion.</param>
    [Theory]
    [InlineData("", false)]
    [InlineData("<a:effectLst>" + Shadow + "</a:effectLst>", true)]
    public void The_effects_of_letters_count_for_more_where_the_shadow_of_their_shape_shows_them(string look, bool ends)
    {
        string body = "<xdr:txBody><a:bodyPr/>" + string.Concat(Enumerable.Repeat(
            """<a:p><a:r><a:rPr lang="en-US" sz="1200"><a:effectLst><a:glow rad="63500"><a:srgbClr val="FF0000"/></a:glow></a:effectLst><a:latin typeface="Arial"/></a:rPr><a:t>Words</a:t></a:r></a:p>""", 6)) + "</xdr:txBody>";

        using ConversionRunResult run = HostileWorkbookTests.Convert(
            Sheet, Styles, drawing: Anchor(Shape(NoFill + look, body), "1270000"), limits: ResourceLimits.Defaults with { MaxEditedPixels = 100_000 });

        (run.Outcome.Failure is ResourceLimitException { Kind: LimitKind.EditedPixels }).ShouldBe(ends);
    }

    /// <summary>
    /// The strips of compound lines are made of their corners and dashes, and a file of a few kilobytes can ask for more of them
    /// than memory holds. Those of a workbook are counted together, and from the line on that is one too many a line is drawn
    /// as one and reported: here the second of two, whose dashes are a millionth of an inch long.
    /// </summary>
    [Fact]
    public void Compound_lines_with_more_dashes_than_are_drawn_are_single_ones_and_reported()
    {
        static string Lined(string width) =>
            Shape(NoFill + $"""<a:ln w="{width}" cmpd="dbl"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:prstDash val="sysDot"/></a:ln>""");
        using ConversionRunResult run = HostileWorkbookTests.Convert(
            Sheet, Styles, drawing: Anchor(Lined("12700"), "1270000") + Anchor(Lined("1"), "1270000"), emitIr: true);

        run.Outcome.Failure.ShouldBeNull();
        Page(run).Ops.OfType<IrFillPathOp>().ShouldHaveSingleItem();
        Page(run).Ops.OfType<IrStrokePathOp>().ShouldHaveSingleItem().Dash.ShouldNotBeNull();
        run.Report.Warnings.ShouldHaveSingleItem(ShapeWarnings.LineApproximated).Message.ShouldContain("more corners and dashes of such lines than are drawn");
        run.Report.Features.Single(static entry => entry.Id == Features.F_LAY_Shape && entry.Status == FeatureStatus.Approximated)
            .Detail.ShouldNotBeNull().ShouldContain("more than 100,000 corners and dashes");
        run.Outcome.ExitCode.ShouldBe(1);
    }

    /// <summary>
    /// The letters of a text are drawn as outlines up to 5,000 of them. One letter more, and the text stands level in
    /// its plain colour, and the report says so. A text without a look may be as long as it likes.
    /// </summary>
    /// <param name="letters">How many letters it has.</param>
    /// <param name="warp">Its warp.</param>
    /// <param name="bent">Whether they are drawn as outlines.</param>
    /// <param name="lost">Whether the report has to say that they are not.</param>
    [Theory]
    [InlineData(5_000, "textPlain", true, false)]
    [InlineData(5_001, "textPlain", false, true)]
    [InlineData(5_001, "textNoShape", false, false)]
    public void A_text_with_more_letters_than_are_outlined_is_plain_and_reported(int letters, string warp, bool bent, bool lost)
    {
        string body = $"""<xdr:txBody><a:bodyPr wrap="none"><a:prstTxWarp prst="{warp}"/></a:bodyPr><a:p><a:r><a:rPr lang="en-US"><a:latin typeface="Arial"/></a:rPr><a:t>{new string('a', letters)}</a:t></a:r></a:p></xdr:txBody>""";
        using ConversionRunResult run = Convert(Shape(NoFill, body), emitIr: true);

        run.Outcome.Failure.ShouldBeNull();
        IrTextOp text = Page(run).Ops.OfType<IrTextOp>().Single(static op => op.Glyphs.Count > 1);
        (text.Rgba & 0xFFu).ShouldBe(bent ? 0u : 0xFFu);
        Page(run).Ops.OfType<IrFillPathOp>().Count().ShouldBe(bent ? 1 : 0);
        run.Report.Warnings.Count(static warning => warning.Code == ShapeWarnings.TextApproximated && warning.Message.Contains("more than 5,000 letters", StringComparison.Ordinal))
            .ShouldBe(lost ? 1 : 0);
        Approximated(run, Features.F_LAY_Textbox).ShouldBe(lost ? 1 : 0);
    }

    /// <summary>
    /// Vertical text that a warp bends and that Excel arranges by its script: two lines of <c>mongolianVert</c>, whose last one
    /// Excel prints first, and Chinese letters of <c>eaVert</c>, which it lays on their side. Ours are level ones, and the report
    /// says so. Of <c>vert</c> it has nothing to say: that one is level in Excel too.
    /// </summary>
    /// <param name="vertical">How the text stands.</param>
    /// <param name="lines">Its lines.</param>
    /// <param name="reported">Whether the report names it.</param>
    [Theory]
    [InlineData("mongolianVert", "First|Second", true)]
    [InlineData("eaVert", "\u5E74\u5EA6", true)]
    [InlineData("vert", "First|Second", false)]
    public void Bent_text_that_is_arranged_by_its_script_in_Excel_is_reported(string vertical, string lines, bool reported)
    {
        string body = $"""<xdr:txBody><a:bodyPr wrap="none" vert="{vertical}"><a:prstTxWarp prst="textPlain"/></a:bodyPr>{string.Concat(lines.Split('|').Select(static line => $"""<a:p><a:r><a:rPr lang="en-US"/><a:t>{line}</a:t></a:r></a:p>"""))}</xdr:txBody>""";
        using ConversionRunResult run = Convert(Shape(NoFill, body));

        run.Outcome.Failure.ShouldBeNull();
        string[] said = [.. run.Report.Warnings.Where(static warning => warning.Code == ShapeWarnings.TextApproximated).Select(static warning => warning.Message)];
        said.Length.ShouldBe(reported ? 1 : 0);
        said.ShouldAllBe(static message => message.Contains("@vert drawn as vert", StringComparison.Ordinal));
        Approximated(run, Features.F_LAY_Textbox).ShouldBe(reported ? 1 : 0);
    }

    /// <summary>
    /// The letters of a workbook are counted together, by their looks: of three texts of 4,000 letters with a gradient, which
    /// counts ten for each, two are drawn with it, and the third is plain and reported.
    /// </summary>
    [Fact]
    public void A_workbook_with_more_looks_of_letters_than_are_drawn_has_plain_ones_and_says_so()
    {
        string body = $"""<xdr:txBody><a:bodyPr wrap="none"/><a:p><a:r><a:rPr lang="en-US"><a:gradFill><a:gsLst><a:gs pos="0"><a:srgbClr val="FF0000"/></a:gs><a:gs pos="100000"><a:srgbClr val="0000FF"/></a:gs></a:gsLst><a:lin ang="0"/></a:gradFill><a:latin typeface="Arial"/></a:rPr><a:t>a{new string(' ', 3_998)}a</a:t></a:r></a:p></xdr:txBody>""";
        using ConversionRunResult run = HostileWorkbookTests.Convert(
            Sheet, Styles, drawing: string.Concat(Enumerable.Repeat(Anchor(Shape(NoFill, body), "1270000"), 3)), emitIr: true);

        run.Outcome.Failure.ShouldBeNull();
        Page(run).Ops.OfType<IrTextOp>().Where(static op => op.Unicode.Contains('a', StringComparison.Ordinal))
            .Select(static op => op.Rgba & 0xFFu).Distinct().Order().ShouldBe([0u, 0xFFu]);
        run.Report.Warnings.ShouldHaveSingleItem(ShapeWarnings.TextApproximated).Message.ShouldContain("more than 100,000 looks on all pages together");
        Approximated(run, Features.F_LAY_Textbox).ShouldBe(1);
        run.Outcome.ExitCode.ShouldBe(1);
    }

    /// <summary>
    /// What is drawn over a page break stands in the document once for every page that shows it, and letters that a warp makes as
    /// high as their frame have all their looks on each. So a line of letters that fits on one page may be too much for sixty of
    /// them, or for the rows that every page repeats: then it is plain and reported, and what else the report says of the
    /// text is there once. A title over a page break is drawn as ever.
    /// </summary>
    /// <param name="letters">How many letters it has, one of which is in no font.</param>
    /// <param name="rows">How many rows of a tenth of a page its frame is high.</param>
    /// <param name="repeated">Whether these rows are printed on every page.</param>
    /// <param name="bent">Whether it is drawn as outlines.</param>
    [Theory]
    [InlineData(14, 15, false, true)]
    [InlineData(500, 1, false, true)]
    [InlineData(500, 600, false, false)]
    [InlineData(500, 1, true, false)]
    [InlineData(14, 1, true, true)]
    public void Letters_count_for_every_page_that_they_stand_on(int letters, int rows, bool repeated, bool bent)
    {
        string body = $"""<xdr:txBody><a:bodyPr wrap="none"><a:prstTxWarp prst="textPlain"/></a:bodyPr><a:p><a:r><a:rPr lang="en-US"><a:gradFill><a:gsLst><a:gs pos="0"><a:srgbClr val="FF0000"/></a:gs><a:gs pos="100000"><a:srgbClr val="0000FF"/></a:gs></a:gsLst><a:lin ang="0"/></a:gradFill><a:latin typeface="Arial"/></a:rPr><a:t>{new string('a', letters - 1)}{'\uE000'}</a:t></a:r></a:p></xdr:txBody>""";
        string cells = string.Concat(Enumerable.Range(1, 600).Select(static row => $"""<row r="{row}" ht="60" customHeight="1"><c r="A{row}"><v>1</v></c></row>"""));
        using ConversionRunResult run = HostileWorkbookTests.Convert(
            $"""<sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetData>{cells}</sheetData><drawing r:id="rId1"/>""",
            Styles,
            names: repeated ? """<definedNames><definedName name="_xlnm.Print_Titles" localSheetId="0">S!$1:$1</definedName></definedNames>""" : string.Empty,
            drawing: $"""<xdr:absoluteAnchor><xdr:pos x="0" y="0"/><xdr:ext cx="3810000" cy="{rows * 762_000}"/>{Shape(NoFill, body)}<xdr:clientData/></xdr:absoluteAnchor>""",
            emitIr: true);

        run.Outcome.Failure.ShouldBeNull();
        DocumentIr document = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
        document.Pages.Count.ShouldBeGreaterThan(50);
        document.Pages[0].Ops.OfType<IrFillPathOp>().Any().ShouldBe(bent);
        if (bent)
        {
            run.Report.Warnings.ShouldNotContain(static warning => warning.Code == ShapeWarnings.TextApproximated);
        }
        else
        {
            run.Report.Warnings.ShouldHaveSingleItem(ShapeWarnings.TextApproximated).Message.ShouldContain("more than 100,000 looks on all pages together");
        }

        run.Report.Warnings.Count(static warning => warning.Message.Contains("glyph", StringComparison.Ordinal)).ShouldBe(1);
        Approximated(run, Features.F_LAY_Textbox).ShouldBe(bent ? 0 : 1);
    }

    /// <summary>
    /// Letters that stand together in a column that every page repeats have all their looks on each of them, also where their line ends
    /// fifty pages farther to the right: then the text is plain and reported.
    /// </summary>
    /// <param name="repeated">Whether every page repeats the first column.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Letters_in_a_repeated_column_count_on_every_page_wherever_their_line_ends(bool repeated)
    {
        const string look = """<a:gradFill><a:gsLst><a:gs pos="0"><a:srgbClr val="FF0000"/></a:gs><a:gs pos="100000"><a:srgbClr val="0000FF"/></a:gs></a:gsLst><a:lin ang="0"/></a:gradFill><a:latin typeface="Arial"/></a:rPr><a:t>""";
        string body = $"""<xdr:txBody><a:bodyPr wrap="none" lIns="0" tIns="0"/><a:p><a:r><a:rPr lang="en-US" sz="100">{look}{new string('a', 400)}</a:t></a:r><a:r><a:rPr lang="en-US" sz="10000">{look}{new string(' ', 400)}</a:t></a:r><a:r><a:rPr lang="en-US" sz="100">{look}a</a:t></a:r></a:p></xdr:txBody>""";
        using ConversionRunResult run = HostileWorkbookTests.Convert(
            """<sheetViews><sheetView workbookViewId="0"/></sheetViews><cols><col min="1" max="60" width="45" customWidth="1"/></cols><sheetData><row r="1"><c r="A1"><v>1</v></c><c r="BH1"><v>1</v></c></row></sheetData><drawing r:id="rId1"/>""",
            Styles,
            names: repeated ? """<definedNames><definedName name="_xlnm.Print_Titles" localSheetId="0">S!$A:$A</definedName></definedNames>""" : string.Empty,
            drawing: $"""<xdr:absoluteAnchor><xdr:pos x="0" y="0"/><xdr:ext cx="1270000" cy="1270000"/>{Shape(NoFill, body)}<xdr:clientData/></xdr:absoluteAnchor>""",
            emitIr: true);

        run.Outcome.Failure.ShouldBeNull();
        DocumentIr document = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
        document.Pages.Count.ShouldBeGreaterThan(25);
        document.Pages[0].Ops.OfType<IrFillPathOp>().Any().ShouldBe(!repeated);
        string[] said = [.. run.Report.Warnings.Where(static warning => warning.Code == ShapeWarnings.TextApproximated).Select(static warning => warning.Message)];
        said.Length.ShouldBe(repeated ? 1 : 0);
        said.ShouldAllBe(static message => message.Contains("more than 100,000 looks on all pages together", StringComparison.Ordinal));
        Approximated(run, Features.F_LAY_Textbox).ShouldBe(repeated ? 1 : 0);
    }

    /// <summary>
    /// A text that its frame cuts throws a shadow of what is left of it, and every dash around its letters is an outline there. A file
    /// of three kilobytes can ask for more of them than memory holds: the line is drawn without them then, and the report says so once.
    /// </summary>
    /// <param name="letters">How many letters there are, each with some 10,000 dashes.</param>
    /// <param name="dashed">Whether the line keeps its dashes.</param>
    [Theory]
    [InlineData(5, true)]
    [InlineData(40, false)]
    public void Dashes_around_letters_that_are_too_many_for_their_shadow_are_left_out_and_reported(int letters, bool dashed)
    {
        string body = $"""<xdr:txBody><a:bodyPr wrap="none" horzOverflow="clip" vertOverflow="clip"/><a:p><a:r><a:rPr lang="en-US" sz="4000"><a:ln w="76"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:prstDash val="sysDot"/></a:ln><a:latin typeface="Arial"/></a:rPr><a:t>{new string('a', letters)}</a:t></a:r></a:p></xdr:txBody>""";
        using ConversionRunResult run = Convert(
            Shape(NoFill + """<a:effectLst><a:outerShdw blurRad="0" dist="76200" dir="0"><a:srgbClr val="000000"/></a:outerShdw></a:effectLst>""", body), emitIr: true);

        run.Outcome.Failure.ShouldBeNull();
        (Page(run).Ops.OfType<IrStrokePathOp>().ShouldHaveSingleItem().Dash is not null).ShouldBe(dashed);
        string[] said = [.. run.Report.Warnings.Where(static warning => warning.Code == ShapeWarnings.LineApproximated).Select(static warning => warning.Message)];
        said.Length.ShouldBe(dashed ? 0 : 1);
        said.ShouldAllBe(static message => message.Contains("the line around letters drawn without its dashes", StringComparison.Ordinal));
        run.Report.Features.Count(static entry => entry.Id == Features.F_LAY_Shape && entry.Detail?.Contains("more than 100,000 corners and dashes", StringComparison.Ordinal) == true)
            .ShouldBe(dashed ? 0 : 1);
        run.Outcome.ExitCode.ShouldBe(dashed ? 0 : 1);
    }

    /// <summary>
    /// A computer that writes a comma in its numbers, or has an I without a dot, prints the same pages down to the
    /// pixels, and says the same of them: diagrams, shadows, reflections, gradients, bevels and letters.
    /// </summary>
    /// <param name="fixture">The workbook.</param>
    /// <param name="sheet">The one sheet that is converted, or null for all.</param>
    [Theory]
    [InlineData("LAY/smartart", null)]
    [InlineData("LAY/shape-looks", "Reflections")]
    [InlineData("LAY/shape-fills", "Contours")]
    [InlineData("LAY/shape-relief", "Bodies")]
    [InlineData("LAY/wordart", "Thrown")]
    public void A_foreign_culture_changes_no_page_and_no_entry(string fixture, string? sheet)
    {
        (byte[] ir, string[] said) = Under(CultureInfo.InvariantCulture);
        said.ShouldNotBeEmpty();

        foreach (string culture in (string[])["de-DE", "tr-TR"])
        {
            (byte[] foreign, string[] saidThere) = Under(CultureInfo.GetCultureInfo(culture));

            foreign.AsSpan().SequenceEqual(ir).ShouldBeTrue($"{fixture} under {culture}: the pages differ");
            saidThere.ShouldBe(said, culture);
        }

        (byte[] Ir, string[] Said) Under(CultureInfo culture)
        {
            CultureInfo before = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = culture;
                using ConversionRunResult run = ConversionRun.Run(
                    sheet is null ? null : ConversionRun.Options() with { Sheets = [sheet] },
                    emitIr: true,
                    path: Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx"));
                run.Outcome.Failure.ShouldBeNull();
                return (
                    File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)),
                    [
                        .. run.Report.Features.Select(static entry => $"{entry.Id} {entry.Status} {entry.Count} {entry.Detail}"),
                        .. run.Report.Warnings.Select(static warning => $"{warning.Code} {warning.Message}"),
                    ]);
            }
            finally
            {
                CultureInfo.CurrentCulture = before;
            }
        }
    }

    private const string Sheet = """<sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData><drawing r:id="rId1"/>""";

    /// <summary>A font that has a stand-in as wide as itself, so that nothing but the look can be an approximation.</summary>
    private const string Styles = """<fonts><font><name val="Arial"/></font></fonts><cellXfs><xf/></cellXfs>""";

    private static ConversionRunResult Convert(string frame, string size = "1270000", bool emitIr = false) =>
        HostileWorkbookTests.Convert(Sheet, Styles, drawing: Anchor(frame, size), emitIr: emitIr, picture: Picture());

    private static string Anchor(string frame, string size) =>
        $"""<xdr:absoluteAnchor><xdr:pos x="0" y="0"/><xdr:ext cx="{size}" cy="{size}"/>{frame}<xdr:clientData/></xdr:absoluteAnchor>""";

    private static string Shape(string look, string text = "") =>
        $"""<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="Shape"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="1270000" cy="1270000"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom>{look}</xdr:spPr>{text}</xdr:sp>""";

    private static IrPage Page(ConversionRunResult run) =>
        IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages[0];

    private static byte[] Picture()
    {
        using var bitmap = new SKBitmap(4, 4, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        bitmap.Erase(SKColors.Orange);
        using SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}

file static class WarningAssertions
{
    internal static ReportWarning ShouldHaveSingleItem(this IEnumerable<ReportWarning> warnings, string code) =>
        warnings.Where(warning => warning.Code == code).ToArray().ShouldHaveSingleItem();
}
