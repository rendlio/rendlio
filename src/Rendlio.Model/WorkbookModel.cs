namespace Rendlio.Model;

/// <summary>
/// Which epoch a workbook's date serials count from (FS-01 §4.4). The system is 1904 iff
/// <c>xl/workbook.xml</c> carries <c>workbookPr/@date1904</c>; the two epochs are 1462 days
/// apart, so reading this wrong shifts every date in the file by just over four years.
/// </summary>
/// <remarks>
/// A workbook that declares <c>conformance="strict"</c> has either epoch and a plainer calendar: no
/// leap day in 1900, no day zero, and no date below zero in either system.
/// </remarks>
public enum DateSystem
{
    /// <summary>
    /// The 1900 system, including the fictitious 1900 leap day at serial 60 and "day zero" at
    /// serial 0 (FS-01 §4.4). The default: absent <c>@date1904</c> means this.
    /// </summary>
    Date1900,

    /// <summary>The 1904 system: serial 0 is 1904-01-01 and there is no leap-day anomaly.</summary>
    Date1904,

    /// <summary>
    /// The 1900 system of a strict workbook: serial 0 is 1899-12-30 and the days are counted straight
    /// through, so that serials from 61 on name the same dates as in <see cref="Date1900"/>.
    /// </summary>
    Strict1900,

    /// <summary>
    /// The 1904 system of a strict workbook: the dates of <see cref="Date1904"/>, and a negative value
    /// is no date, where <see cref="Date1904"/> prints one with a minus.
    /// </summary>
    Strict1904,
}

/// <summary>What a <see cref="DateSystem"/> says, asked one thing at a time.</summary>
public static class DateSystems
{
    /// <summary>Whether serial 0 is 1904-01-01.</summary>
    /// <param name="system">The workbook's date system.</param>
    /// <returns>Whether it is the 1904 system, of a strict workbook or of another.</returns>
    public static bool Is1904(this DateSystem system) => system is DateSystem.Date1904 or DateSystem.Strict1904;

    /// <summary>Whether the workbook declares <c>conformance="strict"</c> (FS-01 §4.4).</summary>
    /// <param name="system">The workbook's date system.</param>
    /// <returns>Whether its calendar is the strict one.</returns>
    public static bool IsStrict(this DateSystem system) => system is DateSystem.Strict1900 or DateSystem.Strict1904;
}

/// <summary>
/// What the workbook contains that Rendlio detects but does not act on (FS-01 §4.1, §4.5
/// rule 4). Every member is a fact about the input, never a decision about the output — the
/// warnings and report entries these facts justify are raised by the readers that discover
/// them, not by this record.
/// </summary>
/// <param name="VbaProject">A <c>vbaProject.bin</c> part is present (§2.2, W1010). Macros are never executed.</param>
/// <param name="ExternalLinks">One or more <c>externalLink</c> parts are present (§2.2, W1011). Cached values still render.</param>
/// <param name="Connections">A <c>connections</c> part is present (§2.2, W1012).</param>
/// <param name="PivotCaches">One or more <c>pivotCacheDefinition</c> parts are present (§2.2, W1012).</param>
/// <param name="CustomXml">One or more <c>customXml</c> parts are present (§2.2, W1012).</param>
/// <param name="StrictNamespace">
/// The workbook root is in the strict ECMA-376 namespace (§2.3). Changes nothing that prints: the
/// model holds the same content for either form of the format.
/// </param>
/// <param name="ManualCalculation">
/// <c>calcPr/@calcMode</c> is <c>manual</c> (§4.5 rule 4). Changes nothing at M1 — cached
/// values still render — and is report-visible.
/// </param>
/// <param name="FullCalcOnLoad">
/// <c>calcPr/@fullCalcOnLoad</c> is set (§4.5 rule 4). The staleness warning this feeds
/// (W6002) belongs to FS-11, which owns the W6xxx range; FS-01 only records the flag.
/// </param>
/// <remarks>
/// §4.1's comment lists exactly these detections ("vba, externalLinks, connections, pivots,
/// customXml, strictNs") and §4.5 rule 4 adds the two calculation flags. Nothing else is
/// carried — notably not workbook protection, which §4.9 detects and reports (W1027) without
/// putting on the model, because it has no rendering effect for anything downstream to consult.
/// </remarks>
public sealed record WorkbookDetections(
    bool VbaProject,
    bool ExternalLinks,
    bool Connections,
    bool PivotCaches,
    bool CustomXml,
    bool StrictNamespace,
    bool ManualCalculation,
    bool FullCalcOnLoad)
{
    /// <summary>
    /// <c>calcPr/@fullPrecision="0"</c>: Excel calculates with the numbers as they are shown, rounded.
    /// </summary>
    public bool PrecisionAsDisplayed { get; init; }

    /// <summary>
    /// No Excel says that it calculated the saved results: <c>fileVersion</c> or <c>calcPr/@calcId</c> is absent. Excel
    /// calculates such a workbook on opening it, for good reason: some programs save 0 for every formula (FS-11 §3.1).
    /// </summary>
    public bool ResultsOfNoExcel { get; init; }

    /// <summary>Nothing detected — the value for a workbook with none of these parts or flags.</summary>
    public static WorkbookDetections None { get; } = new(
        VbaProject: false,
        ExternalLinks: false,
        Connections: false,
        PivotCaches: false,
        CustomXml: false,
        StrictNamespace: false,
        ManualCalculation: false,
        FullCalcOnLoad: false);
}

/// <summary>
/// The immutable workbook model of FS-01 §4.1 — stage 2 of the pipeline (FS-00 §3). Everything
/// downstream of parsing reads this and nothing else reads the input file.
/// </summary>
/// <param name="DateSystem">The calendar meaning of every date serial in the workbook (§4.4).</param>
/// <param name="Sheets">The sheets in workbook order; <see cref="Sheet.Index"/> is the position.</param>
/// <param name="DefinedNames">
/// Every <c>definedName</c>, in document order, including the ones whose reference text failed
/// §4.6's grammar — those are recorded and reported rather than dropped.
/// </param>
/// <param name="DocProps">
/// <c>dc:title</c> and <c>dc:creator</c>, or <see langword="null"/> when there is neither —
/// whether because the package declares no core-properties part or because the part declares no
/// title and no creator. The two are one fact to the PDF emitter, which has nothing to write
/// either way.
/// </param>
/// <param name="Detections">What the workbook contains that is detected and not acted on.</param>
/// <remarks>
/// Two members §4.1 lists are deliberately absent until the styles front lands them:
/// <c>StyleTable Styles</c> and <c>ResolvedTheme Theme</c> (§6). They are omitted rather than
/// stubbed, because a placeholder type would be a public shape every consumer compiles against
/// and then has to be broken to correct.
/// </remarks>
public sealed record WorkbookModel(
    DateSystem DateSystem,
    IReadOnlyList<Sheet> Sheets,
    IReadOnlyList<DefinedName> DefinedNames,
    DocProperties? DocProps,
    WorkbookDetections Detections)
{
    /// <summary>
    /// <c>bookViews/workbookView/@activeTab</c> — the position, in <c>workbook.xml</c>'s own
    /// <c>sheets</c> element, of the sheet the workbook was last looking at: the number
    /// <see cref="Sheet.Index"/> carries, and not a position in <see cref="Sheets"/>, which is a
    /// different number for a workbook with a dropped element (FS-01 OPEN-20). <c>0</c> when the
    /// attribute is absent, which is the schema's own default.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Read by exactly one thing and stored rather than resolved.</b> FS-10 §2's
    /// <c>--active-sheet</c> is the only consumer: it is what mirrors the "Active sheet(s)" default
    /// of Excel's Save-as-PDF dialog, and it is deliberately not what the command's own default
    /// does — FS-13 §2.2's oracle rig drives <c>Workbook.ExportAsFixedFormat</c>, which exports the
    /// whole workbook. Two Excel defaults, both real, never conflated.
    /// </para>
    /// <para>
    /// <b>Recorded verbatim, including a value that names no sheet.</b> A stale view index — one
    /// past the last sheet, or one in a dropped element's gap — is not repaired here: the model
    /// states what the file says, and the one flag that reads it refuses such a workbook with
    /// FS-10 §4's exit 3 rather than
    /// silently printing sheet <c>0</c> (FS-00 §3 R2). A run that never passes the flag never looks
    /// at it, so a stale index costs an ordinary conversion nothing.
    /// </para>
    /// <para>
    /// An <c>init</c> property and not a sixth positional parameter, per FS-14 §7 rule 3: every
    /// existing five-argument construction keeps compiling and reads <c>0</c>, which is the
    /// attribute's own default.
    /// </para>
    /// </remarks>
    public int ActiveTab { get; init; }

    /// <summary>
    /// Every <c>xl/media/*</c> part FS-01 §2.1's images module admitted, keyed by OPC part name:
    /// the payloads a picture frame's <see cref="DrawingFrame.ImagePartName"/> resolves to. Empty
    /// for a workbook with no anchored picture, and empty for every model built by a read that did
    /// not run that module.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Not every <c>image</c> part in the package, and deliberately fewer.</b> §2.1 admits the
    /// pass-through pair — JPEG and PNG — verbatim, and a BMP, GIF or TIFF as the PNG it is
    /// transcoded to (RE-1253), keyed by its own part name; an EMF or WMF is permanently out and a
    /// format §2.1 does not name is not decoded, and each is reported where it is classified rather
    /// than carried here as bytes nothing can use. A part reached from a <em>worksheet</em> (the
    /// sheet background, FS-03 §10) or from a <em>chart</em> (FS-05) is not an anchored picture and
    /// is not here either, and nor is a part only frames that do not print anchor. A part whose header
    /// will not read, one whose declared bounds breach FS-12 §5's <c>RENDLIO_MAX_IMAGE_PIXELS</c>, and a
    /// raster its decoder refused are all reported and all absent — so a key's presence is the whole
    /// of the statement "these bytes are usable", and a consumer that finds no entry for a frame's
    /// <see cref="DrawingFrame.ImagePartName"/> needs no second question.
    /// </para>
    /// <para>
    /// <b>Keyed case-insensitively, by <see cref="StringComparer.OrdinalIgnoreCase"/>.</b> OPC part
    /// names compare that way — <c>Rendlio.Ooxml.OpcPartName.Comparer</c> is what the container
    /// walk and the part graph both use — and a frame's <c>@r:embed</c> is resolved through the
    /// same graph, so a workbook that spells one part <c>/xl/media/Image1.PNG</c> in the content
    /// types and <c>/xl/media/image1.png</c> in a relationship reaches one entry rather than two.
    /// The comparer is named here rather than borrowed because FS-00 §4 puts this project below
    /// <c>Rendlio.Ooxml</c> and it cannot reference it; the two are the same comparison, and
    /// <c>MediaNormalisationTests</c> is where they are held equal from the side that sees both.
    /// </para>
    /// <para>
    /// <b>One part, one entry, however many frames anchor it.</b> The dictionary is about payloads;
    /// two pictures of one logo are two <see cref="DrawingFrame"/>s over one
    /// <see cref="MediaImage"/>, which is also why a report entry about the <em>picture</em> is
    /// counted per frame and one about the <em>bytes</em> is counted per part (FS-01 §2.1).
    /// </para>
    /// <para>
    /// An <c>init</c> property and not a sixth positional parameter, for the reason
    /// <see cref="ActiveTab"/> gives: FS-14 §7 rule 3, and every existing five-argument
    /// construction keeps compiling and reads empty.
    /// </para>
    /// </remarks>
    public IReadOnlyDictionary<string, MediaImage> Media { get; init; } = NoMedia;

    /// <summary>
    /// The slicers by name, without regard to case (FS-01 §4.14). Empty when no sheet has one.
    /// </summary>
    public IReadOnlyDictionary<string, Slicer> Slicers { get; init; } =
        new Dictionary<string, Slicer>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The timelines by name, without regard to case (FS-01 §4.14). Empty when no sheet has one.
    /// </summary>
    public IReadOnlyDictionary<string, Timeline> Timelines { get; init; } =
        new Dictionary<string, Timeline>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The value <see cref="Media"/> defaults to: empty, and carrying the comparer a populated one
    /// would, so that a consumer cannot observe a different lookup rule from a workbook that
    /// happens to anchor no picture.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, MediaImage> NoMedia =
        new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase);
}
