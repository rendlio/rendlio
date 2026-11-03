using System.Globalization;
using System.Text;

namespace Rendlio.Harness;

/// <summary>One sheet of a synthetic corpus workbook.</summary>
/// <param name="Name">The name written into <c>workbook.xml</c>'s <c>sheets</c> list.</param>
/// <param name="BeforeData">
/// Raw XML between <c>&lt;worksheet&gt;</c> and <c>&lt;sheetData&gt;</c> — <c>sheetPr</c>,
/// <c>dimension</c>, <c>sheetViews</c>, <c>sheetFormatPr</c>, <c>cols</c>. CT_Worksheet is a
/// sequence, so the caller owns the order rather than this type guessing it.
/// </param>
/// <param name="Data">The <c>row</c> elements.</param>
/// <param name="AfterData">
/// Raw XML after <c>&lt;/sheetData&gt;</c> — <c>mergeCells</c>, <c>conditionalFormatting</c>,
/// <c>dataValidations</c>, <c>hyperlinks</c>, <c>pageMargins</c>, <c>pageSetup</c>,
/// <c>headerFooter</c>, <c>drawing</c>, <c>picture</c>, <c>tableParts</c>, in that order.
/// </param>
/// <param name="Relationships">This sheet's own <c>.rels</c>, empty when it needs none.</param>
internal sealed record CorpusSheetSpec(
    string Name,
    string BeforeData,
    string Data,
    string AfterData,
    IReadOnlyList<CorpusRel>? Relationships = null);

/// <summary>Everything one synthetic corpus workbook is assembled from.</summary>
/// <param name="Sheets">Its sheets, in workbook order; at least one.</param>
/// <param name="Styles">The <c>styleSheet</c> element's inner XML.</param>
/// <param name="SharedStrings">
/// The shared-string table, or empty for a workbook that carries none. Entries are written as
/// <c>&lt;si&gt;&lt;t&gt;…&lt;/t&gt;&lt;/si&gt;</c>; a rich-run string is written as raw XML by
/// starting the entry with <c>&lt;</c>.
/// </param>
/// <param name="WorkbookExtras">
/// Raw XML after <c>&lt;/sheets&gt;</c> in <c>workbook.xml</c> — <c>externalReferences</c>,
/// <c>definedNames</c>, <c>calcPr</c>, in that order.
/// </param>
/// <param name="ExtraWorkbookRels">
/// Relationships from the workbook part beyond its sheets, styles and shared strings. Their ids are
/// assigned by the assembler and handed back through <paramref name="WorkbookExtras"/>'s author
/// having used <see cref="CorpusWorkbookFactory.ExtraRelId"/>.
/// </param>
/// <param name="ExtraParts">Parts beyond the six the assembler writes itself.</param>
/// <param name="Defaults">Extension defaults for binary parts, e.g. <c>png</c>.</param>
/// <param name="MacroEnabled">
/// Whether the workbook part takes the macro-enabled content type. FS-13 §1.2 then requires the
/// entry to hold <c>workbook.xlsm</c> rather than <c>workbook.xlsx</c>.
/// </param>
internal sealed record CorpusWorkbookPlan(
    IReadOnlyList<CorpusSheetSpec> Sheets,
    string Styles,
    IReadOnlyList<string>? SharedStrings = null,
    string WorkbookExtras = "",
    IReadOnlyList<CorpusRel>? ExtraWorkbookRels = null,
    IReadOnlyList<CorpusPart>? ExtraParts = null,
    IReadOnlyList<(string Extension, string ContentType)>? Defaults = null,
    bool MacroEnabled = false);

/// <summary>
/// Assembles a <see cref="CorpusWorkbookPlan"/> into the bytes of one corpus workbook.
/// </summary>
/// <remarks>
/// <para><strong>Why this lives beside <see cref="NumFixtures"/> and
/// <see cref="HostileFileFactory"/>.</strong> They are the same kind of thing — a byte factory that
/// references no engine project, so what it writes cannot follow the code that reads it. The corpus
/// batch of FS-13 §1.7 needs workbooks that are ours to redistribute (<c>source.kind:
/// synthetic</c>), reproducible to the byte, and pinned to the construct each one is tagged for;
/// that is this family's job description, so it is extended rather than forked.</para>
/// <para><strong>What it is not.</strong> It writes no <c>meta.yaml</c> and touches no corpus
/// directory: sidecars and the mirror are <see cref="CorpusBatch"/>'s, and the mirror itself is
/// git-ignored (FS-13 §1.1). This type only ever returns bytes.</para>
/// </remarks>
internal static class CorpusWorkbookFactory
{
    /// <summary>Relationship id of the first entry of <see cref="CorpusWorkbookPlan.ExtraWorkbookRels"/>.</summary>
    /// <remarks>
    /// Extra workbook relationships are numbered from 100 rather than continuing the sheet/styles
    /// run, so a plan's raw XML can name <c>rId100</c> without knowing how many sheets it ended up
    /// with. Ids only have to be unique within the part.
    /// </remarks>
    internal const int ExtraRelBase = 100;

    /// <summary>The relationship id the nth extra workbook relationship gets.</summary>
    /// <param name="index">Zero-based index into <see cref="CorpusWorkbookPlan.ExtraWorkbookRels"/>.</param>
    /// <returns>The id.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    internal static string ExtraRelId(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);

        return "rId" + (ExtraRelBase + index).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Builds the workbook.</summary>
    /// <param name="plan">What to assemble.</param>
    /// <returns>The package bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="plan"/> declares no sheet.</exception>
    internal static byte[] Build(CorpusWorkbookPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        if (plan.Sheets.Count == 0)
        {
            throw new ArgumentException("A workbook needs at least one sheet.", nameof(plan));
        }

        IReadOnlyList<string> strings = plan.SharedStrings ?? [];
        IReadOnlyList<CorpusRel> extraRels = plan.ExtraWorkbookRels ?? [];
        var parts = new List<CorpusPart>();
        var workbookRels = new List<CorpusRel>();

        parts.Add(CorpusPackage.Rels(
            "_rels/.rels",
            [
                new CorpusRel("rId1", Opc.Rel("officeDocument"), "xl/workbook.xml"),
                new CorpusRel(
                    "rId2",
                    Opc.PackageRelPrefix + "/metadata/core-properties",
                    "docProps/core.xml"),
            ]));

        parts.Add(CorpusPackage.Xml("docProps/core.xml", Opc.CorePropertiesType, CoreProperties()));

        int next = 1;
        var sheetIds = new List<string>();
        foreach (CorpusSheetSpec _ in plan.Sheets)
        {
            sheetIds.Add("rId" + next.ToString(CultureInfo.InvariantCulture));
            next++;
        }

        for (int index = 0; index < plan.Sheets.Count; index++)
        {
            CorpusSheetSpec sheet = plan.Sheets[index];
            string number = (index + 1).ToString(CultureInfo.InvariantCulture);
            workbookRels.Add(new CorpusRel(
                sheetIds[index],
                Opc.Rel("worksheet"),
                "worksheets/sheet" + number + ".xml"));
            parts.Add(CorpusPackage.Xml(
                "xl/worksheets/sheet" + number + ".xml",
                Opc.WorksheetType,
                Worksheet(sheet)));

            if (sheet.Relationships is { Count: > 0 } sheetRels)
            {
                parts.Add(CorpusPackage.Rels(
                    "xl/worksheets/_rels/sheet" + number + ".xml.rels",
                    sheetRels));
            }
        }

        workbookRels.Add(new CorpusRel(
            "rId" + next.ToString(CultureInfo.InvariantCulture),
            Opc.Rel("styles"),
            "styles.xml"));
        next++;
        parts.Add(CorpusPackage.Xml("xl/styles.xml", Opc.StylesType, StyleSheet(plan.Styles)));

        if (strings.Count > 0)
        {
            workbookRels.Add(new CorpusRel(
                "rId" + next.ToString(CultureInfo.InvariantCulture),
                Opc.Rel("sharedStrings"),
                "sharedStrings.xml"));
            parts.Add(CorpusPackage.Xml(
                "xl/sharedStrings.xml",
                Opc.SharedStringsType,
                SharedStrings(strings)));
        }

        for (int index = 0; index < extraRels.Count; index++)
        {
            CorpusRel one = extraRels[index];
            workbookRels.Add(one with { Id = ExtraRelId(index) });
        }

        parts.Add(CorpusPackage.Xml(
            "xl/workbook.xml",
            plan.MacroEnabled ? Opc.MacroWorkbookType : Opc.WorkbookType,
            Workbook(plan.Sheets, sheetIds, plan.WorkbookExtras)));
        parts.Add(CorpusPackage.Rels("xl/_rels/workbook.xml.rels", workbookRels));

        foreach (CorpusPart part in plan.ExtraParts ?? [])
        {
            parts.Add(part);
        }

        return CorpusPackage.Build(
            [.. parts.OrderBy(part => part.Name, StringComparer.Ordinal)],
            plan.Defaults ?? []);
    }

    private static string Workbook(
        IReadOnlyList<CorpusSheetSpec> sheets,
        List<string> sheetIds,
        string extras)
    {
        var xml = new StringBuilder();
        xml.Append("<workbook xmlns=\"").Append(Opc.Main)
            .Append("\" xmlns:r=\"").Append(Opc.RelPrefix).Append("\"><sheets>");
        for (int index = 0; index < sheets.Count; index++)
        {
            xml.Append("<sheet name=\"").Append(CorpusPackage.Escape(sheets[index].Name))
                .Append("\" sheetId=\"").Append((index + 1).ToString(CultureInfo.InvariantCulture))
                .Append("\" r:id=\"").Append(sheetIds[index]).Append("\"/>");
        }

        xml.Append("</sheets>").Append(extras).Append("</workbook>");
        return xml.ToString();
    }

    private static string Worksheet(CorpusSheetSpec sheet)
    {
        var xml = new StringBuilder();
        xml.Append("<worksheet xmlns=\"").Append(Opc.Main)
            .Append("\" xmlns:r=\"").Append(Opc.RelPrefix).Append("\">");
        xml.Append(sheet.BeforeData);
        xml.Append("<sheetData>").Append(sheet.Data).Append("</sheetData>");
        xml.Append(sheet.AfterData);
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    private static string StyleSheet(string body) =>
        "<styleSheet xmlns=\"" + Opc.Main + "\">" + body + "</styleSheet>";

    private static string SharedStrings(IReadOnlyList<string> strings)
    {
        var xml = new StringBuilder();
        string count = strings.Count.ToString(CultureInfo.InvariantCulture);
        xml.Append("<sst xmlns=\"").Append(Opc.Main)
            .Append("\" count=\"").Append(count).Append("\" uniqueCount=\"").Append(count).Append("\">");
        foreach (string entry in strings)
        {
            // A leading '<' means the caller wrote the whole <si> itself — the escape hatch a rich
            // run needs, since its <r>/<rPr> children cannot be reached through a plain string.
            xml.Append(entry.StartsWith('<')
                ? entry
                : "<si><t xml:space=\"preserve\">" + CorpusPackage.Escape(entry) + "</t></si>");
        }

        xml.Append("</sst>");
        return xml.ToString();
    }

    /// <summary>
    /// The OPC core-properties part, with no date and no creator.
    /// </summary>
    /// <returns>The XML.</returns>
    /// <remarks>
    /// It exists so that every generated entry states the same thing about its provenance in the
    /// place a workbook states it, and it carries no <c>dcterms:created</c> because this generator
    /// has no clock — a timestamp would put a value in the SHA-256 the sidecar pins that changes
    /// with the wall clock. <c>dc:language</c> is deliberately absent: the batch's sidecar
    /// <c>locale</c> is the value FS-13 §1.3 makes <c>--culture</c>, and a language mark here would
    /// be a second, silently disagreeing source for it.
    /// </remarks>
    private static string CoreProperties() =>
        """<cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title>Rendlio Sheets synthetic corpus workbook</dc:title></cp:coreProperties>""";
}

/// <summary>
/// Builds a <c>styles.xml</c> body one table at a time.
/// </summary>
/// <remarks>
/// The element order below is CT_Stylesheet's, which is a sequence: <c>numFmts</c>, <c>fonts</c>,
/// <c>fills</c>, <c>borders</c>, <c>cellStyleXfs</c>, <c>cellXfs</c>, <c>cellStyles</c>,
/// <c>dxfs</c>. Each table is written with its <c>count</c> attribute even when empty, because a
/// <c>dxfs count="0"</c> is what an ordinary Excel-written workbook carries and the batch's files
/// are meant to look like workbooks rather than like the minimum a parser accepts.
/// </remarks>
internal sealed class CorpusStyles
{
    private readonly List<(int Id, string Code)> numberFormats = [];
    private readonly List<string> fonts = [];
    private readonly List<string> fills = [];
    private readonly List<string> borders = [];
    private readonly List<(string Attributes, string Body)> cellXfs = [];
    private readonly List<string> differentialFormats = [];

    /// <summary>The first custom <c>numFmtId</c>; ids below 164 are the built-in table (FS-02 §16).</summary>
    internal const int FirstCustomNumberFormatId = 164;

    /// <summary>Starts a style table carrying the two fills and one border every workbook has.</summary>
    /// <param name="fontName">The default font's family name.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fontName"/> is null.</exception>
    internal static CorpusStyles Default(string fontName)
    {
        ArgumentNullException.ThrowIfNull(fontName);

        var styles = new CorpusStyles();
        styles.fonts.Add("<sz val=\"11\"/><name val=\"" + CorpusPackage.Escape(fontName) + "\"/>");

        // Excel writes these two, in this order, in every workbook it saves: index 0 is the "no
        // fill" every default cell names, and index 1 is the gray125 the format requires to be
        // present. A generator that omitted them would produce fill indices no real workbook uses.
        styles.fills.Add("<patternFill patternType=\"none\"/>");
        styles.fills.Add("<patternFill patternType=\"gray125\"/>");
        styles.borders.Add("<left/><right/><top/><bottom/><diagonal/>");
        styles.cellXfs.Add(("numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"", string.Empty));
        return styles;
    }

    /// <summary>Adds a custom number format and returns the id it took.</summary>
    /// <param name="code">The format code, unescaped.</param>
    /// <returns>The <c>numFmtId</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> is null.</exception>
    internal int NumberFormat(string code)
    {
        ArgumentNullException.ThrowIfNull(code);

        int id = FirstCustomNumberFormatId + numberFormats.Count;
        numberFormats.Add((id, code));
        return id;
    }

    /// <summary>Adds a font and returns its index.</summary>
    /// <param name="body">The <c>font</c> element's inner XML.</param>
    /// <returns>The <c>fontId</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is null.</exception>
    internal int Font(string body)
    {
        ArgumentNullException.ThrowIfNull(body);

        fonts.Add(body);
        return fonts.Count - 1;
    }

    /// <summary>Adds a fill and returns its index.</summary>
    /// <param name="body">The <c>fill</c> element's inner XML.</param>
    /// <returns>The <c>fillId</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is null.</exception>
    internal int Fill(string body)
    {
        ArgumentNullException.ThrowIfNull(body);

        fills.Add(body);
        return fills.Count - 1;
    }

    /// <summary>Adds a border and returns its index.</summary>
    /// <param name="body">The <c>border</c> element's inner XML.</param>
    /// <returns>The <c>borderId</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is null.</exception>
    internal int Border(string body)
    {
        ArgumentNullException.ThrowIfNull(body);

        borders.Add(body);
        return borders.Count - 1;
    }

    /// <summary>Adds a cell format and returns its index.</summary>
    /// <param name="attributes">The <c>xf</c> element's attributes.</param>
    /// <param name="body">Its inner XML — <c>alignment</c>, <c>protection</c> — or empty.</param>
    /// <returns>The index into <c>cellXfs</c>, which is a cell's <c>s</c> attribute.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    internal int CellFormat(string attributes, string body = "")
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(body);

        cellXfs.Add((attributes, body));
        return cellXfs.Count - 1;
    }

    /// <summary>Adds a differential format and returns its index.</summary>
    /// <param name="body">The <c>dxf</c> element's inner XML.</param>
    /// <returns>The <c>dxfId</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is null.</exception>
    internal int Differential(string body)
    {
        ArgumentNullException.ThrowIfNull(body);

        differentialFormats.Add(body);
        return differentialFormats.Count - 1;
    }

    /// <summary>Renders the <c>styleSheet</c> element's inner XML.</summary>
    /// <returns>The XML.</returns>
    internal string Render()
    {
        var xml = new StringBuilder();

        if (numberFormats.Count > 0)
        {
            Open(xml, "numFmts", numberFormats.Count);
            foreach ((int id, string code) in numberFormats)
            {
                xml.Append("<numFmt numFmtId=\"").Append(id.ToString(CultureInfo.InvariantCulture))
                    .Append("\" formatCode=\"").Append(CorpusPackage.Escape(code)).Append("\"/>");
            }

            xml.Append("</numFmts>");
        }

        Table(xml, "fonts", "font", fonts);
        Table(xml, "fills", "fill", fills);
        Table(xml, "borders", "border", borders);
        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");

        Open(xml, "cellXfs", cellXfs.Count);
        foreach ((string attributes, string body) in cellXfs)
        {
            xml.Append("<xf ").Append(attributes);
            if (body.Length == 0)
            {
                xml.Append("/>");
                continue;
            }

            xml.Append('>').Append(body).Append("</xf>");
        }

        xml.Append("</cellXfs>");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        Table(xml, "dxfs", "dxf", differentialFormats);
        return xml.ToString();
    }

    private static void Table(StringBuilder xml, string plural, string singular, List<string> bodies)
    {
        Open(xml, plural, bodies.Count);
        foreach (string body in bodies)
        {
            xml.Append('<').Append(singular).Append('>').Append(body)
                .Append("</").Append(singular).Append('>');
        }

        xml.Append("</").Append(plural).Append('>');
    }

    private static void Open(StringBuilder xml, string element, int count) =>
        xml.Append('<').Append(element).Append(" count=\"")
            .Append(count.ToString(CultureInfo.InvariantCulture)).Append("\">");
}
