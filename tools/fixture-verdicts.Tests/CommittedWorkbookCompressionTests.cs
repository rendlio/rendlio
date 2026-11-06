using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Rendlio.Tools.FixtureVerdicts;

namespace FixtureVerdicts.Tests;

/// <summary>
/// Every entry of every workbook this repository <em>generates</em> under <c>spec/</c> is
/// <b>stored</b>, so the bytes the ledger pins are a function of the fixture's content and of
/// nothing else.
/// </summary>
/// <remarks>
/// <para><b>What this stops.</b> A deflated entry's bytes are a property of the runtime that
/// produced them. Measured on this repository: the same byte-identical 5 782-byte
/// <c>xl/worksheets/sheet1.xml</c> compresses to 1 004 bytes under net10.0 and 1 003 under net8.0
/// at <c>CompressionLevel.SmallestSize</c>. So a generator that deflates makes a fixture's bytes —
/// and therefore its <c>sha256</c> here, in its README and in any oracle-probe record — a function
/// of which target framework the developer happened to regenerate under. The developer who
/// regenerates on the other one commits a diff that looks like a fixture edit, is not one, and
/// reds this gate as <c>XLV032</c>; the developer who "fixes" that by refreshing the hashes reds it
/// for everybody else. Parts below roughly a kilobyte of compressed output happen to agree, which
/// is why it stayed invisible until a fixture grew.</para>
/// <para><b>Why here.</b> This is the tool whose whole contract is that a recorded hash describes
/// a fixture, and <see cref="WorkbookCensus"/> already defines "committed workbook under
/// <c>spec/</c>" — the exact set the property has to hold over. A generator-side assertion would
/// have to be repeated in each of the six projects that write fixtures and would still miss a
/// seventh.</para>
/// <para><b>What it cannot say.</b> No test run can pack a fixture under the <em>other</em>
/// runtime, so the property is asserted structurally rather than by comparing hashes across
/// runtimes. Stored is that structure: an entry with no compressor in it.</para>
/// </remarks>
public sealed class CommittedWorkbookCompressionTests
{
    /// <summary>ZIP compression method 0 — the entry's bytes are its content (APPNOTE 4.4.5).</summary>
    private const ushort Stored = 0;

    /// <summary>
    /// The eight workbooks under <c>spec/</c> that <b>desktop Excel wrote</b>, deflate and all.
    /// </summary>
    /// <remarks>
    /// FS-06 OPEN-2's row-height sweep: each file is a reading, and the bytes Excel produced are
    /// the evidence — <c>Fs06Open2ProbeEvidenceTests</c> hashes them against
    /// <c>docs/internal/oracle-probes/FS-06-open-2-row-padding.md</c> and asserts that these are
    /// the only Excel-authored workbooks in the tree. Re-packing one would destroy the thing it is
    /// for. They are also outside the defect: nothing in this repository re-packs them, so their
    /// bytes cannot become a function of a .NET runtime.
    /// </remarks>
    private static readonly string[] ExcelAuthored =
    [
        "spec/fixtures/TXT/default-row-height-excel-sweep/input-10pt.xlsx",
        "spec/fixtures/TXT/default-row-height-excel-sweep/input-12pt.xlsx",
        "spec/fixtures/TXT/default-row-height-excel-sweep/input-14pt.xlsx",
        "spec/fixtures/TXT/default-row-height-excel-sweep/input-18pt.xlsx",
        "spec/fixtures/TXT/default-row-height-excel-sweep/input-24pt.xlsx",
        "spec/fixtures/TXT/default-row-height-excel-sweep/input-8pt.xlsx",
        "spec/fixtures/TXT/default-row-height-excel-sweep/input-9pt.xlsx",
        "spec/fixtures/TXT/default-row-height-excel-sweep/input.xlsx",
    ];

    /// <summary>
    /// The committed workbooks <b>no generator writes</b>, so nothing can re-pack them and their
    /// bytes cannot drift with a runtime.
    /// </summary>
    /// <remarks>
    /// <para>These are the FS-01 OPEN-1/6/7/9 probe packages and the two fixtures that share their
    /// shape. They were authored once, and the truth tables in
    /// <c>docs/internal/oracle-probes/FS-01-open-1-6-7-9.md</c>, in the normative FS text and in
    /// <c>spec/excel-verdicts.json</c> were all observed against these exact bytes; nothing in
    /// <c>ParseFixtures.All</c> or <c>StyleFixtures.All</c> names them, which is why the
    /// tree-wide regeneration that stored everything else left them alone.
    /// <c>Fs01ProbeFixturePackageTests</c> reads each construct back out of the committed package
    /// rather than regenerating it.</para>
    /// <para>They are listed rather than re-packed deliberately. Storing them would rewrite
    /// evidence with no generator behind it — the new bytes would have exactly as little
    /// provenance as the old — and would buy nothing, because the defect this class exists for is
    /// a <em>regeneration</em> writing different bytes on a different runtime. If one of these
    /// ever gains a generator, it gains this property with it and comes off the list.</para>
    /// </remarks>
    private static readonly string[] NoGenerator =
    [
        "spec/fixtures/PARSE/report-locations-truncate/input.xlsx",
        "spec/fixtures/PARSE/sheetdata-unordered/input-cells-unordered.xlsx",
        "spec/fixtures/PARSE/sheetdata-unordered/input-implicit-r.xlsx",
        "spec/fixtures/PARSE/sheetdata-unordered/input.xlsx",
        "spec/fixtures/STY/fill-color-defaults/input.xlsx",
        "spec/fixtures/STY/theme-sysclr-no-lastclr/input-out-of-enum.xlsx",
        "spec/fixtures/STY/theme-sysclr-no-lastclr/input-rare-names.xlsx",
        "spec/fixtures/STY/theme-sysclr-no-lastclr/input.xlsx",
        "spec/fixtures/STY/xf-apply-flags/input-loud-normal.xlsx",
        "spec/fixtures/STY/xf-apply-flags/input.xlsx",

        // A byte-for-byte copy of PARSE/report-locations-truncate above, so it carries whatever
        // that one carries. RealRepositoryTests pins the two together.
        "spec/fuzz-seeds/OoxmlPackage/minimal-workbook.xlsx",
    ];

    /// <summary>
    /// The two entries that are deliberately deflated, inside packages that are otherwise stored.
    /// </summary>
    /// <remarks>
    /// <c>SEC/ratio-bomb</c>'s shared-string table is 4 MiB of one repeated byte, and its
    /// compression ratio is the whole fixture (FS-12 OPEN-2, W8004) — stored it would be 1:1 and
    /// test nothing, and it would put 4 MiB in the tree. It is the one committed workbook whose
    /// bytes remain a property of the packing runtime, which is why
    /// <c>SecFixtureTests.The_committed_ratio_bomb_still_matches_its_generator_in_shape</c>
    /// compares it by entry shape while every other SEC container is compared byte for byte.
    /// <c>SEC/undecodable-deflate</c>'s worksheet is runtime-independent already — its payload is
    /// eight fixed bytes — but the entry has to <em>declare</em> method 8, because a stored entry
    /// whose payload is not a deflate stream is simply an entry (FS-12 §3.1 step 5, W8014).
    /// </remarks>
    private static readonly (string Workbook, string Entry)[] DeclaredDeflatedEntries =
    [
        ("spec/fixtures/SEC/ratio-bomb/input.xlsx", "xl/sharedStrings.xml"),
        ("spec/fixtures/SEC/undecodable-deflate/input.xlsx", "xl/worksheets/sheet1.xml"),
    ];

    [Fact]
    public void Every_generated_workbook_stores_every_entry_but_the_declared_two()
    {
        HashSet<string> exempt = [.. ExcelAuthored, .. NoGenerator];

        IReadOnlyList<(string Workbook, string Entry)> deflated =
        [
            .. Walk()
                .Where(entry => entry.Method != Stored && !exempt.Contains(entry.Workbook))
                .Select(entry => (entry.Workbook, entry.Entry)),
        ];

        deflated
            .Order()
            .ShouldBe(
                DeclaredDeflatedEntries.Order(),
                "a generated fixture's bytes must be a function of its content, not of the runtime "
                    + "that packed it — pack it through ZipBuilder.BuildStored, or declare the entry "
                    + "here with the reason its stream cannot be stored");
    }

    [Fact]
    public void Every_declared_exception_is_still_deflated_and_still_there()
    {
        // Three lists of names, and a name that stopped matching anything would let the assertion
        // above read as clean while covering less than it says. Each entry here is checked against
        // the tree, and checked to be the thing it claims to be an exception for: still present,
        // and still carrying the deflated entry that earned it the row.
        IReadOnlyList<(string Workbook, string Entry, ushort Method)> entries = [.. Walk()];
        HashSet<string> deflatedWorkbooks =
            [.. entries.Where(entry => entry.Method != Stored).Select(entry => entry.Workbook)];

        foreach (string workbook in ExcelAuthored.Concat(NoGenerator))
        {
            deflatedWorkbooks.ShouldContain(workbook);
        }

        foreach ((string workbook, string entry) in DeclaredDeflatedEntries)
        {
            entries.ShouldContain(found =>
                string.Equals(found.Workbook, workbook, StringComparison.Ordinal)
                && string.Equals(found.Entry, entry, StringComparison.Ordinal)
                && found.Method != Stored);
        }
    }

    [Fact]
    public void The_walk_is_not_vacuous()
    {
        // A sweep that found no workbooks, or no entries inside them, would satisfy the assertions
        // above in silence. Floors rather than equalities: fixtures land all the time, and the
        // per-entry check is what catches a deflated one.
        IReadOnlyList<(string Workbook, string Entry, ushort Method)> entries = [.. Walk()];

        entries.Select(entry => entry.Workbook).Distinct(StringComparer.Ordinal).Count()
            .ShouldBeGreaterThanOrEqualTo(130);
        entries.Count(entry => entry.Method == Stored).ShouldBeGreaterThanOrEqualTo(600);
    }

    /// <summary>Every entry of every committed workbook, with the method its central record declares.</summary>
    /// <returns>Repo-relative workbook path, entry name and compression method.</returns>
    private static IEnumerable<(string Workbook, string Entry, ushort Method)> Walk()
    {
        foreach (CommittedWorkbook workbook in WorkbookCensus.Walk(RepoRoot.Path).Workbooks)
        {
            string absolute = RepoLocator.Absolute(RepoRoot.Path, workbook.Path);
            foreach ((string entry, ushort method) in CentralDirectory(absolute, workbook.Path))
            {
                yield return (workbook.Path, entry, method);
            }
        }
    }

    /// <summary>
    /// The name and compression method of every central-directory record in a file, or nothing at
    /// all when the file is not an archive.
    /// </summary>
    /// <param name="absolutePath">The file to read.</param>
    /// <param name="relativePath">Its repo-relative path, for assertion messages.</param>
    /// <returns>One pair per entry, in central-directory order.</returns>
    /// <remarks>
    /// <para>Read by hand because the compression method is the one field
    /// <see cref="ZipArchiveEntry"/> does not publish, and inferring it from
    /// <c>CompressedLength == Length</c> would be a guess rather than a reading. The record layout
    /// is APPNOTE 4.3.12: signature <c>PK\x01\x02</c>, method at +10, and the three
    /// variable-length fields at +28, +30 and +32 that say how far the next record is.</para>
    /// <para>Several committed fixtures are deliberately not archives — <c>SEC/not-a-zip</c>,
    /// <c>SEC/encrypted-cfb</c>, <c>PARSE/legacy-xls-cfb</c> — so a file the framework's reader
    /// refuses yields no entries rather than failing. For the files it does open, the record count
    /// is cross-checked against its own, which is what stops a scan that silently found half the
    /// directory from reading as clean.</para>
    /// </remarks>
    private static List<(string Entry, ushort Method)> CentralDirectory(string absolutePath, string relativePath)
    {
        var records = new List<(string Entry, ushort Method)>();
        byte[] bytes = File.ReadAllBytes(absolutePath);

        for (int index = 0; index <= bytes.Length - 46; index++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(index)) != 0x0201_4B50)
            {
                continue;
            }

            ushort method = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(index + 10));
            ushort nameLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(index + 28));
            ushort extraLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(index + 30));
            ushort commentLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(index + 32));
            if (index + 46 + nameLength > bytes.Length)
            {
                break;
            }

            records.Add((Encoding.UTF8.GetString(bytes, index + 46, nameLength), method));
            index += 45 + nameLength + extraLength + commentLength;
        }

        int declared = EntryCount(absolutePath);
        if (declared >= 0)
        {
            records.Count.ShouldBe(
                declared,
                $"{relativePath}: the central-directory scan found a different number of records "
                    + "than ZipArchive did");
        }

        return records;
    }

    /// <summary>How many entries the framework's reader finds, or -1 when it will not open the file.</summary>
    /// <param name="absolutePath">The file to open.</param>
    /// <returns>The entry count, or -1.</returns>
    private static int EntryCount(string absolutePath)
    {
        try
        {
            using ZipArchive archive = ZipFile.OpenRead(absolutePath);
            return archive.Entries.Count;
        }
        catch (InvalidDataException)
        {
            return -1;
        }
    }
}
