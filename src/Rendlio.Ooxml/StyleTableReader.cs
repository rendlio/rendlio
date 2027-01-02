using System.Collections.Immutable;
using System.Xml;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads <c>xl/styles.xml</c> into a <see cref="StyleTable"/>: FS-01 §6.1's tables, §6.2's xf
/// records, §6.3's number-format id plumbing, and the font (§6.4), border (§6.6) and alignment
/// (§6.8) records.
/// </summary>
/// <remarks>
/// <para>The part is "fully parsed (bounded, small)" (§2.1) and <b>required</b> when present:
/// §1.4 lists styles among the parts whose <see cref="XmlException"/> is <b>W1004</b>, exit 3.
/// Its <em>absence</em> is not an error — §6.1 gives a workbook without one the synthetic defaults
/// of <see cref="StyleTable.Synthetic"/>, with no warning, because a file that declares no styles
/// renders every cell in the default format faithfully.</para>
/// <para><b>What this reader does not read.</b> A <c>tableStyle</c>'s content: §6.1 makes that
/// table "recorded only" and the count is the whole of it. Everything else §6 declares is read as
/// records — §6.3's ids, §6.4's fonts, §6.5's fills, §6.6's borders, §6.2's <c>xf</c>s and, with
/// them, §6.2's <c>dxf</c> differential formats.</para>
/// <para><b>A <c>dxf</c>'s children are read by the readers that own their grammars.</b> The
/// <c>font</c>, <c>fill</c>, <c>border</c>, <c>alignment</c> and <c>protection</c> a dxf may carry
/// are the very types the tables are made of, so <see cref="StylesPass.ReadDifferentialFormat"/>
/// calls the same methods rather than restating them. What a dxf does differently is keep the
/// members its markup did not state as <em>absent</em> — §6.2's per-property override — where a
/// table record collapses them onto the schema defaults it inherits from nothing.</para>
/// <para><b>Colours resolve after the walk, not during it.</b> A font's, a border side's or a
/// fill's <c>color</c> may be <c>@indexed</c>, and §6.7.1's palette override lives in
/// <c>colors/indexedColors</c> — the <em>last</em> child of <c>styleSheet</c> in
/// <c>CT_Stylesheet</c>'s sequence. Resolving a colour where it is read would therefore resolve
/// every font, border and fill against the default palette in exactly the workbooks that override
/// it. So the walk buffers each element's attributes as a draft and
/// <see cref="StylesPass.Complete"/> runs §6.7's ladder once the palette is known — the same
/// order-agnosticism §6.3's id check already takes, and for the same reason.</para>
/// <para>The walk is depth-keyed rather than name-keyed, the way <see cref="WorksheetReader"/>'s
/// is and for the same reason: <c>numFmt</c> is a child of <c>numFmts</c> <em>and</em> of every
/// <c>dxf</c>, <c>color</c> occurs in fonts, fills, borders and dxfs alike, and <c>xf</c> means
/// something different inside <c>cellXfs</c> than inside <c>cellStyleXfs</c>. Matching a local name
/// at any depth would read all of them as the same thing.</para>
/// </remarks>
public static partial class StyleTableReader
{
    /// <summary>§6.4: the size of a workbook's first font that states none, in points.</summary>
    private const double DefaultFontSizePt = 11.0;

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
    private const string TableStylePartElement = "tableStyleElement";
    private const string ColorsElement = "colors";
    private const string IndexedColorsElement = "indexedColors";
    private const string RgbColorElement = "rgbColor";
    private const string AlignmentElement = "alignment";
    private const string ProtectionElement = "protection";

    // §6.4's font children. A font record's typeface element is `name`, not the `rFont` a rich-text
    // run carries (ECMA-376 Part 1 §18.8.22 CT_Font vs §18.4.7 CT_RPrElt).
    private const string FontNameElement = "name";
    private const string SizeElement = "sz";
    private const string BoldElement = "b";
    private const string ItalicElement = "i";
    private const string UnderlineElement = "u";
    private const string StrikeElement = "strike";
    private const string VertAlignElement = "vertAlign";
    private const string FamilyElement = "family";
    private const string CharsetElement = "charset";

    /// <summary>The body typeface of a new workbook of today's Excel.</summary>
    private const string NewWorkbookTypeface = "Aptos Narrow";
    private const string SchemeElement = "scheme";

    // §6.6's five sides. `color` is shared with §6.4's font records; `start` and `end` are what a strict
    // workbook calls left and right (§2.3).
    private const string LeftElement = "left";
    private const string RightElement = "right";
    private const string StartElement = "start";
    private const string EndElement = "end";
    private const string TopElement = "top";
    private const string BottomElement = "bottom";
    private const string DiagonalElement = "diagonal";
    private const string VerticalElement = "vertical";
    private const string HorizontalElement = "horizontal";
    private const string ColorElement = "color";

    private const string ValueAttribute = "val";

    /// <summary>How many <c>dxfs</c> records FS-12 §5's style cap admits for each one it admits elsewhere.</summary>
    private const int DifferentialFormatsPerStyle = 16;

    /// <summary>The lowest id that Excel gives to a number format of the workbook's own.</summary>
    private const int FirstCustomNumberFormatId = 164;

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
        "A cell format names a numFmtId that neither the workbook nor Excel's built-in formats define, so "
        + "General is used. The warning beside this entry names the id.";

    /// <summary>
    /// The deviation wording for <c>F-NUM-builtin</c> when §6.3's second step landed on one of
    /// FS-02 §16's fallback ids. One sentence for every occurrence, for the same reason as
    /// <see cref="UnknownNumberFormatDetail"/>.
    /// </summary>
    internal const string ApproximatedNumberFormatDetail =
        "A cell format names a built-in numFmtId that depends on the language of Excel (23–36 and 50–58), and "
        + "another built-in format stands for it. The warnings beside this entry name each id and the code "
        + "substituted for it.";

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
    /// <param name="report">The run accumulator; W2001, W2002, W2005, W2007 and W2010 land here.</param>
    /// <param name="theme">
    /// The workbook's theme, from <see cref="ThemeReader.Read"/>. Supplies the <c>@theme</c> colour
    /// slots a font, border or fill colour may name (§6.7.2), the <c>fontScheme</c> latin typefaces a
    /// <c>scheme</c> element selects, and the typeface of a first font that states none (§6.4).
    /// Passing <see langword="null"/> sends such a colour down §6.7's theme-slot-unavailable arm,
    /// which is <b>W2002</b> and the context default, and leaves the typefaces as the file has them.
    /// </param>
    /// <param name="regional">
    /// The run's <c>--regional-profile</c> composition (FS-02 §16.4), or <see langword="null"/> for
    /// FS-02 §16's pinned codes. §16.4's two reports — <b>W2112</b> for a pin and <b>W2113</b> for a
    /// composition — are decided from it.
    /// </param>
    /// <returns>
    /// The style table, or <see cref="StyleTable.WithoutStyles"/> in the theme's body typeface when the
    /// workbook points at no style part (FS-01 §6.1).
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument other than the theme is null.</exception>
    /// <exception cref="InvalidContainerException">The part is malformed: W1004, exit 3 (§1.4).</exception>
    /// <exception cref="ResourceLimitException">
    /// One of the part's tables declares more records than <see cref="ResourceLimits.MaxStyles"/>
    /// allows (FS-12 §5, W8103): <c>resource-limit</c>, exit 4.
    /// </exception>
    public static StyleTable Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        ResolvedTheme? theme = null,
        RegionalComposition? regional = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);

        bool hasTables = graph.OfRole(PartRole.Table).Any() || graph.OfRole(PartRole.PivotTable).Any();
        bool slicers = HasSlicers(graph);
        if (FindStyles(graph) is not OpcPart part)
        {
            // §6.1: "Missing styles.xml → synthetic defaults". Nothing is reported — an optional
            // part that is not there is not a finding, and every cell still renders as written.
            // Its tables and its slicers have the styles that come with Excel all the same (§6.9, §6.10, measured).
            var plain = StyleTable.WithoutStyles(DefaultFont(theme));
            return hasTables || slicers
                ? WithExcelsStyles(plain, theme, hasTables, slicers ? BuiltInSlicerStyles(governor, theme) : SlicerStyles.None)
                : plain;
        }

        var pass = new StylesPass(
            report, governor, part.Name, theme, hasTables, slicers, CellCheckBoxes.Read(package, graph, governor, report));
        _ = PartReader.Read(package, governor, report, part, PartRequirement.Required, reader =>
            {
                PartRoot.Require(reader, part.Name, PartRoot.Styles);
                return pass.Run(reader);
            })

            // Unreachable: PartReader returns null only for an *optional* part it skipped (§1.4),
            // and §1.4 lists styles among the required ones — a malformed styles part is W1004 and
            // ends the run before this.
            ?? throw new InvalidOperationException("The style part yielded no content.");

        return pass.Complete(regional, slicers ? BuiltInSlicerStyles(governor, theme) : null);
    }

    private static StyleTable WithExcelsStyles(StyleTable plain, ResolvedTheme? theme, bool tables, SlicerStyles slicers) => new(
        plain.CellFormats,
        plain.NamedFormats,
        plain.NamedStyles,
        plain.NumberFormats,
        plain.Fonts,
        plain.Fills,
        plain.Borders,
        plain.DifferentialFormats,
        plain.TableStyleCount,
        plain.Palette)
    {
        TableStyles = tables ? BuiltInTableStyles.Beside(plain.TableStyles, theme, plain.Palette) : plain.TableStyles,
        SlicerStyles = slicers,
    };

    /// <summary>
    /// §6.4: the first font of a workbook that states none — the theme's body typeface in 11 pt and in the theme's
    /// first text colour, which is what Excel gives it.
    /// </summary>
    private static FontRecord DefaultFont(ResolvedTheme? theme) => FontRecord.Default with
    {
        Name = theme?.MinorLatinTypeface,
        SizePt = DefaultFontSizePt,
        Color = theme?.Color(ThemeColorSlot.Dark1),
        ColorKind = FontColorKind.ThemeText,
        Scheme = FontScheme.Minor,
    };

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
    private sealed partial class StylesPass(
        ReportBuilder report,
        ResourceGovernor governor,
        string partName,
        ResolvedTheme? theme,
        bool hasTables,
        bool slicers,
        IReadOnlySet<int> checkBoxes)
    {
        private readonly List<CellFormat> _cellFormats = [];
        private readonly List<CellFormat> _namedFormats = [];
        private readonly List<NamedCellStyle> _namedStyles = [];
        private readonly List<FontDraft> _fonts = [];
        private readonly List<BorderDraft> _borders = [];
        private readonly SortedDictionary<int, string> _numberFormats = [];
        private readonly List<Rgba> _paletteOverride = [];
        private readonly List<FillDraft> _fills = [];
        private readonly List<DxfDraft> _differentialFormats = [];
        private readonly SortedSet<int> _referencedNumberFormatIds = [];
        private readonly SortedSet<int> _outOfRangeStyleXfIds = [];
        private readonly SortedSet<int> _missingFonts = [];
        private readonly SortedSet<int> _missingFills = [];
        private readonly SortedSet<int> _missingBorders = [];

        // FS-12 §6 item 3's cadence, taken through the primitive rather than through arithmetic of
        // this pass's own — see CheckpointCounter's remarks.
        private readonly CheckpointCounter _entries = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);

        private readonly ReportLocation _location = ReportLocation.ForObject(null, partName);

        /// <summary>
        /// The path of the <c>dxf</c> being read, which its W2010s begin with: the same elements stand in the tables,
        /// and a message names the place. Empty outside a <c>dxf</c>.
        /// </summary>
        private string _within = string.Empty;

        private string? _openChild;
        private readonly List<TableStyleDraft> _tableStyles = [];
        private int _alignmentCount;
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
        /// <param name="regional">
        /// The run's FS-02 §16.4 composition, or <see langword="null"/> for §16's pinned codes. The
        /// effective-id resolution below is asked of it, so the codes this part reports are the
        /// codes the render will use.
        /// </param>
        /// <param name="excel">
        /// The slicer styles that come with Excel (§6.10), or <see langword="null"/> for a workbook without a slicer.
        /// </param>
        internal StyleTable Complete(RegionalComposition? regional, SlicerStyles? excel = null)
        {
            CollectOutOfRangeStyleXfIds();

            // §6.2 — reporting only, once per distinct out-of-range value: `@xfId` is a
            // back-pointer, so the same unresolved reference repeated across a thousand xfs is one
            // fact about the file, and a thousand identical warnings would bury the rest of the
            // report. Ascending order, because a SortedSet iterated is deterministic and FS-09 §6's
            // final ordering ties on code and location for all of them.
            foreach (int xfId in _outOfRangeStyleXfIds)
            {
                report.Warn(ParseWarnings.XfIdOutOfRange, WarningSeverity.Info, [xfId], _location);
            }

            // The three ids a cell is drawn by. The layout stage looks the record up, and one that is not
            // there is drawn as the default font, no fill and no border: the page may lack what its author
            // saw. Once for each id, for the reason above.
            foreach (CellFormat format in _cellFormats)
            {
                Missing(_missingFonts, format.FontId, _fonts.Count);
                Missing(_missingFills, format.FillId, _fills.Count);
                Missing(_missingBorders, format.BorderId, _borders.Count);
            }

            ReportMissing("fontId", _missingFonts);
            ReportMissing("fillId", _missingFills);
            ReportMissing("borderId", _missingBorders);

            // A part that declares no cellXfs states no cell format at all, so §6.1's synthetic
            // xf 0 stands in — the same reading as a missing part, and the alternative would make
            // every cell in the workbook resolve through StyleTable.TryResolve's out-of-range arm
            // and be reported as addressing nothing (FS-01 OPEN-28).
            IReadOnlyList<CellFormat> cellFormats = _cellFormats.Count > 0 ? _cellFormats : [CellFormat.Default];
            if (_namedStyles.Count == 0)
            {
                cellFormats = WithPlainFirst(cellFormats);
            }

            // The palette first, because §6.7.1's override is what the deferred font, fill and
            // border colours resolve against and `colors` is the last child of `styleSheet` — which
            // is the point of deferring all three this far (§6.7.1).
            IndexedPalette palette = _paletteOverride.Count > 0
                ? IndexedPalette.WithOverride(_paletteOverride)
                : IndexedPalette.Default;

            // All three are hoisted rather than inlined into the call below: each one RESOLVES
            // colours, so each one can report, and leaning on C#'s argument evaluation order for
            // the order three stages write to the report would be a determinism claim (FS-00 §3
            // R4) resting on a language rule nobody reading this would think to check. The order
            // here is §6.1's own table order — fonts, fills, borders.
            List<FontRecord> fonts = ResolveFonts(palette);

            // Which fill slots a declared format can select. §6.5's occurrences are reported only
            // for these: a `fills` entry no `xf` names paints nothing, and Excel writes a bare
            // unreferenced `gray125` at fillId 1 into every workbook it authors, so reporting per
            // slot would say of every workbook that it shows a pattern
            // (FS-01 OPEN-29 (k)). Built from `cellFormats` rather than from `_cellFormats` so a
            // part declaring no cellXfs still counts §6.1's synthetic xf 0's fill 0 as selectable.
            //
            // `cellStyleXfs` counts too, deliberately conservatively: §6.2 says its content "can
            // never change a cell's appearance", which would make the narrower `cellXfs`-only set
            // the tighter reading — but no fixture distinguishes them and over-reporting a slot the
            // file did name is the safer half of OPEN-29 (k) to be wrong about.
            SortedSet<int> selectable =
            [
                .. cellFormats.Select(static format => format.FillId),
                .. _namedFormats.Select(static format => format.FillId),
            ];

            // Document order throughout: `fillId` indexes this list.
            List<Fill> fills = [];
            for (int fillId = 0; fillId < _fills.Count; fillId++)
            {
                fills.Add(_fills[fillId].Resolve(
                    theme,
                    palette,
                    report,
                    _location,
                    FormattableString.Invariant($"fills/fill[{fillId + 1}]/"),
                    selectable.Contains(fillId)));
            }

            List<BorderRecord> borders = ResolveBorders(palette);

            // Last of the four, which is where CT_Stylesheet's sequence puts `dxfs`: the records
            // resolve colours and so can report, and the order three stages write to the report is
            // a determinism claim (FS-00 §3 R4) rather than an accident of evaluation order.
            List<DxfRecord> differentialFormats =
                ResolveDifferentialFormats(palette, _differentialFormats, DifferentialFormatsElement);
            SlicerStyles slicerStyles = slicers ? ResolveSlicerStyles(palette, differentialFormats) : SlicerStyles.None;

            var table = new StyleTable(
                cellFormats,
                _namedFormats,
                _namedStyles,
                _numberFormats,
                fonts,
                fills,
                borders,
                differentialFormats,
                _tableStyles.Count,
                palette)
            {
                // Excel's own only where a table can ask for one: there are 144 of them to resolve.
                TableStyles = hasTables
                    ? BuiltInTableStyles.Beside(ResolveTableStyles(differentialFormats), theme, palette)
                    : ResolveTableStyles(differentialFormats),
                SlicerStyles = excel is null ? slicerStyles : Beside(slicerStyles, excel),
                HasFontOfNewWorkbook = _fonts.Count == 0 ? fonts[0].Name == NewWorkbookTypeface : _fonts[0] is
                {
                    Name: NewWorkbookTypeface,
                    SizePt: DefaultFontSizePt,
                    Family: 2,
                    Charset: null,
                    Scheme: FontScheme.Minor,
                    Color: { Theme: "1", Tint: null or "0" },
                    Bold: not true,
                    Italic: not true,
                    Strike: not true,
                    Underline: null or UnderlineKind.None,
                },
            };

            // §6.3's effective id resolution — "custom table first, then the FS-02 §16 built-in
            // table, else W2001 + General" — run through the one implementation of that ladder
            // (BuiltInFormatCodes.Resolve) and asked of the table this call is about to return, so
            // the report and the table cannot disagree about an id whichever order the part wrote
            // its tables in. Once per distinct id, ascending: the alternative is one warning per
            // referencing xf, saying the same sentence about the same id repeatedly, and FS-02 §16
            // spells its own sibling rule "emit W2103 once per id". The ladder decides W2001 too,
            // rather than a separate membership test beside it — two answers to "does this id name
            // a format" is how an id ends up carrying both codes, or neither.
            List<EffectiveNumberFormat> effective =
                [.. _referencedNumberFormatIds.Select(id =>
                    BuiltInFormatCodes.Resolve(table.NumberFormats, id, regional))];
            List<EffectiveNumberFormat> unknown =
                [.. effective.Where(static one => one.Origin == NumberFormatOrigin.Unknown)];
            List<EffectiveNumberFormat> approximated =
                [.. effective.Where(static one => one.Origin == NumberFormatOrigin.Approximated)];

            // §16 point 4's ids, and a *second* list over the same resolutions rather than a branch
            // inside the first: an id can be both — a reserved id that aliases a machine-composed
            // one is approximated for want of CJK data AND pinned out of several real answers, and
            // OPEN-25 (c) requires both to be said. Filtering one list two ways would make the pair
            // exclusive and silently drop whichever test ran second.
            // §16.3's two answers, split rather than branched on at the emit site: an id whose
            // code the run's profile composed is not the same finding as one §16 pinned a string
            // for. A profile that answers some of a workbook's machine-composed ids and not others —
            // ids 15-17 are always in the first list (FS-02 OPEN-27) — puts entries in both.
            List<EffectiveNumberFormat> machineComposed =
                [.. effective.Where(static one => one.MachineComposed && one.ComposedFrom is null)];
            List<EffectiveNumberFormat> profileComposed =
                [.. effective.Where(static one => one.ComposedFrom is not null)];

            foreach (EffectiveNumberFormat one in unknown)
            {
                report.Warn(ParseWarnings.UnknownNumberFormatId, WarningSeverity.Warn, [one.Id], _location);
            }

            // FS-02 §16's own half of W2103, emitted here because FS-02 §5's carrier table puts it
            // here: it "fires at id → code resolution, which is upstream of Compile". Code, wording
            // and severity all come from FS-02's published row — FS-01's table does not carry
            // W2100–W2199 (FS-00 §8), and a copy of the row in ParseWarnings would collide with
            // FS-02's at composition.
            if (approximated.Count > 0)
            {
                WarningSeverity severity =
                    NumberFormatMessages.Severity(NumberFormatWarnings.BuiltInApproximated);
                foreach (EffectiveNumberFormat one in approximated)
                {
                    report.Warn(
                        NumberFormatWarnings.BuiltInApproximated,
                        severity,
                        [one.Id, one.Code],
                        _location);
                }
            }

            // §16 point 4's half, on the same cadence and for the same reason the row above gives:
            // "an id this section pins is reported by nobody, so a workbook authored where the
            // short date is dd/MM/yyyy renders as m/d/yyyy here with nothing said, and that is the
            // shape FS-00 §3's no-silent-approximation rule exists to catch."
            if (machineComposed.Count > 0)
            {
                WarningSeverity severity =
                    NumberFormatMessages.Severity(NumberFormatWarnings.BuiltInMachineComposed);
                foreach (EffectiveNumberFormat one in machineComposed)
                {
                    report.Warn(
                        NumberFormatWarnings.BuiltInMachineComposed,
                        severity,
                        [one.Id, one.Code],
                        _location);
                }
            }

            // §16.4's half. Not a deviation and so not graded below, but still said: the code these
            // ids rendered through came from a value the command line supplied, and a report that
            // named the profile nowhere would leave a reader unable to tell which machine's answer
            // they are looking at.
            if (profileComposed.Count > 0)
            {
                WarningSeverity profileSeverity =
                    NumberFormatMessages.Severity(NumberFormatWarnings.BuiltInProfileComposed);
                foreach (EffectiveNumberFormat one in profileComposed)
                {
                    report.Warn(
                        NumberFormatWarnings.BuiltInProfileComposed,
                        profileSeverity,
                        [one.Id, one.ComposedFrom!, one.Code],
                        _location);
                }
            }

            report.Add(
                Features.F_STY_NumfmtTable,
                unknown.Count > 0 ? FeatureStatus.Approximated : FeatureStatus.Rendered,
                _location,
                unknown.Count > 0 ? UnknownNumberFormatDetail : null);

            // FS-02's feature, graded from FS-01's ladder — and only for the ids §16.2 substitutes a
            // code for. An id §16 pins a code for was not approximated, whether Excel holds that
            // code fixed or composes it from a machine (§16.3: the file states no code, so there is
            // none the page departs from, and W2112 above names the string that was chosen). And
            // `rendered` is not claimed for it either: the pinned code still has to compile and
            // format, which is FS-02's and FS-03's to grade and nothing this stage performs.
            if (approximated.Count > 0)
            {
                report.Add(
                    Features.F_NUM_Builtin,
                    FeatureStatus.Approximated,
                    _location,
                    ApproximatedNumberFormatDetail);
            }

            // §6.2 read as written. `rendered` even when an `@xfId` was out of range: the section
            // is explicit that such a value "has no effect on the resolved format", so nothing was
            // approximated and claiming otherwise would put a false sentence in the report.
            report.Add(Features.F_STY_XfResolution, FeatureStatus.Rendered, _location);

            // §6.4, §6.6 and §6.8 are model contracts: the record carries what the file stated,
            // and every question of how it prints belongs to a later module — physical font
            // resolution to Rendlio.Text (W5xxx), stroke widths and edge conflicts to the layout
            // module (FS-03 §9.2), and every alignment semantic to FS-03 §8. So a parsed record
            // is `rendered` and there is no `approximated` arm here. A value outside its declared
            // set is carried by its own W2010 rather than by a demoted occurrence, which is the
            // reading §5's F-PARSE-rich-text already takes for the very same unknown `u/@val`, and
            // which §7's status policy supports: it lists what is "rendered inexactly" — pattern
            // blends, the gradient midpoint, legacy run properties — and an out-of-set enum is not
            // among them. A record's colour reports itself, through ColorReader's own two entries.
            //
            // One occurrence per record, which is ColorReader's granularity for the colour elements
            // of this same part: FS-09 counts what the workbook holds, and "this file declares 14
            // border records" is the fact the compat report is for. A table the part does not
            // declare is not recorded at all — a zero-count entry would claim the feature appeared.
            //
            // Written out three times rather than routed through one helper taking the id as a
            // parameter: RENDLIO003 requires the id at the call site to be a generated `Features.*`
            // member, and a string parameter is exactly the indirection the rule exists to refuse
            // (FS-00 §9). ColorReader spells its two Add calls out for the same reason.
            for (int occurrence = 0; occurrence < _fonts.Count; occurrence++)
            {
                report.Add(Features.F_STY_Fonts, FeatureStatus.Rendered, _location);
            }

            for (int occurrence = 0; occurrence < _borders.Count; occurrence++)
            {
                report.Add(Features.F_STY_Borders, FeatureStatus.Rendered, _location);
            }

            for (int occurrence = 0; occurrence < _alignmentCount; occurrence++)
            {
                report.Add(Features.F_STY_Alignment, FeatureStatus.Rendered, _location);
            }

            // §6.2's dxf tail is a model contract too, and `rendered` for the same reason: the
            // record carries what the file stated, and every question of what a differential format
            // then does to a cell — which facets it may claim, what its alignment and protection
            // content cost (W2510) — is FS-04 §6's, under FS-04's
            // own codes. A dxf slot no rule reaches is still an occurrence: unlike a `fills` entry,
            // whose occurrence is a claim about paint (OPEN-29 (k)), this one is the compat
            // report's answer to "what does this file declare", and nothing here claims a paint.
            for (int occurrence = 0; occurrence < differentialFormats.Count; occurrence++)
            {
                report.Add(Features.F_STY_Dxf, FeatureStatus.Rendered, _location);
            }

            return table;
        }

        /// <summary>
        /// §6.4's records with §6.7's ladder run over each <c>color</c> the walk buffered, against
        /// the palette the whole part decided.
        /// </summary>
        /// <remarks>
        /// <para>The members a <c>font</c> element does not state take §6.4's schema defaults here
        /// rather than in the walk, because the walk is shared: a <c>dxf</c>'s <c>font</c> child is
        /// the same grammar and must keep "not stated" as itself (§6.2's per-property override).
        /// A <c>fonts/font</c> inherits from nothing, so collapsing them is right for this table
        /// and only for this table.</para>
        /// <para>§6.4's <c>scheme</c> substitution — "a <c>scheme</c> value replaces the typeface
        /// with the theme <c>fontScheme</c> major/minor <b>latin</b> typeface at model build" — is
        /// applied here for the same reason. It is a rule about the records a cell is drawn from;
        /// a differential font that states a scheme and no <c>name</c> must not come back holding
        /// one (FS-01 OPEN-33). East-asian and complex-script faces stay the text module's at M5,
        /// and a theme naming no face for the slot leaves the record's own <c>name</c> standing, as
        /// in Excel.</para>
        /// </remarks>
        private List<FontRecord> ResolveFonts(IndexedPalette palette)
        {
            if (_fonts.Count == 0)
            {
                return [DefaultFont(theme)];
            }

            var fonts = new List<FontRecord>(_fonts.Count);
            for (int index = 0; index < _fonts.Count; index++)
            {
                FontDraft draft = _fonts[index];

                // The first font is what every other one falls back to, so what it leaves out is filled in
                // here. Without a name it is the body typeface, whichever scheme it states (measured).
                bool first = index == StyleTable.DefaultFontId;
                bool unnamed = first && string.IsNullOrWhiteSpace(draft.Name);
                fonts.Add(new FontRecord(
                    (unnamed ? theme?.MinorLatinTypeface : SchemeTypeface(draft)) ?? draft.Name,
                    draft.SizePt ?? (first ? DefaultFontSizePt : null),
                    draft.Bold ?? FontRecord.Default.Bold,
                    draft.Italic ?? FontRecord.Default.Italic,
                    draft.Underline ?? FontRecord.Default.Underline,
                    draft.Strike ?? FontRecord.Default.Strike,
                    draft.VertAlign ?? FontRecord.Default.VertAlign,
                    Color(draft.Color, ColorContext.TextOrBorder, FontColorPath(index), palette),
                    draft.Family,
                    draft.Charset,
                    draft.Scheme)
                {
                    ColorKind = draft.Color is { } color ? ColorReader.KindOf(color) : default,
                });
                _entries.Advance();
            }

            return fonts;
        }

        /// <summary>
        /// The theme typeface a <c>fonts/font</c>'s <c>scheme</c> selects, or <see langword="null"/>
        /// when the record states no scheme or the workbook offers no face for it.
        /// </summary>
        private string? SchemeTypeface(FontDraft draft) => draft.Scheme switch
        {
            FontScheme.Major => theme?.MajorLatinTypeface,
            FontScheme.Minor => theme?.MinorLatinTypeface,
            _ => null,
        };

        /// <summary>§6.6's records, with the same deferred colour resolution.</summary>
        /// <remarks>
        /// A side the <c>border</c> element omits is <see cref="EdgeDraft.None"/> here, not in the
        /// walk, for the reason <see cref="ResolveFonts"/> gives: a <c>dxf</c>'s <c>border</c> child
        /// is the same grammar and an absent side there means "leave that edge alone" rather than
        /// "draw no edge". The two diagonal flags collapse onto their schema default the same way.
        /// </remarks>
        private List<BorderRecord> ResolveBorders(IndexedPalette palette)
        {
            var borders = new List<BorderRecord>(_borders.Count);
            for (int index = 0; index < _borders.Count; index++)
            {
                BorderDraft draft = _borders[index];
                string record = BorderRecordPath(index);
                borders.Add(new BorderRecord(
                    Edge(draft.Left ?? EdgeDraft.None, record, LeftElement, palette),
                    Edge(draft.Right ?? EdgeDraft.None, record, RightElement, palette),
                    Edge(draft.Top ?? EdgeDraft.None, record, TopElement, palette),
                    Edge(draft.Bottom ?? EdgeDraft.None, record, BottomElement, palette),
                    Edge(draft.Diagonal ?? EdgeDraft.None, record, DiagonalElement, palette),
                    draft.DiagonalUp ?? false,
                    draft.DiagonalDown ?? false));
                _entries.Advance();
            }

            return borders;
        }

        private BorderEdge Edge(EdgeDraft draft, string record, string side, IndexedPalette palette) => new(
            draft.Style,
            Color(draft.Color, ColorContext.TextOrBorder, BorderColorPath(record, side), palette))
        {
            IsBackground = draft.Color is { } color && ColorReader.IsSystemBackground(color),
        };

        /// <summary>
        /// The schema path a font's or a border side's <c>color</c> is reported under (FS-09 §5:
        /// name the place, never the value).
        /// </summary>
        /// <remarks>
        /// <b>The record's 1-based position is part of the place</b>, for the reason
        /// <see cref="PaletteEntryElement"/> spells out one table over: without it every colour in
        /// the table reports under the same constant path, and the location cannot separate them
        /// either — a style record has no sheet, row or cell, so <see cref="_location"/> is the part
        /// for all of them. Three fonts each writing a malformed <c>@rgb</c> would then be three
        /// byte-identical W2002 entries, saying neither which font nor even whether three were bad
        /// or one was counted thrice. <see cref="ReportBuilder.Warn"/> does not deduplicate, and the
        /// pass's other part-level codes avoid the collision by reporting once per distinct value
        /// (W2007, W2001) — which a colour cannot do, because FS-09 §5 forbids quoting the value.
        /// The other two <see cref="ColorReader"/> callers escape it by passing a discriminating
        /// location, per run and per rule; a style record's discriminator has to be the path.
        /// </remarks>
        private static string FontColorPath(int index) =>
            FormattableString.Invariant($"fonts/font[{index + 1}]/color");

        /// <inheritdoc cref="FontColorPath"/>
        private static string BorderColorPath(string record, string side) =>
            FormattableString.Invariant($"{record}/{side}/color");

        /// <summary>The path of one <c>borders/border</c> record, for the colours its sides state.</summary>
        private static string BorderRecordPath(int index) =>
            FormattableString.Invariant($"borders/border[{index + 1}]");

        /// <summary>
        /// The path of one <c>dxfs/dxf</c> record, which its font, border and fill colours extend.
        /// </summary>
        /// <remarks>
        /// A dxf's colours must not report under the paths the <c>fonts</c> and <c>borders</c>
        /// tables use: the two are different places in the file, and FS-09 §5 asks the message to
        /// name the place. <see cref="FontColorPath"/>'s remark is the whole argument.
        /// </remarks>
        private static string DifferentialFormatPath(string table, int index) =>
            FormattableString.Invariant($"{table}/dxf[{index + 1}]");

        /// <summary>
        /// §6.7's ladder over one buffered <c>color</c> element, or <see langword="null"/> when the
        /// record wrote none.
        /// </summary>
        /// <remarks>
        /// The null is not §6.7 rule 5's context default. Rule 5 answers "this <em>element</em>
        /// named no colour"; an absent element named nothing to begin with, and
        /// <see cref="FontRecord.Color"/> keeps the difference so the model can say which happened.
        /// </remarks>
        private Rgba? Color(
            ColorAttributes? attributes,
            ColorContext context,
            string element,
            IndexedPalette palette) => attributes is ColorAttributes stated
            ? ColorReader.Read(stated, context, theme, palette, report, element, _location)
            : null;

        /// <summary>One child of <c>styleSheet</c> — the tables of FS-01 §6.1.</summary>
        /// <remarks>
        /// The tables this pass walks into are left open; everything else is consumed whole. That
        /// includes <c>extLst</c> and any producer element, and it is what keeps the depth-2
        /// dispatch below exact.
        /// </remarks>
        private void DispatchTable(XmlReader reader)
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

                // §6.10's styles. No page of a workbook without a slicer can ask for one.
                case ExtensionListElement when slicers:
                    ReadExtensions(reader);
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
                    Admit(_numberFormats.Count);
                    ReadNumberFormat(reader);
                    break;

                case FontElement when Inside(FontsElement):
                    Admit(_fonts.Count);
                    _fonts.Add(ReadFont(reader));
                    return;

                // §6.5, through FillReader: the record is read here and its colours are resolved
                // in Complete, once the palette is known. Returns rather than breaks because
                // FillReader leaves the reader on the `fill` end tag, which the shared
                // XmlSubtree.Skip below would then read straight past.
                case FillElement when Inside(FillsElement):
                    ReadFill(reader);
                    return;

                case BorderElement when Inside(BordersElement):
                    Admit(_borders.Count);
                    _borders.Add(ReadBorder(reader));
                    return;

                // §6.2's tail. Returns rather than breaks because the record is consumed whole by
                // the walk below, which leaves the reader on the `dxf` end tag.
                case DifferentialFormatElement when Inside(DifferentialFormatsElement):
                    Admit(_differentialFormats.Count / DifferentialFormatsPerStyle);
                    _within = DifferentialFormatPath(DifferentialFormatsElement, _differentialFormats.Count) + "/";
                    _differentialFormats.Add(ReadDifferentialFormat(reader));
                    _within = string.Empty;
                    return;

                // §6.9. The dxfs it names are looked up in Complete, once their colours are resolved.
                case TableStyleElement when Inside(TableStylesElement):
                    Admit(_tableStyles.Count);
                    TableStyleDraft style = ReadTableStyle(reader);
                    _tableStyles.Add(style);
                    if (slicers)
                    {
                        AddSlicerFrame(style);
                    }

                    return;

                case FormatElement when Inside(CellStyleFormatsElement):
                    // The `alignment` this record may carry is deliberately not counted as an
                    // F-STY-alignment occurrence: §6.2 makes cellStyleXfs unreachable from cell
                    // formatting, so an alignment stated here renders in no cell at all, and a
                    // `rendered` occurrence for it would put a claim in the compat report that the
                    // output does not bear out. Same reasoning as ReadCellFormat's numFmtId note.
                    Admit(_namedFormats.Count);
                    _namedFormats.Add(ReadFormat(reader).Format);
                    return;

                case FormatElement when Inside(CellFormatsElement):
                    ReadCellFormat(reader);
                    return;

                case CellStyleElement when Inside(CellStylesElement):
                    Admit(_namedStyles.Count);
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

        /// <summary>§6.9: one <c>tableStyle</c>, the parts of a table that it says something of.</summary>
        private TableStyleDraft ReadTableStyle(XmlReader reader)
        {
            // No ST_Xstring (§4.11): `_x000a_` is seven characters here, where a table that names the style has a line end.
            string name = reader.GetAttribute("name") ?? string.Empty;
            Dictionary<TableStylePart, (int Dxf, int Size)> parts = [];
            foreach (string child in Children(reader))
            {
                // Excel refuses a style with two elements for one part, so the first one stands for both here.
                if (string.Equals(child, TableStylePartElement, StringComparison.Ordinal)
                    && TableStyleParts.Named(reader.GetAttribute("type")) is TableStylePart part
                    && Number("dxfId") is int dxf)
                {
                    _ = parts.TryAdd(part, (dxf, Math.Max(Number("size") ?? 1, 1)));
                }
            }

            _entries.Advance();
            return new TableStyleDraft(name, parts);

            int? Number(string attribute) => XmlAttributes.ReadIndex(
                reader.GetAttribute(attribute), "tableStyleElement/@" + attribute, report, _location);
        }

        /// <summary>The workbook's table styles by name; of two with one name the first (measured).</summary>
        private ImmutableDictionary<string, TableStyle> ResolveTableStyles(List<DxfRecord> formats)
        {
            var styles = StyleTable.Synthetic.TableStyles.ToBuilder();
            var missing = new SortedSet<int>();
            foreach (TableStyleDraft draft in _tableStyles)
            {
                List<TableStyleElement> elements = [];
                foreach ((TableStylePart part, (int dxf, int size)) in draft.Parts.OrderBy(static one => one.Key))
                {
                    if (dxf < formats.Count)
                    {
                        elements.Add(new TableStyleElement(part, formats[dxf], size));
                    }
                    else
                    {
                        _ = missing.Add(dxf);
                    }
                }

                _ = styles.TryAdd(draft.Name, new TableStyle(draft.Name, elements));
            }

            foreach (int dxf in missing)
            {
                report.Warn(ParseWarnings.DxfIndexOutOfRange, WarningSeverity.Warn, [dxf], _location);
            }

            return styles.ToImmutable();
        }

        /// <summary>
        /// One <c>fills/fill</c> (FS-01 §6.5), left on its end tag by <see cref="FillReader"/>.
        /// </summary>
        private void ReadFill(XmlReader reader)
        {
            Admit(_fills.Count);
            _fills.Add(FillReader.Read(reader, report, _location));
            _entries.Advance();
        }

        /// <summary>
        /// One <c>dxfs/dxf</c> record (FS-01 §6.2's tail), left on its end tag.
        /// </summary>
        /// <remarks>
        /// <para><b>Every child is read by the reader that owns its grammar</b>, which is the whole
        /// shape of this method: a dxf's <c>font</c>, <c>fill</c>, <c>border</c>, <c>alignment</c>
        /// and <c>protection</c> are <c>CT_Font</c>, <c>CT_Fill</c>, <c>CT_Border</c>,
        /// <c>CT_CellAlignment</c> and <c>CT_CellProtection</c> — the same types §6.4, §6.5, §6.6
        /// and §6.2 already read for the tables. A second grammar here could disagree with the
        /// first about an enum token or a colour rung, and the two would have to be kept in step by
        /// hand.</para>
        /// <para><b>What differs is not the reading but the collapsing.</b> Those readers hand back
        /// drafts whose unstated members are null, and only the tables turn null into a schema
        /// default (<see cref="ResolveFonts"/>, <see cref="ResolveBorders"/>). A dxf keeps the
        /// nulls: they are §6.2's "no override for this property".</para>
        /// <para><b>The first of each child wins</b>, the convention the records already use for a
        /// slot the schema admits once. <c>CT_Dxf</c> declares each of the six exactly once, so a
        /// second states nothing §6.2 defines.</para>
        /// </remarks>
        private DxfDraft ReadDifferentialFormat(XmlReader reader)
        {
            FontDraft? font = null;
            DxfNumberFormat? numberFormat = null;
            FillDraft? fill = null;
            BorderDraft? border = null;
            CellAlignment? alignment = null;
            CellProtection? protection = null;

            foreach (string child in Children(reader))
            {
                switch (child)
                {
                    case FontElement:
                        font ??= ReadFont(reader);
                        break;

                    case NumberFormatElement:
                        numberFormat ??= ReadDifferentialNumberFormat(reader);
                        break;

                    case FillElement:
                        fill ??= FillReader.Read(reader, report, _location, _within + "fill/");
                        break;

                    case BorderElement:
                        border ??= ReadBorder(reader, differential: true);
                        break;

                    case AlignmentElement:
                        alignment ??= ReadAlignment(reader);
                        break;

                    case ProtectionElement:
                        protection ??= ReadProtection(reader);
                        break;

                    // `extLst`, and any element CT_Dxf does not declare. Consumed with every other
                    // unrecognised child.
                    default:
                        break;
                }
            }

            _entries.Advance();
            return new DxfDraft(font, numberFormat, fill, border, alignment, protection);
        }

        /// <summary>
        /// The <c>numFmt</c> child of a <c>dxf</c> — the <c>(@numFmtId, @formatCode)</c> pair,
        /// carried verbatim.
        /// </summary>
        /// <remarks>
        /// <b>Not <see cref="ReadNumberFormat"/>.</b> That method reads a <c>numFmts/numFmt</c>
        /// entry, which maps an id to a code for the whole workbook and is dropped when it states
        /// no <c>@formatCode</c> (§6.3). A dxf's <c>numFmt</c> defines nothing workbook-wide: it is
        /// one differential format's own claim, FS-04 §6's <c>numFmt</c> facet, and it is carried
        /// whichever halves the element states. Reading it into the workbook table instead would
        /// let a differential format silently redefine a number format for every cell that names
        /// its id — which is exactly the confusion the depth-keyed walk exists to prevent.
        /// </remarks>
        private DxfNumberFormat ReadDifferentialNumberFormat(XmlReader reader) => new(
            XmlAttributes.ReadIndex(
                reader.GetAttribute("numFmtId"),
                _within + "numFmt/@numFmtId",
                report,
                _location),
            reader.GetAttribute("formatCode"));

        /// <summary>
        /// §6.2's differential formats, with §6.7's ladder run over every <c>color</c> the walk
        /// buffered — the fonts', the border sides' and the fill's — against the palette the whole
        /// part decided.
        /// </summary>
        /// <remarks>
        /// <para><b>A dxf's fill reports nothing about how it is painted</b>
        /// (<see cref="FillDraft.ResolveDifferential"/>). §6.5's occurrences are claims about a fill the
        /// <em>cell format table</em> can select, and no <c>xf</c> can select a dxf: a differential
        /// fill is reached through a CF rule's <c>@dxfId</c>, and whether one reaches it, and what
        /// it then paints, are FS-04 §6's (FS-01 <b>OPEN-33</b>).
        /// The colours still resolve, and their own W2002/W2010 still fire, for the
        /// reason <see cref="FillDraft.Resolve"/> gives about an unselectable slot.</para>
        /// </remarks>
        private List<DxfRecord> ResolveDifferentialFormats(IndexedPalette palette, List<DxfDraft> drafts, string table)
        {
            var records = new List<DxfRecord>(drafts.Count);
            for (int index = 0; index < drafts.Count; index++)
            {
                DxfDraft draft = drafts[index];
                string record = DifferentialFormatPath(table, index);

                records.Add(new DxfRecord(
                    draft.Font is FontDraft font ? DifferentialFont(font, record, palette) : null,
                    draft.NumberFormat,
                    draft.Fill?.ResolveDifferential(
                        theme,
                        palette,
                        report,
                        _location,
                        FormattableString.Invariant($"{record}/fill/")),
                    draft.Border is BorderDraft border ? DifferentialBorder(border, record, palette) : null,
                    draft.Alignment,
                    draft.Protection));
                _entries.Advance();
            }

            return records;
        }

        /// <summary>One <c>dxf</c>'s <c>font</c> child, with its colour resolved (§6.2, §6.7).</summary>
        private DxfFont DifferentialFont(FontDraft draft, string record, IndexedPalette palette) => new(
            draft.Name,
            draft.SizePt,
            draft.Bold,
            draft.Italic,
            draft.Underline,
            draft.Strike,
            draft.VertAlign,
            Color(draft.Color, ColorContext.TextOrBorder, record + "/font/color", palette),
            draft.Family,
            draft.Charset,
            draft.Scheme);

        /// <summary>One <c>dxf</c>'s <c>border</c> child, with each stated side's colour resolved.</summary>
        private DxfBorder DifferentialBorder(BorderDraft draft, string record, IndexedPalette palette)
        {
            string border = record + "/border";
            return new DxfBorder(
                DifferentialEdge(draft.Left, border, LeftElement, palette),
                DifferentialEdge(draft.Right, border, RightElement, palette),
                DifferentialEdge(draft.Top, border, TopElement, palette),
                DifferentialEdge(draft.Bottom, border, BottomElement, palette),
                DifferentialEdge(draft.Diagonal, border, DiagonalElement, palette),
                draft.DiagonalUp,
                draft.DiagonalDown)
            {
                Vertical = DifferentialEdge(draft.Vertical, border, VerticalElement, palette),
                Horizontal = DifferentialEdge(draft.Horizontal, border, HorizontalElement, palette),
            };
        }

        /// <summary>
        /// One side of a <c>dxf</c>'s <c>border</c>, or <see langword="null"/> when the element
        /// states no such side — which is §6.2's "no override" and not
        /// <see cref="BorderEdge.None"/>'s "draw no edge".
        /// </summary>
        private BorderEdge? DifferentialEdge(
            EdgeDraft? draft,
            string border,
            string side,
            IndexedPalette palette) => draft is EdgeDraft stated ? Edge(stated, border, side, palette) : null;

        /// <summary>
        /// FS-12 §5's style cap, for one record more in a table of the part.
        /// </summary>
        /// <param name="records">How many the table holds already.</param>
        /// <exception cref="ResourceLimitException">The table is full: W8103, exit 4.</exception>
        /// <remarks>
        /// The number is the format's own for <c>cellXfs</c>, the table every cell indexes, and each of the
        /// others is held to it as well: seven bytes of <c>&lt;font/&gt;</c> become a record many times that
        /// size, so one table without a bound is enough to use up the memory. Excel refuses a workbook with
        /// 70 000 fonts, fills, borders, named formats, named styles or number formats, and opens one with
        /// 200 000 <c>dxfs</c> (measured 30 December 2026): that table has
        /// <see cref="DifferentialFormatsPerStyle"/> times the room. The cap trips on the record that would pass
        /// it, before that one is read: W8103's message quotes the limit and not the count, so nothing is lost
        /// by not finishing the count.
        /// </remarks>
        private void Admit(int records)
        {
            if (records >= governor.Limits.MaxStyles)
            {
                throw new ResourceLimitException(LimitKind.Styles, governor.Limits.MaxStyles);
            }
        }

        /// <summary>One <c>cellXfs/xf</c>.</summary>
        private void ReadCellFormat(XmlReader reader)
        {
            Admit(_cellFormats.Count);
            (CellFormat format, bool statedAlignment) = ReadFormat(reader);
            _cellFormats.Add(format);
            if (statedAlignment)
            {
                // §6.8's feature is an alignment a cell can reach. The schema default an xf without
                // one takes is not an occurrence of anything, so only a stated element counts.
                _alignmentCount++;
            }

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
        /// <returns>
        /// The record, and whether the element stated an <c>alignment</c> child at all — which the
        /// record itself cannot say, because §6.2 argues that presence is not a distinction the
        /// format expresses for a cell's <em>formatting</em>. It is still a distinction the
        /// <em>report</em> needs: §6.8's feature occurrence is a stated alignment.
        /// </returns>
        /// <remarks>
        /// The four id attributes are read as "the attribute, defaulting to 0" rather than as
        /// nullable presence, which is what §6.2 instructs: the schema default for each <em>is</em>
        /// 0, so an absent attribute and an explicit <c>="0"</c> are the same document and a
        /// nullable id would model a distinction the format cannot express. The six <c>apply*</c>
        /// flags are not read at all — §6.2 measured them as having no effect on any of the six
        /// groups.
        /// </remarks>
        private (CellFormat Format, bool StatedAlignment) ReadFormat(XmlReader reader)
        {
            int numberFormatId = Id(reader, "numFmtId", "xf/@numFmtId");
            int fontId = Id(reader, "fontId", "xf/@fontId");
            int fillId = Id(reader, "fillId", "xf/@fillId");
            int borderId = Id(reader, "borderId", "xf/@borderId");
            int? styleXfId = XmlAttributes.ReadIndex(reader.GetAttribute("xfId"), "xf/@xfId", report, _location);

            CellAlignment alignment = CellAlignment.Default;
            CellProtection protection = CellProtection.Default;
            bool statedAlignment = false;
            bool checkBox = false;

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
                                statedAlignment = true;
                                alignment = ReadAlignment(reader);
                                break;

                            case ProtectionElement:
                                protection = ReadProtection(reader);
                                break;

                            case ExtensionListElement when checkBoxes.Count > 0:
                                checkBox |= ShowsCheckBox(reader);
                                continue;

                            default:
                                break;
                        }
                    }

                    XmlSubtree.Skip(reader);
                }
            }

            _entries.Advance();
            return (
                new CellFormat(numberFormatId, fontId, fillId, borderId, alignment, protection, styleXfId) { CheckBox = checkBox },
                statedAlignment);
        }

        /// <summary>Whether an <c>xf/extLst</c> names a check box (§6.11), leaving the reader on its end tag.</summary>
        private bool ShowsCheckBox(XmlReader reader)
        {
            bool shows = false;
            XmlSubtree.Children(reader, () =>
            {
                if (!Ours(reader)
                    || !string.Equals(reader.GetAttribute("uri"), CellCheckBoxes.ExtensionUri, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                shows |= checkBoxes.Contains(CellCheckBoxes.EntryOf(reader));
                return true;
            });
            return shows;
        }

        /// <summary>One <c>alignment</c> child (FS-01 §6.8).</summary>
        private CellAlignment ReadAlignment(XmlReader reader) => new(
            Horizontal(reader.GetAttribute("horizontal")),
            Vertical(reader.GetAttribute("vertical")),
            XmlAttributes.ReadBoolean(reader.GetAttribute("wrapText"), _within + "alignment/@wrapText", report, _location),
            XmlAttributes.ReadBoolean(
                reader.GetAttribute("shrinkToFit"),
                _within + "alignment/@shrinkToFit",
                report,
                _location),
            XmlAttributes.ReadIndex(reader.GetAttribute("indent"), _within + "alignment/@indent", report, _location) ?? 0,
            ReadingOrder(reader.GetAttribute("readingOrder")),
            Rotation(reader.GetAttribute("textRotation")));

        /// <summary>One <c>protection</c> child (FS-01 §6.2).</summary>
        private CellProtection ReadProtection(XmlReader reader) => new(
            XmlAttributes.ReadBoolean(
                reader.GetAttribute("locked"),
                _within + "protection/@locked",
                report,
                _location,
                CellProtection.Default.Locked),
            XmlAttributes.ReadBoolean(
                reader.GetAttribute("hidden"),
                _within + "protection/@hidden",
                report,
                _location,
                CellProtection.Default.Hidden));

        /// <summary>
        /// One <c>font</c> element (FS-01 §6.4), left on its end tag — a <c>fonts/font</c> record
        /// or the <c>font</c> child of a <c>dxf</c>, which are the same grammar.
        /// </summary>
        /// <remarks>
        /// <para>Each member takes its <b>first</b> stated value, the rule
        /// <see cref="RichTextReader"/> applies to the same properties on an <c>rPr</c>: the schema
        /// declares each child at most once, so a repeat is malformed markup that needs a rule
        /// rather than an accident, and a member a malformed sibling could not set stays open to a
        /// later one.</para>
        /// <para>The colour is <em>buffered</em> rather than resolved. §6.7.1's palette override is
        /// the last child of <c>styleSheet</c>, so resolving an <c>@indexed</c> font colour here
        /// would resolve it against the default palette in precisely the workbooks that replace it;
        /// <see cref="Complete"/> runs the ladder once the palette is known.</para>
        /// <para><b>A member the element does not state stays null</b>, and neither the schema
        /// defaults nor §6.4's <c>scheme</c> substitution are applied here. Both are properties of
        /// the <em>font table</em>, whose records inherit from nothing, and this walk also reads
        /// §6.2's differential fonts, where "not stated" is the whole content of a per-property
        /// override. <see cref="ResolveFonts"/> collapses them for the table.</para>
        /// </remarks>
        private FontDraft ReadFont(XmlReader reader)
        {
            string? name = null;
            double? sizePt = null;
            bool? bold = null;
            bool? italic = null;
            UnderlineKind? underline = null;
            bool? strike = null;
            VertAlignKind? vertAlign = null;
            ColorAttributes? color = null;
            int? family = null;
            int? charset = null;
            FontScheme? scheme = null;
            bool schemeTaken = false;

            foreach (string child in Children(reader))
            {
                switch (child)
                {
                    // `val=""` is how markup spells "no face here", which is why the test is on
                    // length and not on null — the same reading RichTextReader takes for `rFont`.
                    case FontNameElement:
                        name ??= reader.GetAttribute(ValueAttribute) is { Length: > 0 } face ? face : null;
                        break;

                    case SizeElement:
                        sizePt ??= ReadSize(reader);
                        break;

                    case BoldElement:
                        bold ??= ReadToggle(reader, "font/b/@val");
                        break;

                    case ItalicElement:
                        italic ??= ReadToggle(reader, "font/i/@val");
                        break;

                    case UnderlineElement:
                        underline ??= ReadUnderline(reader);
                        break;

                    case StrikeElement:
                        strike ??= ReadToggle(reader, "font/strike/@val");
                        break;

                    case VertAlignElement:
                        vertAlign ??= ReadVertAlign(reader);
                        break;

                    case ColorElement:
                        color ??= ColorReader.Attributes(reader);
                        break;

                    // §6.4 keeps both "for fallback hints" and reads nothing into either, so
                    // neither is checked against a declared set — ECMA-376 gives `family` five
                    // values and `charset` a Windows table, and a producer's own number is a hint
                    // the text module may still want at M5. Only a value outside `xsd:int`'s
                    // lexical space is dropped, with the W2010 OPEN-19 gives every such attribute.
                    case FamilyElement:
                        family ??= Value(reader, "font/family/@val");
                        break;

                    case CharsetElement:
                        charset ??= Value(reader, "font/charset/@val");
                        break;

                    case SchemeElement:
                        if (!schemeTaken)
                        {
                            schemeTaken = true;
                            scheme = ReadScheme(reader);
                        }

                        break;

                    default:
                        break;
                }
            }

            _entries.Advance();
            return new FontDraft(
                name,
                sizePt,
                bold,
                italic,
                underline,
                strike,
                vertAlign,
                color,
                family,
                charset,
                scheme);
        }

        /// <summary>
        /// One <c>border</c> element (FS-01 §6.6), left on its end tag — a <c>borders/border</c>
        /// record or the <c>border</c> child of a <c>dxf</c>, which are the same grammar.
        /// </summary>
        /// <remarks>
        /// The two flags are read before the walk because they are attributes of <c>border</c>
        /// itself; the five sides are children, and each takes its first stated element for the
        /// reason <see cref="ReadFont"/> gives. A side the element omits, and an absent flag, stay
        /// null here and are collapsed onto their schema defaults by <see cref="ResolveBorders"/>
        /// — again for the reason <see cref="ReadFont"/> gives.
        /// </remarks>
        private BorderDraft ReadBorder(XmlReader reader, bool differential = false)
        {
            bool? diagonalUp = Flag(reader, "diagonalUp", "border/@diagonalUp");
            bool? diagonalDown = Flag(reader, "diagonalDown", "border/@diagonalDown");

            EdgeDraft? left = null;
            EdgeDraft? right = null;
            EdgeDraft? top = null;
            EdgeDraft? bottom = null;
            EdgeDraft? diagonal = null;
            EdgeDraft? vertical = null;
            EdgeDraft? horizontal = null;

            foreach (string child in Children(reader))
            {
                switch (child)
                {
                    case LeftElement or StartElement:
                        left ??= ReadEdge(reader, LeftElement);
                        break;

                    case RightElement or EndElement:
                        right ??= ReadEdge(reader, RightElement);
                        break;

                    case TopElement:
                        top ??= ReadEdge(reader, TopElement);
                        break;

                    case BottomElement:
                        bottom ??= ReadEdge(reader, BottomElement);
                        break;

                    case DiagonalElement:
                        diagonal ??= ReadEdge(reader, DiagonalElement);
                        break;

                    // The lines inside what a table style's part covers (§6.9). A cell has no inside, so in a
                    // `borders/border` the two say nothing, and are consumed like any other child.
                    case VerticalElement when differential:
                        vertical ??= ReadEdge(reader, VerticalElement);
                        break;

                    case HorizontalElement when differential:
                        horizontal ??= ReadEdge(reader, HorizontalElement);
                        break;

                    default:
                        break;
                }
            }

            _entries.Advance();
            return new BorderDraft(left, right, top, bottom, diagonal, diagonalUp, diagonalDown, vertical, horizontal);
        }

        /// <summary>
        /// An <c>xsd:boolean</c> attribute that a caller must tell apart from an absent one.
        /// </summary>
        /// <remarks>
        /// <see cref="XmlAttributes.ReadBoolean"/> answers "absent" and "malformed" with the same
        /// schema default, which is what a <c>borders/border</c> wants and what a <c>dxf</c>'s
        /// cannot use. Only absence is lifted: a malformed value still takes the default and its
        /// W2010 (OPEN-19), and it has still claimed the attribute — the file wrote it.
        /// </remarks>
        private bool? Flag(XmlReader reader, string attribute, string path) =>
            reader.GetAttribute(attribute) is string value
                ? XmlAttributes.ReadBoolean(value, path, report, _location)
                : null;

        /// <summary>
        /// One side of a <c>border</c> — its <c>@style</c> and its buffered <c>color</c> child.
        /// </summary>
        /// <remarks>
        /// <c>@style</c> is read off the side element itself and the only child §6.6 names is
        /// <c>color</c>, so the side is walked through the same helper the records use — which
        /// leaves the reader on the side's end tag and is why <see cref="Children"/> checks before
        /// skipping.
        /// </remarks>
        private EdgeDraft ReadEdge(XmlReader reader, string side)
        {
            BorderStyle style = ReadBorderStyle(reader, side);
            ColorAttributes? color = null;

            foreach (string child in Children(reader))
            {
                if (string.Equals(child, ColorElement, StringComparison.Ordinal))
                {
                    color ??= ColorReader.Attributes(reader);
                }
            }

            return new EdgeDraft(style, color);
        }

        /// <summary>
        /// A side's <c>@style</c> — all fourteen <c>ST_BorderStyle</c> values of §6.6.
        /// </summary>
        /// <remarks>
        /// Absent is <c>none</c>, which is <c>CT_BorderPr/@style</c>'s own schema default, so a
        /// bare <c>&lt;left/&gt;</c> draws nothing and says nothing. A value outside the fourteen
        /// takes that same default with <b>W2010</b> — §6.8's "unknown enum values → attribute
        /// dropped + W2010" applied to the enum §6.6 owns (FS-01 OPEN-32).
        /// </remarks>
        private BorderStyle ReadBorderStyle(XmlReader reader, string side) =>
            reader.GetAttribute("style") switch
            {
                null or "none" => BorderStyle.None,
                "hair" => BorderStyle.Hair,
                "thin" => BorderStyle.Thin,
                "medium" => BorderStyle.Medium,
                "thick" => BorderStyle.Thick,
                "double" => BorderStyle.Double,
                "dotted" => BorderStyle.Dotted,
                "dashed" => BorderStyle.Dashed,
                "dashDot" => BorderStyle.DashDot,
                "dashDotDot" => BorderStyle.DashDotDot,
                "mediumDashed" => BorderStyle.MediumDashed,
                "mediumDashDot" => BorderStyle.MediumDashDot,
                "mediumDashDotDot" => BorderStyle.MediumDashDotDot,
                "slantDashDot" => BorderStyle.SlantDashDot,
                string value => OutOfSet(value, "border/" + side + "/@style", BorderStyle.None),
            };

        /// <summary>
        /// Reads a <c>CT_BooleanProperty</c> toggle — a font's <c>b</c>, <c>i</c> and
        /// <c>strike</c>.
        /// </summary>
        /// <remarks>
        /// <c>@val</c> defaults to <see langword="true"/> (ECMA-376 <c>CT_BooleanProperty</c>), so
        /// a bare <c>&lt;b/&gt;</c> is bold and <c>@val</c> is how a file switches it off. A value
        /// outside <c>xsd:boolean</c>'s case-sensitive lexical space takes W2010 and that same
        /// default — OPEN-19's reading, which is why this cannot go through
        /// <see cref="XmlAttributes.ReadBoolean"/>: that helper's fallback is
        /// <see langword="false"/>, right for the attributes whose schema default is false and
        /// wrong for these. <see cref="RichTextReader"/> carries the twin of this method for the
        /// same elements on an <c>rPr</c>.
        /// </remarks>
        private bool ReadToggle(XmlReader reader, string attribute) =>
            reader.GetAttribute(ValueAttribute) switch
            {
                null or "1" or "true" => true,
                "0" or "false" => false,
                string value => OutOfSet(value, attribute, fallback: true),
            };

        /// <summary>Reads a font's <c>u/@val</c> (§6.4).</summary>
        /// <remarks>
        /// §6.4, verbatim: <c>single</c> is the default "when the element is present" without
        /// <c>@val</c>, and an unknown value is <c>Single</c> + <b>W2010</b>. An <em>absent</em>
        /// <c>u</c> is <see cref="UnderlineKind.None"/> and never reaches here — a font record
        /// inherits from nothing, so "no underline element" is "not underlined".
        /// </remarks>
        private UnderlineKind ReadUnderline(XmlReader reader) =>
            reader.GetAttribute(ValueAttribute) switch
            {
                null or "single" => UnderlineKind.Single,
                "none" => UnderlineKind.None,
                "double" => UnderlineKind.Double,
                "singleAccounting" => UnderlineKind.SingleAccounting,
                "doubleAccounting" => UnderlineKind.DoubleAccounting,
                string value => OutOfSet(value, "font/u/@val", UnderlineKind.Single),
            };

        /// <summary>Reads a font's <c>vertAlign/@val</c> (§6.4).</summary>
        /// <remarks>
        /// The attribute is schema-required with no default, so an element carrying none states
        /// nothing and the record keeps <see cref="VertAlignKind.Baseline"/> — silently, because
        /// baseline is what the absence of a vertical alignment renders as and nothing is
        /// approximated by saying so. An unknown value takes W2010 and the same baseline: unlike a
        /// rich-text run, where dropping the property lets the cell font's own value through, a
        /// font record has nothing to fall back to (FS-01 OPEN-32).
        /// </remarks>
        private VertAlignKind ReadVertAlign(XmlReader reader) =>
            reader.GetAttribute(ValueAttribute) switch
            {
                null or "baseline" => VertAlignKind.Baseline,
                "superscript" => VertAlignKind.Superscript,
                "subscript" => VertAlignKind.Subscript,
                string value => OutOfSet(value, "font/vertAlign/@val", VertAlignKind.Baseline),
            };

        /// <summary>Reads a font's <c>scheme/@val</c> (§6.4).</summary>
        private FontScheme? ReadScheme(XmlReader reader) =>
            reader.GetAttribute(ValueAttribute) switch
            {
                "major" => FontScheme.Major,
                "minor" => FontScheme.Minor,

                // ST_FontScheme's third value, and an absent @val: the record selects no theme
                // face, which the model already spells as a null Scheme. Faithful, so silent.
                null or "none" => null,

                string value => OutOfSet<FontScheme?>(value, "font/scheme/@val", null),
            };

        /// <summary>Reads a font's <c>sz/@val</c> in points (§6.4).</summary>
        /// <remarks>
        /// <c>xsd:double</c> in the invariant culture (§7 forbids locale reads). A size no font of Excel's can
        /// have is not a font size (<see cref="FontSize.TryReadRecord"/>): it is dropped with W2010 and the
        /// record states no size, rather than carrying one the file cannot have meant.
        /// </remarks>
        private double? ReadSize(XmlReader reader) => reader.GetAttribute(ValueAttribute) switch
        {
            null => null,
            string value when FontSize.TryReadRecord(value, out double points) => points,
            string value => OutOfSet<double?>(value, "font/sz/@val", null),
        };

        /// <summary>
        /// An <c>@val</c> that is a plain integer — <c>font/family</c> and <c>font/charset</c>,
        /// both of which §6.4 keeps uninterpreted.
        /// </summary>
        private int? Value(XmlReader reader, string attribute) =>
            XmlAttributes.ReadIndex(reader.GetAttribute(ValueAttribute), _within + attribute, report, _location);

        /// <summary>
        /// The local names of the element's own SpreadsheetML children, in document order, with
        /// the reader positioned on each as it is yielded and the whole element consumed at the end.
        /// </summary>
        /// <remarks>
        /// <para>Every child is consumed whole once the caller has looked at it, so nothing deeper
        /// is ever reached and markup in a namespace this module does not read cannot leave a
        /// grandchild exposed at this level (§2.3, the reading FS-01 OPEN-23 (f) records). A child
        /// in a foreign namespace is skipped without being yielded.</para>
        /// <para><b>A caller may consume the child itself</b> — a border side's own
        /// <c>color</c> is read by nesting this same walk — so the skip is conditional on the
        /// reader still standing where the yield left it. Skipping unconditionally from a child's
        /// <em>end</em> tag would run on to the next sibling's end tag and swallow it whole.</para>
        /// <para>Iterator rather than a shared loop body because the callers want different
        /// switches over the same traversal, and because a caller that stopped enumerating early
        /// would leave the reader mid-element — which is why none of them does.</para>
        /// </remarks>
        private static IEnumerable<string> Children(XmlReader reader)
        {
            if (reader.IsEmptyElement)
            {
                yield break;
            }

            int depth = reader.Depth;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    yield break;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                int childDepth = reader.Depth;
                if (Ours(reader))
                {
                    yield return reader.LocalName;
                }

                if (reader.NodeType == XmlNodeType.Element && reader.Depth == childDepth)
                {
                    XmlSubtree.Skip(reader);
                }
            }
        }

        /// <summary>
        /// One <c>font</c> element as the walk read it — §6.4's members with the <c>color</c>
        /// element's attributes still unresolved, because the palette they may index is declared
        /// after every font in the part.
        /// </summary>
        /// <remarks>
        /// Every member is nullable and null means "the element did not state it", which is what
        /// §6.2's differential fonts need and what <see cref="ResolveFonts"/> collapses for the
        /// <c>fonts</c> table.
        /// </remarks>
        private sealed record FontDraft(
            string? Name,
            double? SizePt,
            bool? Bold,
            bool? Italic,
            UnderlineKind? Underline,
            bool? Strike,
            VertAlignKind? VertAlign,
            ColorAttributes? Color,
            int? Family,
            int? Charset,
            FontScheme? Scheme);

        /// <summary>One side of a <c>border</c>, with its colour still unresolved.</summary>
        /// <param name="Style"><c>@style</c>.</param>
        /// <param name="Color">
        /// The <c>color</c> child's attributes, or <see langword="null"/> when the side wrote none.
        /// </param>
        private sealed record EdgeDraft(BorderStyle Style, ColorAttributes? Color)
        {
            /// <summary>A side the record does not state.</summary>
            internal static EdgeDraft None { get; } = new(BorderStyle.None, Color: null);
        }

        /// <summary>
        /// One <c>border</c> element as the walk read it: a side the element omits is null, and so
        /// is a flag it does not write.
        /// </summary>
        private sealed record BorderDraft(
            EdgeDraft? Left,
            EdgeDraft? Right,
            EdgeDraft? Top,
            EdgeDraft? Bottom,
            EdgeDraft? Diagonal,
            bool? DiagonalUp,
            bool? DiagonalDown,
            EdgeDraft? Vertical,
            EdgeDraft? Horizontal);

        /// <summary>One <c>tableStyle</c> whose <c>dxf</c>s are not looked up yet.</summary>
        private sealed record TableStyleDraft(string Name, Dictionary<TableStylePart, (int Dxf, int Size)> Parts);

        /// <summary>
        /// One <c>dxfs/dxf</c> as the walk read it — §6.2's five properties plus
        /// <c>protection</c>, with the colours of its font, border and fill still unresolved for
        /// the reason <see cref="FontDraft"/> gives.
        /// </summary>
        private sealed record DxfDraft(
            FontDraft? Font,
            DxfNumberFormat? NumberFormat,
            FillDraft? Fill,
            BorderDraft? Border,
            CellAlignment? Alignment,
            CellProtection? Protection);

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
        /// everything: an <c>rgbColor</c> whose <c>@rgb</c> §6.7 rule 2 cannot read names no colour,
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
            int index = -1;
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

                index++;
                if (!Rgba.TryParseArgb(reader.GetAttribute("rgb") ?? string.Empty, out Rgba color))
                {
                    report.Warn(
                        ParseWarnings.InvalidColour,
                        WarningSeverity.Warn,
                        [PaletteEntryPath(index)],
                        _location);
                    color = DefaultPaletteEntry(index);
                }

                // The palette has 64 places: an entry past them is in none (FS-01 OPEN-21), and is not kept.
                if (index < IndexedPalette.TableSize)
                {
                    _paletteOverride.Add(color.ToOpaque());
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
            report.Warn(ParseWarnings.UnknownEnumValue, WarningSeverity.Warn, [value, _within + attribute], _location);
            return fallback;
        }

        /// <summary>
        /// The cell formats of a workbook that names no cell style. Excel prints the first of them, and each one that says the
        /// same, in the default font and as <c>General</c>, without a fill, a border or an alignment, whatever they say (§6.2).
        /// </summary>
        /// <param name="formats">The formats of the style part, one at least.</param>
        /// <returns>The formats that print, each at its place.</returns>
        private List<CellFormat> WithPlainFirst(IReadOnlyList<CellFormat> formats)
        {
            int general = BuiltInNumberFormats.General;
            if (_numberFormats.ContainsKey(general))
            {
                // The other formats take the code that the workbook gives id 0, so General needs an id of its own.
                general = FirstCustomNumberFormatId;
                while (!_numberFormats.TryAdd(general, BuiltInFormatCodes.General))
                {
                    general++;
                }
            }

            // An xfId that names no record counts as 0, and that of the first format is taken for 0 whatever it is (measured).
            CellFormat first = formats[0] with { StyleXfId = 0 };
            CellFormat Based(CellFormat format) => format with { StyleXfId = format.StyleXfId is int at && AddressesNamedFormat(at) ? at : 0 };
            return
            [
                .. formats.Select((format, index) => index == 0 || Based(format) == first
                    ? CellFormat.Default with { NumberFormatId = general, StyleXfId = format.StyleXfId }
                    : format),
            ];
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

        /// <summary>
        /// Notes an id of an <c>xf</c> that names no record. Not 0, which is what the schema gives an <c>xf</c>
        /// that states no id: a part without the table leaves every cell at the default and lacks nothing.
        /// </summary>
        private static void Missing(SortedSet<int> missing, int id, int records)
        {
            if (id != 0 && (id < 0 || id >= records))
            {
                missing.Add(id);
            }
        }

        private void ReportMissing(string attribute, SortedSet<int> missing)
        {
            foreach (int id in missing)
            {
                report.Warn(ParseWarnings.StyleRecordMissing, WarningSeverity.Warn, [attribute, id], _location);
            }
        }

        private bool AddressesNamedFormat(int xfId) => xfId >= 0 && xfId < _namedFormats.Count;

        private bool Inside(string table) => string.Equals(_openChild, table, StringComparison.Ordinal);

        private static bool Ours(XmlReader reader) =>
            string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal);
    }
}
