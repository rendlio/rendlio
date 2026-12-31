using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Rendlio.Ir;

namespace Rendlio.Engine.Tests;

/// <summary>
/// Three workbooks written the way other programs write them, not Excel, and what a person sees on their
/// pages: <c>STY/color-rgb-digits</c> (FS-01 §6.7 rule 2), <c>PARSE/value-blanks</c> (§4.3) and
/// <c>PARSE/rich-text-own-font</c> (§5). And <c>CF/text-parts</c> (FS-04 §6 step 3), the texts Excel itself
/// writes as soon as one word is formatted, under conditional formats.
/// </summary>
/// <remarks>
/// The four tables hold what Excel 16.0.20625 shows of the committed workbooks. The workbooks are written
/// from the same tables, only when <c>RENDLIO_WRITE_FIXTURES=1</c>.
/// </remarks>
public sealed class OtherProgramsConversionTests
{
    private const string Colours = "STY/color-rgb-digits";
    private const string Values = "PARSE/value-blanks";
    private const string Parts = "PARSE/rich-text-own-font";
    private const string PartsUnderRules = "CF/text-parts";

    private const string FirstFont = "Georgia 9 b #00B050";
    private const string CellFont = "Arial 16 b i u s #FF0000";

    /// <summary>One cell a row: where the colour stands, its <c>@rgb</c>, and Excel's colour.</summary>
    private static readonly (string Where, string Rgb, string Excel)[] ColourCases =
    [
        ("fill", "FFA7CDF0", "A7CDF0"),
        ("fill", "00A7CDF0", "A7CDF0"),
        ("fill", "A7CDF0", "A7CDF0"),
        ("fill", "a7cdf0", "A7CDF0"),
        ("fill", "FA7CDF0", "A7CDF0"),
        ("fill", "7CDF0", "07CDF0"),
        ("fill", "CDF", "000CDF"),
        ("fill", "F0", "0000F0"),
        ("palette", "F0CBA8", "F0CBA8"),
        ("font", "4F81BD", "4F81BD"),
        ("part", "C0504D", "C0504D"),
        ("border", "9BBB59", "9BBB59"),
    ];

    /// <summary>
    /// One cell a row: its <c>@t</c>, its <c>v</c> as the file has it (the <c>is</c> of an inline string, or the
    /// formula and its <c>v</c>), and what Excel shows.
    /// </summary>
    private static readonly (string Type, string Value, string Excel)[] ValueCases =
    [
        ("s", "2 ", "two"),
        ("s", " 1", "one"),
        ("s", "\n0\n", "zero"),
        ("s", "\t2\t", "two"),
        ("s", "", ""),
        ("s", " ", ""),
        ("b", "1 ", "TRUE"),
        ("b", " 0", "FALSE"),
        ("b", "true", "TRUE"),
        ("b", " false\n", "FALSE"),
        ("b", "", ""),
        ("e", "#N/A ", "#N/A"),
        ("e", " #DIV/0! ", "#DIV/0!"),
        ("e", "", ""),
        ("d", "2026-01-02 ", "46024"),
        ("d", " ", ""),
        ("n", "\n5\n", "5"),
        ("n", "", ""),

        // A text keeps the blanks around it only where the file asks for it.
        ("str", " a  b ", "a  b"),
        ("str", "_x0041__x005F_x0041_", "A_x0041_"),
        ("inlineStr", "<t> a  b </t>", "a  b"),
        ("inlineStr", """<t xml:space="preserve"> a  b </t>""", " a  b "),
        ("inlineStr", "<r><t>one </t></r><r><t> two</t></r>", "onetwo"),

        // The text of a formula keeps them, whatever the file says: Excel calculates it again.
        ("str", """<f>REPT(" ",4)&amp;"in front"</f><v>    in front</v>""", "    in front"),
        ("str", """<f>"behind"&amp;REPT(" ",4)</f><v>behind    </v>""", "behind    "),
        ("str", """<f>REPT(" ",4)&amp;"asked for"</f><v xml:space="preserve">    asked for</v>""", "    asked for"),
    ];

    /// <summary>
    /// One cell a row: the runs of its text, and the font Excel gives each. Every cell is written in
    /// <see cref="CellFont"/>, and the first font of the workbook is <see cref="FirstFont"/>.
    /// </summary>
    private static readonly (string Runs, string[] Excel)[] PartCases =
    [
        // Nothing stated: the cell's font.
        ("<r><t>none</t></r>", [CellFont]),
        ("<r><rPr/><t>empty</t></r>", [CellFont]),
        ("""<r><rPr><scheme val="minor"/></rPr><t>scheme</t></r>""", [CellFont]),
        ("<r><rPr><extend/></rPr><t>extend</t></r>", [CellFont]),

        // One property stated: nothing comes from the cell's font.
        ("""<r><rPr><sz val="12"/></rPr><t>sz</t></r>""", ["Georgia 12 #000000"]),
        ("""<r><rPr><rFont val="Arial"/></rPr><t>rFont</t></r>""", ["Arial 9 #000000"]),
        ("""<r><rPr><color rgb="FF7030A0"/></rPr><t>color</t></r>""", ["Georgia 9 #7030A0"]),
        ("<r><rPr><b/></rPr><t>b</t></r>", ["Georgia 9 b #000000"]),
        ("""<r><rPr><b val="0"/></rPr><t>b0</t></r>""", ["Georgia 9 #000000"]),
        ("<r><rPr><i/></rPr><t>i</t></r>", ["Georgia 9 i #000000"]),
        ("<r><rPr><u/></rPr><t>u</t></r>", ["Georgia 9 u #000000"]),
        ("<r><rPr><strike/></rPr><t>strike</t></r>", ["Georgia 9 s #000000"]),
        ("""<r><rPr><vertAlign val="baseline"/></rPr><t>vertAlign</t></r>""", ["Georgia 9 #000000"]),
        ("""<r><rPr><family val="2"/></rPr><t>family</t></r>""", ["Georgia 9 #000000"]),
        ("""<r><rPr><charset val="0"/></rPr><t>charset</t></r>""", ["Georgia 9 #000000"]),
        ("<r><rPr><outline/></rPr><t>outline</t></r>", ["Georgia 9 #000000"]),
        ("<r><rPr><shadow/></rPr><t>shadow</t></r>", ["Georgia 9 #000000"]),
        ("<r><rPr><condense/></rPr><t>condense</t></r>", ["Georgia 9 #000000"]),

        // After a run with a font of its own, one without is written in the workbook's first font.
        (
            """<r><t>one </t></r><r><rPr><sz val="12"/><color rgb="FF7030A0"/><rFont val="Arial"/></rPr><t>two </t></r><r><t>three</t></r>""",
            [CellFont, "Arial 12 #7030A0", FirstFont]),
        (
            """<r><rPr><b/><sz val="12"/><rFont val="Arial"/></rPr><t>one </t></r><r><rPr/><t>two </t></r><r><rPr><i/></rPr><t>three</t></r>""",
            ["Arial 12 b #000000", FirstFont, "Georgia 9 i #000000"]),
    ];

    /// <summary>The conditional formats of <see cref="RuleCases"/>, by the name a case gives them.</summary>
    private static readonly (string Name, string Font)[] RuleFonts =
    [
        ("bold green", """<b/><color rgb="FF00B050"/>"""),
        ("lines", "<i/><strike/><u/>"),
        ("not bold", """<b val="0"/><i val="0"/>"""),
    ];

    /// <summary>
    /// One cell a row: whether its own font is the loud one (bold red instead of black), the conditional
    /// format on it, the runs of its text, and the font Excel prints each in. All of it is Arial 11.
    /// </summary>
    private static readonly (bool Loud, string Rule, string Runs, string[] Excel)[] RuleCases =
    [
        // A setting that is the cell's own gives way to the rule's.
        (false, "bold green", Own("plain"), ["b #00B050"]),
        (false, "lines", Own("plain"), ["i u s #000000"]),
        (true, "not bold", Own("same", "FFFF0000", "<b/>"), ["#FF0000"]),

        // One that is not stays, and the others of the same part follow the rule.
        (false, "bold green", Own("red", "FFFF0000"), ["b #FF0000"]),
        (false, "not bold", Own("bold ", toggles: "<b/>") + Own("slanted", toggles: "<i/>"), ["b #000000", "i #000000"]),
        (false, "lines", Own("bold ", toggles: "<b/>") + Own("plain"), ["b i u s #000000", "i u s #000000"]),
        (true, "bold green", Own("red", "FFFF0000"), ["#00B050"]),
        (true, "lines", Own("plain"), ["i u s #000000"]),

        // Parts without properties: the cell's font first, the workbook's first font after another part.
        (
            true,
            "bold green",
            "<r><t>none </t></r>" + Own("plain ") + Own("same ", "FFFF0000", "<b/>") + "<r><t>none</t></r>",
            ["b #00B050", "#000000", "b #00B050", "#000000"]),
        (false, "bold green", "<r><t>none </t></r>" + Own("red ", "FFFF0000") + "<r><t>none</t></r>", ["b #00B050", "b #FF0000", "b #00B050"]),
        (true, "not bold", "<r><t>none </t></r>" + Own("plain"), ["#FF0000", "#000000"]),
    ];

    [Fact]
    public void Rewrites_the_workbooks_only_when_asked()
    {
        foreach ((string fixture, byte[] workbook) in ((string, byte[])[])
            [(Colours, ColourWorkbook()), (Values, ValueWorkbook()), (Parts, PartWorkbook()), (PartsUnderRules, RuleWorkbook())])
        {
            string path = InputPath(fixture);
            if (string.Equals(Environment.GetEnvironmentVariable("RENDLIO_WRITE_FIXTURES"), "1", StringComparison.Ordinal))
            {
                Directory.CreateDirectory(RepoPaths.Fixture(fixture));
                File.WriteAllBytes(path, workbook);
            }

            File.ReadAllBytes(path).ShouldBe(workbook, $"the committed bytes of {fixture} are the generator's");
        }
    }

    [Fact]
    public void A_colour_of_fewer_than_eight_digits_is_Excels_colour_wherever_it_stands()
    {
        (IrPage page, _) = Convert(Colours);

        // The first one is the paper. Rows of one colour under each other are one rectangle.
        IrFillRectOp[] fills = [.. page.Ops.OfType<IrFillRectOp>().Skip(1).OrderBy(static op => op.Rect.Y)];
        double row = fills.Min(static op => op.Rect.H);
        fills.SelectMany(op => Enumerable.Repeat(Hex(op.Rgba), (int)Math.Round(op.Rect.H / row)))
            .ShouldBe(Expected("fill", "palette"));
        page.Ops.OfType<IrTextOp>().Where(static op => op.Unicode == "Colour").Select(static op => Hex(op.Rgba))
            .ShouldBe(Expected("font", "part"));
        page.Ops.OfType<IrLineOp>().Select(static op => Hex(op.Rgba)).Distinct(StringComparer.Ordinal)
            .ShouldBe(Expected("border"));

        static IEnumerable<string> Expected(params string[] where) =>
            ColourCases.Where(one => where.Contains(one.Where)).Select(static one => one.Excel);
    }

    [Fact]
    public void The_blanks_around_a_value_are_not_part_of_it()
    {
        (IrPage page, _) = Convert(Values);

        page.Ops.OfType<IrTextOp>().GroupBy(static op => op.YBaselinePt).OrderBy(static row => row.Key)
            .Select(static row => string.Concat(row.Select(static op => op.Unicode)))
            .ShouldBe(ValueCases.Select(static one => one.Excel).Where(static shown => shown.Length > 0));
    }

    [Fact]
    public void Nothing_is_reported_about_colours_and_values_that_were_read()
    {
        foreach (string fixture in (string[])[Colours, Values])
        {
            using ConversionRunResult run = ConversionRun.Run(path: InputPath(fixture));
            run.Report.Warnings.Where(static warning => warning.Code is ['W', '1' or '2', ..])
                .ShouldBeEmpty(fixture);
        }
    }

    [Fact]
    public void A_part_of_a_text_is_written_in_the_font_Excel_writes_it_in() =>
        PartsAre(Parts, [.. PartCases.Select(static one => (one.Runs, one.Excel))]);

    [Fact]
    public void A_conditional_format_changes_a_part_of_a_text_where_it_has_the_cells_own_font() =>
        PartsAre(
            PartsUnderRules,
            [.. RuleCases.Select(static one => ($"{one.Rule}: {one.Runs}", one.Excel.Select(static font => "Arial 11 " + font).ToArray()))]);

    /// <summary>Every row of a workbook has its parts in the fonts of the table, from left to right.</summary>
    private static void PartsAre(string fixture, (string Case, string[] Excel)[] cases)
    {
        (IrPage page, IReadOnlyList<IrFont> fonts) = Convert(fixture);

        List<List<string>> rows = [];
        double baseline = double.NaN;
        foreach (IrTextOp op in page.Ops.OfType<IrTextOp>())
        {
            if (op.YBaselinePt != baseline)
            {
                rows.Add([]);
                baseline = op.YBaselinePt;
            }

            IrFont font = fonts[op.FontId];
            rows[^1].Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{font.Family} {op.SizePt}{(font.Weight == 700 ? " b" : "")}{(font.Italic ? " i" : "")}{Rules(page, op)} #{Hex(op.Rgba)}"));
        }

        rows.Count.ShouldBe(cases.Length);
        for (int row = 0; row < rows.Count; row++)
        {
            rows[row].ShouldBe(cases[row].Excel.Select(Bundled), cases[row].Case);
        }
    }

    [Fact]
    public void In_a_workbook_that_Excel_saved_only_the_heading_of_a_text_is_bold()
    {
        // The agenda of REAL/meeting-minutes: bold, violet cells whose texts are a heading without
        // properties and a part that states a size, a colour and a typeface, and nothing about bold.
        (DocumentIr ir, _) = Read(InputPath("REAL/meeting-minutes"));

        Dictionary<string, (int Weight, string Colour)> drawn = [];
        foreach (IrTextOp op in ir.Pages[0].Ops.OfType<IrTextOp>())
        {
            drawn.TryAdd(op.Unicode, (ir.Fonts[op.FontId].Weight, Hex(op.Rgba)));
        }

        drawn["Welcome"].ShouldBe((700, "5F325A"));
        drawn["third of the members are present."].ShouldBe((400, "000000"));
    }

    /// <summary>
    /// The three small workbooks have no conditional format, data bar, colour scale or sparkline, and those
    /// have colours of their own.
    /// </summary>
    [Theory]
    [InlineData("CF/color-scale")]
    [InlineData("CF/data-bar-x14")]
    [InlineData("CF/dxf-merge")]
    [InlineData("CF/sparkline-line")]
    public void Colours_in_six_digits_give_the_pages_of_the_same_colours_in_eight(string fixture) =>
        SamePages(fixture, static part =>
        {
            XAttribute[] colours = [.. part.Descendants().Attributes("rgb").Where(static rgb => rgb.Value.Length == 8)];
            foreach (XAttribute rgb in colours)
            {
                rgb.Value = rgb.Value[2..];
            }

            return colours.Length;
        });

    [Theory]
    [InlineData("REAL/invoice")]
    [InlineData("REAL/meeting-minutes")]
    public void Blanks_around_every_value_and_text_give_the_same_pages(string fixture) =>
        SamePages(fixture, static part =>
        {
            // Not where the file asks for its blanks, and not in the text of a formula.
            XElement[] values =
            [
                .. part.Descendants().Where(static one =>
                    one.Name.LocalName is "v" or "t"
                    && one.Attribute(XNamespace.Xml + "space") is null
                    && one.Value.Length > 0
                    && (string?)one.Parent!.Attribute("t") != "str"),
            ];
            foreach (XElement value in values)
            {
                value.Value = $"\n {value.Value}\t";
            }

            return values.Length;
        });

    /// <summary>Converts a committed workbook as it is and rewritten, and compares what is on the pages.</summary>
    /// <param name="fixture">The workbook.</param>
    /// <param name="rewrite">Changes one part of <c>xl/</c>, and says in how many places.</param>
    private static void SamePages(string fixture, Func<XDocument, int> rewrite)
    {
        using var directory = new OutputDirectory();
        string path = directory.PathTo("input.xlsx");
        int changed = 0;

        using (ZipArchive source = ZipFile.OpenRead(InputPath(fixture)))
        using (ZipArchive target = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                using Stream reading = entry.Open();
                using Stream writing = target.CreateEntry(entry.FullName).Open();
                if (!entry.FullName.StartsWith("xl/", StringComparison.Ordinal)
                    || !entry.FullName.EndsWith(".xml", StringComparison.Ordinal))
                {
                    reading.CopyTo(writing);
                    continue;
                }

                var part = XDocument.Load(reading, LoadOptions.PreserveWhitespace);
                changed += rewrite(part);
                part.Save(writing, SaveOptions.DisableFormatting);
            }
        }

        changed.ShouldBeGreaterThan(5, "a workbook that was not rewritten compares nothing");

        (DocumentIr before, string[] codes) = Read(InputPath(fixture));
        (DocumentIr after, string[] codesAfter) = Read(path);

        // Only the hash of the file may differ.
        IrJson.WriteUtf8(after with { Meta = before.Meta }).AsSpan().SequenceEqual(IrJson.WriteUtf8(before))
            .ShouldBeTrue($"{fixture}: the pages differ");
        codesAfter.ShouldBe(codes);
    }

    /// <summary>The bundled face with the metrics of the one the workbook names (FS-06 §3).</summary>
    private static string Bundled(string font) => font
        .Replace("Georgia", "Gelasio", StringComparison.Ordinal)
        .Replace("Arial", "Liberation Sans", StringComparison.Ordinal);

    /// <summary>Which rules are drawn over the middle of a run: under its baseline, through it, or both.</summary>
    private static string Rules(IrPage page, IrTextOp op)
    {
        double middle = op.XPt + (op.Glyphs.Sum(static glyph => glyph.AdvPt) / 2.0);
        double[] above =
        [
            .. page.Ops.OfType<IrFillRectOp>()
                .Where(rule => rule.Rect.X < middle
                    && rule.Rect.X + rule.Rect.W > middle
                    && Math.Abs(rule.Rect.Y - op.YBaselinePt) < op.SizePt / 2.0)
                .Select(rule => op.YBaselinePt - rule.Rect.Y),
        ];
        return (above.Any(static distance => distance <= 0.0) ? " u" : "") + (above.Any(static distance => distance > 0.0) ? " s" : "");
    }

    private static string Hex(uint rgba) => (rgba >> 8).ToString("X6", CultureInfo.InvariantCulture);

    private static string InputPath(string fixture) => Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    /// <summary>The one page of a workbook, converted as the command converts it.</summary>
    private static (IrPage Page, IReadOnlyList<IrFont> Fonts) Convert(string fixture)
    {
        (DocumentIr ir, _) = Read(InputPath(fixture));
        return (ir.Pages.ShouldHaveSingleItem(), ir.Fonts);
    }

    /// <summary>The pages of a workbook, and the codes of the warnings it gets.</summary>
    private static (DocumentIr Ir, string[] Codes) Read(string path)
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: path);
        return (
            IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))),
            [.. run.Report.Warnings.Select(static warning => warning.Code)]);
    }

    private static byte[] ColourWorkbook()
    {
        // The palette entry stands at index 1; the eight solid fills follow the two every workbook has.
        var fills = new StringBuilder();
        var formats = new StringBuilder();
        var rows = new StringBuilder();
        string? font = null, border = null, part = null, palette = null;
        int fill = 2;
        for (int index = 0; index < ColourCases.Length; index++)
        {
            (string where, string rgb, _) = ColourCases[index];
            (int fontId, int fillId, int borderId, string text) = (0, 0, 0, "Colour");
            switch (where)
            {
                case "fill":
                    fills.Append(CultureInfo.InvariantCulture, $"""<fill><patternFill patternType="solid"><fgColor rgb="{rgb}"/><bgColor indexed="64"/></patternFill></fill>""");
                    (fillId, text) = (fill++, string.Empty);
                    break;
                case "palette":
                    fills.Append("""<fill><patternFill patternType="solid"><fgColor indexed="1"/><bgColor indexed="64"/></patternFill></fill>""");
                    (palette, fillId, text) = (rgb, fill++, string.Empty);
                    break;
                case "font":
                    (font, fontId) = (rgb, 1);
                    break;
                case "border":
                    (border, borderId, text) = (rgb, 1, string.Empty);
                    break;
                default:
                    part = rgb;
                    break;
            }

            string shown = text.Length == 0
                ? string.Empty
                : where == "part" ? $"""<is><r><rPr><color rgb="{part}"/></rPr><t>{text}</t></r></is>""" : $"<is><t>{text}</t></is>";
            formats.Append(CultureInfo.InvariantCulture, $"""<xf numFmtId="0" fontId="{fontId}" fillId="{fillId}" borderId="{borderId}" xfId="0" applyFont="1" applyFill="1" applyBorder="1"/>""");
            rows.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}"><c r="A{index + 1}" s="{index + 1}" t="inlineStr">{shown}</c><c r="B{index + 1}" t="inlineStr"><is><t>{where} {rgb}</t></is></c></row>""");
        }

        string Side(string name) => $"""<{name} style="thin"><color rgb="{border}"/></{name}>""";
        return Package(
            rows.ToString(),
            $"""<fonts count="2"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font><font><sz val="11"/><color rgb="{font}"/><name val="Calibri"/><family val="2"/></font></fonts>"""
                + $"""<fills count="{fill}"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>{fills}</fills>"""
                + $"""<borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border><border>{Side("left")}{Side("right")}{Side("top")}{Side("bottom")}<diagonal/></border></borders>"""
                + """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>"""
                + $"""<cellXfs count="{ColourCases.Length + 1}"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>{formats}</cellXfs>"""
                + """<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>"""
                + $"""<colors><indexedColors><rgbColor rgb="00000000"/><rgbColor rgb="{palette}"/></indexedColors></colors>""");
    }

    private static byte[] ValueWorkbook()
    {
        var rows = new StringBuilder();
        for (int index = 0; index < ValueCases.Length; index++)
        {
            (string type, string value, _) = ValueCases[index];
            string content = type == "inlineStr" ? $"<is>{value}</is>"
                : value.StartsWith("<f>", StringComparison.Ordinal) ? value
                : $"<v>{value}</v>";
            rows.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}"><c r="A{index + 1}" t="{type}">{content}</c></row>""");
        }

        return Package(rows.ToString(), PlainStyles("<font><sz val=\"11\"/><name val=\"Calibri\"/><family val=\"2\"/></font>"));
    }

    private static byte[] PartWorkbook()
    {
        var rows = new StringBuilder();
        for (int index = 0; index < PartCases.Length; index++)
        {
            string runs = PartCases[index].Runs
                .Replace("<t>", "<t xml:space=\"preserve\">", StringComparison.Ordinal);
            rows.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}"><c r="A{index + 1}" s="1" t="inlineStr"><is>{runs}</is></c></row>""");
        }

        return Package(rows.ToString(), PlainStyles(
            """<font><b/><sz val="9"/><color rgb="FF00B050"/><name val="Georgia"/><family val="1"/></font>""",
            """<font><b/><i/><strike/><u/><sz val="16"/><color rgb="FFFF0000"/><name val="Arial"/><family val="2"/></font>"""));
    }

    /// <summary>A run with what Excel writes into every part of a text as soon as one word is formatted.</summary>
    private static string Own(string text, string colour = "FF000000", string toggles = "") =>
        $"""<r><rPr>{toggles}<sz val="11"/><color rgb="{colour}"/><rFont val="Arial"/><family val="2"/></rPr><t>{text}</t></r>""";

    private static byte[] RuleWorkbook()
    {
        var rows = new StringBuilder();
        var rules = new StringBuilder();
        for (int index = 0; index < RuleCases.Length; index++)
        {
            (bool loud, string rule, string runs, _) = RuleCases[index];
            string cell = string.Create(CultureInfo.InvariantCulture, $"A{index + 1}");
            int format = Array.FindIndex(RuleFonts, one => one.Name == rule);
            rows.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}"><c r="{cell}" s="{(loud ? 1 : 0)}" t="inlineStr"><is>{runs.Replace("<t>", "<t xml:space=\"preserve\">", StringComparison.Ordinal)}</is></c></row>""");
            rules.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{cell}"><cfRule type="notContainsBlanks" dxfId="{format}" priority="{index + 1}"><formula>LEN(TRIM({cell}))&gt;0</formula></cfRule></conditionalFormatting>""");
        }

        string formats = string.Concat(RuleFonts.Select(static one => $"<dxf><font>{one.Font}</font></dxf>"));
        return Package(
            rows.ToString(),
            PlainStyles(
                """<font><sz val="11"/><color rgb="FF000000"/><name val="Arial"/><family val="2"/></font>""",
                """<font><b/><sz val="11"/><color rgb="FFFF0000"/><name val="Arial"/><family val="2"/></font>""")
                + $"""<dxfs count="{RuleFonts.Length}">{formats}</dxfs>""",
            rules.ToString());
    }

    /// <summary>A styles part whose <c>cellXfs</c> are its fonts, one each.</summary>
    private static string PlainStyles(params string[] fonts)
    {
        string formats = string.Concat(fonts.Select(static (_, index) =>
            string.Create(CultureInfo.InvariantCulture, $"""<xf numFmtId="0" fontId="{index}" fillId="0" borderId="0" xfId="0" applyFont="1"/>""")));
        return $"""<fonts count="{fonts.Length}">{string.Concat(fonts)}</fonts>"""
            + """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>"""
            + """<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>"""
            + """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>"""
            + $"""<cellXfs count="{fonts.Length}">{formats}</cellXfs>"""
            + """<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""";
    }

    /// <summary>A workbook of one sheet, its rows and its styles as given.</summary>
    internal static byte[] Package(string rows, string styles, string behindTheRows = "")
    {
        const string Head = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""";
        const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string Relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
        const string Spreadsheet = "application/vnd.openxmlformats-officedocument.spreadsheetml.";

        return ZipBuilder.BuildStored(
        [
            ZipEntrySpec.Text("[Content_Types].xml", $"""{Head}<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="{Spreadsheet}sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="{Spreadsheet}worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="{Spreadsheet}styles+xml"/><Override PartName="/xl/sharedStrings.xml" ContentType="{Spreadsheet}sharedStrings+xml"/></Types>"""),
            ZipEntrySpec.Text("_rels/.rels", $"""{Head}<Relationships xmlns="{Relationships}"><Relationship Id="rId1" Type="{Office}/officeDocument" Target="xl/workbook.xml"/></Relationships>"""),
            ZipEntrySpec.Text("xl/workbook.xml", $"""{Head}<workbook xmlns="{Main}" xmlns:r="{Office}"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", $"""{Head}<Relationships xmlns="{Relationships}"><Relationship Id="rId1" Type="{Office}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{Office}/styles" Target="styles.xml"/><Relationship Id="rId3" Type="{Office}/sharedStrings" Target="sharedStrings.xml"/></Relationships>"""),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", $"""{Head}<worksheet xmlns="{Main}"><cols><col min="1" max="2" width="32" customWidth="1"/></cols><sheetData>{rows}</sheetData>{behindTheRows}</worksheet>"""),
            ZipEntrySpec.Text("xl/styles.xml", $"""{Head}<styleSheet xmlns="{Main}">{styles}</styleSheet>"""),
            ZipEntrySpec.Text("xl/sharedStrings.xml", $"""{Head}<sst xmlns="{Main}" count="3" uniqueCount="3"><si><t>zero</t></si><si><t>one</t></si><si><t>two</t></si></sst>"""),
        ]);
    }
}
