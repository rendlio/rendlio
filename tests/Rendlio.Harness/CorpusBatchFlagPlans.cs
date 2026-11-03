using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// The honest-flagging half of the batch — RUBRIC §7.3 and §8.
/// </summary>
/// <remarks>
/// <para>Every plan here puts at least one construct in the workbook whose feature id has a
/// milestone beyond M1. RUBRIC §7.3 excludes such a file from the G1 denominator <em>and</em>
/// requires it to pass §8: for each of those tags the compat report must carry a
/// <c>features[]</c> entry with a status of <c>approximated</c>, <c>unsupported</c> or
/// <c>skipped</c> — never <c>rendered</c> and never absent. The files exist to be that test's
/// population, so they are authored around the construct rather than around a rendering.</para>
/// <para>Fourteen carry exactly one such tag and three carry several, so the denominator rule (any
/// non-M1 tag excludes) and the per-tag report check (every tag in the set, not just the first) are
/// both exercised.</para>
/// </remarks>
internal static partial class CorpusBatchPlans
{
    private static CorpusWorkbookPlan FlagPlan(string title, string fontName) => title switch
    {
        "flag-macros-only" => Macros(fontName, dataValidation: false, externalLink: false, pivotCache: false),
        "flag-tables-only" => Tables(fontName, withHyperlink: false, withGradient: false, withJustify: false),
        "flag-gradient-only" => Gradient(fontName),
        "flag-data-validation-only" => DataValidation(fontName),
        "flag-comments-only" => Comments(fontName),
        "flag-ole-object-only" => OleObject(fontName),
        "flag-pivot-cache-only" => PivotCache(fontName),
        "flag-chart-pie-only" => Charted(fontName, PieChart(), image: false),
        "flag-chart-column-only" => Charted(fontName, BarChart(), image: false),
        "flag-image-bmp-only" => Charted(fontName, null, image: true),
        "flag-hyperlinks-only" => Hyperlinks(fontName),
        "flag-halign-justify-only" => Justify(fontName),
        "flag-bw-draft-only" => BlackAndWhiteDraft(fontName),
        "flag-phonetic-only" => Phonetic(fontName),
        "flag-mixed-charts-image" => Charted(fontName, LineChart(), image: true),
        "flag-mixed-out-parts" => Macros(fontName, dataValidation: true, externalLink: true, pivotCache: true),
        "flag-mixed-m4-surface" => Tables(fontName, withHyperlink: true, withGradient: true, withJustify: true),
        _ => throw new ArgumentOutOfRangeException(nameof(title), title, "No plan carries that title."),
    };

    /// <summary>A three-row grid every flagging workbook carries, so none of them is empty.</summary>
    /// <param name="styles">The style table, for the header format.</param>
    /// <returns>The <c>row</c> elements.</returns>
    private static string FlagGrid(CorpusStyles styles)
    {
        int header = styles.CellFormat(
            @"numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0"" applyAlignment=""1""",
            @"<alignment horizontal=""center""/>");
        return string.Concat(
            Row(1, Str("A1", header, "region"), Str("B1", header, "revenue")),
            Row(2, Str("A2", 0, "North"), Num("B2", 0, "1200")),
            Row(3, Str("A3", 0, "South"), Num("B3", 0, "980")),
            Row(4, Str("A4", 0, "East"), Num("B4", 0, "1540")));
    }

    // ------------------------------------------------------------ OUT ------

    private static CorpusWorkbookPlan Macros(string fontName, bool dataValidation, bool externalLink, bool pivotCache)
    {
        var styles = CorpusStyles.Default(fontName);
        string data = FlagGrid(styles);

        string after = (dataValidation ? ValidationBlock() : string.Empty)
            + PrintBlock("portrait", null);

        var extraRels = new List<CorpusRel>
        {
            new("x", Opc.MicrosoftRelPrefix + "2006/relationships/vbaProject", "vbaProject.bin"),
        };
        var parts = new List<CorpusPart>
        {
            new("xl/vbaProject.bin", Opc.VbaProjectType, VbaProject()),
        };
        var extras = new StringBuilder();

        // The assembler numbers extra workbook relationships BY POSITION, so the id an element has
        // to name is a function of which optional parts came before it — not a literal. Captured as
        // each one is added, the way Tables() below captures rId2 under the same `if` that emits the
        // hyperlink using it. Written as literals, `pivotCache: true` without `externalLink` would
        // land the relationship at index 1 and name index 2, leaving an r:id resolving to nothing.
        int externalLinkIndex = -1;
        int pivotCacheIndex = -1;

        if (externalLink)
        {
            extraRels.Add(new CorpusRel("x", Opc.Rel("externalLink"), "externalLinks/externalLink1.xml"));
            externalLinkIndex = extraRels.Count - 1;
            parts.Add(CorpusPackage.Xml(
                "xl/externalLinks/externalLink1.xml",
                Opc.ExternalLinkType,
                ExternalLink()));
            parts.Add(CorpusPackage.Rels(
                "xl/externalLinks/_rels/externalLink1.xml.rels",
                [
                    new CorpusRel(
                        "rId1",
                        Opc.Rel("externalLinkPath"),
                        "https://rendlio.com/samples/prior-year.xlsx",
                        External: true),
                ]));
        }

        if (pivotCache)
        {
            extraRels.Add(new CorpusRel(
                "x",
                Opc.Rel("pivotCacheDefinition"),
                "pivotCache/pivotCacheDefinition1.xml"));
            pivotCacheIndex = extraRels.Count - 1;
            parts.Add(CorpusPackage.Xml(
                "xl/pivotCache/pivotCacheDefinition1.xml",
                Opc.PivotCacheType,
                PivotCacheDefinition()));
        }

        // CT_Workbook is a sequence: externalReferences, definedNames, calcPr, then pivotCaches.
        if (externalLink)
        {
            extras.Append(@"<externalReferences><externalReference r:id=""")
                .Append(CorpusWorkbookFactory.ExtraRelId(externalLinkIndex))
                .Append(@"""/></externalReferences>");
        }

        if (pivotCache)
        {
            extras.Append(@"<pivotCaches><pivotCache cacheId=""1"" r:id=""")
                .Append(CorpusWorkbookFactory.ExtraRelId(pivotCacheIndex))
                .Append(@"""/></pivotCaches>");
        }

        return new CorpusWorkbookPlan(
            [new CorpusSheetSpec("Sales", Cols(), data, after)],
            styles.Render(),
            WorkbookExtras: extras.ToString(),
            ExtraWorkbookRels: extraRels,
            ExtraParts: parts,
            MacroEnabled: true);
    }

    private static CorpusWorkbookPlan DataValidation(string fontName)
    {
        var styles = CorpusStyles.Default(fontName);
        return new CorpusWorkbookPlan(
            [
                new CorpusSheetSpec(
                    "Entry",
                    Cols(),
                    FlagGrid(styles),
                    ValidationBlock() + PrintBlock("portrait", null)),
            ],
            styles.Render());
    }

    private static string ValidationBlock() =>
        @"<dataValidations count=""2""><dataValidation type=""list"" allowBlank=""1"" showInputMessage=""1"" showErrorMessage=""1"" sqref=""A2:A4""><formula1>&quot;North,South,East,West&quot;</formula1></dataValidation><dataValidation type=""decimal"" operator=""greaterThan"" allowBlank=""1"" showErrorMessage=""1"" sqref=""B2:B4""><formula1>0</formula1></dataValidation></dataValidations>";

    private static CorpusWorkbookPlan PivotCache(string fontName)
    {
        var styles = CorpusStyles.Default(fontName);
        return new CorpusWorkbookPlan(
            [new CorpusSheetSpec("Source", Cols(), FlagGrid(styles), PrintBlock("portrait", null))],
            styles.Render(),
            WorkbookExtras: @"<pivotCaches><pivotCache cacheId=""1"" r:id="""
                + CorpusWorkbookFactory.ExtraRelId(0) + @"""/></pivotCaches>",
            ExtraWorkbookRels:
            [
                new CorpusRel("x", Opc.Rel("pivotCacheDefinition"), "pivotCache/pivotCacheDefinition1.xml"),
            ],
            ExtraParts:
            [
                CorpusPackage.Xml(
                    "xl/pivotCache/pivotCacheDefinition1.xml",
                    Opc.PivotCacheType,
                    PivotCacheDefinition()),
            ]);
    }

    private static string PivotCacheDefinition() =>
        @"<pivotCacheDefinition xmlns=""" + Opc.Main + @""" xmlns:r=""" + Opc.RelPrefix
            + @""" refreshOnLoad=""0"" refreshedVersion=""8"" createdVersion=""8"" recordCount=""3"">"
            + @"<cacheSource type=""worksheet""><worksheetSource ref=""A1:B4"" sheet=""Source""/></cacheSource>"
            + @"<cacheFields count=""2""><cacheField name=""region"" numFmtId=""0""><sharedItems count=""3""><s v=""North""/><s v=""South""/><s v=""East""/></sharedItems></cacheField>"
            + @"<cacheField name=""revenue"" numFmtId=""0""><sharedItems containsSemiMixedTypes=""0"" containsString=""0"" containsNumber=""1"" containsInteger=""1"" minValue=""980"" maxValue=""1540""/></cacheField></cacheFields>"
            + "</pivotCacheDefinition>";

    private static string ExternalLink() =>
        @"<externalLink xmlns=""" + Opc.Main + @"""><externalBook xmlns:r=""" + Opc.RelPrefix
            + @""" r:id=""rId1""><sheetNames><sheetName val=""Prior""/></sheetNames>"
            + @"<sheetDataSet><sheetData sheetId=""0""><row r=""1""><cell r=""A1""><v>1100</v></cell></row></sheetData></sheetDataSet>"
            + "</externalBook></externalLink>";

    // ------------------------------------------------------------- M4 ------

    private static CorpusWorkbookPlan Tables(string fontName, bool withHyperlink, bool withGradient, bool withJustify)
    {
        var styles = CorpusStyles.Default(fontName);
        string data = FlagGrid(styles);

        if (withGradient)
        {
            int gradient = styles.Fill(
                @"<gradientFill degree=""90""><stop position=""0""><color rgb=""FFDCE6F1""/></stop><stop position=""1""><color rgb=""FF95B3D7""/></stop></gradientFill>");
            int gradientFormat = styles.CellFormat(
                @"numFmtId=""0"" fontId=""0"" fillId=""" + gradient.ToString(CultureInfo.InvariantCulture)
                    + @""" borderId=""0"" xfId=""0"" applyFill=""1""");
            data += Row(5, Str("A5", gradientFormat, "West"), Num("B5", gradientFormat, "1310"));
        }

        if (withJustify)
        {
            int justified = styles.CellFormat(
                @"numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0"" applyAlignment=""1""",
                @"<alignment horizontal=""justify"" vertical=""distributed"" wrapText=""1""/>");
            data += Row(6, Str("A6", justified, "A paragraph long enough that justify has something to spread across the column."));
        }

        string after = (withHyperlink
                ? @"<hyperlinks><hyperlink ref=""A2"" r:id=""rId2"" display=""North region""/></hyperlinks>"
                : string.Empty)
            + PrintBlock("portrait", null)
            + @"<tableParts count=""1""><tablePart r:id=""rId1""/></tableParts>";

        var sheetRels = new List<CorpusRel>
        {
            new("rId1", Opc.Rel("table"), "../tables/table1.xml"),
        };
        if (withHyperlink)
        {
            sheetRels.Add(new CorpusRel(
                "rId2",
                Opc.Rel("hyperlink"),
                "https://rendlio.com/docs/regions",
                External: true));
        }

        return new CorpusWorkbookPlan(
            [new CorpusSheetSpec("Sales", Cols(), data, after, sheetRels)],
            styles.Render(),
            ExtraParts: [CorpusPackage.Xml("xl/tables/table1.xml", Opc.TableType, Table())]);
    }

    private static string Table() =>
        @"<table xmlns=""" + Opc.Main
            + @""" id=""1"" name=""Regions"" displayName=""Regions"" ref=""A1:B4"" totalsRowShown=""0"">"
            + @"<autoFilter ref=""A1:B4""/><tableColumns count=""2""><tableColumn id=""1"" name=""region""/><tableColumn id=""2"" name=""revenue""/></tableColumns>"
            + @"<tableStyleInfo name=""TableStyleMedium2"" showFirstColumn=""0"" showLastColumn=""0"" showRowStripes=""1"" showColumnStripes=""0""/>"
            + "</table>";

    private static CorpusWorkbookPlan Gradient(string fontName)
    {
        var styles = CorpusStyles.Default(fontName);
        string data = FlagGrid(styles);
        int linear = styles.Fill(
            @"<gradientFill degree=""45""><stop position=""0""><color rgb=""FFFFFFFF""/></stop><stop position=""1""><color rgb=""FF4F81BD""/></stop></gradientFill>");
        int path = styles.Fill(
            @"<gradientFill type=""path"" left=""0.5"" right=""0.5"" top=""0.5"" bottom=""0.5""><stop position=""0""><color rgb=""FFFFFF00""/></stop><stop position=""1""><color rgb=""FFFF0000""/></stop></gradientFill>");
        int linearFormat = styles.CellFormat(
            @"numFmtId=""0"" fontId=""0"" fillId=""" + linear.ToString(CultureInfo.InvariantCulture)
                + @""" borderId=""0"" xfId=""0"" applyFill=""1""");
        int pathFormat = styles.CellFormat(
            @"numFmtId=""0"" fontId=""0"" fillId=""" + path.ToString(CultureInfo.InvariantCulture)
                + @""" borderId=""0"" xfId=""0"" applyFill=""1""");
        data += Row(5, Str("A5", linearFormat, "linear"), Str("B5", pathFormat, "path"));

        return new CorpusWorkbookPlan(
            [new CorpusSheetSpec("Fills", Cols(), data, PrintBlock("portrait", null))],
            styles.Render());
    }

    private static CorpusWorkbookPlan Hyperlinks(string fontName)
    {
        var styles = CorpusStyles.Default(fontName);
        return new CorpusWorkbookPlan(
            [
                new CorpusSheetSpec(
                    "Links",
                    Cols(),
                    FlagGrid(styles),
                    @"<hyperlinks><hyperlink ref=""A2"" r:id=""rId1"" display=""North region""/><hyperlink ref=""A3"" location=""Links!A1"" display=""back to top""/></hyperlinks>"
                        + PrintBlock("portrait", null),
                    [
                        new CorpusRel(
                            "rId1",
                            Opc.Rel("hyperlink"),
                            "https://rendlio.com/docs/regions",
                            External: true),
                    ]),
            ],
            styles.Render());
    }

    private static CorpusWorkbookPlan Justify(string fontName)
    {
        var styles = CorpusStyles.Default(fontName);
        string data = FlagGrid(styles);
        int horizontal = styles.CellFormat(
            @"numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0"" applyAlignment=""1""",
            @"<alignment horizontal=""justify"" wrapText=""1""/>");
        int vertical = styles.CellFormat(
            @"numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0"" applyAlignment=""1""",
            @"<alignment horizontal=""distributed"" vertical=""justify"" wrapText=""1""/>");
        data += Row(
            5,
            Str("A5", horizontal, "A paragraph long enough that justify has something to spread across the column."),
            Str("B5", vertical, "And a second one, distributed horizontally and justified down the cell."));

        return new CorpusWorkbookPlan(
            [new CorpusSheetSpec("Prose", Cols(), data, PrintBlock("portrait", null))],
            styles.Render());
    }

    private static CorpusWorkbookPlan OleObject(string fontName)
    {
        var styles = CorpusStyles.Default(fontName);
        return new CorpusWorkbookPlan(
            [
                new CorpusSheetSpec(
                    "Embedded",
                    Cols(),
                    FlagGrid(styles),
                    PrintBlock("portrait", null)
                        + @"<oleObjects><oleObject progId=""Package"" shapeId=""1025"" r:id=""rId1""/></oleObjects>",
                    [new CorpusRel("rId1", Opc.Rel("oleObject"), "../embeddings/oleObject1.bin")]),
            ],
            styles.Render(),
            ExtraParts:
            [
                new CorpusPart(
                    "xl/embeddings/oleObject1.bin",
                    "application/vnd.openxmlformats-officedocument.oleObject",
                    CompoundFile()),
            ]);
    }

    // ------------------------------------------------------------- M5/M6 ---

    private static CorpusWorkbookPlan BlackAndWhiteDraft(string fontName)
    {
        var styles = CorpusStyles.Default(fontName);
        return new CorpusWorkbookPlan(
            [
                new CorpusSheetSpec(
                    "Draft",
                    Cols(),
                    FlagGrid(styles),
                    @"<printOptions horizontalCentered=""1""/><pageMargins left=""0.7"" right=""0.7"" top=""0.75"" bottom=""0.75"" header=""0.3"" footer=""0.3""/><pageSetup paperSize=""9"" orientation=""portrait"" blackAndWhite=""1"" draft=""1""/>"),
            ],
            styles.Render());
    }

    private static CorpusWorkbookPlan Phonetic(string fontName)
    {
        var styles = CorpusStyles.Default(fontName);
        int header = styles.CellFormat(
            @"numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0"" applyAlignment=""1""",
            @"<alignment horizontal=""center""/>");
        // A furigana workbook says the same thing in three places, and Excel writes all three: the
        // guide text itself in the shared string's rPh, the sheet's phoneticPr settings, and ph="1"
        // on each cell that displays it. Writing only the first would produce a file that carries
        // guide text no reader is asked to show — which is not what a real workbook looks like, and
        // would make the honest-flagging verdict a fact about the file rather than about the engine.
        string data = string.Concat(
            Row(1, Str("A1", header, "都市"), Str("B1", header, "revenue")),
            "<row r=\"2\"><c r=\"A2\" s=\"0\" t=\"s\" ph=\"1\"><v>0</v></c>" + Num("B2", 0, "1200") + "</row>",
            "<row r=\"3\"><c r=\"A3\" s=\"0\" t=\"s\" ph=\"1\"><v>1</v></c>" + Num("B3", 0, "980") + "</row>");

        return new CorpusWorkbookPlan(
            [
                new CorpusSheetSpec(
                    "Cities",
                    Cols(),
                    data,
                    @"<phoneticPr fontId=""0"" type=""Hiragana""/>" + PrintBlock("portrait", null)),
            ],
            styles.Render(),
            SharedStrings:
            [
                @"<si><t>東京</t><rPh sb=""0"" eb=""2""><t>トウキョウ</t></rPh><phoneticPr fontId=""0"" type=""Hiragana""/></si>",
                @"<si><t>大阪</t><rPh sb=""0"" eb=""2""><t>オオサカ</t></rPh><phoneticPr fontId=""0"" type=""Hiragana""/></si>",
            ]);
    }

    private static CorpusWorkbookPlan Comments(string fontName)
    {
        var styles = CorpusStyles.Default(fontName);
        return new CorpusWorkbookPlan(
            [
                new CorpusSheetSpec(
                    "Reviewed",
                    Cols(),
                    FlagGrid(styles),
                    PrintBlock("portrait", null),
                    [new CorpusRel("rId1", Opc.Rel("comments"), "../comments1.xml")]),
            ],
            styles.Render(),
            ExtraParts: [CorpusPackage.Xml("xl/comments1.xml", Opc.CommentsType, CommentsPart())]);
    }

    private static string CommentsPart() =>
        @"<comments xmlns=""" + Opc.Main + @"""><authors><author>Rendlio Sheets corpus</author></authors>"
            + @"<commentList><comment ref=""B2"" authorId=""0""><text><r><rPr><sz val=""9""/><rFont val=""Tahoma""/></rPr><t>Checked against the ledger.</t></r></text></comment></commentList>"
            + "</comments>";

    // ------------------------------------------------------- charts, images -

    private static CorpusWorkbookPlan Charted(string fontName, string? chartBody, bool image)
    {
        var styles = CorpusStyles.Default(fontName);
        var parts = new List<CorpusPart>();
        var drawingRels = new List<CorpusRel>();
        var anchors = new StringBuilder();
        var defaults = new List<(string Extension, string ContentType)>();

        if (chartBody is not null)
        {
            drawingRels.Add(new CorpusRel("rId1", Opc.Rel("chart"), "../charts/chart1.xml"));
            parts.Add(CorpusPackage.Xml("xl/charts/chart1.xml", Opc.ChartType, chartBody));
            anchors.Append(GraphicFrame("rId1"));
        }

        if (image)
        {
            string id = chartBody is null ? "rId1" : "rId2";
            drawingRels.Add(new CorpusRel(id, Opc.Rel("image"), "../media/image1.bmp"));
            parts.Add(new CorpusPart("xl/media/image1.bmp", null, CorpusImages.Bmp()));
            defaults.Add(("bmp", "image/bmp"));
            anchors.Append(Picture(id));
        }

        parts.Add(CorpusPackage.Xml(
            "xl/drawings/drawing1.xml",
            Opc.DrawingType,
            @"<xdr:wsDr xmlns:xdr=""" + Opc.SpreadsheetDrawing + @""" xmlns:a=""" + Opc.Drawing
                + @""" xmlns:r=""" + Opc.RelPrefix + @""">" + anchors + "</xdr:wsDr>"));
        parts.Add(CorpusPackage.Rels("xl/drawings/_rels/drawing1.xml.rels", drawingRels));

        return new CorpusWorkbookPlan(
            [
                new CorpusSheetSpec(
                    "Sales",
                    Cols(),
                    FlagGrid(styles),
                    PrintBlock("landscape", null) + @"<drawing r:id=""rId1""/>",
                    [new CorpusRel("rId1", Opc.Rel("drawing"), "../drawings/drawing1.xml")]),
            ],
            styles.Render(),
            ExtraParts: parts,
            Defaults: defaults);
    }

    private static string GraphicFrame(string relationshipId) =>
        Anchor(
            3,
            1,
            11,
            16,
            @"<xdr:graphicFrame macro=""""><xdr:nvGraphicFramePr><xdr:cNvPr id=""2"" name=""Chart 1""/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>"
                + @"<xdr:xfrm><a:off x=""0"" y=""0""/><a:ext cx=""0"" cy=""0""/></xdr:xfrm>"
                + @"<a:graphic><a:graphicData uri=""" + Opc.Chart + @"""><c:chart xmlns:c=""" + Opc.Chart
                + @""" xmlns:r=""" + Opc.RelPrefix + @""" r:id=""" + relationshipId
                + @"""/></a:graphicData></a:graphic></xdr:graphicFrame>");

    private static string Picture(string relationshipId) =>
        Anchor(
            0,
            6,
            2,
            10,
            @"<xdr:pic><xdr:nvPicPr><xdr:cNvPr id=""3"" name=""Picture 2""/><xdr:cNvPicPr><a:picLocks noChangeAspect=""1""/></xdr:cNvPicPr></xdr:nvPicPr>"
                + @"<xdr:blipFill><a:blip r:embed=""" + relationshipId
                + @"""/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill>"
                + @"<xdr:spPr><a:xfrm><a:off x=""0"" y=""0""/><a:ext cx=""914400"" cy=""914400""/></a:xfrm><a:prstGeom prst=""rect""><a:avLst/></a:prstGeom></xdr:spPr></xdr:pic>");

    private static string Anchor(int fromColumn, int fromRow, int toColumn, int toRow, string body) =>
        "<xdr:twoCellAnchor>"
            + Marker("from", fromColumn, fromRow)
            + Marker("to", toColumn, toRow)
            + body
            + "<xdr:clientData/></xdr:twoCellAnchor>";

    private static string Marker(string element, int column, int row) =>
        "<xdr:" + element + "><xdr:col>" + column.ToString(CultureInfo.InvariantCulture)
            + "</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>"
            + row.ToString(CultureInfo.InvariantCulture)
            + "</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:" + element + ">";

    /// <summary>
    /// A pie chart with its title and its legend deleted, so the workbook's whole non-M1 surface is
    /// the one feature the entry is for.
    /// </summary>
    /// <returns>The chart part's XML.</returns>
    /// <remarks>
    /// The deletions are stated rather than omitted — <c>autoTitleDeleted val="1"</c> is how a
    /// chart says it has no title, and a pie chart has no axes to begin with. A chart carrying a
    /// title and a legend would carry <c>F-CHT-title</c> and <c>F-CHT-legend</c> with them, and the
    /// point of this entry is a file whose O(f) of RUBRIC §8 has exactly one member.
    /// </remarks>
    private static string PieChart() =>
        ChartSpace(
            title: null,
            @"<c:pieChart><c:varyColors val=""1""/><c:ser><c:idx val=""0""/><c:order val=""0""/>"
                + Series()
                + "</c:ser></c:pieChart>",
            axes: false,
            legend: false,
            richAxes: false);

    /// <summary>A clustered column chart with bare axes — no gridlines, no axis number format.</summary>
    /// <returns>The chart part's XML.</returns>
    private static string BarChart() =>
        ChartSpace(
            title: null,
            @"<c:barChart><c:barDir val=""col""/><c:grouping val=""clustered""/><c:varyColors val=""0""/>"
                + @"<c:ser><c:idx val=""0""/><c:order val=""0""/>" + Series() + "</c:ser>"
                + @"<c:gapWidth val=""150""/><c:axId val=""111111111""/><c:axId val=""222222222""/></c:barChart>",
            axes: true,
            legend: false,
            richAxes: false);

    /// <summary>A line chart with markers, a title, a legend, gridlines and an axis number format.</summary>
    /// <returns>The chart part's XML.</returns>
    private static string LineChart() =>
        ChartSpace(
            "Revenue trend",
            @"<c:lineChart><c:grouping val=""standard""/><c:varyColors val=""0""/>"
                + @"<c:ser><c:idx val=""0""/><c:order val=""0""/>"
                + @"<c:marker><c:symbol val=""circle""/><c:size val=""5""/></c:marker>"
                + Series() + "</c:ser>"
                + @"<c:marker val=""1""/><c:axId val=""111111111""/><c:axId val=""222222222""/></c:lineChart>",
            axes: true,
            legend: true,
            richAxes: true);

    private static string Series() =>
        @"<c:tx><c:strRef><c:f>Sales!$B$1</c:f><c:strCache><c:ptCount val=""1""/><c:pt idx=""0""><c:v>revenue</c:v></c:pt></c:strCache></c:strRef></c:tx>"
            + @"<c:cat><c:strRef><c:f>Sales!$A$2:$A$4</c:f><c:strCache><c:ptCount val=""3""/><c:pt idx=""0""><c:v>North</c:v></c:pt><c:pt idx=""1""><c:v>South</c:v></c:pt><c:pt idx=""2""><c:v>East</c:v></c:pt></c:strCache></c:strRef></c:cat>"
            + @"<c:val><c:numRef><c:f>Sales!$B$2:$B$4</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val=""3""/><c:pt idx=""0""><c:v>1200</c:v></c:pt><c:pt idx=""1""><c:v>980</c:v></c:pt><c:pt idx=""2""><c:v>1540</c:v></c:pt></c:numCache></c:numRef></c:val>";

    private static string ChartSpace(string? title, string plot, bool axes, bool legend, bool richAxes)
    {
        string valueAxis = @"<c:valAx><c:axId val=""222222222""/><c:scaling><c:orientation val=""minMax""/></c:scaling><c:delete val=""0""/><c:axPos val=""l""/>"
            + (richAxes ? @"<c:majorGridlines/><c:numFmt formatCode=""#,##0"" sourceLinked=""0""/>" : string.Empty)
            + @"<c:crossAx val=""111111111""/></c:valAx>";
        string axisXml = axes
            ? @"<c:catAx><c:axId val=""111111111""/><c:scaling><c:orientation val=""minMax""/></c:scaling><c:delete val=""0""/><c:axPos val=""b""/><c:crossAx val=""222222222""/></c:catAx>"
                + valueAxis
            : string.Empty;

        string titleXml = title is null
            ? @"<c:autoTitleDeleted val=""1""/>"
            : @"<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>"
                + CorpusPackage.Escape(title)
                + @"</a:t></a:r></a:p></c:rich></c:tx><c:overlay val=""0""/></c:title><c:autoTitleDeleted val=""0""/>";

        return @"<c:chartSpace xmlns:c=""" + Opc.Chart + @""" xmlns:a=""" + Opc.Drawing
            + @""" xmlns:r=""" + Opc.RelPrefix + @"""><c:chart>"
            + titleXml
            + "<c:plotArea><c:layout/>" + plot + axisXml + "</c:plotArea>"
            + (legend ? @"<c:legend><c:legendPos val=""r""/><c:overlay val=""0""/></c:legend>" : string.Empty)
            + @"<c:plotVisOnly val=""1""/><c:dispBlanksAs val=""gap""/>"
            + "</c:chart></c:chartSpace>";
    }

    // ---------------------------------------------------------- binaries ----

    /// <summary>
    /// A structurally valid, empty MS-CFB compound file: header, one FAT sector, one directory
    /// sector holding a root storage and three unallocated entries.
    /// </summary>
    /// <returns>The 1 536 bytes.</returns>
    /// <remarks>
    /// It is what the OLE-object entry embeds and what the macro-enabled entries carry as
    /// <c>vbaProject.bin</c>. Both parts are <em>detect-only</em> for this engine (FS-01 §2.2), so
    /// nothing here is ever opened by the code under test — what the workbook says is that the part
    /// is present and what kind of container it is, which is exactly the construct
    /// <c>F-PARSE-macros</c> and <c>F-PARSE-embedded-objects</c> name. Borrowing a real VBA project
    /// from somewhere would make the file no longer ours to redistribute, and inventing bytes that
    /// merely looked like one would be worse.
    /// </remarks>
    private static byte[] CompoundFile()
    {
        const int sector = 512;
        const uint fatSect = 0xFFFFFFFD;
        const uint endOfChain = 0xFFFFFFFE;
        const uint freeSect = 0xFFFFFFFF;

        byte[] file = new byte[sector * 3];
        ReadOnlySpan<byte> signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
        signature.CopyTo(file);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(0x18), 0x003E);   // minor version
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(0x1A), 0x0003);   // major version 3
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(0x1C), 0xFFFE);   // little-endian
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(0x1E), 0x0009);   // 512-byte sectors
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(0x20), 0x0006);   // 64-byte mini sectors
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x2C), 1);        // one FAT sector
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x30), 1);        // directory at sector 1
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x38), 0x00001000);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x3C), endOfChain);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x44), endOfChain);

        // DIFAT: entry 0 names the one FAT sector; the other 108 are free.
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x4C), 0);
        for (int index = 1; index < 109; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x4C + (index * 4)), freeSect);
        }

        // Sector 0 is the FAT: it describes itself and the directory sector, and nothing else.
        for (int index = 0; index < sector / 4; index++)
        {
            uint value = index switch
            {
                0 => fatSect,
                1 => endOfChain,
                _ => freeSect,
            };
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(sector + (index * 4)), value);
        }

        int directory = sector * 2;
        byte[] name = Encoding.Unicode.GetBytes("Root Entry\0");
        name.CopyTo(file, directory);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(directory + 0x40), (ushort)name.Length);
        file[directory + 0x42] = 5;   // root storage
        file[directory + 0x43] = 1;   // black
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(directory + 0x44), freeSect);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(directory + 0x48), freeSect);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(directory + 0x4C), freeSect);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(directory + 0x74), endOfChain);

        for (int entry = 1; entry < 4; entry++)
        {
            int at = directory + (entry * 128);
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at + 0x44), freeSect);
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at + 0x48), freeSect);
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at + 0x4C), freeSect);
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at + 0x74), endOfChain);
        }

        return file;
    }

    private static byte[] VbaProject() => CompoundFile();
}
