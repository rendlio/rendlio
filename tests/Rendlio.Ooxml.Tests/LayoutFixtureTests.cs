using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The committed fixtures under <c>spec/fixtures/LAY/</c> and the generator behind them, held to the
/// same bar <see cref="TextFixtureTests"/> and <see cref="ImageFixtureTests"/> hold their areas to:
/// the bytes in the tree are the generator's output, the generator produces them under any culture,
/// and no package carries the omissions desktop Excel refuses.
/// </summary>
/// <remarks>
/// <para>
/// What each workbook is <em>for</em> is asserted in <c>tests/Rendlio.Layout.Tests</c>, where FS-03
/// is implemented. This file asserts only what this project owns: how the package is put together —
/// plus the one input every LAY expectation is keyed to, the Normal font, because a fixture that
/// silently changed it would move every column width in the area at once and the failure would
/// surface as five unrelated arithmetic errors.
/// </para>
/// <para>
/// Without <see cref="The_committed_fixture_still_matches_its_generator"/> the two halves can drift
/// silently in either direction, because <c>FixtureRegeneration</c> writes nothing unless
/// <c>RENDLIO_WRITE_FIXTURES=1</c> is set. Same reasoning as <see cref="TextFixtureTests"/>'s.
/// </para>
/// </remarks>
public sealed class LayoutFixtureTests
{
    /// <summary>The SpreadsheetML main namespace these parts are written in.</summary>
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>One row per fixture the LAY generator knows about.</summary>
    public static TheoryData<string> AllFixtures
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string fixture in LayoutFixtures.All)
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
        File.ReadAllBytes(RepoPaths.FixtureInput(fixture)).ShouldBe(LayoutFixtures.Build(fixture), fixture);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void Every_generator_reproduces_the_committed_bytes_under_any_current_culture(string culture)
    {
        // The reason ParseFixtureTests and TextFixtureTests both give: the test above only ever runs
        // invariant, so a culture-sensitive format inside a generator reaches `main` green and then
        // reds on the first machine that regenerates a fixture under another locale. This
        // generator interpolates a font size, cell references and a stored width into markup —
        // exactly the shape that goes wrong under a comma-decimal locale.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            foreach (string fixture in LayoutFixtures.All)
            {
                File.ReadAllBytes(RepoPaths.FixtureInput(fixture))
                    .ShouldBe(LayoutFixtures.Build(fixture), $"{fixture} under {culture}");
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
    public void Every_committed_package_declares_the_one_Normal_font_the_LAY_expectations_assume(string fixture)
    {
        // FS-03 §2's whole arithmetic is keyed to the Normal font: §2.1 step 2's calibration table
        // is (family, size, bold, italic) → MDW, and one pixel of MDW moves every column in the
        // sheet. So this is read off the committed bytes rather than trusted from the generator —
        // and read through cellStyles, because font 0 being the NORMAL font is what FS-01 §6.1
        // makes it, not merely being the first one listed.
        XElement styles = XmlPart(fixture, "xl/styles.xml");

        styles.Descendants(Main + "cellStyle")
            .Single(style => (string?)style.Attribute("builtinId") == "0")
            .Attribute("xfId")!.Value
            .ShouldBe("0", $"{fixture}: the Normal cell style must resolve to cellStyleXf 0.");

        // Absent or "0" — either way cellStyleXf 0 resolves to font 0 (FS-01 §6.1). Read rather
        // than assumed, because it is the hop that makes the font below the NORMAL one.
        (styles.Descendants(Main + "cellStyleXfs").Single()
                .Elements(Main + "xf").First()
                .Attribute("fontId")?.Value ?? "0")
            .ShouldBe("0", $"{fixture}: the Normal cell style must resolve to font 0.");

        XElement font = styles.Descendants(Main + "fonts").Single().Elements(Main + "font").First();

        font.Element(Main + "name")!.Attribute("val")!.Value.ShouldBe(
            LayoutFixtures.NormalFontName,
            $"{fixture}: the family FS-03 §2.1 step 2's one calibrated row is keyed on.");
        font.Element(Main + "sz")!.Attribute("val")!.Value.ShouldBe(
            LayoutFixtures.NormalFontSizePt.ToString(CultureInfo.InvariantCulture),
            $"{fixture}: the size that row is keyed on.");

        // Regular: the row is (Calibri, 11, regular), and a bold or italic Normal font would miss
        // it and fall through to §2.1 step 3's measurement of a different face.
        font.Element(Main + "b").ShouldBeNull($"{fixture}: the calibrated row is not the bold one.");
        font.Element(Main + "i").ShouldBeNull($"{fixture}: the calibrated row is not the italic one.");
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void No_committed_part_carries_the_empty_sheetViews_desktop_Excel_refuses(string fixture)
    {
        // RE-141 §§3-4. These worksheets are hand-written rather than built from SheetStub, so they
        // do not inherit that fix and need their own pin: CT_SheetViews requiring at least one
        // sheetView is one of the two omissions measured to be enough on its own for Excel to
        // refuse the package.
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
        // The other half of RE-141 §3: the test above stays green on a worksheet that lost its
        // sheetData entirely, which is a package Excel refuses for the reason §3 names second.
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

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_committed_worksheet_states_its_children_in_CT_Worksheets_order(string fixture)
    {
        // CT_Worksheet is a sequence, not a choice, and desktop Excel checks it — a `cols` before
        // `sheetFormatPr` is a repair prompt rather than a parse warning. These parts are written
        // by hand, so the order is this generator's to get right and worth pinning where it is
        // cheap: the alternative is discovering it on the ledger probe run.
        string[] expected = ["dimension", "sheetViews", "sheetFormatPr", "cols", "sheetData"];

        foreach ((string where, XElement root) in XmlParts(fixture))
        {
            if (root.Name != Main + "worksheet")
            {
                continue;
            }

            string[] stated = [.. root.Elements().Select(child => child.Name.LocalName)];

            stated.ShouldBeSubsetOf(expected, $"{where} — unexpected worksheet child");
            stated.Select(name => Array.IndexOf(expected, name))
                .ShouldBeInOrder(SortDirection.Ascending, $"{where} — CT_Worksheet's sequence");
        }
    }

    [Fact]
    public void An_id_the_generator_does_not_know_is_refused()
    {
        // Build's default arm. The switch is the only thing standing between a mistyped id and a
        // zero-byte input.xlsx written over a committed fixture by the regeneration opt-in.
        Should.Throw<ArgumentOutOfRangeException>(() => LayoutFixtures.Build("LAY/no-such-fixture"))
            .ParamName.ShouldBe("fixture");

        // Case matters: the ids are path segments under spec/fixtures, and this repo's checkouts
        // include case-insensitive ones where a wrong-case id would otherwise resolve to a real
        // directory on the write path.
        Should.Throw<ArgumentOutOfRangeException>(() => LayoutFixtures.Build("lay/col-width-mdw"));
    }

    /// <summary>One XML part of a committed fixture, as its root element.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="part">The package-relative part name.</param>
    /// <returns>The part's root element.</returns>
    private static XElement XmlPart(string fixture, string part)
    {
        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(fixture));
        using Stream content = package.GetEntry(part)!.Open();
        return XDocument.Load(content).Root!;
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
