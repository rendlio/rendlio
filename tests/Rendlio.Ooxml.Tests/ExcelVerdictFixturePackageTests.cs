using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The two <c>spec/excel-verdicts.json</c> rows RE-155 settled — <c>PARSE/rich-text-escapes</c>
/// (<c>opens</c>) and <c>PARSE/detect-only-parts</c> (<c>refuses-by-design</c>) — pinned at the
/// level a verdict is actually about: the committed bytes Excel was pointed at.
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
/// covered by <see cref="RichTextFixtureTests"/>, <see cref="ThemeReaderTests"/> and
/// <c>DetectOnlyFixtureTests</c>. What is covered here is only what Excel was measured on.
/// </para>
/// </summary>
public sealed class ExcelVerdictFixturePackageTests
{
    private const string RichText = "PARSE/rich-text-escapes";
    private const string DetectOnly = "PARSE/detect-only-parts";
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

        // CT_StyleMatrix gives all four lists minOccurs 3. Three empty lists is what
        // StyleFixtures.Theme() writes and what the RE-30 probe ruled OUT as the cause there
        // (docs/internal/oracle-probes/excel-refusals-style-fixtures.md §4.1), so arity is not
        // load-bearing on its own — but this fixture was measured as it stands, with the lists
        // full, and an empty-list variant of it has never been put to Excel.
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

    // ---- and the rows those constructs are the cause of ----

    [Theory]
    [InlineData(RichText, "opens")]
    [InlineData(DetectOnly, "refuses-by-design")]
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
