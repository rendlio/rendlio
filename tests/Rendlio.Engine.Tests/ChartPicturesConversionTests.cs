using System.IO.Compression;
using System.Xml.Linq;
using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// A picture that fills a chart (FS-05 §7.1) goes the whole way from the package to the page, wherever the chart
/// stands: on a sheet, in a group, and on a sheet of its own. A picture that cannot be read is told twice, once as a
/// picture and once as a fill.
/// </summary>
public sealed class ChartPicturesConversionTests
{
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Charts = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    [Theory]
    [InlineData("CHT/column-clustered-basic")]
    [InlineData("CHT/chartsheet-chart")]
    [InlineData("LAY/grouped-chart")]
    public void A_picture_that_fills_a_chart_is_on_the_page_wherever_the_chart_stands(string fixture)
    {
        byte[] png = Png();
        (DocumentIr ir, string[] codes) = Convert(fixture, png);

        ir.Images.ShouldHaveSingleItem().Bytes.ShouldBe(png);
        ir.Pages.SelectMany(static page => page.Ops).OfType<IrImageOp>().ShouldNotBeEmpty();
        codes.ShouldNotContain("W4015");
        codes.ShouldNotContain("W4103");
    }

    [Fact]
    public void A_picture_that_does_not_decode_is_told_as_a_picture_and_as_a_fill()
    {
        (DocumentIr ir, string[] codes) = Convert("CHT/column-clustered-basic", [1, 2, 3, 4]);

        ir.Pages.SelectMany(static page => page.Ops).ShouldNotContain(static op => op is IrImageOp);
        codes.Count(static code => code == "W4103").ShouldBe(1);
        codes.Count(static code => code == "W4015").ShouldBe(1);
    }

    /// <summary>Converts a workbook whose first chart is filled with the picture.</summary>
    private static (DocumentIr Ir, string[] Codes) Convert(string fixture, byte[] picture)
    {
        using var directory = new OutputDirectory();
        string path = directory.PathTo("input.xlsx");
        using (ZipArchive source = ZipFile.OpenRead(Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx")))
        using (ZipArchive target = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                using Stream reading = entry.Open();
                using Stream writing = target.CreateEntry(entry.FullName).Open();
                if (entry.FullName is not ("[Content_Types].xml" or "xl/charts/chart1.xml"))
                {
                    reading.CopyTo(writing);
                    continue;
                }

                var part = XDocument.Load(reading);
                if (entry.FullName == "xl/charts/chart1.xml")
                {
                    Fill(part.Root!);
                }
                else
                {
                    XNamespace types = part.Root!.Name.Namespace;
                    part.Root.AddFirst(new XElement(types + "Default", new XAttribute("Extension", "png"), new XAttribute("ContentType", "image/png")));
                }

                part.Save(writing);
            }

            using (Stream writing = target.CreateEntry("xl/media/picture1.png").Open())
            {
                writing.Write(picture);
            }

            using var relationships = new StreamWriter(target.CreateEntry("xl/charts/_rels/chart1.xml.rels").Open());
            relationships.Write(
                $"""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{Relationships}/image" Target="../media/picture1.png"/></Relationships>""");
        }

        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: path);
        return (
            IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))),
            [.. run.Report.Warnings.Select(static warning => warning.Code)]);
    }

    /// <summary>Gives the chart square corners and the picture, where the schema has the two elements.</summary>
    private static void Fill(XElement chart)
    {
        XNamespace c = Charts;
        XNamespace a = DrawingMl;
        XNamespace r = Relationships;
        chart.Elements(c + "roundedCorners").Remove();
        chart.Elements(c + "spPr").Remove();
        chart.AddFirst(new XElement(c + "roundedCorners", new XAttribute("val", "0")));
        chart.Element(c + "chart")!.AddAfterSelf(
            new XElement(
                c + "spPr",
                new XElement(
                    a + "blipFill",
                    new XElement(a + "blip", new XAttribute(r + "embed", "rId1")),
                    new XElement(a + "stretch", new XElement(a + "fillRect")))));
    }

    /// <summary>A picture of four by two pixels.</summary>
    private static byte[] Png()
    {
        using var bitmap = new SKBitmap(4, 2);
        bitmap.Erase(SKColors.Teal);
        using SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
