namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §2.3's build+channel-keyed baseline tree, and §2.4 step 2's retention of the last two.
/// </summary>
/// <remarks>
/// The whole of §2.3 is one directory name — <c>oracle/16.0.19029.20144-MEC/</c> — and everything
/// downstream of it keys on that name: the export runner writes into it, the scorer reads from it,
/// and the re-baseline diff compares two of them. A name that does not round-trip is a rig writing
/// into a directory the scorer does not look in, with no error anywhere.
/// </remarks>
public sealed class OracleBaselineTests
{
    /// <summary>
    /// The build the committed config pins — the rig registered in <c>docs/ops/oracle-rig.md</c> §1
    /// on 2026-11-27, re-baselined onto this build on 2026-12-03 (RE-1341, <c>RB-0002</c>). Held here
    /// only so the negative cases below have a line to break; what the pin IS, and that it agrees
    /// with the registration record, is <c>ConfigTests</c>' assertion.
    /// </summary>
    private const string PinnedBuild = "16.0.20326.20144";

    /// <summary>The channel code the committed config pins, for the same reason.</summary>
    private const string PinnedChannel = "CC";

    [Fact]
    public void The_directory_is_the_build_and_the_channel_joined_as_the_FS_writes_it()
    {
        new OracleBaseline("16.0.19029.20144", "MEC").Directory.ShouldBe("16.0.19029.20144-MEC");
    }

    [Fact]
    public void A_directory_name_round_trips()
    {
        OracleBaseline.TryParse("16.0.19029.20144-MEC", out OracleBaseline? baseline).ShouldBeTrue();

        baseline!.Build.ShouldBe("16.0.19029.20144");
        baseline.Channel.ShouldBe("MEC");
        baseline.Directory.ShouldBe("16.0.19029.20144-MEC");
    }

    [Theory]
    [InlineData("16.0.19029.20144")]      // no channel
    [InlineData("MEC")]                   // no build
    [InlineData("-MEC")]                  // empty build
    [InlineData("16.0.19029.20144-")]     // empty channel
    [InlineData("16-MEC")]                // one component is a version, not a build
    [InlineData("16.0.beta.1-MEC")]       // a component that is not digits
    [InlineData("16.0..20144-MEC")]       // an empty component
    [InlineData("16.0.19029.20144-M.E")]  // a channel carrying the build's separator
    [InlineData("16.0.19029.20144-M-E")]  // a channel carrying the pair's separator
    [InlineData("")]
    public void A_name_the_FS_cannot_spell_is_refused_rather_than_salvaged(string name)
    {
        // Refusing is the point. A name this cannot read is a name Directory could not have
        // written, so accepting a repaired version of it would let a run score against a tree
        // nothing produced.
        OracleBaseline.TryParse(name, out OracleBaseline? baseline).ShouldBeFalse(name);
        baseline.ShouldBeNull();
    }

    [Fact]
    public void A_build_is_two_or_more_runs_of_digits()
    {
        OracleBaseline.IsBuild("16.0").ShouldBeTrue();
        OracleBaseline.IsBuild("16.0.19029.20144").ShouldBeTrue();

        OracleBaseline.IsBuild("16").ShouldBeFalse("a bare major is a version nobody could re-export from");
        OracleBaseline.IsBuild("16.0.19029.20144.1.2.3").ShouldBeTrue();
        OracleBaseline.IsBuild("16.0-preview").ShouldBeFalse();
        OracleBaseline.IsBuild(" 16.0").ShouldBeFalse();
    }

    [Fact]
    public void Builds_order_numerically_and_not_as_text()
    {
        // Ordinally, "16.0.9" sorts AFTER "16.0.19029" — nine beats one. A retention rule that
        // ordered baselines as text would propose deleting the newest tree, which is the one every
        // published score is measured against.
        var newer = new OracleBaseline("16.0.19029.20144", "MEC");
        var older = new OracleBaseline("16.0.9.1", "MEC");

        OracleBaseline.CompareNewestFirst(newer, older).ShouldBeLessThan(0);
        OracleBaseline.CompareNewestFirst(older, newer).ShouldBeGreaterThan(0);
        string.CompareOrdinal(newer.Build, older.Build).ShouldBeLessThan(
            0,
            "self-check: this pair only exercises the rule while text order disagrees with it");
    }

    [Fact]
    public void A_missing_component_counts_as_zero_rather_than_as_absent()
    {
        OracleBaseline.CompareNewestFirst(
            new OracleBaseline("16.0.19029.1", "MEC"),
            new OracleBaseline("16.0.19029", "MEC")).ShouldBeLessThan(0);

        OracleBaseline.CompareNewestFirst(
            new OracleBaseline("16.0.19029.0", "MEC"),
            new OracleBaseline("16.0.19029", "MEC")).ShouldBe(0);
    }

    [Fact]
    public void The_channel_breaks_a_build_tie_so_the_order_is_total()
    {
        // Two channels can publish the same build. Without a tie-break the retention order would
        // depend on enumeration order, and two runs of the same procedure would keep different
        // trees.
        OracleBaseline.CompareNewestFirst(
            new OracleBaseline("16.0.19029.20144", "CC"),
            new OracleBaseline("16.0.19029.20144", "MEC")).ShouldBeLessThan(0);
    }

    [Fact]
    public void Retention_keeps_the_last_two_builds_and_names_the_rest_droppable()
    {
        // FS-13 §2.4 step 2, verbatim: "The old tree is retained (keep the last 2 builds)."
        OracleBaseline[] present =
        [
            new("16.0.18000.10000", "MEC"),
            new("16.0.20228.20190", "MEC"),
            new("16.0.19029.20144", "MEC"),
        ];

        OracleBaseline.Retention plan = OracleBaseline.Retain(present);

        plan.Retained.Select(baseline => baseline.Directory).ShouldBe(
            ["16.0.20228.20190-MEC", "16.0.19029.20144-MEC"]);
        plan.Droppable.Select(baseline => baseline.Directory).ShouldBe(["16.0.18000.10000-MEC"]);
    }

    [Fact]
    public void Retention_over_fewer_trees_than_it_keeps_drops_nothing()
    {
        OracleBaseline.Retention plan = OracleBaseline.Retain([new("16.0.19029.20144", "MEC")]);

        plan.Retained.Count.ShouldBe(1);
        plan.Droppable.ShouldBeEmpty();
    }

    [Fact]
    public void The_retained_count_is_the_two_the_FS_states()
    {
        OracleBaseline.RetainedBuilds.ShouldBe(2);
    }

    [Fact]
    public void Retaining_none_is_refused_rather_than_deleting_everything()
    {
        // A keep of zero would make every tree on the machine droppable, including the pinned one.
        Should.Throw<ArgumentOutOfRangeException>(() => OracleBaseline.Retain([], keep: 0));
    }

    [Fact]
    public void The_config_pin_is_a_baseline_when_both_halves_are_set()
    {
        new OraclePin("16.0.19029.20144", "MEC").Baseline
            .ShouldBe(new OracleBaseline("16.0.19029.20144", "MEC"));
        new OraclePin("16.0.19029.20144", "MEC").BaselineDirectory.ShouldBe("16.0.19029.20144-MEC");

        new OraclePin(null, null).Baseline.ShouldBeNull();
        new OraclePin("16.0.19029.20144", null).Baseline.ShouldBeNull();
    }

    [Theory]
    [InlineData("16-0-19029", "MEC", "is not a build number")]
    [InlineData("16.0.19029.20144", "M.E.C", "is not a channel code")]
    public void A_config_pinning_a_shape_the_FS_cannot_spell_is_rejected(
        string build,
        string channel,
        string expected)
    {
        // Checked in the reader rather than in the one verb that first spells a directory: a pin
        // nobody can act on has to fail where it is read, or `validate` reports a clean corpus
        // against a baseline that could never exist.
        //
        // The committed pin is REAL since the rig was commissioned (RE-1143), so this rewrites two
        // set values rather than two nulls. Self-checked both ways round, because the failure this
        // guards against is silent in exactly one direction: a rewrite that matched nothing would
        // hand the reader the committed config, which loads clean, and the test would then be
        // asserting that a well-formed pin is rejected — reported as a red about the reader when
        // it is a red about this line. That is what the null-shaped rewrite here did the moment
        // the pin moved.
        string committed = CommittedConfig();
        string malformed = committed
            .Replace("  build: " + PinnedBuild, "  build: " + build, StringComparison.Ordinal)
            .Replace("  channel: " + PinnedChannel, "  channel: " + channel, StringComparison.Ordinal);

        malformed.ShouldNotBe(
            committed,
            $"spec/harness-config.yaml no longer pins `build: {PinnedBuild}` / "
                + $"`channel: {PinnedChannel}` the way this test rewrites them, so the malformed "
                + "pin was never written and the reader was handed a valid config.");

        HarnessConfigReader.Result loaded = HarnessConfigReader.Read(malformed);

        loaded.Config.ShouldBeNull();
        loaded.Findings.ShouldContain(finding => finding.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void The_trees_on_disk_are_the_ones_whose_names_the_FS_can_spell_newest_first()
    {
        // Retention's input. A stray directory in the oracle root is skipped rather than reported:
        // that root is git-ignored working storage an operator and a blob sync both write into, so
        // a name this cannot parse is not a corpus fact — and retention must never propose deleting
        // something it did not understand.
        using var root = new TempDirectory();
        foreach (string name in (string[])
            ["16.0.18000.10000-MEC", "16.0.20228.20190-MEC", "16.0.19029.20144-MEC", "scratch", ".partial"])
        {
            Directory.CreateDirectory(Path.Combine(root.Path, name));
        }

        OracleBacklog.Trees(root.Path).Select(baseline => baseline.Directory).ShouldBe(
            ["16.0.20228.20190-MEC", "16.0.19029.20144-MEC", "16.0.18000.10000-MEC"],
            ignoreOrder: false);
    }

    [Fact]
    public void An_oracle_root_that_is_not_there_holds_no_trees()
    {
        // Before the first export the directory does not exist at all. That is a full backlog, not
        // a configuration problem, and it must not throw at the caller.
        OracleBacklog.Trees(Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid().ToString("N")))
            .ShouldBeEmpty();
    }

    /// <summary>The committed file's text — the starting point each negative case breaks one line of.</summary>
    private static string CommittedConfig() =>
        File.ReadAllText(
                Path.Combine(
                    TestCorpus.RepoRoot,
                    RepoLocator.ConfigRelativePath.Replace('/', Path.DirectorySeparatorChar)))
            .Replace("\r\n", "\n", StringComparison.Ordinal);
}
