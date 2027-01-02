using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>FS-19 §7.6: how high a line of a shape's text is in the font the file names, whatever font is drawn.</summary>
public sealed class ShapeLinesTests
{
    /// <summary>
    /// A line of one point, in 1/2048 em. The first three are as in a cell, the others are not: Aptos asks for its
    /// typographic numbers, an East Asian font has three tenths more, by both of its names.
    /// </summary>
    [Theory]
    [InlineData("Georgia", 1878, 449)]
    [InlineData("Segoe UI", 2210, 514)]
    [InlineData(" arial ", 1921, 434)]
    [InlineData("Aptos Narrow", 1923, 577)]
    [InlineData("MS PGothic", 2067, 595)]
    [InlineData("ＭＳ Ｐゴシック", 2067, 595)]
    [InlineData("Helvetica", 1921, 434)]
    [InlineData("Tw Cen MT Condensed", 1694, 494)]
    public void A_line_is_as_high_as_in_the_font_that_is_named(string family, int above, int below)
    {
        ShapeLineMetrics line = ShapeLines.Of(GridFonts.Font(family, "Carlito"), out bool known);

        known.ShouldBeTrue();
        line.Above.ShouldBe(above / 2048.0, 0.001);
        line.Below.ShouldBe(below / 2048.0, 0.001);

        ShapeLines.TryGet(new FontKey(family, Bold: true, Italic: true), out _).ShouldBeTrue();
    }

    /// <summary>Measured with made-up names: Calibri's line, where a cell takes Arial's. Nobody knows that it is right on another computer.</summary>
    [Fact]
    public void A_font_that_Windows_does_not_know_is_Calibri_and_said_to_be_unknown()
    {
        ShapeLineMetrics line = ShapeLines.Of(GridFonts.Font("No Such Family", "Liberation Sans"), out bool known);

        known.ShouldBeFalse();
        line.ShouldBe(ShapeLines.Of(GridFonts.Font("Calibri", "Carlito"), out bool calibri));
        calibri.ShouldBeTrue();
        ShapeLines.TryGet(new FontKey("No Such Family", Bold: false, Italic: false), out ShapeLineMetrics? none).ShouldBeFalse();
        none.ShouldBeNull();
    }

    /// <summary>
    /// A font that is bundled here is as high by its name alone as by its file: an empty line counts the one, a text the
    /// other, and they stand in one body.
    /// </summary>
    [Fact]
    public void A_bundled_font_is_as_high_by_its_name_as_by_its_file()
    {
        var fonts = new FontResolver(new FontResolverOptions(), new ReportBuilder(LayoutEngineRun.Messages));
        List<string> compared = [];
        foreach (FontKey key in BundledFonts.Faces.Select(static face => new FontKey(face.Family, face.Bold, face.Italic)))
        {
            if (ShapeLines.TryGet(key, out ShapeLineMetrics? name))
            {
                ShapeLineMetrics file = ShapeLines.Of(fonts.Resolve(key, ReportLocation.ForSheet("Sheet1")), out _);
                name!.Above.ShouldBe(file.Above, 0.0005, key.Family);
                name.Below.ShouldBe(file.Below, 0.0005, key.Family);
                compared.Add(key.Family);
            }
        }

        compared.ShouldContain("Gelasio");
        compared.ShouldContain("Caladea");
    }

    /// <summary>The bytes are Carlito's. Under a name of its own the file is read, and so it is under a name the tables have.</summary>
    [Theory]
    [InlineData("A Face Of Its Own")]
    [InlineData("Segoe UI")]
    public void A_font_that_is_there_is_measured_from_its_own_file(string family)
    {
        ShapeLines.Of(GridFonts.Font(family, family), out bool known).ShouldBe(new ShapeLineMetrics(1950 / 2048.0, 550 / 2048.0));
        known.ShouldBeTrue();
    }
}
