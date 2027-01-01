using System.Collections.Frozen;
using System.Collections.Immutable;

namespace Rendlio.Ooxml;

/// <summary>
/// One row of the FS-01 §2.1/§2.2 part tables: a relationship type, the role it confers, how
/// much of the target is read, and whether malformed content is fatal.
/// </summary>
/// <param name="Type">The full relationship-type URI, as written in a <c>.rels</c> part.</param>
/// <param name="Role">What the target is.</param>
/// <param name="ReadMode">How much of it FS-01 §2.1 reads.</param>
/// <param name="Requirement">Whether malformed content is W1004 or W1005 (§1.4).</param>
public sealed record RelationshipDefinition(
    string Type,
    PartRole Role,
    PartReadMode ReadMode,
    PartRequirement Requirement);

/// <summary>
/// The FS-01 §2.1, §2.2 and §2.4 part tables as data, keyed by relationship type. This is the
/// whole of "walk by relationship type": a part's role is whatever the registry says the arrow
/// pointing at it means, and a type absent from the table is <see cref="PartRole.Unknown"/>
/// (W1009) rather than a name to guess at.
/// </summary>
/// <remarks>
/// Every URI in the §2.4 block below is transcribed from a measurement rather than from memory,
/// and no row was written for a type the measurement did not produce. The spelling of a
/// relationship type is the only thing that makes a row live — a misspelled one never matches and
/// is a row claiming coverage it does not have — so the two are kept together: the population
/// sweep and the authoring probe that produced these URIs, with each row's observed count and the
/// part whose <c>.rels</c> declares it, are
/// The unpublished discovery note FS-01-open-14-relationship-population. Types the sweep saw
/// but that no followed part declares (<c>customXmlProps</c>, <c>pivotCacheRecords</c>,
/// <c>externalLinkPath</c>) have no row on purpose: they hang off parts §2.2 never opens, so a row
/// for one would never be reached.
/// </remarks>
public static class RelationshipRegistry
{
    /// <summary>
    /// The prefix FS-01 §2.1 factors out of its "relationship type" column, whose entries are
    /// the suffixes after it.
    /// </summary>
    public const string OfficeDocumentPrefix =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    /// <summary>
    /// What a workbook saved in the strict format writes in place of <see cref="OfficeDocumentPrefix"/>
    /// (FS-01 §2.3).
    /// </summary>
    public const string StrictOfficeDocumentPrefix =
        "http://purl.oclc.org/ooxml/officeDocument/relationships/";

    /// <summary>The prefix for relationships the OPC package itself defines, rather than the format.</summary>
    public const string PackagePrefix = "http://schemas.openxmlformats.org/package/2006/relationships/";

    /// <summary>The prefix for the Microsoft extension relationships FS-01 §2.2 names in full.</summary>
    public const string MicrosoftOfficePrefix = "http://schemas.microsoft.com/office/";

    private static readonly ImmutableArray<RelationshipDefinition> Rows =
    [
        // §2.1 — parts read into the model.
        Office("officeDocument", PartRole.Workbook, PartReadMode.Streamed, PartRequirement.Required),
        Office("worksheet", PartRole.Worksheet, PartReadMode.Streamed, PartRequirement.RequiredWhenReferenced),

        // The type Excel's own save writes for a chartsheet. Its .rels is walked as a worksheet's is,
        // which is what puts its drawing and the chart behind it in the graph. The other two
        // non-worksheet types are below, among those another reader speaks of.
        Office("chartsheet", PartRole.Chartsheet, PartReadMode.Streamed, PartRequirement.RequiredWhenReferenced),
        Office(
            "sharedStrings",
            PartRole.SharedStrings,
            PartReadMode.Streamed,
            PartRequirement.RequiredWhenReferenced),
        Office("styles", PartRole.Styles, PartReadMode.FullyParsed, PartRequirement.Required),
        Office("theme", PartRole.Theme, PartReadMode.FullyParsed, PartRequirement.Optional),
        Office("hyperlink", PartRole.Hyperlink, PartReadMode.MetadataOnly, PartRequirement.Optional),
        Office("drawing", PartRole.Drawing, PartReadMode.Streamed, PartRequirement.Optional),
        Office("chart", PartRole.Chart, PartReadMode.FullyParsed, PartRequirement.Optional),

        // §4.11: where a table stands and the style it asks for. Read, and still not applied:
        // DetectOnlyParts reports a table part as it did when nobody opened one.
        Office("table", PartRole.Table, PartReadMode.Streamed, PartRequirement.Optional),
        Office("pivotTable", PartRole.PivotTable, PartReadMode.Streamed, PartRequirement.Optional),

        // §4.14: the box of buttons that filters a table or a pivot table, and what it filters by.
        new(
            MicrosoftOfficePrefix + "2007/relationships/slicer",
            PartRole.Slicer,
            PartReadMode.Streamed,
            PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2007/relationships/slicerCache",
            PartRole.SlicerCache,
            PartReadMode.Streamed,
            PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2011/relationships/timeline",
            PartRole.Timeline,
            PartReadMode.Streamed,
            PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2011/relationships/timelineCache",
            PartRole.TimelineCache,
            PartReadMode.Streamed,
            PartRequirement.Optional),

        // §4.3: the way from a cell to the error it really holds. The types beside them say how a field
        // is shown in Excel's own cards, and no page has those.
        Office("sheetMetadata", PartRole.Metadata, PartReadMode.Streamed, PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2017/06/relationships/rdRichValue",
            PartRole.RichValues,
            PartReadMode.Streamed,
            PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2017/06/relationships/rdRichValueStructure",
            PartRole.RichValueStructures,
            PartReadMode.Streamed,
            PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2017/06/relationships/rdRichValueTypes",
            PartRole.Housekeeping,
            PartReadMode.Detected,
            PartRequirement.Optional),

        // §4.15 and §6.11: what a form control shows, and which cells show a check box.
        Office("ctrlProp", PartRole.FormControl, PartReadMode.FullyParsed, PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2022/11/relationships/FeaturePropertyBag",
            PartRole.FeatureProperties,
            PartReadMode.FullyParsed,
            PartRequirement.Optional),

        // The one §2.1 row that is a full Microsoft URI rather than an officeDocument/2006
        // suffix, because Excel reaches a chartEx part by a type of its own. Measured on the
        // FS-13 §2 rig at build 16.0.20326 over all six chartEx kinds — treemap, sunburst,
        // histogram, waterfall, box & whisker, funnel — identical for every one
        // (the unpublished oracle-probe record FS-05-open-1-13 §13; fixture spec/fixtures/CHT/chartex).
        // Not from the §2.4 population sweep the remarks above cite: this URI has its own
        // measurement, and the row was written from it rather than from the sweep.
        //
        // Streamed, not FullyParsed: FS-05 §12's detection pass opens the part and its root
        // being outside ChartML is what puts it in F-CHT-other, but §1–§2's model read — the
        // second open that makes the `chart` row above fully parsed — comes back with no model
        // from a part it cannot read, so nothing here is fully parsed.
        //
        // The second open still happens, and it is not free: this row puts a chartEx part on
        // the same PartRole.Chart walk ChartReader.Read takes, so the part is decompressed a
        // second time and its bytes are charged a second time against FS-12 §5's
        // total-uncompressed counter (W8003) before Parse reaches its root test and returns
        // null. FS-05 Open 15 already records that consequence for any chart part.
        new(
            MicrosoftOfficePrefix + "2014/relationships/chartEx",
            PartRole.Chart,
            PartReadMode.Streamed,
            PartRequirement.Optional),
        Office("image", PartRole.Image, PartReadMode.Recorded, PartRequirement.Optional),
        new(
            PackagePrefix + "metadata/core-properties",
            PartRole.CoreProperties,
            PartReadMode.MetadataOnly,
            PartRequirement.Optional),

        // §2.2 — detected and reported only. Never executed, never followed: the read mode is
        // Detected for every row here but one, which is what makes "never followed" structural
        // rather than a rule each reader has to remember.
        new(
            MicrosoftOfficePrefix + "2006/relationships/vbaProject",
            PartRole.VbaProject,
            PartReadMode.Detected,
            PartRequirement.Optional),
        Office("externalLink", PartRole.ExternalLink, PartReadMode.Detected, PartRequirement.Optional),
        Office("connections", PartRole.Connections, PartReadMode.Detected, PartRequirement.Optional),
        Office(
            "pivotCacheDefinition",
            PartRole.PivotCacheDefinition,
            PartReadMode.Detected,
            PartRequirement.Optional),
        Office("customXml", PartRole.CustomXml, PartReadMode.Detected, PartRequirement.Optional),
        Office("comments", PartRole.Comments, PartReadMode.Detected, PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2017/10/relationships/threadedComment",
            PartRole.Comments,
            PartReadMode.Detected,
            PartRequirement.Optional),

        // The one: a legacy drawing's relationships name the pictures by which embedded objects and
        // controls show themselves (§2.1, MediaParts), and those of headers and footers (§4.12).
        Office("vmlDrawing", PartRole.VmlDrawing, PartReadMode.Recorded, PartRequirement.Optional),
        Office("oleObject", PartRole.EmbeddedObject, PartReadMode.Detected, PartRequirement.Optional),
        Office("control", PartRole.EmbeddedObject, PartReadMode.Detected, PartRequirement.Optional),

        // An embedded workbook, document or presentation of Office 2007 and later has this one instead.
        Office("package", PartRole.EmbeddedObject, PartReadMode.Detected, PartRequirement.Optional),
        Office("calcChain", PartRole.CalcChain, PartReadMode.Detected, PartRequirement.Optional),

        // §2.4 — housekeeping. Recorded so the walk accounts for every relationship, never
        // opened, never warned about. The `calcChain` row above is the precedent these extend: a
        // part carrying nothing a page renders from owes the report no sentence. Each row's
        // trailing count is the number of the 768 sampled workbooks that declare it.
        Office("extended-properties", PartRole.Housekeeping, PartReadMode.Detected, PartRequirement.Optional),
        Office("custom-properties", PartRole.Housekeeping, PartReadMode.Detected, PartRequirement.Optional),
        Office("printerSettings", PartRole.Housekeeping, PartReadMode.Detected, PartRequirement.Optional),
        Office("powerPivotData", PartRole.Housekeeping, PartReadMode.Detected, PartRequirement.Optional),
        Office("xmlMaps", PartRole.Housekeeping, PartReadMode.Detected, PartRequirement.Optional),
        Office("queryTable", PartRole.Housekeeping, PartReadMode.Detected, PartRequirement.Optional),
        Office("tableSingleCells", PartRole.Housekeeping, PartReadMode.Detected, PartRequirement.Optional),
        new(
            PackagePrefix + "metadata/thumbnail",
            PartRole.Housekeeping,
            PartReadMode.Detected,
            PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2020/02/relationships/classificationlabels",
            PartRole.Housekeeping,
            PartReadMode.Detected,
            PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2017/10/relationships/person",
            PartRole.Housekeeping,
            PartReadMode.Detected,
            PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2011/relationships/webextensiontaskpanes",
            PartRole.Housekeeping,
            PartReadMode.Detected,
            PartRequirement.Optional),

        // Written by a workbook that several people edit at once, by Excel for a sheet that carries
        // properties of its own, and by Google Sheets for itself. Read off public workbooks.
        Office("revisionHeaders", PartRole.Housekeeping, PartReadMode.Detected, PartRequirement.Optional),
        Office("usernames", PartRole.Housekeeping, PartReadMode.Detected, PartRequirement.Optional),
        Office("customProperty", PartRole.Housekeeping, PartReadMode.Detected, PartRequirement.Optional),
        new(
            "http://customschemas.google.com/relationships/workbookmetadata",
            PartRole.Housekeeping,
            PartReadMode.Detected,
            PartRequirement.Optional),

        // §2.4 — recorded and handed on. Not housekeeping: each of these changes what prints, and
        // the module that will render it owns the report entry. W1009 would say "FS-01 has never
        // seen this" about a construct FS-01 has a milestone for.
        //
        // Four of the five diagram* rows share one role: a SmartArt frame is reported from the drawing
        // model's own graphicFrame, so nothing has to tell those parts apart. The fifth is the diagram's
        // finished drawing. It is a drawing like any other, and followed as one, because its relationships
        // name the pictures its shapes are filled with (FS-19 §9.4).
        Office("themeOverride", PartRole.DeferredToModule, PartReadMode.Detected, PartRequirement.Optional),
        Office("diagramData", PartRole.DeferredToModule, PartReadMode.Detected, PartRequirement.Optional),
        Office("diagramLayout", PartRole.DeferredToModule, PartReadMode.Detected, PartRequirement.Optional),
        Office("diagramColors", PartRole.DeferredToModule, PartReadMode.Detected, PartRequirement.Optional),
        Office(
            "diagramQuickStyle",
            PartRole.DeferredToModule,
            PartReadMode.Detected,
            PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2007/relationships/diagramDrawing",
            PartRole.Drawing,
            PartReadMode.Streamed,
            PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2011/relationships/chartStyle",
            PartRole.DeferredToModule,
            PartReadMode.Detected,
            PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2011/relationships/chartColorStyle",
            PartRole.DeferredToModule,
            PartReadMode.Detected,
            PartRequirement.Optional),

        // The shapes drawn inside a chart: the chart says that it has some, and its report names them.
        Office("chartUserShapes", PartRole.DeferredToModule, PartReadMode.Detected, PartRequirement.Optional),

        // What a cell shows in place of its value: a picture, or a check box. The cell is reported, by its
        // address (F-PARSE-rich-values).
        new(
            MicrosoftOfficePrefix + "2022/10/relationships/richValueRel",
            PartRole.DeferredToModule,
            PartReadMode.Detected,
            PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2022/11/relationships/FeaturePropertyBag",
            PartRole.DeferredToModule,
            PartReadMode.Detected,
            PartRequirement.Optional),

        // Dialog sheets and Excel 4.0 macro sheets: W1024 names the sheet, which its content type tells.
        Office("dialogsheet", PartRole.DeferredToModule, PartReadMode.Detected, PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2006/relationships/xlMacrosheet",
            PartRole.DeferredToModule,
            PartReadMode.Detected,
            PartRequirement.Optional),
    ];

    // Relationship-type URIs are compared case-sensitively: they are XML attribute values, not
    // part names, so the OPC case-folding rule of FS-12 §3.2 does not reach them.
    private static readonly FrozenDictionary<string, RelationshipDefinition> ByType =
        Rows.ToFrozenDictionary(static row => row.Type, StringComparer.Ordinal);

    /// <summary>Every row, in FS-01 §2.1-then-§2.2 table order.</summary>
    /// <remarks>
    /// An <see cref="ImmutableArray{T}"/> rather than an array, for the reason
    /// <see cref="ResourceLimitRegistry.All"/> gives: a static table handed out as
    /// <see cref="IReadOnlyList{T}"/> can be cast back and rewritten process-wide, and this one
    /// decides which parts are followed.
    /// </remarks>
    public static IReadOnlyList<RelationshipDefinition> All => Rows;

    /// <summary>Resolves a relationship type to its row.</summary>
    /// <param name="type">The relationship-type URI from the <c>.rels</c> part.</param>
    /// <returns>The row, or <see langword="null"/> when FS-01 §2 does not list the type.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is null.</exception>
    /// <remarks>
    /// A strict type resolves to the row of its transitional spelling (§2.3), so a package that uses
    /// them is not one with no workbook in it. Whether the workbook is strict is for its root element
    /// to say.
    /// </remarks>
    public static RelationshipDefinition? Find(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return ByType.TryGetValue(Transitional(type), out RelationshipDefinition? row) ? row : null;
    }

    // Measured on packages Excel saved (FS-01 §2.3): the suffixes are the same in both formats but
    // for these two, which strict writes in one word.
    private static string Transitional(string type)
    {
        if (!type.StartsWith(StrictOfficeDocumentPrefix, StringComparison.Ordinal))
        {
            return type;
        }

        string suffix = type[StrictOfficeDocumentPrefix.Length..];
        return OfficeDocumentPrefix + suffix switch
        {
            "extendedProperties" => "extended-properties",
            "customProperties" => "custom-properties",
            _ => suffix,
        };
    }

    // Deliberately no For(PartRole) accessor: the map is many-to-one — `comments` and
    // `threadedComment` both confer Comments, `oleObject` and `control` both confer
    // EmbeddedObject — so a by-role lookup would have to pick one arbitrarily while reading as
    // authoritative. Callers that need the rows walk All.
    private static RelationshipDefinition Office(
        string suffix,
        PartRole role,
        PartReadMode readMode,
        PartRequirement requirement) =>
        new(OfficeDocumentPrefix + suffix, role, readMode, requirement);
}
