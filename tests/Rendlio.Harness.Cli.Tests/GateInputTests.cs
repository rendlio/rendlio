using System.Text.Json;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The three committed documents FS-13 §4 gates on — <c>spec/corpus-baseline.json</c>,
/// <c>spec/corpus-waivers.yaml</c> and <c>spec/merge-freeze.json</c> — held against their own
/// readers and against the state the repository is actually in.
/// </summary>
/// <remarks>
/// <para><strong>The committed rows are asserted first, and they are the ones that matter.</strong>
/// A reader with a suite of synthetic inputs proves the reader; it does not prove the files a run
/// will read at 02:30, which are these. Each of the three is loaded through the exact call the verb
/// makes, from the real repo root.</para>
/// <para><strong>The baseline was empty until 2026-12-04 and is not any more.</strong> It stayed
/// empty because no corpus file had ever been scored — until RE-1144 because RUBRIC §12 was
/// unsigned, then because no oracle build was pinned, and after both were cleared on 2026-11-27
/// because there was no oracle to score against: the mirror had never been through the rig. RE-1155
/// exported it and scored it, and the rows below now assert the **population** rather than the
/// absence. That is the deliberate diff the old wording asked for, arriving.</para>
/// <para><strong>The waiver file and the freeze marker are still empty, and still for their own
/// reasons</strong> — a waiver today would be two maintainers' signatures for a regression nobody
/// has seen, and the marker is what a nightly sets. A first population is not a regression.</para>
/// <para><strong>`ms-fonts` remains unscorable</strong>, so every row here is `ofl-only` and there is
/// no second column: the profile's lock records no font, `harness score` stops at `FNT003` without
/// opening a workbook, and registering it needs `Aptos` on the rig (FS-13 §2.5,
/// <c>spec/font-profiles/ms-fonts/README.md</c>).</para>
/// </remarks>
public sealed class GateInputTests
{
    private static readonly string[] Profiles = ["ms-fonts", "ofl-only"];

    [Fact]
    public void The_committed_baseline_reads_and_holds_the_first_score()
    {
        BandBaseline.Result loaded = BandBaseline.Load(TestCorpus.RepoRoot);

        loaded.Findings.ShouldBeEmpty();
        BandBaselineDocument document = loaded.Document.ShouldNotBeNull();
        document.SchemaVersion.ShouldBe(BandBaseline.SupportedVersion);

        // The population rather than a count: a number here would be a second place to edit every
        // time the corpus grows, and what the rows have to satisfy is not "how many" but "which
        // kind". The count that IS pinned is the one nothing else can state — that the file is not
        // empty, which is what distinguishes a scored corpus from the state this file was in until
        // 2026-12-04.
        document.Entries.ShouldNotBeEmpty(
            "the public mirror was exported and scored on 2026-12-04 (RE-1155), so an empty baseline "
                + "now means the rows were lost rather than never taken. FS-13 §4.2 rule 2 gates on "
                + "them; with none, every file is new on every run and no regression is detectable.");

        document.Entries
            .Select(entry => entry.FileId)
            .ShouldAllBe(id => id.StartsWith("PUB-", StringComparison.Ordinal),
                "this file is committed, so a CNF- row would be the per-file record FS-13 §1.6 "
                    + "forbids and `BandBaseline` refuses one (FS-13 OPEN-34). The store's entries "
                    + "are scored and still ungated, which is OPEN-34's gap and not a defect here.");

        document.Entries
            .Select(entry => entry.Profile)
            .Distinct(StringComparer.Ordinal)
            .ShouldBe(
                ["ofl-only"],
                "`ms-fonts` is unregistered, so `harness score` refuses every file under it "
                    + "(FS-13 §2.5) and there is no second column to record");

        document.Entries
            .Select(entry => entry.RubricVersion)
            .Distinct(StringComparer.Ordinal)
            .ShouldBe(
                ["1.0.0"],
                "FS-13 §4.2 rule 2 keys the comparison on the rubric version, so rows from two "
                    + "rubrics in one file are two answers to two questions");

        document.Entries
            .Select(entry => (entry.FileId, entry.Profile))
            .Distinct()
            .Count()
            .ShouldBe(document.Entries.Count, "one row per (fileId, profile)");
    }

    [Fact]
    public void The_committed_waivers_read_and_are_empty()
    {
        RegressionWaivers.Result loaded = RegressionWaivers.Load(TestCorpus.RepoRoot, Profiles);

        loaded.Findings.ShouldBeEmpty();
        loaded.Waivers.ShouldNotBeNull().ShouldBeEmpty(
            "a waiver today would be two maintainers' signatures for a regression nobody has seen");
    }

    [Fact]
    public void The_committed_freeze_marker_reads_and_is_off()
    {
        MergeFreeze.Result loaded = MergeFreeze.Load(TestCorpus.RepoRoot);

        loaded.Findings.ShouldBeEmpty();
        MergeFreezeDocument marker = loaded.Document.ShouldNotBeNull();
        marker.Frozen.ShouldBeFalse();
        marker.Files.ShouldBeEmpty();
        marker.ConfidentialFiles.ShouldBe(0);
    }

    [Fact]
    public void The_committed_files_are_byte_identical_to_what_their_own_writers_render()
    {
        // The nightly rewrites both of these, so a committed file the writer would not produce is a
        // diff on the first armed run that nobody asked for — indentation, key order, trailing
        // newline. Rendered and compared rather than eyeballed, which is the same rule
        // `tools/gen-features check` applies to the generated registry.
        //
        // The baseline is round-tripped through its own reader rather than compared against a
        // literal. It held `entries: []` until 2026-12-04 and a rendered empty document was the
        // whole assertion; it holds a real population now, and re-rendering a 347-row document from
        // a literal would be this file carrying a second copy of the corpus. Reading it back and
        // rendering what was read tests the same property — that the committed bytes are the bytes
        // `Render` produces — and keeps testing it as rows come and go. The read itself is asserted
        // by `The_committed_baseline_reads_and_holds_the_first_score`, so a file that will not parse
        // reddens there and not only here.
        BandBaseline.Result baseline = BandBaseline.Load(TestCorpus.RepoRoot);
        Committed(BandBaseline.RelativePath).ShouldBe(
            BandBaseline.Render(baseline.Document.ShouldNotBeNull()));

        Committed(MergeFreeze.RelativePath).ShouldBe(MergeFreeze.Render(MergeFreeze.Clear));
    }

    [Fact]
    public void The_baseline_round_trips_through_its_own_reader()
    {
        BandBaselineEntry[] rows =
        [
            new("PUB-0002", "ofl-only", "1.0.0", 'D', 2),
            new("PUB-0001", "ms-fonts", "1.0.0", 'A', 0),
        ];

        BandBaseline.Result reread = BandBaseline.Read(
            BandBaseline.Render(new BandBaselineDocument(BandBaseline.SupportedVersion, rows)));

        reread.Findings.ShouldBeEmpty();
        reread.Document.ShouldNotBeNull().Entries.ShouldBe(
            [rows[1], rows[0]],
            ignoreOrder: false,
            customMessage: "rendering orders rows ordinal by (fileId, profile)");
    }

    [Theory]
    [InlineData("{}", "declares no 'schemaVersion'")]
    [InlineData("[]", "is not an object")]
    [InlineData("{ \"schemaVersion\": 2, \"entries\": [] }", "declares schema version 2")]
    [InlineData("{ \"schemaVersion\": 1 }", "declares no 'entries'")]
    [InlineData("{ \"schemaVersion\": 1, \"entries\": null }", "not an array")]
    [InlineData("{ \"schemaVersion\": 1, \"entries\": [], \"notes\": 1 }", "declares 'notes'")]
    public void A_baseline_that_is_not_the_documented_shape_is_refused(string json, string finding) =>
        BandBaseline.Read(json).Findings.ShouldContain(line => line.Contains(finding, StringComparison.Ordinal));

    [Theory]
    [InlineData("\"fileId\": \"nope\"", "not a corpus id")]
    [InlineData("\"profile\": 7", "with no 'profile'")]
    [InlineData("\"rubricVersion\": \"one\"", "not a dotted run of digits")]
    [InlineData("\"band\": \"E\"", "not one of A | B | C | D")]
    [InlineData("\"criticals\": -1", "not a count")]
    [InlineData("\"band\": \"D\"", "band D with 0 CRITICAL")]
    [InlineData("\"band\": \"A\", \"criticals\": 3", "band A with 3 CRITICAL")]
    public void A_baseline_row_that_states_the_impossible_is_refused(string overrides, string finding)
    {
        // The last two are the pair worth having: RUBRIC §6 derives the letter from the counts, so a
        // row stating both can state them inconsistently — and every later comparison over such a
        // row is wrong in a direction nobody could predict from reading it.
        string row = Merge(
            "{ \"fileId\": \"PUB-0001\", \"profile\": \"ms-fonts\", \"rubricVersion\": \"1.0.0\","
                + " \"band\": \"A\", \"criticals\": 0 }",
            overrides);

        BandBaseline.Read("{ \"schemaVersion\": 1, \"entries\": [" + row + "] }")
            .Findings
            .ShouldContain(line => line.Contains(finding, StringComparison.Ordinal));
    }

    [Fact]
    public void A_baseline_row_for_a_confidential_file_is_refused()
    {
        // FS-13 §1.6 at the one gate input that is committed and published. Nothing is lost by
        // refusing one: `score` will not produce a band for a CNF- entry in the first place — the
        // oracle backlog refuses it under HRN008 — so a row here could only ever be hand-written.
        BandBaseline.Read(
            "{ \"schemaVersion\": 1, \"entries\": [{ \"fileId\": \"CNF-0001\","
                + " \"profile\": \"ms-fonts\", \"rubricVersion\": \"1.0.0\","
                + " \"band\": \"A\", \"criticals\": 0 }] }")
            .Findings
            .ShouldContain(line => line.Contains("confidential file", StringComparison.Ordinal));
    }

    [Fact]
    public void One_file_and_profile_may_appear_only_once()
    {
        const string Row = "{ \"fileId\": \"PUB-0001\", \"profile\": \"ms-fonts\","
            + " \"rubricVersion\": \"1.0.0\", \"band\": \"A\", \"criticals\": 0 }";

        BandBaseline.Read("{ \"schemaVersion\": 1, \"entries\": [" + Row + ", " + Row + "] }")
            .Findings
            .ShouldContain(line => line.Contains("twice", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("version: 2\nwaivers: []\n", "declares version 2")]
    [InlineData("version: 1\n", "declares no 'waivers'")]
    [InlineData("version: 1\nwaivers:\n", "not a sequence")]
    [InlineData("waivers: []\n", "declares no 'version'")]
    [InlineData("version: 1\nwaivers: []\nnotes: x\n", "declares 'notes'")]
    public void A_waiver_file_that_is_not_the_documented_shape_is_refused(string yaml, string finding) =>
        RegressionWaivers.Read(yaml, Profiles)
            .Findings
            .ShouldContain(line => line.Contains(finding, StringComparison.Ordinal));

    [Fact]
    public void A_well_formed_waiver_reads_every_field_fs13_requires()
    {
        RegressionWaivers.Result read = RegressionWaivers.Read(Waiver(), Profiles);

        read.Findings.ShouldBeEmpty();
        RegressionWaiver waiver = read.Waivers.ShouldNotBeNull().ShouldHaveSingleItem();
        waiver.Id.ShouldBe("PUB-0113");
        waiver.Profile.ShouldBe("ms-fonts");
        waiver.Rationale.ShouldBe("the oracle re-export is queued behind the rig window");
        waiver.Approvers.ShouldBe(["A. Maintainer", "B. Maintainer"], ignoreOrder: false);
        waiver.Expiry.ShouldBe(new DateOnly(2026, 12, 31));
    }

    [Theory]
    [InlineData("id: PUB-0113", "id: nope", "not a corpus id")]
    [InlineData("profile: ms-fonts", "profile: ms-font", "not one of the pinned")]
    [InlineData("    rationale: the oracle re-export is queued behind the rig window\n", "", "no 'rationale'")]
    [InlineData("      - B. Maintainer\n", "", "1 distinct maintainer")]
    [InlineData("      - B. Maintainer", "      - A. Maintainer", "1 distinct maintainer")]
    [InlineData("    expiry: 2026-12-31\n", "", "no 'expiry'")]
    [InlineData("expiry: 2026-12-31", "expiry: soon", "not a yyyy-MM-dd date")]
    public void A_waiver_missing_one_of_fs13s_three_requirements_is_a_configuration_error(
        string from,
        string to,
        string finding)
    {
        // Refused, and NOT read either way. Read as "no waiver" it fails the run for the regression
        // it covers, which looks like the gate working and hides that a maintainer's signature was
        // lost; read as "waived" it suppresses a regression nobody signed for.
        RegressionWaivers.Result read = RegressionWaivers.Read(
            Waiver().Replace(from, to, StringComparison.Ordinal),
            Profiles);

        read.Waivers.ShouldBeNull();
        read.Findings.ShouldContain(line => line.Contains(finding, StringComparison.Ordinal));
    }

    [Fact]
    public void Three_approvers_are_not_fewer_than_two()
    {
        // FS-13 §4.2 writes "requires two maintainers". A ceiling would be a rule the FS does not
        // state, and refusing a third signature would refuse the more authorised waiver.
        RegressionWaivers.Result read = RegressionWaivers.Read(
            Waiver().Replace(
                "      - B. Maintainer\n",
                "      - B. Maintainer\n      - C. Maintainer\n",
                StringComparison.Ordinal),
            Profiles);

        read.Findings.ShouldBeEmpty();
        read.Waivers.ShouldNotBeNull().Single().Approvers.Count.ShouldBe(3);
    }

    [Fact]
    public void One_file_and_profile_may_be_waived_only_once()
    {
        // Two rows for one measurement means two rationales and two expiry dates, of which the
        // reader would silently honour whichever came first — and the second could be the live one.
        string waiver = Waiver();
        string rows = waiver[waiver.IndexOf("  - id:", StringComparison.Ordinal)..];

        RegressionWaivers.Read(waiver + rows, Profiles)
            .Findings
            .ShouldContain(line => line.Contains("twice", StringComparison.Ordinal));
    }

    [Fact]
    public void The_freeze_marker_round_trips_and_refuses_an_undeclared_key()
    {
        var frozen = new MergeFreezeDocument(
            MergeFreeze.SupportedVersion,
            Frozen: true,
            Since: new DateOnly(2026, 6, 15),
            Reason: "1 band regression",
            Files: [new MergeFreezeEntry("PUB-0001", "ms-fonts")],
            ConfidentialFiles: 2);

        MergeFreeze.Result reread = MergeFreeze.Read(MergeFreeze.Render(frozen));
        reread.Findings.ShouldBeEmpty();

        // Field by field rather than `ShouldBe(frozen)`: a positional record compares its list
        // member by reference, so the whole-record assertion would fail on two equal lists and pass
        // on two different ones of the same instance. The fields are the contract.
        MergeFreezeDocument document = reread.Document.ShouldNotBeNull();
        document.SchemaVersion.ShouldBe(frozen.SchemaVersion);
        document.Frozen.ShouldBe(frozen.Frozen);
        document.Since.ShouldBe(frozen.Since);
        document.Reason.ShouldBe(frozen.Reason);
        document.Files.ShouldBe(frozen.Files, ignoreOrder: false);
        document.Files.Single().Display.ShouldBe("PUB-0001 (ms-fonts)");
        document.ConfidentialFiles.ShouldBe(frozen.ConfidentialFiles);

        MergeFreeze.Read("{ \"schemaVersion\": 1, \"frozen\": false, \"thaw\": true }")
            .Findings
            .ShouldContain(line => line.Contains("declares 'thaw'", StringComparison.Ordinal));
    }

    /// <summary>A waiver file whose one row satisfies every rule, for a caller to break one field of.</summary>
    private static string Waiver() =>
        "version: 1\n"
            + "waivers:\n"
            + "  - id: PUB-0113\n"
            + "    profile: ms-fonts\n"
            + "    rationale: the oracle re-export is queued behind the rig window\n"
            + "    approvers:\n"
            + "      - A. Maintainer\n"
            + "      - B. Maintainer\n"
            + "    expiry: 2026-12-31\n";

    /// <summary>The committed document's text, LF-normalised.</summary>
    private static string Committed(string relativePath) =>
        File.ReadAllText(Path.Combine(TestCorpus.RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>One JSON object with a second object's members written over it.</summary>
    private static string Merge(string json, string overrides)
    {
        using var baseline = JsonDocument.Parse(json);
        using var patch = JsonDocument.Parse("{" + overrides + "}");

        var members = new List<string>();
        foreach (JsonProperty property in baseline.RootElement.EnumerateObject())
        {
            JsonElement value = patch.RootElement.TryGetProperty(property.Name, out JsonElement replacement)
                ? replacement
                : property.Value;

            members.Add("\"" + property.Name + "\": " + value.GetRawText());
        }

        return "{" + string.Join(", ", members) + "}";
    }
}
