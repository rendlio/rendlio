using System.Globalization;
using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// The generator behind <c>spec/fixtures/SEC/*/input.xlsx</c> (FS-12 §Fixtures). For a committed
/// fixture the committed file is what the tests read — a fixture that is generated at run time
/// proves nothing about the bytes a reviewer looked at — but the generator stays here so each one
/// can be rebuilt, inspected and varied without archaeology, and so the hostile inputs that are
/// genuinely too large to commit have one place to be produced from.
/// </summary>
/// <remarks>
/// <para>Every container fixture is a real OPC package apart from the one thing it is testing.
/// That matters: a hostile file that is also structurally broken would be rejected for the wrong
/// reason and the guard under test would never run.</para>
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

    /// <summary>A sound package: the control container for the sandbox option deny-list (W8112).</summary>
    internal const string SandboxOptions = "SEC/sandbox-options";

    /// <summary>Bytes that are not a container at all (FS-01 W1001).</summary>
    internal const string NotAZip = "SEC/not-a-zip";

    /// <summary>A compound file holding an <c>EncryptedPackage</c> stream (FS-01 W1002).</summary>
    internal const string EncryptedCfb = "SEC/encrypted-cfb";

    /// <summary>Element nesting in the deep-xml fixture — well past the 128 default (FS-12 §5).</summary>
    internal const int DeepXmlNesting = 200;

    /// <summary>Uncompressed size of the ratio-bomb part: over the 1 MB floor, far over 200:1.</summary>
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

    /// <summary>Characters in the string-too-long fixture's one cell string (FS-12 §Fixtures).</summary>
    internal const int StringTooLongChars = 40_000;

    /// <summary>Entity declarations in the billion-laughs DTD: nine levels of ten references.</summary>
    internal const int BillionLaughsEntities = 9;

    /// <summary>References each billion-laughs entity makes to the level below it.</summary>
    internal const int BillionLaughsFanOut = 10;

    /// <summary>Compressed size the header-mismatch fixture's local header claims.</summary>
    /// <remarks>
    /// Wrong by construction and nowhere near the 0xFFFFFFFF ZIP64 placeholder, so the
    /// cross-check refuses it on the size comparison rather than on the ZIP64 path.
    /// </remarks>
    internal const uint ForgedLocalCompressedSize = 4096;

    /// <summary>Uncompressed size the header-mismatch fixture's local header claims.</summary>
    internal const uint ForgedLocalUncompressedSize = 1;

    /// <summary>Bytes in the not-a-zip fixture.</summary>
    internal const int NotAZipBytes = 1024;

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

    private const string ContentTypes =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>""";

    private const string PackageRels =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private const string Workbook =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>""";

    private const string WorkbookRels =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""";

    private const string BenignSheet =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>ok</t></is></c></row></sheetData></worksheet>""";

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
    /// Fixtures whose committed bytes are a ZIP archive from <see cref="ZipBuilder"/>. Their
    /// deflate output is not pinned to one runtime, so provenance is compared by structure.
    /// </summary>
    internal static IReadOnlyList<string> ZipFixtures =>
    [
        ZipSlip, RatioBomb, Xxe, DeepXml, DuplicatePart, HeaderMismatch, ZipEncryptedEntry,
        SandboxOptions, BillionLaughs,
    ];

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

    /// <summary>The compound-file signature (MS-CFB §2.2).</summary>
    internal static ReadOnlySpan<byte> CompoundFileSignature => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>The bytes of one fixture's <c>input.xlsx</c>.</summary>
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

        // The one SEC fixture whose container is not the hostile part: FS-12 §16 refuses the
        // OPTION before the file is opened, so the workbook has to be beyond reproach for the
        // W8112 assertion to be about the deny-list and nothing else.
        SandboxOptions => BuildBenign(),
        NotAZip => BuildNotAZip(),
        EncryptedCfb => BuildCompoundFile(EncryptedPackageStream),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown SEC fixture."),
    };

    /// <summary>
    /// Write mode: puts a fixture's <see cref="InputFileName"/> into its directory, creating the
    /// directory if it is not there. This is how the committed fixtures are produced; callers own
    /// the decision to overwrite (see <c>FixtureRegeneration</c>'s opt-in).
    /// </summary>
    /// <param name="fixtureDirectory">The fixture's directory.</param>
    /// <param name="fixture">One of the <c>SEC/*</c> constants on this type.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fixture"/> is not a known fixture.</exception>
    internal static void Write(string fixtureDirectory, string fixture)
    {
        Directory.CreateDirectory(fixtureDirectory);
        File.WriteAllBytes(Path.Combine(fixtureDirectory, InputFileName), Build(fixture));
    }

    /// <summary>A structurally sound package with nothing hostile in it — the control case.</summary>
    /// <returns>The container bytes.</returns>
    internal static byte[] BuildBenign() => ZipBuilder.Build(BasePackage(BenignSheet));

    /// <summary>A package whose only worksheet part carries the supplied XML.</summary>
    /// <param name="sheetXml">The worksheet part's content.</param>
    /// <returns>The container bytes.</returns>
    internal static byte[] BuildWithSheet(string sheetXml) => ZipBuilder.Build(BasePackage(sheetXml));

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
    private static List<ZipEntrySpec> BasePackage(string sheetXml) =>
    [
        ZipEntrySpec.Text("[Content_Types].xml", ContentTypes),
        ZipEntrySpec.Text("_rels/.rels", PackageRels),
        ZipEntrySpec.Text("xl/workbook.xml", Workbook),
        ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels),
        ZipEntrySpec.Text("xl/worksheets/sheet1.xml", sheetXml),
    ];

    private static byte[] BuildZipSlip() => ZipBuilder.Build(
    [
        .. BasePackage(BenignSheet),

        // The literal traversal and the percent-encoded form of the same thing. A walker that
        // only refuses the first is a walker that can be talked into the second.
        ZipEntrySpec.Text("../../evil.xml", "<evil/>"),
        ZipEntrySpec.Text("%2e%2e%2f%2e%2e%2fevil2.xml", "<evil/>"),
    ]);

    private static byte[] BuildRatioBomb()
    {
        // A single repeating byte inflates at roughly 1000:1 under deflate — five times past
        // the 200:1 cap, so the fixture stays over the line whatever the deflate implementation
        // on the day happens to emit.
        byte[] bomb = new byte[RatioBombBytes];
        Array.Fill(bomb, (byte)'A');

        // Ahead of the worksheet: that is the entry order the committed fixture has, and
        // moving it would rewrite the file for no reason.
        List<ZipEntrySpec> entries = BasePackage(BenignSheet);
        entries.Insert(entries.Count - 1, new ZipEntrySpec("xl/sharedStrings.xml", bomb));
        return ZipBuilder.Build(entries);
    }

    private static byte[] BuildEntryBomb()
    {
        // One part, past the per-entry cap, at 103:1 — half of the 200:1 the ratio guard
        // refuses. A bomb only trips W8004 if it is careless about how many bits it spends;
        // this one is not, so the per-entry byte counter is the only thing left to stop it.
        List<ZipEntrySpec> entries = BasePackage(BenignSheet);
        entries.Insert(
            entries.Count - 1,
            new ZipEntrySpec(
                "xl/sharedStrings.xml",
                DeclaredContent(),
                RawPayload: DeflateBomb.Create(EntryBombBytes)));

        return ZipBuilder.Build(entries);
    }

    private static byte[] BuildTotalBomb()
    {
        // The run-wide counter is the target, so no single entry goes anywhere near its own
        // cap: TotalBombEntries parts of TotalBombEntryBytes each, of which all but the last
        // fit inside the total exactly. One payload serves every entry — they are identical
        // by construction, and building it once keeps the fixture at seventeen references to
        // the same few megabytes of deflate rather than seventeen copies of it.
        byte[] payload = DeflateBomb.Create(TotalBombEntryBytes);
        byte[] declared = DeclaredContent();

        // BasePackage opens with the content types, and this is the one fixture that needs a
        // different set of them: replaced rather than appended, because two [Content_Types].xml
        // entries would be the duplicate-part fixture instead.
        List<ZipEntrySpec> entries = BasePackage(BenignSheet);
        entries[0] = ZipEntrySpec.Text("[Content_Types].xml", ContentTypesWithBinaryParts);

        for (int index = 1; index <= TotalBombEntries; index++)
        {
            entries.Add(new ZipEntrySpec(TotalBombPartName(index), declared, RawPayload: payload));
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
        // any sheet. Ahead of the worksheet for the same reason SEC/ratio-bomb's part is.
        List<ZipEntrySpec> entries = BasePackage(BenignSheet);
        entries.Insert(
            entries.Count - 1,
            ZipEntrySpec.Text("xl/sharedStrings.xml", BillionLaughsSharedStrings));

        return ZipBuilder.Build(entries);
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
        ZipEntrySpec.Text("xl/worksheets/Sheet1.xml", ShadowSheet),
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
        // during the central-directory read and never looks at the data, so the payload is
        // ordinary deflate. That is deliberate — it leaves the flag check as the only thing
        // between this file and an accepted package, where a genuinely enciphered payload would
        // also fail to inflate and could mask the check's removal.
        entries[^1] = entries[^1] with { ExtraFlags = EncryptedFlag };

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
}
