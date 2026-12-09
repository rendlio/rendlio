using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-12's published tables versus the code that implements them, and the open-decision
/// register that tracks what is still undecided.
/// <para>
/// FS-12 is normative: its §Warning codes table is what an operator reads a report against, and
/// its open-decision register is the G1 gate's evidence that every <c>OPEN-n</c> is either
/// resolved or shipping a documented fallback, each with an owner and a state. Both are
/// Markdown, so nothing in the build stops them from drifting away from
/// <see cref="SecurityWarnings"/> — a code added to one and not the other is a code that either
/// cannot be looked up or is documented and never raised.
/// </para>
/// <para>
/// Modelled on <see cref="Fs01ProbeEvidenceTests"/>, which does the same job for FS-01. The
/// OPEN-1 and OPEN-7 resolutions of 2026-10-04 are the first FS-12 rows to be settled by
/// measurement rather than by fixture, so the register's shape is now load-bearing too.
/// </para>
/// </summary>
public sealed class Fs12OpenDecisionTests
{
    private const string Fs12 = "docs/FS/FS-12-security-hostile-files.md";
    private const string DecisionRecord = "docs/internal/design-notes/c48d2f0c.md";
    private const string ProbeReadme = "tools/fs12-probe/README.md";
    private const string FixtureReadme = "spec/fixtures/SEC/undecodable-deflate/README.md";

    /// <summary>Stands for <see cref="HostileFileFactory.BuildBenign"/> rather than a fixture id.</summary>
    private const string GeneratedBenign = "(generated benign)";

    /// <summary>
    /// A row of the §Warning codes table: <c>| code | severity | "template" | when | exit |</c>.
    /// The template is quoted in the document, which is what makes it separable from the prose
    /// in the two cells after it.
    /// </summary>
    private static readonly Regex WarningRow = new(
        @"^\|\s*(?<code>W[0-9]{4})\s*\|\s*(?<severity>[a-z/]+)\s*\|\s*""(?<template>[^""]*)""\s*\|(?<when>[^|]*)\|(?<exit>[^|]*)\|",
        RegexOptions.Multiline);

    /// <summary>
    /// A row of the Open-decisions register:
    /// <c>| OPEN-n | state | owner | decision | discovery task |</c>.
    /// </summary>
    private static readonly Regex OpenRow = new(
        @"^\|\s*(?<id>OPEN-(?<number>[0-9]+))\s*\|(?<state>[^|]*)\|(?<owner>[^|]*)\|(?<decision>[^|]*)\|(?<task>[^|]*)\|",
        RegexOptions.Multiline);

    /// <summary>A <c>{name}</c> placeholder as the FS writes it, against the code's <c>{0}</c>.</summary>
    private static readonly Regex NamedPlaceholder = new(
        @"\{[A-Za-z][A-Za-z0-9]*\}",
        RegexOptions.None);

    /// <summary>Any repo-relative path the decision record and its documents cite.</summary>
    private static readonly Regex Citation = new(
        @"(?:spec|docs|tools|tests|src|\.github)/[A-Za-z0-9._*/-]+",
        RegexOptions.None);

    /// <summary>
    /// The <c>docs/internal/</c> directories the published tree carries, so a citation into one of
    /// them names a file every checkout of this repository has.
    /// </summary>
    private static readonly string[] PublishedInternalDirectories =
        ["corpus-intake", "discovery", "fidelity", "design-notes", "oracle-probes", "zoo-sweep"];

    /// <summary>
    /// The <c>docs/internal/</c> directories publication drops: the per-round ledgers each front
    /// writes as it goes. A citation into one of them resolves on a working checkout and on none of
    /// the checkouts CI runs, so its existence is not assertable — see
    /// <see cref="Every_repo_path_the_FS12_decision_record_cites_exists"/>.
    /// </summary>
    private static readonly string[] UnpublishedLedgerDirectories =
        ["rebase-findings", "rebase-notes", "review-findings", "test-results", "check-findings"];

    /// <summary>
    /// The three states the register's own legend declares. The legend is main's: `open`
    /// (nobody has started), `measured` (evidence exists, decision pending), `resolved`
    /// (encoded in this module) — and a resolved state may carry the date it was closed.
    /// </summary>
    private static readonly string[] DeclaredStates = ["resolved", "measured", "open"];

    /// <summary>The two rows this WI settled.</summary>
    private static readonly string[] ResolvedHere = ["OPEN-1", "OPEN-7"];

    // ---- the warning table ----

    [Fact]
    public void Every_code_the_engine_can_raise_has_a_row_in_the_FS12_table_and_the_reverse()
    {
        // The two directions fail differently and both matter. A code in the engine and not in
        // the FS is a report entry no operator can look up; a code in the FS and not in the
        // engine is documented behaviour that never happens. W8014 (OPEN-7) had to be added to
        // both, and this is what makes the next such addition fail loudly if it is added to one.
        string[] shipped = [.. ShippedCodes().Order(StringComparer.Ordinal)];
        string[] published =
        [
            .. WarningRow.Matches(Doc(Fs12))
                .Select(static row => row.Groups["code"].Value)
                .Order(StringComparer.Ordinal),
        ];

        published.Distinct(StringComparer.Ordinal).Count().ShouldBe(published.Length);
        shipped.ShouldBe(published);
        shipped.ShouldContain(SecurityWarnings.UndecodableEntryData);
    }

    [Fact]
    public void Every_shipped_code_has_a_template_and_stays_in_the_range_FS00_gave_FS12()
    {
        // FS-00 §8 partitions the W-code space between modules; SecurityWarnings.Messages is
        // combined with FS-01's at run time and Combine throws on a collision, so a code that
        // wandered out of FS-12's range would take the whole report table down with it.
        foreach (string code in ShippedCodes())
        {
            SecurityWarnings.Messages.Contains(code).ShouldBeTrue(code);

            int number = int.Parse(code[1..], CultureInfo.InvariantCulture);
            bool owned = number is (>= 8001 and <= 8099) or (>= 8101 and <= 8199);
            owned.ShouldBeTrue(code);
        }
    }

    [Fact]
    public void The_FS12_table_publishes_the_message_template_the_engine_actually_formats()
    {
        // The published template is the operator-facing contract, and it is the whole substance
        // of OPEN-7: W8008's row ends "(encryption, multi-disk, or compression method)", which is
        // why the damaged case could not keep sharing it. Comparing wording — not just the code —
        // is what stops one of them being reworded without the other.
        //
        // The FS names its placeholders ({part}, {max}); the code numbers them ({0}, {1}). The
        // comparison formats the real template with a sentinel per position, so a template that
        // gained or lost a placeholder fails here rather than at run time with a FormatException.
        foreach (Match row in WarningRow.Matches(Doc(Fs12)))
        {
            string code = row.Groups["code"].Value;
            int count = 0;
            string expected = NamedPlaceholder.Replace(
                row.Groups["template"].Value,
                _ => Sentinel(count++));

            object?[] sentinels = [.. Enumerable.Range(0, count).Select(Sentinel)];

            Should.NotThrow(() => SecurityWarnings.Messages.Format(code, sentinels), code)
                .ShouldBe(expected, code);
        }
    }

    [Fact]
    public void The_exit_code_the_FS12_table_publishes_for_the_OPEN_7_split_is_the_one_it_produces()
    {
        // Both halves of the split are exit 3, and that is a claim the document makes in a column
        // the engine never reads. Taking the number from the Markdown and the behaviour from the
        // shipped walk is the only way the two can be shown to agree.
        Dictionary<string, string> exits = PublishedExitCodes();

        GuardedRunResult damaged = GuardedRun.Walk(ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with
            {
                RawPayload = HostileFileFactory.UndecodableDeflatePayload.ToArray(),
            }));
        GuardedRunResult unsupported = GuardedRun.Walk(ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with { ForgedCentralMethod = 12 }));

        damaged.WarningCode.ShouldBe(SecurityWarnings.UndecodableEntryData);
        unsupported.WarningCode.ShouldBe(SecurityWarnings.UnsupportedZipFeature);

        damaged.ExitCode.ShouldBe(Exit(exits, SecurityWarnings.UndecodableEntryData));
        unsupported.ExitCode.ShouldBe(Exit(exits, SecurityWarnings.UnsupportedZipFeature));
    }

    [Fact]
    public void W8014_promises_no_outcome_the_walk_does_not_actually_produce()
    {
        // W8014's template is the operator's whole remedy, and OPEN-7 wrote it to name two
        // conditions: "damaged or truncated". The damaged one is pinned by the tests above and by
        // the fixture. The truncated one has to be measured, because a truncated deflate payload
        // does not fail the way an undecodable one does: the decoder reaches the end of its input
        // and reports end-of-stream, so §3.1 step 5 sees a clean, short read and raises nothing.
        //
        // Measured below on a payload built by hand rather than by a compressor: one RFC 1951
        // §3.2.4 stored block with BFINAL clear and nothing after it, so the bytes are the same
        // on every runtime and the truncation point cannot land on an accidentally-invalid bit
        // pattern. The declared size is four times what the block carries.
        byte[] declared = new byte[4096];
        Array.Fill(declared, (byte)'a');

        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/media/image1.png", "unused") with
            {
                Content = declared,
                RawPayload = NonFinalStoredBlock(declared[..1024]),
            });

        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(new MemoryStream(container, writable: false), governor);

        string? raised = null;
        long produced = -1;
        try
        {
            using MemoryStream bytes = package.OpenPart(package.Parts[0]);
            produced = bytes.Length;
        }
        catch (ContainerGuardException fault)
        {
            raised = fault.Fault.Code;
        }

        // What the walk does today, recorded rather than asserted as desirable: the part comes
        // back three quarters short, with no fault and so no report entry naming it. §3.1 step 6
        // compared the two headers' size fields to each other and agreed; nothing compares either
        // of them to the bytes that were produced.
        if (raised is null)
        {
            produced.ShouldBe(1024, "measured behaviour changed — re-read the reasoning below");
        }

        // The claim under test. A template naming a condition the walk cannot reach is a promise
        // to an operator that nothing keeps, which is the same defect as a code published in the
        // FS and never raised — one level further down, inside the message.
        //
        // Either remedy satisfies this. Drop the word from FS-12 §Warning codes and from
        // SecurityWarnings.Messages alike, and W8014 covers exactly the undecodable case its
        // fixture pins. Or compare the produced byte count against the size the central directory
        // declares — a number Inflate already holds, at no cost, and strictly cheaper than the
        // CRC-32 pass OPEN-14 is still deciding — and raise W8014 when they differ, at which
        // point the word is true and the silent short read stops being silent.
        string template = SecurityWarnings.Messages.Format(
            SecurityWarnings.UndecodableEntryData,
            ["xl/media/image1.png"]);

        if (template.Contains("truncated", StringComparison.OrdinalIgnoreCase))
        {
            raised.ShouldBe(
                SecurityWarnings.UndecodableEntryData,
                $"W8014's message promises 'truncated' but a truncated payload produced no code "
                    + $"at all: OpenPart returned {produced} bytes where both headers declared "
                    + $"{declared.Length}. Either the template must stop naming that condition "
                    + $"(FS-12 §Warning codes and SecurityWarnings both) or §3.1 step 5 must "
                    + $"compare the produced count to the declared size and raise W8014.");
        }
    }

    /// <summary>
    /// The generated known-good the whole SEC suite walks against, plus the two committed inputs
    /// that walk clean: one PARSE workbook, and the one SEC fixture whose hostility is in an
    /// OPTION rather than in its container.
    /// </summary>
    public static TheoryData<string> SoundContainers => new()
    {
        GeneratedBenign,
        "PARSE/report-locations-truncate",
        HostileFileFactory.SandboxOptions,
    };

    [Theory]
    [MemberData(nameof(SoundContainers))]
    public void A_sound_package_delivers_every_part_at_the_length_its_central_record_declares(string fixture)
    {
        // The control for the check the test above recommends: if a produced-versus-declared
        // comparison is to be raisable at all, it has to hold for every legitimate part first.
        // It does — Stored and Deflate alike, on the generated package and on committed workbooks
        // — so the recommendation cannot be dismissed as a false positive waiting to happen.
        byte[] container = fixture == GeneratedBenign
            ? HostileFileFactory.BuildBenign()
            : File.ReadAllBytes(RepoPaths.FixtureInput(fixture));

        using var stream = new MemoryStream(container, writable: false);
        List<ZipEntryRecord> records = ZipCentralDirectory.Read(stream, ResourceLimits.Defaults);

        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(new MemoryStream(container, writable: false), governor);

        package.Parts.Count.ShouldBe(records.Count);
        foreach (OpcPart part in package.Parts)
        {
            ZipEntryRecord record = records.Single(entry => Name(entry) == part.Name);
            using MemoryStream bytes = package.OpenPart(part);

            bytes.Length.ShouldBe(record.UncompressedSize, part.Name);
        }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void W8014_reads_the_same_under_a_foreign_culture(string culture)
    {
        // FS-09 §6: a warning that reads differently on a German or Turkish host is not a
        // machine-readable report. New templates are where this regresses, and W8014 is the new
        // one — tr-TR's dotless-i casing rule is the case that catches a stray ToLower/ToUpper.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            string invariant = SecurityWarnings.Messages.Format(
                SecurityWarnings.UndecodableEntryData,
                ["xl/worksheets/sheet1.xml"]);

            CultureInfo.CurrentCulture = new CultureInfo(culture);
            SecurityWarnings.Messages
                .Format(SecurityWarnings.UndecodableEntryData, ["xl/worksheets/sheet1.xml"])
                .ShouldBe(invariant);

            invariant.ShouldContain("xl/worksheets/sheet1.xml");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    // ---- the open-decision register ----

    [Fact]
    public void Every_open_decision_names_an_owner_and_a_state_the_legend_declares()
    {
        // This is the G1 gate's evidence, in the only place it exists. A row with a blank owner
        // is a decision nobody is answerable for, and a state outside the legend is a word the
        // gate cannot read — both of which the register looked exactly like before this WI.
        string document = Doc(Fs12);
        MatchCollection rows = OpenRow.Matches(document);

        foreach (string state in DeclaredStates)
        {
            document.ShouldContain("`" + state + "`", Case.Sensitive, "legend omits " + state);
        }

        rows.Count.ShouldBeGreaterThanOrEqualTo(9);
        foreach ((Match row, int index) in rows.Select(static (row, index) => (row, index)))
        {
            string id = row.Groups["id"].Value;

            // Contiguous and in order: a gap is a row that was deleted rather than resolved.
            int.Parse(row.Groups["number"].Value, CultureInfo.InvariantCulture).ShouldBe(index + 1, id);

            string owner = row.Groups["owner"].Value.Trim();
            owner.ShouldNotBeNullOrWhiteSpace(id);

            // "—" is legitimate here, and that is main's ruling rather than this WI's: the
            // legend defines it as "has not been assigned one yet". Four rows carry it, so
            // the G1 property "every OPEN-n has an owner" is NOT yet true repo-wide — that
            // gap belongs to whoever owns those rows, not to this test. What this WI is
            // answerable for is pinned strictly below, on the two rows it resolved.
            if (ResolvedHere.Contains(id, StringComparer.Ordinal))
            {
                owner.ShouldNotBe("—", id);
            }

            // Emphasis is not part of the state word, and the register is not consistent about
            // it — OPEN-2 reads "**resolved**" where OPEN-4 reads "resolved 2026-10-03". The
            // legend legislates the word, so match the word and let either spelling through.
            string state = row.Groups["state"].Value.Trim();
            string stateWord = state.Trim('*').Trim();
            DeclaredStates
                .Any(candidate => stateWord.StartsWith(candidate, StringComparison.Ordinal))
                .ShouldBeTrue($"{id} state '{state}' is not one of the legend's three");
        }
    }

    [Fact]
    public void OPEN_1_and_OPEN_7_are_recorded_as_resolved_against_a_re_runnable_measurement()
    {
        // The WI that closed them requires each to carry a recorded measurement and a resolution.
        // The measurement lives in one document and the tool that produced it in another; a row
        // marked resolved whose evidence is not reachable is the failure mode this guards.
        Dictionary<string, Match> rows = OpenRows();

        foreach (string id in ResolvedHere)
        {
            rows.ShouldContainKey(id);

            // The legend lets a resolved state carry its closing date, and both of these do.
            string state = rows[id].Groups["state"].Value.Trim();
            state.ShouldStartWith("resolved", Case.Sensitive, id);
            state.ShouldContain("2026-10-04", Case.Sensitive, id);

            // A resolved row keeps its discovery task, so the closure narrative lives there.
            rows[id].Groups["task"].Value.ShouldContain("Closed:", Case.Sensitive, id);
        }

        // OPEN-13 and OPEN-14 were opened by the same measurement; they are the reason the two
        // resolutions are honest about what they did not settle. They were authored as OPEN-8 and
        // OPEN-9 and have been renumbered three times on rebase — RE-53 published its own OPEN-8
        // first, then RE-52 its own OPEN-9, then RE-88's rename-retry row and RE-60's
        // cancellation-backstop row took 10 and 11 — because an append-only register settles a
        // collision in favour of the number already merged.
        //
        // Asserted by CONTENT, not by presence. Containment is not renumber-safe here and this
        // pair proved it: after the union of two WIs' rows both keys still existed, so a
        // ShouldContainKey pair stayed green while pinning RE-53's sandbox row instead of the
        // compaction row it was written for. Naming what each row must be ABOUT survives the next
        // collision; naming only its number does not.
        rows.ShouldContainKey("OPEN-13");
        rows["OPEN-13"].Groups["decision"].Value.ShouldContain("compacting", Case.Sensitive);

        rows.ShouldContainKey("OPEN-14");
        rows["OPEN-14"].Groups["decision"].Value.ShouldContain("CRC-32", Case.Sensitive);
    }

    [Fact]
    public void Every_value_the_register_quotes_from_the_code_still_matches_the_code()
    {
        // The register's cells go stale silently when a neighbouring front merges: three times on
        // this branch already — a renumber, a fuzz harness landing mid-rebase, and then RE-55
        // closing OPEN-2 out from under this very assertion. A cell that quotes a number from the
        // code is the case a test can actually hold, so it holds it here. OPEN-2 is still the live
        // one: RE-55 resolved it by confirming the floor and re-tuning the cap, so its cell now
        // quotes BOTH constants and the day either changes is the day the row must be rewritten
        // rather than quietly contradicted.
        Match open2 = OpenRows()["OPEN-2"];
        string closure = open2.Groups["task"].Value;
        long floorMib = ResourceLimits.CompressionRatioFloorBytes / (1024 * 1024);

        // Both are bound to their context, because the cell also quotes the values they
        // REPLACED — "cap re-tuned 200:1 -> 1000:1". A bare ShouldContain("200:1") would stay
        // green if the constant regressed to the old cap, which is the one thing this must catch.
        closure.ShouldContain(
            $"at {floorMib.ToString(CultureInfo.InvariantCulture)} MiB",
            Case.Sensitive,
            "OPEN-2's closure quotes the compression-ratio floor; it no longer matches the constant.");
        closure.ShouldContain(
            $"→ {ResourceLimits.Defaults.MaxCompressionRatio.ToString(CultureInfo.InvariantCulture)}:1",
            Case.Sensitive,
            "OPEN-2's closure quotes the re-tuned ratio cap; it no longer matches the constant.");
    }

    [Fact]
    public void Every_repo_path_the_FS12_decision_record_cites_exists()
    {
        // FS-12 §7 and §3.1 now justify normative rules by pointing at a decision record and the
        // probe that produced it. A rename that misses one leaves a normative rule citing nothing.
        //
        // Excluded: paths carrying a glob or an ellipsis (`spec/fixtures/**`, `tests/.../X.cs`),
        // which are prose rather than references; `spec/fuzz-corpus/`, which FS-12 §12 cites
        // precisely because it does not exist yet (the fuzz crash set OPEN-7 wanted and did not
        // get) — the same carve-out Fs01ProbeEvidenceTests makes for the absent corpus; and the
        // UnpublishedLedgerDirectories, which the published tree carries neither as directories
        // nor as files, so their existence can never be asserted on the checkout CI actually runs.
        //
        // That last one is not hypothetical. Five ledger citations in the decision record turned
        // this test red on the published main — one failure, five items, every local run green,
        // because locally those files are all there. The citations were reworded; the carve-out is
        // what keeps the next such citation from doing it again.
        string[] sources = [Fs12, DecisionRecord, ProbeReadme, FixtureReadme];
        var missing = new List<string>();

        foreach (string source in sources)
        {
            foreach (Match match in Citation.Matches(Doc(source)))
            {
                string cited = CitedPath(match.Value);
                if (cited.Contains('*', StringComparison.Ordinal)
                    || cited.Contains("...", StringComparison.Ordinal)
                    || cited.StartsWith("spec/fuzz-corpus", StringComparison.Ordinal)
                    || IsUnpublishedLedger(cited))
                {
                    continue;
                }

                string absolute = RepoFile(cited);
                if (!File.Exists(absolute) && !Directory.Exists(absolute))
                {
                    missing.Add($"{source} cites {cited}");
                }
            }
        }

        missing.ShouldBeEmpty();
    }

    [Fact]
    public void Every_internal_docs_directory_is_declared_published_or_unpublished()
    {
        // The two lists the carve-out above reads are hand-kept, and a hand-kept list that nothing
        // compares against the tree it describes is a list that drifts. Add a sixth per-round
        // ledger, cite it from a published document, and the walk goes red on the published
        // checkout and nowhere else — the failure the carve-out exists to prevent, back again
        // because the carve-out never heard about the new directory.
        //
        // So classify what is actually on disk. A published checkout carries fewer of these
        // directories, not different ones, so this holds there too: it only ever reports a name
        // neither list knows, and the fix is one entry in whichever list is true of it.
        string internalDocs = RepoFile("docs/internal");
        Directory.Exists(internalDocs).ShouldBeTrue(
            $"{DecisionRecord} is read from that tree, so every checkout this suite runs on has it");

        string[] unclassified = Directory.EnumerateDirectories(internalDocs)
            .Select(static directory => Path.GetFileName(directory))
            .Where(static name =>
                !PublishedInternalDirectories.Contains(name, StringComparer.Ordinal)
                && !UnpublishedLedgerDirectories.Contains(name, StringComparer.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();

        unclassified.ShouldBeEmpty(
            "a new docs/internal directory belongs in PublishedInternalDirectories, whose citations"
            + " this suite asserts exist, or in UnpublishedLedgerDirectories, whose citations it"
            + " cannot");
    }

    [Fact]
    public void The_ledger_carve_out_covers_the_directory_form_and_not_a_longer_name()
    {
        // The walk classifies what CitedPath hands it, and CitedPath trims a trailing slash — so a
        // document naming a whole ledger rather than a file in one arrives here without it.
        // Reading only the slashed form let that citation fall past the carve-out to the existence
        // check: green on a working checkout, red on the published one, which is precisely the
        // shape of failure the carve-out exists to remove.
        //
        // The paths are built from the list rather than spelled out, so a sweep for ledger paths in
        // published files keeps finding citations and never has to step over the pin testing them.
        UnpublishedLedgerDirectories.ShouldNotBeEmpty();

        foreach (string ledger in UnpublishedLedgerDirectories)
        {
            IsUnpublishedLedger(CitedPath($"docs/internal/{ledger}/")).ShouldBeTrue(
                $"{ledger} named as a directory, which is how prose spells one");
            IsUnpublishedLedger(CitedPath($"docs/internal/{ledger}/wi-00000000.md")).ShouldBeTrue(
                $"a file in {ledger}, the form that turned the published build red");

            // And the boundary stays where it was: a name that merely starts with a ledger's is a
            // different directory, so its citations are still asserted until a list classifies it.
            IsUnpublishedLedger(CitedPath($"docs/internal/{ledger}-archive/wi-00000000.md"))
                .ShouldBeFalse($"{ledger}-archive would be another directory, not this ledger");
        }

        IsUnpublishedLedger(CitedPath(DecisionRecord)).ShouldBeFalse(
            "the decision record is published, so the walk goes on asserting it exists");
    }

    // ---- the fixture behind the resolution ----

    [Fact]
    public void The_undecodable_deflate_fixture_really_does_reach_the_inflater()
    {
        // The fixture's README says the agreement between its two headers is load-bearing: forge
        // either and the walk stops one step earlier at W8007, the inflater is never reached, and
        // the fixture passes while testing nothing. SecFixtureTests compares part names only, so
        // without this the committed bytes could stop failing for the documented reason and every
        // assertion about them would still be green.
        byte[] committed = File.ReadAllBytes(RepoPaths.FixtureInput(HostileFileFactory.UndecodableDeflate));
        using var stream = new MemoryStream(committed, writable: false);

        List<ZipEntryRecord> entries = ZipCentralDirectory.Read(stream, ResourceLimits.Defaults);
        ZipEntryRecord sheet = entries
            .Single(static entry => Name(entry) == "xl/worksheets/sheet1.xml");

        sheet.CompressionMethod.ShouldBe(ZipCentralDirectory.MethodDeflate);

        // Step 6 passes — so the walk arrives at step 5 with a supported method and consistent
        // headers, which is the only state in which W8014 is reachable at all.
        long data = Should.NotThrow(() => ZipCentralDirectory.VerifyLocalHeaderAndFindData(
            stream,
            sheet,
            "xl/worksheets/sheet1.xml"));

        // RFC 1951 §3.2.3 reserves BTYPE = 3, which is what the first 0xFF byte encodes. This is
        // why the fixture does not depend on how the day's System.IO.Compression chooses to fail.
        byte[] payload = new byte[sheet.CompressedSize];
        stream.Position = data;
        stream.ReadExactly(payload);
        payload.ShouldBe(HostileFileFactory.UndecodableDeflatePayload.ToArray());
        ((payload[0] >> 1) & 0b11).ShouldBe(3);
    }

    [Fact]
    public void The_report_an_operator_reads_for_a_damaged_container_says_damaged()
    {
        // The artifact this WI actually changes is the compat report: FS-12 §10.4 requires it to
        // survive the rejection and name the cause, and OPEN-7 was about what that name says. The
        // assertions above work on objects; this one works on the serialised JSON, because that
        // is the only form an operator or a machine consumer ever sees.
        string json = CompatibilityReportSerializer.ToJson(
            GuardedRun.WalkFile(RepoPaths.FixtureInput(HostileFileFactory.UndecodableDeflate)).Report);

        json.ShouldContain("\"code\": \"W8014\"");
        json.ShouldContain("\"status\": \"invalid-input\"");
        json.ShouldContain("\"exitCode\": 3");
        json.ShouldContain("\"severity\": \"error\"");

        // The remedy has to be legible from the message alone: name the damaged part, say what is
        // wrong with it, and — the reason the code was split off W8008 — do not blame encryption,
        // multi-disk or an unsupported compression method for a file that is merely broken.
        json.ShouldContain("xl/worksheets/sheet1.xml");
        json.ShouldContain("does not hold a decodable deflate stream");
        json.ShouldNotContain("Unsupported ZIP feature");
        json.ShouldNotContain("encryption");
    }

    [Fact]
    public void The_report_reads_the_same_for_the_truncated_half_of_W8014()
    {
        // The sibling of the test above, for W8014's other condition. It is not redundant: the
        // fault object is the same, but the walk arrives at it from the opposite side of the try
        // — step 5's length comparison rather than the catch — and it arrives *after* bytes were
        // already written to the output stream and counted into the run's uncompressed total. So
        // this is the one path where the report is assembled from a part-way-through failure, and
        // FS-12 §10.4 requires the report to survive it and name the cause either way.
        byte[] declared = new byte[4096];
        Array.Fill(declared, (byte)'a');

        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", "unused") with
            {
                Content = declared,
                RawPayload = NonFinalStoredBlock(declared[..1024]),
            });

        string json = CompatibilityReportSerializer.ToJson(GuardedRun.Walk(container).Report);

        json.ShouldContain("\"code\": \"W8014\"");
        json.ShouldContain("\"status\": \"invalid-input\"");
        json.ShouldContain("\"exitCode\": 3");
        json.ShouldContain("\"severity\": \"error\"");
        json.ShouldContain("xl/worksheets/sheet1.xml");
        json.ShouldContain("does not hold a decodable deflate stream");
        json.ShouldNotContain("Unsupported ZIP feature");
    }

    // ---- helpers ----

    /// <summary>
    /// One RFC 1951 §3.2.4 stored block carrying <paramref name="data"/>, with BFINAL clear and
    /// nothing after it: a decoder emits the block, then reaches the end of its input while
    /// looking for the next block header. Written by hand rather than by a compressor so the
    /// bytes are identical on every runtime.
    /// </summary>
    /// <param name="data">The literal bytes the block carries.</param>
    /// <returns>The block's bytes.</returns>
    private static byte[] NonFinalStoredBlock(byte[] data)
    {
        byte[] payload = new byte[5 + data.Length];
        payload[0] = 0x00;
        payload[1] = (byte)(data.Length & 0xFF);
        payload[2] = (byte)((data.Length >> 8) & 0xFF);
        payload[3] = (byte)(~data.Length & 0xFF);
        payload[4] = (byte)((~data.Length >> 8) & 0xFF);
        data.CopyTo(payload, 5);
        return payload;
    }

    private static string Sentinel(int index) =>
        "<<" + index.ToString(CultureInfo.InvariantCulture) + ">>";

    private static string Name(ZipEntryRecord entry) =>
        System.Text.Encoding.UTF8.GetString(entry.RawName);

    private static IReadOnlyList<string> ShippedCodes() =>
    [
        .. typeof(SecurityWarnings)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static field => field is { IsLiteral: true, IsInitOnly: false }
                && field.FieldType == typeof(string))
            .Select(static field => (string)field.GetRawConstantValue()!)
            .Where(static value => WarningMessageTable.CodePattern().IsMatch(value)),
    ];

    private static Dictionary<string, string> PublishedExitCodes() =>
        WarningRow.Matches(Doc(Fs12)).ToDictionary(
            static row => row.Groups["code"].Value,
            static row => row.Groups["exit"].Value.Trim(),
            StringComparer.Ordinal);

    private static int Exit(Dictionary<string, string> exits, string code)
    {
        exits.ShouldContainKey(code);
        return int.Parse(exits[code], CultureInfo.InvariantCulture);
    }

    private static Dictionary<string, Match> OpenRows() =>
        OpenRow.Matches(Doc(Fs12)).ToDictionary(
            static row => row.Groups["id"].Value,
            static row => row,
            StringComparer.Ordinal);

    /// <summary>The repo-relative path a <see cref="Citation"/> match names.</summary>
    /// <param name="matched">One match, with whatever punctuation ended the phrase around it.</param>
    /// <returns>The path, trailing sentence punctuation and directory slash removed.</returns>
    private static string CitedPath(string matched) => matched.TrimEnd('.', ',', ';', ':', ')', '/');

    /// <summary>Whether a cited path names one of the per-round ledger trees, or anything in one.</summary>
    /// <param name="cited">A repo-relative path as <see cref="CitedPath"/> leaves it.</param>
    /// <returns><see langword="true"/> when the published tree does not carry it.</returns>
    private static bool IsUnpublishedLedger(string cited) =>
        Array.Exists(
            UnpublishedLedgerDirectories,
            ledger =>
            {
                // Both forms a document writes: the ledger itself, which reaches here with its
                // trailing slash trimmed off, and a file under it. A bare StartsWith on the
                // unslashed root would also swallow a future `review-findings-archive/`, which is
                // a different directory and stays assertable until a list classifies it.
                string root = $"docs/internal/{ledger}";
                return cited.Equals(root, StringComparison.Ordinal)
                    || cited.StartsWith($"{root}/", StringComparison.Ordinal);
            });

    private static string RepoFile(string relative) =>
        Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar));

    private static string Doc(string relative) => File.ReadAllText(RepoFile(relative));
}
