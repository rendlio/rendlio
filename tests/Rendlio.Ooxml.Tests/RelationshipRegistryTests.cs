namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The FS-01 §2.1/§2.2 tables as data. Walks the registry rather than sampling it, so a row
/// that is added wrong — or a role that is declared and never conferred — fails here rather
/// than being discovered on real input.
/// </summary>
public sealed class RelationshipRegistryTests
{
    [Fact]
    public void Every_relationship_type_appears_exactly_once()
    {
        // The registry is keyed by type. Two rows claiming one type would mean the later one is
        // unreachable, and which one won would depend on dictionary construction order.
        RelationshipRegistry.All
            .Select(static row => row.Type)
            .ShouldBeUnique();
    }

    [Fact]
    public void Every_row_resolves_back_to_itself()
    {
        foreach (RelationshipDefinition row in RelationshipRegistry.All)
        {
            RelationshipRegistry.Find(row.Type).ShouldBe(row, row.Type);
        }
    }

    [Fact]
    public void Every_type_is_an_absolute_relationship_uri()
    {
        foreach (RelationshipDefinition row in RelationshipRegistry.All)
        {
            // A relative or misspelt type would silently become PartRole.Unknown for every file.
            row.Type.ShouldStartWith("http://", customMessage: row.Role.ToString());
            row.Type.ShouldNotEndWith("/", customMessage: row.Role.ToString());
        }
    }

    [Fact]
    public void Every_declared_role_except_Unknown_is_conferred_by_some_type()
    {
        // PartRole.Unknown is the one role no relationship confers — it is what a type absent
        // from these tables resolves to.
        IEnumerable<PartRole> conferred = RelationshipRegistry.All.Select(static row => row.Role);

        foreach (PartRole role in Enum.GetValues<PartRole>())
        {
            if (role == PartRole.Unknown)
            {
                conferred.ShouldNotContain(role);
                continue;
            }

            conferred.ShouldContain(role, customMessage: role.ToString());
        }
    }

    [Fact]
    public void Detect_only_roles_are_the_ones_that_are_never_followed()
    {
        // §2.2's and §2.4's rows are exactly the Detected ones, but for §2.2's table, which §4.11 reads,
        // and its legacy drawing, whose relationships name the pictures of embedded objects; §2.1's are
        // exactly the rest.
        // This is what makes "never executed, never followed" structural: OpcPartGraph decides
        // whether to read a part's relationships from its read mode alone. §2.4's roles are in
        // this list for the same reason as §2.2's — being silent is not being followed, and a
        // housekeeping part whose rels were walked could still drag an unreachable part into the
        // graph. FormControl is here for a sharper version of it: that role IS reported now
        // (FS-03 §14's F-LAY-form-control, from DrawingFrames), which is precisely the change that
        // could have tempted somebody to open the part — and §2.4 does not allow it.
        PartRole[] detectOnly =
        [
            PartRole.VbaProject, PartRole.ExternalLink, PartRole.Connections,
            PartRole.PivotCacheDefinition, PartRole.CustomXml, PartRole.Comments,
            PartRole.EmbeddedObject, PartRole.CalcChain,
            PartRole.Housekeeping, PartRole.DeferredToModule, PartRole.FormControl,
        ];

        foreach (RelationshipDefinition row in RelationshipRegistry.All)
        {
            bool expected = detectOnly.Contains(row.Role);
            (row.ReadMode == PartReadMode.Detected).ShouldBe(expected, row.Type);
        }
    }

    [Fact]
    public void Only_the_parts_section_1_4_names_are_required()
    {
        // §1.4's required list, closed: workbook, any selected worksheet or chartsheet, styles, and
        // sharedStrings when referenced. Everything else is optional by construction, so a new
        // row cannot quietly make some part fatal.
        foreach (RelationshipDefinition row in RelationshipRegistry.All)
        {
            PartRequirement expected = row.Role switch
            {
                PartRole.Workbook or PartRole.Styles => PartRequirement.Required,
                PartRole.Worksheet or PartRole.Chartsheet or PartRole.SharedStrings => PartRequirement.RequiredWhenReferenced,
                _ => PartRequirement.Optional,
            };

            row.Requirement.ShouldBe(expected, row.Type);
        }
    }

    [Fact]
    public void Find_rejects_null_and_returns_null_for_an_unlisted_type()
    {
        Should.Throw<ArgumentNullException>(() => RelationshipRegistry.Find(null!));
        RelationshipRegistry.Find("http://example.invalid/relationships/mystery").ShouldBeNull();

        // Types are compared case-sensitively: they are attribute values, not part names, so
        // FS-12 §3.2's OPC case-folding does not reach them.
        RelationshipRegistry.Find(RelationshipRegistry.OfficeDocumentPrefix + "Worksheet").ShouldBeNull();
    }
}
