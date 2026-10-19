using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The committed fixtures under <c>spec/fixtures/TXT/</c> and the generator behind them, held to
/// the same bar <see cref="ParseFixtureTests"/> and <see cref="ImageFixtureTests"/> hold their
/// areas to: the bytes in the tree are the generator's output, the generator produces them under
/// any culture, and no package carries the two omissions desktop Excel refuses.
/// </summary>
/// <remarks>
/// <para>
/// What each workbook is <em>for</em> is asserted in <c>tests/Rendlio.Text.Tests</c>, where FS-06
/// is implemented — <c>DefaultRowHeightTests</c> walks
/// <c>TXT/metrics-default-row-height</c>'s markup for the Normal font and the absent
/// <c>sheetFormatPr</c> its derivation is keyed to. This file asserts only what this project owns:
/// how the package is put together.
/// </para>
/// <para>
/// Without <see cref="The_committed_fixture_still_matches_its_generator"/> the two halves can
/// drift silently in either direction, because <c>FixtureRegeneration</c> writes nothing unless
/// <c>RENDLIO_WRITE_FIXTURES=1</c> is set: an edit to <see cref="TextFixtures"/> that nobody
/// regenerates leaves a generator describing bytes that are not in the tree, and an edit to the
/// bytes leaves a generator that would undo it on the next regeneration. Only
/// <c>spec/excel-verdicts.json</c>'s sha256 would notice the second, and the plausible response to
/// a moved hash on a checkout with no desktop Excel is to refresh it.
/// </para>
/// </remarks>
public sealed class TextFixtureTests
{
    /// <summary>The SpreadsheetML main namespace these parts are written in.</summary>
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>One row per fixture the TXT generator knows about.</summary>
    public static TheoryData<string> AllFixtures
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string fixture in TextFixtures.All)
            {
                data.Add(fixture);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void The_committed_fixture_still_matches_its_generator(string fixture)
    {
        // The tests read the committed bytes, not freshly generated ones — a self-updating oracle
        // proves nothing. This is what keeps the two from drifting apart silently.
        File.ReadAllBytes(RepoPaths.FixtureInput(fixture)).ShouldBe(TextFixtures.Build(fixture), fixture);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void Every_generator_reproduces_the_committed_bytes_under_any_current_culture(string culture)
    {
        // The same reason ParseFixtureTests gives: the test above only ever runs invariant, so a
        // culture-sensitive format inside a generator reaches `main` green and then reds on the
        // first machine that regenerates a fixture under another locale — a failure whose cause is
        // nowhere in that machine's diff. TXT's generator interpolates a font size and a row
        // number into markup, which is exactly the shape that goes wrong under a comma-decimal or
        // a dotted-digit locale.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            foreach (string fixture in TextFixtures.All)
            {
                File.ReadAllBytes(RepoPaths.FixtureInput(fixture))
                    .ShouldBe(TextFixtures.Build(fixture), $"{fixture} under {culture}");
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_fixture_stays_under_the_size_limit(string fixture)
    {
        // CONTRIBUTING.md: fixture inputs are under 200 KB.
        new FileInfo(RepoPaths.FixtureInput(fixture)).Length.ShouldBeLessThan(200 * 1024, fixture);
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void No_committed_part_carries_the_empty_sheetViews_desktop_Excel_refuses(string fixture)
    {
        // RE-141 §§3-4, the half that was REMOVED there. These worksheets are hand-written rather
        // than built from SheetStub, so they do not inherit that fix and need their own pin: the
        // ledger row for this fixture records an "opens" verdict against a build of Excel nobody
        // re-runs on every commit, and CT_SheetViews requiring at least one sheetView is one of
        // the two omissions measured to be enough on its own for Excel to refuse the package.
        foreach ((string where, XElement root) in XmlParts(fixture))
        {
            foreach (XElement views in root.Descendants(Main + "sheetViews"))
            {
                views.Elements(Main + "sheetView")
                    .ShouldNotBeEmpty($"{where} — CT_SheetViews requires at least one sheetView");
            }
        }
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_committed_worksheet_part_carries_the_one_sheetData_desktop_Excel_requires(string fixture)
    {
        // The other half of RE-141 §3, and the half the fix there ADDED. Pinned separately because
        // the test above stays green on a worksheet that lost its sheetData entirely, which is a
        // package Excel refuses for the reason §3 names second.
        foreach ((string where, XElement root) in XmlParts(fixture))
        {
            if (root.Name != Main + "worksheet")
            {
                continue;
            }

            root.Elements(Main + "sheetData")
                .Count()
                .ShouldBe(1, $"{where} — CT_Worksheet requires exactly one sheetData (RE-141 §3)");
        }
    }

    [Fact]
    public void An_id_the_generator_does_not_know_is_refused()
    {
        // Build's default arm. The switch is the only thing standing between a mistyped id and a
        // zero-byte input.xlsx written over a committed fixture by the regeneration opt-in.
        Should.Throw<ArgumentOutOfRangeException>(() => TextFixtures.Build("TXT/no-such-fixture"))
            .ParamName.ShouldBe("fixture");

        // Case matters: the ids are path segments under spec/fixtures, and this repo's checkouts
        // include case-insensitive ones where a wrong-case id would otherwise resolve to a real
        // directory on the write path.
        Should.Throw<ArgumentOutOfRangeException>(() => TextFixtures.Build("txt/metrics-default-row-height"));
    }

    /// <summary>
    /// Every XML part of a committed fixture, as its root element, read out of the bytes Excel is
    /// handed rather than out of the generator that wrote them.
    /// </summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>A label naming the part, for failure messages, and the part's root element.</returns>
    private static IEnumerable<(string Where, XElement Root)> XmlParts(string fixture)
    {
        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(fixture));

        foreach (ZipArchiveEntry entry in package.Entries)
        {
            if (!entry.FullName.EndsWith(".xml", StringComparison.Ordinal))
            {
                continue;
            }

            using Stream part = entry.Open();
            yield return ($"{fixture}!{entry.FullName}", XDocument.Load(part).Root!);
        }
    }
}
