using System.Globalization;
using System.Text;
using Rendlio.Harness;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind the five <c>spec/fixtures/LAY/</c> workbooks FS-19 is asserted against —
/// <c>shapes-basic</c>, <c>textbox-rich</c>, <c>connectors</c>, <c>group-shapes</c> and
/// <c>shape-rotation</c> — and the declaration each of them is written from.
/// </summary>
/// <remarks>
/// <para>
/// <b>One declaration, two spellings, and the second arrives later.</b> A fixture is stated in
/// <see cref="ShapeDeclarations"/>' records — the frames, their anchors, their geometry, fill, line,
/// style block and text body — and the <c>input.xlsx</c> is written from them. Nothing is
/// transcribed twice, so the package a reader opens and the declaration cannot come apart.
/// <see cref="ShapeFixtureRegeneration"/> holds the committed bytes to this generator on every run,
/// and <c>spec/excel-verdicts.json</c> holds desktop Excel's verdict to those exact bytes.
/// </para>
/// <para>
/// <b>The declaration is deliberately NOT <c>Rendlio.Model</c>'s.</b> The model's shape records are
/// RE-1162 phase 2's, and CONTRIBUTING.md puts fixtures before implementation — so these five workbooks
/// exist before there is a model to declare them in, and phase 2's assertion is that a parse of
/// these committed bytes reproduces the declarations above rather than that a reader agrees with
/// itself. What this side <em>can</em> assert today is everything <c>DrawingReader</c> already
/// reads: the frame count, the kinds, the names, the <c>@hidden</c> flags and the anchors
/// (<see cref="ShapeFixtureTests"/>).
/// </para>
/// <para>
/// <b>The grid is stated, not measured</b>, exactly as <c>LAY/drawing-extent</c> states it and for
/// the same reason: a <c>cols</c> span at <see cref="ColumnWidthChars"/> and a
/// <c>sheetFormatPr/@defaultRowHeight</c> of <see cref="RowHeightPt"/>, so <c>colX(n)</c> and
/// <c>rowY(n)</c> are arithmetic rather than a font measurement. An <c>xdr:ext</c> is an absolute
/// size in EMU; a fixture that left the widths to the Normal face would re-baseline on any change
/// to FS-06 §5 and would be asserting a measurement wearing an anchor's clothes.
/// </para>
/// <para>
/// <b>These packages carry a theme, and it is the one Excel opens.</b> FS-19 §4's style-matrix
/// references and §7.3's <c>+mn-lt</c> runs both read <c>xl/theme/theme1.xml</c>, so a themeless
/// package could not carry their subject matter — which is why these five differ from
/// <c>LayoutFixtures</c>' two, whose remarks explain why <em>they</em> have none.
/// <c>spec/fixtures/README.md</c> §3 records that four of the tree's five hand-written themes were
/// schema-incomplete and that desktop Excel refused every package carrying one; the fifth,
/// <c>STY/theme-sysclr-no-lastclr</c>'s, was written complete on purpose and opens. It is that
/// theme, byte for byte, that <see cref="Theme"/> writes.
/// </para>
/// <para>
/// <b>Schema order is enforced here and nowhere else.</b> Desktop Excel checks
/// <c>CT_Shape</c>'s, <c>CT_ShapeProperties</c>' and <c>CT_TextBody</c>'s element sequences and
/// repairs a package that breaks them, taking the fixture's subject with it (RE-717). Every writer
/// below emits its children in the schema's order — <c>nvSpPr</c>, <c>spPr</c>, <c>style</c>,
/// <c>txBody</c>; <c>a:xfrm</c> before the geometry before the fill before the <c>a:ln</c>;
/// <c>xdr:clientData</c> last — and the declaration records carry no ordering of their own, so a
/// caller cannot get it wrong.
/// </para>
/// </remarks>
internal static class ShapeFixtures
{
    /// <summary>
    /// FS-19 §2, §4 and §5 — the preset table, the five fill kinds and the style-matrix ladder —
    /// plus §10.2's two frame-level flags (<c>@hidden</c>, <c>@fPrintsWithSheet</c>), on one sheet.
    /// </summary>
    internal const string ShapesBasic = "LAY/shapes-basic";

    /// <summary>FS-19 §7 — the text-body rules, run properties, bullets and the autofit arms.</summary>
    internal const string TextboxRich = "LAY/textbox-rich";

    /// <summary>FS-19 §5, §8 — dashes, caps, widths, arrowheads and the connector element.</summary>
    internal const string Connectors = "LAY/connectors";

    /// <summary>FS-19 §9 — child-space mapping, nesting, group transforms and <c>a:grpFill</c>.</summary>
    internal const string GroupShapes = "LAY/group-shapes";

    /// <summary>FS-19 §3, §7.5 — rotation, flip, the flip∘rotate order case and body rotation.</summary>
    internal const string ShapeRotation = "LAY/shape-rotation";

    /// <summary>
    /// The stated column width in <c>@width</c>'s character units — the number
    /// <c>LAY/col-width-mdw</c> pins, which FS-03 §2.2 takes to <see cref="ColumnWidthPt"/>.
    /// </summary>
    internal const double ColumnWidthChars = 10.7109375;

    /// <summary>Every column of every shape fixture is this wide, in points.</summary>
    internal const double ColumnWidthPt = OnPaper.TenCharsPt;

    /// <summary>Every row of every shape fixture is this tall on paper, in points: a stated height of 20 (FS-03 §3.1).</summary>
    internal const double RowHeightPt = 19.92;

    /// <summary>
    /// The width the workbooks state for a frame of one column, in EMU: 56.25 pt, a column of 75 pixels at 96 dpi.
    /// The printed column is wider, and the files stay as they are.
    /// </summary>
    internal const long ColumnWidthEmu = (long)(56.25 * ShapeDeclarations.EmuPerPoint);

    /// <summary>The height the workbooks state for a frame of one row, in EMU.</summary>
    internal const long RowHeightEmu = (long)(20.0 * ShapeDeclarations.EmuPerPoint);

    /// <summary>
    /// <see cref="ShapeRotation"/>'s stated column count — thirteen columns are 784.68 pt,
    /// wider than a US Letter portrait body, so FS-03 §6.3 cuts the sheet into two column strips.
    /// The same arithmetic <c>LAY/drawing-extent</c> relies on for its own second page.
    /// </summary>
    internal const int RotationColumns = 13;

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string Relationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string PackageRelationships =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string ContentTypesNamespace =
        "http://schemas.openxmlformats.org/package/2006/content-types";

    private const string SpreadsheetDrawing =
        "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";

    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private const string MarkupCompatibility =
        "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>
    /// The <c>a14</c> namespace an <c>mc:Choice</c> of a form control requires — Office 2010
    /// DrawingML. It is outside <c>OoxmlNamespaces.Understood</c> by construction, which is what
    /// makes the Choice unsatisfiable and the Fallback the branch FS-01 §2.3 takes.
    /// </summary>
    private const string DrawingMl2010 = "http://schemas.microsoft.com/office/drawing/2010/main";

    private const string WorkbookType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    private const string WorksheetType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    private const string StylesType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    private const string ThemeType = "application/vnd.openxmlformats-officedocument.theme+xml";

    private const string DrawingType =
        "application/vnd.openxmlformats-officedocument.drawing+xml";

    /// <summary>Every fixture this generator writes, in ordinal id order.</summary>
    internal static IReadOnlyList<string> All { get; } =
        [Connectors, GroupShapes, ShapeRotation, ShapesBasic, TextboxRich];

    /// <summary>The sheets one fixture declares.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The sheets, in workbook order.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<ShapeSheet> Sheets(string fixture) => fixture switch
    {
        ShapesBasic => [ShapeCatalogue.BasicSheet],
        TextboxRich => [ShapeCatalogue.TextSheet],
        Connectors => [ShapeCatalogue.ConnectorSheet],
        GroupShapes => [ShapeCatalogue.GroupSheet],
        ShapeRotation => [ShapeCatalogue.RotationSheet],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "not a shape fixture"),
    };

    /// <summary>A fixture's <c>input.xlsx</c>, written from the declarations above.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The container bytes, packed stored (<c>spec/fixtures/README.md</c> §4).</returns>
    internal static byte[] Workbook(string fixture)
    {
        IReadOnlyList<ShapeSheet> sheets = Sheets(fixture);
        List<ZipEntrySpec> entries =
        [
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes(sheets.Count)),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", WorkbookPart(sheets)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels(sheets.Count)),
        ];

        for (int at = 0; at < sheets.Count; at++)
        {
            string index = (at + 1).ToString(CultureInfo.InvariantCulture);
            entries.Add(ZipEntrySpec.Text($"xl/worksheets/sheet{index}.xml", WorksheetPart(sheets[at])));
            entries.Add(ZipEntrySpec.Text($"xl/worksheets/_rels/sheet{index}.xml.rels", WorksheetRels(index)));
            entries.Add(ZipEntrySpec.Text($"xl/drawings/drawing{index}.xml", DrawingPart(sheets[at])));
        }

        entries.Add(ZipEntrySpec.Text("xl/theme/theme1.xml", Theme()));
        entries.Add(ZipEntrySpec.Text("xl/styles.xml", Styles()));
        return ZipBuilder.BuildStored([.. entries]);
    }

    private static string ContentTypes(int sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{ContentTypesNamespace}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Override PartName="/xl/workbook.xml" ContentType="{WorkbookType}"/>""");

        for (int at = 1; at <= sheets; at++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/xl/worksheets/sheet{at}.xml" ContentType="{WorksheetType}"/>""");
        }

        for (int at = 1; at <= sheets; at++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/xl/drawings/drawing{at}.xml" ContentType="{DrawingType}"/>""");
        }

        xml.Append(CultureInfo.InvariantCulture, $"""<Override PartName="/xl/theme/theme1.xml" ContentType="{ThemeType}"/>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Override PartName="/xl/styles.xml" ContentType="{StylesType}"/>""");
        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string PackageRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private static string WorksheetRels(string index) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/drawing" Target="../drawings/drawing{index}.xml"/></Relationships>""";

    /// <summary>
    /// The workbook part's relationships: one per worksheet in sheet order, then the theme, then the
    /// style table — the order Excel writes them, and the order <see cref="WorkbookPart"/>'s
    /// <c>@r:id</c> attributes name.
    /// </summary>
    private static string WorkbookRels(int sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Relationships xmlns="{PackageRelationships}">""");
        for (int at = 1; at <= sheets; at++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="rId{at}" Type="{Relationships}/worksheet" Target="worksheets/sheet{at}.xml"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Relationship Id="rId{sheets + 1}" Type="{Relationships}/theme" Target="theme/theme1.xml"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Relationship Id="rId{sheets + 2}" Type="{Relationships}/styles" Target="styles.xml"/>""");
        xml.Append("</Relationships>");
        return xml.ToString();
    }

    private static string WorkbookPart(IReadOnlyList<ShapeSheet> sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Relationships}\"><sheets>");
        for (int at = 0; at < sheets.Count; at++)
        {
            xml.Append(string.Create(
                CultureInfo.InvariantCulture,
                $"<sheet name=\"{Escape(sheets[at].Name)}\" sheetId=\"{at + 1}\" r:id=\"rId{at + 1}\"/>"));
        }

        xml.Append("</sheets></workbook>");
        return xml.ToString();
    }

    /// <summary>
    /// One worksheet part: a stated grid, whatever inline strings the sheet declares, and the
    /// <c>drawing</c> relationship last — <c>CT_Worksheet</c>'s own sequence, which desktop Excel
    /// checks and Rendlio's forward reader does not.
    /// </summary>
    private static string WorksheetPart(ShapeSheet sheet)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"<worksheet xmlns=\"{Main}\" xmlns:r=\"{Relationships}\">");
        xml.Append(CultureInfo.InvariantCulture, $"""<dimension ref="{Dimension(sheet)}"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        xml.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"<sheetFormatPr defaultRowHeight=\"20\" customHeight=\"1\"/>"));
        xml.Append("<cols>");
        xml.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"<col min=\"1\" max=\"{sheet.Columns}\" width=\"{ColumnWidthChars}\" customWidth=\"1\"/>"));
        xml.Append("</cols>");

        xml.Append("<sheetData>");
        foreach (IGrouping<int, (string Ref, string Text)> row in sheet.Cells
            .GroupBy(static cell => RowOf(cell.Ref))
            .OrderBy(static group => group.Key))
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row.Key}">""");
            foreach ((string reference, string text) in row.OrderBy(static cell => ColumnOf(cell.Ref)))
            {
                xml.Append(string.Create(
                    CultureInfo.InvariantCulture,
                    $"<c r=\"{reference}\" t=\"inlineStr\"><is><t>{Escape(text)}</t></is></c>"));
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");
        xml.Append("""<drawing r:id="rId1"/>""");
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// The sheet's <c>@ref</c>: the addressed extent of its stated cells, or <c>A1</c> for a sheet
    /// that states none. A drawing extends the <em>printed</em> rectangle (FS-03 §4.2(e)) and not
    /// this one, which is a claim about <c>sheetData</c>.
    /// </summary>
    private static string Dimension(ShapeSheet sheet)
    {
        if (sheet.Cells.Count == 0)
        {
            return "A1";
        }

        int minCol = sheet.Cells.Min(static cell => ColumnOf(cell.Ref));
        int maxCol = sheet.Cells.Max(static cell => ColumnOf(cell.Ref));
        int minRow = sheet.Cells.Min(static cell => RowOf(cell.Ref));
        int maxRow = sheet.Cells.Max(static cell => RowOf(cell.Ref));
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Column(minCol)}{minRow}:{Column(maxCol)}{maxRow}");
    }

    private static int ColumnOf(string reference)
    {
        int column = 0;
        foreach (char letter in reference)
        {
            if (!char.IsAsciiLetterUpper(letter))
            {
                break;
            }

            column = (column * 26) + (letter - 'A' + 1);
        }

        return column;
    }

    private static int RowOf(string reference) =>
        int.Parse(reference.AsSpan(reference.AsSpan().IndexOfAnyInRange('0', '9')), CultureInfo.InvariantCulture);

    private static string Column(int index1)
    {
        var letters = new StringBuilder();
        int remaining = index1;
        while (remaining > 0)
        {
            int digit = (remaining - 1) % 26;
            letters.Insert(0, (char)('A' + digit));
            remaining = (remaining - 1 - digit) / 26;
        }

        return letters.ToString();
    }

    /// <summary>
    /// The style table. Deliberately minimal — one font, one fill, one border, one <c>xf</c> — because
    /// nothing in these five fixtures is a cell-style claim: FS-19's subject is the drawing part, and
    /// a style table with rows nothing names would be markup this fixture could not assert anything
    /// about. The font is Calibri 11 so that the Normal face is the one every other LAY fixture
    /// resolves (FS-06 §3's metric substitution to Carlito, one W5002 per run).
    /// </summary>
    private static string Styles() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{Main}">"""
        + """<fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/><scheme val="minor"/></font></fonts>"""
        + """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>"""
        + """<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>"""
        + """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>"""
        + """<cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs>"""
        + """<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>"""
        + """<dxfs count="0"/><tableStyles count="0"/>"""
        + "</styleSheet>";

    /// <summary>
    /// <c>xl/theme/theme1.xml</c> — <c>STY/theme-sysclr-no-lastclr</c>'s theme, byte for byte.
    /// </summary>
    /// <remarks>
    /// It is the one hand-written theme in this tree desktop Excel opens, and
    /// <c>spec/fixtures/README.md</c> §3 says why: a complete <c>a:clrScheme</c> + <c>a:fontScheme</c>
    /// (with <c>a:ea</c> and <c>a:cs</c> beside every <c>a:latin</c>) + <c>a:fmtScheme</c> whose
    /// four style lists each hold <c>CT_StyleMatrix</c>'s minimum of three entries. Every one of
    /// those completeness requirements is load-bearing for FS-19 too, not merely for the package's
    /// survival: <c>a:fillStyleLst</c> is what an <c>a:fillRef/@idx</c> of 1–3 resolves into, and
    /// <c>a:minorFont/a:latin</c> is what a <c>+mn-lt</c> run resolves to.
    /// </remarks>
    private static string Theme() =>
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>"""
        + $"""<a:theme xmlns:a="{DrawingMl}" name="ProbeTheme"><a:themeElements>"""
        + """<a:clrScheme name="ProbeScheme"><a:dk1><a:sysClr val="windowText"/></a:dk1>"""
        + """<a:lt1><a:sysClr val="window"/></a:lt1><a:dk2><a:sysClr val="highlight"/></a:dk2>"""
        + """<a:lt2><a:sysClr val="btnFace"/></a:lt2>"""
        + """<a:accent1><a:sysClr val="windowText" lastClr="FF0000"/></a:accent1>"""
        + """<a:accent2><a:sysClr val="grayText"/></a:accent2>"""
        + """<a:accent3><a:srgbClr val="00B0F0"/></a:accent3>"""
        + """<a:accent4><a:sysClr val="infoBk"/></a:accent4>"""
        + """<a:accent5><a:sysClr val="menuText"/></a:accent5>"""
        + """<a:accent6><a:srgbClr val="7030A0"/></a:accent6>"""
        + """<a:hlink><a:srgbClr val="0563C1"/></a:hlink>"""
        + """<a:folHlink><a:srgbClr val="954F72"/></a:folHlink></a:clrScheme>"""
        + """<a:fontScheme name="ProbeFonts"><a:majorFont><a:latin typeface="Calibri Light"/>"""
        + """<a:ea typeface=""/><a:cs typeface=""/></a:majorFont>"""
        + """<a:minorFont><a:latin typeface="Calibri"/><a:ea typeface=""/><a:cs typeface=""/></a:minorFont>"""
        + """</a:fontScheme><a:fmtScheme name="ProbeFmt"><a:fillStyleLst>"""
        + """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>"""
        + """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>"""
        + """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:fillStyleLst><a:lnStyleLst>"""
        + """<a:ln w="6350" cap="flat" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:prstDash val="solid"/></a:ln>"""
        + """<a:ln w="6350" cap="flat" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:prstDash val="solid"/></a:ln>"""
        + """<a:ln w="6350" cap="flat" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:prstDash val="solid"/></a:ln>"""
        + """</a:lnStyleLst><a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle>"""
        + """<a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle>"""
        + """</a:effectStyleLst><a:bgFillStyleLst>"""
        + """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>"""
        + """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>"""
        + """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:bgFillStyleLst></a:fmtScheme>"""
        + """</a:themeElements><a:objectDefaults/><a:extraClrSchemeLst/></a:theme>""";

    /// <summary>
    /// One sheet's <c>xl/drawings/drawingN.xml</c>, written from its declared frames in document
    /// order — which is the order FS-19 §10 paints them in.
    /// </summary>
    private static string DrawingPart(ShapeSheet sheet)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"<xdr:wsDr xmlns:xdr=\"{SpreadsheetDrawing}\" xmlns:a=\"{DrawingMl}\" xmlns:r=\"{Relationships}\" xmlns:mc=\"{MarkupCompatibility}\" xmlns:a14=\"{DrawingMl2010}\" mc:Ignorable=\"a14\">"));

        int id = 1;
        foreach (ShapeFrame frame in sheet.Frames)
        {
            if (frame.AlternateContent)
            {
                // Both branches carry the whole anchor, which is how Excel writes a form control's
                // shape (FS-03 OPEN-53) and the only shape FS-01 §2.3's resolver can be exercised
                // by from a drawing part. `a14` is outside OoxmlNamespaces.Understood, so the
                // Choice is unsatisfiable and the Fallback is what a reader sees — one frame.
                xml.Append("""<mc:AlternateContent><mc:Choice Requires="a14">""");
                Anchor(xml, frame with { Name = frame.Name + " (a14)" }, id, compatExt: true);
                xml.Append("""</mc:Choice><mc:Fallback>""");
                Anchor(xml, frame, id + 1, compatExt: false);
                xml.Append("""</mc:Fallback></mc:AlternateContent>""");
                id += 2;
                continue;
            }

            Anchor(xml, frame, id, compatExt: false);
            id += 1 + Descendants(frame);
        }

        xml.Append("</xdr:wsDr>");
        return xml.ToString();
    }

    private static int Descendants(ShapeFrame frame) =>
        frame.Members is null ? 0 : frame.Members.Sum(static member => 1 + Descendants(member));

    private static void Anchor(StringBuilder xml, ShapeFrame frame, int id, bool compatExt)
    {
        string element = frame.Anchor.Kind switch
        {
            ShapeAnchorKind.TwoCell => "twoCellAnchor",
            ShapeAnchorKind.OneCell => "oneCellAnchor",
            _ => "absoluteAnchor",
        };

        xml.Append(CultureInfo.InvariantCulture, $"<xdr:{element}>");

        if (frame.Anchor.From is ShapeCorner from)
        {
            Corner(xml, "from", from);
        }

        if (frame.Anchor.To is ShapeCorner to)
        {
            Corner(xml, "to", to);
        }

        if (frame.Anchor.Position is ShapeEmu position)
        {
            xml.Append(string.Create(
                CultureInfo.InvariantCulture,
                $"<xdr:pos x=\"{position.XEmu}\" y=\"{position.YEmu}\"/>"));
        }

        if (frame.Anchor.Extent is ShapeEmu extent)
        {
            xml.Append(string.Create(
                CultureInfo.InvariantCulture,
                $"<xdr:ext cx=\"{extent.XEmu}\" cy=\"{extent.YEmu}\"/>"));
        }

        Content(xml, frame, id, compatExt);

        xml.Append(frame.Anchor.PrintsWithSheet
            ? "<xdr:clientData/>"
            : """<xdr:clientData fPrintsWithSheet="0"/>""");
        xml.Append(CultureInfo.InvariantCulture, $"</xdr:{element}>");
    }

    private static void Corner(StringBuilder xml, string element, ShapeCorner corner) => xml.Append(string.Create(
        CultureInfo.InvariantCulture,
        $"<xdr:{element}><xdr:col>{corner.Col1 - 1}</xdr:col><xdr:colOff>{corner.ColOffsetEmu}</xdr:colOff>"
        + $"<xdr:row>{corner.Row1 - 1}</xdr:row><xdr:rowOff>{corner.RowOffsetEmu}</xdr:rowOff></xdr:{element}>"));

    /// <summary>
    /// One content element and its subtree, in <c>CT_Shape</c>'s / <c>CT_Connector</c>'s /
    /// <c>CT_GroupShape</c>'s own child order.
    /// </summary>
    private static void Content(StringBuilder xml, ShapeFrame frame, int id, bool compatExt)
    {
        switch (frame.Element)
        {
            case ShapeFrameElement.Connector:
                xml.Append("""<xdr:cxnSp macro="">""");
                xml.Append("<xdr:nvCxnSpPr>");
                NonVisual(xml, frame, id, compatExt);
                xml.Append("<xdr:cNvCxnSpPr>");
                if (frame.StartConnection is (int startId, int startIndex))
                {
                    xml.Append(string.Create(
                        CultureInfo.InvariantCulture,
                        $"<a:stCxn id=\"{startId}\" idx=\"{startIndex}\"/>"));
                }

                if (frame.EndConnection is (int endId, int endIndex))
                {
                    xml.Append(string.Create(
                        CultureInfo.InvariantCulture,
                        $"<a:endCxn id=\"{endId}\" idx=\"{endIndex}\"/>"));
                }

                xml.Append("</xdr:cNvCxnSpPr></xdr:nvCxnSpPr>");
                ShapeProperties(xml, frame);
                StyleBlock(xml, frame);
                xml.Append("</xdr:cxnSp>");
                return;

            case ShapeFrameElement.Group:
                xml.Append("<xdr:grpSp><xdr:nvGrpSpPr>");
                NonVisual(xml, frame, id, compatExt);
                xml.Append("<xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr>");
                Transform(xml, frame.Transform);
                Fill(xml, frame.Fill);
                xml.Append("</xdr:grpSpPr>");

                int memberId = id + 1;
                foreach (ShapeFrame member in frame.Members ?? [])
                {
                    Content(xml, member, memberId, compatExt: false);
                    memberId += 1 + Descendants(member);
                }

                xml.Append("</xdr:grpSp>");
                return;

            default:
                xml.Append("""<xdr:sp macro="" textlink="">""");
                xml.Append("<xdr:nvSpPr>");
                NonVisual(xml, frame, id, compatExt);
                xml.Append(frame.TextBox ? """<xdr:cNvSpPr txBox="1"/>""" : "<xdr:cNvSpPr/>");
                xml.Append("</xdr:nvSpPr>");
                ShapeProperties(xml, frame);
                StyleBlock(xml, frame);
                TextBody(xml, frame.Text);
                xml.Append("</xdr:sp>");
                return;
        }
    }

    /// <summary>
    /// <c>xdr:cNvPr</c>. The <c>a14:compatExt</c> arm is the one an <c>mc:Choice</c> branch carries,
    /// and it is why that branch requires a namespace: without something in it that only <c>a14</c>
    /// defines, the two branches would be identical and the fixture would say nothing about which
    /// one was taken.
    /// </summary>
    private static void NonVisual(StringBuilder xml, ShapeFrame frame, int id, bool compatExt)
    {
        xml.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"<xdr:cNvPr id=\"{id}\" name=\"{Escape(frame.Name)}\"{(frame.Hidden ? " hidden=\"1\"" : string.Empty)}"));
        if (!compatExt)
        {
            xml.Append("/>");
            return;
        }

        xml.Append("""><a:extLst><a:ext uri="{147F2762-F138-4A5C-976F-8EAC2B608ADB}">""");
        xml.Append("""<a14:compatExt spid="_x0000_s1025"/></a:ext></a:extLst></xdr:cNvPr>""");
    }

    /// <summary>
    /// <c>xdr:spPr</c> in <c>CT_ShapeProperties</c>' order: transform, geometry, fill, line,
    /// effects.
    /// </summary>
    private static void ShapeProperties(StringBuilder xml, ShapeFrame frame)
    {
        xml.Append("<xdr:spPr>");
        Transform(xml, frame.Transform);

        if (frame.Preset is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<a:prstGeom prst="{frame.Preset}">""");
            if (frame.Adjusts is { Count: > 0 } adjusts)
            {
                xml.Append("<a:avLst>");
                foreach ((string name, int value) in adjusts)
                {
                    xml.Append(string.Create(
                        CultureInfo.InvariantCulture,
                        $"<a:gd name=\"{name}\" fmla=\"val {value}\"/>"));
                }

                xml.Append("</a:avLst>");
            }
            else
            {
                xml.Append("<a:avLst/>");
            }

            xml.Append("</a:prstGeom>");
        }

        Fill(xml, frame.Fill);
        Line(xml, frame.Line);

        if (frame.OuterShadow)
        {
            xml.Append("""<a:effectLst><a:outerShdw blurRad="50800" dist="38100" dir="2700000" algn="tl" rotWithShape="0">""");
            xml.Append("""<a:srgbClr val="000000"><a:alpha val="40000"/></a:srgbClr></a:outerShdw></a:effectLst>""");
        }

        xml.Append("</xdr:spPr>");
    }

    private static void Transform(StringBuilder xml, ShapeTransform? transform)
    {
        if (transform is not ShapeTransform value)
        {
            return;
        }

        xml.Append("<a:xfrm");
        if (value.Rotation != 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $" rot=\"{value.Rotation}\"");
        }

        if (value.FlipH)
        {
            xml.Append(""" flipH="1" """.TrimEnd());
        }

        if (value.FlipV)
        {
            xml.Append(""" flipV="1" """.TrimEnd());
        }

        xml.Append('>');
        xml.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"<a:off x=\"{value.Offset.XEmu}\" y=\"{value.Offset.YEmu}\"/>"));
        xml.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"<a:ext cx=\"{value.Extent.XEmu}\" cy=\"{value.Extent.YEmu}\"/>"));

        if (value.ChildOffset is ShapeEmu childOffset)
        {
            xml.Append(string.Create(
                CultureInfo.InvariantCulture,
                $"<a:chOff x=\"{childOffset.XEmu}\" y=\"{childOffset.YEmu}\"/>"));
        }

        if (value.ChildExtent is ShapeEmu childExtent)
        {
            xml.Append(string.Create(
                CultureInfo.InvariantCulture,
                $"<a:chExt cx=\"{childExtent.XEmu}\" cy=\"{childExtent.YEmu}\"/>"));
        }

        xml.Append("</a:xfrm>");
    }

    private static void Fill(StringBuilder xml, ShapeFill? fill)
    {
        switch (fill?.Kind)
        {
            case null:
            case ShapeFillKind.Absent:
                return;

            case ShapeFillKind.None:
                xml.Append("<a:noFill/>");
                return;

            case ShapeFillKind.Group:
                xml.Append("<a:grpFill/>");
                return;

            case ShapeFillKind.Solid:
                xml.Append("<a:solidFill>");
                Colour(xml, fill.Rgb!, fill.AlphaPercentThousandths);
                xml.Append("</a:solidFill>");
                return;

            case ShapeFillKind.Gradient:
                xml.Append("""<a:gradFill flip="none" rotWithShape="1"><a:gsLst><a:gs pos="0">""");
                Colour(xml, fill.Rgb!, alpha: null);
                xml.Append("""</a:gs><a:gs pos="100000">""");
                Colour(xml, fill.SecondRgb!, alpha: null);
                xml.Append("</a:gs></a:gsLst>");
                xml.Append(string.Create(
                    CultureInfo.InvariantCulture,
                    $"<a:lin ang=\"{fill.AngleUnits}\" scaled=\"0\"/>"));
                xml.Append("</a:gradFill>");
                return;

            default:
                xml.Append(CultureInfo.InvariantCulture, $"""<a:pattFill prst="{fill.PatternPreset}"><a:fgClr>""");
                Colour(xml, fill.Rgb!, alpha: null);
                xml.Append("</a:fgClr><a:bgClr>");
                Colour(xml, fill.SecondRgb!, alpha: null);
                xml.Append("</a:bgClr></a:pattFill>");
                return;
        }
    }

    private static void Colour(StringBuilder xml, string rgb, int? alpha)
    {
        if (alpha is not int value)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<a:srgbClr val="{rgb}"/>""");
            return;
        }

        xml.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"<a:srgbClr val=\"{rgb}\"><a:alpha val=\"{value}\"/></a:srgbClr>"));
    }

    private static void Line(StringBuilder xml, ShapeLine? line)
    {
        if (line is null)
        {
            return;
        }

        xml.Append("<a:ln");
        if (line.WidthEmu is long width)
        {
            xml.Append(CultureInfo.InvariantCulture, $" w=\"{width}\"");
        }

        if (line.Cap is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $" cap=\"{line.Cap}\"");
        }

        if (line.Compound is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $" cmpd=\"{line.Compound}\"");
        }

        if (line.Alignment is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $" algn=\"{line.Alignment}\"");
        }

        xml.Append('>');

        if (line.NoFill)
        {
            xml.Append("<a:noFill/>");
        }
        else if (line.Rgb is not null)
        {
            xml.Append("<a:solidFill>");
            Colour(xml, line.Rgb, alpha: null);
            xml.Append("</a:solidFill>");
        }

        if (line.PresetDash is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<a:prstDash val="{line.PresetDash}"/>""");
        }
        else if (line.CustomDash is { Count: > 0 } stops)
        {
            xml.Append("<a:custDash>");
            foreach ((int d, int sp) in stops)
            {
                xml.Append(string.Create(CultureInfo.InvariantCulture, $"<a:ds d=\"{d}\" sp=\"{sp}\"/>"));
            }

            xml.Append("</a:custDash>");
        }

        if (line.Join is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<a:{line.Join}/>");
        }

        End(xml, "headEnd", line.Head);
        End(xml, "tailEnd", line.Tail);
        xml.Append("</a:ln>");
    }

    private static void End(StringBuilder xml, string element, ShapeLineEnd? end)
    {
        if (end is not ShapeLineEnd value)
        {
            return;
        }

        xml.Append(CultureInfo.InvariantCulture, $"<a:{element} type=\"{value.Type}\"");
        if (value.Width is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $" w=\"{value.Width}\"");
        }

        if (value.Length is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $" len=\"{value.Length}\"");
        }

        xml.Append("/>");
    }

    /// <summary>
    /// <c>xdr:style</c> — <c>a:lnRef</c>, <c>a:fillRef</c>, <c>a:effectRef</c>, <c>a:fontRef</c>, in
    /// that order, which is <c>CT_ShapeStyle</c>'s.
    /// </summary>
    private static void StyleBlock(StringBuilder xml, ShapeFrame frame)
    {
        if (frame.Style is not ShapeStyleRef style)
        {
            return;
        }

        xml.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"<xdr:style><a:lnRef idx=\"{style.LineIndex}\"><a:schemeClr val=\"{style.SchemeColour}\"/></a:lnRef>"
            + $"<a:fillRef idx=\"{style.FillIndex}\"><a:schemeClr val=\"{style.SchemeColour}\"/></a:fillRef>"
            + $"<a:effectRef idx=\"{style.EffectIndex}\"><a:schemeClr val=\"{style.SchemeColour}\"/></a:effectRef>"
            + $"<a:fontRef idx=\"{style.FontScheme}\"><a:schemeClr val=\"lt1\"/></a:fontRef></xdr:style>"));
    }

    /// <summary>
    /// <c>xdr:txBody</c> — <c>a:bodyPr</c>, <c>a:lstStyle</c>, then the paragraphs
    /// (<c>CT_TextBody</c>'s order). A body with no declared paragraph still writes one empty
    /// <c>a:p</c>, because the schema requires at least one and an empty body is what FS-19 §7's
    /// own closing sentence is about.
    /// </summary>
    private static void TextBody(StringBuilder xml, ShapeText? text)
    {
        if (text is null)
        {
            return;
        }

        xml.Append("<xdr:txBody><a:bodyPr");
        if (text.Rotation != 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $" rot=\"{text.Rotation}\"");
        }

        if (text.VerticalOverflow is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $" vertOverflow=\"{text.VerticalOverflow}\"");
        }

        if (text.HorizontalOverflow is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $" horzOverflow=\"{text.HorizontalOverflow}\"");
        }

        if (text.Vertical is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $" vert=\"{text.Vertical}\"");
        }

        if (text.Wrap is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $" wrap=\"{text.Wrap}\"");
        }

        Inset(xml, "lIns", text.LeftInsetEmu);
        Inset(xml, "tIns", text.TopInsetEmu);
        Inset(xml, "rIns", text.RightInsetEmu);
        Inset(xml, "bIns", text.BottomInsetEmu);

        if (text.Anchor is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $" anchor=\"{text.Anchor}\"");
        }

        if (text.AnchorCentre)
        {
            xml.Append(""" anchorCtr="1" """.TrimEnd());
        }

        if (text.Upright is bool upright)
        {
            xml.Append(CultureInfo.InvariantCulture, $" upright=\"{(upright ? 1 : 0)}\"");
        }

        switch (text.Autofit)
        {
            case ShapeAutofit.None:
                xml.Append("><a:noAutofit/></a:bodyPr>");
                break;

            case ShapeAutofit.Normal:
                xml.Append(string.Create(
                    CultureInfo.InvariantCulture,
                    $"><a:normAutofit fontScale=\"{text.FontScale}\"/></a:bodyPr>"));
                break;

            case ShapeAutofit.Shape:
                xml.Append("><a:spAutoFit/></a:bodyPr>");
                break;

            default:
                xml.Append("/>");
                break;
        }

        xml.Append("<a:lstStyle/>");

        if (text.Paragraphs.Count == 0)
        {
            xml.Append("""<a:p><a:endParaRPr lang="en-US"/></a:p>""");
        }

        foreach (ShapeParagraph paragraph in text.Paragraphs)
        {
            Paragraph(xml, paragraph);
        }

        xml.Append("</xdr:txBody>");
    }

    private static void Inset(StringBuilder xml, string attribute, long? value)
    {
        if (value is long inset)
        {
            xml.Append(CultureInfo.InvariantCulture, $" {attribute}=\"{inset}\"");
        }
    }

    private static void Paragraph(StringBuilder xml, ShapeParagraph paragraph)
    {
        xml.Append("<a:p>");

        bool properties = paragraph.Alignment is not null
            || paragraph.MarginLeft is not null
            || paragraph.Indent is not null
            || paragraph.LineSpacingPercent is not null
            || paragraph.SpaceBeforePoints is not null
            || paragraph.SpaceAfterPoints is not null
            || paragraph.BulletChar is not null
            || paragraph.BulletAutoNumber is not null;

        if (properties)
        {
            xml.Append("<a:pPr");
            if (paragraph.MarginLeft is int marginLeft)
            {
                xml.Append(CultureInfo.InvariantCulture, $" marL=\"{marginLeft}\"");
            }

            if (paragraph.Indent is int indent)
            {
                xml.Append(CultureInfo.InvariantCulture, $" indent=\"{indent}\"");
            }

            if (paragraph.Alignment is not null)
            {
                xml.Append(CultureInfo.InvariantCulture, $" algn=\"{paragraph.Alignment}\"");
            }

            xml.Append('>');

            // CT_TextParagraphProperties' order: lnSpc, spcBef, spcAft, then the bullet group.
            if (paragraph.LineSpacingPercent is int spacing)
            {
                xml.Append(string.Create(
                    CultureInfo.InvariantCulture,
                    $"<a:lnSpc><a:spcPct val=\"{spacing}\"/></a:lnSpc>"));
            }

            if (paragraph.SpaceBeforePoints is int before)
            {
                xml.Append(string.Create(
                    CultureInfo.InvariantCulture,
                    $"<a:spcBef><a:spcPts val=\"{before}\"/></a:spcBef>"));
            }

            if (paragraph.SpaceAfterPoints is int after)
            {
                xml.Append(string.Create(
                    CultureInfo.InvariantCulture,
                    $"<a:spcAft><a:spcPts val=\"{after}\"/></a:spcAft>"));
            }

            if (paragraph.BulletChar is not null)
            {
                xml.Append("""<a:buFont typeface="Arial" panose="020B0604020202020204" pitchFamily="34" charset="0"/>""");
                xml.Append(CultureInfo.InvariantCulture, $"""<a:buChar char="{Escape(paragraph.BulletChar)}"/>""");
            }
            else if (paragraph.BulletAutoNumber is not null)
            {
                xml.Append("""<a:buFont typeface="+mj-lt"/>""");
                xml.Append(CultureInfo.InvariantCulture, $"""<a:buAutoNum type="{paragraph.BulletAutoNumber}"/>""");
            }

            xml.Append("</a:pPr>");
        }

        foreach (ShapeRun run in paragraph.Runs)
        {
            Run(xml, run);
        }

        xml.Append("""<a:endParaRPr lang="en-US"/></a:p>""");
    }

    private static void Run(StringBuilder xml, ShapeRun run)
    {
        if (run.Break)
        {
            xml.Append("<a:br><a:rPr lang=\"en-US\"/></a:br>");
            return;
        }

        string element = run.FieldType is null ? "r" : "fld";
        xml.Append(run.FieldType is null
            ? "<a:r>"
            : string.Create(
                CultureInfo.InvariantCulture,
                $"<a:fld id=\"{{B7B9A2C4-6C1E-4F7A-9E1D-3A1B5F0C2D48}}\" type=\"{run.FieldType}\">"));

        RunProperties(xml, run);
        xml.Append(CultureInfo.InvariantCulture, $"<a:t>{Escape(run.Text)}</a:t>");
        xml.Append(CultureInfo.InvariantCulture, $"</a:{element}>");
    }

    /// <summary>
    /// <c>a:rPr</c> — attributes in <c>CT_TextCharacterProperties</c>' own order, then the fill and
    /// the <c>a:latin</c> face, which is the order that schema's children take.
    /// </summary>
    private static void RunProperties(StringBuilder xml, ShapeRun run)
    {
        xml.Append("<a:rPr lang=\"en-US\"");
        if (run.SizeHundredths is int size)
        {
            xml.Append(CultureInfo.InvariantCulture, $" sz=\"{size}\"");
        }

        if (run.Bold)
        {
            xml.Append(""" b="1" """.TrimEnd());
        }

        if (run.Italic)
        {
            xml.Append(""" i="1" """.TrimEnd());
        }

        if (run.Underline is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $" u=\"{run.Underline}\"");
        }

        if (run.Strike is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $" strike=\"{run.Strike}\"");
        }

        if (run.Baseline is int baseline)
        {
            xml.Append(CultureInfo.InvariantCulture, $" baseline=\"{baseline}\"");
        }

        if (run.Rgb is null && run.Typeface is null)
        {
            xml.Append("/>");
            return;
        }

        xml.Append('>');
        if (run.Rgb is not null)
        {
            xml.Append("<a:solidFill>");
            Colour(xml, run.Rgb, alpha: null);
            xml.Append("</a:solidFill>");
        }

        if (run.Typeface is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<a:latin typeface="{run.Typeface}"/>""");
        }

        xml.Append("</a:rPr>");
    }

    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal);
}
