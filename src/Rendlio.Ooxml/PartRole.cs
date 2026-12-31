namespace Rendlio.Ooxml;

/// <summary>
/// What a part is, as decided by the relationship that reached it (FS-01 §2.1, §2.2).
/// Roles — never part names: §2 states that conventional names like <c>xl/workbook.xml</c> are
/// illustrative, so a producer is free to place the same role anywhere in the package.
/// </summary>
public enum PartRole
{
    /// <summary>
    /// A relationship type FS-01 §2 does not list. Its target is not read and W1009 is raised;
    /// this is the only role that warns by existing. §2.4 reserves it for a type nobody has
    /// seen — everything Excel routinely writes has a row, so W1009 in a report means the file
    /// points somewhere FS-01 has never measured.
    /// </summary>
    Unknown,

    /// <summary>The main workbook part, reached by the package's <c>officeDocument</c> relationship.</summary>
    Workbook,

    /// <summary>A worksheet part (§3 streams it).</summary>
    Worksheet,

    /// <summary>The shared-string table.</summary>
    SharedStrings,

    /// <summary>The style part: number formats, fonts, fills, borders, xf chains (§6).</summary>
    Styles,

    /// <summary>The theme part: colour scheme and font scheme (§6.7.2).</summary>
    Theme,

    /// <summary>An external hyperlink target. Metadata only — Rendlio never dereferences it.</summary>
    Hyperlink,

    /// <summary>
    /// A spreadsheet DrawingML part. Streamed for its anchors (FS-03 §14) by
    /// <see cref="DrawingReader"/> — the elements that place a frame on the grid and the two
    /// relationships that reach a chart part and a picture's bytes, and nothing else of it.
    /// </summary>
    Drawing,

    /// <summary>
    /// A chart part. Read twice by the charts module: once for FS-05 §12's detection, which
    /// takes element names only, and once into FS-05 §1–§2's <c>ChartSpace</c> model, which takes
    /// the structure §1 lists and the cached series values of §2.
    /// </summary>
    /// <remarks>
    /// Conferred by two relationship types, not one: the ECMA <c>chart</c> type of §2.1, and the
    /// Microsoft <c>chartEx</c> type of the row beside it. A chartEx part is deliberately given
    /// the same role rather than one of its own, because what §12 does with it is decided by its
    /// <em>root element</em> being outside ChartML and not by the arrow that reached it — a rule
    /// that generalises to any later dialect, where a per-dialect role would need a new row and a
    /// new branch for each. The second of the two reads above then produces no model for it,
    /// which is the same outcome <c>CHT/detect-families</c>' <c>dialect.xlsx</c> already pins.
    /// </remarks>
    Chart,

    /// <summary>An image part. Bytes are exposed by id; decoding is the images module's at M1S.</summary>
    Image,

    /// <summary>Package core properties — <c>dc:title</c> and <c>dc:creator</c> only.</summary>
    CoreProperties,

    /// <summary>A VBA project (§2.2). Never executed, never followed — W1010.</summary>
    VbaProject,

    /// <summary>An external-link part (§2.2). Cached values still render — W1011.</summary>
    ExternalLink,

    /// <summary>A data-connections part (§2.2) — W1012.</summary>
    Connections,

    /// <summary>A pivot-cache definition (§2.2). Pivot cells render from cached values — W1012.</summary>
    PivotCacheDefinition,

    /// <summary>A custom-XML part (§2.2) — W1012.</summary>
    CustomXml,

    /// <summary>A comments or threaded-comments part (§2.2) — W1013.</summary>
    Comments,

    /// <summary>
    /// A legacy VML drawing carrying note shapes, and the pictures of embedded objects and controls
    /// (§2.2) — W1013 — or those of headers and footers (§4.12). Its relationships are read, and the part
    /// itself for a header (<see cref="HeaderPictureReader"/>) and for the objects and controls
    /// (<see cref="LegacyDrawingReader"/>).
    /// </summary>
    VmlDrawing,

    /// <summary>
    /// A table (listObject) part, which <see cref="TableReader"/> reads for its range and its style (§4.11, §6.9).
    /// </summary>
    Table,

    /// <summary>An embedded package, OLE object or ActiveX control (§2.2) — W1021.</summary>
    EmbeddedObject,

    /// <summary>The calculation chain (§2.2). Ignored silently: it carries no fidelity.</summary>
    CalcChain,

    /// <summary>
    /// §2.4 housekeeping: a part the package keeps for its own bookkeeping, which carries
    /// nothing a page renders from. Recorded in the graph so the walk still accounts for every
    /// relationship, never opened, and never warned about — <c>docProps/app.xml</c>, custom
    /// properties, <c>printerSettings</c>, the sensitivity label, the thumbnail,
    /// XML maps, query tables, the threaded-comment author list, the Data Model
    /// and add-in task panes all land here. The <see cref="CalcChain"/> row of §2.2 is the
    /// precedent: a part whose absence from the output costs the user nothing owes the report no
    /// sentence.
    /// </summary>
    Housekeeping,

    /// <summary>
    /// §2.4: a part a later milestone will read, recorded now under the module that will own
    /// it. It is not housekeeping — a SmartArt diagram's shapes do change what prints — but it is not
    /// <see cref="Unknown"/> either, and warning W1009 about it would say "FS-01 has never seen this" about a
    /// construct FS-01 has a milestone for. The report entry is the owning module's to make when it lands.
    /// </summary>
    DeferredToModule,

    /// <summary>
    /// §2.4's <c>ctrlProp</c>: the properties of one native form control — a button, a check box,
    /// a list box — which §2.4's hand-off table assigns to the drawing layer. A
    /// <see cref="DeferredToModule"/> row until the drawing layer had an id to report it under;
    /// it now has one (FS-03 §14's <c>F-LAY-form-control</c>), and the role is split out because
    /// the graph records a part's <em>role</em> and not the relationship type that conferred it,
    /// so a reporter that could not tell a <c>ctrlProp</c> from a <c>diagramData</c> could not
    /// report either. Still never opened: the read mode stays
    /// <see cref="PartReadMode.Detected"/>, and one part is one control.
    /// </summary>
    FormControl,

    /// <summary>
    /// A pivot table part. Read for its range and its style (§4.11), which no page applies yet. Its cells
    /// are the sheet's own and print from there.
    /// </summary>
    PivotTable,

    /// <summary>
    /// A chartsheet part (FS-01 §2.1): one chart on one page (FS-03 §4.3), streamed by
    /// <see cref="ChartsheetReader"/> for its print elements and its <c>drawing</c> relationship.
    /// </summary>
    /// <remarks>
    /// A role of its own rather than <see cref="Worksheet"/>'s, because the two are read by different
    /// readers and a consumer pairing sheets with <c>OfRole(Worksheet)</c> parts must not be handed a
    /// part with no cell grid.
    /// </remarks>
    Chartsheet,

    /// <summary>The metadata of the workbook's cells. Read for the way from a cell to its rich value (§4.3).</summary>
    Metadata,

    /// <summary>The rich values. Read for the kinds of errors that a cell's own value cannot name (§4.3).</summary>
    RichValues,

    /// <summary>The structures of the rich values: which of their fields is which (§4.3).</summary>
    RichValueStructures,

    /// <summary>The slicers of one sheet: the caption, the size of the buttons and the style of each (§4.14).</summary>
    Slicer,

    /// <summary>What one slicer filters by, and the items it lists (§4.14).</summary>
    SlicerCache,

    /// <summary>The timelines of one sheet (§4.14).</summary>
    Timeline,

    /// <summary>The axis of one timeline and what is selected on it (§4.14).</summary>
    TimelineCache,
}

/// <summary>
/// How much of a part FS-01 §2.1 reads. The mode is a property of the role, so a reader
/// cannot decide to fully materialise something the FS streams.
/// </summary>
public enum PartReadMode
{
    /// <summary>
    /// Detected and reported; the target's own relationships are never followed and the target is never opened
    /// (§2.2), but for the definition of a pivot cache that a slicer takes its items from (§4.14).
    /// </summary>
    Detected,

    /// <summary>Read forward-only, one element at a time, never materialised as a tree (§3).</summary>
    Streamed,

    /// <summary>
    /// Small enough to hold whole: styles, theme, and — since FS-05 §1–§2's model read — a chart
    /// part, whose <c>ChartSpace</c> the charts module materialises rather than streams.
    /// </summary>
    FullyParsed,

    /// <summary>Only the part's identity or target is taken — no content is parsed.</summary>
    MetadataOnly,

    /// <summary>
    /// Present in the graph by id with its bytes untouched. Media are recorded at M1 and decoded
    /// at M1S — recording them now is what lets the later milestone attach without re-walking the
    /// container. Two roles have left this mode as their readers landed: charts with FS-05 §12,
    /// which opened the part to attribute its constructs and which §1–§2's model read then took to
    /// <see cref="FullyParsed"/>, and <see cref="PartRole.Drawing"/> with FS-03 §14, which reads
    /// its anchors. The walk treats every mode here identically, because it skips only
    /// <see cref="Detected"/>.
    /// </summary>
    Recorded,
}

/// <summary>
/// Whether a malformed part stops the conversion (FS-01 §1.4). This governs
/// <see cref="System.Xml.XmlException"/> mapping only: W1004 for a required part, W1005 for an
/// optional one. Which <em>absences</em> are fatal is a separate, narrower rule — see
/// <see cref="OpcPartGraph"/>.
/// </summary>
public enum PartRequirement
{
    /// <summary>
    /// Malformed content is W1005 (warn), the part is skipped and the conversion continues.
    /// The default: §1.4 states the required side as a closed list, so everything outside it
    /// is optional by construction rather than by assumption.
    /// </summary>
    Optional,

    /// <summary>Malformed content is W1004 (error), result <c>invalid-input</c>, exit 3.</summary>
    Required,

    /// <summary>
    /// Required once something points at it — a selected worksheet, or the shared-string table
    /// when a cell carries <c>t="s"</c>. Unreferenced, it is optional.
    /// </summary>
    RequiredWhenReferenced,
}
