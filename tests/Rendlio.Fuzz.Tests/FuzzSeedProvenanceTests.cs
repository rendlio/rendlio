using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Rendlio.Fuzz.Tests;

/// <summary>
/// FS-12 §14.2 seeds the corpora from <c>spec/fixtures/**</c>, and
/// <c>spec/fuzz-seeds/README.md</c> records where each seed came from so it can be re-derived.
/// These tests make those claims checkable rather than aspirational.
/// </summary>
/// <remarks>
/// <para>A seed that has silently drifted from the fixture it names is worse than an undocumented
/// one: the README's own reproduce-it command would then overwrite it, and whoever ran that
/// command has no way to tell whether the difference was deliberate. Byte-comparing every seed
/// against the part it claims to be turns "provenance" into something the build enforces.</para>
/// <para>It links the two trees the other way round as well. When a <c>spec/fixtures/**</c>
/// workbook is regenerated, the seed derived from it stops matching and this suite says so —
/// which is the moment someone decides whether the corpus should follow.</para>
/// </remarks>
public class FuzzSeedProvenanceTests
{
    /// <summary>README: "Every seed here is under 2 KB." AFL spends its mutation budget per byte.</summary>
    private const long SeedSizeCeilingBytes = 2048;

    /// <summary>One row of the seeds README's provenance table.</summary>
    /// <param name="Seed">Path under <c>spec/fuzz-seeds/</c>.</param>
    /// <param name="Fixture">Repo-relative path of the fixture it came from.</param>
    /// <param name="PartName">The OPC part inside that fixture, or null for the whole container.</param>
    private sealed record SeedOrigin(string Seed, string Fixture, string? PartName);

    /// <summary>
    /// The derivable seeds, mirroring the README table. The two seeds that table calls
    /// hand-authored are not here — they have no fixture to be compared against, and are covered
    /// by the structural tests below instead.
    /// </summary>
    private static readonly SeedOrigin[] Derived =
    [
        new("OoxmlPackage/minimal-workbook.xlsx", "spec/fixtures/PARSE/report-locations-truncate/input.xlsx", null),
        new("OoxmlPackage/traversal-part-names.xlsx", "spec/fixtures/SEC/zip-slip/input.xlsx", null),
        new(
            "WorkbookXml/minimal-workbook.xml",
            "spec/fixtures/PARSE/report-locations-truncate/input.xlsx",
            "xl/workbook.xml"),
        new(
            "SheetXml/minimal-sheet1.xml",
            "spec/fixtures/PARSE/report-locations-truncate/input.xlsx",
            "xl/worksheets/sheet1.xml"),
        new("SheetXml/deep-nesting-sheet1.xml", "spec/fixtures/SEC/deep-xml/input.xlsx", "xl/worksheets/sheet1.xml"),
        new("SheetXml/doctype-sheet1.xml", "spec/fixtures/SEC/xxe/input.xlsx", "xl/worksheets/sheet1.xml"),
    ];

    /// <summary>The seeds the README declares hand-authored, and therefore un-derivable.</summary>
    private static readonly string[] HandAuthored =
    [
        "StylesXml/minimal-styles.xml",
        "SharedStrings/minimal-sharedStrings.xml",
        "CalcChainXml/minimal-calcChain.xml",
        "DrawingXml/minimal-drawing1.xml",
    ];

    /// <summary><see cref="Derived"/> as xUnit sees it.</summary>
    public static TheoryData<string, string, string?> DerivedSeeds
    {
        get
        {
            var data = new TheoryData<string, string, string?>();
            foreach (SeedOrigin origin in Derived)
            {
                data.Add(origin.Seed, origin.Fixture, origin.PartName);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(DerivedSeeds))]
    public void A_derived_seed_is_byte_identical_to_the_fixture_part_it_claims(
        string seed,
        string fixture,
        string? partName)
    {
        byte[] committed = File.ReadAllBytes(SeedPath(seed));
        string fixturePath = RepoTree.Absolute(fixture);

        File.Exists(fixturePath).ShouldBeTrue(
            $"Seed '{seed}' names '{fixture}' as its source, and that fixture is not there.");

        byte[] source = partName is null
            ? File.ReadAllBytes(fixturePath)
            : ReadPart(fixturePath, partName, seed);

        committed.ShouldBe(
            source,
            $"'{RepoTree.SeedsDirectory}/{seed}' no longer matches {fixture}"
                + (partName is null ? string.Empty : $" ({partName})")
                + ". Either re-derive the seed with the command in the seeds README, or — if the "
                + "divergence is deliberate — record it in that README's provenance table and move "
                + "the row out of Derived here.");
    }

    [Fact]
    public void Every_seed_on_disk_is_accounted_for_as_derived_or_hand_authored()
    {
        // The reverse direction. A seed nobody recorded is a seed nobody will dare to change, and
        // this is what stops one being added without its provenance.
        string[] declared = [.. Derived.Select(origin => origin.Seed), .. HandAuthored];

        foreach (FuzzTarget target in FuzzTargets.All)
        {
            foreach (string seed in RepoTree.Seeds(target.Name))
            {
                string relative = target.Name + "/" + Path.GetFileName(seed);

                declared.ShouldContain(
                    relative,
                    $"'{relative}' is a committed seed with no provenance. Add it to the table in "
                        + $"{RepoTree.SeedsDirectory}/README.md and to this test.");
            }
        }
    }

    [Fact]
    public void Every_seed_has_a_row_in_the_seeds_README()
    {
        // The README table is what a human reads before touching the corpus; a seed missing from
        // it is invisible to that reader even though this suite already replays it.
        string readme = File.ReadAllText(RepoTree.Absolute(RepoTree.SeedsDirectory + "/README.md"));

        foreach (FuzzTarget target in FuzzTargets.All)
        {
            foreach (string seed in RepoTree.Seeds(target.Name))
            {
                string name = Path.GetFileName(seed);

                // The cells are inline code: | `SheetXml` | `doctype-sheet1.xml` | … |
                readme.ShouldContain(
                    "`" + name + "`",
                    customMessage: $"'{target.Name}/{name}' has no row in {RepoTree.SeedsDirectory}/README.md.");
            }
        }
    }

    [Fact]
    public void Every_seed_stays_under_the_size_the_README_promises()
    {
        foreach (FuzzTarget target in FuzzTargets.All)
        {
            foreach (string seed in RepoTree.Seeds(target.Name))
            {
                long length = new FileInfo(seed).Length;

                length.ShouldBeLessThan(
                    SeedSizeCeilingBytes,
                    $"'{target.Name}/{Path.GetFileName(seed)}' is "
                        + length.ToString(CultureInfo.InvariantCulture)
                        + " bytes. AFL's mutation budget is spent per byte, and the seeds README "
                        + "caps a seed at 2 KB — a larger input belongs in the fixture tree.");
            }
        }
    }

    [Fact]
    public void The_hand_authored_seeds_are_still_the_only_ones_without_a_fixture()
    {
        // The README promises each of these is replaced as soon as a fixture carrying the real
        // part lands. Nothing forces that to happen, but this keeps the debt countable and fails
        // if a fifth hand-authored seed is added quietly. Four is the number FS-12 §14.2's
        // "seeded from spec/fixtures/**" rule currently cannot deliver: no committed fixture holds
        // an xl/styles.xml a target wants, an xl/calcChain.xml, or any drawing part, and the only
        // xl/sharedStrings.xml in the tree is the ratio bomb the seeds README declines to seed.
        HandAuthored.Length.ShouldBe(4);
        foreach (string seed in HandAuthored)
        {
            File.Exists(SeedPath(seed)).ShouldBeTrue();
        }
    }

    [Fact]
    public void The_corpora_are_excluded_from_end_of_line_conversion()
    {
        // Without this a seed git decides is text has its line endings rewritten on checkout, so
        // the corpus AFL starts from differs between a Windows and a Linux clone and a committed
        // crash may simply not reproduce. `.gitattributes` says as much; this pins it, because the
        // symptom is invisible on the machine that introduces it.
        string attributes = File.ReadAllText(RepoTree.Absolute(".gitattributes"));

        foreach (string tree in new[] { RepoTree.SeedsDirectory, RepoTree.CorpusDirectory })
        {
            Regex
                .IsMatch(attributes, "^" + Regex.Escape(tree) + @"/\*\*\s+-text\s*$", RegexOptions.Multiline)
                .ShouldBeTrue(
                    $"'{tree}/** -text' is missing from .gitattributes, so these bytes are no "
                        + "longer identical on every checkout.");
        }
    }

    /// <summary>Resolves a seed path and asserts it is there.</summary>
    /// <param name="seed">Path relative to <c>spec/fuzz-seeds/</c>.</param>
    /// <returns>The absolute path.</returns>
    private static string SeedPath(string seed)
    {
        string path = RepoTree.Absolute(RepoTree.SeedsDirectory + "/" + seed);
        File.Exists(path).ShouldBeTrue($"Seed '{seed}' is missing — this test names it explicitly.");
        return path;
    }

    /// <summary>Reads one OPC part out of a fixture container.</summary>
    /// <param name="fixturePath">The <c>.xlsx</c> to read.</param>
    /// <param name="partName">The entry name inside it.</param>
    /// <param name="seed">The seed being checked, for the failure message.</param>
    /// <returns>The part's decompressed bytes.</returns>
    private static byte[] ReadPart(string fixturePath, string partName, string seed)
    {
        using ZipArchive archive = ZipFile.OpenRead(fixturePath);
        ZipArchiveEntry entry = archive.GetEntry(partName)
            ?? throw new InvalidOperationException(
                $"Seed '{seed}' claims to be '{partName}' from this fixture, which holds no such "
                    + $"part. Entries: {string.Join(", ", archive.Entries.Select(e => e.FullName))}.");

        using Stream part = entry.Open();
        using var buffer = new MemoryStream();
        part.CopyTo(buffer);
        return buffer.ToArray();
    }
}
