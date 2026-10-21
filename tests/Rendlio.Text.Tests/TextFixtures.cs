using System.Globalization;
using System.Text;
using Rendlio.Harness;

namespace Rendlio.Text.Tests;

/// <summary>
/// One face of a fixture's <c>fonts/</c> directory: what it is called, what it says it is, and
/// what its <c>OS/2.fsType</c> permits.
/// </summary>
/// <param name="FileName">The file name inside the fixture's <c>fonts/</c> directory.</param>
/// <param name="Family">The family the face declares in <c>name</c> ID 1 and ID 16.</param>
/// <param name="Bold">Whether <c>OS/2.fsSelection</c> declares BOLD.</param>
/// <param name="Italic">Whether <c>OS/2.fsSelection</c> declares ITALIC.</param>
/// <param name="FsType">
/// <c>OS/2.fsType</c>. <c>0</c> is installable embedding; <c>2</c> is the restricted-embedding bit
/// FS-06 §1's gate rejects.
/// </param>
internal sealed record FixtureFace(string FileName, string Family, bool Bold, bool Italic, int FsType);

/// <summary>
/// One styled run of a fixture's workbook: a <c>fonts/font</c> record in <c>xl/styles.xml</c>, the
/// <c>cellXfs/xf</c> that applies it, and — unless the run says otherwise — the one cell that
/// carries it.
/// </summary>
/// <remarks>
/// The <see cref="FontKey"/> FS-01 §6 will produce from that style record, written the other way
/// round — so a fixture declares which requests its workbook makes and the generator writes the
/// package that makes them.
/// </remarks>
/// <param name="Family">The family the <c>font/name</c> record names.</param>
/// <param name="Bold">Whether the record carries <c>&lt;b/&gt;</c>.</param>
/// <param name="Italic">Whether the record carries <c>&lt;i/&gt;</c>.</param>
/// <param name="Text">
/// The cell's literal text, for a fixture whose subject is the text itself.
/// <see langword="null"/> — every fixture but <see cref="TextFixtures.ShapeKernLiga"/> — derives
/// it from the family and style instead.
/// </param>
/// <param name="Cell">
/// Whether the run gets a cell. <see langword="false"/> contributes the <c>font</c> and <c>xf</c>
/// records and nothing in the sheet, for a style table that has to declare a face no cell selects.
/// </param>
internal sealed record FixtureRun(
    string Family,
    bool Bold = false,
    bool Italic = false,
    string? Text = null,
    bool Cell = true);

/// <summary>
/// The generator behind <c>spec/fixtures/TXT/*</c>: the workbooks, and the purpose-built faces
/// their <c>fonts/</c> directories carry.
/// </summary>
/// <remarks>
/// <para>
/// <b>The faces are written byte by byte, not vendored.</b> A real font would have to come from
/// somewhere, and the two things the fixtures that ship one are about — a family name nothing else
/// in the tree claims, and an <c>OS/2.fsType</c> that forbids embedding — are exactly the things one
/// would then have to edit into it. (The two FS-06 §3 fixtures ship no face at all: step 4 is what
/// answers when steps 1–3 have nothing.) Patching a bundled face is the one thing that is not on
/// the table: Carlito and Caladea ship under the SIL OFL with "Carlito" and "Caladea" as Reserved
/// Font Names, and a modified copy of either sitting beside the pristine vendored ones would make
/// <c>Assets/manifest.json</c>'s provenance a thing a reader has to check rather than read. Nothing
/// here is derived from them; every table is written from the format.
/// </para>
/// <para>
/// <b>Written here rather than in <c>Rendlio.Harness</c>.</b> The harness exists so a fixture's
/// bytes cannot follow the code under test, and <see cref="SyntheticSfnt"/> already satisfies that
/// on its own: it writes big-endian fields straight from the sfnt format and references nothing in
/// <c>src/Rendlio.Text</c>. A second sfnt writer in the harness would be the drift that rule exists
/// to prevent, one layer down. The workbook half does use the harness — <see cref="ZipBuilder"/>,
/// compiled in by source — because a second raw ZIP writer would be that same drift.
/// </para>
/// <para>
/// The committed bytes are what the tests read; this type exists so they can be rebuilt and
/// inspected rather than excavated. <see cref="TextFixtureRegeneration"/> is the opt-in that
/// rewrites them.
/// </para>
/// </remarks>
internal static class TextFixtures
{
    /// <summary>FS-06 §1 step 1 — a fonts-directory face beats the bundled set and the last resort.</summary>
    internal const string ResolveFontsDir = "TXT/resolve-fonts-dir";

    /// <summary>FS-06 §1's fsType gate — a restricted face is skipped and W5008 is emitted.</summary>
    internal const string ResolveFsTypeRestricted = "TXT/resolve-fstype-restricted";

    /// <summary>
    /// FS-06 §3's two <c>metric-substitute</c> rows — Calibri → Carlito and Cambria → Caladea.
    /// </summary>
    internal const string ResolveMetricSubst = "TXT/resolve-metric-subst";

    /// <summary>
    /// FS-06 §3's two <c>missing-default</c> rows — Aptos and Aptos Narrow → Carlito, the families
    /// with no metric-compatible open substitute at all.
    /// </summary>
    internal const string ResolveAptos = "TXT/resolve-aptos";

    /// <summary>
    /// FS-06 §6.5's feature set — a kerning pair and a standard ligature, in the bundled font.
    /// </summary>
    internal const string ShapeKernLiga = "TXT/shape-kern-liga";

    /// <summary>The subdirectory a fixture that ships faces puts them in.</summary>
    internal const string FontsDirectory = "fonts";

    /// <summary>
    /// The family <see cref="ResolveFontsDir"/> ships and its workbook asks for. Two words and a
    /// space, so the matcher's trim and its case-fold both have something to do, and a name no
    /// vendor ships so a host's own font set can never satisfy the request by accident.
    /// </summary>
    internal const string SansFamily = "Rendlio Fixture Sans";

    /// <summary>The family <see cref="ResolveFsTypeRestricted"/> ships, whose face forbids embedding.</summary>
    internal const string RestrictedFamily = "Rendlio Fixture Restricted";

    /// <summary>FS-06 §3's first row: substituted by metric-compatible Carlito.</summary>
    internal const string CalibriFamily = "Calibri";

    /// <summary>FS-06 §3's second row: substituted by metric-compatible Caladea.</summary>
    internal const string CambriaFamily = "Cambria";

    /// <summary>FS-06 §3's third row: no metric-compatible substitute exists (W5001).</summary>
    internal const string AptosFamily = "Aptos";

    /// <summary>FS-06 §3's fourth row, and the one whose spelling carries a space.</summary>
    internal const string AptosNarrowFamily = "Aptos Narrow";

    /// <summary>
    /// The family <see cref="ShapeKernLiga"/>'s workbook asks for: bundled Carlito (FS-06 §2), so
    /// the shaping fixture resolves through §1 step 3 in silence and every warning its assertions
    /// see belongs to §6.
    /// </summary>
    internal const string ShapedFamily = "Carlito";

    /// <summary>
    /// The text <see cref="ShapeKernLiga"/>'s cell carries: a kerning pair, a space, and a standard
    /// ligature.
    /// </summary>
    /// <remarks>
    /// Both effects are in Carlito's own tables and were read out of them rather than out of a
    /// shaped result — <c>GPOS</c> <c>kern</c> gives A+V an XAdvance of −89 design units and
    /// <c>GSUB</c> <c>liga</c> maps f+i to one glyph. The fixture's <c>README.md</c> records where
    /// each number comes from.
    /// </remarks>
    internal const string ShapedText = "AV fi";

    /// <summary><c>OS/2.fsType</c> for installable embedding: no licence bit set at all.</summary>
    internal const int FsTypeInstallable = 0x0000;

    /// <summary>
    /// <c>OS/2.fsType</c> for restricted licence embedding — bit 1, and no editable bit beside it.
    /// The value FS-06 §1's gate names.
    /// </summary>
    internal const int FsTypeRestricted = 0x0002;

    /// <summary>The em square every fixture face declares.</summary>
    internal const ushort UnitsPerEm = 1000;

    /// <summary>How many glyphs every fixture face declares: <c>.notdef</c> and the ten digits.</summary>
    internal const ushort GlyphCount = 11;

    /// <summary>The advance every glyph of every fixture face carries, in design units.</summary>
    internal const ushort Advance = 500;

    /// <summary><c>OS/2.fsSelection</c> bit 0 — ITALIC.</summary>
    private const int FsSelectionItalic = 0x0001;

    /// <summary><c>OS/2.fsSelection</c> bit 5 — BOLD.</summary>
    private const int FsSelectionBold = 0x0020;

    /// <summary><c>OS/2.fsSelection</c> bit 6 — REGULAR.</summary>
    private const int FsSelectionRegular = 0x0040;

    /// <summary><c>head.macStyle</c> bit 0 — Bold.</summary>
    private const int MacStyleBold = 0x0001;

    /// <summary><c>head.macStyle</c> bit 1 — Italic.</summary>
    private const int MacStyleItalic = 0x0002;

    /// <summary>Windows platform id, encoding 1 (BMP), language 0x0409 (en-US).</summary>
    private const int WindowsPlatform = 3;

    private const int WindowsBmpEncoding = 1;

    private const int EnglishUnitedStates = 0x0409;

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";

    private const string PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string WorkbookType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    private const string WorksheetType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    private const string StylesType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    private const string ThemeType = "application/vnd.openxmlformats-officedocument.theme+xml";

    /// <summary>
    /// How many entries each of <c>a:fmtScheme</c>'s four style lists carries.
    /// </summary>
    /// <remarks>
    /// <c>CT_StyleMatrix</c> (ECMA-376 Part 1 §20.1.4.1.14) gives each a <c>minOccurs</c> of three
    /// and desktop Excel enforces it — measured one omission at a time and recorded in
    /// <c>spec/fixtures/README.md</c> §3, where a theme part short of it is one of the two shared
    /// causes behind five refused fixtures. Same number, and the same reason, as
    /// <c>StyleFixtures.StyleMatrixMinimum</c>.
    /// </remarks>
    private const int StyleMatrixMinimum = 3;

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All =>
        [ResolveAptos, ResolveFontsDir, ResolveFsTypeRestricted, ResolveMetricSubst, ShapeKernLiga];

    /// <summary>
    /// <see cref="ResolveFontsDir"/>'s one face: <see cref="SansFamily"/> Regular, installable.
    /// </summary>
    /// <remarks>
    /// Regular alone, deliberately. The workbook asks for the family in both Regular and Bold, so
    /// the one directory exercises both halves of FS-06 §1's style rule: an exact match that warns
    /// about nothing, and a family match with no Bold face, which takes the Regular →&#160;Bold
    /// →&#160;Italic →&#160;BoldItalic preference order and raises W5009.
    /// </remarks>
    internal static FixtureFace SansRegular { get; } =
        new("RendlioFixtureSans-Regular.ttf", SansFamily, Bold: false, Italic: false, FsTypeInstallable);

    /// <summary><see cref="ResolveFsTypeRestricted"/>'s one face: restricted embedding.</summary>
    internal static FixtureFace RestrictedRegular { get; } =
        new(
            "RendlioFixtureRestricted-Regular.ttf",
            RestrictedFamily,
            Bold: false,
            Italic: false,
            FsTypeRestricted);

    /// <summary>The faces one fixture's <c>fonts/</c> directory carries.</summary>
    /// <remarks>
    /// <para>
    /// Empty for the two FS-06 §3 fixtures, and deliberately: step 4 is reached only when steps 1–3
    /// have all declined, so a <c>fonts/</c> directory beside either of them would be a face that
    /// had to be proven not to answer before the substitution could be read as §3's.
    /// </para>
    /// <para>
    /// Empty for <see cref="ShapeKernLiga"/> for the neighbouring reason: FS-06 §6's fixture is
    /// about what the bundled Carlito does with text, so a face beside it would be a face that had
    /// to be proven not to answer before the shaping could be read as the bundled font's.
    /// </para>
    /// </remarks>
    /// <param name="fixture">The fixture id, from <see cref="All"/>.</param>
    /// <returns>The faces.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The fixture is not one this generator knows.</exception>
    internal static IReadOnlyList<FixtureFace> Faces(string fixture) => fixture switch
    {
        ResolveFontsDir => [SansRegular],
        ResolveFsTypeRestricted => [RestrictedRegular],
        ResolveMetricSubst => [],
        ResolveAptos => [],
        ShapeKernLiga => [],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, null),
    };

    /// <summary>The styled runs one fixture's workbook carries, in row order.</summary>
    /// <remarks>
    /// <para>
    /// The two step-1 fixtures ask for their own family in Regular and Bold, which is what makes one
    /// Regular-only <c>fonts/</c> directory exercise both halves of FS-06 §1's style rule.
    /// </para>
    /// <para>
    /// The two FS-06 §3 fixtures ask for their families in several styles apiece, because §3's
    /// "(matching style)" is part of what they pin: each of the eight requests resolves to a
    /// different face of the substitute family, so a table that mapped the family and dropped the
    /// style would show up as eight resolutions of one Regular face.
    /// </para>
    /// <para>
    /// <see cref="ShapeKernLiga"/> is the one fixture that uses both of <see cref="FixtureRun"/>'s
    /// optional halves: its cell carries <see cref="ShapedText"/> rather than a style name, because
    /// the text is what FS-06 §6 shapes, and its Bold run declares a style record no cell selects.
    /// Both are there because the committed bytes came first — the workbook's <c>sha256</c> is
    /// pinned in <c>spec/excel-verdicts.json</c> against a desktop-Excel probe, so the generator
    /// reproduces that style table and that one cell rather than moving the hash.
    /// </para>
    /// </remarks>
    /// <param name="fixture">The fixture id, from <see cref="All"/>.</param>
    /// <returns>The runs.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The fixture is not one this generator knows.</exception>
    internal static IReadOnlyList<FixtureRun> Runs(string fixture) => fixture switch
    {
        ResolveFontsDir => [new(SansFamily), new(SansFamily, Bold: true)],
        ResolveFsTypeRestricted => [new(RestrictedFamily), new(RestrictedFamily, Bold: true)],
        ResolveMetricSubst =>
        [
            new(CalibriFamily),
            new(CalibriFamily, Bold: true),
            new(CalibriFamily, Italic: true),
            new(CalibriFamily, Bold: true, Italic: true),
            new(CambriaFamily),
            new(CambriaFamily, Bold: true),
            new(CambriaFamily, Italic: true),
            new(CambriaFamily, Bold: true, Italic: true),
        ],
        ResolveAptos =>
        [
            new(AptosFamily),
            new(AptosFamily, Bold: true),
            new(AptosNarrowFamily),
            new(AptosNarrowFamily, Italic: true),
        ],
        ShapeKernLiga =>
        [
            new(ShapedFamily, Text: ShapedText),
            new(ShapedFamily, Bold: true, Cell: false),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, null),
    };

    /// <summary>
    /// Every committed file of one fixture, as repo-relative-within-the-fixture paths.
    /// </summary>
    /// <param name="fixture">The fixture id, from <see cref="All"/>.</param>
    /// <returns>Forward-slashed relative path and bytes, in a fixed order.</returns>
    internal static IReadOnlyList<(string Path, byte[] Bytes)> Files(string fixture)
    {
        List<(string Path, byte[] Bytes)> files = [("input.xlsx", Workbook(fixture))];
        foreach (FixtureFace face in Faces(fixture))
        {
            files.Add((FontsDirectory + "/" + face.FileName, Font(face)));
        }

        return files;
    }

    /// <summary>
    /// Writes one face byte by byte: the ten tables a complete TrueType file carries, in the
    /// ascending tag order the format requires.
    /// </summary>
    /// <remarks>
    /// Every glyph is empty — <c>loca</c> is all zeroes — because nothing about FS-06 §1 turns on
    /// an outline. The tables that do carry something are the ones resolution reads: <c>name</c>
    /// (IDs 16 and 1), <c>OS/2</c> (<c>fsType</c> and <c>fsSelection</c>) and <c>head</c>
    /// (<c>macStyle</c>, agreeing with <c>fsSelection</c> as the format asks), plus the five FS-06
    /// §4's MDW formula needs so that a face from these directories can be measured like any other.
    /// </remarks>
    /// <param name="face">The face to write.</param>
    /// <returns>The font file.</returns>
    internal static byte[] Font(FixtureFace face)
    {
        ArgumentNullException.ThrowIfNull(face);

        // The two style sources agree, as the format asks a font tool to make them: fsSelection is
        // what FS-06 §1's matcher reads here, and a face whose macStyle contradicted it would be
        // pinning this reader's precedence rather than the rule the fixture is about.
        int fsSelection = (face.Bold ? FsSelectionBold : 0)
            | (face.Italic ? FsSelectionItalic : 0);
        fsSelection = fsSelection == 0 ? FsSelectionRegular : fsSelection;
        int macStyle = (face.Bold ? MacStyleBold : 0) | (face.Italic ? MacStyleItalic : 0);

        ushort[] advances = new ushort[GlyphCount];
        Array.Fill(advances, Advance);

        byte[] family = SyntheticSfnt.Utf16(face.Family);
        byte[] name = SyntheticSfnt.NameTable(
            (WindowsPlatform, WindowsBmpEncoding, EnglishUnitedStates, 1, family),
            (WindowsPlatform, WindowsBmpEncoding, EnglishUnitedStates, 2, SyntheticSfnt.Utf16(StyleName(face))),
            (WindowsPlatform, WindowsBmpEncoding, EnglishUnitedStates, 16, family));

        return Face(name, face.FsType, fsSelection, macStyle, face.Bold ? 700 : 400, advances);
    }

    /// <summary>
    /// The same face over a <c>name</c> table the caller wrote — for the assertions whose subject
    /// is which name records FS-06 §1 matches on.
    /// </summary>
    /// <param name="name">The <c>name</c> table, from <see cref="SyntheticSfnt.NameTable"/>.</param>
    /// <param name="fsType"><c>OS/2.fsType</c>.</param>
    /// <param name="fsSelection"><c>OS/2.fsSelection</c>.</param>
    /// <param name="macStyle"><c>head.macStyle</c>.</param>
    /// <param name="weightClass"><c>OS/2.usWeightClass</c>.</param>
    /// <returns>The font file.</returns>
    internal static byte[] FaceNamed(
        byte[] name,
        int fsType = FsTypeInstallable,
        int fsSelection = FsSelectionRegular,
        int macStyle = 0,
        int weightClass = 400)
    {
        ushort[] advances = new ushort[GlyphCount];
        Array.Fill(advances, Advance);
        return Face(name, fsType, fsSelection, macStyle, weightClass, advances);
    }

    private static byte[] Face(
        byte[] name,
        int fsType,
        int fsSelection,
        int macStyle,
        int weightClass,
        ushort[] advances) =>
        SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("OS/2", SyntheticSfnt.Os2(fsType, fsSelection, weightClass)),
            ("cmap", SyntheticSfnt.Cmap((
                SyntheticSfnt.WindowsPlatform,
                SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(('0', '9', 1))))),
            ("glyf", []),
            ("head", SyntheticSfnt.Head(UnitsPerEm, macStyle)),
            ("hhea", SyntheticSfnt.Hhea(GlyphCount)),
            ("hmtx", SyntheticSfnt.Hmtx(advances)),
            ("loca", SyntheticSfnt.Loca(GlyphCount)),
            ("maxp", SyntheticSfnt.Maxp(GlyphCount)),
            ("name", name),
            ("post", SyntheticSfnt.Post()));

    /// <summary>A UTF-16BE Windows BMP <c>name</c> record, in English (US).</summary>
    /// <param name="nameId">The name id.</param>
    /// <param name="text">The string.</param>
    /// <returns>The record.</returns>
    internal static (int Platform, int Encoding, int Language, int NameId, byte[] Text) WindowsName(
        int nameId,
        string text) =>
        (WindowsPlatform, WindowsBmpEncoding, EnglishUnitedStates, nameId, SyntheticSfnt.Utf16(text));

    /// <summary>A Mac OS Roman Macintosh <c>name</c> record, in English.</summary>
    /// <param name="nameId">The name id.</param>
    /// <param name="text">The string; ASCII only.</param>
    /// <returns>The record.</returns>
    internal static (int Platform, int Encoding, int Language, int NameId, byte[] Text) MacintoshName(
        int nameId,
        string text) =>
        (SyntheticSfnt.MacintoshPlatform, 0, 0, nameId, SyntheticSfnt.MacRoman(text));

    /// <summary><c>name</c> ID 2 — the subfamily, spelled as a font tool would.</summary>
    /// <param name="face">The face.</param>
    /// <returns>The subfamily name.</returns>
    private static string StyleName(FixtureFace face) => StyleName(face.Bold, face.Italic);

    /// <summary>One style's name, spelled as a font tool spells <c>name</c> ID 2.</summary>
    /// <param name="bold">Whether the style is bold.</param>
    /// <param name="italic">Whether the style is italic.</param>
    /// <returns>The style name.</returns>
    private static string StyleName(bool bold, bool italic) => (bold, italic) switch
    {
        (true, true) => "Bold Italic",
        (true, false) => "Bold",
        (false, true) => "Italic",
        (false, false) => "Regular",
    };

    /// <summary>
    /// The fixture's workbook: one sheet, one style record per <see cref="Runs"/> entry naming that
    /// run's family and style, and one cell per run that asks for one.
    /// </summary>
    /// <remarks>
    /// Nothing reads it yet. FS-01 §6 turns a style record into the <see cref="FontKey"/> FS-06 §1
    /// resolves and FS-03 places the result, and neither is merged, so this front's assertions
    /// drive <see cref="FontResolver"/> directly and this workbook is the input the end-to-end
    /// assertion will use when they are. Each fixture's <c>README.md</c> says so, and the ledger
    /// row in <c>spec/excel-verdicts.json</c> pins what desktop Excel does with the bytes
    /// meanwhile.
    /// </remarks>
    /// <param name="fixture">The fixture id, from <see cref="All"/>.</param>
    /// <returns>The container bytes.</returns>
    internal static byte[] Workbook(string fixture)
    {
        IReadOnlyList<FixtureRun> runs = Runs(fixture);

        return ZipBuilder.Build(
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes()),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", WorkbookPart()),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", Worksheet(runs)),
            ZipEntrySpec.Text("xl/styles.xml", Styles(runs)),
            ZipEntrySpec.Text("xl/theme/theme1.xml", Theme()));
    }

    private static string ContentTypes()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{ContentTypesNamespace}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        foreach ((string part, string type) in (ReadOnlySpan<(string, string)>)[
            ("/xl/workbook.xml", WorkbookType),
            ("/xl/worksheets/sheet1.xml", WorksheetType),
            ("/xl/styles.xml", StylesType),
            ("/xl/theme/theme1.xml", ThemeType)])
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<Override PartName="{part}" ContentType="{type}"/>""");
        }

        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string PackageRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private static string WorkbookRels()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Relationships xmlns="{PackageRelationships}">""");
        foreach ((string id, string type, string target) in (ReadOnlySpan<(string, string, string)>)[
            ("rId1", "worksheet", "worksheets/sheet1.xml"),
            ("rId2", "styles", "styles.xml"),
            ("rId3", "theme", "theme/theme1.xml")])
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="{id}" Type="{Relationships}/{type}" Target="{target}"/>""");
        }

        xml.Append("</Relationships>");
        return xml.ToString();
    }

    private static string WorkbookPart() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{Relationships}"><sheets><sheet name="Fonts" sheetId="1" r:id="rId1"/></sheets></workbook>""";

    /// <summary>
    /// One cell down column A per run that asks for one, each carrying the <c>cellXfs</c> index of
    /// its own style and, by default, the style's name as its text — so the sheet reads as what it
    /// asks for when it is opened.
    /// </summary>
    /// <remarks>
    /// A run with <see cref="FixtureRun.Cell"/> false is skipped here and still counted in
    /// <see cref="Styles"/>, so the two indices part company: the <c>xf</c> a cell names is its own
    /// run's, while the rows stay consecutive from 1. They coincide for every fixture that skips
    /// nothing, which is every fixture but <see cref="ShapeKernLiga"/>.
    /// </remarks>
    /// <param name="runs">The fixture's runs, in row order.</param>
    /// <returns>The worksheet part.</returns>
    private static string Worksheet(IReadOnlyList<FixtureRun> runs)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}"><sheetData>""");
        int row = 0;
        for (int index = 0; index < runs.Count; index++)
        {
            if (!runs[index].Cell)
            {
                continue;
            }

            // Row and xf indices are 1-based here for the same reason: row 1 is the first row, and
            // cellXfs index 0 is the Normal style every fixture keeps unused at the top.
            row++;
            int xf = index + 1;
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<row r="{row}"><c r="A{row}" s="{xf}" t="inlineStr"><is><t>{CellText(runs[index])}</t></is></c></row>""");
        }

        xml.Append("</sheetData></worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// What one run's cell says: whatever the run spells out, else the style alone for the two
    /// fixtures that name one family, and the family before it for the two that name more.
    /// </summary>
    /// <remarks>
    /// Three shapes rather than one, because each fixture's committed cells are pinned by SHA-256
    /// in <c>spec/excel-verdicts.json</c>. The step-1 fixtures read "Regular" and "Bold", and
    /// spelling the family into them would move the hash — a re-probe on a machine with desktop
    /// Excel for a change that alters nothing either fixture asserts.
    /// <see cref="ShapeKernLiga"/> reads <see cref="ShapedText"/> for the stronger reason that the
    /// text is the thing under test, so a derived name would leave FS-06 §6 nothing to shape.
    /// </remarks>
    /// <param name="run">The run.</param>
    /// <returns>The cell's text.</returns>
    private static string CellText(FixtureRun run) => run.Text ?? run.Family switch
    {
        SansFamily or RestrictedFamily => StyleName(run.Bold, run.Italic),
        _ => run.Family + " " + StyleName(run.Bold, run.Italic),
    };

    /// <summary>
    /// The style table: the Normal <c>font</c> at index 0 that every workbook owes, then one
    /// <c>font</c> and one <c>xf</c> per run, in the same order.
    /// </summary>
    /// <remarks>
    /// The child order inside <c>font</c> is Excel's own — <c>b</c>, <c>i</c>, <c>sz</c>,
    /// <c>color</c>, <c>name</c>, <c>family</c> — rather than an order <c>CT_Font</c>'s unbounded
    /// choice would also admit, because the point of these packages is that Excel has no reason to
    /// repair them (<c>spec/fixtures/README.md</c> §3).
    /// </remarks>
    /// <param name="runs">The fixture's runs, in row order.</param>
    /// <returns>The styles part.</returns>
    private static string Styles(IReadOnlyList<FixtureRun> runs)
    {
        int fonts = runs.Count + 1;
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<styleSheet xmlns="{Main}">""");
        xml.Append(CultureInfo.InvariantCulture, $"""<fonts count="{fonts}">""");
        xml.Append(
            """<font><sz val="11"/><color theme="1"/><name val="Calibri"/><family val="2"/><scheme val="minor"/></font>""");
        foreach (FixtureRun run in runs)
        {
            string style = (run.Bold ? "<b/>" : string.Empty) + (run.Italic ? "<i/>" : string.Empty);
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<font>{style}<sz val="11"/><color theme="1"/><name val="{run.Family}"/><family val="2"/></font>""");
        }

        xml.Append("</fonts>");
        xml.Append(
            """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""");
        xml.Append(
            """<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""");
        xml.Append(
            """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{fonts}">""");
        xml.Append("""<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""");
        for (int fontId = 1; fontId < fonts; fontId++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xf numFmtId="0" fontId="{fontId}" fillId="0" borderId="0" xfId="0" applyFont="1"/>""");
        }

        xml.Append("</cellXfs>");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        xml.Append("""<dxfs count="0"/>""");
        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    /// <summary>
    /// A schema-complete theme part: a full <c>a:clrScheme</c>, an <c>a:fontScheme</c> whose two
    /// collections each carry <c>a:latin</c>, <c>a:ea</c> and <c>a:cs</c>, and an
    /// <c>a:fmtScheme</c> whose four style lists each carry
    /// <see cref="StyleMatrixMinimum"/> entries.
    /// </summary>
    /// <remarks>
    /// Every omission of those is a refusal of its own in desktop Excel —
    /// <c>spec/fixtures/README.md</c> §3 records the measurement, and five fixtures reached
    /// <c>main</c> refused before it was made. Written complete for the reason
    /// <c>STY/theme-sysclr-no-lastclr</c>'s is: so Excel has no reason to repair the package, and a
    /// refusal would therefore mean something.
    /// </remarks>
    private static string Theme()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<a:theme xmlns:a="{DrawingMl}" name="RendlioTextFixture">""");
        xml.Append("<a:themeElements>");

        xml.Append("""<a:clrScheme name="RendlioTextFixture">""");
        foreach ((string slot, string rgb) in (ReadOnlySpan<(string, string)>)[
            ("dk1", "000000"),
            ("lt1", "FFFFFF"),
            ("dk2", "44546A"),
            ("lt2", "E7E6E6"),
            ("accent1", "4472C4"),
            ("accent2", "ED7D31"),
            ("accent3", "A5A5A5"),
            ("accent4", "FFC000"),
            ("accent5", "5B9BD5"),
            ("accent6", "70AD47"),
            ("hlink", "0563C1"),
            ("folHlink", "954F72")])
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<a:{slot}><a:srgbClr val="{rgb}"/></a:{slot}>""");
        }

        xml.Append("</a:clrScheme>");

        xml.Append("""<a:fontScheme name="RendlioTextFixture">""");
        foreach (string collection in (ReadOnlySpan<string>)["majorFont", "minorFont"])
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<a:{collection}><a:latin typeface="Calibri"/><a:ea typeface=""/><a:cs typeface=""/></a:{collection}>""");
        }

        xml.Append("</a:fontScheme>");

        xml.Append("""<a:fmtScheme name="RendlioTextFixture">""");
        const string Fill = """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>""";
        foreach ((string list, string entry) in (ReadOnlySpan<(string, string)>)[
            ("fillStyleLst", Fill),
            ("lnStyleLst", """<a:ln w="6350" cap="flat" cmpd="sng" algn="ctr">""" + Fill + """<a:prstDash val="solid"/></a:ln>"""),
            ("effectStyleLst", "<a:effectStyle><a:effectLst/></a:effectStyle>"),
            ("bgFillStyleLst", Fill)])
        {
            xml.Append(CultureInfo.InvariantCulture, $"<a:{list}>");
            for (int index = 0; index < StyleMatrixMinimum; index++)
            {
                xml.Append(entry);
            }

            xml.Append(CultureInfo.InvariantCulture, $"</a:{list}>");
        }

        xml.Append("</a:fmtScheme>");
        xml.Append("</a:themeElements>");
        xml.Append("<a:objectDefaults/><a:extraClrSchemeLst/>");
        xml.Append("</a:theme>");
        return xml.ToString();
    }
}
