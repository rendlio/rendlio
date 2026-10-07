using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads <c>xl/styles.xml</c> into a <see cref="StyleTable"/>: FS-01 §6.1's tables, §6.2's xf
/// records and §6.3's number-format id plumbing.
/// </summary>
/// <remarks>
/// <para>The part is "fully parsed (bounded, small)" (§2.1) and <b>required</b> when present:
/// §1.4 lists styles among the parts whose <see cref="XmlException"/> is <b>W1004</b>, exit 3.
/// Its <em>absence</em> is not an error — §6.1 gives a workbook without one the synthetic defaults
/// of <see cref="StyleTable.Synthetic"/>, with no warning, because a file that declares no styles
/// renders every cell in the default format faithfully.</para>
/// <para><b>What this reader does not read.</b> The contents of a <c>font</c>, <c>border</c> or
/// <c>dxf</c> record — §6.4, §6.6 and the dxf half of §6.2 — belong to the fronts that own those
/// sections. Each is counted and consumed, which is what gives an <c>xf</c>'s ids something to be
/// range-checked against, and the element seams below are where those fronts attach. §6.5's
/// <c>fill</c> records have already taken that seam: they are read through
/// <see cref="FillReader"/>, and their <em>count</em> is now just how many there are.</para>
/// <para><b>A fill's colours are resolved after the walk, not during it.</b> §6.7's <c>@indexed</c>
/// rung reads the workbook palette, and the palette comes from <c>colors/indexedColors</c> —
/// <c>CT_Stylesheet</c>'s <em>last</em> child, where <c>fills</c> is its third. So the walk collects
/// drafts and <c>StylesPass.Complete</c> resolves them, for the same reason §6.3's unknown-id check
/// is deferred there: no verdict may depend on the order a producer wrote the tables in.</para>
/// <para>The walk is depth-keyed rather than name-keyed, the way <see cref="WorksheetReader"/>'s
/// is and for the same reason: <c>numFmt</c> is a child of <c>numFmts</c> <em>and</em> of every
/// <c>dxf</c>, <c>color</c> occurs in fonts, fills, borders and dxfs alike, and <c>xf</c> means
/// something different inside <c>cellXfs</c> than inside <c>cellStyleXfs</c>. Matching a local name
/// at any depth would read all of them as the same thing.</para>
/// </remarks>
public static class StyleTableReader
{
    private const string NumberFormatsElement = "numFmts";
    private const string NumberFormatElement = "numFmt";
    private const string FontsElement = "fonts";
    private const string FontElement = "font";
    private const string FillsElement = "fills";
    private const string FillElement = "fill";
    private const string BordersElement = "borders";
    private const string BorderElement = "border";
    private const string CellStyleFormatsElement = "cellStyleXfs";
    private const string CellFormatsElement = "cellXfs";
    private const string FormatElement = "xf";
    private const string CellStylesElement = "cellStyles";
    private const string CellStyleElement = "cellStyle";
    private const string DifferentialFormatsElement = "dxfs";
    private const string DifferentialFormatElement = "dxf";
    private const string TableStylesElement = "tableStyles";
    private const string TableStyleElement = "tableStyle";
    private const string ColorsElement = "colors";
    private const string IndexedColorsElement = "indexedColors";
    private const string RgbColorElement = "rgbColor";
    private const string AlignmentElement = "alignment";
    private const string ProtectionElement = "protection";

    /// <summary>
    /// The schema path a malformed palette entry is reported under (FS-09 §5: name the place,
    /// never the value). The 1-based position is part of the place — §6.7.1's override is
    /// positional, so "which entry" is the actionable half — and it is what keeps <em>n</em> bad
    /// entries from producing <em>n</em> byte-identical warnings. Spelled the way
    /// <see cref="WorkbookReader"/> spells <c>sheets/sheet[n]</c>.
    /// </summary>
    private const string PaletteEntryElement = "colors/indexedColors/rgbColor";

    /// <summary>
    /// The deviation wording for <c>F-STY-numfmt-table</c>. One sentence for every occurrence,
    /// because <see cref="ReportBuilder.Add"/> keeps the first non-null detail for an aggregate and
    /// a per-occurrence wording would make which one survives depend on read order.
    /// </summary>
    internal const string UnknownNumberFormatDetail =
        "A cell format names a numFmtId that neither the workbook's own numFmts nor FS-02 §16's "
        + "built-in ids define, so FS-01 §6.3's General applied. The warning beside this entry "
        + "names the id.";

    /// <summary>
    /// Reads the workbook's style part.
    /// </summary>
    /// <param name="package">The container, already validated by the FS-12 §3 walk.</param>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="governor">
    /// The run's governor. Its <see cref="ResourceLimits.MaxStyles"/> is enforced here (FS-12 §5,
    /// W8103) and its <see cref="ResourceGovernor.EntryCheckpointInterval"/> cadence is kept over
    /// the style records (§6 item 3).
    /// </param>
    /// <param name="report">The run accumulator; W2001, W2007 and W2010 land here.</param>
    /// <param name="theme">
    /// The workbook's theme, from <see cref="ThemeReader.Read"/>, or <see langword="null"/> when the
    /// package holds none. Needed because §6.5's fills carry <c>color</c> elements and §6.7's
    /// <c>@theme</c> rung resolves against it; passing none sends such a colour down §6.7's
    /// theme-slot-unavailable arm, which is <b>W2002</b> and the context default.
    /// </param>
    /// <returns>
    /// The style table, or <see cref="StyleTable.Synthetic"/> when the workbook points at no style
    /// part (FS-01 §6.1).
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="InvalidContainerException">The part is malformed: W1004, exit 3 (§1.4).</exception>
    /// <exception cref="ResourceLimitException">
    /// The part declares more <c>cellXfs</c> records than <see cref="ResourceLimits.MaxStyles"/>
    /// allows (FS-12 §5, W8103): <c>resource-limit</c>, exit 4.
    /// </exception>
    public static StyleTable Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        ResolvedTheme? theme = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);

        if (FindStyles(graph) is not OpcPart part)
        {
            // §6.1: "Missing styles.xml → synthetic defaults". Nothing is reported — an optional
            // part that is not there is not a finding, and every cell still renders as written.
            return StyleTable.Synthetic;
        }

        var pass = new StylesPass(report, governor, part.Name, theme);
        _ = PartReader.Read(package, governor, report, part, PartRequirement.Required, pass.Run)

            // Unreachable: PartReader returns null only for an *optional* part it skipped (§1.4),
            // and §1.4 lists styles among the required ones — a malformed styles part is W1004 and
            // ends the run before this.
            ?? throw new InvalidOperationException("The style part yielded no content.");

        return pass.Complete();
    }

    /// <summary>
    /// The style part the <em>workbook</em> points at, the way <see cref="ThemeReader"/> finds the
    /// theme: by relationship source, never by part name (§2).
    /// </summary>
    private static OpcPart? FindStyles(OpcPartGraph graph)
    {
        if (graph.Workbook?.Part is not OpcPart workbook)
        {
            return null;
        }

        return graph.OfRole(PartRole.Styles)
            .FirstOrDefault(styles => string.Equals(styles.Source, workbook.Name, StringComparison.Ordinal))
            ?.Part;
    }

    /// <summary>
    /// One pass over one style part. A class rather than a static walk because the pass carries a
    /// dozen accumulators and the FS-12 checkpoint counter, and <see cref="PartReader"/> wants a
    /// single <c>Func&lt;XmlReader, T&gt;</c>.
    /// </summary>
    private sealed class StylesPass(
        ReportBuilder report,
        ResourceGovernor governor,
        string partName,
        ResolvedTheme? theme)
    {
        private readonly List<CellFormat> _cellFormats = [];
        private readonly List<CellFormat> _namedFormats = [];
        private readonly List<NamedCellStyle> _namedStyles = [];
        private readonly Dictionary<int, string> _numberFormats = [];
        private readonly List<Rgba> _paletteOverride = [];
        private readonly List<FillDraft> _fills = [];
        private readonly SortedSet<int> _referencedNumberFormatIds = [];
        private readonly SortedSet<int> _outOfRangeStyleXfIds = [];

        // FS-12 §6 item 3's cadence, taken through the primitive rather than through arithmetic of
        // this pass's own — see CheckpointCounter's remarks.
        private readonly CheckpointCounter _entries = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);

        private readonly ReportLocation _location = ReportLocation.ForObject(null, partName);

        private string? _openChild;
        private int _fontCount;
        private int _borderCount;
        private int _differentialFormatCount;
        private int _tableStyleCount;
        private bool _indexedColorsTaken;

        /// <summary>The parse callback handed to <see cref="PartReader"/>.</summary>
        /// <param name="reader">A hardened, MC-filtered reader over the part.</param>
        /// <returns>This pass, so <see cref="PartReader"/>'s reference-type constraint is met.</returns>
        internal StylesPass Run(XmlReader reader)
        {
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (!Ours(reader))
                {
                    // §2.3: markup in a namespace this module does not read is consumed whole
                    // rather than stepped over, so a `xf` one level inside an mc:Ignorable wrapper
                    // cannot be mistaken for a child of `cellXfs` (FS-01 OPEN-23 (f) applies the
                    // same reading to the worksheet part).
                    XmlSubtree.Skip(reader);
                    continue;
                }

                switch (reader.Depth)
                {
                    case 0:
                        // The `styleSheet` root itself; its children are the next case.
                        break;

                    case 1:
                        // Recorded before dispatching so a depth-2 element can be matched against
                        // the table it is actually in. Exact for the reason WorksheetReader's is:
                        // every element is either walked into here or consumed whole, so nothing
                        // else can be open.
                        _openChild = reader.LocalName;
                        DispatchTable(reader);
                        break;

                    case 2:
                        DispatchRecord(reader);
                        break;

                    default:
                        // Unreachable while every record above is consumed by its own reader.
                        // Kept as the backstop that makes that an invariant.
                        XmlSubtree.Skip(reader);
                        break;
                }
            }

            // A small styles part still has to observe cancellation and the deadline, and the
            // per-entry counter only fires every 10 000 records.
            governor.Checkpoint(PipelineStage.Parse);
            return this;
        }

        /// <summary>Assembles the table and raises the findings the whole part decides.</summary>
        internal StyleTable Complete()
        {
            CollectOutOfRangeStyleXfIds();

            // §6.2 — reporting only, once per distinct out-of-range value: `@xfId` is a
            // back-pointer, so the same unresolved reference repeated across a thousand xfs is one
            // fact about the file, and a thousand identical warnings would bury the rest of the
            // report. Ascending order, because a SortedSet iterated is deterministic and FS-09 §6's
            // final ordering ties on code and location for all of them.
            foreach (int xfId in _outOfRangeStyleXfIds)
            {
                report.Warn(ParseWarnings.XfIdOutOfRange, WarningSeverity.Warn, [xfId], _location);
            }

            // A part that declares no cellXfs states no cell format at all, so §6.1's synthetic
            // xf 0 stands in — the same reading as a missing part, and the alternative would make
            // every cell in the workbook resolve through StyleTable.TryResolve's out-of-range arm
            // and be reported as addressing nothing (FS-01 OPEN-28).
            IReadOnlyList<CellFormat> cellFormats = _cellFormats.Count > 0 ? _cellFormats : [CellFormat.Default];

            // Built before the fills because §6.7's @indexed rung reads it, and the whole part has
            // now been seen — which is the point of deferring the fills this far (§6.7.1).
            IndexedPalette palette = _paletteOverride.Count > 0
                ? IndexedPalette.WithOverride(_paletteOverride)
                : IndexedPalette.Default;

            // Which fill slots a declared format can select. §6.5's W2003/W2004 are raised only
            // for these: a `fills` entry no `xf` names paints nothing, and Excel writes a bare
            // unreferenced `gray125` at fillId 1 into every workbook it authors, so reporting per
            // slot would put an `approximated` deviation and exit 1 on every faithful conversion
            // (FS-01 OPEN-29 (k)). Built from `cellFormats` rather than from `_cellFormats` so a
            // part declaring no cellXfs still counts §6.1's synthetic xf 0's fill 0 as selectable.
            //
            // `cellStyleXfs` counts too, deliberately conservatively: §6.2 says its content "can
            // never change a cell's appearance", which would make the narrower `cellXfs`-only set
            // the tighter reading — but no fixture distinguishes them and over-reporting a slot the
            // file did name is the safer half of OPEN-29 (k) to be wrong about.
            HashSet<int> selectable =
            [
                .. cellFormats.Select(static format => format.FillId),
                .. _namedFormats.Select(static format => format.FillId),
            ];

            // Document order throughout: `fillId` indexes this list, and W2003/W2004 come out in
            // the order the part wrote its fills, which FS-09 §6's stable warning sort preserves.
            List<Fill> fills = [];
            for (int fillId = 0; fillId < _fills.Count; fillId++)
            {
                fills.Add(_fills[fillId].Resolve(
                    theme,
                    palette,
                    report,
                    _location,
                    selectable.Contains(fillId)));
            }

            var table = new StyleTable(
                cellFormats,
                _namedFormats,
                _namedStyles,
                _numberFormats,
                _fontCount,
                fills,
                _borderCount,
                _differentialFormatCount,
                _tableStyleCount,
                palette);

            // §6.3's effective id resolution — "custom table first, then the FS-02 §16 built-in
            // table, else W2001 + General" — asked of the table this call is about to return, so
            // the report and the table cannot disagree about an id whichever order the part wrote
            // its tables in. Once per distinct id, ascending: the alternative is one warning per
            // referencing xf, saying the same sentence about the same id repeatedly, and FS-02 §16
            // spells its own sibling rule "emit W2103 once per id".
            List<int> unknown = [.. _referencedNumberFormatIds.Where(id => !table.IsKnownNumberFormatId(id))];
            foreach (int id in unknown)
            {
                report.Warn(ParseWarnings.UnknownNumberFormatId, WarningSeverity.Warn, [id], _location);
            }

            report.Add(
                Features.F_STY_NumfmtTable,
                unknown.Count > 0 ? FeatureStatus.Approximated : FeatureStatus.Rendered,
                _location,
                unknown.Count > 0 ? UnknownNumberFormatDetail : null);

            // §6.2 read as written. `rendered` even when an `@xfId` was out of range: the section
            // is explicit that such a value "has no effect on the resolved format", so nothing was
            // approximated and claiming otherwise would put a false sentence in the report.
            report.Add(Features.F_STY_XfResolution, FeatureStatus.Rendered, _location);

            return table;
        }

        /// <summary>One child of <c>styleSheet</c> — the tables of FS-01 §6.1.</summary>
        /// <remarks>
        /// The tables this pass walks into are left open; everything else is consumed whole. That
        /// includes <c>extLst</c> and any producer element, and it is what keeps the depth-2
        /// dispatch below exact.
        /// </remarks>
        private static void DispatchTable(XmlReader reader)
        {
            switch (reader.LocalName)
            {
                case NumberFormatsElement:
                case FontsElement:
                case FillsElement:
                case BordersElement:
                case CellStyleFormatsElement:
                case CellFormatsElement:
                case CellStylesElement:
                case DifferentialFormatsElement:
                case TableStylesElement:
                case ColorsElement:
                    // Walked into for the records below. An empty element has no children, so the
                    // depth-2 arm simply never fires for it.
                    break;

                default:
                    XmlSubtree.Skip(reader);
                    break;
            }
        }

        /// <summary>
        /// One record — matched only inside the table §6.1 places it in, so the same name elsewhere
        /// is markup this pass ignores rather than content it adopts.
        /// </summary>
        private void DispatchRecord(XmlReader reader)
        {
            switch (reader.LocalName)
            {
                case NumberFormatElement when Inside(NumberFormatsElement):
                    ReadNumberFormat(reader);
                    break;

                // §6.4/§6.5/§6.6 own what is inside these; §6.1 needs only how many slots there
                // are, so an xf's ids can be range-checked. This is the seam those fronts attach
                // to: each replaces its counter with a record reader and leaves the rest alone.
                case FontElement when Inside(FontsElement):
                    _fontCount++;
                    break;

                // §6.5, through FillReader: the record is read here and its colours are resolved
                // in Complete, once the palette is known. Returns rather than breaks because
                // FillReader leaves the reader on the `fill` end tag, which the shared
                // XmlSubtree.Skip below would then read straight past.
                case FillElement when Inside(FillsElement):
                    ReadFill(reader);
                    return;

                case BorderElement when Inside(BordersElement):
                    _borderCount++;
                    break;

                // W2006 and the per-property overlay belong to the CF front (§6.2); §6.1 records
                // the slot count so an index can be checked against it.
                case DifferentialFormatElement when Inside(DifferentialFormatsElement):
                    _differentialFormatCount++;
                    break;

                // §6.1: "tableStyles (recorded only)". Table-style banding is not applied at M1
                // (W1026, OPEN-8), and the warning belongs to the reader that finds the table part.
                case TableStyleElement when Inside(TableStylesElement):
                    _tableStyleCount++;
                    break;

                case FormatElement when Inside(CellStyleFormatsElement):
                    _namedFormats.Add(ReadFormat(reader));
                    return;

                case FormatElement when Inside(CellFormatsElement):
                    ReadCellFormat(reader);
                    return;

                case CellStyleElement when Inside(CellStylesElement):
                    ReadCellStyle(reader);
                    break;

                case IndexedColorsElement when Inside(ColorsElement) && !_indexedColorsTaken:
                    // First wins: §6.7.1 speaks of "the" indexedColors list and CT_Colors declares
                    // it once, so a second one states nothing the section defines.
                    _indexedColorsTaken = true;
                    ReadIndexedColors(reader);
                    return;

                default:
                    // `mruColors`, a producer's own record, or one of §6.1's names written where
                    // §6.1 does not put it. Consumed whole, never walked into.
                    XmlSubtree.Skip(reader);
                    return;
            }

            _entries.Advance();
            XmlSubtree.Skip(reader);
        }

        /// <summary>
        /// One <c>fills/fill</c> (FS-01 §6.5), left on its end tag by <see cref="FillReader"/>.
        /// </summary>
        /// <remarks>
        /// No cap of its own: FS-12 §5's <c>RENDLIO_MAX_STYLES</c> is the format's ceiling on
        /// <c>cellXfs</c> and §5 gives the <c>fills</c> table none. What bounds this list is the
        /// part's own size, which the container guards already cap, and the per-entry checkpoint is
        /// what keeps a large table cancellable.
        /// </remarks>
        private void ReadFill(XmlReader reader)
        {
            _fills.Add(FillReader.Read(reader, report, _location));
            _entries.Advance();
        }

        /// <summary>
        /// One <c>cellXfs/xf</c>, against the FS-12 §5 style cap.
        /// </summary>
        /// <remarks>
        /// The cap is counted on <c>cellXfs</c> entries alone — the table every cell in the
        /// workbook indexes, and the one whose 65 490 ceiling is the format's own. It trips on the
        /// record that would pass it rather than after the table is read, so a part declaring
        /// millions is refused without materialising them: W8103's message quotes the limit, not
        /// the count, so nothing is lost by not finishing the count.
        /// </remarks>
        private void ReadCellFormat(XmlReader reader)
        {
            if (_cellFormats.Count >= governor.Limits.MaxStyles)
            {
                throw new ResourceLimitException(LimitKind.Styles, governor.Limits.MaxStyles);
            }

            CellFormat format = ReadFormat(reader);
            _cellFormats.Add(format);

            // Only the reference is recorded here; §6.3's existence check runs in Complete, against
            // the finished table. Checking it now would make the verdict depend on whether numFmts
            // came before cellXfs in the part — CT_Stylesheet's sequence says it does, but this
            // reader is order-agnostic everywhere else, and a producer that wrote them the other way
            // round would take a W2001 for an id the very same StyleTable answers `true` for.
            //
            // Only cellXfs is recorded: a cellStyleXfs entry never reaches a cell (§6.2), so
            // warning about its id would report a substitution that never happens.
            _referencedNumberFormatIds.Add(format.NumberFormatId);
        }

        /// <summary>
        /// One <c>xf</c> element, from either table, left on its end tag.
        /// </summary>
        /// <remarks>
        /// The four id attributes are read as "the attribute, defaulting to 0" rather than as
        /// nullable presence, which is what §6.2 instructs: the schema default for each <em>is</em>
        /// 0, so an absent attribute and an explicit <c>="0"</c> are the same document and a
        /// nullable id would model a distinction the format cannot express. The six <c>apply*</c>
        /// flags are not read at all — §6.2 measured them as having no effect on any of the six
        /// groups.
        /// </remarks>
        private CellFormat ReadFormat(XmlReader reader)
        {
            int numberFormatId = Id(reader, "numFmtId", "xf/@numFmtId");
            int fontId = Id(reader, "fontId", "xf/@fontId");
            int fillId = Id(reader, "fillId", "xf/@fillId");
            int borderId = Id(reader, "borderId", "xf/@borderId");
            int? styleXfId = XmlAttributes.ReadIndex(reader.GetAttribute("xfId"), "xf/@xfId", report, _location);

            CellAlignment alignment = CellAlignment.Default;
            CellProtection protection = CellProtection.Default;

            if (!reader.IsEmptyElement)
            {
                int depth = reader.Depth;
                while (reader.Read())
                {
                    if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                    {
                        break;
                    }

                    if (reader.NodeType != XmlNodeType.Element)
                    {
                        continue;
                    }

                    // Every child is consumed whole, so nothing deeper is ever reached and markup
                    // in a namespace this module does not read cannot leave a grandchild exposed at
                    // this level (§2.3, the reading FS-01 OPEN-23 (f) records).
                    if (Ours(reader))
                    {
                        switch (reader.LocalName)
                        {
                            case AlignmentElement:
                                alignment = ReadAlignment(reader);
                                break;

                            case ProtectionElement:
                                protection = ReadProtection(reader);
                                break;

                            default:
                                break;
                        }
                    }

                    XmlSubtree.Skip(reader);
                }
            }

            _entries.Advance();
            return new CellFormat(numberFormatId, fontId, fillId, borderId, alignment, protection, styleXfId);
        }

        /// <summary>One <c>alignment</c> child (FS-01 §6.8).</summary>
        private CellAlignment ReadAlignment(XmlReader reader) => new(
            Horizontal(reader.GetAttribute("horizontal")),
            Vertical(reader.GetAttribute("vertical")),
            XmlAttributes.ReadBoolean(reader.GetAttribute("wrapText"), "alignment/@wrapText", report, _location),
            XmlAttributes.ReadBoolean(
                reader.GetAttribute("shrinkToFit"),
                "alignment/@shrinkToFit",
                report,
                _location),
            XmlAttributes.ReadIndex(reader.GetAttribute("indent"), "alignment/@indent", report, _location) ?? 0,
            ReadingOrder(reader.GetAttribute("readingOrder")),
            Rotation(reader.GetAttribute("textRotation")));

        /// <summary>One <c>protection</c> child (FS-01 §6.2).</summary>
        private CellProtection ReadProtection(XmlReader reader) => new(
            XmlAttributes.ReadBoolean(
                reader.GetAttribute("locked"),
                "protection/@locked",
                report,
                _location,
                CellProtection.Default.Locked),
            XmlAttributes.ReadBoolean(
                reader.GetAttribute("hidden"),
                "protection/@hidden",
                report,
                _location,
                CellProtection.Default.Hidden));

        /// <summary>One <c>numFmts/numFmt</c> entry (FS-01 §6.3).</summary>
        /// <remarks>
        /// Two entries declaring the same <c>@numFmtId</c> is markup §6.3 states no rule for; the
        /// later wins, which is the reading FS-01 OPEN-23 (d) already took for two elements
        /// declaring the same thing, and it is recorded as OPEN-28. An entry with no
        /// <c>@formatCode</c> declares no code and is dropped — the attribute is schema-required and
        /// there is nothing to map the id to.
        /// </remarks>
        private void ReadNumberFormat(XmlReader reader)
        {
            int? id = XmlAttributes.ReadIndex(
                reader.GetAttribute("numFmtId"),
                "numFmt/@numFmtId",
                report,
                _location);

            if (id is int numberFormatId && reader.GetAttribute("formatCode") is { } code)
            {
                // §6.3: a custom entry overrides the built-in table on collision, and does so with
                // NO warning — redefining a built-in id is valid per ECMA-376.
                _numberFormats[numberFormatId] = code;
            }
        }

        /// <summary>One <c>cellStyles/cellStyle</c> entry (FS-01 §6.1).</summary>
        /// <remarks>
        /// <para><b>Every entry is kept, named or not.</b> §6.1's workbook-default-font rule keys on
        /// <c>@builtinId="0"</c> and on nothing else, so an entry with no <c>@name</c> still serves
        /// it: dropping <c>&lt;cellStyle xfId="3" builtinId="0"/&gt;</c> would send the rule down
        /// its "if absent" branch, take <c>cellStyleXfs[0]</c>'s font instead of record 3's, and
        /// change the MDW column metrics FS-03 §2 measures — with no warning and no report entry.
        /// Whether <c>CT_CellStyle/@name</c> is schema-required is not settled in this repo, and the
        /// reading here does not depend on the answer (FS-01 OPEN-28).</para>
        /// <para><c>@xfId</c> absent or outside its lexical space reads as "states no membership"
        /// rather than as record 0 — the same reading <c>xf/@xfId</c> takes for the same attribute
        /// name, and the one that keeps a malformed value from silently addressing a real record.</para>
        /// </remarks>
        private void ReadCellStyle(XmlReader reader) => _namedStyles.Add(new NamedCellStyle(
            reader.GetAttribute("name"),
            XmlAttributes.ReadIndex(reader.GetAttribute("xfId"), "cellStyle/@xfId", report, _location),
            XmlAttributes.ReadIndex(reader.GetAttribute("builtinId"), "cellStyle/@builtinId", report, _location)));

        /// <summary>
        /// One <c>colors/indexedColors</c> list — §6.7.1's palette override — left on its end tag.
        /// </summary>
        /// <remarks>
        /// The entries "replace the palette from index 0 upward in file order", so position is
        /// everything: an <c>rgbColor</c> whose <c>@rgb</c> is not eight hex digits names no colour,
        /// and it keeps its <em>position</em> while taking §6.7.1's default value for that index —
        /// dropping it would shift every entry after it onto the wrong index. Reported with
        /// <b>W2002</b>, the code §6.7 rule 2 gives a malformed <c>@rgb</c> (FS-01 OPEN-28).
        /// </remarks>
        private void ReadIndexedColors(XmlReader reader)
        {
            if (reader.IsEmptyElement)
            {
                return;
            }

            int depth = reader.Depth;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    return;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (!Ours(reader) || !string.Equals(reader.LocalName, RgbColorElement, StringComparison.Ordinal))
                {
                    // Consumed whole rather than stepped over, so an rgbColor one level inside a
                    // producer's own element is not counted as a palette entry (§2.3).
                    XmlSubtree.Skip(reader);
                    continue;
                }

                int index = _paletteOverride.Count;
                if (Rgba.TryParseArgb(reader.GetAttribute("rgb") ?? string.Empty, out Rgba color))
                {
                    _paletteOverride.Add(color.ToOpaque());
                }
                else
                {
                    report.Warn(
                        ParseWarnings.InvalidColour,
                        WarningSeverity.Warn,
                        [PaletteEntryPath(index)],
                        _location);
                    _paletteOverride.Add(DefaultPaletteEntry(index));
                }

                _entries.Advance();
                XmlSubtree.Skip(reader);
            }
        }

        /// <summary>
        /// §6.7.1's default for one palette index — what an unreadable override entry falls back to.
        /// </summary>
        /// <remarks>
        /// Past the 64-entry table there is no default to keep: <see cref="IndexedPalette"/> drops
        /// entries beyond index 63 (OPEN-21), so the value is never read and black is a placeholder
        /// that keeps the list's positions intact.
        /// </remarks>
        private static Rgba DefaultPaletteEntry(int index) => index < IndexedPalette.TableSize
            ? IndexedPalette.Default.Table[index]
            : Rgba.Black;

        private static string PaletteEntryPath(int index) =>
            FormattableString.Invariant($"{PaletteEntryElement}[{index + 1}]");

        /// <summary>
        /// An <c>xf</c> id attribute: the value, or the schema default 0 when it is absent or
        /// outside its lexical space (§6.2, and OPEN-19's reading for the malformed case).
        /// </summary>
        private int Id(XmlReader reader, string attribute, string path) =>
            XmlAttributes.ReadIndex(reader.GetAttribute(attribute), path, report, _location) ?? 0;

        private HorizontalAlignment Horizontal(string? value) => value switch
        {
            null => CellAlignment.Default.Horizontal,
            "general" => HorizontalAlignment.General,
            "left" => HorizontalAlignment.Left,
            "center" => HorizontalAlignment.Center,
            "right" => HorizontalAlignment.Right,
            "fill" => HorizontalAlignment.Fill,
            "justify" => HorizontalAlignment.Justify,
            "centerContinuous" => HorizontalAlignment.CenterContinuous,
            "distributed" => HorizontalAlignment.Distributed,
            _ => OutOfSet(value, "alignment/@horizontal", CellAlignment.Default.Horizontal),
        };

        private VerticalAlignment Vertical(string? value) => value switch
        {
            null => CellAlignment.Default.Vertical,
            "top" => VerticalAlignment.Top,
            "center" => VerticalAlignment.Center,
            "bottom" => VerticalAlignment.Bottom,
            "justify" => VerticalAlignment.Justify,
            "distributed" => VerticalAlignment.Distributed,
            _ => OutOfSet(value, "alignment/@vertical", CellAlignment.Default.Vertical),
        };

        private TextReadingOrder ReadingOrder(string? value)
        {
            if (value is null)
            {
                return CellAlignment.Default.ReadingOrder;
            }

            if (XmlAttributes.ReadIndex(value, "alignment/@readingOrder", report, _location) is not int order)
            {
                return CellAlignment.Default.ReadingOrder;
            }

            // TextReadingOrder's members carry §6.8's own numbers, so the attribute value is the
            // enum value. Lexically an integer but outside the three §6.8 declares names no
            // reading order, and takes the W2010 an out-of-set enum takes.
            var candidate = (TextReadingOrder)order;
            return Enum.IsDefined(candidate)
                ? candidate
                : OutOfSet(value, "alignment/@readingOrder", CellAlignment.Default.ReadingOrder);
        }

        /// <summary>
        /// <c>alignment/@textRotation</c>: 0–180, or 255 for stacked text (§6.8). Anything else
        /// names no rotation and takes the schema default with <b>W2010</b>.
        /// </summary>
        private int Rotation(string? value)
        {
            if (value is null)
            {
                return CellAlignment.Default.TextRotation;
            }

            int? rotation = XmlAttributes.ReadIndex(value, "alignment/@textRotation", report, _location);
            return rotation switch
            {
                null => CellAlignment.Default.TextRotation,
                <= CellAlignment.MaxRotation or CellAlignment.StackedRotation => rotation.Value,
                _ => OutOfSet(value, "alignment/@textRotation", CellAlignment.Default.TextRotation),
            };
        }

        /// <summary>
        /// W2010 and the attribute's schema default — FS-01 §6.8 for the alignment enums, and
        /// OPEN-19's established reading for the numeric ones.
        /// </summary>
        private T OutOfSet<T>(string value, string attribute, T fallback)
        {
            report.Warn(ParseWarnings.UnknownEnumValue, WarningSeverity.Warn, [value, attribute], _location);
            return fallback;
        }

        /// <summary>
        /// Every <c>@xfId</c> the part wrote that addresses no <c>cellStyleXfs</c> record, gathered
        /// after the pass because the two tables may arrive in either order.
        /// </summary>
        /// <remarks>
        /// Both call sites take <b>W2007</b>. §6.2 names the <c>cellXfs</c> one and its message —
        /// "named-style membership unresolved (no effect on formatting)" — is exactly what happens
        /// there. A <c>cellStyles/cellStyle/@xfId</c> out of range is the same unresolved reference
        /// and FS-01 gives it no code of its own; it does have one consequence beyond membership,
        /// because a <em>Normal</em> that resolves to nothing sends §6.1's default-font rule down
        /// its absent branch. Recorded as FS-01 OPEN-28.
        /// </remarks>
        private void CollectOutOfRangeStyleXfIds()
        {
            foreach (CellFormat format in _cellFormats)
            {
                if (format.StyleXfId is int xfId && !AddressesNamedFormat(xfId))
                {
                    _outOfRangeStyleXfIds.Add(xfId);
                }
            }

            foreach (NamedCellStyle style in _namedStyles)
            {
                if (style.StyleXfId is int styleXfId && !AddressesNamedFormat(styleXfId))
                {
                    _outOfRangeStyleXfIds.Add(styleXfId);
                }
            }
        }

        private bool AddressesNamedFormat(int xfId) => xfId >= 0 && xfId < _namedFormats.Count;

        private bool Inside(string table) => string.Equals(_openChild, table, StringComparison.Ordinal);

        private static bool Ours(XmlReader reader) =>
            string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal);
    }
}
