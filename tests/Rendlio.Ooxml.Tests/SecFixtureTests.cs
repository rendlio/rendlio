using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The hostile fixtures under <c>spec/fixtures/SEC/</c> (FS-12 §Fixtures) — the committed ones
/// and the generated ones, which carry <c>README.md</c> + <c>gen.json</c> and are produced at
/// test run. Each one asserts what FS-12 calls the common abort contract: the right code, the
/// right exit code, the right <c>result.status</c>, and no output anywhere.
/// </summary>
[Collection(SerialWorkingDirectory.Name)]
public sealed class SecFixtureTests
{
    /// <summary>
    /// The largest input a fixture directory may commit. FS-12 §Fixtures sends anything past this
    /// to the generated kind instead (README.md + gen.json), so the number is the boundary between
    /// the two kinds and not a preference — <see cref="SecAbortFixtureTests"/> holds the other
    /// side of it.
    /// </summary>
    internal const long CommittableBytes = 200 * 1024;

    private const string ReadmeFile = "README.md";

    private const string GenFile = "gen.json";

    /// <summary>ZIP compression method 0 — the entry's payload is its content (APPNOTE 4.4.5).</summary>
    private const ushort StoredMethod = 0;

    public static TheoryData<string, string, int, ReportStatus> Expectations => new()
    {
        // fixture, W-code, exit code, result.status
        { HostileFileFactory.ZipSlip, SecurityWarnings.InvalidPartName, 3, ReportStatus.InvalidInput },
        { HostileFileFactory.DuplicatePart, SecurityWarnings.DuplicatePartName, 3, ReportStatus.InvalidInput },
        { HostileFileFactory.HeaderMismatch, SecurityWarnings.LocalHeaderMismatch, 3, ReportStatus.InvalidInput },
        { HostileFileFactory.ZipEncryptedEntry, SecurityWarnings.UnsupportedZipFeature, 3, ReportStatus.InvalidInput },

        // Beside W8008 on purpose: telling a damaged entry apart from an encrypted one is the
        // whole of OPEN-7, and these two rows are what keeps the distinction asserted.
        {
            HostileFileFactory.UndecodableDeflate,
            SecurityWarnings.UndecodableEntryData,
            3,
            ReportStatus.InvalidInput
        },
        { HostileFileFactory.Xxe, SecurityWarnings.DtdProhibited, 3, ReportStatus.InvalidInput },

        // FS-01 owns file identity (§1.1), so these two carry W1xxx codes rather than W8xxx —
        // the abort contract is the same, and FS-12 §3.1 step 2 defers to FS-01 by name.
        { HostileFileFactory.NotAZip, ParseWarnings.NotAZipArchive, 3, ReportStatus.InvalidInput },
        { HostileFileFactory.EncryptedCfb, ParseWarnings.OleCompoundFile, 3, ReportStatus.InvalidInput },

        { HostileFileFactory.BillionLaughs, SecurityWarnings.DtdProhibited, 3, ReportStatus.InvalidInput },

        { HostileFileFactory.RatioBomb, SecurityWarnings.CompressionRatioExceeded, 4, ReportStatus.ResourceLimit },
        { HostileFileFactory.EntryBomb, SecurityWarnings.EntryUncompressedExceeded, 4, ReportStatus.ResourceLimit },
        { HostileFileFactory.TotalBomb, SecurityWarnings.UncompressedTotalExceeded, 4, ReportStatus.ResourceLimit },
        { HostileFileFactory.DeepXml, SecurityWarnings.XmlDepthExceeded, 4, ReportStatus.ResourceLimit },
        { HostileFileFactory.StringTooLong, SecurityWarnings.StringTooLong, 4, ReportStatus.ResourceLimit },
    };

    /// <summary>
    /// The fixtures whose documented refusal the M1 part graph cannot reach, and why. FS-12
    /// §3.1's "on demand" rule is that only a part FS-01 §2's graph reaches is ever inflated, so
    /// a fixture listed here promises a code the assembled pipeline does not produce — and the
    /// theory below pins the exit-0 conversion it produces instead, rather than skipping it.
    /// </summary>
    /// <remarks>
    /// One entry, FS-12 OPEN-15: <c>SEC/total-bomb</c> needs more than 2 GB moved through one run
    /// to reach the run-wide cap, and at M1 the graph only inflates the workbook, its worksheets,
    /// the shared strings, the styles, the theme and — since FS-03 §14 landed — the drawings. Its
    /// seventeen bomb parts are media, which stay <c>Recorded</c>. The other three bombs were on this list
    /// until RE-194 declared their shared-string part; keeping the list explicit rather than
    /// deriving it from a run is what makes adding to it a deliberate act.
    /// </remarks>
    private static readonly string[] BeyondThePartGraph = [HostileFileFactory.TotalBomb];

    /// <summary>
    /// The committed archives whose bytes are reproducible — every zip fixture but the ratio
    /// bomb, which is the only one left carrying a deflated entry.
    /// </summary>
    public static TheoryData<string> ContainerFixtures =>
        new(HostileFileFactory.ZipFixtures.Except(
            HostileFileFactory.RatioBombFixtures,
            StringComparer.Ordinal));

    public static TheoryData<string> RatioBombFixtures => new(HostileFileFactory.RatioBombFixtures);

    public static TheoryData<string> RawFixtures => new(HostileFileFactory.RawFixtures);

    public static TheoryData<string> GeneratedFixtures => new(HostileFileFactory.GeneratedFixtures);

    public static TheoryData<string> BenignControls => new(HostileFileFactory.BenignControlFixtures);

    [Theory]
    [MemberData(nameof(Expectations))]
    public void The_fixture_is_refused_with_its_code_and_exit_code(
        string fixture,
        string code,
        int exitCode,
        ReportStatus status)
    {
        GuardedRunResult result = GuardedRun.WalkFile(HostileInputs.Locate(fixture));

        result.WarningCode.ShouldBe(code, fixture);
        result.ExitCode.ShouldBe(exitCode, fixture);
        result.Status.ShouldBe(status, fixture);
    }

    [Theory]
    [MemberData(nameof(Expectations))]
    public void The_fixture_is_refused_the_same_way_through_the_part_graph(
        string fixture,
        string code,
        int exitCode,
        ReportStatus status)
    {
        // The theory above walks every ZIP entry the archive holds. No FS text asks for that, and
        // the pipeline does not do it: FS-12 §3.1 step 5 inflates "for each part, on demand", and
        // FS-01 §2 decides which parts exist by following relationships. So a fixture can satisfy
        // the row above and still convert cleanly in the product — which is exactly what
        // SEC/ratio-bomb, SEC/billion-laughs and SEC/entry-bomb did until RE-194: all three put
        // their payload in an undeclared xl/sharedStrings.xml, so nothing ever opened it and the
        // pipeline reported success at exit 0 while this file asserted W8004, W8009 and W8013.
        //
        // This is that assertion through a graph-driven composition instead, so the promise and
        // the product cannot drift apart again. BeyondThePartGraph is the one documented
        // divergence and its actual outcome is pinned rather than excused — a fixture that starts
        // firing its code fails here and comes off the list.
        WorksheetRunResult run = WorksheetRun.BuildFile(HostileInputs.Locate(fixture));

        if (BeyondThePartGraph.Contains(fixture, StringComparer.Ordinal))
        {
            run.FaultCode.ShouldBeNull(fixture);
            run.Warnings.ShouldBeEmpty(fixture);
            run.ExitCode.ShouldBe(0, fixture);
            run.Status.ShouldBe(ReportStatus.Success, fixture);
            return;
        }

        run.FaultCode.ShouldBe(code, fixture);
        run.ExitCode.ShouldBe(exitCode, fixture);
        run.Status.ShouldBe(status, fixture);
    }

    [Theory]
    [InlineData(HostileFileFactory.RatioBomb, "xl/sharedStrings.xml")]
    [InlineData(HostileFileFactory.BillionLaughs, "xl/sharedStrings.xml")]
    [InlineData(HostileFileFactory.EntryBomb, "xl/sharedStrings.xml")]
    [InlineData(HostileFileFactory.Xxe, "xl/worksheets/sheet1.xml")]
    public void The_part_the_part_graph_refuses_is_the_one_the_fixture_declares_hostile(
        string fixture,
        string hostilePart)
    {
        // The theory above asserts a code, an exit code and a status — none of which say *which*
        // part produced them, and for these fixtures that is the whole question RE-194 was about.
        // The three bombs' payload sits in a part the package now declares; a declaration that
        // reached the wrong target, or a relationship whose Id nothing resolves, could leave the
        // run refused for some other reason and every assertion above would still be green. W8004,
        // W8009 and W8013 all publish a `{part}` in their message (FS-12 §11), so the message is
        // where "the guard fired on the payload" can actually be read.
        //
        // SEC/xxe is the control: its DOCTYPE has always been in the worksheet, which the graph
        // reaches by relationship whatever the shared-string wiring does, so a run that named the
        // sheet here before RE-194 and names it now shows the assertion is measuring the part and
        // not the change.
        WorksheetRunResult run = WorksheetRun.BuildFile(HostileInputs.Locate(fixture));

        run.Fault.ShouldNotBeNull(fixture);
        run.Warnings.ShouldHaveSingleItem().Message.ShouldContain(hostilePart, Case.Sensitive, fixture);
    }

    [Fact]
    public void A_hostile_part_nothing_references_is_never_refused_and_never_reported()
    {
        // The rule the theory above rests on, stated once against the smallest case that shows
        // it: the same 1027:1 constant run SEC/ratio-bomb carries, in an entry the package
        // declares nowhere. Its name is validated and checked for duplicates when the central
        // directory is read (FS-12 §3.1 step 4, eager over every entry) and then nothing else
        // happens to it: the local-header cross-check of step 6 and step 5's three counters both
        // live in OpenPart, which is never called for a part the graph did not reach. So there is
        // no warning to report and nothing to refuse. (Step 8 runs its bytes through the checksum
        // and through nothing else; DamagedPartTests holds that a bomb is no reason to complain.) Without this, "the fixture had to be wired"
        // is a claim about a fixture rather than about the walk, and the next payload lands
        // undeclared too.
        byte[] bomb = new byte[HostileFileFactory.RatioBombBytes];
        Array.Fill(bomb, (byte)'A');

        byte[] container = ZipBuilder.Build(
        [
            .. HostileFileFactory.BenignEntries(),
            new ZipEntrySpec("xl/orphan.xml", bomb),
        ]);

        WorksheetRunResult run = WorksheetRun.Build(container);

        run.Fault.ShouldBeNull();
        run.Warnings.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
        run.Status.ShouldBe(ReportStatus.Success);

        // And the same bytes through the read-every-part rig do fire, so the difference is
        // reachability and not the guard.
        GuardedRun.Walk(container).WarningCode.ShouldBe(SecurityWarnings.CompressionRatioExceeded);
    }

    [Theory]
    [InlineData("[Content_Types].xml")]
    [InlineData("_rels/.rels")]
    [InlineData("xl/_rels/workbook.xml.rels")]
    public void A_hostile_part_the_format_fixes_by_name_is_inflated_and_refused(string partName)
    {
        // The other half of the rule above, and the half that is easy to state wrongly: "reached by
        // relationship" is not the whole of what a run inflates. These three names are opened *by
        // name* because they cannot be reached any other way — a relationship part is never the
        // target of a relationship (ECMA-376 Part 2 §9.3, §10.2) — so FS-12 §3.1's "on demand" rule
        // has a list of two entries, not one, and the guard covers both.
        //
        // Pinned because the FS text is the requirement here: a paragraph that said only
        // "relationships" would licence an implementation that stopped guarding the `_rels/` parts,
        // and W8004 coverage of them would go quiet with the FS on its side. Round 1's review
        // caught exactly that wording; this is what stops it coming back.
        byte[] bomb = new byte[HostileFileFactory.RatioBombBytes];
        Array.Fill(bomb, (byte)'A');

        List<ZipEntrySpec> entries = HostileFileFactory.BenignEntries();
        int at = entries.FindIndex(entry => string.Equals(entry.Name, partName, StringComparison.Ordinal));

        // Not an assumption: a base package that renamed one of these would otherwise leave the
        // theory measuring a sixth part nobody points at, i.e. the test above with a longer name.
        at.ShouldBeGreaterThanOrEqualTo(0, partName);
        entries[at] = new ZipEntrySpec(partName, bomb);

        WorksheetRunResult run = WorksheetRun.Build(ZipBuilder.Build(entries));

        run.FaultCode.ShouldBe(SecurityWarnings.CompressionRatioExceeded, partName);
        run.ExitCode.ShouldBe(4, partName);
        run.Status.ShouldBe(ReportStatus.ResourceLimit, partName);
        run.Warnings.ShouldHaveSingleItem().Message.ShouldContain(partName);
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
        ReportWarning warning = GuardedRun.WalkFile(HostileInputs.Locate(fixture))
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

        GuardedRun.WalkFile(HostileInputs.Locate(fixture)).Fault.ShouldNotBeNull();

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
        // For a generated fixture "where the input is" is where it was produced, which is why
        // this reads the input's own directory rather than the fixture directory.
        string directory = HostileInputs.InputDirectory(fixture);
        string[] before = Contents(directory);

        GuardedRun.WalkFile(HostileInputs.Locate(fixture)).Fault.ShouldNotBeNull();

        Contents(directory).ShouldBe(before, fixture);
    }

    [Theory]
    [MemberData(nameof(ContainerFixtures))]
    public void The_committed_container_still_matches_its_generator(string fixture)
    {
        // The committed bytes are what the tests above read, so the generator is provenance
        // rather than the source of truth. Every part of every one of these is stored, so the
        // archive is a function of its content and byte equality is both available and the
        // strongest thing to say — see ZipBuilder.BuildStored. SEC/ratio-bomb is the exception
        // and is compared by shape below; nothing else here has a compressor in it.
        byte[] regenerated = HostileFileFactory.Build(fixture);
        byte[] committed = File.ReadAllBytes(RepoPaths.FixtureInput(fixture));

        committed.ShouldBe(regenerated, fixture);
    }

    [Theory]
    [MemberData(nameof(RatioBombFixtures))]
    public void The_committed_ratio_bomb_still_matches_its_generator_in_shape(string fixture)
    {
        // The one committed container this repository cannot compare byte for byte. Its
        // shared-string part is 4 MiB of one repeated byte declared as Deflate, because a
        // compression ratio is what the fixture is about (FS-12 OPEN-2, W8004) — and deflate
        // output is a property of the runtime that produced it. So structure is what is left:
        // each entry's name, method, CRC-32 and uncompressed length, which is enough to fail
        // when a part's *content* drifts from the generator and not only when the archive
        // around it does.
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
    public void Every_committed_fixture_is_in_the_tree_with_its_README()
    {
        foreach (string fixture in HostileFileFactory.CommittedFixtures)
        {
            File.Exists(RepoPaths.FixtureInput(fixture)).ShouldBeTrue(fixture);
            File.Exists(Path.Combine(RepoPaths.Fixture(fixture), ReadmeFile)).ShouldBeTrue(fixture);
        }
    }

    [Fact]
    public void Every_committed_fixture_is_small_enough_to_belong_in_git()
    {
        // FS-12 §Fixtures draws the line at what a fixture directory may hold: an input too large
        // or too dangerous to commit ships as README.md + gen.json and is produced at test run
        // instead (docs/FEATURE-REGISTRY-TOOLING.md §6.5, where REG004 learned the kind).
        // Committing a multi-megabyte workbook to satisfy that check instead is the failure this
        // catches — the ratio bomb is the reminder that a hostile input's *inflated* size says
        // nothing about the size of the bytes that carry it.
        foreach (string fixture in HostileFileFactory.CommittedFixtures)
        {
            new FileInfo(RepoPaths.FixtureInput(fixture)).Length.ShouldBeLessThan(CommittableBytes, fixture);
        }
    }

    [Theory]
    [MemberData(nameof(GeneratedFixtures))]
    public void Every_generated_fixture_holds_gen_json_where_a_workbook_would_be(string fixture)
    {
        // The other half of the same rule, and the half REG004 keys on: a generated fixture's
        // directory carries README.md + gen.json and *no* input.xlsx. Producing one at test run
        // and then leaving it in the tree would satisfy REG004 the wrong way round and commit
        // the megabytes the kind exists to avoid, so the absence is asserted, not assumed.
        string directory = RepoPaths.Fixture(fixture);

        Contents(directory).Select(Path.GetFileName).ShouldBe([GenFile, ReadmeFile], ignoreOrder: true, fixture);
    }

    [Fact]
    public void Every_fixture_the_generator_knows_is_held_to_the_abort_contract()
    {
        // Every fixture on HostileFileFactory.All, committed or generated — "generated" in this
        // file now also means the narrower FS-12 §Fixtures kind, so this one is named for what it
        // covers. Without it, adding a fixture to the generator and forgetting to add its row
        // above would leave it in the tree, listed in features.yaml, and asserted by nothing.
        // The exceptions are enumerated by name in HostileFileFactory.BenignControlFixtures
        // rather than filtered by a predicate, so a new fixture still cannot slip through: those
        // two are sound containers whose subject is elsewhere — the sandbox deny-list refuses
        // the OPTION before the file is opened (FS-12 §16) and cancellation comes from the host
        // (§9) — so their walk is expected to be clean. SandboxOptionsFixtureTests owns the
        // W8112 assertions; Rendlio.Engine.Tests owns the W8111 ones.
        Expectations.Select(static row => (string)row[0])
            .ShouldBe(
                HostileFileFactory.All
                    .Except(HostileFileFactory.BenignControlFixtures)
                    .Except(HostileFileFactory.NamedAndConvertedFixtures),
                ignoreOrder: true);
    }

    [Fact]
    public void The_damaged_part_fixture_is_named_and_not_refused()
    {
        // One digit of a number has changed and the part is as long and as well-formed as before, so
        // the checksum is all that can tell. FS-12 §3.1 step 8: named, exit 1, and read to the end.
        GuardedRunResult walk = GuardedRun.WalkFile(RepoPaths.FixtureInput(HostileFileFactory.DamagedPart));

        walk.Fault.ShouldBeNull();
        walk.ExitCode.ShouldBe(1);
        walk.PartsRead.ShouldContain("xl/worksheets/sheet1.xml");

        ReportWarning warning = walk.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe("W8015");
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Location.ShouldNotBeNull().ObjectId.ShouldBe("xl/worksheets/sheet1.xml");
        warning.Message.ShouldBe(
            "Damaged part 'xl/worksheets/sheet1.xml': its content does not match its checksum; "
                + "what is printed from it may be wrong.");
    }

    [Theory]
    [MemberData(nameof(BenignControls))]
    public void A_benign_control_fixture_walks_clean(string fixture)
    {
        // The other side of the exclusion Every_fixture_the_generator_knows_is_held_to_the_abort_contract
        // grants these two. They are excused from the abort contract because what they exercise
        // happens outside the walk — an option refused before the file is opened (FS-12 §16) and a
        // token the host cancelled (§9) — and that excuse is only sound while their containers are
        // beyond reproach. If a workbook here could trip a guard, every assertion those fixtures
        // carry could be passing for the wrong reason, and a stopped run would have two possible
        // explanations where the whole point of the fixture is that it has one.
        //
        // A theory over the list rather than a test per fixture, so an entry cannot be added to
        // BenignControlFixtures — which takes it out of the abort contract — without acquiring this
        // pin at the same moment.
        GuardedRunResult walk = GuardedRun.WalkFile(RepoPaths.FixtureInput(fixture));

        walk.Fault.ShouldBeNull(fixture);
        walk.Warnings.ShouldBeEmpty(fixture);
        walk.ExitCode.ShouldBe(0, fixture);
        walk.PartsRead.ShouldContain("xl/worksheets/sheet1.xml", fixture);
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
        // If the committed bytes ever stopped inflating past the cap the fixture would pass for
        // the wrong reason, so the ratio itself is asserted rather than assumed. The margin is
        // thin by construction — the cap sits just under deflate's 1032:1 ceiling (FS-12 OPEN-2) —
        // so this assertion is the tripwire for a runtime whose deflate got measurably worse.
        using var archive = new ZipArchive(
            File.OpenRead(RepoPaths.FixtureInput(HostileFileFactory.RatioBomb)),
            ZipArchiveMode.Read);

        ZipArchiveEntry bomb = archive.GetEntry("xl/sharedStrings.xml").ShouldNotBeNull();
        bomb.Length.ShouldBe(HostileFileFactory.RatioBombBytes);
        bomb.Length.ShouldBeGreaterThan(ResourceLimits.CompressionRatioFloorBytes);
        (bomb.Length / bomb.CompressedLength).ShouldBeGreaterThan(ResourceLimits.Defaults.MaxCompressionRatio);
    }

    [Fact]
    public void The_ratio_bomb_report_names_the_cap_that_refused_it()
    {
        // The number W8004's message carries is the one OPEN-2 moved, and it is what a user
        // reads before deciding what to put in RENDLIO_MAX_COMPRESSION_RATIO. Nothing else pins
        // it: every other assertion on this fixture checks the code, the exit code or the
        // severity, so a wrong argument handed to ResourceLimitException would render a cap that
        // was never enforced and stay green.
        ReportWarning warning = GuardedRun.WalkFile(RepoPaths.FixtureInput(HostileFileFactory.RatioBomb))
            .Warnings.ShouldHaveSingleItem();

        warning.Message.ShouldContain("xl/sharedStrings.xml");
        warning.Message.ShouldContain(
            ResourceLimits.Defaults.MaxCompressionRatio.ToString(CultureInfo.InvariantCulture) + ":1");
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
    public void The_entry_bomb_fixture_really_inflates_past_the_per_entry_cap()
    {
        // The generated bombs have no committed bytes for a reviewer to check, so every claim
        // their README makes is asserted here instead — and the claims are exact numbers, not
        // "large".
        EntryMeasurement bomb = Measure(HostileFileFactory.EntryBomb, "xl/sharedStrings.xml");

        bomb.UncompressedBytes.ShouldBe(HostileFileFactory.EntryBombBytes);
        bomb.UncompressedBytes.ShouldBeGreaterThan(ResourceLimits.Defaults.MaxEntryUncompressed);

        // And it has to be the *byte* cap that stops it. A bomb over the ratio cap as well
        // would be refused with W8004 before the per-entry counter was ever consulted, and this
        // fixture would silently become a second SEC/ratio-bomb.
        bomb.Ratio.ShouldBeLessThan(ResourceLimits.Defaults.MaxCompressionRatio);
    }

    [Fact]
    public void The_entry_bomb_is_refused_on_the_part_that_is_the_bomb()
    {
        // W8013 says a cap was breached but not by what, and the bomb sits behind five ordinary
        // parts in this package. Only the message can hold the fixture to the entry it was
        // written for — a bomb that ended up on a different part would raise the same code.
        GuardedRun.WalkFile(HostileInputs.Locate(HostileFileFactory.EntryBomb))
            .Warnings.ShouldHaveSingleItem()
            .Message.ShouldContain("xl/sharedStrings.xml");
    }

    [Fact]
    public void The_entry_bomb_fixture_declares_a_size_the_pre_check_would_let_through()
    {
        // FS-12 §3.1 step 5 is a live counter over produced bytes; the implementation also reads
        // the declared size first, to avoid allocating a buffer the caps already forbid. A bomb
        // that declared the truth would stop at that pre-check and this fixture would prove
        // nothing about the counter, which is the guard the step actually specifies.
        using var archive = new ZipArchive(
            File.OpenRead(HostileInputs.Locate(HostileFileFactory.EntryBomb)),
            ZipArchiveMode.Read);

        ZipArchiveEntry bomb = archive.GetEntry("xl/sharedStrings.xml").ShouldNotBeNull();

        bomb.Length.ShouldBe(HostileFileFactory.DeclaredBombBytes);
        bomb.Length.ShouldBeLessThan(ResourceLimits.Defaults.MaxEntryUncompressed);
    }

    [Fact]
    public void The_total_bomb_fixture_really_passes_the_run_wide_cap_and_nothing_else()
    {
        // Two numbers, and the fixture is only about W8003 while both hold: every entry well
        // inside the per-entry cap, and the set of them past the run-wide total. Lose the first
        // and the file is an entry bomb; lose the second and it is a benign large workbook.
        long total = HostileFileFactory.TotalBombEntryBytes * HostileFileFactory.TotalBombEntries;

        HostileFileFactory.TotalBombEntryBytes.ShouldBeLessThan(ResourceLimits.Defaults.MaxEntryUncompressed);
        total.ShouldBeGreaterThan(ResourceLimits.Defaults.MaxUncompressedTotal);

        // And past it by a whole entry, not by the handful of bytes the package's ordinary parts
        // happen to contribute. A fixture that crossed the cap by 1,726 bytes would be one edit
        // to [Content_Types].xml away from not crossing it, and would pass as benign.
        (total - ResourceLimits.Defaults.MaxUncompressedTotal)
            .ShouldBeGreaterThanOrEqualTo(HostileFileFactory.TotalBombEntryBytes);

        // Produced bytes pass the cap; *declared* bytes must not. This is the third number, and
        // it is what makes the counter the only thing that can stop this file: if the headers
        // themselves added up past the cap, a check reading declarations rather than produced
        // bytes could refuse it without inflating a byte, and W8003 would prove nothing about a
        // live counter. Fifteen of the seventeen entries declare truthfully — enough that each
        // ends cleanly under FS-12 §3.1 step 5's length comparison — and the sum still clears the
        // cap from below only because the last two do not.
        HostileFileFactory.TotalBombDeclaredBytes
            .ShouldBeLessThan(ResourceLimits.Defaults.MaxUncompressedTotal);

        // Every hostile entry is the same payload, so measuring one measures all of them; the
        // count is what turns one 128 MiB part into 2 GiB of them.
        EntryMeasurement part = Measure(HostileFileFactory.TotalBomb, HostileFileFactory.TotalBombPartName(1));

        part.UncompressedBytes.ShouldBe(HostileFileFactory.TotalBombEntryBytes);
        part.Ratio.ShouldBeLessThan(ResourceLimits.Defaults.MaxCompressionRatio);
        PartNames(File.ReadAllBytes(HostileInputs.Locate(HostileFileFactory.TotalBomb)))
            .Count(static name => name.EndsWith(".bin", StringComparison.Ordinal))
            .ShouldBe(HostileFileFactory.TotalBombEntries);
    }

    [Fact]
    public void The_total_bomb_walk_stops_where_the_counter_trips_and_reads_no_further()
    {
        // W8003's message names no part, so what the walk had finished reading is the only
        // evidence of where the run-wide counter fired. Sixteen entries are the cap exactly, and
        // the package's five ordinary parts contribute 1,726 uncompressed bytes ahead of them —
        // so the crossing is inside the sixteenth bomb, which is what a counter scoped to the
        // run rather than to the entry means. The seventeenth is never opened.
        GuardedRunResult result = GuardedRun.WalkFile(HostileInputs.Locate(HostileFileFactory.TotalBomb));

        // All but two: the one it aborted inside, and the one it never reached.
        result.PartsRead.Count(static name => name.EndsWith(".bin", StringComparison.Ordinal))
            .ShouldBe(HostileFileFactory.TotalBombEntries - 2);
        result.PartsRead.ShouldNotContain(HostileFileFactory.TotalBombPartName(HostileFileFactory.TotalBombEntries - 1));
        result.PartsRead.ShouldNotContain(HostileFileFactory.TotalBombPartName(HostileFileFactory.TotalBombEntries));
    }

    [Fact]
    public void The_total_bomb_crosses_the_cap_inside_the_sixteenth_entry_not_at_its_boundary()
    {
        // Why the walk above reads fifteen parts, as arithmetic rather than as something the next
        // reader re-derives from a confusing failure. TotalBombFirstLyingEntry entries of
        // TotalBombEntryBytes are the run-wide cap EXACTLY, so on the hostile parts alone the
        // counter's `>` comparison would never fire: the sixteenth entry would run to its end,
        // its 64 KiB declaration would not equal its 128 MiB of produced bytes, and FS-12 §3.1
        // step 5's length clause would refuse the file as W8014 — the right refusal for the wrong
        // reason, with the run-wide counter never the thing that stopped it. What tips it over is
        // that the package's own ordinary parts are counted against the same total first. That
        // dependency is load-bearing, the whole margin is those parts' width, and no other
        // assertion here can see it: lose it and the abort contract fails as W8014 with nothing on
        // the screen to explain why.
        long cap = ResourceLimits.Defaults.MaxUncompressedTotal;
        long entry = HostileFileFactory.TotalBombEntryBytes;

        // Counted from the payloads rather than read from the declared uncompressed sizes — in
        // this fixture that field is a claim, which is the whole lesson of it.
        long ordinary = OrdinaryPartBytes(HostileFileFactory.TotalBomb);

        // Everything ordinary plus the entries ahead of the crossing still fits, so those are read
        // whole. Equivalent to `ordinary <= entry`: it bites if an ordinary part ever grows large,
        // because the crossing would move down and the abort contract above would then be
        // expecting the wrong part count.
        (ordinary + ((HostileFileFactory.TotalBombFirstLyingEntry - 1) * entry))
            .ShouldBeLessThanOrEqualTo(
                cap,
                $"{ordinary} ordinary bytes move the crossing below entry "
                    + $"{HostileFileFactory.TotalBombFirstLyingEntry}");

        // Adding the crossing entry passes the cap, so the counter throws inside that entry's read
        // loop, ahead of its own end-of-stream check. It bites if the ordinary parts ever stop
        // being counted against the run-wide total first — the case that silently turns this
        // fixture's W8003 into a W8014.
        (ordinary + (HostileFileFactory.TotalBombFirstLyingEntry * entry))
            .ShouldBeGreaterThan(
                cap,
                $"{ordinary} ordinary bytes cannot carry the total past the cap inside entry "
                    + $"{HostileFileFactory.TotalBombFirstLyingEntry}");
    }

    [Fact]
    public void The_billion_laughs_fixture_really_would_expand_a_billion_times()
    {
        // The DTD is never expanded — that is the whole of threat T5's mitigation — so nothing
        // in the run can tell whether the entities were recursive. Only the bytes can, and a
        // fixture that lost its fan-out would still be refused, still be W8009, and no longer
        // be the billion-laughs test. Nine levels of ten is 10^9 expansions of "lol".
        string strings = PartText(HostileFileFactory.BillionLaughs, "xl/sharedStrings.xml");

        strings.ShouldContain("<!DOCTYPE sst [");
        Occurrences(strings, "<!ENTITY ").ShouldBe(HostileFileFactory.BillionLaughsEntities);
        Occurrences(strings, "&lol8;").ShouldBe(HostileFileFactory.BillionLaughsFanOut);
        Occurrences(strings, "&lol9;").ShouldBe(1);
    }

    [Fact]
    public void The_string_too_long_fixture_really_carries_a_string_over_the_cap()
    {
        // The cell's text node is what the guarded reader measures, so the assertion reads that
        // node rather than counting characters over the whole part — the part's own markup
        // contributes three of them, which is how far a looser count is from meaning anything.
        string sheet = PartText(HostileFileFactory.StringTooLong, "xl/worksheets/sheet1.xml");
        int open = sheet.IndexOf("<t>", StringComparison.Ordinal) + "<t>".Length;
        string text = sheet[open..sheet.IndexOf("</t>", StringComparison.Ordinal)];

        text.Length.ShouldBe(HostileFileFactory.StringTooLongChars);
        text.Length.ShouldBeGreaterThan(ResourceLimits.Defaults.MaxStringLength);
    }

    [Fact]
    public void Each_DTD_fixture_is_refused_on_the_part_that_carries_its_DOCTYPE()
    {
        // SEC/xxe and SEC/billion-laughs are indistinguishable in the table above — same W8009,
        // same exit 3, same status — and the only thing separating them is which part the DOCTYPE
        // is in. Both "really carries a DTD" tests read the fixture's own bytes rather than the
        // run, so a reader that named the wrong part, or a fixture whose DTD moved into the
        // benign worksheet the other one uses, would leave every assertion about either fixture
        // green. W8009 carries the part name (GuardedXmlReader), so the message is what holds
        // each of the two to the row it was written for.
        Refusal(HostileFileFactory.Xxe).Message.ShouldContain("xl/worksheets/sheet1.xml");
        Refusal(HostileFileFactory.BillionLaughs).Message.ShouldContain("xl/sharedStrings.xml");
    }

    [Fact]
    public void The_string_too_long_fixture_is_refused_on_its_own_part_at_the_default_cap()
    {
        // W8102 carries both the part and the cap it breached, and neither was pinned: the run
        // assertions above ask only for the code, and the fixture-shape test above reads the
        // produced bytes rather than the report. So a guard that measured a different part — this
        // package has five others, four of them XML — or one that fired against an override
        // rather than FS-12 §5's 32,767 default would leave this fixture entirely green.
        ReportWarning warning = Refusal(HostileFileFactory.StringTooLong);

        warning.Message.ShouldContain("xl/worksheets/sheet1.xml");
        warning.Message.ShouldContain(
            ResourceLimits.Defaults.MaxStringLength.ToString(CultureInfo.InvariantCulture));
    }

    [Theory]
    [MemberData(nameof(GeneratedFixtures))]
    public void A_generated_fixtures_input_is_produced_into_the_build_output(string fixture)
    {
        // The other half of Every_generated_fixture_holds_gen_json_where_a_workbook_would_be,
        // asserted where the decision is made instead of on its aftermath. That test reads the
        // fixture directory, so it only catches a producer writing into the tree once the two
        // have run in that order — xUnit promises no order within a collection, and the failure
        // would then read as flake rather than as the megabytes-in-git regression it is. This one
        // cannot be ordered wrong: it asks the producer where it put the file. Under
        // AppContext.BaseDirectory is also what makes the produced input git-ignored (bin/) and
        // removed by `dotnet clean`, which is the rest of the claim HostileInputs makes.
        string produced = Path.GetFullPath(HostileInputs.InputDirectory(fixture));

        // Case-insensitively, because that is how Windows compares the paths these came from.
        produced.ShouldStartWith(Path.GetFullPath(AppContext.BaseDirectory));
        produced.ShouldNotStartWith(Path.GetFullPath(Path.Combine(RepoPaths.Root, "spec", "fixtures")));
        File.Exists(Path.Combine(produced, HostileFileFactory.InputFileName)).ShouldBeTrue(fixture);
    }

    [Theory]
    [MemberData(nameof(Expectations))]
    public void A_generated_fixtures_gen_json_says_what_the_generator_does(
        string fixture,
        string code,
        int exitCode,
        ReportStatus status)
    {
        if (!HostileFileFactory.GeneratedFixtures.Contains(fixture, StringComparer.Ordinal))
        {
            return;
        }

        // gen.json stands in for bytes nobody can read, so it is the one piece of a generated
        // fixture a reviewer *does* read. Nothing in the toolchain parses it — REG004 only
        // checks that it is there — so without this it would be prose free to drift from the
        // generator it documents, on a fixture with no committed bytes to contradict it.
        GenJson gen = Gen(fixture);

        gen.Text("fixture").ShouldBe(fixture);
        gen.Text("generator").ShouldBe(typeof(HostileFileFactory).FullName);
        gen.Text("reason").ShouldNotBeNullOrWhiteSpace();

        GenJson expect = gen.Object("expect");
        expect.Text("code").ShouldBe(code);
        expect.Number("exitCode").ShouldBe(exitCode);
        expect.Text("status").ShouldBe(status.ToToken());

        // The file's size is the argument for this fixture being the generated kind at all, so
        // it is measured against the produced file rather than quoted in prose.
        gen.Number("fileBytes").ShouldBe(Produced(fixture));
    }

    [Fact]
    public void The_bomb_fixtures_gen_json_carries_the_sizes_the_generator_uses()
    {
        // The parameters half of the same argument, per fixture because each row's hostility is
        // a different number. Every key in all three files is pinned — a parameter nobody checks
        // is exactly the drift this test exists to prevent — and these are the values the
        // READMEs quote. The ratio comes from the encoding rather than a literal: 258 bytes per
        // 20 bits is what keeps these bombs clear of the W8004 guard.
        long ratio = DeflateBomb.MatchLength * 8 / DeflateBomb.BitsPerMatch;

        GenJson entry = Parameters(HostileFileFactory.EntryBomb);
        entry.Number("uncompressedBytes").ShouldBe(HostileFileFactory.EntryBombBytes);
        entry.Number("declaredUncompressedBytes").ShouldBe(HostileFileFactory.DeclaredBombBytes);
        entry.Number("compressionRatio").ShouldBe(ratio);

        // Part names are checked against the container, not against another literal: a name
        // that agreed with the test and with nothing in the file would document a part that
        // does not exist.
        PartsOf(HostileFileFactory.EntryBomb).ShouldContain(entry.Text("hostilePart"));

        GenJson total = Parameters(HostileFileFactory.TotalBomb);
        total.Number("entries").ShouldBe(HostileFileFactory.TotalBombEntries);
        total.Number("uncompressedBytesPerEntry").ShouldBe(HostileFileFactory.TotalBombEntryBytes);
        total.Number("uncompressedBytesInHostileParts")
            .ShouldBe(HostileFileFactory.TotalBombEntryBytes * HostileFileFactory.TotalBombEntries);
        total.Number("truthfulEntries").ShouldBe(HostileFileFactory.TotalBombFirstLyingEntry - 1);
        total.Number("declaredUncompressedBytesPerLyingEntry")
            .ShouldBe(HostileFileFactory.DeclaredBombBytes);
        total.Number("declaredUncompressedBytesTotal")
            .ShouldBe(HostileFileFactory.TotalBombDeclaredBytes);
        total.Number("compressionRatio").ShouldBe(ratio);

        // A range rather than one name, so both ends are pinned — the count between them is
        // `entries` above.
        string named = total.Text("hostileParts");
        IReadOnlyList<string> parts = PartsOf(HostileFileFactory.TotalBomb);
        string first = HostileFileFactory.TotalBombPartName(1);
        string last = HostileFileFactory.TotalBombPartName(HostileFileFactory.TotalBombEntries);

        named.ShouldContain(first);
        named.ShouldContain(last);
        parts.ShouldContain(first);
        parts.ShouldContain(last);

        GenJson strings = Parameters(HostileFileFactory.StringTooLong);
        string part = strings.Text("hostilePart");
        string cell = strings.Text("cell");

        strings.Number("characters").ShouldBe(HostileFileFactory.StringTooLongChars);
        PartsOf(HostileFileFactory.StringTooLong).ShouldContain(part);
        PartText(HostileFileFactory.StringTooLong, part).ShouldContain($"r=\"{cell}\"");
    }

    [Fact]
    public void The_bomb_fixtures_are_the_generated_kind_because_they_are_too_large_to_commit()
    {
        // Why these two carry gen.json instead of bytes, as an assertion rather than a README
        // sentence. SEC/string-too-long is the deliberate exception and is asserted as one: it
        // would fit in the tree, and is the generated kind because FS-12's Fixtures table marks
        // its row generated — not because of its size.
        Produced(HostileFileFactory.EntryBomb).ShouldBeGreaterThan(CommittableBytes);
        Produced(HostileFileFactory.TotalBomb).ShouldBeGreaterThan(CommittableBytes);
        Produced(HostileFileFactory.StringTooLong).ShouldBeLessThan(CommittableBytes);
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
            File.OpenRead(HostileInputs.Locate(fixture)),
            ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry(partName).ShouldNotBeNull().Open(), Encoding.UTF8);

        return reader.ReadToEnd();
    }

    // The one warning a hostile fixture's walk produces. ShouldHaveSingleItem rather than First:
    // a guard that fired twice would be a different failure, and one the abort contract forbids.
    private static ReportWarning Refusal(string fixture) =>
        GuardedRun.WalkFile(HostileInputs.Locate(fixture)).Warnings.ShouldHaveSingleItem();

    private static GenJson Parameters(string fixture) => Gen(fixture).Object("parameters");

    private static GenJson Gen(string fixture) => new(
        fixture,
        JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.Fixture(fixture), GenFile)))
            .ShouldNotBeNull(fixture));

    private static long Produced(string fixture) => new FileInfo(HostileInputs.Locate(fixture)).Length;

    private static IReadOnlyList<string> PartsOf(string fixture) =>
        PartNames(File.ReadAllBytes(HostileInputs.Locate(fixture)));

    private static int Occurrences(string text, string value) =>
        (text.Length - text.Replace(value, string.Empty, StringComparison.Ordinal).Length) / value.Length;

    /// <summary>
    /// What one entry really produces. <c>ZipArchive</c> cannot answer this for the bombs:
    /// it hands the inflater the entry's *declared uncompressed* size and stops there, so a
    /// 64 KiB declaration reads back as 64 KiB however much the payload holds — which is the
    /// forgery under test. The entry is therefore located through the central directory and its
    /// payload counted to a sink: measuring a bomb by materialising it is how a test suite becomes
    /// the denial of service it is testing for.
    /// </summary>
    /// <remarks>
    /// "Counted" rather than "inflated" since RE-719 stored every ordinary part.
    /// <see cref="ProducedBytes"/> inflates a deflated entry and takes a stored entry's length
    /// from its central record, because a stored entry's payload *is* its content. Note which
    /// field that is: <c>CompressedSize</c> — the on-disk payload length, which a reader must
    /// trust to find the next record at all — and **not** the declared uncompressed size, which is
    /// the field these fixtures forge. The blind spot worth guarding against is believing the
    /// forged one; nothing on this path does.
    /// </remarks>
    /// <param name="fixture">The fixture whose entry to measure.</param>
    /// <param name="partName">The entry name.</param>
    /// <returns>The entry's compressed and uncompressed byte counts.</returns>
    private static EntryMeasurement Measure(string fixture, string partName)
    {
        byte[] container = File.ReadAllBytes(HostileInputs.Locate(fixture));
        CentralRecord record = CentralRecords(container)
            .Single(name => string.Equals(name.Name, partName, StringComparison.Ordinal));

        return new EntryMeasurement(record.CompressedSize, ProducedBytes(container, record));
    }

    /// <summary>
    /// Produced bytes of every part of a fixture that is not one of its hostile <c>.bin</c> parts:
    /// the package's own ordinary content, which the run-wide counter charges against the same
    /// total ahead of the bombs. Counted from each payload rather than read from the declared
    /// uncompressed size, for the reason <see cref="Measure"/> gives at length — in these fixtures
    /// that field is a claim, and this number is only worth having as a measurement.
    /// </summary>
    /// <param name="fixture">The fixture to measure.</param>
    /// <returns>Total produced bytes of its non-<c>.bin</c> parts.</returns>
    private static long OrdinaryPartBytes(string fixture)
    {
        byte[] container = File.ReadAllBytes(HostileInputs.Locate(fixture));

        return CentralRecords(container)
            .Where(static record => !record.Name.EndsWith(".bin", StringComparison.Ordinal))
            .Sum(record => ProducedBytes(container, record));
    }

    // The entry's payload to a counting sink. One entry, located through its central record so
    // that nothing here consults a declared size.
    //
    // Method 0 is counted rather than inflated, and that is not a shortcut: a stored entry's
    // payload IS its content, and handing it to a DeflateStream throws "unsupported compression
    // method" rather than returning its length. Every ordinary part of every SEC fixture is stored
    // now (HostileFileFactory.BasePackage), so this branch is the common one; the two entries that
    // are still deflate are the ratio bomb's shared strings and the undecodable worksheet.
    private static long ProducedBytes(byte[] container, CentralRecord record)
    {
        if (record.Method == StoredMethod)
        {
            return record.CompressedSize;
        }

        using var stored = new MemoryStream(container, record.DataOffset, (int)record.CompressedSize, writable: false);
        using var inflater = new DeflateStream(stored, CompressionMode.Decompress);

        byte[] buffer = new byte[81_920];
        long uncompressed = 0;
        int read;
        while ((read = inflater.Read(buffer, 0, buffer.Length)) > 0)
        {
            uncompressed += read;
        }

        return uncompressed;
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
    /// The <em>compressed</em> length is compared to itself across the two headers rather than
    /// reported, because a deflate length is the one value here that legitimately shifts with the
    /// runtime (SEC/ratio-bomb's README). The CRC-32 and the uncompressed length are reported:
    /// both are properties of the part's own bytes, so neither can shift with the runtime, and
    /// together they are what makes this comparison notice a part whose *content* drifted from
    /// the generator. Nothing else would — the names, flags, method and header agreement of a
    /// package all survive a base part being rewritten, and the committed bytes are what every
    /// assertion above reads.
    /// </summary>
    private static List<EntryShape> EntryShapes(byte[] container) =>
    [
        .. CentralRecords(container).Select(record => new EntryShape(
            record.Name,
            record.GeneralPurposeFlags,
            record.Method,
            record.Crc32,
            record.UncompressedSize,

            // APPNOTE.TXT 4.3.7: the local header repeats the CRC at +14 and the two sizes at
            // +18 and +22 — the same three words the central record holds at +16, +20 and +24,
            // in the same order, which is why twelve bytes compare against twelve.
            container.AsSpan(record.LocalHeaderOffset + 14, 12)
                .SequenceEqual(container.AsSpan(record.CentralHeaderOffset + 16, 12)))),
    ];

    /// <summary>
    /// Reads the central directory the way FS-12 §3.1 step 3 requires a walker to: once, from
    /// the end-of-central-directory record, never by scanning for local headers.
    /// </summary>
    /// <param name="container">The archive bytes.</param>
    /// <returns>One record per entry, in central-directory order.</returns>
    private static List<CentralRecord> CentralRecords(byte[] container)
    {
        // APPNOTE.TXT 4.3.16: the end-of-central-directory record is last, and it is a fixed 22
        // bytes because none of these fixtures carries an archive comment.
        ReadOnlySpan<byte> bytes = container;
        ReadOnlySpan<byte> end = bytes[^22..];
        BinaryPrimitives.ReadUInt32LittleEndian(end).ShouldBe(0x0605_4B50u);

        int count = BinaryPrimitives.ReadUInt16LittleEndian(end[8..]);
        int offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(end[16..]);
        var records = new List<CentralRecord>(count);

        for (int remaining = count; remaining > 0; remaining--)
        {
            // APPNOTE.TXT 4.3.12: a 46-byte header, then the name, the extra field, the comment.
            ReadOnlySpan<byte> central = bytes[offset..];
            BinaryPrimitives.ReadUInt32LittleEndian(central).ShouldBe(0x0201_4B50u);

            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(central[28..]);
            int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(central[30..]);
            int commentLength = BinaryPrimitives.ReadUInt16LittleEndian(central[32..]);
            int localOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(central[42..]);

            ReadOnlySpan<byte> local = bytes[localOffset..];
            BinaryPrimitives.ReadUInt32LittleEndian(local).ShouldBe(0x0403_4B50u);

            // APPNOTE.TXT 4.3.7: the entry's data begins after the local header's own name and
            // extra field, whose lengths need not match the central record's.
            int dataOffset = localOffset + 30
                + BinaryPrimitives.ReadUInt16LittleEndian(local[26..])
                + BinaryPrimitives.ReadUInt16LittleEndian(local[28..]);

            records.Add(new CentralRecord(
                Encoding.UTF8.GetString(central.Slice(46, nameLength)),
                BinaryPrimitives.ReadUInt16LittleEndian(central[8..]),
                BinaryPrimitives.ReadUInt16LittleEndian(central[10..]),

                // APPNOTE.TXT 4.3.12: the CRC at +16 and the uncompressed size at +24. Neither
                // depends on the deflate implementation, so both can be compared by value.
                BinaryPrimitives.ReadUInt32LittleEndian(central[16..]),
                BinaryPrimitives.ReadUInt32LittleEndian(central[20..]),
                BinaryPrimitives.ReadUInt32LittleEndian(central[24..]),
                offset,
                localOffset,
                dataOffset));

            offset += 46 + nameLength + extraLength + commentLength;
        }

        return records;
    }

    /// <summary>One central-directory record, and where the entry it describes actually is.</summary>
    /// <param name="Name">The entry name as written.</param>
    /// <param name="GeneralPurposeFlags">The general-purpose flag word.</param>
    /// <param name="Method">The compression method.</param>
    /// <param name="Crc32">CRC-32 of the entry's uncompressed bytes.</param>
    /// <param name="CompressedSize">Stored bytes the record declares.</param>
    /// <param name="UncompressedSize">Bytes the record declares the entry inflates to.</param>
    /// <param name="CentralHeaderOffset">Offset of this record.</param>
    /// <param name="LocalHeaderOffset">Offset of the entry's local header.</param>
    /// <param name="DataOffset">Offset of the entry's stored bytes.</param>
    private readonly record struct CentralRecord(
        string Name,
        ushort GeneralPurposeFlags,
        ushort Method,
        uint Crc32,
        long CompressedSize,
        uint UncompressedSize,
        int CentralHeaderOffset,
        int LocalHeaderOffset,
        int DataOffset);

    /// <summary>
    /// One archive entry as the provenance check sees it: the raw name, the general-purpose
    /// flag word, the compression method, the part's CRC-32 and uncompressed length, and whether
    /// the local header repeats the CRC and sizes its central-directory record declares.
    /// </summary>
    private readonly record struct EntryShape(
        string Name,
        ushort GeneralPurposeFlags,
        ushort Method,
        uint Crc32,
        uint UncompressedSize,
        bool LocalHeaderRepeatsCentralRecord);

    /// <summary>
    /// One generated fixture's <c>gen.json</c>, read so that a missing key fails instead of
    /// passing. Every lookup here once went through <c>?.</c>, and C#'s null-conditional
    /// short-circuits the whole remaining chain — the <c>ShouldBe</c> included — so a file that
    /// dropped a key asserted nothing at all. On three fixtures with no committed bytes to
    /// contradict their prose, that is the one drift these tests exist to catch.
    /// </summary>
    /// <param name="Fixture">The fixture the file belongs to, so a failure names it.</param>
    /// <param name="Node">The parsed object.</param>
    private readonly record struct GenJson(string Fixture, JsonNode Node)
    {
        internal string Text(string key) => Value(key).GetValue<string>();

        internal long Number(string key) => Value(key).GetValue<long>();

        internal GenJson Object(string key) => new(Fixture, Value(key));

        private JsonNode Value(string key) => Node[key].ShouldNotBeNull($"{Fixture} → {key}");
    }

    /// <summary>
    /// What one entry declares it stores against what it really produces. The ratio is the
    /// one FS-12 §3.1 step 5 measures: produced bytes over consumed bytes.
    /// </summary>
    /// <param name="CompressedBytes">Stored bytes.</param>
    /// <param name="UncompressedBytes">Bytes the stored data inflates to.</param>
    private readonly record struct EntryMeasurement(long CompressedBytes, long UncompressedBytes)
    {
        internal long Ratio => UncompressedBytes / CompressedBytes;
    }
}
