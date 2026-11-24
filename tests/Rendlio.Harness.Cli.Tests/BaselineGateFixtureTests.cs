using System.Globalization;
using System.Text.Json;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §Fixtures' <c>harness-baseline-gate</c> row: the committed statement of what §4.2 rules 2–4
/// conclude, driven through the real readers and the real gate.
/// </summary>
/// <remarks>
/// <para><see cref="NightlyGateTests"/> covers the same rules one at a time and over a wider spread
/// of inputs; this is the <em>table-is-minimum</em> half — a committed document a reviewer can read
/// against the FS, over a set where the shapes interact. Neither replaces the other: the unit rows
/// would all pass over a gate that mishandled a waived regression beside a lapsed one on the same
/// file, and this row alone would not say which rule broke.</para>
/// <para>The three inputs go through <see cref="BandBaseline"/> and <see cref="RegressionWaivers"/>
/// rather than being deserialised here, so the fixture is also a statement that those two readers
/// accept the shapes FS-13 §4.2 documents. A fragment compared against a private parse would be a
/// fixture for a parser nothing else uses.</para>
/// </remarks>
public sealed class BaselineGateFixtureTests
{
    private const string FixtureId = "harness-baseline-gate";
    private static readonly string[] Profiles = ["ms-fonts", "ofl-only"];

    [Fact]
    public void The_prepared_inputs_read_clean_under_the_committed_readers()
    {
        // Self-check first, and it is not a formality: every assertion below runs over what these two
        // hand back, so a fixture whose inputs stopped parsing would make the rest pass over nothing.
        BandBaseline.LoadFrom(Path(BandBaseline.RelativePath)).Findings.ShouldBeEmpty();
        RegressionWaivers.LoadFrom(Path(RegressionWaivers.RelativePath), Profiles)
            .Findings
            .ShouldBeEmpty();
    }

    [Fact]
    public void The_fragment_identifies_itself_and_quotes_its_fs_rows_exercises_cell()
    {
        JsonElement fragment = Expected();

        fragment.GetProperty("schemaVersion").GetInt32().ShouldBe(1);
        fragment.GetProperty("fixtureId").GetString().ShouldBe(FixtureId);
        fragment.GetProperty("exercises").GetString().ShouldBe(
            FsExercisesCell(),
            "the fragment's `exercises` is FS-13 §Fixtures' Exercises cell, verbatim");
    }

    [Fact]
    public void Every_rows_movement_is_the_one_the_fragment_states()
    {
        GateResult gate = Evaluate();
        JsonElement expected = Expected().GetProperty("movements");

        gate.Rows.Count.ShouldBe(expected.GetArrayLength());

        int index = 0;
        foreach (JsonElement row in expected.EnumerateArray())
        {
            GateRow actual = gate.Rows[index++];
            string at = actual.FileId + " / " + actual.Profile;

            actual.FileId.ShouldBe(row.GetProperty("fileId").GetString(), at);
            actual.Profile.ShouldBe(row.GetProperty("profile").GetString(), at);
            actual.Movement.ToString().ShouldBe(row.GetProperty("movement").GetString(), at);
            actual.Waived.ShouldBe(row.GetProperty("waived").GetBoolean(), at);
        }
    }

    [Fact]
    public void The_counts_and_the_verdict_are_the_ones_the_fragment_states()
    {
        GateResult gate = Evaluate();
        JsonElement counts = Expected().GetProperty("counts");

        gate.Rows.Count.ShouldBe(counts.GetProperty("measured").GetInt32());
        gate.Regressions.Count.ShouldBe(counts.GetProperty("regressions").GetInt32());
        gate.WaivedRegressions.Count.ShouldBe(counts.GetProperty("waivedRegressions").GetInt32());
        gate.Improvements.Count.ShouldBe(counts.GetProperty("improvements").GetInt32());
        gate.Introduced.Count.ShouldBe(counts.GetProperty("introduced").GetInt32());
        gate.RubricChanged.Count.ShouldBe(counts.GetProperty("rubricChanged").GetInt32());
        gate.Rows.Count(row => row.Movement == BandMovement.Unchanged)
            .ShouldBe(counts.GetProperty("unchanged").GetInt32());

        gate.Failed.ShouldBe(Expected().GetProperty("failed").GetBoolean());
    }

    [Fact]
    public void The_diagnostics_are_the_fragments_lines_in_order()
    {
        // Line for line, not code for code: FS-13's Warning-codes table fixes the wording as well as
        // the code, and both HRN017s here differ only in what they say about the two sides — which
        // is the whole content of a band regression a reader has to act on.
        Evaluate().Diagnostics.Select(diagnostic => diagnostic.Line).ShouldBe(
            [.. Expected().GetProperty("diagnostics").EnumerateArray().Select(line => line.GetString())],
            ignoreOrder: false);
    }

    [Fact]
    public void The_baseline_the_ratchet_leaves_is_the_one_the_fragment_states()
    {
        BandBaselineDocument after = Evaluate().Baseline;

        after.Entries.Select(Describe).ShouldBe(
            [.. Expected().GetProperty("baselineAfter").EnumerateArray().Select(Describe)],
            ignoreOrder: false);
    }

    [Fact]
    public void The_fragments_own_rows_are_consistent_with_each_other()
    {
        // The fragment is hand-written from FS-13 (DEVELOPMENT §2.2), so the counts and the
        // movement list are two statements of one thing and can disagree by a typo. Re-derived here
        // rather than trusted, the same rule HarnessFixtureManifestTests applies to a pair's band.
        JsonElement fragment = Expected();
        JsonElement counts = fragment.GetProperty("counts");

        (string Movement, bool Waived)[] movements =
        [
            .. fragment.GetProperty("movements").EnumerateArray().Select(row =>
                (row.GetProperty("movement").GetString()!, row.GetProperty("waived").GetBoolean())),
        ];

        movements.Length.ShouldBe(counts.GetProperty("measured").GetInt32());
        Stated(movements, "Regressed", waived: false)
            .ShouldBe(counts.GetProperty("regressions").GetInt32());
        Stated(movements, "Regressed", waived: true)
            .ShouldBe(counts.GetProperty("waivedRegressions").GetInt32());
        Stated(movements, "Improved", waived: false)
            .ShouldBe(counts.GetProperty("improvements").GetInt32());
        Stated(movements, "Introduced", waived: false)
            .ShouldBe(counts.GetProperty("introduced").GetInt32());
        Stated(movements, "RubricChanged", waived: false)
            .ShouldBe(counts.GetProperty("rubricChanged").GetInt32());

        fragment.GetProperty("failed").GetBoolean().ShouldBe(
            counts.GetProperty("regressions").GetInt32() > 0,
            "FS-13 §4.2 rule 3 has no threshold: one unwaived regression fails the run");
    }

    private static int Stated((string Movement, bool Waived)[] rows, string movement, bool waived) =>
        rows.Count(row =>
            string.Equals(row.Movement, movement, StringComparison.Ordinal) && row.Waived == waived);

    /// <summary>One baseline row as a comparable line, from either side of the assertion.</summary>
    private static string Describe(BandBaselineEntry entry) =>
        entry.FileId + " " + entry.Profile + " " + entry.RubricVersion + " " + entry.Band + " "
            + entry.Criticals.ToString(CultureInfo.InvariantCulture);

    private static string Describe(JsonElement row) =>
        row.GetProperty("fileId").GetString() + " " + row.GetProperty("profile").GetString() + " "
            + row.GetProperty("rubricVersion").GetString() + " " + row.GetProperty("band").GetString()
            + " " + row.GetProperty("criticals").GetInt32().ToString(CultureInfo.InvariantCulture);

    /// <summary>Runs the real gate over the fixture's three prepared inputs.</summary>
    private static GateResult Evaluate()
    {
        BandBaselineDocument baseline =
            BandBaseline.LoadFrom(Path(BandBaseline.RelativePath)).Document.ShouldNotBeNull();

        IReadOnlyList<RegressionWaiver> waivers =
            RegressionWaivers.LoadFrom(Path(RegressionWaivers.RelativePath), Profiles)
                .Waivers
                .ShouldNotBeNull();

        using var measured = JsonDocument.Parse(Read("measured.json"));
        JsonElement root = measured.RootElement;

        MeasuredBand[] bands =
        [
            .. root.GetProperty("measured").EnumerateArray().Select(row => new MeasuredBand(
                row.GetProperty("fileId").GetString()!,
                row.GetProperty("profile").GetString()!,
                row.GetProperty("band").GetString()![0],
                row.GetProperty("criticals").GetInt32())),
        ];

        return NightlyGate.Evaluate(
            bands,
            baseline,
            waivers,
            root.GetProperty("rubricVersion").GetString()!,
            DateOnly.ParseExact(
                root.GetProperty("asOf").GetString()!,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture));
    }

    /// <summary>The expected fragment, re-parsed per call so no test can mutate another's.</summary>
    private static JsonElement Expected() =>
        JsonDocument.Parse(Read("expected.gate.json")).RootElement.Clone();

    /// <summary>FS-13 §Fixtures' Exercises cell for this row, read out of the FS.</summary>
    private static string FsExercisesCell()
    {
        string[] lines = File.ReadAllText(
                System.IO.Path.Combine(
                    TestCorpus.RepoRoot,
                    "docs",
                    "FS",
                    "FS-13-corpus-oracle-harness.md"))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n');

        string row = lines.Single(line => line.StartsWith("| " + FixtureId + " |", StringComparison.Ordinal));
        return row.Split('|', StringSplitOptions.TrimEntries)[2];
    }

    /// <summary>One of the fixture's files, LF-normalised.</summary>
    private static string Read(string fileName) =>
        File.ReadAllText(Path(fileName)).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>
    /// A file of this fixture. The two gate inputs are named by their own <c>spec/</c> paths so the
    /// fixture and the committed documents cannot drift apart in their file names.
    /// </summary>
    private static string Path(string nameOrRelativePath) =>
        System.IO.Path.Combine(
            TestCorpus.RepoRoot,
            "spec",
            "fixtures",
            "HARNESS",
            FixtureId,
            nameOrRelativePath.Split('/')[^1]);
}
