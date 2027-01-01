using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>One node of the part graph: a relationship, and whatever it turned out to point at.</summary>
/// <param name="RelationshipId">
/// The <c>Id</c> of the relationship that reached this part. A part's own markup refers to it by
/// this id (<c>r:id</c>), so this is what lets a later reader tie <c>&lt;sheet r:id="rId1"/&gt;</c>
/// to a part without knowing any part's name.
/// </param>
/// <param name="Type">
/// The relationship type URI, verbatim. FS-01 §2 classifies <em>by type</em> — "never by
/// hard-coded part names" — so the type is what decided every other member of this record, and a
/// consumer that has to tell two roles apart inside one role has nothing else to ask. It is kept
/// rather than discarded for the two §2.4 rows a <see cref="PartRole.Chart"/> part declares:
/// FS-05 §1 ignores a chart <em>style</em> part and reports W4018 for it, and a
/// <c>themeOverride</c> beside it is neither a style part nor an error, which
/// <see cref="PartRole.DeferredToModule"/> alone cannot distinguish.
/// </param>
/// <param name="Source">The part that declared the relationship; the empty string for the package.</param>
/// <param name="Role">What FS-01 §2 says the target is.</param>
/// <param name="ReadMode">How much of it §2.1 reads.</param>
/// <param name="Requirement">Whether malformed content ends the run (§1.4).</param>
/// <param name="Target">
/// The resolved part name, or — when <paramref name="External"/> — the target URI verbatim.
/// </param>
/// <param name="External">
/// Whether the target is outside the package (<c>TargetMode="External"</c>): a hyperlink or an
/// external-workbook reference. Never dereferenced.
/// </param>
/// <param name="Part">
/// The container entry, or <see langword="null"/> when the target is external or the package
/// does not hold it.
/// </param>
public sealed record GraphPart(
    string RelationshipId,
    string Type,
    string Source,
    PartRole Role,
    PartReadMode ReadMode,
    PartRequirement Requirement,
    string Target,
    bool External,
    OpcPart? Part)
{
    /// <summary>A relationship inside the package whose target the container does not hold.</summary>
    public bool IsMissing => !External && Part is null;

    /// <summary>
    /// What the report calls it: its target or, where that is empty, the relationship itself, as in
    /// <c>xl/worksheets/sheet1.xml#rId2</c>. Never empty.
    /// </summary>
    internal string ReportName => Target.Length > 0 ? Target : $"{Source}#{RelationshipId}";
}

/// <summary>
/// The OPC part graph of FS-01 §2: what the package contains, reached by following
/// relationships from <c>_rels/.rels</c> outward and classifying each by
/// <b>relationship type</b>.
/// </summary>
/// <remarks>
/// <para>No part is ever located by name. §2 states that the conventional names —
/// <c>xl/workbook.xml</c>, <c>xl/worksheets/sheetN.xml</c> — are illustrative, so a producer may
/// put any role anywhere; the graph therefore knows <c>xl/workbook.xml</c> only as "whatever the
/// package's <c>officeDocument</c> relationship pointed at". The two names it does use are
/// fixed by the package format rather than by convention: <c>[Content_Types].xml</c> and the
/// <c>_rels/</c> layout (ECMA-376 Part 2 §9.3, §10.2).</para>
/// <para>Parts whose role is detect-only (§2.2) are recorded and never followed: their read
/// mode is <see cref="PartReadMode.Detected"/> and the walk does not open a
/// <c>.rels</c> part for them, so "never followed" is a property of the graph rather than a rule
/// each reader has to observe. A legacy drawing is the exception: its relationships are read, for
/// the pictures of embedded objects (<see cref="MediaParts"/>) and for those of headers and footers
/// (<see cref="HeaderPictureReader"/>). The warnings those parts carry (W1010–W1013, W1021) are
/// raised by <see cref="DetectOnlyParts"/>, which consumes the finished graph, not here — this
/// type's own warnings are W1003, W1004, W1005, W1006 and W1009.</para>
/// </remarks>
public sealed class OpcPartGraph
{
    private readonly List<GraphPart> _parts;

    private OpcPartGraph(
        ContentTypeMap contentTypes,
        List<GraphPart> parts,
        GraphPart? workbook,
        DocProperties properties,
        bool strictNamespace)
    {
        ContentTypes = contentTypes;
        _parts = parts;
        Workbook = workbook;
        Properties = properties;
        StrictNamespace = strictNamespace;
    }

    /// <summary>What the package says each part is.</summary>
    public ContentTypeMap ContentTypes { get; }

    /// <summary>Every relationship the walk followed or recorded, in discovery order.</summary>
    public IReadOnlyList<GraphPart> Parts => _parts;

    /// <summary>
    /// The main workbook part, or <see langword="null"/> when the walk stopped before reaching
    /// one — which only happens if a fault was raised, so a completed build always has it.
    /// </summary>
    public GraphPart? Workbook { get; }

    /// <summary><c>dc:title</c> and <c>dc:creator</c>, or <see cref="DocProperties.Empty"/>.</summary>
    public DocProperties Properties { get; }

    /// <summary>
    /// Whether the workbook root is in the strict ECMA-376 namespace (§2.3). A fact about the file
    /// that decides nothing: every reader is given the common names, whichever form a part is in.
    /// </summary>
    public bool StrictNamespace { get; }

    /// <summary>Every part with a given role, in discovery order.</summary>
    /// <param name="role">The role.</param>
    /// <returns>The matching parts.</returns>
    public IEnumerable<GraphPart> OfRole(PartRole role) => _parts.Where(part => part.Role == role);

    /// <summary>
    /// Resolves an <c>r:id</c> the way a part's own markup uses it: relative to the part that
    /// declared the relationship.
    /// </summary>
    /// <param name="source">The part whose markup carries the id, or the empty string for the package.</param>
    /// <param name="relationshipId">The <c>r:id</c> value.</param>
    /// <returns>The part, or <see langword="null"/> when the source declares no such relationship.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public GraphPart? Related(string source, string relationshipId)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(relationshipId);

        foreach (GraphPart part in _parts)
        {
            // Relationship ids are unique per source part, not per package, so both halves of
            // the key matter: two sheets may each declare an "rId1".
            if (string.Equals(part.RelationshipId, relationshipId, StringComparison.Ordinal)
                && OpcPartName.Comparer.Equals(part.Source, source))
            {
                return part;
            }
        }

        return null;
    }

    /// <summary>
    /// <see cref="Related"/> for a part that is asked about many of its relationships: they are looked
    /// through once, at the first question.
    /// </summary>
    /// <param name="source">The part, or <see langword="null"/> for none, which has no relationship.</param>
    /// <returns>The relationship of an id, or <see langword="null"/>.</returns>
    internal Func<string, GraphPart?> RelatedTo(string? source)
    {
        Dictionary<string, GraphPart>? related = null;
        return id =>
        {
            if (related is null)
            {
                related = new Dictionary<string, GraphPart>(StringComparer.Ordinal);
                foreach (GraphPart part in source is null ? [] : _parts)
                {
                    if (OpcPartName.Comparer.Equals(part.Source, source))
                    {
                        related.TryAdd(part.RelationshipId, part);
                    }
                }
            }

            return related.GetValueOrDefault(id);
        };
    }

    /// <summary>
    /// Walks the package and builds the graph.
    /// </summary>
    /// <param name="package">The container, already validated by the FS-12 §3 walk.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>The graph.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="InvalidContainerException">
    /// A part FS-01 §1.1 requires is missing or malformed (W1003 or W1004), or the main part
    /// declares the <c>.xlsb</c> binary content type (W1006): <c>invalid-input</c>, exit 3.
    /// </exception>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    public static OpcPartGraph Build(
        GuardedPackage package,
        ResourceGovernor governor,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);

        ContentTypeMap contentTypes = ReadContentTypes(package, governor, report);
        var parts = new List<GraphPart>();

        // The package relationships are the one entry point §2 gives. Required: "the part is
        // skipped, conversion continues" — §1.4's definition of optional — is not available for
        // a part without which there is nothing to convert.
        Classify(package, report, string.Empty, ReadRelationships(package, governor, report, string.Empty, PartRequirement.Required), parts);

        GraphPart? workbook = parts.FirstOrDefault(static part => part.Role == PartRole.Workbook);
        if (workbook?.Part is null)
        {
            throw InvalidContainerException.Identity(
                ParseWarnings.RequiredPartMissing,
                workbook is null
                    ? "workbook (the package declares no officeDocument relationship)"
                    : Describe(workbook.Target, "the package does not hold it"));
        }

        RequireAcceptedMainPart(contentTypes, workbook.Part);

        DocProperties properties = ReadCoreProperties(package, governor, report, parts);

        bool strict = IsStrictNamespace(package, governor, report, workbook.Part);
        if (strict)
        {
            // Nothing deviates: the strict form prints as the common one does (§2.3). FS-09 §3 shows
            // a `rendered` entry in diagnose alone, where a user may ask what form a file is in. The
            // location is the part, as for every entry about the workbook itself (OPEN-12).
            report.Add(
                Features.F_PARSE_StrictOoxml,
                FeatureStatus.Rendered,
                ReportLocation.ForObject(null, workbook.Part.Name));
        }

        Walk(package, governor, report, parts);
        return new OpcPartGraph(contentTypes, parts, workbook, properties, strict);
    }

    /// <summary>
    /// Follows relationships breadth-first from the parts already found, classifying each new
    /// target, until nothing new is reachable.
    /// </summary>
    private static void Walk(
        GuardedPackage package,
        ResourceGovernor governor,
        ReportBuilder report,
        List<GraphPart> parts)
    {
        // Keyed by part name: two relationships may point at the same part (a drawing shared by
        // two sheets), and its relationships must be read once, not once per arrow. This is
        // also what makes a relationship cycle terminate.
        var walked = new HashSet<string>(OpcPartName.Comparer);

        for (int index = 0; index < parts.Count; index++)
        {
            GraphPart part = parts[index];

            // §2.2: detect-only parts are never followed. Unknown parts are never followed
            // either — W1009 has already been raised and the graph will not act on markup it
            // cannot classify.
            if (part.Part is null
                || part.ReadMode == PartReadMode.Detected
                || part.Role == PartRole.Unknown
                || !walked.Add(part.Part.Name))
            {
                continue;
            }

            // A part's relationships are optional in the sense §1.4 means it: absent or
            // unreadable, the part still parses and the conversion continues. The exception is
            // the workbook's own, which reaches the worksheets and styles.
            PartRequirement requirement = part.Role == PartRole.Workbook
                ? PartRequirement.Required
                : PartRequirement.Optional;

            IReadOnlyList<OpcRelationship> relationships =
                ReadRelationships(package, governor, report, part.Part.Name, requirement);

            // Appends to the list being iterated: that is the breadth-first queue, and the
            // for-loop's re-read of Count each iteration is what drains it.
            Classify(package, report, part.Part.Name, relationships, parts);
        }
    }

    private static void Classify(
        GuardedPackage package,
        ReportBuilder report,
        string source,
        IReadOnlyList<OpcRelationship> relationships,
        List<GraphPart> parts)
    {
        foreach (OpcRelationship relationship in relationships)
        {
            RelationshipDefinition? definition = RelationshipRegistry.Find(relationship.Type);

            if (relationship.External)
            {
                // An external target is a URI, not a part name, so it is recorded verbatim and
                // never resolved. Unknown external types still warn: the file is pointing
                // somewhere for a reason FS-01 does not cover.
                parts.Add(new GraphPart(
                    relationship.Id,
                    relationship.Type,
                    source,
                    definition?.Role ?? PartRole.Unknown,
                    definition?.ReadMode ?? PartReadMode.Detected,
                    PartRequirement.Optional,
                    relationship.Target,
                    External: true,
                    Part: null));

                if (definition is null)
                {
                    report.Warn(ParseWarnings.UnknownPart, WarningSeverity.Warn, [relationship.Target]);
                }

                continue;
            }

            OpcPart? found = null;
            if (OpcRelationships.TryResolveTarget(source, relationship.Target, out string? target))
            {
                package.TryGetPart(target, out found);
            }

            if (definition is null)
            {
                // §2.1: an unrecognised relationship type is W1009 (warn) and its target is not
                // read. Named by target rather than by type, matching the template's {part}.
                report.Warn(
                    ParseWarnings.UnknownPart,
                    WarningSeverity.Warn,
                    [target ?? relationship.Target]);
                parts.Add(new GraphPart(
                    relationship.Id,
                    relationship.Type,
                    source,
                    PartRole.Unknown,
                    PartReadMode.Detected,
                    PartRequirement.Optional,
                    target ?? relationship.Target,
                    External: false,
                    found));
                continue;
            }

            if (found is null && definition.Role is PartRole.Worksheet or PartRole.Chartsheet)
            {
                // One of the three W1003 cases FS-01 §1.1's table names: "missing sheet target".
                // The other absences are recorded and left to the reader that wanted the part —
                // §1.1 lists the fatal ones explicitly, and a missing theme is not one of them. A
                // chartsheet is a sheet the row names as much as a worksheet is, so its two roles
                // take one rule.
                throw InvalidContainerException.Identity(
                    ParseWarnings.RequiredPartMissing,
                    Describe(
                        target ?? relationship.Target,
                        definition.Role == PartRole.Chartsheet
                            ? "chartsheet target not in the package"
                            : "worksheet target not in the package"));
            }

            parts.Add(new GraphPart(
                relationship.Id,
                relationship.Type,
                source,
                definition.Role,
                definition.ReadMode,
                definition.Requirement,
                target ?? relationship.Target,
                External: false,
                found));
        }
    }

    private static ContentTypeMap ReadContentTypes(
        GuardedPackage package,
        ResourceGovernor governor,
        ReportBuilder report)
    {
        if (!package.TryGetPart(ContentTypeMap.PartName, out OpcPart? part))
        {
            // Absent: no part can then be declared a workbook main part, so the accepted-type
            // check below fails and the run ends at W1003 — the same outcome, reached by the
            // rule §1.1 already states rather than by a code invented for this case.
            return ContentTypeMap.Empty;
        }

        return PartReader.Read(
            package,
            governor,
            report,
            part,
            PartRequirement.Required,
            ContentTypeMap.Read,
            applyMarkupCompatibility: false) ?? ContentTypeMap.Empty;
    }

    private static IReadOnlyList<OpcRelationship> ReadRelationships(
        GuardedPackage package,
        ResourceGovernor governor,
        ReportBuilder report,
        string source,
        PartRequirement requirement)
    {
        string name = OpcRelationships.RelationshipPartFor(source);
        if (!package.TryGetPart(name, out OpcPart? part))
        {
            return [];
        }

        return PartReader.Read(
            package,
            governor,
            report,
            part,
            requirement,
            OpcRelationships.Read,
            applyMarkupCompatibility: false) ?? [];
    }

    private static void RequireAcceptedMainPart(ContentTypeMap contentTypes, OpcPart workbook)
    {
        string? declared = contentTypes.For(workbook.Name);
        if (MainPartContentTypes.IsAccepted(declared))
        {
            return;
        }

        // §1.1 names .xlsb specifically and gives it its own code: the part is present and
        // identified, so "required part missing or unreadable" would be the wrong sentence. The
        // message says which file format this is and what to do instead. Refused here, off the
        // declared content type, so the binary part is never opened.
        if (MainPartContentTypes.IsBinaryWorkbook(declared))
        {
            throw InvalidContainerException.Identity(ParseWarnings.BinaryWorkbookRefused, workbook.Name);
        }

        // Every other unrecognised type, and an absent one, are the generic W1003 — which must
        // not claim the input is an .xlsb.
        throw InvalidContainerException.Identity(
            ParseWarnings.RequiredPartMissing,
            Describe(workbook.Name, "not a SpreadsheetML main part content type"));
    }

    private static bool IsStrictNamespace(
        GuardedPackage package,
        ResourceGovernor governor,
        ReportBuilder report,
        OpcPart workbook)
    {
        // The root element's namespace and nothing else. The sheet list, the date system and
        // the rest of workbook.xml belong to the workbook model (§4), not to the part graph, and
        // WorkbookReader refuses a root that is no workbook at all. Markup Compatibility is
        // deliberately not applied: a root element cannot sit inside an mc:AlternateContent, and that
        // filter gives every reader the common name of a namespace, where the name as it is written is
        // the question here.
        string? rootNamespace = PartReader.Read(
            package,
            governor,
            report,
            workbook,
            PartRequirement.Required,
            static reader =>
            {
                while (reader.Read())
                {
                    if (reader.NodeType == XmlNodeType.Element)
                    {
                        return reader.NamespaceURI;
                    }
                }

                return string.Empty;
            },
            applyMarkupCompatibility: false);

        return string.Equals(
            rootNamespace,
            OoxmlNamespaces.SpreadsheetMlStrict,
            StringComparison.Ordinal);
    }

    private static DocProperties ReadCoreProperties(
        GuardedPackage package,
        ResourceGovernor governor,
        ReportBuilder report,
        List<GraphPart> parts)
    {
        GraphPart? core = parts.FirstOrDefault(static part => part.Role == PartRole.CoreProperties);
        if (core?.Part is null)
        {
            return DocProperties.Empty;
        }

        return PartReader.Read(
            package,
            governor,
            report,
            core.Part,
            PartRequirement.Optional,
            ParseCoreProperties,
            applyMarkupCompatibility: false) ?? DocProperties.Empty;
    }

    /// <summary>
    /// <c>dc:title</c> and <c>dc:creator</c> only (§2.1). Everything else the core-properties
    /// part carries — revision counters, timestamps, the last-modifying user — is neither read
    /// nor retained: it would be a determinism and privacy hazard in the PDF metadata and
    /// nothing consumes it.
    /// </summary>
    private static DocProperties ParseCoreProperties(XmlReader reader)
    {
        string? title = null;
        string? creator = null;

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element
                || !string.Equals(reader.NamespaceURI, OoxmlNamespaces.DublinCore, StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(reader.LocalName, "title", StringComparison.Ordinal))
            {
                title ??= XmlText.Read(reader);
            }
            else if (string.Equals(reader.LocalName, "creator", StringComparison.Ordinal))
            {
                creator ??= XmlText.Read(reader);
            }
        }

        return new DocProperties(NullIfEmpty(title), NullIfEmpty(creator));
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static string Describe(string part, string detail) =>
        string.Format(CultureInfo.InvariantCulture, "{0} ({1})", part, detail);
}
