using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The committed hostile fixtures under <c>spec/fixtures/SEC/</c> (FS-12 §Fixtures). Each one
/// asserts what FS-12 calls the common abort contract: the right code, the right exit code,
/// the right <c>result.status</c>, and no output anywhere.
/// </summary>
[Collection(SerialWorkingDirectory.Name)]
public sealed class SecFixtureTests
{
    private const long CommittableBytes = 200 * 1024;

    public static TheoryData<string, string, int, ReportStatus> Expectations => new()
    {
        // fixture, W-code, exit code, result.status
        { HostileFileFactory.ZipSlip, SecurityWarnings.InvalidPartName, 3, ReportStatus.InvalidInput },
        { HostileFileFactory.DuplicatePart, SecurityWarnings.DuplicatePartName, 3, ReportStatus.InvalidInput },
        { HostileFileFactory.HeaderMismatch, SecurityWarnings.LocalHeaderMismatch, 3, ReportStatus.InvalidInput },
        { HostileFileFactory.ZipEncryptedEntry, SecurityWarnings.UnsupportedZipFeature, 3, ReportStatus.InvalidInput },
        { HostileFileFactory.Xxe, SecurityWarnings.DtdProhibited, 3, ReportStatus.InvalidInput },

        // FS-01 owns file identity (§1.1), so these two carry W1xxx codes rather than W8xxx —
        // the abort contract is the same, and FS-12 §3.1 step 2 defers to FS-01 by name.
        { HostileFileFactory.NotAZip, ParseWarnings.NotAZipArchive, 3, ReportStatus.InvalidInput },
        { HostileFileFactory.EncryptedCfb, ParseWarnings.OleCompoundFile, 3, ReportStatus.InvalidInput },

        { HostileFileFactory.RatioBomb, SecurityWarnings.CompressionRatioExceeded, 4, ReportStatus.ResourceLimit },
        { HostileFileFactory.DeepXml, SecurityWarnings.XmlDepthExceeded, 4, ReportStatus.ResourceLimit },
    };

    public static TheoryData<string> ContainerFixtures => new(HostileFileFactory.ZipFixtures);

    public static TheoryData<string> RawFixtures => new(HostileFileFactory.RawFixtures);

    [Theory]
    [MemberData(nameof(Expectations))]
    public void The_fixture_is_refused_with_its_code_and_exit_code(
        string fixture,
        string code,
        int exitCode,
        ReportStatus status)
    {
        GuardedRunResult result = GuardedRun.WalkFile(RepoPaths.FixtureInput(fixture));

        result.WarningCode.ShouldBe(code, fixture);
        result.ExitCode.ShouldBe(exitCode, fixture);
        result.Status.ShouldBe(status, fixture);
    }

    [Theory]
    [MemberData(nameof(Expectations))]
    public void The_report_names_the_cause_at_error_severity(
        string fixture,
        string code,
        int exitCode,
        ReportStatus status)
    {
        _ = exitCode;
        _ = status;

        // FS-12 §10.4: the report survives the rejection and says what stopped the run.
        ReportWarning warning = GuardedRun.WalkFile(RepoPaths.FixtureInput(fixture))
            .Warnings.ShouldHaveSingleItem();

        warning.Code.ShouldBe(code);
        warning.Severity.ShouldBe(WarningSeverity.Error);
        warning.Message.ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [MemberData(nameof(Expectations))]
    public void The_fixture_produces_no_output_of_any_kind(
        string fixture,
        string code,
        int exitCode,
        ReportStatus status)
    {
        _ = code;
        _ = exitCode;
        _ = status;

        // "No partial output, ever" (FS-12 §10) begins here: the guarded walk never writes,
        // so there is nothing to clean up and no `.rendlio-partial` to leave behind.
        using var sandbox = new CurrentDirectorySandbox("rendlio-sec-");

        GuardedRun.WalkFile(RepoPaths.FixtureInput(fixture)).Fault.ShouldNotBeNull();

        sandbox.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Expectations))]
    public void The_fixture_leaves_nothing_beside_its_own_input(
        string fixture,
        string code,
        int exitCode,
        ReportStatus status)
    {
        _ = code;
        _ = exitCode;
        _ = status;

        // The sandbox above only sees what a *relative* output path would produce. FS-12 §10's
        // "no output file exists (including no .rendlio-partial leftovers)" also has to hold
        // where the input is, which is where a writer deriving its output path from the input
        // would put one — and a fixture directory is the one place a leftover would be committed.
        string directory = RepoPaths.Fixture(fixture);
        string[] before = Contents(directory);

        GuardedRun.WalkFile(RepoPaths.FixtureInput(fixture)).Fault.ShouldNotBeNull();

        Contents(directory).ShouldBe(before, fixture);
    }

    [Theory]
    [MemberData(nameof(ContainerFixtures))]
    public void The_committed_container_still_matches_its_generator(string fixture)
    {
        // The committed bytes are what the tests above read, so the generator is provenance
        // rather than the source of truth. Comparing structure — not bytes — keeps this
        // honest without pinning the fixtures to one deflate implementation's output.
        byte[] regenerated = HostileFileFactory.Build(fixture);
        byte[] committed = File.ReadAllBytes(RepoPaths.FixtureInput(fixture));

        EntryShapes(committed).ShouldBe(EntryShapes(regenerated), fixture);
    }

    [Theory]
    [MemberData(nameof(RawFixtures))]
    public void The_committed_raw_fixture_is_byte_for_byte_what_the_generator_writes(string fixture)
    {
        // Neither of these files has a compressed stream in it, so nothing about them can shift
        // with the runtime and the strongest available comparison is the right one. It is also
        // the only one available: they are not archives, so there are no part names to line up.
        File.ReadAllBytes(RepoPaths.FixtureInput(fixture)).ShouldBe(HostileFileFactory.Build(fixture), fixture);
    }

    [Fact]
    public void Every_generated_fixture_is_committed()
    {
        foreach (string fixture in HostileFileFactory.All)
        {
            File.Exists(RepoPaths.FixtureInput(fixture)).ShouldBeTrue(fixture);
            File.Exists(Path.Combine(RepoPaths.Fixture(fixture), "README.md")).ShouldBeTrue(fixture);
        }
    }

    [Fact]
    public void Every_committed_fixture_is_small_enough_to_belong_in_git()
    {
        // FS-12 §Fixtures draws the line at what a fixture directory may hold: an input too large
        // or too dangerous to commit ships as README.md + gen.json and is produced at test run
        // instead (docs/FEATURE-REGISTRY-TOOLING.md §6.5, which this WI taught REG004). Committing
        // a multi-megabyte workbook to satisfy that check instead is the failure this catches —
        // the ratio bomb is the reminder that a hostile input's *inflated* size says nothing about
        // the size of the bytes that carry it.
        foreach (string fixture in HostileFileFactory.All)
        {
            new FileInfo(RepoPaths.FixtureInput(fixture)).Length.ShouldBeLessThan(CommittableBytes, fixture);
        }
    }

    [Fact]
    public void Every_generated_fixture_is_held_to_the_abort_contract()
    {
        // Without this, adding a fixture to the generator and forgetting to add its row above
        // would leave it committed, listed in features.yaml, and asserted by nothing.
        // SEC/sandbox-options is the single exception, and it is named here rather than filtered
        // loosely so a new fixture still cannot slip through: FS-12 §16 refuses the OPTION before
        // the file is opened, so that fixture's container is the benign control and walks clean.
        // SandboxOptionsFixtureTests owns its W8112 assertions.
        Expectations.Select(static row => (string)row[0])
            .ShouldBe(
                HostileFileFactory.All.Where(static fixture => fixture != HostileFileFactory.SandboxOptions),
                ignoreOrder: true);
    }

    [Fact]
    public void The_zip_slip_fixture_carries_both_the_literal_and_the_encoded_traversal()
    {
        // A walker that only refuses one of these is a walker that can be talked into the
        // other, so the fixture has to contain both for the assertion above to mean anything.
        IReadOnlyList<string> names =
            PartNames(File.ReadAllBytes(RepoPaths.FixtureInput(HostileFileFactory.ZipSlip)));

        names.ShouldContain("../../evil.xml");
        names.ShouldContain("%2e%2e%2f%2e%2e%2fevil2.xml");
    }

    [Fact]
    public void The_duplicate_part_fixture_carries_two_entries_that_are_one_OPC_part()
    {
        // FS-12's fixture row is specific: two entries *differing only in case*. An
        // exact-name pair would raise the same W8006 and leave the case-folding half of
        // §3.2's equivalence rule untested, so the shape is asserted rather than assumed.
        IReadOnlyList<string> names =
            PartNames(File.ReadAllBytes(RepoPaths.FixtureInput(HostileFileFactory.DuplicatePart)));

        names.ShouldContain("xl/worksheets/sheet1.xml");
        names.ShouldContain("xl/worksheets/Sheet1.xml");
        OpcPartName.Comparer.Equals("xl/worksheets/sheet1.xml", "xl/worksheets/Sheet1.xml").ShouldBeTrue();
    }

    [Fact]
    public void The_header_mismatch_fixture_is_refused_on_the_entry_whose_header_is_forged()
    {
        // W8007 can only come from the cross-check, but it says nothing about *which* entry
        // tripped it — and a fixture that forged the wrong one would still be green.
        GuardedRun.WalkFile(RepoPaths.FixtureInput(HostileFileFactory.HeaderMismatch))
            .Warnings.ShouldHaveSingleItem()
            .Message.ShouldContain("xl/worksheets/sheet1.xml");
    }

    [Fact]
    public void The_zip_encrypted_entry_fixture_is_refused_for_encryption_and_nothing_else()
    {
        // W8008 covers every ZIP feature Rendlio will not read — multi-disk, an unsupported
        // method, undecodable deflate data (FS-12 OPEN-7). Only the message says which, so
        // only the message can hold this fixture to the row it was written for.
        GuardedRun.WalkFile(RepoPaths.FixtureInput(HostileFileFactory.ZipEncryptedEntry))
            .Warnings.ShouldHaveSingleItem()
            .Message.ShouldContain("encrypted entry");
    }

    [Fact]
    public void The_encrypted_cfb_fixture_tells_the_user_to_remove_the_password()
    {
        // FS-12's fixture row requires the message to name password protection, and FS-01 §1.1
        // has three W1002 details — a CFB that lost its EncryptedPackage stream would still be
        // W1002, with the wrong advice in it.
        GuardedRun.WalkFile(RepoPaths.FixtureInput(HostileFileFactory.EncryptedCfb))
            .Warnings.ShouldHaveSingleItem()
            .Message.ShouldContain("remove the password in Excel");
    }

    [Fact]
    public void The_ratio_bomb_fixture_really_is_over_the_cap()
    {
        // If the committed bytes ever stopped inflating past 200:1 the fixture would pass for
        // the wrong reason, so the ratio itself is asserted rather than assumed.
        using var archive = new ZipArchive(
            File.OpenRead(RepoPaths.FixtureInput(HostileFileFactory.RatioBomb)),
            ZipArchiveMode.Read);

        ZipArchiveEntry bomb = archive.GetEntry("xl/sharedStrings.xml").ShouldNotBeNull();
        bomb.Length.ShouldBe(HostileFileFactory.RatioBombBytes);
        bomb.Length.ShouldBeGreaterThan(ResourceLimits.CompressionRatioFloorBytes);
        (bomb.Length / bomb.CompressedLength).ShouldBeGreaterThan(ResourceLimits.Defaults.MaxCompressionRatio);
    }

    [Fact]
    public void The_xxe_fixture_really_carries_an_external_entity_declaration()
    {
        // The same argument as the ratio bomb, for the two fixtures whose hostility is *inside* a
        // part rather than in the archive around it: the provenance theory compares entry shape,
        // and a worksheet that lost its DOCTYPE would keep its name, flags, method and header
        // agreement — so this fixture could stop being hostile with every test still green.
        string sheet = PartText(HostileFileFactory.Xxe, "xl/worksheets/sheet1.xml");

        sheet.ShouldContain("<!DOCTYPE");
        sheet.ShouldContain("<!ENTITY xxe SYSTEM");
    }

    [Fact]
    public void The_deep_xml_fixture_really_nests_past_the_depth_cap()
    {
        string sheet = PartText(HostileFileFactory.DeepXml, "xl/worksheets/sheet1.xml");

        int nesting = sheet.Split("<n>").Length - 1;

        nesting.ShouldBe(HostileFileFactory.DeepXmlNesting);
        nesting.ShouldBeGreaterThan(ResourceLimits.Defaults.MaxXmlDepth);
    }

    [Fact]
    public void A_structurally_sound_package_walks_all_the_way_through()
    {
        // The control case. Without it, a guard that refused everything would pass every test
        // above and still be useless.
        GuardedRunResult result = GuardedRun.Walk(HostileFileFactory.BuildBenign());

        result.Fault.ShouldBeNull();
        result.ExitCode.ShouldBe(0);
        result.Status.ShouldBe(ReportStatus.Success);
        result.PartsRead.Count.ShouldBe(5);
    }

    private static string PartText(string fixture, string partName)
    {
        using var archive = new ZipArchive(
            File.OpenRead(RepoPaths.FixtureInput(fixture)),
            ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry(partName).ShouldNotBeNull().Open(), Encoding.UTF8);

        return reader.ReadToEnd();
    }

    // Ordinal-sorted so the comparison is about what is there, not about the order the file
    // system happened to enumerate it in.
    private static string[] Contents(string directory) =>
    [
        .. Directory.EnumerateFileSystemEntries(directory, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal),
    ];

    private static IReadOnlyList<string> PartNames(byte[] container)
    {
        using var archive = new ZipArchive(new MemoryStream(container, writable: false), ZipArchiveMode.Read);

        return [.. archive.Entries.Select(static entry => entry.FullName)];
    }

    /// <summary>
    /// Every central-directory entry reduced to the fields a forgery can live in. Names alone
    /// would make the comparison above a tautology for the two fixtures whose hostility is
    /// invisible in them — <c>header-mismatch</c> forges only the worksheet's local size fields
    /// and <c>zip-encrypted-entry</c> only one general-purpose bit, so both carry exactly the
    /// benign package's five part names and would survive a regeneration that lost the forgery.
    /// The sizes are compared to each other rather than reported, because a deflate length is
    /// the one value here that legitimately shifts with the runtime (SEC/ratio-bomb's README).
    /// </summary>
    private static List<EntryShape> EntryShapes(byte[] container)
    {
        // APPNOTE.TXT 4.3.16: the end-of-central-directory record is last, and it is a fixed 22
        // bytes because none of these fixtures carries an archive comment.
        ReadOnlySpan<byte> bytes = container;
        ReadOnlySpan<byte> end = bytes[^22..];
        BinaryPrimitives.ReadUInt32LittleEndian(end).ShouldBe(0x0605_4B50u);

        int count = BinaryPrimitives.ReadUInt16LittleEndian(end[8..]);
        int offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(end[16..]);
        var shapes = new List<EntryShape>(count);

        for (int remaining = count; remaining > 0; remaining--)
        {
            // APPNOTE.TXT 4.3.12: a 46-byte header, then the name, the extra field, the comment.
            ReadOnlySpan<byte> central = bytes[offset..];
            BinaryPrimitives.ReadUInt32LittleEndian(central).ShouldBe(0x0201_4B50u);

            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(central[28..]);
            int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(central[30..]);
            int commentLength = BinaryPrimitives.ReadUInt16LittleEndian(central[32..]);
            int localOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(central[42..]);

            // APPNOTE.TXT 4.3.7: the local header repeats the CRC at +14 and the two sizes at
            // +18 and +22 — the same three words the central record holds at +16, +20 and +24,
            // in the same order, which is why twelve bytes compare against twelve.
            ReadOnlySpan<byte> local = bytes[localOffset..];
            BinaryPrimitives.ReadUInt32LittleEndian(local).ShouldBe(0x0403_4B50u);

            shapes.Add(new EntryShape(
                Encoding.UTF8.GetString(central.Slice(46, nameLength)),
                BinaryPrimitives.ReadUInt16LittleEndian(central[8..]),
                BinaryPrimitives.ReadUInt16LittleEndian(central[10..]),
                local.Slice(14, 12).SequenceEqual(central.Slice(16, 12))));

            offset += 46 + nameLength + extraLength + commentLength;
        }

        return shapes;
    }

    /// <summary>
    /// One archive entry as the provenance check sees it: the raw name, the general-purpose
    /// flag word, the compression method, and whether the local header repeats the CRC and
    /// sizes its central-directory record declares.
    /// </summary>
    private readonly record struct EntryShape(
        string Name,
        ushort GeneralPurposeFlags,
        ushort Method,
        bool LocalHeaderRepeatsCentralRecord);
}
