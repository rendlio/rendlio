namespace GenFeatures.Tests;

/// <summary>
/// AT-19 — REG017 (§6.8): the committed flagging readings still measure only ids this registry
/// keeps beyond the release under test.
/// </summary>
/// <remarks>
/// The population rule under test is the probe's own, not a copy of any result it produced: these
/// assertions say nothing about which ids belong in <em>O(f)</em>, only that the registry and the
/// committed readings still agree about where its boundary is. A reading re-taken after a promotion
/// passes with a different id set, which is the whole point of the obligation §9a documents.
/// </remarks>
public sealed class CorpusReadingTests
{
    private const string Crosscheck = "docs/internal/corpus-intake/absence-convert-crosscheck.json";
    private const string Mirror = "docs/internal/corpus-intake/mirror-360-flagging.json";
    private const string PoiHalf = "docs/internal/corpus-intake/poi-batch-1-flagging.json";

    /// <summary>The superseded 2026-10-30 artifact, kept as it was taken and deliberately unmeasured.</summary>
    private const string Superseded = "docs/internal/corpus-intake/gap-batch-2-flagging.json";

    /// <summary>An id this registry puts at M1, so a reading measuring it has left the population.</summary>
    private const string Promoted = "F-LAY-fit";

    /// <summary>A second promoted id, ordinal-later than the first — the message joins them in order.</summary>
    private const string AlsoPromoted = "F-LAY-headings";

    /// <summary>An id still beyond the release under test, so a reading may measure it.</summary>
    private const string Stretch = "F-LAY-chartsheet";

    private const string ThreeEntries =
        """
        version: 1
        features:
          - { id: F-LAY-chartsheet, area: LAY, title: "chartsheet", milestone: M1S, fs: FS-03 }
          - { id: F-LAY-fit,        area: LAY, title: "fit",        milestone: M1,  fs: FS-03 }
          - { id: F-LAY-headings,   area: LAY, title: "headings",   milestone: M1,  fs: FS-03 }
        """;

    private const string FsModule =
        """
        # FS-03 — Layout

        ## 10. Feature registry entries

        | id | title | milestone |
        |---|---|---|
        | F-LAY-chartsheet | chartsheet | M1S |
        | F-LAY-fit | fit | M1 |
        | F-LAY-headings | headings | M1 |

        ## 11. Next section
        """;

    [Fact]
    public void A_reading_that_measures_a_promoted_id_is_REG017()
    {
        using TestRepo repo = Repo();
        repo.Write(Mirror, Flagging(Promoted));

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldHaveSingleItem().ShouldBe(
            $"REG017: {Mirror}: measures {Promoted}, which spec/features.yaml now puts at M1 — "
            + "tools/corpus-mirror/flagging-probe.ps1 builds its population from the tags whose "
            + "milestone is not M1, so those rows have left it and this reading is not one this tree "
            + "reproduces. Re-take it: docs/FEATURE-REGISTRY-TOOLING.md §9a");
    }

    // One promotion is an obligation against every reading that carries the id, and each artifact is
    // re-emitted by its own run — so the finding names each of them rather than the registry once.
    // The two flagging reports carry their ids under per-file `tags`; the convert cross-check carries
    // one row per id and no tags array, and both shapes are read.
    [Fact]
    public void Every_reading_that_carries_the_id_names_itself()
    {
        using TestRepo repo = Repo();
        repo.Write(Mirror, Flagging(Promoted, Stretch));
        repo.Write(PoiHalf, Flagging(Promoted));
        repo.Write(Crosscheck, Crosschecked(Promoted));

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.Length.ShouldBe(3);
        run.Findings.ShouldAllBe(finding => finding.Contains(Promoted, StringComparison.Ordinal));
        foreach (string reading in new[] { Crosscheck, Mirror, PoiHalf })
        {
            run.Findings.ShouldContain(
                finding => finding.StartsWith($"REG017: {reading}:", StringComparison.Ordinal),
                $"{reading} carries the promoted id and no finding names it");
        }
    }

    // §6.8: one finding per reading with the ids ordinal-sorted — the promotion of a whole family is
    // the expected case (RE-1244 moves nine F-CHT-* ids at once), so the finding has to read as a
    // list rather than as nine findings against one file in whatever order the artifact happened to
    // hold them.
    [Fact]
    public void Several_promoted_ids_are_one_finding_with_the_ids_in_ordinal_order()
    {
        using TestRepo repo = Repo();
        repo.Write(Mirror, Flagging(AlsoPromoted, Stretch, Promoted));

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldHaveSingleItem().ShouldStartWith(
            $"REG017: {Mirror}: measures {Promoted}, {AlsoPromoted}, which spec/features.yaml now puts at M1 —");
    }

    [Fact]
    public void A_reading_that_measures_only_ids_beyond_the_release_is_clean()
    {
        using TestRepo repo = Repo();
        repo.Write(Mirror, Flagging(Stretch));
        repo.Write(Crosscheck, Crosschecked(Stretch));

        ToolRun run = repo.Run("validate");

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
    }

    // A reading re-taken after the promotion is the remedy §9a prescribes, so the check has to pass
    // on one — otherwise the only way out of the finding would be to hold the promotion back, which
    // is the one thing neither this nor the harness census ever asks for.
    [Fact]
    public void A_reading_re_taken_after_the_promotion_passes()
    {
        using TestRepo repo = Repo();
        repo.Write(Mirror, Flagging(Promoted));
        repo.Run("validate").ExitCode.ShouldBe(1);

        repo.Write(Mirror, Flagging(Stretch));

        repo.Run("validate").ExitCode.ShouldBe(0);
    }

    // The 2026-10-30 reading is kept exactly as it was taken and is not one this tree reproduces by
    // design, so measuring it would red every promotion for ever.
    [Fact]
    public void The_superseded_reading_is_not_measured()
    {
        using TestRepo repo = Repo();
        repo.Write(Superseded, Flagging(Promoted));

        ToolRun run = repo.Run("validate");

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
    }

    // The readings are not something a registry edit can be asked to create, and every other test in
    // this suite drives the tool against a tree that has no docs/internal at all. What holds their
    // existence and their shape is the harness census that reads them (§6.8).
    [Fact]
    public void A_tree_carrying_no_readings_validates()
    {
        using TestRepo repo = Repo();

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(0);
        run.Stdout.ShouldContain("registry valid");
    }

    // REG017 asks one question — is a measured id at M1 — and an id the registry never declared has
    // no answer to it. The harness census is what holds a reading to naming only registered ids.
    [Fact]
    public void An_id_the_registry_does_not_declare_is_not_this_checks_business()
    {
        using TestRepo repo = Repo();
        repo.Write(Mirror, Flagging("F-LAY-no-such")); // registry:ignore — deliberately unregistered

        ToolRun run = repo.Run("validate");

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
    }

    // Shape-tolerant on purpose: a reading that grows a field is not this check's business. What it
    // must not do is stop reading the rows it does understand, which would turn a promotion into
    // silence rather than a finding.
    [Fact]
    public void A_row_this_reader_cannot_parse_is_stepped_over_rather_than_ending_the_scan()
    {
        using TestRepo repo = Repo();
        repo.Write(
            Mirror,
            """
            {"schemaVersion":2,"rows":["a string row",{"id":"PUB-0002","tags":[{"note":"no id"}]},
            {"id":"PUB-0003","tags":[{"featureId":"F-LAY-fit"}]}]}
            """);

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldHaveSingleItem().ShouldStartWith($"REG017: {Mirror}: measures {Promoted},");
    }

    // §6.8's other half of "shape-tolerant, syntax-strict": a subject that is not JSON at all is the
    // one malformation this check does not step over, and the section says where it lands rather
    // than leaving it to whatever the reader happens to throw. Nothing else in this suite reaches
    // the tool's unexpected-exception handler, so the code that sentence names is asserted here or
    // nowhere.
    [Fact]
    public void A_reading_that_is_not_json_at_all_reaches_the_unexpected_exception_handler()
    {
        using TestRepo repo = Repo();
        repo.Write(Mirror, "this is not a reading");

        repo.Run("validate").ExitCode.ShouldBe(4);
    }

    /// <summary>The flagging reports' shape: one row per corpus file, ids under per-file tags.</summary>
    private static string Flagging(params string[] ids)
    {
        string tags = string.Join(",", ids.Select(static id => $$"""{"featureId":"{{id}}","milestone":"M1S"}"""));
        return $$"""{"schemaVersion":2,"mode":"'diagnose'","files":1,"rows":[{"id":"PUB-0001","tags":[{{tags}}]}]}""";
    }

    /// <summary>The convert cross-check's shape: one row per id, with no tags array.</summary>
    private static string Crosschecked(params string[] ids)
    {
        string rows = string.Join(",", ids.Select(static id => $$"""{"featureId":"{{id}}","carriers":1}"""));
        return $$"""{"schemaVersion":1,"rows":[{{rows}}]}""";
    }

    private static TestRepo Repo()
    {
        var repo = TestRepo.WithRegistry(ThreeEntries);
        repo.Write("spec/gate.current", "none\n");
        repo.Write("docs/FS/FS-03-layout-print.md", FsModule);
        return repo;
    }
}
