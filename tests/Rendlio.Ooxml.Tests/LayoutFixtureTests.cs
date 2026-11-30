using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Rendlio.Model;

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
/// plus the one input every grid-metric expectation is keyed to, the Normal font, because a fixture that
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
    public static TheoryData<string> AllFixtures => Rows(LayoutFixtures.All);

    /// <summary>One row per FS-03 §2/§3 grid-metric fixture.</summary>
    /// <remarks>
    /// The §5 page-setup fixtures are LAY packages and are held to every package assertion in this
    /// file, but they state four sheets apiece and no grid metric. The theories below that read a
    /// fixture back into the model, and the one that pins the Normal font, are keyed to a single
    /// sheet and to FS-03 §2's arithmetic respectively, so they run over these five; what the §5
    /// pair is <em>for</em> is asserted in <c>tests/Rendlio.Layout.Tests</c>, beside FS-03 §5.
    /// </remarks>
    public static TheoryData<string> GridMetricFixtures => Rows(LayoutFixtures.GridMetrics);

    /// <summary>One theory row per fixture id.</summary>
    /// <param name="fixtures">The ids, in the generator's order.</param>
    /// <returns>The rows.</returns>
    private static TheoryData<string> Rows(IReadOnlyList<string> fixtures)
    {
        var data = new TheoryData<string>();
        foreach (string fixture in fixtures)
        {
            data.Add(fixture);
        }

        return data;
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
    [MemberData(nameof(GridMetricFixtures))]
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
            $"{fixture}: the family every LAY fixture's calibration-table row is keyed on.");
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
        //
        // Every child any part of the LAY generator emits, as a subsequence of CT_Worksheet's own:
        // the grid-metric fixtures state dimension..sheetData, the §5 pair adds sheetPr in front
        // and the print tail behind, and the §10 fixture adds `picture` — which the schema puts
        // after the print tail, at the very end of the sequence beside `drawing`. Listing them all
        // is what lets one assertion cover every fixture — a member any of them stops emitting
        // still has to appear in the right place.
        string[] expected =
        [
            "sheetPr", "dimension", "sheetViews", "sheetFormatPr", "cols", "sheetData",
            "printOptions", "pageMargins", "pageSetup", "picture",
        ];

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

    [Theory]
    [MemberData(nameof(GridMetricFixtures))]
    public void Every_committed_fixture_reads_back_as_the_sheetFormatPr_the_LAY_expectations_assume(
        string fixture)
    {
        // The bridge nothing else crosses. FS-03's expectations are written twice over in
        // tests/Rendlio.Layout.Tests — once against the raw markup, once against a hand-built model
        // — and this reader sits between the two halves without either of them running it, because
        // that project does not reference Rendlio.Ooxml. So a reader that dropped @zeroHeight, or
        // read @defaultColWidth into @baseColWidth's member, would leave both halves green while
        // every LAY fixture asserted nothing whatever about the file it names.
        //
        // Every other fixture area already crosses it exactly this way — CellTypesFixtureTests,
        // DateSystemFixtureTests, CfBlocksFixtureTests, FormulaCachedFixtureTests all read their
        // committed input through WorksheetRun.BuildFile. LAY was the one that did not.
        WorksheetRunResult run = WorksheetRun.BuildFile(RepoPaths.FixtureInput(fixture));

        run.Fault.ShouldBeNull(fixture);
        run.Only.Sheet.Format.ShouldBe(ExpectedFormat(fixture), fixture);
    }

    [Theory]
    [MemberData(nameof(GridMetricFixtures))]
    public void Every_committed_fixture_reads_back_as_the_cols_spans_the_LAY_expectations_assume(
        string fixture)
    {
        // Document order is the assertion, not incidental to it. FS-03 §2.4 step 1's tie-break is
        // "last in document order wins" and the builder implements it by stamping the spans in list
        // order, so Sheet.Columns being the file's order (FS-01 §4.1) is load-bearing: a reader
        // that sorted the spans by @min, merged the overlap, or dropped the width="0" one would
        // move two columns of col-hidden-outline with nothing anywhere going red.
        WorksheetRunResult run = WorksheetRun.BuildFile(RepoPaths.FixtureInput(fixture));

        run.Fault.ShouldBeNull(fixture);
        run.Only.Sheet.Columns
            .Select(span => (span.Min, span.Max, span.WidthChars, span.Hidden, span.OutlineLevel))
            .ShouldBe(ExpectedSpans(fixture), fixture);
    }

    [Theory]
    [MemberData(nameof(GridMetricFixtures))]
    public void Every_committed_fixture_reads_back_as_the_row_entries_the_LAY_expectations_assume(
        string fixture)
    {
        // Ascending and sparse (FS-01 §4.1), which the grid builder's forward cursor leans on the
        // same way the column pass leans on document order. And sparse is the whole of row-heights:
        // rows 4 and 6 must be ABSENT from the model, because @zeroHeight's entire effect is on
        // rows that have no entry — a reader that materialised them would make the fixture's
        // subject unobservable while every assertion about it still passed.
        WorksheetRunResult run = WorksheetRun.BuildFile(RepoPaths.FixtureInput(fixture));

        run.Fault.ShouldBeNull(fixture);
        run.Only.Sheet.Rows
            .Select(row => (row.Index1, row.HeightPt, row.Hidden, row.CustomHeight))
            .ShouldBe(ExpectedRows(fixture), fixture);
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

    /// <summary>
    /// The <c>sheetFormatPr</c> FS-03's expectations for a fixture assume, as the model carries it.
    /// </summary>
    /// <remarks>
    /// Spelled as literals rather than derived from <see cref="LayoutFixtures"/>'s constants on
    /// purpose: an expectation that reads the generator's own numbers moves whenever the generator
    /// does, which is the one thing it exists not to do. These are the same four values
    /// <c>SheetGridTests</c> hands the builder.
    /// </remarks>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The expected defaults.</returns>
    private static SheetFormat ExpectedFormat(string fixture) => fixture switch
    {
        // §2.3 branch 1: the only fixture stating @defaultColWidth, and it must land in that member
        // rather than in @baseColWidth's — the two take different arms of the branch, and 10 read
        // as a base would give 8×… → 75 px where the branch owes 70.
        LayoutFixtures.ColDefaultExplicit =>
            new SheetFormat(15.0, CustomHeight: false, BaseColumnWidth: null, DefaultColumnWidthChars: 10.0, ZeroHeight: false),

        // §3.1's hidden-by-default sheet: the one fixture whose subject is an attribute that was
        // not in the model at all until this front, and whose effect is invisible in the rows.
        LayoutFixtures.RowHeights =>
            new SheetFormat(15.0, CustomHeight: false, BaseColumnWidth: null, DefaultColumnWidthChars: null, ZeroHeight: true),

        // The other three state @defaultRowHeight and nothing else — which for col-default-base is
        // the entire fixture: §2.3 branch 2 is chosen by both column members being null.
        _ => new SheetFormat(15.0, CustomHeight: false, BaseColumnWidth: null, DefaultColumnWidthChars: null, ZeroHeight: false),
    };

    /// <summary>
    /// The <c>cols/col</c> spans FS-03's expectations for a fixture assume, in document order.
    /// </summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The expected spans as (min, max, width, hidden, outline level).</returns>
    private static (int Min, int Max, double? Width, bool Hidden, int OutlineLevel)[] ExpectedSpans(
        string fixture) => fixture switch
        {
            // §2.2's worked example, as the exact double the formula is stated at: 10.7109375 is
            // 2742/256, so it survives a round trip through a decimal literal — but only the reader
            // can say whether the file's digits reached the model unrounded, and 75 px is what
            // depends on it.
            LayoutFixtures.ColWidthMdw => [(1, 1, 10.7109375, false, 0)],

            // §2.4's collapsed group and its two overlap cases. Six spans, and the last three are
            // the tie-break: the wide 255 covers E and F first, then E is narrowed to width="0" and
            // F given an ordinary 12. Both later spans must survive, in this order, or the
            // last-wins rule has nothing to act on.
            LayoutFixtures.ColHiddenOutline =>
            [
                (1, 1, 12.0, false, 0),
                (2, 3, 12.0, true, 1),
                (4, 4, 12.0, false, 0),
                (5, 6, 255.0, false, 0),
                (5, 5, 0.0, false, 0),
                (6, 6, 12.0, false, 0),
            ],

            // The two default-width fixtures state no `cols` at all, which is what keeps a stated
            // width from shadowing the derivation each of them is about.
            _ => [],
        };

    /// <summary>The <c>row</c> entries FS-03's expectations for a fixture assume, ascending.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The expected rows as (index, height, hidden, customHeight).</returns>
    private static (int Index, double? Height, bool Hidden, bool CustomHeight)[] ExpectedRows(
        string fixture) => fixture switch
        {
            // §3.1's five rules. Rows 4 and 6 are absent by design and must stay absent; row 5
            // states BOTH @hidden and @ht="40", so the model has to carry the height the builder
            // then overrides — an entry that arrived with no height would satisfy §3.1's hidden
            // rule for the wrong reason.
            LayoutFixtures.RowHeights =>
            [
                (1, 30.0, false, true),
                (2, 24.0, false, false),
                (3, null, false, false),
                (5, 40.0, true, false),
            ],

            // The four column fixtures carry one row stating no height of its own, so that a
            // derived row height cannot be mistaken for a stated one.
            _ => [(1, null, false, false)],
        };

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
