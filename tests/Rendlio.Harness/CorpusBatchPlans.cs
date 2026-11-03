using System.Globalization;

namespace Rendlio.Harness;

/// <summary>
/// The workbook plans of the FS-13 §1.7 gap-closure and honest-flagging batch.
/// </summary>
/// <remarks>
/// <para>One method per entry, dispatched on the entry's title. Every construct written here is the
/// justification for a tag in <see cref="CorpusBatch"/>, and every tag names a marker that
/// <c>CorpusBatchTests</c> asserts is present in the bytes this file produces — so a construct
/// silently dropped from a plan reds a test rather than leaving a sidecar claiming something the
/// workbook no longer contains.</para>
/// <para>The XML is written out rather than generated from a model on purpose: these are inputs to
/// a fidelity harness, and the point of an input is that a reader can see exactly what it says.</para>
/// </remarks>
internal static partial class CorpusBatchPlans
{
    /// <summary>The default font of the batch's Calibri-era workbooks.</summary>
    internal const string Calibri = "Calibri";

    /// <summary>
    /// The default font of the batch's current-Excel workbooks.
    /// </summary>
    /// <remarks>
    /// Deliberately present, and deliberately not avoided. Aptos is the Excel 2024 default and has
    /// no OFL metric equivalent, so a workbook that names it exercises FS-06's metric-substitution
    /// path and its loud warning on the <c>ofl-only</c> profile — which is the product behaving
    /// correctly. A corpus authored around the hard case would measure a font mix nobody has.
    /// </remarks>
    internal const string Aptos = "Aptos Narrow";

    /// <summary>
    /// The entries whose default font is <see cref="Aptos"/> — a quarter of the batch, across both
    /// halves of it.
    /// </summary>
    /// <remarks>
    /// One list rather than a choice inside each plan, because <see cref="CorpusBatch"/> has to
    /// write the same font into the <c>F-TXT-resolution</c> and <c>F-TXT-metric-subst</c> markers.
    /// Two places choosing separately would eventually disagree, and the disagreement would surface
    /// as a marker that is not in the package rather than as the font decision it actually is.
    /// </remarks>
    internal static IReadOnlyList<string> AptosTitles { get; } =
    [
        "lay-gap-print-aptos",
        "num-gap-formats-de",
        "rec-gap-cache-multisheet",
        "txt-gap-runs-aptos",
        "flag-tables-only",
        "flag-chart-column-only",
        "flag-hyperlinks-only",
        "flag-bw-draft-only",
        "flag-mixed-m4-surface",
    ];

    /// <summary>The default font of the entry with that title.</summary>
    /// <param name="title">The entry's title.</param>
    /// <returns><see cref="Aptos"/> or <see cref="Calibri"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    internal static string FontFor(string title)
    {
        ArgumentNullException.ThrowIfNull(title);

        return AptosTitles.Contains(title, StringComparer.Ordinal) ? Aptos : Calibri;
    }

    /// <summary>Builds the plan for one entry title, or throws when the title is not the batch's.</summary>
    /// <param name="title">The entry's title.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">No plan carries that title.</exception>
    internal static CorpusWorkbookPlan Plan(string title)
    {
        ArgumentNullException.ThrowIfNull(title);

        string font = FontFor(title);
        return title switch
        {
            "cf-gap-rules-baseline" => CfBaseline(font),
            "cf-gap-rules-variants" => CfVariants(font),
            "cf-gap-rules-multisheet" => CfMultisheet(font),
            "lay-gap-print-baseline" => Lay(font, "blank", "portrait"),
            "lay-gap-print-variants" => Lay(font, "dash", "landscape"),
            "lay-gap-print-aptos" => Lay(font, "NA", "portrait"),
            "num-gap-formats-baseline" =>
                NumFormats(font, "[>=100]0.0\"h\";[<100]0.00\"l\"", "[h]:mm:ss", "#,##0,", "hh:mm:ss.000"),
            "num-gap-formats-variants" =>
                NumFormats(font, "[<0][Red]-0.00;[>=0]0.00", "[mm]:ss", "0.0,,\"M\"", "mm:ss.0"),
            "num-gap-formats-de" =>
                NumFormats(font, "[>=1000]#,##0.0;[<1000]#,##0.00", "[ss].0", "#,##0.0,\"k\"", "h:mm:ss.00"),
            // The future-function prefixes are not decoration. A dynamic-array function postdates
            // the frozen formula grammar, so a workbook writes it as `_xlfn.NAME` — and `SORT` and
            // `FILTER` are worksheet-only, so they take `_xlfn._xlws.` as well. Measured on the rig
            // machine's Excel (tools/oracle-probe/corpus-batch-open.ps1): written bare, `SEQUENCE`
            // and `UNIQUE` open but resolve to `#NAME?` and the spill collapses, and `SORT` makes
            // Excel refuse the workbook outright. Written prefixed, all three open and spill.
            "rec-gap-cache-baseline" => Rec(font, "_xlfn.SEQUENCE(3)", 1),
            "rec-gap-cache-variants" => Rec(font, "_xlfn.UNIQUE(A2:A4)", 1),
            "rec-gap-cache-multisheet" => Rec(font, "_xlfn._xlws.SORT(C2:C4)", 2),
            "txt-gap-runs-baseline" => Txt(font, "single"),
            "txt-gap-runs-variants" => Txt(font, "double"),
            "txt-gap-runs-aptos" => Txt(font, "singleAccounting"),
            _ => FlagPlan(title, font),
        };
    }

    // ---------------------------------------------------------------- CF ----

    /// <summary>
    /// FS-04's eight under-covered rule families at their first spelling: the two blank rules, the
    /// two error rules, <c>aboveAverage</c>, <c>duplicateValues</c>/<c>uniqueValues</c>,
    /// <c>top10</c> by rank, a three-icon set, two text operators and a <c>timePeriod</c>.
    /// </summary>
    /// <param name="fontName">The workbook's default font.</param>
    /// <returns>The plan.</returns>
    private static CorpusWorkbookPlan CfBaseline(string fontName)
    {
        var styles = CorpusStyles.Default(fontName);
        int dateFormat = styles.CellFormat(@"numFmtId=""14"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0"" applyNumberFormat=""1""");
        Dxfs(styles);

        string rules = string.Concat(
            Cf("A2:A9", string.Concat(
                CfRule(@"type=""containsBlanks"" dxfId=""0"" priority=""1""", "<formula>LEN(TRIM(A2))=0</formula>"),
                CfRule(@"type=""notContainsBlanks"" dxfId=""1"" priority=""2""", "<formula>LEN(TRIM(A2))&gt;0</formula>"),
                CfRule(@"type=""containsText"" dxfId=""2"" priority=""3"" operator=""containsText"" text=""ok""", "<formula>NOT(ISERROR(SEARCH(&quot;ok&quot;,A2)))</formula>"),
                CfRule(@"type=""beginsWith"" dxfId=""3"" priority=""4"" operator=""beginsWith"" text=""a""", "<formula>LEFT(A2,1)=&quot;a&quot;</formula>"))),
            Cf("B2:B9", string.Concat(
                CfRule(@"type=""containsErrors"" dxfId=""0"" priority=""5""", "<formula>ISERROR(B2)</formula>"),
                CfRule(@"type=""notContainsErrors"" dxfId=""1"" priority=""6""", "<formula>NOT(ISERROR(B2))</formula>"),
                CfRule(@"type=""aboveAverage"" dxfId=""2"" priority=""7""", string.Empty),
                CfRule(@"type=""duplicateValues"" dxfId=""3"" priority=""8""", string.Empty),
                CfRule(@"type=""uniqueValues"" dxfId=""0"" priority=""9""", string.Empty),
                CfRule(@"type=""top10"" dxfId=""1"" priority=""10"" rank=""3""", string.Empty),
                CfRule(@"type=""iconSet"" priority=""11""", IconSet("3TrafficLights1", "0", "33", "67")))),
            Cf("C2:C9", CfRule(
                @"type=""timePeriod"" dxfId=""2"" priority=""12"" timePeriod=""today""",
                "<formula>FLOOR(C2,1)=TODAY()</formula>")));

        return new CorpusWorkbookPlan(
            [new CorpusSheetSpec("Ledger", Cols(), CfGrid(dateFormat), rules + PrintBlock("portrait", null))],
            styles.Render());
    }

    /// <summary>
    /// The same eight families at their other spelling — <c>aboveAverage="0"</c> with
    /// <c>stdDev</c>, <c>top10</c> by percent from the bottom, a four-icon set, <c>endsWith</c>,
    /// <c>notContainsText</c> and a different <c>timePeriod</c> — with <c>stopIfTrue</c> in play.
    /// </summary>
    /// <param name="fontName">The workbook's default font.</param>
    /// <returns>The plan.</returns>
    private static CorpusWorkbookPlan CfVariants(string fontName)
    {
        var styles = CorpusStyles.Default(fontName);
        int dateFormat = styles.CellFormat(@"numFmtId=""14"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0"" applyNumberFormat=""1""");
        Dxfs(styles);

        string rules = string.Concat(
            Cf("A2:A9", string.Concat(
                CfRule(@"type=""containsBlanks"" dxfId=""3"" priority=""1"" stopIfTrue=""1""", "<formula>LEN(TRIM(A2))=0</formula>"),
                CfRule(@"type=""notContainsBlanks"" dxfId=""2"" priority=""2""", "<formula>LEN(TRIM(A2))&gt;0</formula>"),
                CfRule(@"type=""notContainsText"" dxfId=""1"" priority=""3"" operator=""notContains"" text=""ok""", "<formula>ISERROR(SEARCH(&quot;ok&quot;,A2))</formula>"),
                CfRule(@"type=""endsWith"" dxfId=""0"" priority=""4"" operator=""endsWith"" text=""z""", "<formula>RIGHT(A2,1)=&quot;z&quot;</formula>"))),
            Cf("B2:B9", string.Concat(
                CfRule(@"type=""containsErrors"" dxfId=""3"" priority=""5"" stopIfTrue=""1""", "<formula>ISERROR(B2)</formula>"),
                CfRule(@"type=""notContainsErrors"" dxfId=""2"" priority=""6""", "<formula>NOT(ISERROR(B2))</formula>"),
                CfRule(@"type=""aboveAverage"" dxfId=""1"" priority=""7"" aboveAverage=""0"" stdDev=""1""", string.Empty),
                CfRule(@"type=""uniqueValues"" dxfId=""0"" priority=""8""", string.Empty),
                CfRule(@"type=""duplicateValues"" dxfId=""1"" priority=""9""", string.Empty),
                CfRule(@"type=""top10"" dxfId=""2"" priority=""10"" rank=""25"" percent=""1"" bottom=""1""", string.Empty),
                CfRule(@"type=""iconSet"" priority=""11""", IconSet("4Arrows", "0", "25", "50", "75")))),
            Cf("C2:C9", CfRule(
                @"type=""timePeriod"" dxfId=""3"" priority=""12"" timePeriod=""lastMonth""",
                "<formula>AND(MONTH(C2)=MONTH(EDATE(TODAY(),0-1)),YEAR(C2)=YEAR(EDATE(TODAY(),0-1)))</formula>")));

        return new CorpusWorkbookPlan(
            [new CorpusSheetSpec("Ledger", Cols(), CfGrid(dateFormat), rules + PrintBlock("landscape", null))],
            styles.Render());
    }

    /// <summary>
    /// The families spread across three sheets, with <c>equalAverage</c>, a five-icon set, a colour
    /// scale and a data bar beside them — the shape a real workbook has, where the rules are split
    /// by what they are about.
    /// </summary>
    /// <param name="fontName">The workbook's default font.</param>
    /// <returns>The plan.</returns>
    private static CorpusWorkbookPlan CfMultisheet(string fontName)
    {
        var styles = CorpusStyles.Default(fontName);
        int dateFormat = styles.CellFormat(@"numFmtId=""14"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0"" applyNumberFormat=""1""");
        Dxfs(styles);

        string textRules = Cf("A2:A9", string.Concat(
            CfRule(@"type=""containsBlanks"" dxfId=""0"" priority=""1""", "<formula>LEN(TRIM(A2))=0</formula>"),
            CfRule(@"type=""notContainsBlanks"" dxfId=""1"" priority=""2""", "<formula>LEN(TRIM(A2))&gt;0</formula>"),
            CfRule(@"type=""containsText"" dxfId=""2"" priority=""3"" operator=""containsText"" text=""ok""", "<formula>NOT(ISERROR(SEARCH(&quot;ok&quot;,A2)))</formula>")));

        string numberRules = string.Concat(
            Cf("B2:B9", string.Concat(
                CfRule(@"type=""containsErrors"" dxfId=""0"" priority=""1""", "<formula>ISERROR(B2)</formula>"),
                CfRule(@"type=""notContainsErrors"" dxfId=""1"" priority=""2""", "<formula>NOT(ISERROR(B2))</formula>"),
                CfRule(@"type=""aboveAverage"" dxfId=""2"" priority=""3"" equalAverage=""1""", string.Empty),
                CfRule(@"type=""duplicateValues"" dxfId=""3"" priority=""4""", string.Empty),
                CfRule(@"type=""uniqueValues"" dxfId=""0"" priority=""5""", string.Empty),
                CfRule(@"type=""top10"" dxfId=""1"" priority=""6"" rank=""2"" bottom=""1""", string.Empty),
                CfRule(@"type=""iconSet"" priority=""7""", IconSet("5Rating", "0", "20", "40", "60", "80")),
                CfRule(@"type=""cellIs"" dxfId=""2"" priority=""8"" operator=""greaterThan""", "<formula>100</formula>"))),
            Cf("B2:B9", string.Concat(
                CfRule(@"type=""colorScale"" priority=""9""", ColorScale()),
                CfRule(@"type=""dataBar"" priority=""10""", DataBar()))));

        string dateRules = Cf("C2:C9", string.Concat(
            CfRule(@"type=""timePeriod"" dxfId=""3"" priority=""1"" timePeriod=""yesterday""", "<formula>FLOOR(C2,1)=TODAY()-1</formula>"),
            CfRule(@"type=""timePeriod"" dxfId=""2"" priority=""2"" timePeriod=""last7Days""", "<formula>AND(TODAY()-FLOOR(C2,1)&lt;=6,FLOOR(C2,1)&lt;=TODAY())</formula>")));

        return new CorpusWorkbookPlan(
            [
                new CorpusSheetSpec("Text", Cols(), CfGrid(dateFormat), textRules + PrintBlock("portrait", null)),
                new CorpusSheetSpec("Numbers", Cols(), CfGrid(dateFormat), numberRules + PrintBlock("portrait", null)),
                new CorpusSheetSpec("Dates", Cols(), CfGrid(dateFormat), dateRules + PrintBlock("portrait", null)),
            ],
            styles.Render());
    }

    // --------------------------------------------------------------- LAY ----

    /// <summary>
    /// FS-03's under-covered print surface: <c>centerContinuous</c> and <c>fill</c> alignment, a
    /// stacked (rotation 255) column, <c>pageSetup/@errors</c>, a header/footer with both variant
    /// switches on, and a sheet background image.
    /// </summary>
    /// <param name="fontName">The workbook's default font.</param>
    /// <param name="errors">The <c>pageSetup/@errors</c> value — never the default, which says nothing.</param>
    /// <param name="orientation">Page orientation.</param>
    /// <returns>The plan.</returns>
    private static CorpusWorkbookPlan Lay(string fontName, string errors, string orientation)
    {
        var styles = CorpusStyles.Default(fontName);
        int centred = styles.CellFormat(
            @"numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0"" applyAlignment=""1""",
            @"<alignment horizontal=""centerContinuous""/>");
        int filled = styles.CellFormat(
            @"numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0"" applyAlignment=""1""",
            @"<alignment horizontal=""fill""/>");
        int stacked = styles.CellFormat(
            @"numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0"" applyAlignment=""1""",
            @"<alignment textRotation=""255"" vertical=""center""/>");

        string data = string.Concat(
            // centerContinuous centres across the run of cells that follow, and those cells have to
            // be genuinely empty for the run to extend — a cell holding an empty string ends it.
            Row(1, Str("A1", centred, "Quarterly summary"), Blank("B1", centred), Blank("C1", centred)),
            Row(2, Str("A2", filled, "-"), Str("B2", stacked, "North"), Num("C2", 0, "1200")),
            Row(3, Str("A3", filled, "="), Str("B3", stacked, "South"), Num("C3", 0, "980.5")),
            Row(4, Str("A4", 0, "Total"), Str("B4", stacked, "East"), Num("C4", 0, "2180.5")));

        string after = HeaderFooterBlock(orientation, errors) + @"<picture r:id=""rId1""/>";

        return new CorpusWorkbookPlan(
            [
                new CorpusSheetSpec(
                    "Print",
                    Cols(),
                    data,
                    after,
                    [new CorpusRel("rId1", Opc.Rel("image"), "../media/image1.png")]),
            ],
            styles.Render(),
            ExtraParts: [new CorpusPart("xl/media/image1.png", null, CorpusImages.Png())],
            Defaults: [("png", "image/png")]);
    }

    // --------------------------------------------------------------- NUM ----

    /// <summary>
    /// FS-02's four under-covered token families in one style table: a two-section conditional code,
    /// an elapsed-time code, a trailing-comma scaling code and a sub-second time code.
    /// </summary>
    /// <param name="fontName">The workbook's default font.</param>
    /// <param name="condition">A code whose sections carry bracketed comparison conditions.</param>
    /// <param name="elapsed">A code with a bracketed elapsed token.</param>
    /// <param name="scaling">A code with trailing-comma thousands scaling.</param>
    /// <param name="subSecond">A code with fractional seconds.</param>
    /// <returns>The plan.</returns>
    private static CorpusWorkbookPlan NumFormats(
        string fontName,
        string condition,
        string elapsed,
        string scaling,
        string subSecond)
    {
        var styles = CorpusStyles.Default(fontName);
        int conditionFormat = Numbered(styles, condition);
        int elapsedFormat = Numbered(styles, elapsed);
        int scalingFormat = Numbered(styles, scaling);
        int subSecondFormat = Numbered(styles, subSecond);
        int dateFormat = styles.CellFormat(@"numFmtId=""14"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0"" applyNumberFormat=""1""");

        string data = string.Concat(
            Row(1, Str("A1", 0, "condition"), Str("B1", 0, "elapsed"), Str("C1", 0, "scaled"), Str("D1", 0, "subsecond"), Str("E1", 0, "date")),
            Row(2, Num("A2", conditionFormat, "1234.5"), Num("B2", elapsedFormat, "1.51"), Num("C2", scalingFormat, "1234567"), Num("D2", subSecondFormat, "0.5432099"), Num("E2", dateFormat, "44927")),
            Row(3, Num("A3", conditionFormat, "42"), Num("B3", elapsedFormat, "0.041667"), Num("C3", scalingFormat, "98765"), Num("D3", subSecondFormat, "0.0006944"), Num("E3", dateFormat, "36526")),
            Row(4, Num("A4", conditionFormat, "-7.25"), Num("B4", elapsedFormat, "2.25"), Num("C4", scalingFormat, "2500000000"), Num("D4", subSecondFormat, "0.9999884"), Num("E4", dateFormat, "1")));

        return new CorpusWorkbookPlan(
            [new CorpusSheetSpec("Formats", Cols(), data, PrintBlock("portrait", null))],
            styles.Render());
    }

    private static int Numbered(CorpusStyles styles, string code)
    {
        int id = styles.NumberFormat(code);
        return styles.CellFormat(
            @"numFmtId=""" + id.ToString(CultureInfo.InvariantCulture)
                + @""" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0"" applyNumberFormat=""1""");
    }

    // --------------------------------------------------------------- REC ----

    /// <summary>
    /// FS-11's two under-covered cache cases together: a dynamic-array spill with cached results and
    /// the cell metadata that makes it one, and a formula cell carrying no cached value at all.
    /// </summary>
    /// <param name="fontName">The workbook's default font.</param>
    /// <param name="spill">The spilling function written into the array formula.</param>
    /// <param name="sheetCount">How many sheets carry the block.</param>
    /// <returns>The plan.</returns>
    private static CorpusWorkbookPlan Rec(string fontName, string spill, int sheetCount)
    {
        var styles = CorpusStyles.Default(fontName);

        string data = string.Concat(
            Row(1, Str("A1", 0, "key"), Str("B1", 0, "spill"), Str("C1", 0, "value"), Str("D1", 0, "shared"), Str("E1", 0, "uncached")),

            // cm="1" names the cell-metadata record in xl/metadata.xml; together with t="array" and
            // its ref, that is what makes this a dynamic-array spill rather than a legacy CSE array
            // formula. The two halves together are what FS-11's F-REC-dynamic-array-cached is about.
            Row(2,
                Str("A2", 0, "alpha"),
                @"<c r=""B2"" cm=""1""><f t=""array"" ref=""B2:B4"">" + CorpusPackage.Escape(spill) + "</f><v>1</v></c>",
                Num("C2", 0, "10"),
                @"<c r=""D2""><f t=""shared"" ref=""D2:D4"" si=""0"">C2*2</f><v>20</v></c>",
                @"<c r=""E2""><f>C2+C3</f></c>"),
            Row(3,
                Str("A3", 0, "beta"),
                @"<c r=""B3""><v>2</v></c>",
                Num("C3", 0, "20"),
                @"<c r=""D3""><f t=""shared"" si=""0""/><v>40</v></c>",
                @"<c r=""E3""><f>C3+C4</f></c>"),
            Row(4,
                Str("A4", 0, "gamma"),
                @"<c r=""B4""><v>3</v></c>",
                Num("C4", 0, "30"),
                @"<c r=""D4""><f t=""shared"" si=""0""/><v>60</v></c>",
                @"<c r=""E4""><f>SUM(C2:C4)</f></c>"));

        var sheets = new List<CorpusSheetSpec>();
        for (int index = 0; index < sheetCount; index++)
        {
            sheets.Add(new CorpusSheetSpec(
                index == 0 ? "Cached" : "Cached" + (index + 1).ToString(CultureInfo.InvariantCulture),
                Cols(),
                data,
                PrintBlock("portrait", null)));
        }

        return new CorpusWorkbookPlan(
            sheets,
            styles.Render(),
            ExtraWorkbookRels: [new CorpusRel("x", Opc.Rel("sheetMetadata"), "metadata.xml")],
            ExtraParts:
            [
                CorpusPackage.Xml(
                    "xl/metadata.xml",
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheetMetadata+xml",
                    Metadata()),
            ]);
    }

    private static string Metadata() =>
        @"<metadata xmlns=""" + Opc.Main
            + @""" xmlns:xda=""http://schemas.microsoft.com/office/spreadsheetml/2017/dynamicarray"">"
            + @"<metadataTypes count=""1""><metadataType name=""XLDAPR"" minSupportedVersion=""120000"" copy=""1"" pasteAll=""1"" pasteValues=""1"" merge=""1"" splitFirst=""1"" rowColShift=""1"" clearFormats=""1"" clearComments=""1"" assign=""1"" coerce=""1"" cellMeta=""1""/></metadataTypes>"
            + @"<futureMetadata name=""XLDAPR"" count=""1""><bk><extLst><ext uri=""{bdbb8cdc-fa1e-496e-a857-3c3f30c029c3}""><xda:dynamicArrayProperties fDynamic=""1"" fCollapsed=""0""/></ext></extLst></bk></futureMetadata>"
            + @"<cellMetadata count=""1""><bk><rc t=""1"" v=""0""/></bk></cellMetadata>"
            + "</metadata>";

    // --------------------------------------------------------------- TXT ----

    /// <summary>
    /// FS-06's two under-covered run properties: <c>strike</c> on a cell font and inside a rich run,
    /// and rotation 255 — the one rotation that stacks glyphs instead of turning them.
    /// </summary>
    /// <param name="fontName">The workbook's default font.</param>
    /// <param name="underline">The underline variant beside them.</param>
    /// <returns>The plan.</returns>
    private static CorpusWorkbookPlan Txt(string fontName, string underline)
    {
        var styles = CorpusStyles.Default(fontName);
        int struckFont = styles.Font(
            @"<strike/><sz val=""11""/><name val=""" + CorpusPackage.Escape(fontName) + @"""/>");
        int underlinedFont = styles.Font(
            @"<u val=""" + underline + @"""/><sz val=""11""/><name val="""
                + CorpusPackage.Escape(fontName) + @"""/>");
        int struck = styles.CellFormat(
            @"numFmtId=""0"" fontId=""" + struckFont.ToString(CultureInfo.InvariantCulture)
                + @""" fillId=""0"" borderId=""0"" xfId=""0"" applyFont=""1""");
        int underlined = styles.CellFormat(
            @"numFmtId=""0"" fontId=""" + underlinedFont.ToString(CultureInfo.InvariantCulture)
                + @""" fillId=""0"" borderId=""0"" xfId=""0"" applyFont=""1""");
        int stacked = styles.CellFormat(
            @"numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0"" applyAlignment=""1""",
            @"<alignment textRotation=""255"" horizontal=""center""/>");

        string data = string.Concat(
            Row(1, Str("A1", 0, "plain"), Str("B1", struck, "withdrawn"), Str("C1", underlined, "total"), Str("D1", stacked, "stacked")),
            Row(2, Shared("A2", 0, 0), Shared("B2", 0, 1), Str("C2", underlined, "42.00"), Str("D2", stacked, "column")),
            Row(3, Shared("A3", 0, 2), Str("B3", struck, "cancelled"), Str("C3", 0, "ok"), Str("D3", stacked, "label")));

        return new CorpusWorkbookPlan(
            [new CorpusSheetSpec("Runs", Cols(), data, PrintBlock("portrait", null))],
            styles.Render(),
            SharedStrings:
            [
                "invoice 2026-01",

                // The rich run carries <strike/> in its own <rPr>, which is the other half of FS-06's
                // strikethrough: a property of a run rather than of the cell's font.
                @"<si><r><t xml:space=""preserve"">line item </t></r><r><rPr><strike/><sz val=""11""/><color rgb=""FF9C0006""/></rPr><t>void</t></r></si>",
                "carried forward",
            ]);
    }

    // ------------------------------------------------------------ shared ----

    private static void Dxfs(CorpusStyles styles)
    {
        styles.Differential(@"<font><color rgb=""FF9C0006""/></font><fill><patternFill><bgColor rgb=""FFFFC7CE""/></patternFill></fill>");
        styles.Differential(@"<font><b/><color rgb=""FF006100""/></font><fill><patternFill><bgColor rgb=""FFC6EFCE""/></patternFill></fill>");
        styles.Differential(@"<font><i/></font><border><bottom style=""thin""><color rgb=""FF9C6500""/></bottom></border>");
        styles.Differential(@"<fill><patternFill><bgColor rgb=""FFFFEB9C""/></patternFill></fill>");
    }

    private static string CfGrid(int dateFormat) => string.Concat(
        Row(1, Str("A1", 0, "label"), Str("B1", 0, "amount"), Str("C1", 0, "when")),
        Row(2, Str("A2", 0, "ok alpha"), Num("B2", 0, "120"), Num("C2", dateFormat, "44927")),
        Row(3, Str("A3", 0, "alpha"), Num("B3", 0, "45"), Num("C3", dateFormat, "44928")),
        Row(4, Blank("A4", 0), Err("B4", 0, "#DIV/0!"), Num("C4", dateFormat, "44929")),
        Row(5, Str("A5", 0, "ok beta"), Num("B5", 0, "120"), Num("C5", dateFormat, "44930")),
        Row(6, Str("A6", 0, "gamma z"), Num("B6", 0, "7"), Num("C6", dateFormat, "44931")),
        Row(7, Blank("A7", 0), Err("B7", 0, "#N/A"), Num("C7", dateFormat, "44932")),
        Row(8, Str("A8", 0, "delta"), Num("B8", 0, "310"), Num("C8", dateFormat, "44933")),
        Row(9, Str("A9", 0, "ok epsilon"), Num("B9", 0, "88.25"), Num("C9", dateFormat, "44934")));

    private static string Cols() =>
        @"<sheetFormatPr defaultRowHeight=""15"" defaultColWidth=""9.140625""/><cols><col min=""1"" max=""1"" width=""18.5"" customWidth=""1""/><col min=""2"" max=""5"" width=""11.25"" customWidth=""1""/></cols>";

    private static string Cf(string range, string rules) =>
        @"<conditionalFormatting sqref=""" + range + @""">" + rules + "</conditionalFormatting>";

    private static string CfRule(string attributes, string body) =>
        body.Length == 0
            ? "<cfRule " + attributes + "/>"
            : "<cfRule " + attributes + ">" + body + "</cfRule>";

    private static string IconSet(string name, params string[] percents)
    {
        string values = string.Concat(percents.Select(static value =>
            @"<cfvo type=""percent"" val=""" + value + @"""/>"));
        return @"<iconSet iconSet=""" + name + @""">" + values + "</iconSet>";
    }

    private static string ColorScale() =>
        @"<colorScale><cfvo type=""min""/><cfvo type=""percentile"" val=""50""/><cfvo type=""max""/><color rgb=""FFF8696B""/><color rgb=""FFFFEB84""/><color rgb=""FF63BE7B""/></colorScale>";

    private static string DataBar() =>
        @"<dataBar><cfvo type=""min""/><cfvo type=""max""/><color rgb=""FF638EC6""/></dataBar>";

    /// <summary>
    /// The print block every sheet in the batch carries.
    /// </summary>
    /// <param name="orientation">Page orientation.</param>
    /// <param name="errors">
    /// The <c>pageSetup/@errors</c> value, or <see langword="null"/> to omit the attribute
    /// altogether. Only the LAY entries pass one, and never <c>displayed</c>: that is the schema's
    /// own default, so a file carrying it states nothing and would not be honest evidence for
    /// <c>F-LAY-print-errors</c>.
    /// </param>
    /// <returns>The XML.</returns>
    private static string PrintBlock(string orientation, string? errors) =>
        @"<printOptions horizontalCentered=""1""/><pageMargins left=""0.7"" right=""0.7"" top=""0.75"" bottom=""0.75"" header=""0.3"" footer=""0.3""/><pageSetup paperSize=""9"" orientation="""
            + orientation + (errors is null ? string.Empty : @""" errors=""" + errors) + @"""/>";

    private static string HeaderFooterBlock(string orientation, string errors) =>
        PrintBlock(orientation, errors)
            + @"<headerFooter differentOddEven=""1"" differentFirst=""1""><oddHeader>&amp;LOdd&amp;CQuarterly&amp;RPage &amp;P</oddHeader><oddFooter>&amp;Lodd foot</oddFooter><evenHeader>&amp;LEven&amp;CQuarterly</evenHeader><evenFooter>&amp;Leven foot</evenFooter><firstHeader>&amp;CFirst page</firstHeader><firstFooter>&amp;Lfirst foot</firstFooter></headerFooter>";

    private static string Row(int number, params string[] cells) =>
        @"<row r=""" + number.ToString(CultureInfo.InvariantCulture) + @""">"
            + string.Concat(cells) + "</row>";

    private static string Num(string reference, int style, string value) =>
        Cell(reference, style, null) + "<v>" + value + "</v></c>";

    private static string Str(string reference, int style, string text) =>
        Cell(reference, style, "inlineStr")
            + @"<is><t xml:space=""preserve"">" + CorpusPackage.Escape(text) + "</t></is></c>";

    private static string Shared(string reference, int style, int index) =>
        Cell(reference, style, "s") + "<v>" + index.ToString(CultureInfo.InvariantCulture) + "</v></c>";

    private static string Err(string reference, int style, string literal) =>
        Cell(reference, style, "e") + "<v>" + CorpusPackage.Escape(literal) + "</v></c>";

    private static string Blank(string reference, int style) =>
        Cell(reference, style, null) + "</c>";

    private static string Cell(string reference, int style, string? type) =>
        @"<c r=""" + reference + @""" s=""" + style.ToString(CultureInfo.InvariantCulture) + @""""
            + (type is null ? string.Empty : @" t=""" + type + @"""") + ">";
}
