using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// Properties of the FS-01 §2 walk itself rather than of any one part: that it terminates on
/// relationship graphs that are not trees, that it reads each part's relationships once, and
/// that it is the pure function of input bytes FS-01 §7 requires.
/// </summary>
public sealed class OpcPartGraphWalkTests
{
    private const string Unhonoured = "windows-1252";

    /// <summary>The package-absolute name of the <c>.xlsb</c> main part in the cases below.</summary>
    private const string BinaryMainPart = "/xl/workbook.bin";

    /// <summary>
    /// <see cref="MainPartContentTypes.BinaryWorkbook"/> with the case of every token changed and
    /// nothing else — the same declaration a producer is entitled to write (RFC 2045 §5.1), spelled
    /// out here rather than derived from the constant so a constant that lost its case would not
    /// rewrite the payload to agree with itself.
    /// </summary>
    private const string MixedCaseBinaryType = "Application/VND.ms-excel.Sheet.BINARY.MacroEnabled.Main+XML";

    /// <summary>
    /// Cultures whose formatting and casing rules differ from the invariant one. The repo's
    /// established pair (see <c>LimitsSurfaceTests</c>): de-DE swaps the decimal and group
    /// separators, tr-TR has the dotless-i casing rule that breaks a culture-sensitive
    /// case-insensitive compare of ASCII identifiers.
    /// </summary>
    public static TheoryData<string> Cultures => new() { "de-DE", "tr-TR" };

    [Fact]
    public void A_relationship_cycle_terminates()
    {
        // Two sheets pointing at each other through drawing relationships. The walk is
        // breadth-first over a list it appends to while iterating, so a graph with a cycle is
        // the case where "keep following relationships" and "stop" have to be reconciled — and
        // an input-driven non-terminating walk is a denial of service, not a wrong answer.
        byte[] container = TestPackage.WithWorkbookRels(
            [Rel.Office("rId1", "worksheet", "one.xml")],
            ("xl/one.xml", TestPackage.Worksheet()),
            ("xl/two.xml", TestPackage.Worksheet()),
            ("xl/_rels/one.xml.rels", TestPackage.Rels(Rel.Office("rIdA", "drawing", "two.xml"))),
            ("xl/_rels/two.xml.rels", TestPackage.Rels(Rel.Office("rIdB", "drawing", "one.xml"))));

        GraphRunResult result = GraphRun.Build(container);

        result.Fault.ShouldBeNull();
        OpcPartGraph graph = result.Graph.ShouldNotBeNull();

        // Each arrow is recorded once. Both parts are reached, and neither part's relationships
        // were read twice — which is what bounds the walk: the arrow count of the package.
        graph.Parts.Count.ShouldBe(4);
        graph.Related("xl/one.xml", "rIdA").ShouldNotBeNull().Target.ShouldBe("xl/two.xml");
        graph.Related("xl/two.xml", "rIdB").ShouldNotBeNull().Target.ShouldBe("xl/one.xml");
    }

    [Fact]
    public void A_part_relating_to_itself_terminates()
    {
        // The one-node cycle, which a "have I seen the target" guard keyed on the wrong thing
        // would miss.
        byte[] container = TestPackage.WithWorkbookRels(
            [Rel.Office("rId1", "worksheet", "loop.xml")],
            ("xl/loop.xml", TestPackage.Worksheet()),
            ("xl/_rels/loop.xml.rels", TestPackage.Rels(Rel.Office("rIdSelf", "drawing", "loop.xml"))));

        GraphRunResult result = GraphRun.Build(container);

        result.Fault.ShouldBeNull();
        OpcPartGraph graph = result.Graph.ShouldNotBeNull();
        graph.OfRole(PartRole.Worksheet).ShouldHaveSingleItem();
        graph.OfRole(PartRole.Drawing).ShouldHaveSingleItem().Target.ShouldBe("xl/loop.xml");
    }

    [Fact]
    public void A_part_reached_twice_is_recorded_twice_and_walked_once()
    {
        // A drawing shared by two sheets — the diamond, documented on the walk's `walked` set.
        // Both arrows must survive, because a later reader resolves r:id against its own sheet;
        // but the shared part's own relationships are read once, so a nested target under it
        // appears exactly once rather than once per referrer.
        byte[] container = TestPackage.WithWorkbookRels(
            [
                Rel.Office("rId1", "worksheet", "one.xml"),
                Rel.Office("rId2", "worksheet", "two.xml"),
            ],
            ("xl/one.xml", TestPackage.Worksheet()),
            ("xl/two.xml", TestPackage.Worksheet()),
            ("xl/shared.xml", "<wsDr/>"),
            ("xl/media/logo.png", "not really a png"),
            ("xl/_rels/one.xml.rels", TestPackage.Rels(Rel.Office("rIdA", "drawing", "shared.xml"))),
            ("xl/_rels/two.xml.rels", TestPackage.Rels(Rel.Office("rIdB", "drawing", "shared.xml"))),
            ("xl/_rels/shared.xml.rels", TestPackage.Rels(Rel.Office("rIdImg", "image", "media/logo.png"))));

        OpcPartGraph graph = GraphRun.Build(container).Graph.ShouldNotBeNull();

        graph.OfRole(PartRole.Drawing).Count().ShouldBe(2);
        graph.OfRole(PartRole.Image).ShouldHaveSingleItem().Target.ShouldBe("xl/media/logo.png");
    }

    [Fact]
    public void The_same_bytes_build_the_same_report_twice()
    {
        // FS-01 §7: "parsing is a pure function of input bytes + options". The report is the
        // module's whole observable output, so comparing its canonical JSON compares the
        // warnings, their order, the feature occurrences and the result together. A dictionary
        // iteration order leaking into the walk would show up here and nowhere else.
        byte[] container = Mixed();

        string first = CompatibilityReportSerializer.ToJson(GraphRun.Build(container).Report);
        string second = CompatibilityReportSerializer.ToJson(GraphRun.Build(container).Report);

        second.ShouldBe(first);
    }

    [Fact]
    public void The_walk_records_parts_in_a_stable_order()
    {
        // The graph is handed to later stages as a list, and FS-01 §7 makes emission order part
        // of the contract. Asserted as the discovery order the walk documents: the package's
        // own relationships first, then each part's, breadth-first.
        OpcPartGraph graph = GraphRun.Build(Mixed()).Graph.ShouldNotBeNull();

        graph.Parts.Select(static part => part.RelationshipId)
            .ShouldBe(["rId1", "wbSheet", "wbStyles", "wbTheme", "shDrawing"]);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void The_report_is_the_same_under_any_culture(string culture)
    {
        // FS-01 §7: "no locale reads (invariant culture everywhere)". Two things could break it
        // here and both are invisible without a hostile culture: a number or position formatted
        // through the ambient culture, and a case-insensitive compare done culture-sensitively —
        // the content-type list and the encoding names are matched ignoring case, and under
        // tr-TR a culture-sensitive compare maps 'i' to 'İ' and stops matching ASCII.
        byte[] container = Mixed();
        string invariant = InCulture(
            CultureInfo.InvariantCulture,
            () => CompatibilityReportSerializer.ToJson(GraphRun.Build(container).Report));

        string localised = InCulture(
            new CultureInfo(culture),
            () => CompatibilityReportSerializer.ToJson(GraphRun.Build(container).Report));

        localised.ShouldBe(invariant, culture);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void A_main_part_content_type_is_still_accepted_under_any_culture(string culture)
    {
        // The acceptance list of §1.1 decides whether the file is a workbook at all, so a
        // culture that broke the compare would refuse every valid input with W1003.
        byte[] container = TestPackage.WithWorkbookRels([]);

        InCulture(new CultureInfo(culture), () =>
        {
            GraphRunResult result = GraphRun.Build(container);
            result.Fault.ShouldBeNull(culture);
            result.ExitCode.ShouldBe(0, culture);
            return 0;
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void An_unhonoured_encoding_is_still_refused_under_any_culture(string culture)
    {
        // The other ignore-case compare on the §1.1/§1.4 path. A culture that broke it would
        // stop recognising "UTF-8" — refusing valid parts — or stop distinguishing the
        // unhonoured names, silently accepting undecodable bytes.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(("/xl/workbook.xml", TestPackage.WorkbookType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", $"""<?xml version="1.0" encoding="{Unhonoured}"?>{TestPackage.Workbook()}"""));

        InCulture(new CultureInfo(culture), () =>
        {
            GraphRunResult result = GraphRun.Build(container);
            result.FaultCode.ShouldBe(ParseWarnings.MalformedRequiredPart, culture);
            result.ExitCode.ShouldBe(3, culture);
            return 0;
        });
    }

    [Fact]
    public void A_main_part_content_type_matches_ignoring_case()
    {
        // Documented on MainPartContentTypes.Accepted: a media type's type/subtype is
        // case-insensitive (RFC 2045 §5.1). A producer writing the type in mixed case is
        // declaring the same format, so refusing it would be a W1003 on a valid workbook.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", "Application/VND.openxmlformats-officedocument.SpreadsheetML.Sheet.Main+XML"))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels()));

        GraphRunResult result = GraphRun.Build(container);

        result.Fault.ShouldBeNull();
        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_main_part_typed_by_extension_default_is_accepted()
    {
        // §1.1 speaks of the content type "accepted for the main workbook part" without saying
        // how the package declared it, and OPC gives two ways. A lookup that only consulted the
        // Override table would refuse a package that types its main part by extension.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml",
                """<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/></Types>"""),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels()));

        GraphRunResult result = GraphRun.Build(container);

        result.Fault.ShouldBeNull();
        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void An_xlsb_main_part_matches_ignoring_case()
    {
        // The refusal counterpart of A_main_part_content_type_matches_ignoring_case, and it
        // carries more than that one does: since §1.1 gave the binary branch its own code, the
        // ignore-case compare decides *which code* the user is handed. Tightened to Ordinal it
        // would not merely word the refusal differently — it would fall through to W1003,
        // "required part missing or unreadable", the exact sentence W1006 exists to stop
        // showing about a part that is present and identified.
        //
        // Anti-vacuity: a payload that had drifted back to the constant's own spelling would
        // exercise the exact-case path and pass while testing nothing.
        MixedCaseBinaryType.ShouldNotBe(MainPartContentTypes.BinaryWorkbook);

        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes((BinaryMainPart, MixedCaseBinaryType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.bin"))),
            ("xl/workbook.bin", "binary workbook bytes"));

        GraphRunResult result = GraphRun.Build(container);

        result.FaultCode.ShouldBe(ParseWarnings.BinaryWorkbookRefused);
        result.ExitCode.ShouldBe(3);
        result.Warning(ParseWarnings.BinaryWorkbookRefused).Message.ShouldContain("save as .xlsx");
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void An_xlsb_main_part_is_still_refused_as_W1006_under_any_culture(string culture)
    {
        // The third ignore-case compare on the §1.1 path, and the one whose answer is public
        // copy. Driven from the mixed-case declaration on purpose: an exact-case compare is
        // culture-proof whatever comparison it uses, so a same-case payload would pass here
        // while saying nothing. "BINARY" carries the capital I that tr-TR lower-cases to a
        // dotless ı, so a compare moved off Ordinal fails this and nothing else.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes((BinaryMainPart, MixedCaseBinaryType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.bin"))),
            ("xl/workbook.bin", "binary workbook bytes"));

        InCulture(new CultureInfo(culture), () =>
        {
            GraphRunResult result = GraphRun.Build(container);
            result.FaultCode.ShouldBe(ParseWarnings.BinaryWorkbookRefused, culture);
            result.ExitCode.ShouldBe(3, culture);

            // The sentence too, not only the code: this wording is quoted off this repo, and
            // WarningMessageTable.Format's invariant provider is what keeps it one sentence
            // rather than one per locale.
            result.Warning(ParseWarnings.BinaryWorkbookRefused).Message.ShouldBe(
                "Binary .xlsb workbook: xl/workbook.bin; not supported — save as .xlsx and retry.",
                culture);
            return 0;
        });
    }

    [Fact]
    public void An_xlsb_main_part_typed_by_extension_default_is_refused()
    {
        // The refusal counterpart of A_main_part_typed_by_extension_default_is_accepted. §1.1
        // names a content type and not how the package declared it, and OPC gives two ways; a
        // binary branch that only ever saw Override-declared types would hand this package the
        // generic W1003. PARSE/xlsb-refusal deliberately uses the Override form, so this is the
        // half the committed fixture cannot cover.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml",
                """<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="bin" ContentType="application/vnd.ms-excel.sheet.binary.macroEnabled.main+xml"/></Types>"""),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.bin"))),
            ("xl/workbook.bin", "binary workbook bytes"));

        GraphRunResult result = GraphRun.Build(container);

        result.FaultCode.ShouldBe(ParseWarnings.BinaryWorkbookRefused);
        result.ExitCode.ShouldBe(3);
    }

    [Fact]
    public void An_override_wins_over_the_extension_default()
    {
        // The precedence OPC fixes and ContentTypeMap.For implements. Asserted through the
        // refusal path, because that is the direction an inverted precedence would break
        // silently: the default here says every .xml part is a theme.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml",
                """<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/vnd.openxmlformats-officedocument.theme+xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/></Types>"""),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels()));

        GraphRunResult result = GraphRun.Build(container);

        result.Fault.ShouldBeNull();
        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void The_first_declaration_of_a_duplicate_content_type_wins()
    {
        // Documented on ContentTypeMap.Read: OPC forbids duplicates outright, and taking the
        // first is the only choice that does not let a later line retype a part. The second
        // Override here would make the main part a theme and end the run at W1003.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml",
                """<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.theme+xml"/></Types>"""),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels()));

        GraphRunResult result = GraphRun.Build(container);

        result.Fault.ShouldBeNull();
        result.ExitCode.ShouldBe(0);
    }

    /// <summary>
    /// A package holding one of most things: a sheet with its own drawing, a styles part, a
    /// theme, and one relationship type FS-01 §2 does not list. Enough moving parts that an
    /// ordering or culture leak has somewhere to show up.
    /// </summary>
    private static byte[] Mixed() => TestPackage.WithWorkbookRels(
        [
            Rel.Office("wbSheet", "worksheet", "sheet.xml"),
            Rel.Office("wbStyles", "styles", "styles.xml"),
            Rel.Office("wbTheme", "theme", "theme.xml"),
        ],
        ("xl/sheet.xml", TestPackage.Worksheet()),
        ("xl/styles.xml", "<styleSheet/>"),
        ("xl/theme.xml", "<theme/>"),
        ("xl/drawing.xml", "<wsDr/>"),
        ("xl/_rels/sheet.xml.rels", TestPackage.Rels(Rel.Office("shDrawing", "drawing", "drawing.xml"))));

    /// <summary>
    /// Runs <paramref name="body"/> with <see cref="CultureInfo.CurrentCulture"/> set, restoring
    /// it afterwards. Ambient to this execution context only, so it cannot leak into a test
    /// running in parallel.
    /// </summary>
    private static T InCulture<T>(CultureInfo culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
