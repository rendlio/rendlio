using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The evidence trail behind FS-03 OPEN-2 / OPEN-3 / OPEN-4 / OPEN-5's rig run of 2026-11-28 — the
/// bytes the four readings were taken off, held to the record that cites them.
/// </summary>
/// <remarks>
/// <para>
/// Three engine constants moved on that run — <c>IndentSpaceAdvances</c>, <c>GridlineRgba</c> and
/// the shrink quantum's whole form — and <c>tools/oracle-probe/README.md</c> §3 makes the record
/// carry what they moved on: "the record's SHA-256 has to identify what was measured", beside
/// "oracle output is never committed: the committed evidence is the record plus the input". This
/// class is the double entry for the half of that trail the repository actually holds, on the model
/// of <c>Rendlio.Text.Tests.Fs06Open2ProbeEvidenceTests</c>.
/// </para>
/// <para>
/// <b>The exports themselves are not assertable and deliberately so.</b> They live under git-ignored
/// <c>oracle-output/</c>, so the record's second §1.1 table is a listing to diff a re-run against
/// rather than a claim about this tree — <see cref="The_records_listing_of_the_runs_own_artefacts_is_well_formed"/>
/// checks the only properties a transcribed table can have without the bytes: the right number of
/// rows, and no digest copied twice.
/// </para>
/// </remarks>
public sealed class Fs03Open2345ProbeEvidenceTests
{
    private const string ProbeRecord = "docs/internal/oracle-probes/FS-03-open-2-3-4-5.md";

    /// <summary>
    /// The four fixtures the OPEN rows name, each exported on the rig and read. Named here rather
    /// than derived from the record so that a fixture dropped from §1.1 is caught as an absence.
    /// </summary>
    private static readonly string[] MeasuredFixtures =
    [
        "LAY/grid-color",
        "LAY/indent-units",
        "LAY/row-auto-metrics",
        "LAY/shrink-to-fit",
    ];

    /// <summary>
    /// How many artefacts the 2026-11-28 run wrote under <c>oracle-output/FS-03-open-2-3-4-5/</c>,
    /// which is what <c>-Verb read</c> lists: seven authored workbooks and their exports, the four
    /// committed fixtures' exports, OPEN-3's plan and OPEN-4's sweep note.
    /// </summary>
    private const int RunArtefacts = 20;

    /// <summary>A row of §1.1's first table: a committed input and the digest measured off it.</summary>
    private static readonly Regex CommittedRow = new(
        @"^\|\s*`spec/fixtures/(?<fixture>LAY/[a-z0-9-]+)/input\.xlsx`\s*\|[^|]*\|\s*`(?<export>[A-Za-z0-9._-]+)`\s*\|\s*`(?<sha>[0-9a-f]{64})`\s*\|",
        RegexOptions.Multiline);

    /// <summary>A row of §1.1's second table: one artefact of the run, its length and its digest.</summary>
    private static readonly Regex RunRow = new(
        @"^\|\s*`(?<artefact>[A-Za-z0-9._-]+)`\s*\|\s*(?<bytes>\d+)\s*\|\s*`(?<sha>[0-9a-f]{64})`\s*\|",
        RegexOptions.Multiline);

    [Fact]
    public void The_probe_records_hashes_are_the_committed_fixtures_hashes()
    {
        // What makes a re-run meaningful, and what this record shipped without. A probe record that
        // names no bytes can go on citing measurements of files that have since been regenerated,
        // and every other assertion in the suite stays green because they all read whatever is
        // committed now. FS-03 §8.4's multiplier, §7's gridline colour and §8.7 step 3's quantum are
        // all downstream of these four packages.
        MatchCollection rows = CommittedRow.Matches(RepoPaths.Text(ProbeRecord));

        rows.Count.ShouldBe(
            MeasuredFixtures.Length,
            $"{ProbeRecord} §1.1 must state one sha256 row per committed fixture the run measured.");

        foreach (Match row in rows)
        {
            string fixture = row.Groups["fixture"].Value;

            Sha256(RepoPaths.FixtureFile(fixture, "input.xlsx")).ShouldBe(
                row.Groups["sha"].Value,
                $"{fixture}/input.xlsx: the committed bytes are not the ones {ProbeRecord} measured. "
                + "If the fixture was regenerated, the readings in §§2–5 are of a package that no "
                + "longer exists — re-run the driver rather than editing the digest.");
        }

        // Set equality, so a fifth fixture measured without a row — or a row for one the run never
        // reached — is caught rather than passing as "the ones that are listed all match".
        rows.Select(row => row.Groups["fixture"].Value)
            .Order(StringComparer.Ordinal)
            .ShouldBe(
                MeasuredFixtures.Order(StringComparer.Ordinal),
                $"{ProbeRecord} §1.1's committed table and this file's MeasuredFixtures name "
                + "different fixtures.");
    }

    [Fact]
    public void Every_committed_input_names_the_export_the_run_took_off_it()
    {
        // The two §1.1 tables are one trail, and the join is the export file name: the first table
        // says which PDF each committed package became, the second gives that PDF's digest. Bound
        // here so the listing cannot drift into naming exports the first table never produced —
        // which is the shape a partially re-run probe would leave behind.
        string record = RepoPaths.Text(ProbeRecord);

        string[] listed = [.. RunRow.Matches(record).Select(row => row.Groups["artefact"].Value)];

        foreach (Match row in CommittedRow.Matches(record))
        {
            listed.ShouldContain(
                row.Groups["export"].Value,
                $"{ProbeRecord} §1.1: {row.Groups["fixture"].Value}/input.xlsx is said to have been "
                + $"exported as {row.Groups["export"].Value}, which the run's own listing does not "
                + "carry.");
        }
    }

    [Fact]
    public void The_records_listing_of_the_runs_own_artefacts_is_well_formed()
    {
        // The uncommitted half. Nothing here can check a digest against bytes — oracle-output/ is
        // git-ignored on purpose (FS-13; URS SEC-07) — so what is checked is the transcription: a
        // hand-copied twenty-row table's realistic failure is a line duplicated or dropped, and both
        // show up as a count or a repeated digest. Twenty distinct files cannot share one.
        MatchCollection rows = RunRow.Matches(RepoPaths.Text(ProbeRecord));

        rows.Count.ShouldBe(
            RunArtefacts,
            $"{ProbeRecord} §1.1 must list every artefact the run wrote — `-Verb read` prints "
            + $"{RunArtefacts} lines, and the table is what a re-take diffs its own listing against.");

        rows.Select(row => row.Groups["sha"].Value)
            .Distinct(StringComparer.Ordinal)
            .Count()
            .ShouldBe(
                RunArtefacts,
                $"{ProbeRecord} §1.1 repeats a digest. Twenty distinct artefacts have twenty "
                + "distinct SHA-256s, so a repeat is a transcription slip and not a reading.");

        rows.Select(row => row.Groups["artefact"].Value)
            .Distinct(StringComparer.Ordinal)
            .Count()
            .ShouldBe(RunArtefacts, $"{ProbeRecord} §1.1 lists one artefact twice.");
    }

    [Fact]
    public void The_record_names_the_test_that_holds_it_to_the_bytes()
    {
        // §1.1 tells the reader the committed table is asserted, and names this class as what does
        // it. That sentence is exactly the kind this WI's review round found rotting elsewhere — a
        // true statement about the tree left behind by a rename — so it is bound to the name rather
        // than restated.
        RepoPaths.Text(ProbeRecord).ShouldContain(
            nameof(Fs03Open2345ProbeEvidenceTests),
            Case.Sensitive);
    }

    /// <summary>The lower-case SHA-256 of a file, in the form the record writes it.</summary>
    /// <param name="path">The file's absolute path.</param>
    /// <returns>The hash as 64 lower-case hex characters.</returns>
    private static string Sha256(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
}
