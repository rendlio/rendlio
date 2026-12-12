using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The <c>spec/excel-verdicts.json</c> rows a probe record settled — <c>PARSE/rich-text-escapes</c>
/// (<c>opens</c>) and <c>PARSE/detect-only-parts</c> (<c>refuses-by-design</c>) from RE-155,
/// <c>PARSE/cf-blocks-parse</c> (<c>opens</c>) from RE-168, and <c>STY/borders-all-styles</c>
/// (<c>opens</c>) and <c>STY/fonts-theme-scheme</c> (<c>refuses-by-design</c>) from RE-173 — pinned
/// at the level a verdict is actually about: the committed bytes Excel was pointed at.
/// <para>
/// Neither verdict is re-measurable here. The probe needs desktop Excel 16.0.20326, so each row is
/// a recorded observation about one package, and the observation stays true only while the package
/// still carries the constructs it was bisected to. The way it rots is quiet and entirely
/// mechanical: an edit moves a generator,
/// <see cref="ParseFixtureTests.The_committed_fixture_still_matches_its_generator"/> demands a
/// regeneration, the ledger's SHA-256 gate then reddens, and the obvious way to green that is to
/// paste the new hash — which leaves a <c>verdict</c> nobody re-observed sitting over bytes that no
/// longer produce it. These assertions are the step that goes red first, and says which construct
/// and which measurement went with it.
/// </para>
/// <para>
/// Same discipline as <see cref="Fs01ProbeFixturePackageTests"/>, and for the same reason: every
/// assertion reads the construct out of the package, so it is about the fixture rather than about
/// this file. Nothing here asserts Rendlio behaviour — the readings these packages exercise are
/// covered by <see cref="RichTextFixtureTests"/>, <see cref="ThemeReaderTests"/>,
/// <see cref="StyleRecordFixtureTests"/> and <c>DetectOnlyFixtureTests</c>. What is covered here is
/// only what Excel was measured on.
/// </para>
/// <para>
/// A <c>refuses-by-design</c> row and an <c>opens</c> row need opposite pins, which is why the two
/// STY fixtures are covered asymmetrically. A declared refusal rests on constructs being
/// <em>present</em>, so <c>fonts-theme-scheme</c>' four are asserted below. An <c>opens</c> row
/// rests on causes staying <em>absent</em>, so <c>borders-all-styles</c>' two live in
/// <see cref="StyleRecordFixtureTests"/> beside the parts they are properties of; see the comment
/// on that section.
/// </para>
/// </summary>
public sealed class ExcelVerdictFixturePackageTests
{
    private const string RichText = "PARSE/rich-text-escapes";
    private const string DetectOnly = "PARSE/detect-only-parts";
    private const string CfBlocks = ParseFixtures.ConditionalFormattingBlocks;
    private const string ThemePart = "xl/theme/theme1.xml";

    // ---- PARSE/rich-text-escapes: the two omissions that had it on `refuses-undeclared` ----

    [Theory]
    [InlineData("majorFont")]
    [InlineData("minorFont")]
    public void The_rich_text_theme_gives_both_font_collections_all_three_faces(string collection)
    {
        string faces = Between(Part(RichText, ThemePart), $"<a:{collection}>", $"</a:{collection}>");

        // CT_FontCollection requires a:latin, a:ea and a:cs. Rendlio reads none but the latin face
        // — ThemeReader matches `latin` by name — so nothing in this repo notices the other two
        // missing; Excel 16.0.20326 refuses the workbook over it, and that alone is what held this
        // fixture's ledger row on `refuses-undeclared` from the day it landed. Bisected one
        // omission at a time; see the fixture README's §"Ground truth" table.
        faces.ShouldContain("<a:latin typeface=\"", customMessage: collection);
        faces.ShouldContain("<a:ea typeface=\"", customMessage: collection);
        faces.ShouldContain("<a:cs typeface=\"", customMessage: collection);
    }

    [Fact]
    public void The_rich_text_theme_declares_the_two_latin_faces_first_and_unchanged()
    {
        string theme = Part(RichText, ThemePart);

        // Two things at once. The typefaces are the ones the fixture's own assertions resolve
        // through @scheme, so a silent rename here would move a passing test's meaning; and
        // a:latin comes FIRST, which is CT_FontCollection's sequence order. Rendlio is indifferent
        // to that order — it name-matches — so this half of the pin exists only for Excel.
        theme.ShouldContain($"<a:majorFont><a:latin typeface=\"{ParseFixtures.RichTextMajorLatin}\"/>");
        theme.ShouldContain($"<a:minorFont><a:latin typeface=\"{ParseFixtures.RichTextMinorLatin}\"/>");
    }

    [Fact]
    public void The_rich_text_theme_closes_theme_elements_with_a_format_scheme()
    {
        string theme = Part(RichText, ThemePart);

        // CT_BaseStyles is the sequence clrScheme, fontScheme, fmtScheme, and the third was the
        // fixture's second independent refusal. FS-01 states no reading for a:fmtScheme at all, so
        // its position is unobservable from Rendlio's side; it is pinned because Excel refuses the
        // package when it is absent, and because a:fmtScheme sitting OUTSIDE a:themeElements would
        // satisfy a bare "contains" check while remaining schema-invalid.
        At(theme, "<a:clrScheme").ShouldBeLessThan(At(theme, "<a:fontScheme"));
        At(theme, "<a:fontScheme").ShouldBeLessThan(At(theme, "<a:fmtScheme"));
        theme.ShouldContain("</a:fmtScheme></a:themeElements>");
    }

    [Theory]
    [InlineData("fillStyleLst", "<a:solidFill>")]
    [InlineData("lnStyleLst", "<a:ln>")]
    [InlineData("effectStyleLst", "<a:effectStyle>")]
    [InlineData("bgFillStyleLst", "<a:solidFill>")]
    public void The_rich_text_format_scheme_fills_every_style_list_to_its_minimum(string list, string entry)
    {
        string styleList = Between(Part(RichText, ThemePart), $"<a:{list}>", $"</a:{list}>");

        // CT_StyleMatrix gives all four lists minOccurs 3, and arity IS load-bearing on its own:
        // the unpublished oracle-probe record excel-refusals-style-fixtures §4.1 measured under-filled
        // lists as the single cause of STY/theme-tints' refusal, and §4.4 as a cause in all three
        // theme-bearing packages — its own filing had recorded that as "ruled out", which is how
        // the claim got here. cf-blocks-parse-refusal.md §4.1 then measured it independently of
        // the a:ea/a:cs omission: filling these lists while leaving those faces out still refuses,
        // and leaving these lists empty while adding the faces still refuses.
        // This fixture was still measured as it stands, with the lists full.
        Regex.Count(styleList, Regex.Escape(entry)).ShouldBe(3, list);
    }

    // ---- PARSE/detect-only-parts: the five constructs `refuses-by-design` rests on ----

    [Fact]
    public void Detect_only_parts_is_a_macro_enabled_main_part_under_the_xlsx_input_name()
    {
        // Cause 1, and the only one of the five that is a conflict rather than a construct: Excel
        // keys the check on the extension, and the fixture tree's input contract (REG004) spells
        // every input `input.xlsx`. Dropping the macro content type instead would drop W1010 and
        // F-PARSE-macros, which is the §2.2 table's first row — so the refusal is the price of the
        // fixture, not a defect in it.
        File.Exists(RepoPaths.FixtureInput(DetectOnly)).ShouldBeTrue();
        Part(DetectOnly, "[Content_Types].xml").ShouldContain(
            "<Override PartName=\"/xl/workbook.xml\" "
            + "ContentType=\"application/vnd.ms-excel.sheet.macroEnabled.main+xml\"/>");
    }

    [Fact]
    public void Detect_only_parts_vba_project_is_the_bare_eight_byte_cfb_signature()
    {
        // Cause 2. FS-01 §1.2 rule 3 keeps these bytes out of memory, so the part is present and
        // empty on purpose; a project Excel would actually load is an opaque binary this tree's
        // hand-authored generators cannot produce reproducibly.
        byte[] signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

        Bytes(DetectOnly, "xl/vbaProject.bin").ShouldBe(signature);
    }

    [Theory]
    [InlineData("xl/connections.xml", "connections")]
    [InlineData("xl/calcChain.xml", "calcChain")]
    public void Detect_only_parts_keeps_its_detect_only_stub_childless(string partName, string root)
    {
        string part = Part(DetectOnly, partName);

        // Causes 3 and 4: CT_Connections requires a `connection` and CT_CalcChain requires a `c`,
        // and each stub is a root element and nothing else because §2.2 says these parts are never
        // followed. A self-closing root is exactly that property — a fixture whose assertions
        // depended on their content would be asserting against a reader that must not exist.
        part.TrimEnd().ShouldEndWith("/>", customMessage: partName);
        part.ShouldNotContain($"</{root}>", customMessage: partName);
    }

    [Fact]
    public void Detect_only_parts_third_data_validation_still_omits_the_required_sqref()
    {
        string validations = Between(
            Part(DetectOnly, "xl/worksheets/sheet1.xml"),
            "<dataValidations",
            "</dataValidations>");

        // Cause 5. The omission is deliberate and load-bearing twice over: §Content makes it the
        // reason that rule's report location falls back to the sheet, and it is the fifth thing
        // Excel refuses the package for. The quoted count is what W1015 reports.
        validations.ShouldContain("count=\"3\"");
        Regex.Count(validations, "<dataValidation ").ShouldBe(3);
        validations.ShouldContain("<dataValidation type=\"textLength\"/>");
        Regex.Count(validations, "sqref=\"").ShouldBe(2);
    }

    // ---- PARSE/cf-blocks-parse: the four constructs it was refused over until RE-168 ----

    [Theory]
    [InlineData("majorFont")]
    [InlineData("minorFont")]
    public void The_cf_blocks_theme_gives_both_font_collections_all_three_faces(string collection)
    {
        string faces = Between(Part(CfBlocks, ThemePart), $"<a:{collection}>", $"</a:{collection}>");

        // Cause 1 of four (cf-blocks-parse-refusal.md §4.1) — the same CT_FontCollection omission
        // rich-text-escapes carried, in a second hand-written theme. Measured independently of the
        // a:fmtScheme arity below: supplying only the arity still refuses.
        faces.ShouldContain("<a:latin typeface=\"", customMessage: collection);
        faces.ShouldContain("<a:ea typeface=\"", customMessage: collection);
        faces.ShouldContain("<a:cs typeface=\"", customMessage: collection);
    }

    [Theory]
    [InlineData("fillStyleLst", "<a:solidFill>")]
    [InlineData("lnStyleLst", "<a:ln>")]
    [InlineData("effectStyleLst", "<a:effectStyle>")]
    [InlineData("bgFillStyleLst", "<a:solidFill>")]
    public void The_cf_blocks_format_scheme_fills_every_style_list_to_its_minimum(string list, string entry)
    {
        string styleList = Between(Part(CfBlocks, ThemePart), $"<a:{list}>", $"</a:{list}>");

        // Cause 2 (§4.1): this part shipped `<a:fmtScheme name="RendlioCfFixture"/>`, empty, and
        // CT_StyleMatrix gives each list minOccurs 3. Measured on its own — supplying only a:ea and
        // a:cs and leaving these lists empty still refuses.
        Regex.Count(styleList, Regex.Escape(entry)).ShouldBe(3, list);
    }

    [Fact]
    public void The_cf_blocks_package_supplies_the_dxfs_its_rules_name()
    {
        string sheet = Part(CfBlocks, "xl/worksheets/sheet1.xml");
        string styles = Part(CfBlocks, ParseFixtures.CfStylesPart);

        // Cause 3 (§4.2). The fixture states dxfId="0" and dxfId="1" and had no styles part at all,
        // so both named a dxf nothing supplied — measured in three directions: the attribute alone
        // refuses, adding it to a clean rule refuses, and supplying the dxfs opens. A missing
        // styles part is not itself a cause; the dangling reference is. Asserted as "as many dxfs
        // as the highest @dxfId needs" so deleting one cannot pass.
        int stated = Regex.Matches(sheet, "dxfId=\"(?<id>[0-9]+)\"")
            .Select(match => int.Parse(match.Groups["id"].Value, CultureInfo.InvariantCulture))
            .Max();

        stated.ShouldBe(1);
        Regex.Count(Between(styles, "<dxfs ", "</dxfs>"), "<dxf>").ShouldBeGreaterThan(stated);
        Part(CfBlocks, "[Content_Types].xml").ShouldContain($"PartName=\"/{ParseFixtures.CfStylesPart}\"");
    }

    [Fact]
    public void The_cf_blocks_minimal_cellIs_rule_still_states_an_operator()
    {
        // Sliced to the third block first: Between searches for its end token from the start of the
        // string, and </conditionalFormatting> closes block 1 long before F1:F18 opens.
        string sheet = Part(CfBlocks, "xl/worksheets/sheet1.xml");
        string block = Between(
            sheet[At(sheet, "<conditionalFormatting sqref=\"F1:F18\">")..],
            "<cfRule ",
            "</conditionalFormatting>");

        // Cause 4 (§4.3), and the narrowest of the four: one of the eighteen minimal rules in this
        // block is refused, and only because @operator is absent — a <formula> without it still
        // refuses, @operator without a formula opens. The other seventeen load as written,
        // including the childless colorScale, dataBar and iconSet, so this is the only rule of the
        // block that may not be reduced to @type and @priority.
        block.ShouldContain("<cfRule type=\"cellIs\" priority=\"101\" operator=\"");
        Regex.Count(block, "<cfRule ").ShouldBe(ParseFixtures.CfRuleTypeNames.Count);
    }

    [Fact]
    public void The_cf_blocks_sparkline_decoy_is_not_empty()
    {
        string sheet = Part(CfBlocks, "xl/worksheets/sheet1.xml");

        // Cause 5 (§4.4) — five constructs over four causes, because §4.1 is one part with two
        // omissions. An empty x14:sparklineGroups refuses (both spellings, self-closed and
        // open/close); one x14:sparklineGroup inside it opens. The decoy's job is its uri, which is
        // what An_ext_the_CF_module_does_not_own_yields_no_carrier_entry reads it for, so filling it
        // costs that assertion nothing.
        sheet.ShouldNotContain("<x14:sparklineGroups/>");
        sheet.ShouldNotContain("<x14:sparklineGroups></x14:sparklineGroups>");
        Between(sheet, "<x14:sparklineGroups>", "</x14:sparklineGroups>")
            .ShouldContain("<x14:sparklineGroup>");
    }

    // ---- STY/fonts-theme-scheme: the four constructs `refuses-by-design` rests on ----

    [Theory]
    [InlineData("""<scheme val="middling"/>""", "font/scheme/@val, outside ST_FontScheme")]
    [InlineData("""<vertAlign val="middling"/>""", "font/vertAlign/@val, outside ST_VerticalAlignRun")]
    [InlineData("""<name val=""/>""", "font/name/@val, empty")]
    [InlineData("""<sz val="0"/>""", "font/sz/@val, not a positive size")]
    public void The_fonts_theme_scheme_declaration_still_rests_on_exactly_these_constructs(
        string construct,
        string cause)
    {
        string fonts = Between(Part(StyleFixtures.FontsThemeScheme, "xl/styles.xml"), "<fonts", "</fonts>");

        // Each of the four is a FS-01 §6.4 reading the fixture exists to pin — three of them carry
        // its W2010s — and each was measured, alone in an otherwise neutral `fonts` list, as enough
        // on its own for Excel 16.0.20326 to refuse the package. Together they are the WHOLE of the
        // refusal: with all four corrected and nothing else, the committed bytes open. That is what
        // makes `refuses-by-design` an exhaustive declaration rather than a guess, and it is why the
        // count matters as much as the presence — a second copy of one of these would be a cause
        // the fixture README does not declare.
        Regex.Count(fonts, Regex.Escape(construct)).ShouldBe(1, cause);
    }

    // ---- STY/borders-all-styles: the two causes that were REMOVED to reach `opens` ----
    //
    // Pinned in StyleRecordFixtureTests rather than here, because for an `opens` row what has to
    // stay true is the absence of a cause rather than the presence of one, and both absences are
    // properties of a part this repo regenerates: the theme's four a:fmtScheme lists at
    // CT_StyleMatrix's minimum (The_shared_theme_fills_every_style_matrix_list_to_its_schema_minimum,
    // which covers `fonts-theme-scheme`'s copy of the same theme as well) and every `border`'s
    // children in CT_Border's sequence (Every_border_states_its_children_in_CT_Border_s_sequence).
    // Both were confirmed to fail against the pre-fix bytes. The verdict row below is the layer
    // above them.

    // ---- and the rows those constructs are the cause of ----

    [Theory]
    [InlineData(RichText, "opens")]
    [InlineData(DetectOnly, "refuses-by-design")]
    [InlineData(CfBlocks, "opens")]
    [InlineData(StyleFixtures.FontsThemeScheme, "refuses-by-design")]
    [InlineData(StyleFixtures.BordersAllStyles, "opens")]
    public void The_ledger_still_records_the_verdict_these_constructs_produced(string fixture, string verdict)
    {
        // The premise of everything above. A verdict can only legitimately change by re-probing on
        // a desktop Excel, and a re-probe that moved one of these rows would mean the constructs
        // pinned here no longer describe what was observed — so this failing is the signal to
        // revisit the pins, not to edit the expectation.
        Verdict(fixture).ShouldBe(verdict, fixture);
    }

    // ---- helpers ----

    private static string Part(string fixture, string partName)
    {
        using ZipArchive archive = ZipFile.OpenRead(RepoPaths.FixtureInput(fixture));
        ZipArchiveEntry entry = archive.GetEntry(partName)
            ?? throw new InvalidOperationException($"{fixture} has no '{partName}'.");
        using Stream stream = entry.Open();
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static byte[] Bytes(string fixture, string partName)
    {
        using ZipArchive archive = ZipFile.OpenRead(RepoPaths.FixtureInput(fixture));
        ZipArchiveEntry entry = archive.GetEntry(partName)
            ?? throw new InvalidOperationException($"{fixture} has no '{partName}'.");
        using Stream stream = entry.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string Verdict(string fixture)
    {
        string path = $"spec/fixtures/{fixture}/input.xlsx";
        using var ledger = JsonDocument.Parse(
            File.ReadAllBytes(Path.Combine(RepoPaths.Root, "spec", "excel-verdicts.json")));

        foreach (JsonElement row in ledger.RootElement.GetProperty("workbooks").EnumerateArray())
        {
            if (string.Equals(row.GetProperty("path").GetString(), path, StringComparison.Ordinal))
            {
                return row.GetProperty("verdict").GetString()
                    ?? throw new InvalidOperationException($"'{path}' has a null verdict.");
            }
        }

        throw new InvalidOperationException($"spec/excel-verdicts.json has no row for '{path}'.");
    }

    private static int At(string xml, string token)
    {
        int index = xml.IndexOf(token, StringComparison.Ordinal);
        return index >= 0 ? index : throw new InvalidOperationException($"Could not find '{token}'.");
    }

    private static string Between(string xml, string startToken, string endToken)
    {
        int start = xml.IndexOf(startToken, StringComparison.Ordinal);
        int end = xml.IndexOf(endToken, StringComparison.Ordinal);
        if (start < 0 || end < start)
        {
            throw new InvalidOperationException($"Could not find '{startToken}'…'{endToken}'.");
        }

        return xml[start..end];
    }
}
