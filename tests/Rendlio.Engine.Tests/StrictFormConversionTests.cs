using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Rendlio.Ir;

namespace Rendlio.Engine.Tests;

/// <summary>
/// A workbook saved as "Strict Open XML Spreadsheet" prints as Excel prints it (FS-01 §2.3 and §4.4,
/// FS-02 §10.1 rule 8): <c>PARSE/strict-form</c>, which Excel saved in both forms, and other test
/// workbooks written in the strict form's names and percentages.
/// </summary>
public sealed class StrictFormConversionTests
{
    private const string Form = "PARSE/strict-form";
    private const string CommonNames = "http://schemas.openxmlformats.org/";
    private const string StrictNames = "http://purl.oclc.org/ooxml/";
    private const string DrawingMl = CommonNames + "drawingml/2006/main";

    /// <summary>
    /// The dates and times of the workbook: what stands beside each, what Excel 16.0.20625 prints of the
    /// strict file (<c>excel.pdf</c>, 31 December 2026), and what the same number is in the common one,
    /// where the two differ. A row of <c>#</c> is one <c>#</c> here.
    /// </summary>
    private static readonly (string Label, string Strict, string? Common)[] Dates =
    [
        ("A date", "31 Dec 2026", null),
        ("A date and a time", "31 Dec 2026 18:00", null),
        ("A time with parts of a second", "1 Mar 2026 6:05:04.250", null),
        ("A time alone", "8:15", null),
        ("Hours past a day", "30:15", null),
        ("Nought as a date", "Saturday, 30 Dec 1899", "Saturday, 0 Jan 1900"),
        ("The fifth day", "4 Jan 1900", "5 Jan 1900"),
        ("The sixtieth day", "28 Feb 1900", "29 Feb 1900"),
        ("The day after it", "1 Mar 1900", null),
        ("A day below nought", "#", null),
    ];

    /// <summary>The namespaces a strict workbook names otherwise: the common name and the strict one.</summary>
    private static readonly (string Common, string Strict)[] Names =
    [
        ("spreadsheetml/2006/main", "spreadsheetml/main"),
        ("officeDocument/2006/relationships/extended-properties", "officeDocument/relationships/extendedProperties"),
        ("officeDocument/2006/relationships/custom-properties", "officeDocument/relationships/customProperties"),
        ("officeDocument/2006/relationships", "officeDocument/relationships"),
        ("officeDocument/2006/math", "officeDocument/math"),
        ("drawingml/2006/main", "drawingml/main"),
        ("drawingml/2006/spreadsheetDrawing", "drawingml/spreadsheetDrawing"),
        ("drawingml/2006/chart", "drawingml/chart"),
        ("drawingml/2006/diagram", "drawingml/diagram"),
    ];

    /// <summary>The DrawingML attributes that are percentages, by the element they stand on.</summary>
    private static readonly Dictionary<string, string[]> Percentages = new(StringComparer.Ordinal)
    {
        ["alpha"] = ["val"],
        ["alphaMod"] = ["val"],
        ["alphaModFix"] = ["amt"],
        ["fillRect"] = ["l", "t", "r", "b"],
        ["fillToRect"] = ["l", "t", "r", "b"],
        ["gs"] = ["pos"],
        ["hslClr"] = ["sat", "lum"],
        ["lumMod"] = ["val"],
        ["lumOff"] = ["val"],
        ["miter"] = ["lim"],
        ["normAutofit"] = ["fontScale", "lnSpcReduction"],
        ["outerShdw"] = ["sx", "sy"],
        ["rPr"] = ["baseline"],
        ["satMod"] = ["val"],
        ["scrgbClr"] = ["r", "g", "b"],
        ["shade"] = ["val"],
        ["spcPct"] = ["val"],
        ["srcRect"] = ["l", "t", "r", "b"],
        ["tile"] = ["sx", "sy"],
        ["tileRect"] = ["l", "t", "r", "b"],
        ["tint"] = ["val"],
    };

    [Fact]
    public void The_dates_of_a_strict_workbook_are_the_ones_Excel_prints()
    {
        Dictionary<string, string> strict = Rows(Read(Input(Form)).Ir);
        Dictionary<string, string> common = Rows(Read(CommonForm).Ir);

        foreach ((string label, string excel, string? inTheCommonForm) in Dates)
        {
            strict[label].ShouldBe(excel, label);
            common[label].ShouldBe(inTheCommonForm ?? excel, label);
        }
    }

    [Fact]
    public void Everything_else_is_on_the_page_as_in_the_common_form()
    {
        // The box's colour and its raised 2, the sides of the two borders, the chart. And nothing where the
        // note is, and where the check box is: Excel writes both into the drawing of the strict file alone.
        (DocumentIr strict, string[] codes, string[] features) = Read(Input(Form));
        (DocumentIr common, string[] commonCodes, string[] commonFeatures) = Read(CommonForm);

        Rest(strict).ShouldBe(Rest(common));
        codes.ShouldBe(commonCodes);

        // The common sheet's own: Excel wraps its `controls` for programs that know Excel 2010, and there is no
        // mc:Fallback. In the strict sheet they stand bare.
        features.ShouldBe(commonFeatures.Where(static entry => !entry.StartsWith("F-PARSE-mc-compat Skipped 1 ", StringComparison.Ordinal)));

        // What the comparison would not see: that both pages lost the same thing.
        IrPage page = strict.Pages.ShouldHaveSingleItem();
        HasSide(page, 0xC00000FFu).ShouldBeTrue("the thick side of the cell, `start` in the file");
        HasSide(page, 0x0050A0FFu).ShouldBeTrue("the thin side of the cell, `end` in the file");
        HasSide(page, 0x008000FFu).ShouldBeTrue("the side of the conditional format");
        Rows(strict).Values.ShouldContain("Page 1 of 1");
    }

    /// <summary>
    /// The names alone, over workbooks that between them have every part we read: cells and styles, tables,
    /// conditional formats with their extensions, shapes, groups, pictures, charts, a sheet that is only a
    /// chart, slicers and timelines, whose names come from the branch that is not taken, embedded objects and
    /// controls, whose shapes stand in a legacy drawing, diagrams, whose shapes stand in a part of their own,
    /// shadows and reflections, a light and a bevel, letters with looks of their own, formulas in a text box, notes,
    /// pivot tables with their styles, rules and charts, and sheets in black and white and in draft quality.
    /// </summary>
    /// <param name="fixture">The workbook.</param>
    /// <param name="sheet">The one sheet that is compared, where painting all of them takes long.</param>
    [Theory]
    [InlineData("CF/data-bar-x14")]
    [InlineData("CF/icon-sets-newer")]
    [InlineData("CF/sparkline-axes")]
    [InlineData("CHT/category-levels")]
    [InlineData("CHT/chartsheet-chart")]
    [InlineData("CHT/data-labels-defaults")]
    [InlineData("CHT/date-axis")]
    [InlineData("CHT/pivot-field-buttons")]
    [InlineData("CHT/rich-fills")]
    [InlineData("CHT/secondary-axis")]
    [InlineData("CHT/title-legend-text")]
    [InlineData("IMG/embedded-objects")]
    [InlineData("IMG/grouped-pictures")]
    [InlineData("IMG/svg-icons")]
    [InlineData("LAY/black-and-white")]
    [InlineData("LAY/connectors")]
    [InlineData("LAY/notes-as-displayed")]
    [InlineData("LAY/notes-at-end")]
    [InlineData("LAY/pivot-pages")]
    [InlineData("LAY/shape-looks")]
    [InlineData("LAY/shape-relief", "Bodies")]
    [InlineData("LAY/shape-rules")]
    [InlineData("LAY/shapes-basic")]
    [InlineData("LAY/slicer-flagged")]
    [InlineData("LAY/slicers")]
    [InlineData("LAY/smartart")]
    [InlineData("LAY/timelines")]
    [InlineData("LAY/wordart", "Letters")]
    [InlineData("PARSE/tables")]
    [InlineData("REAL/invoice")]
    [InlineData("REAL/sales-report")]
    [InlineData("STY/pivot-style-built-in")]
    public void The_strict_names_give_the_pages_of_the_common_ones(string fixture, string? sheet = null) =>
        SamePages(fixture, InStrictNames, sheet);

    /// <summary>
    /// <c>60%</c> for <c>60000</c>, in the common form, where Excel reads it too. A chart's own numbers stay
    /// (Excel refuses <c>c:gapWidth val="150%"</c>), the DrawingML inside it does not. A hue is an angle and
    /// stays too, beside a saturation and a luminance that do not: so Excel writes <c>LAY/shape-rules</c>.
    /// </summary>
    /// <param name="fixture">The workbook.</param>
    /// <param name="sheet">The one sheet that is compared, where painting all of them takes long.</param>
    [Theory]
    [InlineData("CHT/rich-fills")]
    [InlineData("IMG/grouped-pictures")]
    [InlineData("IMG/picture-crop")]
    [InlineData("LAY/black-and-white")]
    [InlineData("LAY/shape-fills", "Contours")]
    [InlineData("LAY/shape-rules")]
    [InlineData("LAY/shapes-basic")]
    [InlineData("LAY/textbox-rich")]
    [InlineData("REAL/sales-report")]
    public void Percentages_with_a_sign_give_the_pages_of_the_same_ones_in_thousandths(string fixture, string? sheet = null) =>
        SamePages(fixture, WithPercentSigns, sheet);

    /// <summary>FS-02 §10.1 rule 8 beside a chart: the axis of the workbook's one chart, from 0 to 14, as dates.</summary>
    [Fact]
    public void The_axis_of_a_chart_has_the_calendar_of_its_workbook()
    {
        using var directory = new OutputDirectory();
        Labels(Input(Form), "strict.xlsx").ShouldBe(["30 Dec 1899", "1 Jan 1900", "13 Jan 1900"]);
        Labels(CommonForm, "common.xlsx").ShouldBe(["0 Jan 1900", "2 Jan 1900", "14 Jan 1900"]);

        // The first, the second and the last.
        string[] Labels(string from, string name)
        {
            string path = directory.PathTo(name);
            Rewrite(from, path, static part =>
            {
                XElement[] formats = [.. part.Descendants().Where(static one => one.Name.LocalName == "numFmt" && one.Parent?.Name.LocalName == "valAx")];
                foreach (XElement format in formats)
                {
                    format.SetAttributeValue("formatCode", "d mmm yyyy");
                    format.SetAttributeValue("sourceLinked", "0");
                }

                return formats.Length;
            }).ShouldBe(1);

            string[] labels =
            [
                .. Read(path).Ir.Pages.ShouldHaveSingleItem().Ops.OfType<IrTextOp>()
                    .Where(static op => op.SizePt < 10 && op.Unicode.Split(' ') is [_, _, "1899" or "1900"])
                    .OrderByDescending(static op => op.YBaselinePt)
                    .Select(static op => op.Unicode),
            ];
            labels.Length.ShouldBe(8);
            return [labels[0], labels[1], labels[^1]];
        }
    }

    /// <summary>A part with every name of the common form in the strict one's spelling.</summary>
    private static int InStrictNames(XDocument part)
    {
        int changed = 0;
        foreach (XElement element in part.Descendants().ToArray())
        {
            foreach (XAttribute attribute in element.Attributes().ToArray())
            {
                // A declaration, a relationship's @Type, a graphicData's @uri.
                if (Strict(attribute.Value) is { } value)
                {
                    attribute.Value = value;
                    changed++;
                }

                if (Strict(attribute.Name.NamespaceName) is { } name)
                {
                    attribute.Remove();
                    element.Add(new XAttribute(XName.Get(attribute.Name.LocalName, name), attribute.Value));
                }
            }

            if (Strict(element.Name.NamespaceName) is { } space)
            {
                element.Name = XName.Get(element.Name.LocalName, space);
            }
        }

        return changed;
    }

    private static string? Strict(string text)
    {
        foreach ((string common, string strict) in Names)
        {
            if (text.StartsWith(CommonNames + common, StringComparison.Ordinal))
            {
                return StrictNames + strict + text[(CommonNames.Length + common.Length)..];
            }
        }

        return null;
    }

    private static int WithPercentSigns(XDocument part)
    {
        int changed = 0;
        foreach (XElement element in part.Descendants().Where(static one => one.Name.NamespaceName == DrawingMl))
        {
            foreach (string name in Percentages.GetValueOrDefault(element.Name.LocalName, []))
            {
                if (element.Attribute(name) is { } attribute)
                {
                    decimal thousandths = decimal.Parse(attribute.Value, CultureInfo.InvariantCulture);
                    attribute.Value = (thousandths / 1000m).ToString("0.###", CultureInfo.InvariantCulture) + "%";
                    changed++;
                }
            }
        }

        return changed;
    }

    /// <summary>Converts a committed workbook as it is and rewritten, and compares what is on the pages.</summary>
    /// <param name="fixture">The workbook.</param>
    /// <param name="rewrite">Changes one part, and says in how many places.</param>
    /// <param name="sheet">The one sheet to convert, or null for all.</param>
    private static void SamePages(string fixture, Func<XDocument, int> rewrite, string? sheet = null)
    {
        using var directory = new OutputDirectory();
        string path = directory.PathTo("input.xlsx");
        Rewrite(Input(fixture), path, rewrite).ShouldBePositive("a workbook that was not rewritten compares nothing");

        (DocumentIr before, string[] codes, string[] features) = Read(Input(fixture), sheet);
        (DocumentIr after, string[] codesAfter, string[] featuresAfter) = Read(path, sheet);

        // Only the hash of the file may differ.
        IrJson.WriteUtf8(after with { Meta = before.Meta }).AsSpan().SequenceEqual(IrJson.WriteUtf8(before))
            .ShouldBeTrue($"{fixture}: the pages differ");
        codesAfter.ShouldBe(codes);
        featuresAfter.ShouldBe(features);
    }

    /// <summary>Copies a workbook with its parts changed, and says in how many places.</summary>
    private static int Rewrite(string from, string to, Func<XDocument, int> rewrite)
    {
        int changed = 0;
        using ZipArchive source = ZipFile.OpenRead(from);
        using ZipArchive target = ZipFile.Open(to, ZipArchiveMode.Create);
        foreach (ZipArchiveEntry entry in source.Entries)
        {
            using Stream reading = entry.Open();
            using Stream writing = target.CreateEntry(entry.FullName).Open();
            if (!entry.FullName.EndsWith(".xml", StringComparison.Ordinal)
                && !entry.FullName.EndsWith(".rels", StringComparison.Ordinal))
            {
                reading.CopyTo(writing);
                continue;
            }

            var part = XDocument.Load(reading, LoadOptions.PreserveWhitespace);
            changed += rewrite(part);
            part.Save(writing, SaveOptions.DisableFormatting);
        }

        return changed;
    }

    /// <summary>
    /// What is drawn, one line an operation, without the dates that are other dates in a strict workbook.
    /// </summary>
    private static string Rest(DocumentIr ir)
    {
        IrPage page = ir.Pages.ShouldHaveSingleItem();
        HashSet<string> differing = [.. Dates.Where(static row => row.Common is not null).Select(static row => row.Label)];
        HashSet<double> lines =
        [
            .. page.Ops.OfType<IrTextOp>().Where(op => differing.Contains(op.Unicode)).Select(static op => op.YBaselinePt),
        ];
        lines.Count.ShouldBe(differing.Count);

        IrPage rest = page with { Ops = [.. page.Ops.Where(op => op is not IrTextOp text || !lines.Contains(text.YBaselinePt))] };
        return Encoding.UTF8.GetString(IrJson.WriteUtf8(ir with { Pages = [rest], Meta = new IrMeta("0", new string('0', 64), true, null) }));
    }

    /// <summary>The first text of each line of the page, and what stands right of it.</summary>
    private static Dictionary<string, string> Rows(DocumentIr ir) =>
        ir.Pages.ShouldHaveSingleItem().Ops.OfType<IrTextOp>()
            .GroupBy(static op => op.YBaselinePt)
            .Select(static line => line.OrderBy(static op => op.XPt).Select(static op => op.Unicode).ToArray())
            .GroupBy(static line => line[0])
            .ToDictionary(
                static line => line.Key,
                static line => line.First() is [_, { } value, ..] ? value.Trim('#') is "" ? "#" : value : line.Key);

    private static bool HasSide(IrPage page, uint rgba) => page.Ops.Any(op => op switch
    {
        IrFillRectOp rule => rule.Rgba == rgba,
        IrLineOp line => line.Rgba == rgba,
        _ => false,
    });

    private static string Input(string fixture) => Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    private static string CommonForm => Path.Combine(RepoPaths.Fixture(Form), "common.xlsx");

    /// <summary>The pages of a workbook, the codes of its warnings, and what the report says of it and where.</summary>
    private static (DocumentIr Ir, string[] Codes, string[] Features) Read(string path, string? sheet = null)
    {
        using ConversionRunResult run = ConversionRun.Run(sheet is null ? null : ConversionRun.Options() with { Sheets = [sheet] }, emitIr: true, path: path);
        return (
            IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))),
            [.. run.Report.Warnings.Select(static warning => warning.Code)],
            [.. run.Report.Features.Select(static entry => $"{entry.Id} {entry.Status} {entry.Count} {string.Join(' ', entry.Locations)}")]);
    }
}
