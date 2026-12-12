using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Harness;

/// <summary>
/// The FS-13 §4.1 smoke selection, held to the entries it names.
/// </summary>
/// <remarks>
/// <para>Thirteen of the smoke set's thirty-one rows are not this batch's — they are Apache POI entries
/// from the first batch — and nothing in <see cref="CorpusBatchTests"/> reaches them. That class
/// asserts the shape of a pick (a <c>PUB-nnnn</c> id, an area from the list, a justification long
/// enough to be one) and then, for the ids below <c>PUB-0329</c>, stops: <c>SmokeSet</c> is a table
/// of literals, and a literal that names no file, or the wrong file, satisfies every assertion
/// there is.</para>
/// <para>The evidence to do better is <c>poi-batch-1.json</c>, which records, per entry, the
/// features it was tagged with and its §1.4 size class — the same two fields
/// <c>rebuild-poi-batch-1.ps1</c> writes back into a sidecar — so a claim about a real-world pick
/// can be checked against a record rather than against a mirror that is git-ignored (§1.1)
/// and need not exist in the worktree at all.</para>
/// <para>That record, and the batch summary <c>gap-batch-2.md</c>, are unpublished corpus-intake
/// records this repository does not carry. So the theories below run over this batch's own picks
/// only, and the summary-table test is skipped; the Apache POI picks are checked only where the
/// record is available.</para>
/// <para>What that buys, concretely. The rebuild flags a file by
/// <c>$smoke.ContainsKey($entry.id)</c>, so a mistyped id writes <c>smoke: false</c> on the entry
/// that was meant to be in the set, exits 0 and reports nothing. And an <c>Area</c> the picked file
/// carries no tag for turns §4.1's "one per feature area minimum" into a label: the count comes out
/// right and the area is uncovered.</para>
/// </remarks>
public sealed class CorpusSmokeSetTests
{
    /// <summary>
    /// Every smoke pick's id that this batch owns, for a theory. The Apache POI picks are left out
    /// because their record is unpublished and this repository does not carry it.
    /// </summary>
    /// <returns>One id per row.</returns>
    public static TheoryData<string> Picks()
    {
        var data = new TheoryData<string>();
        foreach (CorpusSmokePick pick in CorpusBatch.SmokeSet.Where(pick => IsOurs(pick.Id)))
        {
            data.Add(pick.Id);
        }

        return data;
    }

    /// <summary>Every pick names an entry one of the two batch records holds.</summary>
    /// <param name="id">The picked id.</param>
    [Theory]
    [MemberData(nameof(Picks))]
    public void Every_smoke_pick_names_an_entry_that_exists(string id) =>
        FeaturesOf(id).ShouldNotBeNull(
            id + " is in the smoke set and is an entry of neither batch record");

    /// <summary>
    /// Every pick carries a tag in the area it is the set's cover for.
    /// </summary>
    /// <param name="id">The picked id.</param>
    /// <remarks>
    /// FS-13 §4.1 asks the smoke set for one file per feature area. Which areas a file covers is
    /// not a property of the row that picks it — it is the file's <c>features</c> list, and the
    /// registry maps every id in that list to exactly one area. A row whose <c>Area</c> no tag on
    /// its file supports is the same defect as a sidecar tagged with a construct the workbook does
    /// not hold, and this batch's own rule for that (<c>CorpusBatch</c>, "the tag rule") is that
    /// the claim is not written.
    /// </remarks>
    [Theory]
    [MemberData(nameof(Picks))]
    public void Every_smoke_pick_covers_the_area_it_claims(string id)
    {
        CorpusSmokePick pick = Pick(id);
        Dictionary<string, string> areas = Areas();
        IReadOnlyList<string> features = FeaturesOf(id)
            ?? throw new InvalidOperationException(id + " is an entry of neither batch record.");

        string[] cover =
        [
            .. features.Where(feature =>
                areas.TryGetValue(feature, out string? area)
                && string.Equals(area, pick.Area, StringComparison.Ordinal)),
        ];

        string[] carried =
        [
            .. features
                .Select(feature => areas.TryGetValue(feature, out string? area) ? area : "?")
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        cover.Length.ShouldBeGreaterThan(
            0,
            id + " is the smoke set's cover for area " + pick.Area + " and carries no tag in it; "
                + "the areas it does carry are " + string.Join(", ", carried));
    }

    /// <summary>
    /// Every pick is in a size band the §4.1 budget can afford.
    /// </summary>
    /// <param name="id">The picked id.</param>
    /// <remarks>
    /// §4.1 runs every smoke file through the full pipeline on both profiles inside ten minutes.
    /// That budget is not measurable on a build with no layout stage and no output stage, so the
    /// input side is what can be held: <c>S</c> or <c>M</c>, which is the bound the selection was
    /// made under. All thirty-one are <c>S</c> today, and an <c>M</c> pick is a legitimate choice
    /// rather than a regression — an <c>L</c> one is neither.
    /// </remarks>
    [Theory]
    [MemberData(nameof(Picks))]
    public void Every_smoke_pick_is_in_a_size_band_the_budget_can_afford(string id)
    {
        string[] affordable = ["S", "M"];
        string band = SizeClassOf(id)
            ?? throw new InvalidOperationException(id + " is an entry of neither batch record.");

        affordable.ShouldContain(band, id + " is size class " + band);
    }

    /// <summary>
    /// The batch summary's §4 table is the smoke set, row for row.
    /// </summary>
    /// <remarks>
    /// <para>The selection exists in three places: <see cref="CorpusBatch.SmokeSet"/>, which is the
    /// source; <c>gap-batch-2.json</c>, which <c>CorpusBatchRecord</c> generates from it and
    /// <c>CorpusBatchRegeneration.The_committed_record_is_what_the_generator_writes</c> pins; and
    /// the §4 table of <c>gap-batch-2.md</c>, which is hand-maintained and was pinned by
    /// nothing.</para>
    /// <para>Three of the thirty-one rows had already drifted when this was written — a British
    /// spelling where the code names an XML attribute value, and two justifications that had lost a
    /// clause — and none of it surfaced across three review rounds. The table is the copy a curator
    /// reads, so it is the copy that must not quietly stop being true.</para>
    /// <para>Backticks are stripped before comparing: the markdown decorates ids and attribute
    /// names and the code does not, and that difference is presentation rather than drift.</para>
    /// </remarks>
    [Fact(Skip = HarnessFixturePaths.UnpublishedCorpusRecordSkip)]
    public void The_summary_table_reproduces_the_smoke_set()
    {
        string[] rows =
        [
            .. Section4()
                .Where(static line => line.StartsWith("| `PUB-", StringComparison.Ordinal)),
        ];

        rows.Length.ShouldBe(
            CorpusBatch.SmokeSet.Count,
            "the §4 table has " + rows.Length.ToString(CultureInfo.InvariantCulture) + " rows and the set has "
                + CorpusBatch.SmokeSet.Count.ToString(CultureInfo.InvariantCulture));

        for (int index = 0; index < rows.Length; index++)
        {
            string[] cells =
            [
                .. rows[index].Trim('|').Split('|')
                    .Select(static cell => cell.Replace("`", string.Empty, StringComparison.Ordinal).Trim()),
            ];

            cells.Length.ShouldBe(3, "row " + rows[index]);

            CorpusSmokePick pick = CorpusBatch.SmokeSet[index];
            cells[0].ShouldBe(pick.Id, "§4 table row " + (index + 1).ToString(CultureInfo.InvariantCulture));
            cells[1].ShouldBe(pick.Area, pick.Id + " area");
            cells[2].ShouldBe(pick.Reason, pick.Id + " justification");
        }
    }

    /// <summary>
    /// <c>spec/corpus-sample.json</c> is the smoke set's ids and nothing else.
    /// </summary>
    /// <remarks>
    /// <para>The fourth copy, and the first one outside this front: FS-13 <c>OPEN-20</c> was ruled
    /// on 2026-12-04 (RE-1155) and "the corpus sample" FS-07 §7 and §8 both consume is the
    /// <c>smoke: true</c> set. The ruling put it in a committed file of its own rather than in
    /// <c>spec/harness-config.yaml</c>, because that file's own header calls every value in it a pin
    /// "whose movement is a reviewed procedure" and a thirty-one-id list is data a batch moves, not
    /// a pin a run may not choose.</para>
    /// <para>Committed as an explicit list and not as a derivation, which is what the row asked
    /// for — FS-07 §8 cross-compares the sample's renders on two operating systems, so a definition
    /// that moved as the corpus grew would be a constant that is not one. The cost of an explicit
    /// list is that it can go stale, and that is the whole of what this test stops: the file is
    /// compared against <see cref="CorpusBatch.SmokeIds"/>, which
    /// <see cref="The_summary_table_reproduces_the_smoke_set"/> and
    /// <c>CorpusBatchRegeneration</c> already hold to the other two copies.</para>
    /// <para>Ids only. The area and the justification stay in the three places that already carry
    /// them; a fourth copy of the prose would be a fourth thing to drift, and no consumer of the
    /// sample reads a justification.</para>
    /// <para><strong>Public tier only</strong>, which the <c>tier</c> field states and this test
    /// asserts id by id: FS-13 §1.6 keeps a confidential file out of public CI logs and artefacts,
    /// and FS-07 §8's cross-OS compare publishes a digest derived from every file in the sample.
    /// <c>OPEN-20</c>'s third question, asked and answered.</para>
    /// </remarks>
    [Fact]
    public void The_committed_corpus_sample_is_the_smoke_set()
    {
        string path = Path.Combine(HarnessFixturePaths.Root, "spec", "corpus-sample.json");
        File.Exists(path).ShouldBeTrue(
            "spec/corpus-sample.json is the corpus sample FS-13 OPEN-20 ruled on and FS-07 §7 and §8 "
            + "consume. Deleting it re-opens that row; moving it wants this test moved in the same change.");

        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        JsonElement root = document.RootElement;

        root.GetProperty("schemaVersion").GetInt32().ShouldBe(1);
        root.GetProperty("tier").GetString().ShouldBe(
            "public",
            "FS-13 §1.6 confines the sample to the public tier — OPEN-20's third question");

        string[] ids = [.. root.GetProperty("ids").EnumerateArray().Select(id => id.GetString() ?? string.Empty)];

        ids.ShouldBe(
            CorpusBatch.SmokeIds,
            "spec/corpus-sample.json no longer lists the smoke set. The sample IS the `smoke: true` "
            + "entries (FS-13 OPEN-20, ruled 2026-12-04), so a pick added to or dropped from "
            + "CorpusBatch.SmokeSet moves this file too, in the same change.");

        ids.ShouldAllBe(
            id => id.StartsWith("PUB-", StringComparison.Ordinal),
            "a non-PUB id in the sample would put a confidential file's render digest into a public "
            + "cross-OS compare, which FS-13 §1.6 forbids");
    }

    /// <summary>Every area a row claims is one the registry declares.</summary>
    [Fact]
    public void Every_area_the_smoke_set_names_is_a_registry_area()
    {
        string[] declared = [.. Areas().Values.Distinct(StringComparer.Ordinal)];

        foreach (CorpusSmokePick pick in CorpusBatch.SmokeSet)
        {
            declared.ShouldContain(
                pick.Area,
                pick.Id + " claims area " + pick.Area + ", which spec/features.yaml does not declare");
        }
    }

    /// <summary>
    /// Every area a workbook can select is covered by a pick that carries a tag in it.
    /// </summary>
    /// <remarks>
    /// §4.1's minimum, read off the files rather than off the labels. The nine are the areas a
    /// corpus file can select; <c>PDF</c> and <c>PNG</c> name properties of the render and
    /// <c>LIC</c> and <c>SEC</c> name engine options and runtime guards, so no workbook selects
    /// them and no smoke row can cover them — the same wall §1.7's M1 coverage rule runs into.
    /// </remarks>
    [Fact(Skip = HarnessFixturePaths.UnpublishedCorpusRecordSkip)]
    public void Every_area_a_workbook_can_select_is_covered_by_a_tag()
    {
        string[] selectable = ["CF", "CHT", "IMG", "LAY", "NUM", "PARSE", "REC", "STY", "TXT"];
        Dictionary<string, string> areas = Areas();

        foreach (string area in selectable)
        {
            string[] covering =
            [
                .. CorpusBatch.SmokeSet
                    .Where(pick => (FeaturesOf(pick.Id) ?? []).Any(feature =>
                        areas.TryGetValue(feature, out string? tagged)
                        && string.Equals(tagged, area, StringComparison.Ordinal)))
                    .Select(static pick => pick.Id),
            ];

            covering.Length.ShouldBeGreaterThan(
                0,
                "no smoke file carries a tag in area " + area);
        }
    }

    /// <summary>
    /// The lines of the batch summary's §4 section, heading to next heading.
    /// </summary>
    /// <returns>The section's lines, in document order.</returns>
    /// <remarks>
    /// Scoped to the section rather than scanned over the whole file so that a table added
    /// elsewhere whose first cell happens to be an id cannot join the comparison silently.
    /// </remarks>
    private static IReadOnlyList<string> Section4()
    {
        string path = HarnessFixturePaths.CorpusIntakeRecord("gap-batch-2.md");
        string[] lines = File.ReadAllLines(path);

        int start = Array.FindIndex(
            lines,
            static line => line.StartsWith("## 4. The smoke set", StringComparison.Ordinal));
        start.ShouldBeGreaterThanOrEqualTo(0, "gap-batch-2.md has no section 4 heading");

        int end = Array.FindIndex(
            lines,
            start + 1,
            static line => line.StartsWith("## ", StringComparison.Ordinal));
        if (end < 0)
        {
            end = lines.Length;
        }

        return [.. lines[start..end]];
    }

    /// <summary>The row that picked that id.</summary>
    /// <param name="id">The picked id.</param>
    /// <returns>The row.</returns>
    private static CorpusSmokePick Pick(string id) =>
        CorpusBatch.SmokeSet.First(pick => string.Equals(pick.Id, id, StringComparison.Ordinal));

    /// <summary>Whether this batch owns the entry.</summary>
    /// <param name="id">An entry id.</param>
    /// <returns><c>true</c> when <see cref="CorpusBatch.All"/> holds it.</returns>
    private static bool IsOurs(string id) =>
        CorpusBatch.All.Any(entry => string.Equals(entry.Id, id, StringComparison.Ordinal));

    /// <summary>The features the entry carries, from whichever record holds it.</summary>
    /// <param name="id">An entry id.</param>
    /// <returns>The sidecar's <c>features</c> list, or null when neither record names it.</returns>
    private static IReadOnlyList<string>? FeaturesOf(string id) =>
        IsOurs(id)
            ? CorpusBatch.Entry(id).Features
            : Poi.TryGetValue(id, out PoiEntry? entry) ? entry.Features : null;

    /// <summary>The FS-13 §1.4 band the entry falls in.</summary>
    /// <param name="id">An entry id.</param>
    /// <returns>
    /// The band — re-derived from the bytes for this batch's own entries, and read from the first
    /// batch's record for the rest, whose bytes are not in the repository.
    /// </returns>
    private static string? SizeClassOf(string id) =>
        IsOurs(id)
            ? CorpusBatch.SizeBand(CorpusBatch.Workbook(id).LongLength)
            : Poi.TryGetValue(id, out PoiEntry? entry) ? entry.SizeClass : null;

    /// <summary>Every registry id paired with the area it belongs to, read from the committed YAML.</summary>
    /// <returns>Id to area.</returns>
    private static Dictionary<string, string> Areas()
    {
        var areas = new Dictionary<string, string>(StringComparer.Ordinal);
        string path = Path.Combine(HarnessFixturePaths.Root, "spec", "features.yaml");

        foreach (string line in File.ReadAllLines(path))
        {
            Match match = Regex.Match(
                line,
                @"^\s*-\s*\{\s*id:\s*(?<id>F-[A-Za-z0-9-]+)\s*,\s*area:\s*(?<area>[A-Z]+)\s*,");
            if (match.Success)
            {
                areas[match.Groups["id"].Value] = match.Groups["area"].Value;
            }
        }

        areas.Count.ShouldBeGreaterThan(100, "spec/features.yaml did not read");
        return areas;
    }

    /// <summary>What the first batch's record says about one of its entries.</summary>
    /// <param name="Features">Its sidecar's <c>features</c> list.</param>
    /// <param name="SizeClass">Its FS-13 §1.4 band.</param>
    private sealed record PoiEntry(IReadOnlyList<string> Features, string SizeClass);

    /// <summary>The first batch's entries, by id.</summary>
    private static Dictionary<string, PoiEntry> Poi => FirstBatch.Value;

    /// <summary>The first batch's entries, read on first use only.</summary>
    private static Lazy<Dictionary<string, PoiEntry>> FirstBatch { get; } = new(ReadFirstBatch);

    /// <summary>Reads the first batch's record, an unpublished corpus-intake record.</summary>
    /// <returns>Its entries, by id.</returns>
    private static Dictionary<string, PoiEntry> ReadFirstBatch()
    {
        string path = HarnessFixturePaths.CorpusIntakeRecord("poi-batch-1.json");

        var entries = new Dictionary<string, PoiEntry>(StringComparer.Ordinal);
        using var record = JsonDocument.Parse(File.ReadAllBytes(path));
        foreach (JsonElement entry in record.RootElement.GetProperty("entries").EnumerateArray())
        {
            string[] features =
            [
                .. entry.GetProperty("features").EnumerateArray()
                    .Select(static feature => feature.GetString() ?? string.Empty),
            ];

            entries.Add(
                entry.GetProperty("id").GetString() ?? string.Empty,
                new PoiEntry(features, entry.GetProperty("sizeClass").GetString() ?? string.Empty));
        }

        return entries;
    }
}
