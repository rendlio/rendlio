using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Harness;

/// <summary>
/// The FS-13 §4.1 smoke selection, held to the entries it names.
/// </summary>
/// <remarks>
/// <para>Twelve of the smoke set's thirty rows are not this batch's — they are Apache POI entries
/// from the first batch — and nothing in <see cref="CorpusBatchTests"/> reaches them. That class
/// asserts the shape of a pick (a <c>PUB-nnnn</c> id, an area from the list, a justification long
/// enough to be one) and then, for the ids below <c>PUB-0329</c>, stops: <c>SmokeSet</c> is a table
/// of literals, and a literal that names no file, or the wrong file, satisfies every assertion
/// there is.</para>
/// <para>The evidence to do better is committed. <c>poi-batch-1.json</c> records, per entry, the
/// features it was tagged with and its §1.4 size class — the same two fields
/// <c>rebuild-poi-batch-1.ps1</c> writes back into a sidecar — so a claim about a real-world pick
/// can be checked against the repository rather than against a mirror that is git-ignored (§1.1)
/// and need not exist in the worktree at all.</para>
/// <para>What that buys, concretely. The rebuild flags a file by
/// <c>$smoke.ContainsKey($entry.id)</c>, so a mistyped id writes <c>smoke: false</c> on the entry
/// that was meant to be in the set, exits 0 and reports nothing. And an <c>Area</c> the picked file
/// carries no tag for turns §4.1's "one per feature area minimum" into a label: the count comes out
/// right and the area is uncovered.</para>
/// </remarks>
public sealed class CorpusSmokeSetTests
{
    /// <summary>Every smoke pick's id, for a theory.</summary>
    /// <returns>One id per row.</returns>
    public static TheoryData<string> Picks()
    {
        var data = new TheoryData<string>();
        foreach (CorpusSmokePick pick in CorpusBatch.SmokeSet)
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
    /// made under. All thirty are <c>S</c> today, and an <c>M</c> pick is a legitimate choice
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
    [Fact]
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
        string path = Path.Combine(HarnessRepoPaths.Root, "spec", "features.yaml");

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
    private static Dictionary<string, PoiEntry> Poi { get; } = ReadFirstBatch();

    /// <summary>Reads the first batch's committed record.</summary>
    /// <returns>Its entries, by id.</returns>
    private static Dictionary<string, PoiEntry> ReadFirstBatch()
    {
        string path = Path.Combine(
            HarnessRepoPaths.Root, "docs", "internal", "corpus-intake", "poi-batch-1.json");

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
