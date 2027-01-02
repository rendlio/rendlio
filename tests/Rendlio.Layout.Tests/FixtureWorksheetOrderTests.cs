using System.IO.Compression;
using System.Xml.Linq;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Every committed workbook under <c>spec/fixtures</c> states its worksheets in the order its
/// workbook part states their relationships — except the seven this class names.
/// </summary>
/// <remarks>
/// <para><b>What rests on it.</b> Three helpers read a committed fixture by pairing the n-th
/// worksheet-kind sheet with the n-th worksheet relationship, all for the same reason — FS-01 §4.1's
/// <c>Sheet</c> has no member for the <c>r:id</c> that binds them: <c>LayoutFixtureRun.Parse</c>
/// here, <c>Rendlio.Ooxml.Tests</c>' <c>WorksheetRun</c>, and <c>Rendlio.Harness.Cli.Tests</c>'
/// <c>LayoutProbeGeometryTests.Read</c>.
/// The shortcut is sound only while the two orders agree, which is a property of the bytes in this
/// tree rather than of the format — OPC fixes no relationship order — and it is false of every
/// workbook in <see cref="Swapped"/>: <c>CF/defined-name-today</c>, which desktop Excel saved with
/// <c>rId2</c> before <c>rId1</c>, and the thirteen Excel-authored chart probes under
/// <c>CHT/</c> — RE-1163's six M4 probes and RE-1246's seven M6 family probes — which it saved with
/// their relationships scattered further still.</para>
/// <para><b>What does not rest on it.</b> The engine is not in that class: <c>WorkbookIntake</c>
/// binds each part by its own sheet's <c>r:id</c>, so every positional pairing in this repository is
/// test- or tool-side. The one outside <c>tests/</c>, <c>tools/zoo-sweep</c>'s
/// <c>GuardedParseBattery</c>, reads corpus files this census does not walk and is honest about the
/// shortcut on its own terms: it measures that every worksheet part reached the reader, not which
/// sheet received which, so a swapped order costs it nothing. Nor is a helper that pairs
/// positionally over a package the test itself built: <c>Rendlio.Ooxml.Tests</c>'
/// <c>WorksheetReaderContractTests</c> takes <c>Sheets[0]</c> with the first worksheet part, but
/// over <c>TestPackage.WithWorksheetBody</c>'s synthetic one-worksheet bytes, so no committed
/// workbook reaches it. That is why the enumeration above is scoped to the helpers that read this
/// tree rather than to every positional pairing in it — the wider claim would owe a name to every
/// synthetic package a test builds, and none of them is what this census walks.</para>
/// <para><b>Why the exception is a list and not a sentence.</b> A positional pairing over a workbook
/// whose orders disagree throws nothing: it hands each sheet the other's part, and the sheet names
/// in the model still read right, so every assertion that does not turn on which cells a sheet holds
/// stays green. The sentence saying the orders agree went false once already, silently, the day the
/// first Excel-authored two-sheet fixture landed — and the next such fixture would falsify it the
/// same way. Measured here instead, so that it reds — which is what it then did, on the six
/// multi-sheet chart probes RE-1163 landed, each of them a desktop-Excel save like the first.</para>
/// <para><b>What is skipped, and why that hides nothing.</b> A file that is not a zip at all
/// (<c>SEC/not-a-zip</c>, the CFB refusals, the deterministic-run placeholders) and a package
/// carrying no <c>xl/workbook.xml</c> (<c>PARSE/xlsb-refusal</c>) state no sheet order, so they have
/// none that can disagree — and no positional pairing reaches them either, because FS-12 §3's
/// guarded container walk refuses those bytes long before a sheet is matched to a part, which is
/// what those fixtures exist to prove.</para>
/// </remarks>
public sealed class FixtureWorksheetOrderTests
{
    /// <summary>
    /// The committed workbooks whose <c>&lt;sheets&gt;</c> order and worksheet relationships
    /// disagree, as paths under <c>spec/fixtures</c>.
    /// </summary>
    /// <remarks>
    /// What follows from the first entry is written where it is read:
    /// <c>LayoutFixtureRun.Parse</c>'s remarks name the row that walks it mis-paired, <c>CfRun.Of</c>
    /// follows the <c>r:id</c> instead, and
    /// <see cref="DefinedNameTodayFixtureTests.The_relationships_part_lists_the_two_worksheets_in_the_opposite_order_to_sheets"/>
    /// pins the two orders themselves. A workbook added here owes the same three things: what reads
    /// it positionally, what that reader's assertions actually claim, and why the swap leaves them
    /// true.
    /// <para><b>The thirteen <c>CHT</c> entries owe that answer jointly, and it is the same one:
    /// nothing pairs a sheet of one with a part of it by position.</b> Six are RE-1163's M4
    /// Excel-authored chart probes and seven are RE-1246's M6 family probes; desktop
    /// Excel states their worksheet relationships in an order of its own — for the three-sheet
    /// books, <c>rId3 rId2 rId1</c> against a declared <c>rId1 rId2 rId3</c>; for the larger ones,
    /// among them the eighteen-sheet <c>data-labels-defaults</c> and the fourteen-sheet
    /// <c>stacked-groupings</c>, a scatter no two-element swap describes. That is the producer's
    /// choice and not a defect in the fixtures: OPC fixes no relationship order, which is the
    /// premise this whole census rests on.
    /// Of the three helpers the class remarks enumerate, <em>none</em> reaches one of these
    /// workbooks. Each takes a named fixture, and the only <c>CHT</c> fixture named anywhere in
    /// <c>Rendlio.Layout.Tests</c>, <c>Rendlio.Ooxml.Tests</c> or <c>Rendlio.Harness.Cli.Tests</c>
    /// is <c>CHT/detect-families</c>, whose three packages hold exactly one worksheet each and so
    /// have no order that can disagree — this census measures them as agreeing. So the swap leaves
    /// every positional reader's claim true vacuously, by never being paired at all.
    /// <em>One reader does name the M6 seven by index</em> and is not a counter-example:
    /// <c>ChartM6FixtureTests</c> (<c>Rendlio.Charts.Tests</c>) walks each package's
    /// <c>xl/charts/chartN.xml</c> parts in numeric <c>N</c> order and reads them by position. That
    /// index is the chart part's own number, which is what the probe record's tables are keyed on;
    /// it never consults <c>&lt;sheets&gt;</c>, a worksheet relationship or a worksheet part, so a
    /// disagreement between those two orders cannot reach it. The pairing this census is about —
    /// the i-th sheet to the i-th worksheet part — is one that reader never performs.
    /// What does read the six is whole-tree census work that pairs no sheet with any part —
    /// <c>WorkbookProbeReader</c>'s package walk, <c>fixture-verdicts</c>, and
    /// <c>CommittedWorkbookCompressionTests</c> — each of which asks a question about the package
    /// rather than about which sheet holds which cells. When FS-05's M4 and M6 families render
    /// them, they are reached through the chart's own relationship graph (FS-05 §1) rather than by
    /// position, which is the binding <c>WorkbookIntake</c> already uses and the reason the engine
    /// was never in this class.</para>
    /// <para><b><c>LAY/cell-check-boxes</c> and <c>LAY/form-controls</c></b> were saved by Excel too. Their tests read the
    /// sheets through the intake, by <c>r:id</c>, and take nothing but the styles from the parse by position
    /// (<c>PrintedGridFixtureTests.Lay</c>).</para>
    /// <para><b><c>CHT/category-levels</c></b> was made by Excel as well. Its one reader converts it whole and takes the
    /// pages in the order of the sheets (<c>CategoryLevelsFixtureTests</c> in <c>Rendlio.Charts.Tests</c>).</para>
    /// </remarks>
    private static readonly string[] Swapped =
    [
        "CF/defined-name-today/input.xlsx",
        "CHT/bubble/input.xlsx",
        "CHT/category-levels/input.xlsx",
        "CHT/data-labels-defaults/input.xlsx",
        "CHT/date-axis/input.xlsx",
        "CHT/doughnut-ofpie/input.xlsx",
        "CHT/manual-layout/input.xlsx",
        "CHT/pie-explosion/input.xlsx",
        "CHT/radar/input.xlsx",
        "CHT/secondary-axis/input.xlsx",
        "CHT/smooth-curves/input.xlsx",
        "CHT/stacked-groupings/input.xlsx",
        "CHT/stock/input.xlsx",
        "CHT/surface/input.xlsx",
        "CHT/view3d/input.xlsx",
        "LAY/cell-check-boxes/input.xlsx",
        "LAY/form-controls/input.xlsx",
        "LAY/hash-hinting-budget/input.xlsx",
    ];

    /// <summary>The namespaces a <c>&lt;sheet&gt;</c> spells its <c>r:id</c> in, the common one and the strict one.</summary>
    private static readonly XNamespace[] RelationshipNamespaces =
    [
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships",
        "http://purl.oclc.org/ooxml/officeDocument/relationships",
    ];

    [Fact]
    public void Only_the_declared_workbooks_state_their_worksheets_out_of_relationship_order()
    {
        List<string> swapped = [];
        int multiSheet = 0;

        foreach (string path in Workbooks())
        {
            if (Orders(path) is not (string[] declared, string[] relationships))
            {
                continue;
            }

            if (relationships.Length > 1)
            {
                multiSheet++;
            }

            if (!declared.SequenceEqual(relationships, StringComparer.Ordinal))
            {
                swapped.Add(Id(path));
            }
        }

        // The census's own non-vacuity. A relationship filter that had stopped matching would leave
        // every workbook with two empty orders, which agree — and the count below is what says the
        // sweep reached workbooks where the two orders CAN differ, rather than a tree of one-sheet
        // packages that agree whatever the code does.
        multiSheet.ShouldBeGreaterThan(
            1,
            "the sweep has to reach workbooks carrying more than one worksheet relationship, or "
                + "agreement is trivial and this census asserts nothing");

        swapped.ShouldBe(
            Swapped,
            Case.Sensitive,
            "a committed workbook whose <sheets> order and worksheet relationships disagree is read "
                + "wrong by every helper that reads a committed fixture by pairing position — "
                + "LayoutFixtureRun.Parse here, Rendlio.Ooxml.Tests' WorksheetRun and "
                + "Rendlio.Harness.Cli.Tests' LayoutProbeGeometryTests.Read — and read wrong "
                + "silently, because that pairing throws nothing and renames nothing. Either "
                + "resolve the part through the sheet's r:id the way CfRun.Of does, or add the "
                + "workbook to Swapped beside a note of what reads it positionally and why the swap "
                + "leaves that reader's claim true");
    }

    /// <summary>Every committed workbook in the fixture tree.</summary>
    /// <returns>Their absolute paths, in ordinal order.</returns>
    /// <remarks>
    /// Both spreadsheet extensions FS-00 §1 names, and every file rather than each fixture's
    /// <c>input.xlsx</c>: a fixture may commit several workbooks (<c>CF/cellis-cellref</c>'s
    /// <c>row-wrap.xlsx</c>, <c>CHT/detect-families</c>' <c>dialect.xlsx</c> and
    /// <c>malformed.xlsx</c>), and a helper reads those by name the same way it reads the default
    /// one. Not <c>REAL/</c>: those are whole workbooks that only the built program reads, and Excel numbers
    /// the parts of a sheet as it likes.
    /// </remarks>
    private static IEnumerable<string> Workbooks() =>
        ((string[])["*.xlsx", "*.xlsm"])
            .SelectMany(pattern => Directory.EnumerateFiles(Fixtures, pattern, SearchOption.AllDirectories))
            .Where(static path => !path.StartsWith(Path.Combine(Fixtures, "REAL"), StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    /// <summary>The two orders a positional pairing assumes agree.</summary>
    /// <param name="path">The workbook's absolute path.</param>
    /// <returns>
    /// The <c>r:id</c>s its worksheet-kind sheets bind in <c>&lt;sheets&gt;</c> order, and the
    /// worksheet relationships in the order the workbook part's rels state them — or
    /// <see langword="null"/> for a file that is no package.
    /// </returns>
    /// <remarks>
    /// A sheet is counted as a worksheet exactly when the <c>r:id</c> it binds names a worksheet
    /// relationship, which is the discriminator <c>WorkbookReader</c> resolves <c>SheetKind</c> by —
    /// so a chartsheet between two worksheets is skipped on both sides, as it is in the pairing loop
    /// this guards (<c>PARSE/workbook-sheets</c> states six sheets and three worksheets).
    /// </remarks>
    private static (string[] Declared, string[] Relationships)? Orders(string path)
    {
        using ZipArchive? archive = Package(path);

        if (archive is null)
        {
            return null;
        }

        ZipArchiveEntry? workbook = archive.GetEntry("xl/workbook.xml");
        ZipArchiveEntry? rels = archive.GetEntry("xl/_rels/workbook.xml.rels");

        if (workbook is null || rels is null)
        {
            return null;
        }

        string[] relationships =
        [
            .. Load(rels)
                .Elements()
                .Where(static element => element.Name.LocalName == "Relationship"
                    && ((string?)element.Attribute("Type"))?.EndsWith("/worksheet", StringComparison.Ordinal) is true)
                .Select(static element => (string?)element.Attribute("Id"))
                .OfType<string>(),
        ];

        string[] declared =
        [
            .. Load(workbook)
                .Descendants()
                .Where(static element => element.Name.LocalName == "sheet")
                .SelectMany(static element => RelationshipNamespaces.Select(name => (string?)element.Attribute(name + "id")))
                .OfType<string>()
                .Where(id => relationships.Contains(id, StringComparer.Ordinal)),
        ];

        return (declared, relationships);
    }

    /// <summary>A committed file opened as a package, or <see langword="null"/> if it is none.</summary>
    /// <param name="path">The file's absolute path.</param>
    /// <returns>The archive, whose disposal is the caller's.</returns>
    /// <remarks>
    /// The catch is around the <em>open</em> alone and names one exception, so a member that failed
    /// to inflate deeper in a real package still throws and reds this census rather than being
    /// counted as a file that states no sheets.
    /// </remarks>
    private static ZipArchive? Package(string path)
    {
        try
        {
            return ZipFile.OpenRead(path);
        }
        catch (InvalidDataException)
        {
            // A refusal fixture's bytes are not a zip at all: no central directory, so no parts, so
            // no order to disagree with.
            return null;
        }
    }

    /// <summary>One part of a package, parsed.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>Its root element.</returns>
    private static XElement Load(ZipArchiveEntry entry)
    {
        using Stream content = entry.Open();
        return XElement.Load(content);
    }

    /// <summary>A workbook's path as this class names it — under the fixture root, forward-slashed.</summary>
    /// <param name="path">The absolute path.</param>
    /// <returns>The id.</returns>
    private static string Id(string path) =>
        Path.GetRelativePath(Fixtures, path).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>The fixture tree's root.</summary>
    private static string Fixtures => Path.Combine(LayoutRepoPaths.Root, "spec", "fixtures");
}
