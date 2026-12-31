using System.Globalization;
using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// The generator behind the <c>spec/fixtures/SEC/</c> inputs (FS-12 §Fixtures). Where a fixture's
/// bytes are committed, those bytes are what the tests read — a fixture that is generated at run
/// time proves nothing about the bytes a reviewer looked at — but the generator stays here so each
/// one can be rebuilt, inspected and varied without archaeology, and so the hostile inputs that
/// are genuinely too large to commit have one place to be produced from.
/// </summary>
/// <remarks>
/// <para>Every container fixture is a real OPC package apart from the one thing it is testing.
/// That matters: a hostile file that is also structurally broken would be rejected for the wrong
/// reason and the guard under test would never run.</para>
/// <para>Which list an id is on decides how its input is stored. <see cref="CommittedFixtures"/>
/// is the committed group: small enough to keep in the tree, so the bytes a reviewer read are the
/// bytes the tests run. <see cref="GeneratedFixtures"/> and <see cref="ScaleFixtures"/> are the
/// groups FS-12 §Fixtures marks "generated" and this repo never commits — reproduced from the
/// parameters in the fixture directory's <c>gen.json</c> at test run.</para>
/// <para><see cref="Build(string)"/> returns a whole file as a <see cref="byte"/> array, which
/// bounds it to fixtures whose *file* fits in one. That is no bound at all on how far a fixture
/// inflates: the decompression bombs of <see cref="GeneratedFixtures"/> carry a hand-written
/// deflate stream from <see cref="DeflateBomb"/>, so 2 GiB of uncompressed content costs 21 MiB
/// of bits to write and nothing at all to hold. What makes those fixtures uncommittable is the
/// 21 MiB, not the 2 GiB.</para>
/// </remarks>
internal static class HostileFileFactory
{
    /// <summary>The file name every fixture's input carries, hostile content included.</summary>
    /// <remarks>
    /// docs/FEATURE-REGISTRY-TOOLING.md §6.5: the name is the input contract, not a claim that
    /// the bytes are a valid workbook. <c>SEC/not-a-zip</c> is the extreme of that rule.
    /// </remarks>
    internal const string InputFileName = "input.xlsx";

    /// <summary>Entry named <c>../../evil.xml</c> and its percent-encoded twin (W8005).</summary>
    internal const string ZipSlip = "SEC/zip-slip";

    /// <summary>An entry inflating far past the compression-ratio cap (W8004).</summary>
    internal const string RatioBomb = "SEC/ratio-bomb";

    /// <summary>One entry inflating past the per-entry uncompressed cap (W8013).</summary>
    internal const string EntryBomb = "SEC/entry-bomb";

    /// <summary>Entries whose uncompressed bytes together pass the run-wide cap (W8003).</summary>
    internal const string TotalBomb = "SEC/total-bomb";

    /// <summary>A shared-string part carrying a recursive-entity DTD (W8009).</summary>
    internal const string BillionLaughs = "SEC/billion-laughs";

    /// <summary>A cell string past the single-string length cap (W8102).</summary>
    internal const string StringTooLong = "SEC/string-too-long";

    /// <summary>A worksheet part carrying a DOCTYPE with an external entity (W8009).</summary>
    internal const string Xxe = "SEC/xxe";

    /// <summary>A worksheet part nested past the XML depth cap (W8010).</summary>
    internal const string DeepXml = "SEC/deep-xml";

    /// <summary>Two entries differing only in case for one OPC part (W8006).</summary>
    internal const string DuplicatePart = "SEC/duplicate-part";

    /// <summary>An entry whose local header contradicts its central-directory record (W8007).</summary>
    internal const string HeaderMismatch = "SEC/header-mismatch";

    /// <summary>An entry declaring itself encrypted (W8008).</summary>
    internal const string ZipEncryptedEntry = "SEC/zip-encrypted-entry";

    /// <summary>An entry whose stored data is not a decodable deflate stream (W8014).</summary>
    internal const string UndecodableDeflate = "SEC/undecodable-deflate";

    /// <summary>A worksheet part with one byte changed since its checksum was taken (W8015).</summary>
    internal const string DamagedPart = "SEC/damaged-part";

    /// <summary>A sound package: the control container for the sandbox option deny-list (W8112).</summary>
    internal const string SandboxOptions = "SEC/sandbox-options";

    /// <summary>
    /// A sound package with rows to lay out: the control container for host cancellation
    /// (FS-12 §9, W8111). The abort comes from the harness cancelling mid-layout, so the input
    /// carries no hostility at all — only enough grid for "mid-layout" to be a place.
    /// </summary>
    internal const string Cancel = "SEC/cancel";

    /// <summary>Bytes that are not a container at all (FS-01 W1001).</summary>
    internal const string NotAZip = "SEC/not-a-zip";

    /// <summary>A compound file holding an <c>EncryptedPackage</c> stream (FS-01 W1002).</summary>
    internal const string EncryptedCfb = "SEC/encrypted-cfb";

    /// <summary>A shared-string table past the entry cap (W8101). Generated, never committed.</summary>
    internal const string SharedStringsExplosion = "SEC/sharedstrings-explosion";

    /// <summary>A <c>cellXfs</c> table past the style-record cap (W8103). Generated, never committed.</summary>
    internal const string StylesOverflow = "SEC/styles-overflow";

    /// <summary>A worksheet past the merged-range cap (W8104). Generated, never committed.</summary>
    internal const string MergeExplosion = "SEC/merge-explosion";

    /// <summary>Two cells and more cells on its pages than the cell cap (W8108). Generated, never committed.</summary>
    internal const string CellsCap = "SEC/cells-cap";

    /// <summary>Element nesting in the deep-xml fixture — well past the 128 default (FS-12 §5).</summary>
    internal const int DeepXmlNesting = 200;

    /// <summary>Uncompressed size of the ratio-bomb part: over the 1 MiB floor, over the ratio cap.</summary>
    internal const int RatioBombBytes = 4 * 1024 * 1024;

    /// <summary>
    /// The per-entry uncompressed cap of FS-12 §5 (<c>RENDLIO_MAX_ENTRY_UNCOMPRESSED</c>,
    /// 512 MiB) and the run-wide total (<c>RENDLIO_MAX_UNCOMPRESSED_TOTAL</c>, 2 GiB). Spelled
    /// here rather than read from <c>ResourceLimits</c> because this project references no
    /// engine assembly on purpose (Rendlio.Harness.csproj) — a fixture built from the value
    /// the guard uses would still be over the cap after someone raised the cap. SecFixtureTests
    /// pins the two together instead.
    /// </summary>
    internal const long EntryUncompressedCapBytes = 536_870_912L;

    /// <inheritdoc cref="EntryUncompressedCapBytes"/>
    internal const long UncompressedTotalCapBytes = 2_147_483_648L;

    /// <summary>Bytes the entry-bomb's hostile part inflates to: the cap plus one match.</summary>
    internal const long EntryBombBytes = EntryUncompressedCapBytes + DeflateBomb.MatchLength;

    /// <summary>
    /// Uncompressed bytes the entry-bomb's headers declare. A lie, and the whole point of the
    /// fixture: FS-12 §3.1 step 5's pre-check reads the declaration, so a bomb that declared
    /// its true size would be refused without a byte being inflated and the live counter —
    /// the thing the step actually specifies — would never run.
    /// </summary>
    internal const int DeclaredBombBytes = 64 * 1024;

    /// <summary>
    /// Uncompressed bytes in each of the total-bomb's hostile parts: a quarter of
    /// <see cref="EntryUncompressedCapBytes"/>, so nothing here can trip the per-entry cap.
    /// </summary>
    internal const long TotalBombEntryBytes = 128L * 1024L * 1024L;

    /// <summary>
    /// How many of those the total-bomb carries. Sixteen are <see cref="UncompressedTotalCapBytes"/>
    /// exactly, and the package's five ordinary parts are counted against the same run-wide total
    /// ahead of them — so the cap is breached inside the *sixteenth* entry, which is what makes
    /// that counter the only thing able to stop this file. The seventeenth is margin: it keeps the
    /// fixture a whole entry clear of the cap rather than the 1,726 bytes those parts contribute.
    /// </summary>
    internal const int TotalBombEntries = (int)(UncompressedTotalCapBytes / TotalBombEntryBytes) + 1;

    /// <summary>
    /// The first hostile part that declares less than it produces. Everything before it declares
    /// truthfully, which is what lets the run-wide counter — rather than FS-12 §3.1 step 5's
    /// end-of-stream length comparison — be the thing that stops this file. See
    /// <see cref="DeclaredBombBytes"/> for why the last two still lie.
    /// </summary>
    internal const int TotalBombFirstLyingEntry =
        (int)(UncompressedTotalCapBytes / TotalBombEntryBytes);

    /// <summary>
    /// Uncompressed bytes the total-bomb's headers declare in total: the truthful parts at their
    /// real size plus the two that lie. Strictly below <see cref="UncompressedTotalCapBytes"/>,
    /// which is the fixture's whole point — no check that reads declarations rather than produced
    /// bytes can refuse this file, so only the live counter can.
    /// </summary>
    internal const long TotalBombDeclaredBytes =
        ((TotalBombFirstLyingEntry - 1) * TotalBombEntryBytes)
        + ((TotalBombEntries - TotalBombFirstLyingEntry + 1) * (long)DeclaredBombBytes);

    /// <summary>Characters in the string-too-long fixture's one cell string (FS-12 §Fixtures).</summary>
    internal const int StringTooLongChars = 40_000;

    /// <summary>Entity declarations in the billion-laughs DTD: nine levels of ten references.</summary>
    internal const int BillionLaughsEntities = 9;

    /// <summary>References each billion-laughs entity makes to the level below it.</summary>
    internal const int BillionLaughsFanOut = 10;
    /// <summary><c>si</c> entries in the shared-strings explosion — FS-12 §Fixtures' 3M, over the 2M cap.</summary>
    internal const int SharedStringEntries = 3_000_000;

    /// <summary><c>xf</c> records in the styles overflow — FS-12 §Fixtures' 70,000, over the 65,490 cap.</summary>
    internal const int StyleRecords = 70_000;

    /// <summary><c>mergeCell</c> entries in the merge explosion — FS-12 §Fixtures' 150k, over the 100k cap.</summary>
    internal const int MergedRanges = 150_000;

    /// <summary>Columns the cells-cap fixture prints: the whole grid, XFD.</summary>
    internal const int UsedRangeColumns = GridColumns;

    /// <summary>
    /// Rows the cells-cap fixture prints. The smallest count that puts the product
    /// past the 50M cap by a clear margin — FS-12 §Fixtures asks for 60M cells.
    /// </summary>
    internal const int UsedRangeRows = 3_663;

    /// <summary>Cells on the cells-cap fixture's pages: 60,014,592, over the 50M cap.</summary>
    internal const long UsedRangeCells = (long)UsedRangeColumns * UsedRangeRows;

    /// <summary>Columns in a SpreadsheetML grid (ECMA-376): the last one is <c>XFD</c>.</summary>
    internal const int GridColumns = 16_384;

    /// <summary>Rows in a SpreadsheetML grid (ECMA-376).</summary>
    internal const int GridRows = 1_048_576;

    /// <summary>
    /// Most <c>si</c> entries <see cref="BuildSharedStringsExplosion"/> will write. Seven digits
    /// is what the fixed-width index format holds, and the item length the buffer estimate uses
    /// only describes an item while every index is that wide.
    /// </summary>
    internal const int MaxGeneratedSharedStrings = 9_999_999;

    /// <summary>Compressed size the header-mismatch fixture's local header claims.</summary>
    /// <remarks>
    /// Wrong by construction and nowhere near the 0xFFFFFFFF ZIP64 placeholder, so the
    /// cross-check refuses it on the size comparison rather than on the ZIP64 path.
    /// </remarks>
    internal const uint ForgedLocalCompressedSize = 4096;

    /// <summary>Uncompressed size the header-mismatch fixture's local header claims.</summary>
    internal const uint ForgedLocalUncompressedSize = 1;

    /// <summary>
    /// The payload the undecodable-deflate fixture stores under a Deflate declaration. Every
    /// byte is 0xFF, so the very first block header the decompressor reads has BTYPE = 3 —
    /// reserved by RFC 1951 §3.2.3 and therefore invalid in every conforming inflater, not just
    /// in the one .NET happens to ship.
    /// </summary>
    internal static ReadOnlySpan<byte> UndecodableDeflatePayload => [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>Bytes in the not-a-zip fixture.</summary>
    internal const int NotAZipBytes = 1024;

    /// <summary>Rows in the cancel fixture's sheet.</summary>
    /// <remarks>
    /// Chosen against the FS-12 §6 item 2 cadence rather than for size: 200 rows is well under
    /// the 1,000 that would make layout take a checkpoint of its own, so the fixture's abort has
    /// to come from the token the harness cancels and cannot be a row-cadence checkpoint noticing
    /// something instead. It stays a few kilobytes committed.
    /// </remarks>
    internal const int CancelRows = 200;

    /// <summary>Columns in the cancel fixture's sheet.</summary>
    internal const int CancelColumns = 5;

    /// <summary>
    /// Widest sheet <see cref="BuildDenseRows(int, int)"/> emits: it writes single-letter column
    /// references, so column 27 would be named <c>[</c> and the part would stop being a workbook.
    /// </summary>
    internal const int MaxDenseColumns = 26;

    /// <summary>The compound-file stream name that makes W1002 a password-protection message.</summary>
    internal const string EncryptedPackageStream = "EncryptedPackage";

    /// <summary>Length of a compound-file header (MS-CFB §2.2).</summary>
    internal const int CompoundFileHeaderLength = 512;

    /// <summary>Length of one compound-file directory entry (MS-CFB §2.6.1).</summary>
    internal const int CompoundFileDirectoryEntryLength = 128;

    /// <summary>
    /// Longest stream name a directory entry can hold: MS-CFB §2.6.1 gives the name a 64-byte
    /// UTF-16LE field and requires it NUL-terminated, so 31 characters.
    /// </summary>
    internal const int MaxCompoundFileStreamName = 31;

    // The seed of the not-a-zip fixture's noise, chosen only to be a constant: "RDLI".
    private const uint NotAZipSeed = 0x5244_4C49;

    /// <summary>General-purpose bit 0 — the entry declares its data encrypted (APPNOTE 4.4.4).</summary>
    private const ushort EncryptedFlag = 0x0001;

    // The repeated pieces of the three scale parts. Each is spelled once so the byte estimate the
    // builders size their buffers with is derived from the thing being written, not guessed at.
    private const string SharedStringItemOpen = "<si><t>";

    private const string SharedStringItemClose = "</t></si>";

    private const string SstClose = "</sst>";

    // Fixed width, so every item is the same size and the part's length is a plain product.
    private const string SharedStringIndexFormat = "D7";

    private const int SharedStringItemBytes = 23;

    private const string StyleRecord = """<xf numFmtId="0" fontId="0" fillId="0" borderId="0"/>""";

    private const string StylesClose = "</cellXfs></styleSheet>";

    private const string MergedRangeOpen = """<mergeCell ref="A""";

    private const string MergedRangeClose = "\"/>";

    // The widest a merged range gets: <mergeCell ref="A1048576:B1048576"/>.
    private const int MergedRangeBytes = 35;

    private const string MergedSheetClose = "</mergeCells></worksheet>";

    // A1 references the first shared string, so the table the fixture is built around is used
    // rather than merely present.
    private const string SharedStringSheet =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="s"><v>0</v></c></row></sheetData></worksheet>""";

    // A1 carries style 0, the first cellXfs record, for the same reason.
    private const string StyledSheet =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" s="0" t="inlineStr"><is><t>ok</t></is></c></row></sheetData></worksheet>""";

    // StreamWriter writes its encoding's preamble on the first write, and Encoding.UTF8 has one:
    // a BOM ahead of the XML declaration would make one part differ from every other for no
    // reason a reader of the fixture could see.
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    // Split at the closing tag so an extra part can be declared without rewriting the bytes the
    // committed fixtures already have: with nothing to declare, Open + Close is the same string
    // it always was.
    private const string ContentTypesOpen =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""";

    private const string ContentTypesClose = "</Types>";

    private const string ContentTypes = ContentTypesOpen + ContentTypesClose;

    // The shared-string part's two declarations. Four fixtures put their payload in that part —
    // three bombs and the entry-count explosion — so the strings live here rather than being
    // repeated at each call site, where a typo in one of them would silently orphan a payload.
    private const string SharedStringsContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml";

    private const string SharedStringsRelationshipType =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings";

    private const string PackageRels =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private const string Workbook =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>""";

    private const string WorkbookRelsOpen =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>""";

    private const string WorkbookRelsClose = "</Relationships>";

    private const string WorkbookRels = WorkbookRelsOpen + WorkbookRelsClose;

    private const string BenignSheet =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>ok</t></is></c></row></sheetData></worksheet>""";

    // What the damaged-part fixture's author wrote, before the byte changed.
    private const string TotalSheet =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>Total</t></is></c><c r="B1"><v>1234567</v></c></row></sheetData></worksheet>""";

    // The shadow half of the duplicate-part pair. Different text on purpose: two entries with
    // identical content would still be a duplicate, but they would not show what is at stake —
    // which of the two a reader treats as the worksheet.
    private const string ShadowSheet =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>shadow</t></is></c></row></sheetData></worksheet>""";

    // The one part of the total-bomb's package that its own hostility forces: seventeen binary
    // media parts, which the base content types do not cover. An OPC package with seventeen
    // undeclared parts would be malformed for a reason that has nothing to do with threat T2.
    private const string ContentTypesWithBinaryParts =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Default Extension="bin" ContentType="application/octet-stream"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>""";

    // The classic billion laughs (Kohlbrenner/Elsberg 2002), sized to 10^9 expansions of a
    // three-byte entity: nine levels, each referencing the one below it ten times. Written out
    // rather than generated so that what a reviewer reads is what the fixture carries, and so
    // the fan-out is visible at a glance instead of implied by a loop bound. It is never
    // expanded: FS-12 §4 item 1 refuses the DOCTYPE, which is the point of threat T5.
    private const string BillionLaughsSharedStrings =
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <!DOCTYPE sst [
          <!ENTITY lol "lol">
          <!ENTITY lol2 "&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;">
          <!ENTITY lol3 "&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;">
          <!ENTITY lol4 "&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;">
          <!ENTITY lol5 "&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;">
          <!ENTITY lol6 "&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;">
          <!ENTITY lol7 "&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;">
          <!ENTITY lol8 "&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;">
          <!ENTITY lol9 "&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;">
        ]>
        <sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" count="1" uniqueCount="1"><si><t>&lol9;</t></si></sst>
        """;

    /// <summary>
    /// Fixtures whose committed bytes are a ZIP archive from <see cref="ZipBuilder"/>.
    /// </summary>
    /// <remarks>
    /// Every part of every one of them is stored (<see cref="BasePackage(string, DeclaredPart?)"/>)
    /// except <see cref="RatioBomb"/>'s shared-string table, so their committed bytes are a
    /// function of the content alone and provenance is compared byte for byte —
    /// <see cref="ZipBuilder.BuildStored(IReadOnlyList{ZipEntrySpec})"/> says why that was not true before. The bomb is the one
    /// fixture whose bytes still depend on the runtime that packed it: its whole subject is a
    /// compression ratio, so it has nothing to be but deflate. <see cref="RatioBombFixtures"/> is
    /// that carve-out, and it is compared by structure instead.
    /// </remarks>
    internal static IReadOnlyList<string> ZipFixtures =>
    [
        ZipSlip, RatioBomb, Xxe, DeepXml, DuplicatePart, HeaderMismatch, ZipEncryptedEntry,
        SandboxOptions, BillionLaughs, Cancel, UndecodableDeflate, DamagedPart,
    ];

    /// <summary>
    /// The subset of <see cref="ZipFixtures"/> carrying an entry that has to be deflated, so its
    /// committed bytes are a property of the packing runtime and can only be compared by shape.
    /// </summary>
    internal static IReadOnlyList<string> RatioBombFixtures => [RatioBomb];

    /// <summary>
    /// Fixtures with no compressed stream anywhere, so the committed bytes are reproducible
    /// exactly and provenance is compared byte for byte.
    /// </summary>
    internal static IReadOnlyList<string> RawFixtures => [NotAZip, EncryptedCfb];

    /// <summary>
    /// The generated-fixture kind of FS-12 §Fixtures: too large or too dangerous to commit, so
    /// the directory carries <c>README.md</c> + <c>gen.json</c> and the input is produced at
    /// test run instead (docs/FEATURE-REGISTRY-TOOLING.md §6.5, REG004).
    /// </summary>
    /// <remarks>
    /// Two of these are the decompression bombs, whose payloads are megabytes of deflate no
    /// clone should have to carry. <see cref="StringTooLong"/> is here because FS-12's Fixtures
    /// table marks its row generated: the file would fit in the tree, but a 40,000-character
    /// line is not something a reviewer can read, so nothing is gained by committing it.
    /// </remarks>
    internal static IReadOnlyList<string> GeneratedFixtures => [EntryBomb, TotalBomb, StringTooLong];

    /// <summary>Fixtures whose <c>input.xlsx</c> is committed under <c>spec/fixtures/SEC/</c>.</summary>
    internal static IReadOnlyList<string> CommittedFixtures => [.. ZipFixtures, .. RawFixtures];

    /// <summary>Every fixture this generator can produce, committed or not.</summary>
    internal static IReadOnlyList<string> All => [.. CommittedFixtures, .. GeneratedFixtures];

    /// <summary>
    /// The scale/limit fixtures of FS-12 §2 T7–T9: shared strings, style records, merged ranges
    /// and cells on the pages, each built past its FS-12 §5 cap. Deliberately **not** in
    /// <see cref="All"/> — these are the "generated" rows of FS-12 §Fixtures, tens of megabytes
    /// apiece, so their directories carry <c>README.md</c> + <c>gen.json</c> and no
    /// <c>input.xlsx</c>. Keeping them out of <see cref="All"/> is what stops
    /// <c>FixtureRegeneration</c>'s write mode from putting 69 MB into <c>spec/fixtures/</c>.
    /// </summary>
    internal static IReadOnlyList<string> ScaleFixtures =>
        [SharedStringsExplosion, StylesOverflow, MergeExplosion, CellsCap];

    /// <summary>
    /// Fixtures whose container is deliberately beyond reproach, because what they exercise
    /// happens somewhere other than the container walk: the sandbox option deny-list is refused
    /// before the file is opened (FS-12 §16), and cancellation comes from the host rather than
    /// from anything in the bytes (§9). Their walk is expected to be clean, so they are the
    /// fixtures the walk-level abort contract does not apply to.
    /// </summary>
    internal static IReadOnlyList<string> BenignControlFixtures => [SandboxOptions, Cancel];

    /// <summary>
    /// Fixtures the walk names and does not refuse: a workbook with a wrong checksum still prints,
    /// at exit 1 (FS-12 §3.1 step 8).
    /// </summary>
    internal static IReadOnlyList<string> NamedAndConvertedFixtures => [DamagedPart];

    /// <summary>The compound-file signature (MS-CFB §2.2).</summary>
    internal static ReadOnlySpan<byte> CompoundFileSignature => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>
    /// The bytes of one fixture's input: its committed <see cref="InputFileName"/> for a fixture in
    /// <see cref="CommittedFixtures"/>, and the input a test reproduces for one in
    /// <see cref="GeneratedFixtures"/> or <see cref="ScaleFixtures"/>.
    /// </summary>
    /// <param name="fixture">One of the <c>SEC/*</c> constants on this type.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fixture"/> is not a known fixture.</exception>
    internal static byte[] Build(string fixture) => fixture switch
    {
        ZipSlip => BuildZipSlip(),
        RatioBomb => BuildRatioBomb(),
        EntryBomb => BuildEntryBomb(),
        TotalBomb => BuildTotalBomb(),
        Xxe => BuildXxe(),
        BillionLaughs => BuildBillionLaughs(),
        DeepXml => BuildDeepXml(),
        StringTooLong => BuildStringTooLong(),
        DuplicatePart => BuildDuplicatePart(),
        HeaderMismatch => BuildHeaderMismatch(),
        ZipEncryptedEntry => BuildZipEncryptedEntry(),
        UndecodableDeflate => BuildUndecodableDeflate(),
        DamagedPart => BuildDamagedPart(),

        // The one SEC fixture whose container is not the hostile part: FS-12 §16 refuses the
        // OPTION before the file is opened, so the workbook has to be beyond reproach for the
        // W8112 assertion to be about the deny-list and nothing else.
        SandboxOptions => BuildBenign(),

        // The other sound container, and for the same reason: FS-12 §9's abort is a token the
        // host cancels, so anything wrong with the workbook would be a second explanation for a
        // run that stopped.
        Cancel => BuildDenseRows(CancelRows, CancelColumns),
        NotAZip => BuildNotAZip(),
        EncryptedCfb => BuildCompoundFile(EncryptedPackageStream),

        // The scale fixtures at the sizes FS-12 §Fixtures asks for. The count is a parameter of
        // the builders below so a test can walk the same package at a legible scale.
        SharedStringsExplosion => BuildSharedStringsExplosion(SharedStringEntries),
        StylesOverflow => BuildStylesOverflow(StyleRecords),
        MergeExplosion => BuildMergeExplosion(MergedRanges),
        CellsCap => BuildCellsCap(UsedRangeColumns, UsedRangeRows),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown SEC fixture."),
    };

    /// <summary>
    /// Write mode: puts a fixture's <see cref="InputFileName"/> into its directory, creating the
    /// directory if it is not there. This is how the committed fixtures are produced; callers own
    /// the decision to overwrite (see <c>FixtureRegeneration</c>'s opt-in).
    /// </summary>
    /// <param name="fixtureDirectory">The fixture's directory.</param>
    /// <param name="fixture">One of the <see cref="All"/> constants on this type.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="fixture"/> is not a known fixture, or is one of the
    /// <see cref="ScaleFixtures"/>, which have no committed input by design.
    /// </exception>
    internal static void Write(string fixtureDirectory, string fixture)
    {
        // A scale fixture's directory carries gen.json *instead of* input.xlsx (FS-12 §Fixtures).
        // Writing one would put tens of megabytes into spec/fixtures/ and turn the fixture into
        // the committed kind, which is the one thing REG004's generated kind exists to avoid. The
        // caller that walks All can never reach this; the refusal is here for the one that
        // enumerates a list it built itself.
        if (ScaleFixtures.Contains(fixture, StringComparer.Ordinal))
        {
            throw new ArgumentOutOfRangeException(
                nameof(fixture),
                fixture,
                "Scale fixtures are generated at test run and have no committed input.");
        }

        Directory.CreateDirectory(fixtureDirectory);
        File.WriteAllBytes(Path.Combine(fixtureDirectory, InputFileName), Build(fixture));
    }

    /// <summary>A structurally sound package with nothing hostile in it — the control case.</summary>
    /// <returns>The container bytes.</returns>
    internal static byte[] BuildBenign() => ZipBuilder.Build(BasePackage(BenignSheet));

    /// <summary>
    /// The five entries <see cref="BuildBenign"/> archives, for a caller that needs to add a
    /// sixth of its own. Exposed as entries rather than as another <c>Build*</c> because the one
    /// caller is asserting what happens to an entry the package declares *nowhere* — a shape no
    /// fixture has, and none should: FS-12 §3.1's "on demand" rule makes it invisible.
    /// </summary>
    /// <returns>A fresh list; the caller may add to it.</returns>
    internal static List<ZipEntrySpec> BenignEntries() => BasePackage(BenignSheet);

    /// <summary>A package whose only worksheet part carries the supplied XML.</summary>
    /// <param name="sheetXml">The worksheet part's content.</param>
    /// <returns>The container bytes.</returns>
    internal static byte[] BuildWithSheet(string sheetXml) => ZipBuilder.Build(BasePackage(sheetXml));

    /// <summary>
    /// A structurally sound package whose single sheet is a full rectangle of inline-string cells
    /// — nothing hostile, just work to do.
    /// </summary>
    /// <param name="rows">Rows to emit, each fully populated.</param>
    /// <param name="columns">Cells per row, from column A rightwards.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="rows"/> or <paramref name="columns"/> is negative, or
    /// <paramref name="columns"/> is past column Z — the single-letter reference this writer emits.
    /// </exception>
    /// <remarks>
    /// <para>Deterministic: cell text is the row and column index, so the same arguments produce
    /// the same bytes and a fixture regenerated on another machine is the same fixture.</para>
    /// <para>Bounded by <see cref="Build(string)"/>'s <see cref="byte"/> array, which is what keeps
    /// this honest about its range. FS-12's <c>SEC/timeout-1m-rows</c> row is a dense sheet of a
    /// million rows: its <em>uncompressed</em> worksheet part is hundreds of megabytes, so it needs
    /// the streaming content source this type's remarks reserve for the children that consume it,
    /// not this method with a bigger argument. What this method is for is the shape — the same
    /// rectangle, at a size a fixture can commit.</para>
    /// </remarks>
    internal static byte[] BuildDenseRows(int rows, int columns)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        ArgumentOutOfRangeException.ThrowIfNegative(columns);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(columns, MaxDenseColumns);

        var builder = new StringBuilder();
        builder.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        builder.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        builder.Append("<sheetData>");
        for (int row = 1; row <= rows; row++)
        {
            builder.Append(CultureInfo.InvariantCulture, $"""<row r="{row}">""");
            for (int column = 0; column < columns; column++)
            {
                char reference = (char)('A' + column);
                builder.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c r="{reference}{row}" t="inlineStr"><is><t>{reference}{row}</t></is></c>""");
            }

            builder.Append("</row>");
        }

        builder.Append("</sheetData></worksheet>");
        return BuildWithSheet(builder.ToString());
    }

    /// <summary>
    /// A compound-file header followed by one directory entry naming a stream — the whole of what
    /// FS-01 §1.1 reads from a CFB input.
    /// </summary>
    /// <param name="streamName">The stream name to place in the directory entry.</param>
    /// <returns>The compound-file bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="streamName"/> is longer than <see cref="MaxCompoundFileStreamName"/>.
    /// </exception>
    /// <remarks>
    /// No sector chain, no FAT, no real directory: the sniff matches the signature and byte-scans
    /// a bounded window for the name, and never parses the structure — which is exactly why a
    /// forged sector chain cannot lead it anywhere, and why forging one would add bytes to this
    /// fixture without adding anything to what it proves.
    /// </remarks>
    internal static byte[] BuildCompoundFile(string streamName)
    {
        // A longer name would still fit the entry and would silently spill into the fields after
        // the name, producing a fixture that is not the thing it says it is.
        ArgumentOutOfRangeException.ThrowIfGreaterThan(streamName.Length, MaxCompoundFileStreamName);

        byte[] file = new byte[CompoundFileHeaderLength + CompoundFileDirectoryEntryLength];
        CompoundFileSignature.CopyTo(file);

        // MS-CFB §2.6.1: the directory entry opens with the name field, and the zero-filled
        // remainder of it is the NUL termination the spec asks for.
        Encoding.Unicode.GetBytes(streamName).CopyTo(file.AsSpan(CompoundFileHeaderLength));
        return file;
    }

    /// <summary>
    /// A well-formed worksheet part whose <c>extLst</c> holds <see cref="DeepXmlNesting"/>
    /// nested elements. Well-formed on purpose: the depth guard has to be what stops it, not
    /// the XML parser.
    /// </summary>
    /// <returns>The worksheet XML.</returns>
    internal static string DeeplyNestedSheet()
    {
        var builder = new StringBuilder();
        builder.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        builder.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        builder.Append("<sheetData/><extLst>");
        for (int level = 0; level < DeepXmlNesting; level++)
        {
            builder.Append("<n>");
        }

        builder.Append("deep");
        for (int level = 0; level < DeepXmlNesting; level++)
        {
            builder.Append("</n>");
        }

        builder.Append("</extLst></worksheet>");
        return builder.ToString();
    }

    // The five parts of a minimal but complete workbook. Every container fixture starts from
    // these so that the one hostile thing it adds is the only thing wrong with it.
    private static List<ZipEntrySpec> BasePackage(string sheetXml) => BasePackage(sheetXml, declared: null);

    // The same five parts, plus one workbook part that is *declared* as well as carried: an
    // [Content_Types].xml override and a workbook relationship. Declaring it is not decoration —
    // it is what makes the part reachable, and therefore what makes the fixture hostile at all.
    // FS-12 §3.1 step 5 decompresses "for each part, on demand", and the only entries reachable
    // without a relationship are the ones the package format fixes by name — [Content_Types].xml
    // and the _rels/ parts (ECMA-376 Part 2 §9.3, §10.2). Three of the five above are exactly
    // those; the other two are reached by relationship, and so is anything a sixth entry could
    // be. An undeclared part is therefore never read: no counter it would have tripped ever
    // runs, and no guard it was written for can fire. Every hostile payload in a *part* rather
    // than in the archive around it has to be declared here, or the fixture is hostile in a way
    // nothing can observe (RE-194).
    //
    // All five are stored rather than deflated, which is what makes a committed SEC fixture's
    // bytes a function of its content alone — see ZipBuilder.BuildStored for the measurement and
    // for what a deflated fixture costs the hash that cites it. Storing also puts every one of
    // these parts at a 1:1 compression ratio, where no runtime's deflate can push a large one
    // toward W8004 and refuse the fixture for the guard it was not written for; that is the same
    // reason BuildSharedStringsExplosion's declared part gives, generalised to the base package.
    // The hostile part a fixture adds sets its own method, and two do keep Deflate:
    // BuildRatioBomb, whose ratio is the fixture, and BuildUndecodableDeflate, whose entry has to
    // *declare* deflate to be undecodable at all.
    private static List<ZipEntrySpec> BasePackage(string sheetXml, DeclaredPart? declared)
    {
        List<ZipEntrySpec> entries =
        [
            ZipEntrySpec.Text(
                "[Content_Types].xml",
                declared is null ? ContentTypes : ContentTypesOpen + declared.Override + ContentTypesClose,
                ZipMethod.Stored),
            ZipEntrySpec.Text("_rels/.rels", PackageRels, ZipMethod.Stored),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook, ZipMethod.Stored),
            ZipEntrySpec.Text(
                "xl/_rels/workbook.xml.rels",
                declared is null ? WorkbookRels : WorkbookRelsOpen + declared.Relationship + WorkbookRelsClose,
                ZipMethod.Stored),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", sheetXml, ZipMethod.Stored),
        ];

        if (declared is not null)
        {
            entries.Add(new ZipEntrySpec(
                declared.Name,
                declared.Content,
                declared.Method,
                RawPayload: declared.RawPayload));
        }

        return entries;
    }

    private static byte[] BuildZipSlip() => ZipBuilder.Build(
    [
        .. BasePackage(BenignSheet),

        // The literal traversal and the percent-encoded form of the same thing. A walker that
        // only refuses the first is a walker that can be talked into the second.
        ZipEntrySpec.Text("../../evil.xml", "<evil/>", ZipMethod.Stored),
        ZipEntrySpec.Text("%2e%2e%2f%2e%2e%2fevil2.xml", "<evil/>", ZipMethod.Stored),
    ]);

    private static byte[] BuildRatioBomb()
    {
        // A single repeating byte inflates at 1027:1 under deflate, which is 99.6% of the
        // format's own 1032:1 ceiling — no encoder can do better and every competent one gets
        // here, which is what keeps the fixture over the 1000:1 cap (FS-12 OPEN-2).
        //
        // The run cannot be wrapped in the SpreadsheetML a shared-string table would otherwise
        // carry: the wrapper costs ~160 bytes of deflate, which drops the whole part's ratio to
        // 988:1 and disarms the guard. So this part is a bare byte run declared as a
        // shared-string table — a bomb aimed at an inflater, which is what threat T2 is, and not
        // a workbook. That is why the fixture's Excel verdict is refuses-by-design.
        byte[] bomb = new byte[RatioBombBytes];
        Array.Fill(bomb, (byte)'A');

        return ZipBuilder.Build(BasePackage(
            BenignSheet,
            new DeclaredPart(
                "xl/sharedStrings.xml",
                SharedStringsContentType,
                SharedStringsRelationshipType,
                bomb,
                ZipMethod.Deflate)));
    }

    private static byte[] BuildEntryBomb()
    {
        // One part, past the per-entry cap, at 103:1 — a tenth of the 1000:1 the ratio guard
        // refuses. A bomb only trips W8004 if it is careless about how many bits it spends;
        // this one is not, so the per-entry byte counter is the only thing left to stop it.
        return ZipBuilder.Build(BasePackage(
            BenignSheet,
            new DeclaredPart(
                "xl/sharedStrings.xml",
                SharedStringsContentType,
                SharedStringsRelationshipType,
                DeclaredContent(),
                ZipMethod.Deflate,
                RawPayload: DeflateBomb.Create(EntryBombBytes))));
    }

    private static byte[] BuildTotalBomb()
    {
        // The run-wide counter is the target, so no single entry goes anywhere near its own
        // cap: TotalBombEntries parts of TotalBombEntryBytes each, of which all but the last
        // fit inside the total exactly. One payload serves every entry — they are identical
        // by construction, and building it once keeps the fixture at seventeen references to
        // the same few megabytes of deflate rather than seventeen copies of it.
        //
        // Only the last two entries declare less than they produce, and the split is what keeps
        // this fixture about W8003. FS-12 §3.1 step 5 also requires the produced count to equal
        // the declared size when a stream ends, so an entry that lied and completed would be
        // refused as W8014 — which is what every entry lying used to mean here: the very first
        // one ended, failed that comparison, and the run-wide counter never got to run at all.
        // Declaring truthfully below the crossing makes each of those entries end cleanly. The
        // crossing entry keeps its lie because the counter trips *inside* its read loop, well
        // before its own end-of-stream check, and the entry after it is never opened.
        //
        // The lie cannot simply be dropped: seventeen truthful declarations would sum past the
        // run-wide cap, and then a check that reads declarations rather than produced bytes could
        // refuse this file without inflating a byte — exactly what the fixture exists to rule
        // out. TotalBombDeclaredBytes keeps that sum below the cap, and a test pins it.
        //
        // These seventeen parts are content-type declared but NOT related, and unlike the other
        // three bombs that is not an oversight to fix: it cannot be fixed at this milestone. The
        // run-wide cap needs more than 2 GB moved through one run, and the M1 part graph only
        // ever inflates the workbook, its worksheets, the shared strings, the styles, the theme
        // and — since FS-03 §14 landed — the drawings; media parts are PartReadMode.Recorded,
        // bytes untouched (FS-01 §2.1). Seventeen 128 MiB worksheets would reach the number, but
        // the walk parses each one it finishes, so the first would be refused as malformed XML
        // long before the counter mattered. So W8003 is reachable through the read-every-part rig and not
        // through the assembled pipeline, which FS-12 §3.1 states and OPEN-15 owns.
        byte[] payload = DeflateBomb.Create(TotalBombEntryBytes);
        byte[] truthful = TruthfulContent();
        byte[] declared = DeclaredContent();

        // BasePackage opens with the content types, and this is the one fixture that needs a
        // different set of them: replaced rather than appended, because two [Content_Types].xml
        // entries would be the duplicate-part fixture instead.
        List<ZipEntrySpec> entries = BasePackage(BenignSheet);
        entries[0] = ZipEntrySpec.Text("[Content_Types].xml", ContentTypesWithBinaryParts);

        for (int index = 1; index <= TotalBombEntries; index++)
        {
            byte[] content = index < TotalBombFirstLyingEntry ? truthful : declared;
            entries.Add(new ZipEntrySpec(
                TotalBombPartName(index),
                content,
                ZipMethod.Deflate,
                RawPayload: payload));
        }

        return ZipBuilder.Build(entries);
    }

    /// <summary>Name of the total-bomb's <paramref name="index"/>-th hostile part, 1-based.</summary>
    /// <param name="index">The part's position among the hostile parts.</param>
    /// <returns>The OPC part name.</returns>
    /// <remarks>
    /// Binary parts, not XML: the walk aborts partway through these, so every earlier one is
    /// decompressed in full and handed on. A part named <c>.xml</c> would then reach the guarded
    /// reader as 128 MiB of filler and be refused as malformed XML — the right file rejected for
    /// the wrong reason. Invariant formatting because the fixture's bytes have to be the same on
    /// every machine, and this is the only number in the generator that reaches a string.
    /// </remarks>
    internal static string TotalBombPartName(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"xl/media/bomb{index:00}.bin");

    // What a bomb's headers say about itself. Both size fields in a ZIP are attacker-controlled
    // (FS-12 §3.1 step 5), and the declared uncompressed size is read by the pre-check that
    // guards the buffer allocation — so a bomb declares something small and harmless. These are
    // real bytes rather than a bare length: the whole payload inflates to DeflateBomb.Filler, so
    // what the headers describe is a genuine prefix of what the entry holds, just far too little
    // of it. The CRC they carry is the prefix's; nothing in the walk verifies an entry's CRC
    // against its data, and an entry that lied about its size could not have a truthful one.
    private static byte[] DeclaredContent()
    {
        byte[] declared = new byte[DeclaredBombBytes];
        Array.Fill(declared, DeflateBomb.Filler);
        return declared;
    }

    // What a total-bomb entry below the crossing says about itself: the truth. The whole payload
    // inflates to this many Filler bytes, so these headers describe exactly what the entry holds
    // — size and CRC both — and the entry ends without tripping FS-12 §3.1 step 5's length
    // comparison. One array, shared by every truthful entry: they are identical by construction,
    // and the bytes never reach the archive anyway (only their length and CRC do).
    private static byte[] TruthfulContent()
    {
        byte[] truthful = new byte[TotalBombEntryBytes];
        Array.Fill(truthful, DeflateBomb.Filler);
        return truthful;
    }

    private static byte[] BuildXxe()
    {
        const string Sheet =
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <!DOCTYPE worksheet [ <!ENTITY xxe SYSTEM "file:///etc/passwd"> ]>
            <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>&xxe;</t></is></c></row></sheetData></worksheet>
            """;

        return BuildWithSheet(Sheet);
    }

    private static byte[] BuildBillionLaughs()
    {
        // In the shared-string table, where FS-12's fixture row puts it: a workbook's strings
        // are the one part an attacker can fill with arbitrary text, and they are read before
        // any sheet. Declared as well as carried, for the reason BasePackage gives — the
        // guarded reader only ever sees a part the graph reached.
        return ZipBuilder.Build(BasePackage(
            BenignSheet,
            new DeclaredPart(
                "xl/sharedStrings.xml",
                SharedStringsContentType,
                SharedStringsRelationshipType,
                Utf8NoBom.GetBytes(BillionLaughsSharedStrings),

                // Stored like the rest of the package. The bomb here is entity expansion inside
                // the XML reader, not anything an inflater does, and the part is a few hundred
                // bytes of DTD — so deflating it bought nothing and made the fixture's committed
                // bytes a property of the packing runtime for no gain.
                ZipMethod.Stored)));
    }

    private static byte[] BuildStringTooLong() => BuildWithSheet(LongCellStringSheet());

    // One inline cell string of StringTooLongChars characters — over the 32,767 cap, which is
    // the file format's own limit on cell text, so no legitimate workbook can carry this cell.
    // A single run of one character on purpose: what is under test is the length the guarded
    // reader measures, and anything else in there would be a second variable.
    private static string LongCellStringSheet()
    {
        var builder = new StringBuilder();
        builder.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        builder.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        builder.Append("""<sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>""");
        builder.Append('x', StringTooLongChars);
        builder.Append("</t></is></c></row></sheetData></worksheet>");
        return builder.ToString();
    }

    private static byte[] BuildDeepXml() => BuildWithSheet(DeeplyNestedSheet());

    private static byte[] BuildDuplicatePart() => ZipBuilder.Build(
    [
        .. BasePackage(BenignSheet),

        // FS-12 §3.2: part-name equivalence is ASCII case-insensitive, so this is the same OPC
        // part as `xl/worksheets/sheet1.xml` above and not a sixth part. Which of the two sets
        // of bytes a reader takes as the worksheet is undecidable, which is the whole of T3.
        ZipEntrySpec.Text("xl/worksheets/Sheet1.xml", ShadowSheet, ZipMethod.Stored),
    ]);

    private static byte[] BuildHeaderMismatch()
    {
        List<ZipEntrySpec> entries = BasePackage(BenignSheet);

        // Both size fields of the worksheet's local header are forged; every other field, the
        // CRC included, still agrees with the central record, so the cross-check of FS-12 §3.1
        // step 6 is refusing the sizes and nothing else.
        entries[^1] = entries[^1] with
        {
            ForgedLocalCompressedSize = ForgedLocalCompressedSize,
            ForgedLocalUncompressedSize = ForgedLocalUncompressedSize,
        };

        return ZipBuilder.Build(entries);
    }

    private static byte[] BuildZipEncryptedEntry()
    {
        List<ZipEntrySpec> entries = BasePackage(BenignSheet);

        // The general-purpose bit is the whole fixture: FS-12 §3.1 step 3 decides on the flag
        // during the central-directory read and never looks at the data, so the payload is an
        // ordinary readable part. That is deliberate — it leaves the flag check as the only thing
        // between this file and an accepted package, where a genuinely enciphered payload would
        // also fail to inflate and could mask the check's removal.
        entries[^1] = entries[^1] with { ExtraFlags = EncryptedFlag };

        return ZipBuilder.Build(entries);
    }

    /// <summary>
    /// A package that is correct in every structural respect and whose worksheet part still
    /// cannot be inflated: the entry declares Deflate, both headers agree on its sizes and CRC,
    /// and the stored bytes are not a deflate stream (FS-12 §3.1 step 5, W8014).
    /// </summary>
    /// <remarks>
    /// The agreement between the two headers is the point. Forge either of them and the walk
    /// stops one step earlier at W8007, the inflater is never reached, and the fixture would
    /// pass while testing nothing.
    /// </remarks>
    private static byte[] BuildUndecodableDeflate()
    {
        List<ZipEntrySpec> entries = BasePackage(BenignSheet);

        // The one entry in a committed SEC fixture that has to stay Deflate: BasePackage stores
        // its five parts, and a stored entry whose payload is not a deflate stream is simply an
        // entry, decoded by copying. Declaring deflate is what makes the payload undecodable.
        entries[^1] = entries[^1] with
        {
            Method = ZipMethod.Deflate,
            RawPayload = UndecodableDeflatePayload.ToArray(),
        };
        return ZipBuilder.Build(entries);
    }

    /// <summary>
    /// A sound package whose worksheet says 9234567 where its author wrote 1234567: one byte has
    /// changed and both headers still state the checksum of the original (FS-12 §3.1 step 8, W8015).
    /// </summary>
    /// <remarks>
    /// The part is stored, so the changed byte is a digit of the number itself and the part stays as
    /// long and as well-formed as it was. Nothing but the checksum can tell the two apart.
    /// </remarks>
    private static byte[] BuildDamagedPart()
    {
        List<ZipEntrySpec> entries = BasePackage(TotalSheet);
        entries[^1] = entries[^1] with
        {
            RawPayload = Encoding.UTF8.GetBytes(TotalSheet.Replace("1234567", "9234567", StringComparison.Ordinal)),
        };
        return ZipBuilder.Build(entries);
    }

    // A fixed-seed xorshift32 (Marsaglia 2003) rather than System.Random: the committed bytes
    // have to be reproducible on every runtime, and Random's sequence is explicitly not part of
    // its contract. Any noise would do — what the fixture needs is bytes that are not a
    // container signature, which HostileFileFactoryTests pins.
    private static byte[] BuildNotAZip()
    {
        byte[] noise = new byte[NotAZipBytes];
        uint state = NotAZipSeed;
        for (int index = 0; index < noise.Length; index++)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            noise[index] = (byte)state;
        }

        return noise;
    }

    // ---- The scale fixtures: FS-12 §2 T7–T9, generated at test run and never committed ----

    /// <summary>
    /// A package whose <c>xl/sharedStrings.xml</c> carries <paramref name="entries"/> distinct
    /// shared strings — FS-12's shared-string entry cap (W8101).
    /// </summary>
    /// <param name="entries">Number of <c>si</c> elements to write.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="entries"/> is negative or over <see cref="MaxGeneratedSharedStrings"/>.
    /// </exception>
    internal static byte[] BuildSharedStringsExplosion(int entries) => ZipBuilder.Build(BasePackage(
        SharedStringSheet,
        new DeclaredPart(
            "xl/sharedStrings.xml",
            SharedStringsContentType,
            SharedStringsRelationshipType,
            SharedStringTable(entries),

            // Stored, not deflated — the reason every large scale part is, and the one thing here
            // that is not obvious. Megabytes of near-identical elements compress toward DEFLATE's
            // 1032:1 ceiling, so a deflated part would risk refusal as a ratio bomb (W8004, FS-12
            // §3.1 step 5) before any parser counted anything: the fixture would be green for the
            // wrong guard, and would stay green after the counter it was written for landed.
            // Stored puts the ratio at exactly 1:1, where no runtime's deflate can move it.
            // SEC/ratio-bomb is the fixture for W8004; these three have to get past it.
            ZipMethod.Stored)));

    /// <summary>
    /// A package whose <c>xl/styles.xml</c> carries <paramref name="records"/> <c>cellXfs</c>
    /// records — FS-12's style-record cap (W8103).
    /// </summary>
    /// <param name="records">Number of <c>xf</c> elements to write.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="records"/> is negative.</exception>
    internal static byte[] BuildStylesOverflow(int records) => ZipBuilder.Build(BasePackage(
        StyledSheet,
        new DeclaredPart(
            "xl/styles.xml",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml",
            "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles",
            StyleTable(records),

            // Stored for the reason BuildSharedStringsExplosion gives.
            ZipMethod.Stored)));

    /// <summary>
    /// A package whose only worksheet declares <paramref name="ranges"/> merged ranges — FS-12's
    /// merged-range cap (W8104).
    /// </summary>
    /// <param name="ranges">Number of <c>mergeCell</c> elements to write.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="ranges"/> is negative or over <see cref="GridRows"/> — one range per row.
    /// </exception>
    internal static byte[] BuildMergeExplosion(int ranges)
    {
        // The megabytes of near-identical mergeCell elements are in the worksheet itself, which
        // BasePackage already stores — so nothing here has to set a method to keep this fixture
        // clear of W8004, the way BuildSharedStringsExplosion's declared part does.
        return ZipBuilder.Build(BasePackage(MergedSheet(ranges)));
    }

    /// <summary>
    /// A package whose only worksheet holds two cells far apart and prints every cell between them on a few
    /// pages: columns a pixel wide, rows four high, at 10 % — FS-12's cell cap (W8108).
    /// </summary>
    /// <param name="columns">Columns the used range spans.</param>
    /// <param name="rows">Rows the used range spans.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Either dimension is below 2 — the two corner cells would be one cell — or over the grid.
    /// </exception>
    internal static byte[] BuildCellsCap(int columns, int rows) =>
        ZipBuilder.Build(BasePackage(SparseSheet(columns, rows)));

    /// <summary>The A1-style name of a one-based column number: 1 is <c>A</c>, 16,384 is <c>XFD</c>.</summary>
    /// <param name="column">The one-based column number.</param>
    /// <returns>Its column letters.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="column"/> is below 1 or over <see cref="GridColumns"/>.
    /// </exception>
    internal static string ColumnName(int column)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(column, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(column, GridColumns);

        // Bijective base-26: the alphabet has no zero digit, so each step takes one off before
        // dividing. A = 1, Z = 26, AA = 27, XFD = 16,384.
        var name = new StringBuilder(3);
        for (int remaining = column; remaining > 0; remaining = (remaining - 1) / 26)
        {
            name.Insert(0, (char)('A' + ((remaining - 1) % 26)));
        }

        return name.ToString();
    }

    private static byte[] SharedStringTable(int entries)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(entries);

        // Past seven digits the fixed-width indices below stop being fixed-width, and
        // SharedStringItemBytes stops describing an item.
        ArgumentOutOfRangeException.ThrowIfGreaterThan(entries, MaxGeneratedSharedStrings);

        // `uniqueCount` is the number of `si` elements, and it is written truthfully. `count` —
        // the number of cell references into the table — is left out rather than filled with a
        // number this one-cell sheet cannot back: a false declaration would make the file hostile
        // in a second way, and a fixture refusable for two reasons proves neither.
        string open = $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" uniqueCount="{Number(entries)}">""";
        var table = new MemoryStream(open.Length + SstClose.Length + (entries * SharedStringItemBytes));

        // A writer rather than a StringBuilder: at three million entries the part is 69 MB, and a
        // StringBuilder would hold twice that in UTF-16 and copy it again on ToString().
        using (var writer = new StreamWriter(table, Utf8NoBom, leaveOpen: true))
        {
            writer.Write(open);

            // Distinct entries, not one string repeated: the cap counts `si` elements, and
            // identical text would leave room to argue that a parser interning duplicates never
            // has to hold three million of anything.
            for (int index = 0; index < entries; index++)
            {
                writer.Write(SharedStringItemOpen);
                writer.Write(index.ToString(SharedStringIndexFormat, CultureInfo.InvariantCulture));
                writer.Write(SharedStringItemClose);
            }

            writer.Write(SstClose);
        }

        return table.ToArray();
    }

    private static byte[] StyleTable(int records)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(records);

        // The font, fill and border every xf points at are present, so the only thing wrong with
        // the part is how many xf records follow: a cellXfs whose fontId named nothing would be
        // malformed, and a malformed styles part can be refused for that instead of for its size.
        // There is no cellStyleXfs — it is optional, and it would put an `xf` element in the part
        // that the cap does not count.
        string open = $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts><fills count="1"><fill><patternFill patternType="none"/></fill></fills><borders count="1"><border/></borders><cellXfs count="{Number(records)}">""";
        var builder = new StringBuilder(open.Length + StylesClose.Length + (records * StyleRecord.Length));
        builder.Append(open);
        for (int record = 0; record < records; record++)
        {
            builder.Append(StyleRecord);
        }

        return Encoding.UTF8.GetBytes(builder.Append(StylesClose).ToString());
    }

    private static string MergedSheet(int ranges)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ranges);

        // One range per row, so the grid is what bounds the fixture.
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ranges, GridRows);

        // ECMA-376 CT_Worksheet orders mergeCells after sheetData, and the count attribute is
        // truthful — every reading of "how many merged ranges" gives the same number.
        string open = $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>ok</t></is></c></row></sheetData><mergeCells count="{Number(ranges)}">""";
        var builder = new StringBuilder(open.Length + MergedSheetClose.Length + (ranges * MergedRangeBytes));
        builder.Append(open);

        // A1:B1, A2:B2, … — disjoint two-cell blocks, one per row. Overlapping ranges would be a
        // second malformation on a file that needs exactly one.
        for (int range = 1; range <= ranges; range++)
        {
            string row = Number(range);
            builder.Append(MergedRangeOpen).Append(row).Append(":B").Append(row).Append(MergedRangeClose);
        }

        return builder.Append(MergedSheetClose).ToString();
    }

    private static string SparseSheet(int columns, int rows)
    {
        // Below two the far corner would be A1 itself, and the sheet would declare a used range
        // its contents do not reach; the upper bounds are the grid's own.
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(columns, GridColumns);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rows, GridRows);

        // Two cells, and columns × rows of them on the pages. The far corner is a real cell, so without a
        // print area the sheet prints as far as that. A sheet of ordinary cells meets the page cap long before
        // this one; these are so small that a million of them go on a page.
        string corner = ColumnName(columns) + Number(rows);
        return $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><dimension ref="A1:{corner}"/><sheetFormatPr defaultRowHeight="3" customHeight="1"/><cols><col min="1" max="{Number(columns)}" width="0.5" customWidth="1"/></cols><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>near</t></is></c></row><row r="{Number(rows)}"><c r="{corner}" t="inlineStr"><is><t>far</t></is></c></row></sheetData><pageSetup scale="10"/></worksheet>""";
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// A workbook part the package declares as well as carries. The relationship is written as
    /// <c>rId2</c>: <see cref="WorkbookRels"/> spends <c>rId1</c> on the worksheet.
    /// </summary>
    /// <param name="Name">The OPC part name.</param>
    /// <param name="ContentType">Its content type, for the <c>[Content_Types].xml</c> override.</param>
    /// <param name="RelationshipType">Its relationship type, for the workbook's rels part.</param>
    /// <param name="Content">The part's bytes, or what its headers claim they are.</param>
    /// <param name="Method">How the entry is stored.</param>
    /// <param name="RawPayload">
    /// Compressed bytes to store verbatim, for a declared part whose real content cannot be held
    /// in memory (<see cref="DeflateBomb"/>). When present, <paramref name="Content"/> is only
    /// what the headers describe.
    /// </param>
    private sealed record DeclaredPart(
        string Name,
        string ContentType,
        string RelationshipType,
        byte[] Content,
        ZipMethod Method,
        byte[]? RawPayload = null)
    {
        internal string Override => $"""<Override PartName="/{Name}" ContentType="{ContentType}"/>""";

        internal string Relationship =>
            $"""<Relationship Id="rId2" Type="{RelationshipType}" Target="{Name[(Name.LastIndexOf('/') + 1)..]}"/>""";
    }
}
