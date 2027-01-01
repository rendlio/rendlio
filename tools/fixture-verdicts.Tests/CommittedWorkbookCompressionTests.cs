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
    /// The workbooks under <c>spec/</c> that <b>desktop Excel wrote</b>, deflate and all.
    /// </summary>
    /// <remarks>
    /// <para>Each file is a
    /// reading whose evidence is the bytes Excel produced. <c>Fs06Open2ProbeEvidenceTests</c> hashes
    /// the row-height eight against
    /// The unpublished oracle-probe record FS-06-open-2-row-padding, and that class also holds the
    /// whole of this list against the tree — these are the only Excel-authored workbooks
    /// in it as Excel saved them; <c>PARSE/tables</c> was made in Excel too and is stored again here. Re-packing one would destroy the thing it is for.</para>
    /// <para>FS-06 OPEN-2's row-height sweep is the eight under
    /// <c>spec/fixtures/TXT/default-row-height-excel-sweep/</c>; FS-03 OPEN-1's MDW sweep
    /// (the unpublished oracle-probe record FS-03-open-1-mdw, 2026-11-28) is the eight under
    /// <c>spec/fixtures/LAY/mdw-probes/</c>; FS-05's six M4 chart probes
    /// (the unpublished oracle-probe record FS-05-m4-features, 2026-11-29) are six of the fourteen
    /// under <c>spec/fixtures/CHT/</c>.</para>
    /// <para>The two under <c>spec/fixtures/CF/</c> are FS-04 §5.11's expression fixtures
    /// (RE-1153). Their subject is a <em>helper block</em> holding Excel's own computed value for
    /// every (rule, cell) pair their CF rules cover — the fixture's whole expectation — and only an
    /// Excel save can carry one. Their READMEs say so under "Provenance", and
    /// <c>tools/oracle-probe/fs04-expression-fixtures.ps1</c> is the driver that wrote them.</para>
    /// <para>The seventh under <c>spec/fixtures/CHT/</c> is FS-05 Open 13's chartEx probe
    /// (the unpublished oracle-probe record FS-05-open-1-13 §13, 2026-11-29, RE-1240), the single
    /// package in the tree carrying a <c>chartEx</c> part. What it witnesses is the relationship
    /// type and content type Excel writes for one, so only Excel's own save can carry it;
    /// <c>tools/oracle-probe/fs05-open-1-13.ps1 -Verb chartex</c> is the driver that wrote
    /// it.</para>
    /// <para>The remaining seven under <c>spec/fixtures/CHT/</c> are FS-05's M6 family probes
    /// (the unpublished oracle-probe record FS-05-m6-families, 2026-12-04, RE-1246): the stacked
    /// groupings, doughnut and ofPie, radar, bubble, stock, surface and the 3-D views. Each asks
    /// what Excel's own writer emits for a family FS-05 had never measured, and — for surface and
    /// the 3-D views — what its own exporter draws, so only an Excel save can carry the answer;
    /// <c>tools/oracle-probe/fs05-charts.ps1 -Verb m6</c> is the driver that wrote them.</para>
    /// <para><c>spec/fixtures/LAY/hash-hinting-budget/input.xlsx</c> (RE-1368) is the sixth CHT
    /// probe's bytes exactly — same SHA-256, one Excel save, two committed paths — promoted to a
    /// LAY fixture for FS-03 §8.1, which needs the <c>@bestFit</c> column width
    /// Excel chose and which re-packing would destroy. Declared here for that reason and not
    /// because a second reading was taken.</para>
    /// <para>The seven under <c>spec/fixtures/REC/</c> are FS-11 §6 rule 1's formatting-profile
    /// certification fixtures (2026-12-04, RE-1185): six family workbooks and one 1904 variant
    /// whose column E holds, per row, <em>the value Excel computed and saved</em> for an
    /// expression. That saved value is the oracle the <c>formatting</c> scope of
    /// <c>spec/recalc-profile-v1.yaml</c> is certified against, so only an Excel save can carry
    /// one; <c>tools/oracle-probe/fs11-format-eval-certify.ps1</c> is the driver that wrote
    /// them.</para>
    /// <para><c>spec/fixtures/IMG/picture-crop/input.xlsx</c> is FS-03 §14.1's crop fixture
    /// (the unpublished oracle-probe record <c>FS-03-picture-crop</c>, 2026-10-11, RE-1298): five
    /// pictures whose <c>a:srcRect</c>, <c>a:xfrm</c> and anchors are Excel's own writer's, which is
    /// the evidence it is — the first save in the tree from Excel 16.0.20430 rather than 20326.
    /// <c>tools/oracle-probe/fs03-picture-crop.ps1 -Verb author</c> is the driver that wrote it.</para>
    /// <para><c>spec/fixtures/IMG/grouped-pictures/input.xlsx</c> is FS-19 §9.1's grouped pictures
    /// (2026-12-29, RE-1857), saved by Excel 16.0.20625: what Excel writes for a picture in a group
    /// that is stretched, turned, mirrored, nested or cut by a page.
    /// <c>tools/oracle-probe/fs03-grouped-pictures.ps1 -Verb author</c> is the driver that wrote
    /// it. In this file and in <c>picture-crop</c> the driver has emptied the names and the folder
    /// Excel stamps into <c>docProps/</c> and <c>xl/workbook.xml</c>; every other part is as Excel
    /// saved it.</para>
    /// <para><c>spec/fixtures/PARSE/strict-form</c> is FS-01 §2.3's workbook (2026-12-31, RE-1954), which Excel
    /// 16.0.20625 saved in both forms of the format: what it writes in the strict one is the evidence.
    /// <c>tools/oracle-probe/fs01-strict-form.ps1</c> is the driver that wrote both, without the names and the
    /// folder.</para>
    /// <para><c>LAY/cell-check-boxes</c>, <c>LAY/form-controls</c>, <c>LAY/form-control-entries</c> and
    /// <c>LAY/form-control-entries-legacy</c> are FS-03 §8.11's and §14.4's workbooks
    /// (2026-12-31, RE-1926), saved by Excel 16.0.20625: what it writes for a check box in a cell and for a form
    /// control is the evidence. <c>tools/oracle-probe/fs03-form-controls.ps1</c> is the driver that wrote them, without
    /// the names and the folder.</para>
    /// <para><c>spec/fixtures/LAY/smartart/input.xlsx</c> is FS-19 §9.4's diagrams (2026-12-31, RE-1945), laid out and
    /// saved by Excel 16.0.20625: what Excel writes beside a diagram, its finished drawing, is the evidence.
    /// <c>tools/oracle-probe/fs19-diagrams.py</c> is the driver that wrote it, and it has emptied the names and the
    /// folder there too.</para>
    /// <para>All of them are outside the defect this class exists for: no generator in this
    /// repository re-packs them, so their bytes cannot become a function of a .NET runtime.</para>
    /// </remarks>
    private static readonly string[] ExcelAuthored =
    [
        "spec/fixtures/CF/defined-name-today/input.xlsx",
        "spec/fixtures/CF/expression-gantt/input.xlsx",
        "spec/fixtures/CHT/bubble/input.xlsx",
        "spec/fixtures/CHT/chartex/input.xlsx",
        "spec/fixtures/CHT/data-labels-defaults/input.xlsx",
        "spec/fixtures/CHT/date-axis/input.xlsx",
        "spec/fixtures/CHT/doughnut-ofpie/input.xlsx",
        "spec/fixtures/CHT/manual-layout/input.xlsx",
        "spec/fixtures/CHT/pie-explosion/input.xlsx",
        "spec/fixtures/CHT/radar/input.xlsx",
        "spec/fixtures/CHT/secondary-axis/input.xlsx",
        "spec/fixtures/CHT/smooth-curves/input.xlsx",
        "spec/fixtures/CHT/stacked-groupings/input.xlsx",
        "spec/fixtures/CHT/stock/input.xlsx",
        "spec/fixtures/CHT/surface/input.xlsx",
        "spec/fixtures/CHT/view3d/input.xlsx",
        "spec/fixtures/IMG/grouped-pictures/input.xlsx",
        "spec/fixtures/IMG/picture-crop/input.xlsx",
        "spec/fixtures/LAY/cell-check-boxes/input.xlsx",
        "spec/fixtures/LAY/form-control-entries-legacy/input.xlsx",
        "spec/fixtures/LAY/form-control-entries/input.xlsx",
        "spec/fixtures/LAY/form-controls/input.xlsx",
        "spec/fixtures/LAY/hash-hinting-budget/input.xlsx",
        "spec/fixtures/LAY/mdw-probes/input-aptos-11-bold.xlsx",
        "spec/fixtures/LAY/mdw-probes/input-aptos-11.xlsx",
        "spec/fixtures/LAY/mdw-probes/input-arial-10-bold.xlsx",
        "spec/fixtures/LAY/mdw-probes/input-arial-10.xlsx",
        "spec/fixtures/LAY/mdw-probes/input-calibri-11-bold.xlsx",
        "spec/fixtures/LAY/mdw-probes/input-times-new-roman-12-bold.xlsx",
        "spec/fixtures/LAY/mdw-probes/input-times-new-roman-12.xlsx",
        "spec/fixtures/LAY/mdw-probes/input.xlsx",
        "spec/fixtures/LAY/smartart/input.xlsx",
        "spec/fixtures/PARSE/strict-form/common.xlsx",
        "spec/fixtures/PARSE/strict-form/input.xlsx",
        "spec/fixtures/REC/format-eval-certify-date/input-1904.xlsx",
        "spec/fixtures/REC/format-eval-certify-date/input.xlsx",
        "spec/fixtures/REC/format-eval-certify-logical/input.xlsx",
        "spec/fixtures/REC/format-eval-certify-lookup/input.xlsx",
        "spec/fixtures/REC/format-eval-certify-math/input.xlsx",
        "spec/fixtures/REC/format-eval-certify-operators/input.xlsx",
        "spec/fixtures/REC/format-eval-certify-text/input.xlsx",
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
    /// The unpublished oracle-probe record FS-01-open-1-6-7-9, in the normative FS text and in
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

    // Whole workbooks as Excel saved them, packed again once the author's name was taken out. Only Excel
    // makes one again, so there is no generator whose bytes they could differ from.
    private const string RealWorkbooks = "spec/fixtures/REAL/";

    [Fact]
    public void Every_generated_workbook_stores_every_entry_but_the_declared_two()
    {
        HashSet<string> exempt = [.. ExcelAuthored, .. NoGenerator];

        IReadOnlyList<(string Workbook, string Entry)> deflated =
        [
            .. Walk()
                .Where(entry => entry.Method != Stored
                    && !exempt.Contains(entry.Workbook)
                    && !entry.Workbook.StartsWith(RealWorkbooks, StringComparison.Ordinal))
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
    /// <para>The walk starts from the offset the end-of-central-directory record declares and
    /// takes exactly the number of records it counts, rather than scanning the whole file for the
    /// signature. That matters for the six committed fixtures that are deliberately <em>not</em>
    /// archives — <c>SEC/not-a-zip</c>, <c>SEC/encrypted-cfb</c>, <c>PARSE/legacy-xls-cfb</c> and
    /// friends. A whole-file scan has no cross-check to catch it there, because
    /// <see cref="EntryCount"/> returns -1 for a file the framework will not open, so four
    /// coincidental bytes inside such a blob would invent a record with a garbage name and an
    /// arbitrary method and red the caller's assertion naming neither cause. Reading the EOCD
    /// first removes the class: a file with no EOCD yields nothing at all.</para>
    /// <para>For the files <see cref="ZipArchive"/> does open, the record count is still
    /// cross-checked against its own, and the cross-check is reached on every path — including
    /// the one where this reader found no EOCD it would accept. That is deliberate: the two
    /// readers accept on different rules, so "no EOCD here" and "not an archive" are not the same
    /// statement, and only the cross-check can tell them apart. It is what stops a walk that
    /// stopped early, or never started, from reading as clean.</para>
    /// </remarks>
    private static List<(string Entry, ushort Method)> CentralDirectory(string absolutePath, string relativePath)
    {
        var records = new List<(string Entry, ushort Method)>();
        byte[] bytes = File.ReadAllBytes(absolutePath);

        int end = EndOfCentralDirectory(bytes);
        if (end >= 0)
        {
            // APPNOTE 4.3.16: total entries at +10, and the central directory's own offset at +16.
            int count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(end + 10));
            int offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(end + 16));

            for (int remaining = count; remaining > 0; remaining--)
            {
                if (offset < 0
                    || offset > bytes.Length - 46
                    || BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset)) != 0x0201_4B50)
                {
                    break;
                }

                ushort method = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset + 10));
                ushort nameLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset + 28));
                ushort extraLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset + 30));
                ushort commentLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset + 32));
                if (offset + 46 + nameLength > bytes.Length)
                {
                    break;
                }

                records.Add((Encoding.UTF8.GetString(bytes, offset + 46, nameLength), method));
                offset += 46 + nameLength + extraLength + commentLength;
            }
        }

        // Reached even when there was no EOCD to walk, which is the point: the two readers accept
        // on different rules — this one requires the declared comment length to reach exactly EOF,
        // where ZipArchive's own backwards search is looser — so a file ZipArchive opens and this
        // reader rejects would otherwise contribute zero entries in silence rather than reddening.
        // Zero such files today, measured over every committed workbook the census walks.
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

    /// <summary>The offset of the end-of-central-directory record, or -1 when there is none.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <returns>The record's offset, or -1.</returns>
    /// <remarks>
    /// APPNOTE 4.3.16: the record is last, 22 bytes plus an archive comment of up to 64 KiB.
    /// Searched backwards, and a candidate is only accepted when its declared comment length
    /// reaches exactly the end of the file — so a chance signature inside the archive's own data
    /// is rejected rather than taken for the record.
    /// </remarks>
    private static int EndOfCentralDirectory(byte[] bytes)
    {
        if (bytes.Length < 22)
        {
            return -1;
        }

        int lowest = Math.Max(0, bytes.Length - 22 - 0xFFFF);
        for (int index = bytes.Length - 22; index >= lowest; index--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(index)) != 0x0605_4B50)
            {
                continue;
            }

            int commentLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(index + 20));
            if (index + 22 + commentLength == bytes.Length)
            {
                return index;
            }
        }

        return -1;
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
