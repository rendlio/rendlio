using System.Text;
using System.Xml;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// Relationship-part naming and target resolution — the mechanics FS-01 §2's walk rests on.
/// </summary>
public sealed class OpcRelationshipsTests
{
    public static TheoryData<string, string> RelationshipParts => new()
    {
        { string.Empty, "_rels/.rels" },
        { "xl/workbook.xml", "xl/_rels/workbook.xml.rels" },
        { "xl/worksheets/sheet1.xml", "xl/worksheets/_rels/sheet1.xml.rels" },
        { "docProps/core.xml", "docProps/_rels/core.xml.rels" },

        // A part at the package root has no directory to prefix.
        { "workbook.xml", "_rels/workbook.xml.rels" },
    };

    public static TheoryData<string, string, string> ResolvedTargets => new()
    {
        // source part, Target attribute, resolved part name
        { string.Empty, "xl/workbook.xml", "xl/workbook.xml" },
        { "xl/workbook.xml", "worksheets/sheet1.xml", "xl/worksheets/sheet1.xml" },
        { "xl/workbook.xml", "styles.xml", "xl/styles.xml" },
        { "xl/workbook.xml", "/xl/styles.xml", "xl/styles.xml" },
        { "xl/drawings/drawing1.xml", "../media/image1.png", "xl/media/image1.png" },
        { "xl/drawings/drawing1.xml", "./chart1.xml", "xl/drawings/chart1.xml" },
        { "xl/worksheets/sheet1.xml", "../../docProps/core.xml", "docProps/core.xml" },

        // A fragment addresses a place inside the target, not another part.
        { "xl/workbook.xml", "styles.xml#top", "xl/styles.xml" },
    };

    public static TheoryData<string, string> UnresolvableTargets => new()
    {
        // Above the package root: RFC 3986 discards the extra segments, but a part name cannot,
        // so the target is refused rather than silently flattened to "etc/passwd".
        { "xl/workbook.xml", "../../../etc/passwd" },
        { string.Empty, "../outside.xml" },

        // A backslash is not a path separator in an OPC part name (FS-12 §3.2 rule 2).
        { "xl/workbook.xml", "..\\..\\evil.xml" },

        // Nothing to address.
        { "xl/workbook.xml", string.Empty },
        { "xl/workbook.xml", "#fragment-only" },
        { "xl/workbook.xml", "/" },

        // A drive letter is an absolute path however the rest of it reads.
        { "xl/workbook.xml", "/c:/windows/system32/config" },
    };

    [Theory]
    [MemberData(nameof(RelationshipParts))]
    public void The_relationship_part_name_follows_the_OPC_layout(string source, string expected)
    {
        OpcRelationships.RelationshipPartFor(source).ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(ResolvedTargets))]
    public void A_target_resolves_against_the_part_that_declared_it(
        string source,
        string target,
        string expected)
    {
        OpcRelationships.TryResolveTarget(source, target, out string? resolved).ShouldBeTrue(target);
        resolved.ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(UnresolvableTargets))]
    public void A_target_that_is_not_a_package_part_is_refused(string source, string target)
    {
        OpcRelationships.TryResolveTarget(source, target, out string? resolved).ShouldBeFalse(target);
        resolved.ShouldBeNull();
    }

    [Fact]
    public void Reading_a_rels_part_yields_id_type_target_and_mode()
    {
        IReadOnlyList<OpcRelationship> relationships = Read(TestPackage.Rels(
            Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
            new Rel("rId2", RelationshipRegistry.OfficeDocumentPrefix + "hyperlink", "https://example.invalid/x", External: true)));

        relationships.Count.ShouldBe(2);
        relationships[0].Id.ShouldBe("rId1");
        relationships[0].Type.ShouldBe(RelationshipRegistry.OfficeDocumentPrefix + "worksheet");
        relationships[0].Target.ShouldBe("worksheets/sheet1.xml");
        relationships[0].External.ShouldBeFalse();
        relationships[1].External.ShouldBeTrue();
    }

    [Fact]
    public void Relationships_are_returned_in_document_order()
    {
        // The walk is breadth-first over this list, so its order is the graph's discovery order
        // and therefore part of the report's determinism.
        Read(TestPackage.Rels(
                Rel.Office("z", "worksheet", "c.xml"),
                Rel.Office("a", "worksheet", "b.xml"),
                Rel.Office("m", "worksheet", "a.xml")))
            .Select(static relationship => relationship.Id)
            .ShouldBe(["z", "a", "m"]);
    }

    [Fact]
    public void An_element_in_the_wrong_namespace_is_not_a_relationship()
    {
        Read(
            """<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://example.invalid/rels"><Relationship Id="rId1" Type="t" Target="x.xml"/></Relationships>""")
            .ShouldBeEmpty();
    }

    [Fact]
    public void A_relationship_missing_a_required_attribute_is_ignored()
    {
        // OPC requires Id, Type and Target. One missing means the arrow addresses nothing and
        // nothing can reference it, so there is no target to warn about.
        Read(
            $"""<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="{RelationshipsNamespace}"><Relationship Type="t" Target="x.xml"/><Relationship Id="rId2" Target="x.xml"/><Relationship Id="rId3" Type="t"/><Relationship Id="rId4" Type="t" Target="ok.xml"/></Relationships>""")
            .ShouldHaveSingleItem()
            .Id.ShouldBe("rId4");
    }

    [Fact]
    public void TargetMode_is_matched_exactly()
    {
        // "External" is the OPC spelling. Anything else means the target is a package part, and
        // guessing at a producer's casing here would turn an internal part into a URI.
        Read(
            $"""<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="{RelationshipsNamespace}"><Relationship Id="a" Type="t" Target="x" TargetMode="External"/><Relationship Id="b" Type="t" Target="x" TargetMode="Internal"/><Relationship Id="c" Type="t" Target="x"/></Relationships>""")
            .Select(static relationship => relationship.External)
            .ShouldBe([true, false, false]);
    }

    [Fact]
    public void A_rels_part_name_is_recognised_whatever_its_case()
    {
        OpcRelationships.IsRelationshipPart("xl/_rels/workbook.xml.rels").ShouldBeTrue();
        OpcRelationships.IsRelationshipPart("xl/_rels/workbook.xml.RELS").ShouldBeTrue();
        OpcRelationships.IsRelationshipPart("xl/workbook.xml").ShouldBeFalse();
    }

    [Fact]
    public void Null_arguments_are_rejected()
    {
        Should.Throw<ArgumentNullException>(() => OpcRelationships.RelationshipPartFor(null!));
        Should.Throw<ArgumentNullException>(() => OpcRelationships.TryResolveTarget(null!, "x", out _));
        Should.Throw<ArgumentNullException>(() => OpcRelationships.TryResolveTarget("x", null!, out _));
        Should.Throw<ArgumentNullException>(() => OpcRelationships.Read(null!));
        Should.Throw<ArgumentNullException>(() => OpcRelationships.IsRelationshipPart(null!));
    }

    private const string RelationshipsNamespace =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    private static IReadOnlyList<OpcRelationship> Read(string xml)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader reader = GuardedXml.CreateReader(stream, governor, "_rels/.rels");
        return OpcRelationships.Read(reader);
    }
}
