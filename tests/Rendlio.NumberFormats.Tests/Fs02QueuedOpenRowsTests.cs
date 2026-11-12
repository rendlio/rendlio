using System.Text.RegularExpressions;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// The eight FS-02 open decisions queued to the FS-13 §2 oracle rig, held to the record of why
/// their probe run was refused.
/// <para>
/// RE-128 was dispatched at OPEN-1, 2, 3, 5, 6, 7, 8 and 9 behind a dependency edge whose premise
/// was that a pinned rig exists by then. It does not: FS-13 §2.1's rig has never been commissioned,
/// so none of the eight could be run and all eight stay open. The reason lives in
/// <see cref="Record"/>, and these assertions are what stop it rotting — nothing else in the suite
/// reads that file, because it carries no measured constants for a double-entry check to reach.
/// </para>
/// <para>
/// The failure this class exists for is specific and has a precedent. Desktop Excel <b>is</b>
/// installed on the machines these tests run on, so the tempting move at every one of these rows
/// is a dev-box reading — which FS-13 §2.3 makes <c>HRN003</c> and which the RE-34 ruling refused in
/// terms. An unpinned answer landing on a settled-looking row is harder to remove later than an
/// open row is to leave open, and the same trap caught the FS-04 front first
/// (<c>docs/internal/oracle-probes/FS-04-open-3-11-17.md</c>). So each row is held to saying it is
/// queued <em>and</em> citing the refusal, and the refusal is held to staying one.
/// </para>
/// <para>
/// Deliberately <b>not</b> a pair with the FS-02 records that carry readings
/// (<c>FS-02-num-fixture-load.md</c>, <c>FS-02-era-fixture-load.md</c>): those state constants and
/// this one states none, and an assertion treating them alike would be asking a refusal to produce
/// a measurement.
/// </para>
/// </summary>
public sealed class Fs02QueuedOpenRowsTests
{
    private const string Fs02 = "docs/FS/FS-02-number-formats.md";

    /// <summary>The record of the refused run — this class's subject.</summary>
    private const string Record = "docs/internal/oracle-probes/FS-02-open-1-2-3-5-6-7-8-9.md";

    /// <summary>The FS-04 front's refusal, which <see cref="Record"/> cites as its precedent.</summary>
    private const string Fs04Refusal = "FS-04-open-3-11-17.md";

    /// <summary>
    /// The FS-04 probe that <em>did</em> measure, cited for the one finding that transfers: §8.4's
    /// device-pixel snapping, which is why five of these eight rows cannot be answered by an
    /// unpinned export.
    /// </summary>
    private const string Fs04Measured = "FS-04-open-1-8.md";

    /// <summary>
    /// The clause each queued row carries. Spelled once here so a row and the record cannot drift
    /// into describing different states of the same run.
    /// </summary>
    private const string RefusalClause = "**Queued to the FS-13 §2 rig and refused**";

    /// <summary>
    /// The eight rows this front owns, in the order the FS lists them. OPEN-4 and OPEN-10 are
    /// absent on purpose — RE-34 owns that joint probe and this front was told not to touch it.
    /// </summary>
    private static readonly string[] Queued = ["1", "2", "3", "5", "6", "7", "8", "9"];

    /// <summary>The two rows RE-34 owns, asserted to have stayed outside this front's set.</summary>
    private static readonly string[] RE34Rows = ["4", "10"];

    /// <summary>An Open-decisions row by number, whole-line: the cells may carry pipes of their own.</summary>
    private static readonly Regex OpenLine = new(@"^\|\s*OPEN-(?<number>[0-9]+)\s*\|", RegexOptions.None);

    /// <summary>Any repo-relative path the record cites, by the four top-level trees it may name.</summary>
    private static readonly Regex Citation = new(
        @"(?:spec|docs|tools|tests)/[A-Za-z0-9._/-]+",
        RegexOptions.None);

    /// <summary>The record's §4 table: an input id the record claims is <c>absent</c>.</summary>
    private static readonly Regex AbsentInput = new(
        @"^\|\s*`NUM/(?<id>[a-z0-9-]+)`\s*\|[^|]*\|\s*absent\s*\|",
        RegexOptions.Multiline);

    /// <summary>The record's count of the fixture directories the NUM area holds.</summary>
    private static readonly Regex StatedFixtureCount = new(
        @"`spec/fixtures/NUM/` holds \*\*(?<count>[0-9]+)\*\* fixture directories",
        RegexOptions.None);

    [Fact]
    public void The_eight_queued_rows_stay_open_say_they_are_queued_and_cite_the_refusal()
    {
        foreach (string number in Queued)
        {
            string row = Row(number);

            // Open, not settled. A rig run that closes one of these has to delete the clause, at
            // which point this assertion is the thing that sends it to the record as well.
            row.ShouldNotContain(
                "**Resolved**",
                Case.Sensitive,
                $"OPEN-{number} is queued to the rig, not settled.");

            row.ShouldContain(
                RefusalClause,
                Case.Sensitive,
                $"OPEN-{number} must say it is queued to the FS-13 rig AND that the run was "
                    + "refused. 'Queued' alone leaves the next contributor to re-derive the blocker from "
                    + "four scattered places, and the third one to do so answers it on a dev box "
                    + "for want of knowing why the first two did not.");

            row.ShouldContain(
                Record,
                Case.Sensitive,
                $"OPEN-{number} must cite the record of why its run was refused, not only the "
                    + "queue it is in.");

            // The done-bar this front was held to: no silent rows. Every one of the eight ships a
            // documented fallback while it waits, and the row is where a reader looks for it — a
            // row that states a question and no interim treatment reads as an unreported
            // approximation, which FS-00 §3 forbids outright.
            row.ShouldContain(
                "ships",
                Case.Sensitive,
                $"OPEN-{number} must name the fallback that ships while it stays open.");
        }
    }

    [Fact]
    public void The_two_rows_RE_34_owns_are_not_claimed_by_this_front()
    {
        // The exclusion is load-bearing in both directions. RE-128's scope named OPEN-4 and OPEN-10
        // as explicitly excluded because RE-34 owns the joint probe, so a refusal clause appearing
        // on either row means this front's record has been widened to cover a run it never
        // attempted — and the FS would then cite it for two rows it says nothing about.
        foreach (string number in RE34Rows)
        {
            Row(number).ShouldNotContain(
                Record,
                Case.Sensitive,
                $"OPEN-{number} belongs to RE-34's joint probe. {Record} covers eight rows and "
                    + "neither of these two; a citation here would make it vouch for a row it "
                    + "does not discuss.");
        }

        // And the record has to keep saying so, so the boundary survives a later edit to it.
        string record = RepoPaths.Text(Record);

        record.ShouldContain(
            "OPEN-4 and OPEN-10 were not touched",
            Case.Sensitive,
            $"{Record} must keep stating the exclusion it was written under.");
    }

    [Fact]
    public void The_refusal_stays_a_refusal()
    {
        // Nothing else in the tree would notice a reading landing in this file later. It carries no
        // constants, so no double-entry assertion reaches it, and a record that quietly acquired
        // one would be the dev-box answer arriving by another route — with every other test green.
        string record = RepoPaths.Text(Record);

        record.ShouldContain(
            "**Status: none of the eight was run. All eight rows stay open.**",
            Case.Sensitive,
            $"{Record} is the record of a refused run; its status line is what says so.");

        record.ShouldContain(
            "No Excel process was started for it.",
            Case.Sensitive,
            $"{Record} must keep stating that no reading was taken.");

        // The blocker itself, named where a reader can act on it. The rig being uncommissioned is
        // the whole reason these eight rows are open rather than measured, and the record is the
        // only place in the tree that ties the eight to that cause.
        record.ShouldContain(
            "has never been commissioned",
            Case.Sensitive,
            $"{Record} must keep naming the blocker.");

        // Every row the record claims to cover, it has to actually discuss — otherwise the FS's
        // eight citations point at a document that answers fewer.
        foreach (string number in Queued)
        {
            record.ShouldContain(
                $"OPEN-{number} —",
                Case.Sensitive,
                $"{Record} carries no §3 entry for OPEN-{number}, which cites it.");
        }
    }

    [Fact]
    public void Every_repo_path_the_record_cites_exists()
    {
        // A refusal's value is entirely in its citations: it proves nothing itself and instead
        // points at the four places that establish the blocker and at the FS rows that wait on it.
        // A path that has moved turns the record from evidence into a dead end.
        string record = RepoPaths.Text(Record);

        foreach (Match citation in Citation.Matches(record))
        {
            string cited = citation.Value.TrimEnd('.', ',', ';', ':', ')');
            string absolute = RepoPaths.File(cited);

            (File.Exists(absolute) || Directory.Exists(absolute)).ShouldBeTrue(
                $"{Record} cites '{cited}', which does not exist.");
        }

        // The two sibling records are cited by relative link rather than by repo-relative path, so
        // the sweep above cannot see them. They are the precedent this record rests on and the
        // measurement its §3 borrows, so both are named here.
        foreach (string sibling in (string[])[Fs04Refusal, Fs04Measured])
        {
            record.ShouldContain(
                sibling,
                Case.Sensitive,
                $"{Record} must keep citing {sibling}.");

            File.Exists(RepoPaths.File($"docs/internal/oracle-probes/{sibling}")).ShouldBeTrue(
                $"{Record} links {sibling}, which is not in the oracle-probes directory.");
        }
    }

    [Fact]
    public void The_records_claim_about_the_missing_probe_inputs_is_still_true()
    {
        // §4 is the half of this front's work that is NOT blocked on the rig, and it is stated as a
        // fact about the tree rather than as a plan: three of the input ids the FS's own Discovery
        // tasks name do not exist. The moment one is authored, §4 is stale — and §6's step 2 with
        // it — so the authoring commit has to come back here and say so.
        string record = RepoPaths.Text(Record);

        MatchCollection absent = AbsentInput.Matches(record);

        // Read before it is used: a table this regex could not parse would make the loop below pass
        // vacuously, which is the one failure this test cannot afford.
        absent.Count.ShouldBe(
            3,
            $"{Record} §4 should list three absent inputs; the table parsed as {absent.Count}.");

        foreach (Match input in absent)
        {
            string id = "NUM/" + input.Groups["id"].Value;

            Directory.Exists(RepoPaths.Fixture(id)).ShouldBeFalse(
                $"{Record} §4 says {id} is absent, but it now exists. Authoring it is the "
                    + "follow-up §4 and §6 step 2 describe — update both in the same commit, and "
                    + "move the row's own 'the input does not exist yet' clause in FS-02 with them.");
        }

        // The two inputs §3 and §4 rely on existing, which is the other half of the same claim:
        // OPEN-7's fallback is pinned at NUM/date-tokens A30, and OPEN-9's task re-points
        // NUM/locale-lcid's four system-format cases once a measurement exists.
        foreach (string present in (string[])["NUM/date-tokens", "NUM/locale-lcid"])
        {
            Directory.Exists(RepoPaths.Fixture(present)).ShouldBeTrue(
                $"{Record} relies on {present} existing.");
        }

        // And the cardinal, held to the tree rather than to a second copy of itself. FS-02 §18's
        // ledger is censused elsewhere; this is the same number written down again in a document
        // nothing else reads, and the copy is always what drifts.
        Match stated = StatedFixtureCount.Match(record);

        stated.Success.ShouldBeTrue(
            $"{Record} §4 no longer states how many fixture directories the NUM area holds.");

        int.Parse(stated.Groups["count"].Value, System.Globalization.CultureInfo.InvariantCulture)
            .ShouldBe(
                RepoPaths.FixturesIn("NUM").Count(),
                $"{Record} §4's fixture-directory count disagrees with spec/fixtures/NUM/.");
    }

    // ---- helpers ----

    /// <summary>The whole Open-decisions line for one row number.</summary>
    private static string Row(string number)
    {
        string[] rows = [.. RepoPaths.Lines(Fs02)
            .Where(line => OpenLine.Match(line) is { Success: true } match
                && string.Equals(match.Groups["number"].Value, number, StringComparison.Ordinal))];

        return rows.ShouldHaveSingleItem($"FS-02 has no single OPEN-{number} row.");
    }
}
