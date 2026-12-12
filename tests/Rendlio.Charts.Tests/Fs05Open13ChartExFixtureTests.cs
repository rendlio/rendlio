using System.IO.Compression;
using System.Xml.Linq;

namespace Rendlio.Charts.Tests;

/// <summary>
/// The Excel-authored <c>spec/fixtures/CHT/chartex</c> package still carries the markup FS-01
/// <b>§2.1</b>'s <c>chartEx</c> row and FS-05 <b>Open 13</b> were measured from.
/// </summary>
/// <remarks>
/// <para><b>Why these assertions exist.</b> RE-1240 measured how a <c>chartEx</c> part is reached
/// and wrote the answer into FS-01 §2.1 as a normative row — the one row in that table that is a
/// full Microsoft URI rather than an <c>officeDocument/2006</c> suffix. The whole of that row's
/// evidence is this one package's bytes (the unpublished oracle-probe record FS-05-open-1-13
/// §13): the rig does not re-run in this suite. A workbook re-authored with its charts changed
/// satisfies every census that asks about the <em>container</em> — a package count, an Excel-save
/// count, a compression list — and would leave FS-01's row stating a URI no longer in the tree,
/// which is the failure this class exists to make loud. It is the same argument
/// <see cref="Fs05M4ProbeFixtureTests"/> makes for RE-1163's six probe workbooks, applied to the
/// seventh.</para>
/// <para><b>These are claims about the bytes only.</b> What this engine does with the package is
/// <see cref="ChartExFixtureTests"/>, which RE-1313 added when it landed the
/// <c>RelationshipRegistry</c> row: the two halves fail for different reasons — a re-authored
/// workbook here, a changed reader there — and keeping them apart is what says which one
/// moved.</para>
/// <para><b>The document is checked against the bytes and not against a constant.</b> A test that
/// compared FS-01's row to a URI transcribed here would pass with both of them wrong. So the
/// relationship type and the content type are read out of the package first and the FS text is
/// searched for what they say — and the literals below are asserted against the package too, so a
/// silent re-author cannot move all three at once.</para>
/// <para><b>What is deliberately not here.</b> The fixture's README states three assertions — the
/// part resolves rather than raising W1009, two <c>F-CHT-other</c> occurrences <c>unsupported</c>,
/// exit 2. They were <em>owed, not met</em> while this class was the fixture's only test, and they
/// are now met in <see cref="ChartExFixtureTests"/> rather than here, because running the engine
/// is the other kind of claim.</para>
/// </remarks>
public sealed class Fs05Open13ChartExFixtureTests
{
    /// <summary>The fixture id, forward-slashed.</summary>
    private const string Fixture = "CHT/chartex";

    /// <summary>FS-01, whose §2.1 row is the normative statement this package is the evidence for.</summary>
    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";

    /// <summary>The first cell of FS-01 §2.1's <c>chartEx</c> row, which anchors it in the table.</summary>
    private const string Fs01ChartExRow = "| `xl/charts/chartExN.xml` |";

    /// <summary>The relationship type FS-01 §2.1 states a <c>chartEx</c> part is reached by.</summary>
    private const string ChartExRelationshipType =
        "http://schemas.microsoft.com/office/2014/relationships/chartEx";

    /// <summary>The content type <c>[Content_Types].xml</c> declares a <c>chartEx</c> part as.</summary>
    private const string ChartExContentType = "application/vnd.ms-office.chartex+xml";

    /// <summary>
    /// The ECMA type every other chart part in this repository is reached by, and the one a
    /// <c>chartEx</c> part is <em>not</em> reached by — which is the whole of FS-01 §2.1's row.
    /// </summary>
    private const string EcmaChartRelationshipType =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/chart";

    /// <summary>The chartEx namespace of the part root and of <c>a:graphicData/@uri</c>.</summary>
    private static readonly XNamespace Cx =
        "http://schemas.microsoft.com/office/drawing/2014/chartex";

    /// <summary>The namespace the drawing's <c>mc:Choice</c> requires, which is a different year.</summary>
    private static readonly XNamespace Cx1 =
        "http://schemas.microsoft.com/office/drawing/2015/9/8/chartex";

    private static readonly XNamespace Mc =
        "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private static readonly XNamespace Xdr =
        "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";

    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private static readonly XNamespace R =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private static readonly XNamespace PackageRelationships =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    private static readonly XNamespace ContentTypes =
        "http://schemas.openxmlformats.org/package/2006/content-types";

    /// <summary>The two chartEx parts, in the order their names sort.</summary>
    private static readonly string[] ChartExParts = ["xl/charts/chartEx1.xml", "xl/charts/chartEx2.xml"];

    /// <summary>Their targets as <c>xl/drawings/_rels/drawing1.xml.rels</c> spells them.</summary>
    private static readonly string[] ChartExTargets = ["../charts/chartEx1.xml", "../charts/chartEx2.xml"];

    /// <summary>Their part names as <c>[Content_Types].xml</c> spells them.</summary>
    private static readonly string[] ChartExPartNames = ["/xl/charts/chartEx1.xml", "/xl/charts/chartEx2.xml"];

    /// <summary>The two chart kinds the fixture carries, in the order they sort.</summary>
    private static readonly string[] ChartExKinds = ["sunburst", "treemap"];

    /// <summary>
    /// Both parts are reached by the Microsoft <c>chartEx</c> type, and nothing in the package is
    /// reached by the ECMA <c>chart</c> one.
    /// </summary>
    /// <remarks>
    /// The negative is the half that makes FS-01 §2.1's row load-bearing rather than decorative. A
    /// reader that resolves <c>PartRole</c> from the relationship type alone finds no arrow it
    /// knows anywhere in this workbook: not one relationship in any <c>.rels</c> part carries the
    /// type the other fifteen chart fixtures are reached by. That is why the part resolved to
    /// <c>PartRole.Unknown</c> and raised W1009 before FS-01 §2.1's row was registered, and why
    /// that row on its own is what
    /// <c>ChartExFixtureTests.Both_chartEx_parts_are_reached_by_relationship_and_neither_raises_W1009</c>
    /// measures.
    /// </remarks>
    [Fact]
    public void Both_parts_are_reached_by_the_Microsoft_type_and_no_relationship_uses_the_ECMA_chart_one()
    {
        IReadOnlyList<XElement> drawingRelationships = Relationships("xl/drawings/_rels/drawing1.xml.rels");

        drawingRelationships.Count.ShouldBe(2, "one chartEx relationship per chart");

        foreach (XElement relationship in drawingRelationships)
        {
            Attribute(relationship, "Type").ShouldBe(ChartExRelationshipType, Attribute(relationship, "Id"));
        }

        drawingRelationships
            .Select(static relationship => Attribute(relationship, "Target"))
            .Order(StringComparer.Ordinal)
            .ShouldBe(
                ChartExTargets,
                Case.Sensitive,
                "the two chartEx parts the record's §13 names, by target rather than by "
                + "relationship id: Excel wrote rId2 first and document order is not id order");

        // Every .rels part, not only the drawing's: the claim is about the package.
        foreach ((string part, XElement root) in RelationshipParts())
        {
            foreach (XElement relationship in root.Elements(PackageRelationships + "Relationship"))
            {
                Attribute(relationship, "Type").ShouldNotBe(
                    EcmaChartRelationshipType,
                    $"{part} reaches a chart part by the ECMA type. FS-01 §2.1's chartEx row, and "
                    + "this fixture's whole reason for being an Excel save, rest on Excel reaching "
                    + "a chartEx part by a Microsoft type of its own");
            }
        }
    }

    /// <summary>
    /// FS-01 §2.1's row states the relationship type these bytes carry, and §2.1's paragraph the
    /// content type.
    /// </summary>
    /// <remarks>
    /// The binding between the measurement and the document. FS-01 §2.1 is the only normative text
    /// in this repository that names the chartEx relationship type, and this package is the only
    /// artefact that carries it — so the two can disagree silently, and did not have a test between
    /// them before this one. The strings compared are the package's, so a document edited to a
    /// plausible but wrong URI reddens here rather than in a milestone that tries to use it.
    /// </remarks>
    [Fact]
    public void FS_01_section_2_1_states_the_relationship_type_and_content_type_this_package_carries()
    {
        XElement firstRelationship = Relationships("xl/drawings/_rels/drawing1.xml.rels")[0];
        string typeInBytes = Attribute(firstRelationship, "Type");
        string contentTypeInBytes = Attribute(ChartExOverrides()[0], "ContentType");

        string fs01 = RepoPaths.Text(Fs01);

        string row = fs01
            .Split('\n')
            .Select(static line => line.TrimEnd('\r'))
            .Where(static line => line.StartsWith(Fs01ChartExRow, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem(
                $"FS-01 §2.1 has no row beginning `{Fs01ChartExRow}`. The row is what stops a "
                + "chartEx part resolving to PartRole.Unknown, and spec/fixtures/CHT/chartex is the "
                + "measurement it was written from (the unpublished oracle-probe record "
                + "FS-05-open-1-13 §13)");

        row.ShouldContain(
            typeInBytes,
            Case.Sensitive,
            "FS-01 §2.1's chartEx row names a relationship type that is not the one Excel wrote "
            + $"into spec/fixtures/{Fixture}/input.xlsx. The bytes are the evidence; re-measure "
            + "before editing the row");

        fs01.ShouldContain(
            contentTypeInBytes,
            Case.Sensitive,
            "FS-01 §2.1's chartEx paragraph names a content type that is not the one "
            + $"spec/fixtures/{Fixture}/input.xlsx declares");
    }

    /// <summary>
    /// Both parts are declared <c>chartex</c>, rooted at <c>cx:chartSpace</c>, and are two
    /// different chart kinds.
    /// </summary>
    /// <remarks>
    /// Two kinds rather than two copies is the fixture's own argument, stated in its README: one
    /// part would pin one chart kind, and what the record measured over all six kinds Excel offers
    /// is that the relationship type and the root namespace are the carrier rather than the chart.
    /// A re-author that dropped one of them, or made both treemaps, would leave that argument
    /// standing on bytes that no longer make it.
    /// </remarks>
    [Fact]
    public void Both_parts_are_declared_chartex_and_rooted_at_cx_chartSpace_in_two_different_kinds()
    {
        IReadOnlyList<XElement> overrides = ChartExOverrides();

        overrides
            .Select(static declaration => Attribute(declaration, "PartName"))
            .Order(StringComparer.Ordinal)
            .ShouldBe(
                ChartExPartNames,
                Case.Sensitive,
                $"[Content_Types].xml no longer declares two parts as {ChartExContentType}");

        List<string> kinds = [];

        foreach (string part in ChartExParts)
        {
            XElement root = Part(part);

            root.Name.ShouldBe(
                Cx + "chartSpace",
                $"{part}: FS-01 §2.1's row and FS-05 §12's second arm both turn on the root element");

            XElement series = root.Descendants(Cx + "series").ToList()
                .ShouldHaveSingleItem($"{part} holds one cx:series");

            kinds.Add(
                ((string?)series.Attribute("layoutId"))
                    .ShouldNotBeNull($"{part}: cx:series/@layoutId is what names the chart kind"));
        }

        kinds.Order(StringComparer.Ordinal).ShouldBe(
            ChartExKinds,
            Case.Sensitive,
            "the fixture carries two chartEx kinds on purpose: one part would pin one kind, and "
            + "the record measured the type and the namespace as the carrier of all six");
    }

    /// <summary>
    /// Each frame sits behind an <c>mc:Choice</c> requiring the 2015 namespace, with a placeholder
    /// <c>xdr:sp</c> in its <c>mc:Fallback</c>.
    /// </summary>
    /// <remarks>
    /// <para>The second gate — which gates the <em>drawing</em>, and not the report. Every
    /// reference to a chartEx part <b>inside the drawing part</b> lives in an <c>mc:Choice</c>
    /// whose required namespace is the 2015 one, while the frame's <c>a:graphicData/@uri</c> and
    /// the part's own root are the 2014 one — two different URIs, both needed. A reader that
    /// leaves FS-01 §2.3's understood set alone takes the <c>mc:Fallback</c> and gets a
    /// placeholder shape where the frame was. What it does <em>not</em> lose is the part: the
    /// arrows live in <c>xl/drawings/_rels/drawing1.xml.rels</c>, which no <c>mc:</c> wrapper
    /// touches, so FS-01 §2's graph reaches both parts and §12 reports them either way
    /// (<see cref="ChartExFixtureTests"/>, measured by RE-1313). The record's "necessary and not
    /// sufficient" was written about this markup and is true of frame-to-part linking, which is
    /// RE-1321's; FS-05 §1 now says which of the two it governs.</para>
    /// <para>This is also the drawing part <c>WorkbookProbeReaderTests</c>'s wrapped-drawing
    /// allow-list carries: that census sees a wrapper, and this says which wrapper it is. The
    /// <c>mc:Fallback</c> is the half that matters to FS-13 OPEN-26 — a wrapper with one is
    /// <em>resolved</em> by §2.3 rather than dropped, so the drop census is unmoved by this
    /// package.</para>
    /// </remarks>
    [Fact]
    public void Each_frame_sits_behind_an_mc_Choice_requiring_the_2015_namespace_with_a_placeholder_Fallback()
    {
        Cx1.ShouldNotBe(Cx, "the Choice's namespace and the graphic data's are different years");

        IReadOnlyList<XElement> wrappers = [.. Part("xl/drawings/drawing1.xml").Descendants(Mc + "AlternateContent")];

        wrappers.Count.ShouldBe(2, "Excel wraps the frame once per chart");

        List<string> relationshipIds = [];

        foreach (XElement wrapper in wrappers)
        {
            XElement choice = wrapper.Elements(Mc + "Choice").ToList().ShouldHaveSingleItem();
            XElement fallback = wrapper.Elements(Mc + "Fallback").ToList().ShouldHaveSingleItem();

            Attribute(choice, "Requires").ShouldBe("cx1");
            choice.GetNamespaceOfPrefix("cx1").ShouldBe(
                Cx1,
                "the Choice binds the prefix it requires, and that namespace is what FS-01 §2.3 "
                + "would have to understand for the frame to be reached at all");

            XElement data = choice.Descendants(A + "graphicData").ToList().ShouldHaveSingleItem();
            Attribute(data, "uri").ShouldBe(
                Cx.NamespaceName,
                "the graphic data names the 2014 namespace while the Choice requires the 2015 one");

            XElement chart = data.Elements(Cx + "chart").ToList().ShouldHaveSingleItem();
            relationshipIds.Add(
                ((string?)chart.Attribute(R + "id")).ShouldNotBeNull("cx:chart/@r:id reaches the part"));

            fallback.Descendants(Xdr + "sp").ToList().ShouldHaveSingleItem(
                "the Fallback holds one placeholder shape, which is what a reader that discards "
                + "the Choice renders instead of the chart");
            fallback.Descendants(Xdr + "graphicFrame").ShouldBeEmpty(
                "a frame in the Fallback would make the frame reachable without §2.3, and the "
                + "gate RE-1321 exists for would not be a gate. The report is reached without it "
                + "either way — that is ChartExFixtureTests, not this class");
        }

        relationshipIds
            .Order(StringComparer.Ordinal)
            .ShouldBe(
                Relationships("xl/drawings/_rels/drawing1.xml.rels")
                    .Select(static relationship => Attribute(relationship, "Id"))
                    .Order(StringComparer.Ordinal),
                "the two frames reach the two chartEx relationships and no others");
    }

    /// <summary>The <c>[Content_Types].xml</c> overrides declaring a chartEx part.</summary>
    /// <returns>Each <c>Override</c> element, in document order.</returns>
    private static IReadOnlyList<XElement> ChartExOverrides() =>
    [
        .. Part("[Content_Types].xml")
            .Elements(ContentTypes + "Override")
            .Where(static declaration =>
                string.Equals(Attribute(declaration, "ContentType"), ChartExContentType, StringComparison.Ordinal)),
    ];

    /// <summary>The <c>Relationship</c> elements of one <c>.rels</c> part.</summary>
    /// <param name="part">The part name inside the package.</param>
    /// <returns>Each relationship, in document order.</returns>
    private static IReadOnlyList<XElement> Relationships(string part) =>
        [.. Part(part).Elements(PackageRelationships + "Relationship")];

    /// <summary>Every <c>.rels</c> part in the package, named and parsed.</summary>
    /// <returns>Each part name with its root element.</returns>
    private static IReadOnlyList<(string Part, XElement Root)> RelationshipParts()
    {
        using ZipArchive archive = ZipFile.OpenRead(RepoPaths.FixtureFile(Fixture, "input.xlsx"));

        return
        [
            .. archive.Entries
                .Where(static entry => entry.FullName.EndsWith(".rels", StringComparison.Ordinal))
                .Select(static entry => (entry.FullName, Load(entry))),
        ];
    }

    /// <summary>One part of the committed package, parsed.</summary>
    /// <param name="part">The part name inside the package.</param>
    /// <returns>Its root element.</returns>
    /// <remarks>
    /// Read straight out of the container rather than through this project's readers, for the
    /// reason <see cref="Fs05M4ProbeFixtureTests"/> gives: the claim is about the bytes Excel
    /// wrote and not about how this engine reads them.
    /// </remarks>
    private static XElement Part(string part)
    {
        using ZipArchive archive = ZipFile.OpenRead(RepoPaths.FixtureFile(Fixture, "input.xlsx"));

        ZipArchiveEntry entry = archive.GetEntry(part)
            .ShouldNotBeNull($"spec/fixtures/{Fixture}/input.xlsx no longer holds {part}");

        return Load(entry);
    }

    /// <summary>One entry, parsed.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>Its root element.</returns>
    private static XElement Load(ZipArchiveEntry entry)
    {
        using Stream content = entry.Open();

        return XElement.Load(content);
    }

    /// <summary>An attribute's value, failing the test when the attribute is absent.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The attribute's name.</param>
    /// <returns>The value.</returns>
    private static string Attribute(XElement element, string name) =>
        ((string?)element.Attribute(name)).ShouldNotBeNull($"{element.Name.LocalName}/@{name}");
}
