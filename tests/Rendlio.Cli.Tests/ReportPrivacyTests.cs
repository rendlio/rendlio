using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Rendlio.Harness;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-09 §5 over every place of a workbook where a person types: a word of its own stands in each, and neither
/// <c>diagnose</c> nor <c>convert</c> repeats one of them, in the report or on the screen.
/// </summary>
/// <remarks>
/// <para>
/// The workbook is made here and not committed: its cells are damaged on purpose, so that every warning that stands
/// beside a value is given, and Excel would repair such a file rather than open it.
/// </para>
/// <para>
/// Words that may be repeated look otherwise (<c>Kept…</c>): names, and markup that was not understood. They are the
/// control. A report that left out everything it read in the file would fail here.
/// </para>
/// </remarks>
public sealed partial class ReportPrivacyTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Document = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Package = "http://schemas.openxmlformats.org/package/2006";
    private const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string Frame = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";

    /// <summary>
    /// The codes that speak of a cell, a rule, a name or a chart of this workbook. Each stands beside a word that it
    /// must not repeat, so a build that no longer gave one of them would leave the sweep with less to find.
    /// </summary>
    private static readonly string[] Spoken =
    [
        "W1017", "W1018", "W1019", "W1022", "W1023", "W2010", "W2105", "W2106", "W2502", "W2505", "W3006", "W3012",
        "W4001", "W4006", "W5003", "W5004", "W5005", "W5006", "W6001",
    ];

    [Theory]
    [InlineData(CliGrammar.Convert)]
    [InlineData(CliGrammar.Diagnose)]
    public void No_word_that_stands_in_the_workbook_stands_in_what_a_command_says(string verb)
    {
        ZipEntrySpec[] parts = [.. Parts()];
        string[] typed = [.. Words(parts)];
        typed.Length.ShouldBeGreaterThan(70);

        using var output = new DocumentOutput("rendlio-report-privacy-");
        string input = Path.ChangeExtension(output.ReportPath, ".xlsx");
        File.WriteAllBytes(input, ZipBuilder.Build(parts));
        CliRun run;
        try
        {
            run = CliRun.Of(
            [
                "sheets", verb, input, "--report", output.ReportPath,
                .. verb == CliGrammar.Convert ? (string[])[CliGrammar.ShortOutputOption, output.Path] : [],
            ]);
        }
        finally
        {
            File.Delete(input);
        }

        run.ExitCode.ShouldBe(2, run.Diagnostics);
        string report = File.ReadAllText(output.ReportPath);
        JsonNode read = JsonNode.Parse(report)!;
        string[] codes = [.. read["warnings"]!.AsArray().Select(static warning => warning!["code"]!.GetValue<string>())];
        Spoken.Except(codes, StringComparer.Ordinal).ShouldBeEmpty();

        string said = report + run.Diagnostics;
        typed.Where(word => said.Contains(word, StringComparison.Ordinal)).ShouldBeEmpty();

        foreach (string kept in (string[])["KeptSheet", "KeptType", "KeptFont", "KeptBox"])
        {
            said.ShouldContain(kept, Case.Sensitive);
        }
    }

    private static IEnumerable<string> Words(IEnumerable<ZipEntrySpec> parts) =>
        parts.SelectMany(static part => Typed().Matches(System.Text.Encoding.UTF8.GetString(part.Content)))
            .Select(static match => match.Value)
            .Distinct(StringComparer.Ordinal);

    /// <summary>A word as it is typed below: <c>Qz</c>, where it stands, <c>Zq</c>.</summary>
    [GeneratedRegex("Qz[A-Za-z0-9]+Zq")]
    private static partial Regex Typed();

    private static IEnumerable<ZipEntrySpec> Parts()
    {
        yield return Part("[Content_Types].xml", $"""
            <Types xmlns="{Package}/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
              <Default Extension="vml" ContentType="application/vnd.openxmlformats-officedocument.vmlDrawing"/>
              <Override PartName="/docProps/core.xml" ContentType="application/vnd.openxmlformats-package.core-properties+xml"/>
              <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
              <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
              <Override PartName="/xl/sharedStrings.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml"/>
              <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
              <Override PartName="/xl/comments1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.comments+xml"/>
              <Override PartName="/xl/tables/table1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml"/>
              <Override PartName="/xl/drawings/drawing1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/>
              <Override PartName="/xl/charts/chart1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawingml.chart+xml"/>
              <Override PartName="/xl/charts/chart2.xml" ContentType="application/vnd.openxmlformats-officedocument.drawingml.chart+xml"/>
            </Types>
            """);
        yield return Relationships(
            "_rels/.rels",
            ($"{Document}/officeDocument", "xl/workbook.xml"),
            ($"{Package}/relationships/metadata/core-properties", "docProps/core.xml"));
        yield return Part("docProps/core.xml", $"""
            <cp:coreProperties xmlns:cp="{Package}/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/">
              <dc:title>QzDocumentTitleZq</dc:title><dc:creator>QzCreatorZq</dc:creator>
            </cp:coreProperties>
            """);

        // The two names the page is laid out by hold a text in place of a range.
        yield return Part("xl/workbook.xml", $"""
            <workbook xmlns="{Main}" xmlns:r="{Document}">
              <sheets><sheet name="KeptSheet" sheetId="1" r:id="rId1"/></sheets>
              <definedNames>
                <definedName name="_xlnm.Print_Area" localSheetId="0">INDIRECT("QzPrintAreaZq")</definedName>
                <definedName name="_xlnm.Print_Titles" localSheetId="0">"QzPrintTitlesZq"</definedName>
                <definedName name="Rate">"QzNameZq"</definedName>
              </definedNames>
            </workbook>
            """);
        yield return Relationships(
            "xl/_rels/workbook.xml.rels",
            ($"{Document}/worksheet", "worksheets/sheet1.xml"),
            ($"{Document}/styles", "styles.xml"),
            ($"{Document}/sharedStrings", "sharedStrings.xml"));
        yield return Part("xl/styles.xml", $"""
            <styleSheet xmlns="{Main}">
              <numFmts count="1"><numFmt numFmtId="164" formatCode="[&gt;5]0;[&lt;1]0"/></numFmts>
              <fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>
              <fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>
              <borders count="1"><border/></borders>
              <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
              <cellXfs count="4">
                <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
                <xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
                <xf numFmtId="14" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
                <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment horizontal="distributed" textRotation="45" wrapText="1"/></xf>
              </cellXfs>
              <dxfs count="1"><dxf><font><color rgb="FFFF0000"/></font></dxf></dxfs>
            </styleSheet>
            """);

        // Plain, from the right, Chinese, without a glyph in any font, wide, with a phonetic guide, and a table's two.
        yield return Part("xl/sharedStrings.xml", $"""
            <sst xmlns="{Main}" count="8" uniqueCount="8">
              <si><t>QzSharedZq</t></si>
              <si><t>QzHebrewZq &#x5E9;&#x5DC;&#x5D5;&#x5DD;</t></si>
              <si><t>QzChineseZq &#x6F22;&#x5B57;</t></si>
              <si><t>QzNoGlyphZq &#xE000;</t></si>
              <si><t>QzWideZq QzWideZq QzWideZq QzWideZq QzWideZq QzWideZq</t></si>
              <si><r><rPr><vertAlign val="KeptAlign"/></rPr><t>QzRunZq</t></r><rPh sb="0" eb="1"><t>QzPhoneticZq</t></rPh></si>
              <si><t>QzColumnZq</t></si>
              <si><t>QzTableCellZq</t></si>
            </sst>
            """);
        yield return Part("xl/worksheets/sheet1.xml", $"""
            <worksheet xmlns="{Main}" xmlns:r="{Document}">
              <sheetPr codeName="QzCodeNameZq"/>
              <sheetViews><sheetView workbookViewId="0"/></sheetViews>
              <sheetFormatPr defaultRowHeight="15"/>
              <sheetData>
                <row r="1"><c r="A1" t="s"><v>0</v></c><c r="B1" t="inlineStr"><is><t>QzInlineZq</t></is></c>
                  <c r="C1" t="str"><f>[1]QzLinkedSheetZq!A1&amp;"QzLinkedTextZq"</f><v>QzLinkedValueZq</v></c><c r="D1" t="s"><v>6</v></c></row>
                <row r="2"><c r="A2" t="s"><v>1</v></c><c r="B2" t="str"><f>"QzFormulaZq"&amp;TODAY()</f><v>QzCachedZq</v></c>
                  <c r="C2" t="str"><f>HYPERLINK("https://example.com/QzAddressZq","QzLinkZq")</f><v>QzLinkValueZq</v></c><c r="D2" t="s"><v>7</v></c></row>
                <row r="3"><c r="A3" t="s"><v>2</v></c><c r="B3" t="e"><v>QzErrorZq</v></c><c r="C3" s="1"><v>3</v></c></row>
                <row r="4"><c r="A4" t="s"><v>3</v></c><c r="B4" t="b"><v>QzBooleanZq</v></c><c r="C4" s="2"><v>-5</v></c></row>
                <row r="5"><c r="A5" t="s"><v>4</v></c><c r="B5"><v>QzNumberZq</v></c><c r="C5" t="str"><f>"QzNoResultZq"</f></c></row>
                <row r="6"><c r="A6" t="s"><v>5</v></c><c r="B6" t="d"><v>QzDateZq</v></c><c r="C6" t="s" s="3"><v>0</v></c></row>
                <row r="7"><c r="B7" t="s"><v>QzIndexZq</v></c></row>
                <row r="8"><c r="B8" t="KeptType"><v>QzUnknownZq</v></c></row>
              </sheetData>
              <autoFilter ref="A1:A6"><filterColumn colId="0"><filters><filter val="QzFilterZq"/></filters></filterColumn></autoFilter>
              <conditionalFormatting sqref="A1:A8">
                <cfRule type="containsText" dxfId="0" priority="1" operator="containsText" text="QzRuleTextZq"><formula>NOT(ISERROR(SEARCH("QzSearchZq",A1)))</formula></cfRule>
                <cfRule type="cellIs" dxfId="0" priority="2" operator="equal"><formula>"QzLiteralZq"</formula></cfRule>
                <cfRule type="cellIs" dxfId="0" priority="3" operator="equal"><formula>INDIRECT("QzOperandZq")</formula></cfRule>
                <cfRule type="expression" dxfId="0" priority="4"><formula>$A1="QzConditionZq"</formula></cfRule>
                <cfRule type="expression" dxfId="0" priority="5"><formula>$A1="QzBrokenZq"((</formula></cfRule>
                <cfRule type="colorScale" priority="6"><colorScale>
                  <cfvo type="num" val="QzThresholdZq"/><cfvo type="formula" val="&quot;QzThresholdFormulaZq&quot;"/>
                  <color rgb="FFFF0000"/><color rgb="FF00FF00"/></colorScale></cfRule>
              </conditionalFormatting>
              <dataValidations count="1"><dataValidation type="list" showInputMessage="1" showErrorMessage="1" errorTitle="QzErrorTitleZq"
                error="QzErrorTextZq" promptTitle="QzPromptTitleZq" prompt="QzPromptZq" sqref="F1"><formula1>"QzListZq,b"</formula1></dataValidation></dataValidations>
              <hyperlinks><hyperlink ref="A1" r:id="rId4" tooltip="QzTooltipZq" display="QzDisplayZq"/><hyperlink ref="A2" location="QzLocationZq!A1"/></hyperlinks>
              <pageMargins left="0.7" right="0.7" top="0.75" bottom="0.75" header="0.3" footer="0.3"/>
              <pageSetup paperSize="9" cellComments="atEnd"/>
              <headerFooter><oddHeader>&amp;LQzHeaderZq &amp;QQzHeaderCodeZq &amp;"KeptFont,Bold"x</oddHeader><oddFooter>&amp;RQzFooterZq &#x6F22;</oddFooter></headerFooter>
              <drawing r:id="rId1"/><legacyDrawing r:id="rId3"/><tableParts count="1"><tablePart r:id="rId5"/></tableParts>
            </worksheet>
            """);
        yield return Relationships(
            "xl/worksheets/_rels/sheet1.xml.rels",
            ($"{Document}/drawing", "../drawings/drawing1.xml"),
            ($"{Document}/comments", "../comments1.xml"),
            ($"{Document}/vmlDrawing", "../drawings/vmlDrawing1.vml"),
            ($"{Document}/hyperlink", "https://example.com/QzTargetZq"),
            ($"{Document}/table", "../tables/table1.xml"));
        yield return Part("xl/tables/table1.xml", $"""
            <table xmlns="{Main}" id="1" name="Table1" displayName="Table1" ref="D1:D2">
              <tableColumns count="1"><tableColumn id="1" name="QzColumnZq"><calculatedColumnFormula>"QzColumnFormulaZq"</calculatedColumnFormula></tableColumn></tableColumns>
            </table>
            """);
        yield return Part("xl/comments1.xml", $"""
            <comments xmlns="{Main}"><authors><author>QzAuthorZq</author></authors>
              <commentList><comment ref="A1" authorId="0"><text><t>QzCommentZq</t></text></comment></commentList></comments>
            """);
        yield return ZipEntrySpec.Text("xl/drawings/vmlDrawing1.vml", """
            <xml xmlns:v="urn:schemas-microsoft-com:vml" xmlns:x="urn:schemas-microsoft-com:office:excel">
              <v:shape id="_x0000_s1025" style="position:absolute;width:108pt;height:59.25pt;visibility:hidden"><v:textbox><div>QzNoteZq</div></v:textbox>
                <x:ClientData ObjectType="Note"><x:Row>0</x:Row><x:Column>0</x:Column></x:ClientData></v:shape></xml>
            """);

        yield return Part("xl/drawings/drawing1.xml", $$"""
            <xdr:wsDr xmlns:xdr="{{Frame}}" xmlns:a="{{Drawing}}" xmlns:r="{{Document}}">
              {{Anchor(0, 15, ChartFrame(2, "rId1"))}}
              {{Anchor(16, 30, ChartFrame(3, "rId2"))}}
              {{Anchor(31, 36, """
                <xdr:sp textlink="$A$1">
                  <xdr:nvSpPr><xdr:cNvPr id="9" name="KeptBox" descr="QzBoxDescriptionZq"/><xdr:cNvSpPr txBox="1"/></xdr:nvSpPr>
                  <xdr:spPr><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr>
                  <xdr:txBody>
                    <a:bodyPr vert="wordArtVert"><a:prstTxWarp prst="textWave1"><a:avLst/></a:prstTxWarp></a:bodyPr>
                    <a:p>
                      <a:fld id="{11111111-2222-3333-4444-555555555555}" type="TxLink"><a:rPr/><a:t>QzFieldZq</a:t></a:fld>
                      <a:r><a:rPr cap="small" spc="200"/><a:t>QzBoxZq &#x5E9; &#x6F22;</a:t></a:r>
                    </a:p>
                  </xdr:txBody>
                </xdr:sp>
                """)}}
            </xdr:wsDr>
            """);
        yield return Relationships(
            "xl/drawings/_rels/drawing1.xml.rels",
            ($"{Document}/chart", "../charts/chart1.xml"),
            ($"{Document}/chart", "../charts/chart2.xml"));

        // A series without values in each chart, and a title, a label and a unit that a person wrote.
        yield return Part("xl/charts/chart1.xml", ChartPart($"""
            <c:title>{Rich("QzChartTitleZq")}</c:title>
            <c:plotArea>
              <c:barChart><c:barDir val="col"/><c:grouping val="clustered"/>
                {Series(0, "QzSeriesZq", "QzCategoryZq", Values, $"""
                  <c:dLbls>
                    <c:dLbl><c:idx val="0"/>{Rich("QzPointLabelZq")}<c:showLegendKey val="0"/><c:showVal val="1"/><c:showCatName val="0"/><c:showSerName val="0"/><c:showPercent val="0"/><c:showBubbleSize val="0"/></c:dLbl>
                    <c:showLegendKey val="0"/><c:showVal val="1"/><c:showCatName val="1"/><c:showSerName val="1"/><c:showPercent val="0"/><c:showBubbleSize val="0"/><c:separator>QzSeparatorZq</c:separator>
                  </c:dLbls>
                  """)}
                {Series(1, "QzEmptySeriesZq", "QzEmptyCategoryZq")}
                <c:axId val="1"/><c:axId val="2"/>
              </c:barChart>
              <c:catAx><c:axId val="1"/><c:scaling/><c:delete val="0"/><c:axPos val="b"/><c:title><c:tx>{Text("$A$3", "QzAxisTitleZq")}</c:tx></c:title><c:crossAx val="2"/></c:catAx>
              <c:valAx><c:axId val="2"/><c:scaling/><c:delete val="0"/><c:axPos val="l"/><c:title>{Rich("QzValueTitleZq")}</c:title><c:crossAx val="1"/>
                <c:dispUnits><c:custUnit val="7"/><c:dispUnitsLbl>{Rich("QzUnitZq")}</c:dispUnitsLbl></c:dispUnits></c:valAx>
            </c:plotArea>
            <c:legend><c:legendPos val="r"/></c:legend>
            """));
        yield return Part("xl/charts/chart2.xml", ChartPart($"""
            <c:title><c:tx>{Text("$A$1", "QzPieTitleZq")}</c:tx></c:title>
            <c:plotArea>
              <c:pieChart>{Series(0, "QzPieSeriesZq", "QzPieCategoryZq")}{Series(1, "QzSecondSeriesZq", "QzSecondCategoryZq", Values)}</c:pieChart>
            </c:plotArea>
            """));
    }

    private const string Values =
        "<c:val><c:numRef><c:f>KeptSheet!$C$3:$C$4</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val=\"2\"/>"
        + "<c:pt idx=\"0\"><c:v>1</c:v></c:pt><c:pt idx=\"1\"><c:v>QzPointZq</c:v></c:pt></c:numCache></c:numRef></c:val>";

    private static ZipEntrySpec Part(string name, string xml) =>
        ZipEntrySpec.Text(name, $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>{xml}""");

    /// <summary>A part's relationships, <c>rId1</c> and on in the order given.</summary>
    private static ZipEntrySpec Relationships(string name, params (string Type, string Target)[] to) =>
        Part(
            name,
            $"""<Relationships xmlns="{Package}/relationships">""" + string.Concat(to.Select(static (one, index) =>
                $"""<Relationship Id="rId{index + 1}" Type="{one.Type}" Target="{one.Target}"{(one.Target.StartsWith("https:", StringComparison.Ordinal) ? " TargetMode=\"External\"" : "")}/>"""))
            + "</Relationships>");

    private static string Anchor(int top, int bottom, string drawn) => $"""
        <xdr:twoCellAnchor>
          <xdr:from><xdr:col>5</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{top}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>
          <xdr:to><xdr:col>8</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{bottom}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>
          {drawn}<xdr:clientData/>
        </xdr:twoCellAnchor>
        """;

    private static string ChartFrame(int id, string relationship) => $"""
        <xdr:graphicFrame><xdr:nvGraphicFramePr><xdr:cNvPr id="{id}" name="Chart {id}" descr="QzChartDescriptionZq"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>
          <xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm>
          <a:graphic><a:graphicData uri="{Chart}"><c:chart xmlns:c="{Chart}" r:id="{relationship}"/></a:graphicData></a:graphic></xdr:graphicFrame>
        """;

    private static string ChartPart(string inner) =>
        $"""<c:chartSpace xmlns:c="{Chart}" xmlns:a="{Drawing}"><c:chart>{inner}</c:chart></c:chartSpace>""";

    /// <summary>A chart's text as a person wrote it, at an angle.</summary>
    private static string Rich(string text) =>
        $"""<c:tx><c:rich><a:bodyPr rot="-2700000"/><a:p><a:r><a:rPr/><a:t>{text}</a:t></a:r></a:p></c:rich></c:tx>""";

    /// <summary>A chart's text as it was read from a cell.</summary>
    private static string Text(string cell, string text) =>
        $"""<c:strRef><c:f>KeptSheet!{cell}</c:f><c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>{text}</c:v></c:pt></c:strCache></c:strRef>""";

    private static string Series(int index, string name, string category, string values = "", string labels = "") =>
        $"""<c:ser><c:idx val="{index}"/><c:order val="{index}"/><c:tx>{Text("$A$1", name)}</c:tx>{labels}<c:cat>{Text("$A$2", category)}</c:cat>{values}</c:ser>""";
}
