using System.Globalization;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The FS-12 side of the OPEN-2 calibration. <see cref="CompressionRatioFloorTests"/> pins the
/// measurement and the guard's arithmetic against the shipped limits; nothing pinned the module
/// text that publishes them. FS-12 §5 calls itself "the single source of truth for every
/// quantitative limit in Rendlio" and §3.1 states the false-positive-free window normatively —
/// both are claims this branch rewrote, and both were verifiable only by reading prose.
/// </summary>
/// <remarks>
/// Same shape as <see cref="SandboxPolicyContractTests"/>: assert the FS module and the code
/// still say the same thing, so an edit to either one alone fails a gate instead of leaving a
/// normative document quietly describing a build that no longer exists.
/// </remarks>
public sealed class Fs12RatioContractTests
{
    private const string Fs12 = "docs/FS/FS-12-security-hostile-files.md";

    private static int ShippedCap => ResourceLimits.Defaults.MaxCompressionRatio;

    /// <summary>
    /// Limits under which only the ratio counter can fire, so a verdict is the ratio
    /// arithmetic's and nothing else's.
    /// </summary>
    private static ResourceLimits RatioOnlyLimits => ResourceLimits.Defaults with
    {
        MaxEntryUncompressed = long.MaxValue,
        MaxUncompressedTotal = long.MaxValue,
    };

    [Fact]
    public void The_canonical_registry_publishes_the_cap_and_the_floor_the_code_ships()
    {
        // ResourceLimitsTests.Defaults_are_the_FS12_table pins the code against literals copied
        // out of §5 by hand — it never reads the table, so the two drift apart the moment either
        // side is edited alone. This is the direction nothing covered, and this branch is exactly
        // the edit that would have exposed it: one row of §5 and one field of Defaults changed
        // together, with nothing but review standing between them.
        string doc = Doc(Fs12);
        string documented = Cell(Row(Section(doc, "## 5. Resource limits"), "RENDLIO_MAX_COMPRESSION_RATIO"), 4);

        DocumentedRatio(documented).ShouldBe(
            ShippedCap,
            $"FS-12 §5 publishes '{documented}' as the compression-ratio default while "
            + $"ResourceLimits.Defaults.MaxCompressionRatio ships {ShippedCap}");

        // §3.1 step 5 is where the floor is stated in bytes, and it is the number a reader
        // checks the guard's `>` against.
        string floor = ResourceLimits.CompressionRatioFloorBytes.ToString("N0", CultureInfo.InvariantCulture);
        Section(doc, "## 3. Guarded container walk")
            .Contains($"({floor} B)", StringComparison.Ordinal)
            .ShouldBeTrue($"FS-12 §3.1 step 5 no longer states the floor as {floor} B");

        // The threat model states the pair too (T2's Mitigation cell). A cap re-tune that
        // updates the registry and forgets T2 leaves the module contradicting itself.
        string mitigation = Cell(Row(Section(doc, "## 2. Threat model"), "| T2 |"), 5);
        mitigation
            .Contains(string.Create(CultureInfo.InvariantCulture, $"{ShippedCap}:1"), StringComparison.Ordinal)
            .ShouldBeTrue($"FS-12 §2 T2 states '{mitigation}' and §5 ships {ShippedCap}:1");
    }

    [Fact]
    public void The_documented_window_is_the_one_the_guard_actually_admits()
    {
        // FS-12 §3.1 item 3 states the false-positive-free window as [786, 1026] and derives it
        // from two strict-`>` inequalities on an integer ratio. That sentence was wrong at both
        // ends once already (review round 1 caught `[787, 1027]`), and the arithmetic it rests on
        // lives in GuardedPackage, not in the document. Reading the bounds out of the prose and
        // driving the real guard at them makes the claim falsifiable by CI rather than by review.
        string doc = Doc(Fs12);
        string calibration = Section(doc, "## 3. Guarded container walk");
        (int Lower, int Upper) window = DocumentedWindow(calibration);

        ShippedCap.ShouldBeGreaterThanOrEqualTo(window.Lower, "the shipped cap is below FS-12 §3.1's window");
        ShippedCap.ShouldBeLessThanOrEqualTo(window.Upper, "the shipped cap is above FS-12 §3.1's window");

        // The upper edge, at the real guard, over committed bytes — so the outcome depends on the
        // decompressor alone. At the top of the window the bomb must still be refused; one past
        // it, SEC-ratio-bomb stops firing, which is what makes 1027 *outside* the window.
        GuardTripsOnTheBomb(window.Upper).ShouldBeTrue(
            $"FS-12 §3.1 puts {window.Upper} inside the window, but SEC-ratio-bomb escapes there");
        GuardTripsOnTheBomb(window.Upper + 1).ShouldBeFalse(
            $"FS-12 §3.1 puts {window.Upper + 1} outside the window, but the bomb is still refused there");

        // The lower edge is the worst legitimate ratio the same item reports in bold. Its
        // measurement is pinned by CompressionRatioFloorTests; this keeps the two numbers in one
        // paragraph from disagreeing with each other.
        calibration
            .Contains(
                string.Create(CultureInfo.InvariantCulture, $"**{window.Lower}:1**"),
                StringComparison.Ordinal)
            .ShouldBeTrue(
                $"FS-12 §3.1 opens its window at {window.Lower} without reporting {window.Lower}:1 "
                + "as the worst legitimate ratio it was derived from");
    }

    [Fact]
    public void Every_open_decision_carries_a_unique_id_and_one_of_the_three_documented_states()
    {
        // This branch and RE-53 both added an `OPEN-8` row to this table and no gate noticed; it
        // took a rebase conflict to surface. Three later rebases repeated it one number along
        // each time — against RE-52's `OPEN-9`, RE-88's `OPEN-10` and RE-60's `OPEN-11` — so this
        // branch's row is now OPEN-12. An ID is a published cross-reference — SandboxPolicy.cs,
        // PartialOutputScope.cs, TransientLockRetry.cs and two fixture READMEs cite these numbers
        // — so a collision silently redirects a citation to somebody else's decision. Uniqueness
        // is the invariant that was actually violated, four times.
        List<string[]> rows = OpenDecisionRows(Section(Doc(Fs12), "## Open decisions"));

        rows.Count.ShouldBeGreaterThan(1);
        rows.Select(static row => row[1]).ShouldBeUnique();

        // The preamble added by this branch defines the vocabulary and the 5-column shape. A row
        // left in the old three-column form, or carrying a state the preamble does not define,
        // is a row a reader cannot act on. RE-61 converted the same table to 5 columns
        // independently, on a two-word vocabulary (`open` / `resolved <date>`); the merged preamble
        // keeps this branch's three states and adopts RE-61's optional date, which is why the check
        // reads the leading word — see `State`.
        foreach (string[] row in rows)
        {
            row.Length.ShouldBe(
                7,
                $"{row[1]} is not in the `# | State | Owner | Decision | Discovery task` shape §"
                + "\"Reading this table\" documents");

            State(row[2]).ShouldBeOneOf(["open", "measured", "resolved"]);
            row[3].ShouldNotBeNullOrWhiteSpace($"{row[1]} names no owner");
            row[4].ShouldNotBeNullOrWhiteSpace($"{row[1]} states no decision");
        }

        // The two rows this work item is accountable for: OPEN-2 closed, and the residual shape
        // question it spun out still carried rather than dropped.
        State(Cell(rows, "OPEN-2", 2)).ShouldBe("resolved");
        State(Cell(rows, "OPEN-12", 2)).ShouldBeOneOf(["open", "measured", "resolved"]);
    }

    /// <summary>Runs the real guard over the committed ratio bomb at one cap.</summary>
    private static bool GuardTripsOnTheBomb(int cap)
    {
        byte[] container = File.ReadAllBytes(RepoPaths.FixtureInput(HostileFileFactory.RatioBomb));

        using ResourceGovernor governor = GuardedRun.Governor(RatioOnlyLimits with { MaxCompressionRatio = cap });
        using var stream = new MemoryStream(container, writable: false);
        using var package = GuardedPackage.Open(stream, governor);

        OpcPart part = package.Parts.Single(static candidate => candidate.Name == "xl/sharedStrings.xml");

        try
        {
            using (package.OpenPart(part))
            {
            }

            return false;
        }
        catch (ResourceLimitException exception) when (exception.Kind == LimitKind.CompressionRatio)
        {
            return true;
        }
    }

    /// <summary>The `[lower, upper]` interval FS-12 §3.1 item 3 states as the window.</summary>
    private static (int Lower, int Upper) DocumentedWindow(string calibration)
    {
        const string anchor = "The false-positive-free window is";

        int start = calibration.IndexOf(anchor, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"FS-12 §3.1 no longer states '{anchor} …'");

        int open = calibration.IndexOf('[', start);
        int close = calibration.IndexOf(']', open);
        open.ShouldBeGreaterThanOrEqualTo(0, anchor);
        close.ShouldBeGreaterThan(open, anchor);

        string[] bounds = calibration[(open + 1)..close].Split(',');
        bounds.Length.ShouldBe(2, calibration[open..(close + 1)]);

        return (Parse(bounds[0]), Parse(bounds[1]));

        static int Parse(string bound) =>
            int.Parse(bound.Trim(), NumberStyles.None, CultureInfo.InvariantCulture);
    }

    /// <summary>The leading `N` of a `N:1` ratio as an FS table cell spells it.</summary>
    private static int DocumentedRatio(string cell) => int.Parse(
        cell[..cell.IndexOf(':', StringComparison.Ordinal)],
        NumberStyles.None,
        CultureInfo.InvariantCulture);

    // Unpublished maintainer records: this repository does not carry them, so a test that
    // reads one is skipped with this reason rather than left to fail on a missing file.
    private const string Unpublished =
        "Reads an unpublished maintainer record that this repository does not carry.";

    /// <summary>
    /// The discovery record's population-1 table is a dated measurement, not a live view, so a
    /// fixture landing after it is measured is expected and harmless — the run-time gate in
    /// <see cref="CompressionRatioFloorTests"/> covers whatever the tree holds. Staleness in the
    /// other direction is not harmless: a container the record still names but that has been
    /// renamed or deleted makes the evidence cite something that cannot be re-measured. The
    /// snapshot has drifted once per rebase of this branch, four times over, always by additions;
    /// this pins the half that additions cannot cause.
    /// </summary>
    private const string Discovery = "unpublished discovery note OPEN-2-ratio-floor";

    [Fact(Skip = Unpublished)]
    public void The_discovery_record_names_only_fixtures_that_still_exist()
    {
        // Only the measurement table, identified by its width rather than by position: the section
        // also carries prose tables, and one of those is what this assertion caught on its first
        // run. The width is derived from the ladder, so adding a floor moves both together.
        int measurementCells = CompressionRatioProbe.FloorLadder.Count + 7;

        var named = Section(Doc(Discovery), "## Population 1")
            .Split('\n')
            .Where(line => line.StartsWith("| `", StringComparison.Ordinal)
                && line.Split('|').Length == measurementCells)
            .Select(static line => Cell(line, 1).Trim('`'))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // Guards the guard: a rewrite that emptied the table would otherwise satisfy the assertion.
        named.Count.ShouldBeGreaterThan(10);

        named.Where(static label => !Directory.Exists(RepoPaths.Fixture(label)))
            .ShouldBeEmpty("the discovery record names fixtures that no longer exist; re-measure it");
    }

    /// <summary>The cells of every `| OPEN-n |` row of the open-decisions table.</summary>
    private static List<string[]> OpenDecisionRows(string section) =>
        section.Split('\n')
            .Where(static line => line.StartsWith("| OPEN-", StringComparison.Ordinal))
            .Select(static line => line.Split('|').Select(static cell => cell.Trim()).ToArray())
            .ToList();

    /// <summary>
    /// The state word of an open-decisions `State` cell, without the `**bold**` some rows carry and
    /// without the optional resolution date. RE-61 closed OPEN-4 as `resolved 2026-10-03`, and its
    /// own gate (<c>Fs12Open4Tests</c>) requires that date, so the vocabulary is checked on the
    /// leading word rather than the whole cell. An undefined state word still fails.
    /// </summary>
    private static string State(string cell) => cell.Split(' ')[0].Trim('*');

    private static string Cell(List<string[]> rows, string id, int index) =>
        rows.Single(row => row[1] == id)[index];

    private static string Cell(string row, int index)
    {
        string[] cells = row.Split('|');
        cells.Length.ShouldBeGreaterThan(index, row);

        return cells[index].Trim();
    }

    /// <summary>The single table row of <paramref name="section"/> containing <paramref name="needle"/>.</summary>
    private static string Row(string section, string needle) =>
        section.Split('\n').Single(line => line.StartsWith('|') && line.Contains(needle, StringComparison.Ordinal));

    private static string Doc(string relative) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar)));

    private static string Section(string markdown, string heading)
    {
        int start = markdown.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, heading);

        int end = markdown.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);
        return end < 0 ? markdown[start..] : markdown[start..end];
    }
}
