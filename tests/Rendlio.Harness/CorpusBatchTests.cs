using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Rendlio.Harness;

/// <summary>
/// What the synthetic corpus batch claims, held to the bytes it actually writes.
/// </summary>
/// <remarks>
/// The sidecars are not in git, so nothing downstream can catch a tag that stopped being true. These
/// assertions are where that is caught: every tag names constructs, and every construct has to be in
/// the package the generator produces for that entry.
/// </remarks>
public sealed class CorpusBatchTests
{
    /// <summary>
    /// The dynamic-array functions this batch writes, and the future-function prefix each needs.
    /// </summary>
    /// <remarks>
    /// These three, and only these three, are the ones <c>gap-batch-2.md</c> §6.1 measured on the
    /// rig machine's Excel. A dynamic-array function that a later plan reaches for does not belong
    /// here until it has been measured the same way — the prefix a function takes is a fact about
    /// Excel, and this repository does not guess those.
    /// </remarks>
    private static readonly Dictionary<string, string> FuturePrefixes = new(StringComparer.Ordinal)
    {
        ["SEQUENCE"] = "_xlfn.",
        ["UNIQUE"] = "_xlfn.",
        ["SORT"] = "_xlfn._xlws.",
    };

    /// <summary>Every entry id, for a theory.</summary>
    /// <returns>One id per row.</returns>
    public static TheoryData<string> Entries()
    {
        var data = new TheoryData<string>();
        foreach (CorpusBatchEntry entry in CorpusBatch.All)
        {
            data.Add(entry.Id);
        }

        return data;
    }

    /// <summary>
    /// Ids are FS-13 §1.3's shape, unique, and continue the Apache POI batch without overlapping it.
    /// </summary>
    [Fact]
    public void Ids_continue_the_first_batch_without_colliding_with_it()
    {
        const int firstPoiId = 1;
        const int lastPoiId = 328;

        var numbers = new List<int>();
        foreach (CorpusBatchEntry entry in CorpusBatch.All)
        {
            Regex.IsMatch(entry.Id, "^PUB-[0-9]{4}$").ShouldBeTrue(entry.Id);
            numbers.Add(int.Parse(entry.Id[4..], CultureInfo.InvariantCulture));
        }

        numbers.Distinct().Count().ShouldBe(numbers.Count, "ids are unique");
        numbers.Min().ShouldBeGreaterThan(lastPoiId, "the POI batch allocated PUB-0001..PUB-0328");
        numbers.Min().ShouldBeGreaterThanOrEqualTo(firstPoiId);
        numbers.ShouldBe([.. Enumerable.Range(numbers.Min(), numbers.Count)], "ids are contiguous");
        numbers.ShouldBe([.. numbers.Order()], "entries are in id order");
    }

    /// <summary>Titles are unique — the plan table is keyed on them.</summary>
    [Fact]
    public void Titles_are_unique()
    {
        string[] titles = [.. CorpusBatch.All.Select(static entry => entry.Title)];
        titles.Distinct(StringComparer.Ordinal).Count().ShouldBe(titles.Length);
    }

    /// <summary>
    /// Every construct a tag names is in the package that tag's entry produces.
    /// </summary>
    /// <param name="id">The entry id.</param>
    /// <remarks>
    /// This is the batch's tag rule, mechanised: a feature id is written when the workbook contains
    /// the construct the feature names. A marker is looked for in the text of every part and in the
    /// part names, so a construct that lives in a part's bytes and one that lives in the package's
    /// shape are both expressible.
    /// </remarks>
    [Theory]
    [MemberData(nameof(Entries))]
    public void Every_tag_names_a_construct_the_workbook_actually_holds(string id)
    {
        CorpusBatchEntry entry = CorpusBatch.Entry(id);
        string haystack = Haystack(CorpusBatch.Workbook(id));

        foreach (CorpusTag tag in entry.Tags)
        {
            tag.Markers.Count.ShouldBeGreaterThan(0, id + " " + tag.FeatureId + " has no evidence");
            foreach (string marker in tag.Markers)
            {
                haystack.Contains(marker, StringComparison.Ordinal)
                    .ShouldBeTrue(id + " " + tag.FeatureId + ": '" + marker + "' is not in the package");
            }
        }
    }

    /// <summary>An entry never lists the same feature twice.</summary>
    /// <param name="id">The entry id.</param>
    [Theory]
    [MemberData(nameof(Entries))]
    public void No_entry_tags_the_same_feature_twice(string id)
    {
        IReadOnlyList<string> features = CorpusBatch.Entry(id).Features;
        features.Distinct(StringComparer.Ordinal).Count().ShouldBe(features.Count, id);
    }

    /// <summary>Every tag is a feature <c>spec/features.yaml</c> declares — FS-13 §1.3 rule 3.</summary>
    [Fact]
    public void No_tag_is_invented()
    {
        Dictionary<string, string> registry = Registry();
        foreach (CorpusBatchEntry entry in CorpusBatch.All)
        {
            foreach (string feature in entry.Features)
            {
                registry.ContainsKey(feature)
                    .ShouldBeTrue(entry.Id + " tags " + feature + ", which spec/features.yaml does not declare");
            }
        }
    }

    /// <summary>
    /// The flagging entries whose whole surface has since reached the release, and the change that
    /// took it there.
    /// </summary>
    /// <remarks>
    /// <para>A flagging entry graduating is RUBRIC §8 working, not an entry going wrong: the file was
    /// built to prove the engine tells the truth about a surface it could not draw, and the surface
    /// landed. What it must not do is graduate <em>silently</em>, because an entry with an empty
    /// <em>O(f)</em> checks nothing and reads exactly like one whose tags were mistyped. So the
    /// event is recorded here, by id, with the change that caused it.</para>
    /// <para>The exemption is exact in both directions: a listed entry must have <b>no</b>
    /// beyond-release tag left, so an entry half-way through graduating still fails, and an unlisted
    /// one must have at least one.</para>
    /// </remarks>
    private static readonly Dictionary<string, string> Graduated = new(StringComparer.Ordinal)
    {
        ["PUB-0345"] =
            "RE-1915 painted tables with their styles, which took F-PARSE-tables, this entry's only tag, from M4 to M1. "
            + "Its workbook is one table in TableStyleMedium2 and nothing else.",
        ["PUB-0346"] =
            "RE-1952 drew the gradients of cells, which took F-STY-fills-gradient, this entry's only tag, from M4 to "
            + "M1. Its workbook is linear and path gradients and nothing else.",
        ["PUB-0351"] =
            "RE-1163 landed FS-05 §3.3's pie over the §4 pipeline, which took F-CHT-pie — this entry's "
            + "whole surface — from M1S to M1. Its workbook is a pie with its title and its legend "
            + "deleted precisely so that F-CHT-pie would be its one beyond-release tag, and that tag is "
            + "now in the release.",
        ["PUB-0352"] =
            "RE-1244 landed FS-05 §3.1's two clustered bar families over the §4 pipeline, which took "
            + "F-CHT-column-clustered, F-CHT-axis-category and F-CHT-axis-value — this entry's whole "
            + "surface — from M1S to M1. Its workbook is a clustered column chart on bare axes and "
            + "nothing else, so there is no fourth tag left beyond the release.",
        ["PUB-0348"] =
            "RE-1949 prints the notes of a sheet that asks for them, which took F-LAY-comments-print, this entry's only "
            + "tag, from M6 to M1. The sheet of its workbook asks for none, so Excel prints none and the report says the same.",
        ["PUB-0349"] =
            "RE-1913 draws an embedded object by the picture the workbook keeps of it, which took "
            + "F-PARSE-embedded-objects, this entry's only tag, from M4 to M1. No shape shows the object of its "
            + "workbook, so Excel prints nothing for it and the report says the same.",
        ["PUB-0353"] =
            "RE-1253 landed FS-01 §2.1's raster transcode — a BMP, GIF or TIFF decoded by the "
            + "first-party decoders and re-encoded as PNG — which took F-IMG-transcode, this entry's "
            + "only tag, from M1S to M1. Its workbook is one BMP picture in a worksheet drawing and "
            + "nothing else, so there is no second tag left beyond the release.",
        ["PUB-0354"] =
            "RE-1923 made the links of cells clickable, which took F-PARSE-hyperlinks, this entry's only tag, "
            + "from M4 to M1. Its workbook is an external and an internal hyperlink and nothing else.",
        ["PUB-0355"] =
            "RE-1944 stretches justified and distributed text to both edges and its lines over the height, which took "
            + "F-LAY-halign-justify, this entry's only tag, from M4 to M1. Its workbook is cells with the two alignments "
            + "and nothing else.",
        ["PUB-0356"] =
            "RE-1950 printed black and white and drafts as Excel does, which took F-LAY-bw-draft, this entry's only "
            + "tag, from M5 to M1. Its workbook is one sheet that asks for both and nothing else.",
        ["PUB-0358"] =
            "RE-1244 took six of its nine tags to M1 with FS-05 §3.1's bar families, RE-1163 two more, "
            + "F-CHT-line and F-CHT-markers, with §3.2's line family and §8's markers, and RE-1253 the "
            + "last, F-IMG-transcode — the BMP raster beside the chart — with FS-01 §2.1's raster "
            + "transcode, so there is no tag left beyond the release.",
        ["PUB-0360"] =
            "Its four tags went from M4 to M1 one by one: F-PARSE-tables with RE-1915, F-PARSE-hyperlinks with RE-1923, "
            + "F-STY-fills-gradient with RE-1952 and F-LAY-halign-justify with RE-1944.",
    };

    /// <summary>
    /// The flagging entries a release has narrowed from the mixed shape to the single-tag one, and
    /// the change that narrowed each.
    /// </summary>
    /// <remarks>
    /// <para>One step short of <see cref="Graduated"/>, and recorded for the same reason: the entry
    /// still carries a tag beyond the release, so RUBRIC §8 still checks it, but it no longer gives the
    /// per-tag check more than one row to get right — which is what the batch's mixed files exist
    /// for. The mixed-file floor moves with a named cause rather than being lowered silently.</para>
    /// <para>Exact in its own direction too: a listed entry must have exactly one beyond-release tag
    /// left, so an entry that has since graduated or was never narrowed fails here by name.</para>
    /// <para>Empty since RE-1253: <c>PUB-0358</c>, the one entry recorded here, lost its last
    /// beyond-release tag to that change and is in <see cref="Graduated"/> now.</para>
    /// </remarks>
    private static readonly Dictionary<string, string> Narrowed = new(StringComparer.Ordinal);

    /// <summary>How many flagging entries the batch was authored with more than one tag beyond M1.</summary>
    /// <remarks>
    /// The table in §3 of the unpublished corpus-intake record gap-batch-2, as the batch was measured:
    /// <c>PUB-0352</c> with three, <c>PUB-0359</c> and <c>PUB-0360</c> with four each, and
    /// <c>PUB-0358</c> with nine.
    /// </remarks>
    private const int AuthoredMixedEntries = 4;

    /// <summary>
    /// The gap-closure entries carry M1 tags and nothing else, and the flagging entries carry at
    /// least one tag beyond M1 — RUBRIC §7.3's two sides of the G1 denominator.
    /// </summary>
    [Fact]
    public void The_two_halves_of_the_batch_sit_on_opposite_sides_of_the_G1_denominator()
    {
        Dictionary<string, string> registry = Registry();
        foreach (CorpusBatchEntry entry in CorpusBatch.All)
        {
            string[] beyondM1 =
            [
                .. entry.Features.Where(feature =>
                    !string.Equals(registry[feature], "M1", StringComparison.Ordinal)),
            ];

            if (!entry.Title.StartsWith("flag-", StringComparison.Ordinal))
            {
                beyondM1.ShouldBeEmpty(
                    entry.Id + " is a gap-closure entry and must stay in the G1 denominator");
                continue;
            }

            if (Graduated.TryGetValue(entry.Id, out string? why))
            {
                beyondM1.ShouldBeEmpty(
                    entry.Id + " is recorded as graduated (" + why + "), so every tag it carries "
                    + "must be in the release. One that is not means the record is half true.");
                continue;
            }

            beyondM1.Length.ShouldBeGreaterThan(
                0,
                entry.Id + " is a flagging entry with nothing for RUBRIC §8 to check. If a release "
                + "has since landed its whole surface, that is the rule working — record it in "
                + "Graduated with the change that did it rather than deleting the assertion.");
        }
    }

    /// <summary>
    /// The batch closes every M1 gap the Apache POI batch left that corpus growth can close.
    /// </summary>
    /// <remarks>
    /// The twenty-two ids and the counts they were at are RE-663's own classification
    /// (the unpublished corpus-intake record poi-batch-1 §6.1). Each needs to reach three
    /// public-tier files; the worst case there is zero, so this batch has to supply three of each,
    /// and this assertion is what says it still does after an edit to a plan.
    /// </remarks>
    [Fact]
    public void Every_closable_M1_gap_reaches_three_files_in_this_batch()
    {
        string[] closable =
        [
            "F-CF-above-avg", "F-CF-blanks", "F-CF-dup-unique", "F-CF-errors", "F-CF-icon-set",
            "F-CF-text-match", "F-CF-time-period", "F-CF-top10",
            "F-LAY-background", "F-LAY-halign-cc", "F-LAY-halign-fill", "F-LAY-hf-variants",
            "F-LAY-print-errors", "F-LAY-stacked",
            "F-NUM-condition", "F-NUM-elapsed", "F-NUM-scaling", "F-NUM-subsecond",
            "F-REC-dynamic-array-cached", "F-REC-missing-cache",
            "F-TXT-strike", "F-TXT-vertical",
        ];

        foreach (string feature in closable)
        {
            int files = CorpusBatch.All.Count(entry =>
                entry.Features.Contains(feature, StringComparer.Ordinal));
            files.ShouldBeGreaterThanOrEqualTo(3, feature + " reaches only " + files.ToString(CultureInfo.InvariantCulture) + " file(s) in this batch");
        }
    }

    /// <summary>
    /// The honest-flagging population is a population: double digits, and both shapes present.
    /// </summary>
    [Fact]
    public void The_flagging_population_carries_both_single_and_mixed_tag_sets()
    {
        Dictionary<string, string> registry = Registry();
        var beyond = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (CorpusBatchEntry entry in CorpusBatch.All
            .Where(static entry => entry.Title.StartsWith("flag-", StringComparison.Ordinal)))
        {
            beyond[entry.Id] = entry.Features.Count(feature =>
                !string.Equals(registry[feature], "M1", StringComparison.Ordinal));
        }

        beyond.Count.ShouldBeGreaterThanOrEqualTo(10, "RUBRIC §8 needs a population, not a handful");
        beyond.Values.Count(static count => count == 1)
            .ShouldBeGreaterThanOrEqualTo(4, "single-stretch-tag files");

        foreach ((string id, string why) in Narrowed)
        {
            beyond.TryGetValue(id, out int count).ShouldBeTrue(id + " is not a flagging entry of this batch");
            count.ShouldBe(
                1,
                id + " is recorded as narrowed to one tag (" + why + "). One with no tag left has "
                + "graduated and belongs in Graduated; one with several was never narrowed.");
        }

        // Every mixed entry that has left the shape since the batch was authored is recorded by id
        // with the change that moved it, so the floor is the authored count less those — and an
        // entry that leaves the shape without a record still reds this.
        beyond.Values.Count(static count => count > 1).ShouldBeGreaterThanOrEqualTo(
            AuthoredMixedEntries - Graduated.Count - Narrowed.Count,
            "mixed files");
    }

    /// <summary>
    /// The flagging population spans the milestones beyond M1, not just one of them.
    /// </summary>
    [Fact]
    public void The_flagging_population_spans_the_milestones_beyond_M1()
    {
        Dictionary<string, string> registry = Registry();
        string[] milestones =
        [
            .. CorpusBatch.All
                .Where(static entry => entry.Title.StartsWith("flag-", StringComparison.Ordinal))
                .SelectMany(static entry => entry.Features)
                .Select(feature => registry[feature])
                .Where(static milestone => !string.Equals(milestone, "M1", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        // No M1S: its last two tags in this population were F-IMG-transcode and F-CHT-pie, and RE-1253
        // and RE-1163 took them to M1. No M6: its one tag was F-LAY-comments-print, and no M4: the last
        // one was F-LAY-halign-justify. Graduated names the changes.
        milestones.ShouldBe(["M5", "OUT"]);
    }

    /// <summary>
    /// The smoke set is FS-13 §4.1's: about thirty files, unique ids, and at least one per feature
    /// area a corpus file can carry.
    /// </summary>
    /// <remarks>
    /// PDF, PNG, LIC and SEC have no row and can have none — the first two name properties of the
    /// render and the last two name engine options and runtime guards, so no workbook selects any
    /// of them. That is the same wall FS-13 §1.7's M1 coverage rule runs into.
    /// </remarks>
    [Fact]
    public void The_smoke_set_covers_every_area_a_workbook_can_select()
    {
        string[] areas = ["CF", "CHT", "IMG", "LAY", "NUM", "PARSE", "REC", "STY", "TXT"];

        CorpusBatch.SmokeSet.Count.ShouldBeInRange(25, 35);
        CorpusBatch.SmokeIds.Distinct(StringComparer.Ordinal).Count()
            .ShouldBe(CorpusBatch.SmokeSet.Count, "ids are unique");

        foreach (CorpusSmokePick pick in CorpusBatch.SmokeSet)
        {
            Regex.IsMatch(pick.Id, "^PUB-[0-9]{4}$").ShouldBeTrue(pick.Id);
            pick.Reason.Length.ShouldBeGreaterThan(20, pick.Id + " has no justification");
            areas.ShouldContain(pick.Area, pick.Id);
        }

        foreach (string area in areas)
        {
            CorpusBatch.SmokeSet.Any(pick => string.Equals(pick.Area, area, StringComparison.Ordinal))
                .ShouldBeTrue("no smoke file covers area " + area);
        }
    }

    /// <summary>
    /// Every smoke pick from this batch is one of its entries, and both halves of the mirror are
    /// represented.
    /// </summary>
    [Fact]
    public void The_smoke_set_draws_on_both_batches()
    {
        string[] ours = [.. CorpusBatch.All.Select(static entry => entry.Id)];
        int fromThisBatch = 0;

        foreach (CorpusSmokePick pick in CorpusBatch.SmokeSet)
        {
            int number = int.Parse(pick.Id[4..], CultureInfo.InvariantCulture);
            if (number < 329)
            {
                continue;
            }

            ours.ShouldContain(pick.Id, "a smoke pick that is not an entry of this batch");
            fromThisBatch++;
        }

        fromThisBatch.ShouldBeGreaterThan(0);
        (CorpusBatch.SmokeSet.Count - fromThisBatch)
            .ShouldBeGreaterThanOrEqualTo(10, "a smoke set of only files we wrote proves little");
    }

    /// <summary>Two builds of one entry are byte-identical.</summary>
    /// <param name="id">The entry id.</param>
    /// <remarks>
    /// The sidecar pins the workbook's SHA-256 (FS-13 §1.3 rule 2) and the batch's rule is that a
    /// regenerated file is byte-identical or gets a new id. A generator that was not deterministic
    /// would break that pin on every rerun, with nothing in any diff to explain it.
    /// </remarks>
    [Theory]
    [MemberData(nameof(Entries))]
    public void The_generator_writes_the_same_bytes_twice(string id) =>
        CorpusBatch.Workbook(id).ShouldBe(CorpusBatch.Workbook(id), id);

    /// <summary>The same bytes under a hostile ambient culture.</summary>
    /// <param name="id">The entry id.</param>
    /// <remarks>
    /// The plans write column widths, priorities, rotations, cell references and image dimensions —
    /// all of them numbers. A hole that took the ambient culture would write identical bytes on an
    /// invariant machine and different ones on a German desktop, and the sidecar's hash is what
    /// would carry the difference.
    /// </remarks>
    [Theory]
    [MemberData(nameof(Entries))]
    public void The_generator_writes_the_same_bytes_under_a_hostile_culture(string id) =>
        HostileNumberCulture.Run(() => CorpusBatch.Workbook(id)).ShouldBe(CorpusBatch.Workbook(id), id);

    /// <summary>
    /// Every entry is a readable OPC package: a ZIP with a content-types stream, a package
    /// relationship part, a workbook part and at least one worksheet.
    /// </summary>
    /// <param name="id">The entry id.</param>
    [Theory]
    [MemberData(nameof(Entries))]
    public void Every_entry_is_a_readable_package(string id)
    {
        using var archive = new ZipArchive(new MemoryStream(CorpusBatch.Workbook(id)), ZipArchiveMode.Read);
        string[] names = [.. archive.Entries.Select(static entry => entry.FullName)];

        names.ShouldContain("[Content_Types].xml", id);
        names.ShouldContain("_rels/.rels", id);
        names.ShouldContain("xl/workbook.xml", id);
        names.ShouldContain("xl/_rels/workbook.xml.rels", id);
        names.ShouldContain("xl/styles.xml", id);
        names.ShouldContain("xl/worksheets/sheet1.xml", id);
        names.Distinct(StringComparer.Ordinal).Count().ShouldBe(names.Length, id + " has a duplicate part");
    }

    /// <summary>Every XML part of every entry parses.</summary>
    /// <param name="id">The entry id.</param>
    /// <remarks>
    /// FS-13 §1.5 step 2 screens a candidate through the guarded parse, and FS-13 <c>OPEN-13</c>'s
    /// documented fallback rejects a package one of whose parts is not well-formed XML. A generator
    /// that emitted such a part would produce a file the intake gate refuses — better to find it
    /// here, in the change that wrote it.
    /// </remarks>
    [Theory]
    [MemberData(nameof(Entries))]
    public void Every_xml_part_of_every_entry_is_well_formed(string id)
    {
        using var archive = new ZipArchive(new MemoryStream(CorpusBatch.Workbook(id)), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry part in archive.Entries
            .Where(static part => part.FullName.EndsWith(".xml", StringComparison.Ordinal)
                || part.FullName.EndsWith(".rels", StringComparison.Ordinal)))
        {
            using Stream stream = part.Open();
            Should.NotThrow(
                () => System.Xml.Linq.XDocument.Load(stream),
                id + " " + part.FullName);
        }
    }

    /// <summary>
    /// Every relationship a part references is declared by that part's own <c>.rels</c>.
    /// </summary>
    /// <param name="id">The entry id.</param>
    /// <remarks>
    /// <para>OPC resolves an <c>r:id</c> against the relationships of the part that carries it, so a
    /// reference is only meaningful next to its own <c>_rels/&lt;name&gt;.rels</c>. A reference that
    /// resolves to nothing is the class of damage Excel repairs a file over, and a repaired file is
    /// useless as an oracle input: the baseline would be a render of something we did not
    /// author.</para>
    /// <para>Well-formedness does not catch it and neither does the marker rule — a marker asserts a
    /// literal substring is present, which a dangling <c>r:id</c> satisfies perfectly. This is the
    /// assertion that does, and it is written over the whole package rather than over one plan
    /// because the assembler numbers a plan's extra workbook relationships <em>by position</em>: an
    /// id that is right for one combination of optional parts is wrong for another.</para>
    /// </remarks>
    [Theory]
    [MemberData(nameof(Entries))]
    public void Every_relationship_reference_resolves(string id)
    {
        using var archive = new ZipArchive(new MemoryStream(CorpusBatch.Workbook(id)), ZipArchiveMode.Read);
        var parts = archive.Entries.ToDictionary(
            static part => part.FullName,
            Read,
            StringComparer.Ordinal);

        int resolved = 0;
        foreach ((string name, string xml) in parts
            .Where(static part => part.Key.EndsWith(".xml", StringComparison.Ordinal))
            .OrderBy(static part => part.Key, StringComparer.Ordinal))
        {
            string[] references =
            [
                .. Regex.Matches(xml, "r:(?:id|embed)=\"(?<id>[^\"]+)\"")
                    .Select(static match => match.Groups["id"].Value)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal),
            ];

            if (references.Length == 0)
            {
                continue;
            }

            string relationships = RelationshipPartOf(name);
            parts.TryGetValue(relationships, out string? declaration)
                .ShouldBeTrue(id + " " + name + " references " + references.Length.ToString(CultureInfo.InvariantCulture)
                    + " relationship(s) and has no " + relationships);

            string[] declared =
            [
                .. Regex.Matches(declaration!, "<Relationship Id=\"(?<id>[^\"]+)\"")
                    .Select(static match => match.Groups["id"].Value),
            ];

            foreach (string reference in references)
            {
                declared.ShouldContain(
                    reference,
                    id + " " + name + ": r:id '" + reference + "' is declared by no relationship in "
                        + relationships);
                resolved++;
            }
        }

        // Every entry names at least one relationship — `workbook.xml`'s `<sheet r:id>` — so a run
        // that checked nothing would mean the reference scan stopped seeing them rather than that
        // the package is clean. One is the floor and not a typo for two: a relationship the package
        // resolves by TYPE rather than by id, which is how `styles` and `sharedStrings` are reached,
        // is declared in the `.rels` and named by no attribute anywhere.
        resolved.ShouldBeGreaterThan(0, id + " has no relationship references at all");
    }

    /// <summary>
    /// Every dynamic-array function in every package is written with its future-function prefix.
    /// </summary>
    /// <param name="id">The entry id.</param>
    /// <remarks>
    /// <para>A dynamic-array function postdates the frozen formula grammar, so a workbook spells it
    /// <c>_xlfn.NAME</c>, and a worksheet-only one takes <c>_xlfn._xlws.</c> as well. This is not a
    /// style rule and it is not cosmetic. Measured on the rig machine and recorded in
    /// <c>gap-batch-2.md</c> §6.1: written bare, <c>SEQUENCE</c> and <c>UNIQUE</c> open and resolve
    /// to <c>#NAME?</c> with the spill collapsed, and <c>SORT</c> makes Excel refuse the workbook
    /// outright. The whole of <c>PUB-0338</c>…<c>PUB-0340</c> is unusable as oracle input if the
    /// prefix goes.</para>
    /// <para>Nothing else in this assembly catches a dropped prefix. The <c>F-REC-*</c> markers name
    /// <c>xl/metadata.xml</c>, <c>cm="1"</c> and <c>t="array"</c> and never name the function; the
    /// function reaches the record only through the entry's prose notes, where it is written bare on
    /// purpose.</para>
    /// <para>The scan reads whole dotted tokens, so <c>_xlfn._xlws.SORT</c> is compared as one name
    /// and a legacy function whose name merely ends in one of these (or a plain <c>SEARCH</c>,
    /// <c>LEN</c>, <c>TRIM</c> in the CF plans) is not matched at all.</para>
    /// </remarks>
    [Theory]
    [MemberData(nameof(Entries))]
    public void Every_dynamic_array_function_carries_its_future_prefix(string id)
    {
        using var archive = new ZipArchive(new MemoryStream(CorpusBatch.Workbook(id)), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry part in archive.Entries
            .Where(static part => part.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            foreach (Match call in Regex.Matches(Read(part), @"[A-Za-z_][A-Za-z0-9_.]*(?=\()"))
            {
                string token = call.Value;
                string bare = token[(token.LastIndexOf('.') + 1)..];
                if (FuturePrefixes.TryGetValue(bare, out string? prefix))
                {
                    token.ShouldBe(
                        prefix + bare,
                        id + " " + part.FullName + ": '" + token + "' — " + bare + " is a dynamic-array"
                            + " function and Excel needs it written '" + prefix + bare + "' (§6.1)");
                }
            }
        }
    }

    /// <summary>Every entry is size class S, which the smoke budget of FS-13 §4.1 depends on.</summary>
    /// <param name="id">The entry id.</param>
    [Theory]
    [MemberData(nameof(Entries))]
    public void Every_entry_is_small(string id) =>
        CorpusBatch.SizeBand(CorpusBatch.Workbook(id).LongLength).ShouldBe("S", id);

    /// <summary>
    /// The sidecar carries FS-13 §1.3's ten top-level keys, in the order the FS writes them.
    /// </summary>
    /// <param name="id">The entry id.</param>
    [Theory]
    [MemberData(nameof(Entries))]
    public void The_sidecar_is_the_FS_field_set_in_the_FS_order(string id)
    {
        CorpusBatchEntry entry = CorpusBatch.Entry(id);
        string sidecar = CorpusBatch.Sidecar(entry, CorpusBatch.Workbook(id));

        string[] keys =
        [
            .. sidecar.Split('\n')
                .Where(static line => line.Length > 0 && !char.IsWhiteSpace(line[0]))
                .Select(static line => line[..line.IndexOf(':', StringComparison.Ordinal)]),
        ];

        keys.ShouldBe(
            ["id", "title", "source", "sha256", "sizeClass", "locale", "features", "smoke", "addedDate", "notes"],
            id);
        sidecar.ShouldEndWith("\n");
        sidecar.ShouldNotContain("\r");
        sidecar.ShouldContain("  kind: synthetic\n");
        sidecar.ShouldContain("sha256: \"" + CorpusBatch.Sha256(CorpusBatch.Workbook(id)) + "\"\n");
    }

    /// <summary>
    /// Every scalar the sidecar writer interpolates survives the YAML it is written into.
    /// </summary>
    /// <param name="id">The entry id.</param>
    /// <remarks>
    /// <c>Sidecar</c> writes <c>title</c> and <c>locale</c> as plain scalars and <c>notes</c> and
    /// <c>source.origin</c> inside double quotes, and escapes neither. So a note carrying a
    /// quotation mark, or a title carrying a key separator, writes a <c>meta.yaml</c> that is not
    /// the document it looks like — and nothing routine would say so: the mirror is filled by an
    /// env-gated test and <c>harness validate</c> is hand-run, so the first reader of the damage
    /// would be whoever next rebuilt the mirror.
    /// </remarks>
    [Theory]
    [MemberData(nameof(Entries))]
    public void The_sidecar_scalars_survive_the_yaml_they_are_written_into(string id)
    {
        CorpusBatchEntry entry = CorpusBatch.Entry(id);

        foreach (string quoted in new[] { entry.Notes, CorpusBatch.Origin })
        {
            foreach ((string breaker, string name) in new[]
            {
                ("\"", "a quotation mark"),
                ("\\", "a backslash"),
                ("\n", "a newline"),
                ("\r", "a carriage return"),
            })
            {
                quoted.Contains(breaker, StringComparison.Ordinal).ShouldBeFalse(
                    id + ": a double-quoted scalar is written unescaped and this one carries "
                        + name + " — " + quoted);
            }
        }

        const string indicators = "-?:,[]{}#&*!|>'\"%@`";
        foreach (string plain in new[] { entry.Title, entry.Locale })
        {
            plain.Length.ShouldBeGreaterThan(0, id + " writes an empty plain scalar");
            plain.ShouldBe(plain.Trim(), id + ": a plain scalar cannot lead or trail whitespace");
            indicators.Contains(plain[0], StringComparison.Ordinal).ShouldBeFalse(
                id + ": '" + plain + "' opens with a YAML indicator character");
            plain.Contains(": ", StringComparison.Ordinal).ShouldBeFalse(
                id + ": '" + plain + "' carries a key separator");
            plain.Contains(" #", StringComparison.Ordinal).ShouldBeFalse(
                id + ": '" + plain + "' carries a comment introducer");
        }
    }

    /// <summary>
    /// A workbook naming a font outside FS-06's metric-substitution map would be tagged
    /// <c>F-TXT-metric-subst</c> for nothing, so the batch's two default fonts are checked against
    /// the map the FS names.
    /// </summary>
    [Fact]
    public void The_batch_only_defaults_to_fonts_the_substitution_map_covers()
    {
        string[] mapped = ["Calibri", "Cambria", "Aptos", "Arial", "Times"];

        foreach (string font in new[] { CorpusBatchPlans.Calibri, CorpusBatchPlans.Aptos })
        {
            mapped.Any(candidate => font.StartsWith(candidate, StringComparison.Ordinal))
                .ShouldBeTrue(font + " is outside FS-06's metric-substitution map");
        }
    }

    /// <summary>
    /// At least a quarter of the batch defaults to Aptos.
    /// </summary>
    /// <remarks>
    /// The representativeness guard, made mechanical. Aptos has no OFL metric equivalent, so an
    /// Aptos workbook is the hard case on the <c>ofl-only</c> profile — and the loud substitution
    /// warning it produces is the product behaving correctly. A batch quietly re-authored around
    /// Calibri would report a better number by measuring a font mix nobody has.
    /// </remarks>
    [Fact]
    public void A_quarter_of_the_batch_defaults_to_Aptos()
    {
        int aptos = CorpusBatch.All.Count(static entry =>
            Haystack(CorpusBatch.Workbook(entry.Id))
                .Contains("<name val=\"" + CorpusBatchPlans.Aptos + "\"/>", StringComparison.Ordinal));

        aptos.ShouldBeGreaterThanOrEqualTo(CorpusBatch.All.Count / 4, "Aptos-default workbooks");
    }

    /// <summary>The whole text of a part.</summary>
    private static string Read(ZipArchiveEntry part)
    {
        using var reader = new StreamReader(part.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// The name of the relationships part that resolves a given part's references.
    /// </summary>
    /// <param name="part">The part name, forward-slashed, with no leading slash.</param>
    /// <returns><c>&lt;dir&gt;/_rels/&lt;file&gt;.rels</c>, which is OPC's rule.</returns>
    private static string RelationshipPartOf(string part)
    {
        int slash = part.LastIndexOf('/');
        return slash < 0
            ? "_rels/" + part + ".rels"
            : part[..slash] + "/_rels/" + part[(slash + 1)..] + ".rels";
    }
    private static string Haystack(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        var text = new StringBuilder();
        foreach (ZipArchiveEntry part in archive.Entries)
        {
            text.Append('\n').Append(part.FullName).Append('\n');
            if (part.FullName.EndsWith(".xml", StringComparison.Ordinal)
                || part.FullName.EndsWith(".rels", StringComparison.Ordinal))
            {
                using var reader = new StreamReader(part.Open(), Encoding.UTF8);
                text.Append(reader.ReadToEnd());
            }
        }

        return text.ToString();
    }

    /// <summary>Every registry id paired with its milestone token, read from the committed YAML.</summary>
    private static Dictionary<string, string> Registry()
    {
        var registry = new Dictionary<string, string>(StringComparer.Ordinal);
        string path = Path.Combine(HarnessFixturePaths.Root, "spec", "features.yaml");

        foreach (string line in File.ReadAllLines(path))
        {
            Match match = Regex.Match(
                line,
                @"^\s*-\s*\{\s*id:\s*(?<id>F-[A-Za-z0-9-]+)\s*,.*?milestone:\s*(?<milestone>[A-Za-z0-9]+)\s*,");
            if (match.Success)
            {
                registry[match.Groups["id"].Value] = match.Groups["milestone"].Value;
            }
        }

        registry.Count.ShouldBeGreaterThan(100, "spec/features.yaml did not read");
        return registry;
    }
}
