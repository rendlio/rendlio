using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// One sheet's header/footer state while its pages are composed: the tokenised variants, cached so
/// each string is tokenised — and what it states reported — once per sheet rather than once per
/// page, and whether any page of the sheet selected a non-empty string.
/// </summary>
internal sealed class HeaderFooterSheetState
{
    private readonly TokenizedHeaderFooter?[] _tokens = new TokenizedHeaderFooter?[6];
    private readonly HashSet<(HeaderFooterVariant Variant, bool Header, HeaderFooterSection Section)> _printed = [];

    internal HeaderFooterSheetState(Sheet sheet, ResolvedPageSetup setup)
    {
        Sheet = sheet;
        Setup = setup;
        Location = ReportLocation.ForSheet(sheet.Name);
    }

    /// <summary>The sheet.</summary>
    internal Sheet Sheet { get; }

    /// <summary>Its resolved page setup, whose <see cref="ResolvedPageSetup.Hf"/> and margins §11 reads.</summary>
    internal ResolvedPageSetup Setup { get; }

    /// <summary>The sheet as a report location — every §11 entry is per sheet.</summary>
    internal ReportLocation Location { get; }

    /// <summary>Whether a page of the sheet selected a non-empty header or footer string.</summary>
    internal bool Used { get; set; }

    /// <summary>Whether a page of the sheet has a footer of which it is not known if Excel prints its first text in black.</summary>
    internal bool FooterColorOpen { get; set; }

    /// <summary>
    /// Whether a section of the sheet's headers and footers is printed for the first time. What its text has to say of
    /// fonts and signs is said then, and not once for each page that repeats it.
    /// </summary>
    internal CellOccasion Occasion(HeaderFooterVariant variant, bool header, HeaderFooterSection section) =>
        _printed.Add((variant, header, section)) ? CellOccasion.First : CellOccasion.Repeat;

    /// <summary>The tokens of one variant's header or footer, tokenised and resolved on first use.</summary>
    /// <param name="variant">The variant §11.3 selected.</param>
    /// <param name="footer">Whether the footer string is wanted rather than the header's.</param>
    /// <param name="resolution">What the theme colours and the pictures of the string stand for (§11.5).</param>
    /// <param name="report">The run accumulator, for the tokenizer's entries.</param>
    /// <returns>The three section streams.</returns>
    internal TokenizedHeaderFooter Tokens(
        HeaderFooterVariant variant,
        bool footer,
        HeaderFooterResolution resolution,
        ReportBuilder report)
    {
        int slot = ((int)variant * 2) + (footer ? 1 : 0);
        return _tokens[slot] ??= resolution.Resolve(
            Sheet,
            variant,
            footer,
            HeaderFooterTokenizer.Tokenize(
                footer ? HeaderFooterVariants.Footer(Setup.Hf, variant) : HeaderFooterVariants.Header(Setup.Hf, variant),
                report,
                Location));
    }
}

/// <summary>
/// FS-03 §11 for one conversion: selects a page's header and footer (§11.3), tokenises them (§11.1),
/// expands their fields (§11.2), shapes the text through FS-06 and places it in §5.4's bands (§11.4)
/// — producing the ops of the header, which §12 puts under the body, and those of the footer, which it puts over it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Geometry, as §11.4 states it.</b> The horizontal span is <c>[leftMargin, pageW − rightMargin]</c>, or
/// three quarters of an inch from both edges of the paper under <c>alignWithMargins=0</c>; the left section
/// starts at its start, the center section is centered on its midpoint, the right section ends at its end,
/// and each of the three has the whole of it: a line longer than the span goes on in the next line
/// (<see cref="HeaderFooterLines"/>), and sections that meet overlap. Vertically, §5.4: the header block's
/// top edge is at <c>y = header</c> and its lines stack downward; the footer block's bottom edge is at
/// <c>pageH − footer</c> and its lines stack upward — implemented as the block's height subtracted once,
/// then the same downward stacking. Nothing here clips against the body and nothing reads §6.5's centering.
/// </para>
/// <para>
/// <b>Heights.</b> A line is as high as Excel makes it on the printer: the largest ascent on it, and below the
/// baseline the largest of what its fonts take there, eight pixels included, which is the height of a row of
/// that font (<see cref="ExcelFont.PrintedLinePx"/>). The heights are those of 100 % and scaled after. The widths
/// are those of the printed size, each letter a whole number of pixels on the paper, as Excel has them, so a line can
/// divide at another word at another scale.
/// </para>
/// <para>
/// <b>Fonts.</b> The default font, where a string sets none, is the workbook's first font (§11.4): its
/// family and size from where the seam put them, <c>LayoutInputs.NormalFace</c> and
/// <c>NormalSizePt</c>, its colour and its marks from the style table. <c>scaleWithDoc</c> multiplies
/// every size by <c>s/100</c>; clear, the sizes are the string's own. The shaping is FS-06
/// §6's through the run's <see cref="TextShaper"/>, decorations FS-06 §8's through
/// <see cref="TextDecorator"/>, and super/subscript FS-06 §7's through the run's
/// <see cref="VertAlignKind"/> — nothing about a glyph is decided here.
/// </para>
/// <para>
/// <b>The first text of a footer can be black under a first font of another colour</b> (§11.4): it is, when the last
/// cell of the page is written in the footer's own font and no note after it. <see cref="LastCellFont"/> knows that cell.
/// </para>
/// <para>
/// <b>Report.</b> Per sheet that selected a non-empty string: <c>F-LAY-hf</c> <c>rendered</c>, and
/// <c>F-LAY-hf-variants</c> <c>rendered</c> when either selection attribute is set. What the tokenizer and
/// <see cref="HeaderFooterResolution"/> say of a string is said when a variant is first used, which is the
/// first page that selects it. Nothing is recorded for a sheet none of whose pages had a header or footer:
/// it made no §11 decision. A footer of which it is not known whether Excel prints its first text in black is
/// <c>F-LAY-hf</c> <c>approximated</c>, once per sheet.
/// </para>
/// </remarks>
internal sealed class HeaderFooterComposer
{
    /// <summary>§11.1 rule 6: the colour an <c>&amp;K</c> too near the end of the string goes back to, whatever the first font's.</summary>
    internal static Rgba DefaultColor => Rgba.Black;

    /// <summary>The detail beside an <c>F-LAY-hf</c> <c>approximated</c> occurrence for a footer whose colour hangs on a cell that is not known.</summary>
    internal const string FooterColorOpenDetail =
        "Excel prints the first text of a footer in black where the last cell it goes through for the page is in the "
        + "same font. Which cell that is, is not known for some pages of a sheet with more than five merged ranges and "
        + "for pages without a value of their own, so here the text has the color of the workbook's first font.";

    /// <summary>§11.4: how far the span stands off both edges of the paper under <c>alignWithMargins=0</c>.</summary>
    internal const double UnalignedMarginPt = 54.0;

    /// <summary>
    /// §11.4: how far a section of one line in one style stands off the span and off the band's edge, whatever
    /// the scale; Excel draws it another way than a section of several.
    /// </summary>
    private const double PlainInsetPt = 8.0 * PrintedGrid.PrinterPixelPt;

    /// <summary>§11.4: how far left of the span's middle such a section is centered.</summary>
    private const double PlainMiddlePt = 3.0 * PrintedGrid.PrinterPixelPt;

    private static readonly HeaderFooterSection[] Sections =
        [HeaderFooterSection.Left, HeaderFooterSection.Center, HeaderFooterSection.Right];

    private readonly TextShaper _shaper;
    private readonly FontResolver _fonts;
    private readonly TextDecorator _decorator;
    private readonly HeaderFooterFields _fields;
    private readonly HeaderFooterResolution _resolution;
    private readonly ExcelTextWidths _widths;
    private readonly PrintedGrid _grid;
    private readonly Action _checkpoint;
    private readonly ReportBuilder _report;
    private readonly FontRecord _defaultFont;
    private readonly string _defaultFamily;
    private readonly double _defaultSizePt;
    private readonly FontIndex _records;
    private readonly Dictionary<(HeaderFooterRunStyle Style, bool Named), int> _recordOf = [];

    /// <summary>Creates the composer for one conversion.</summary>
    /// <param name="inputs">The engine's inputs: the shaper, the resolver, the Normal face and size, the theme and the style table's palette.</param>
    /// <param name="options">The run's options, for §11.2's fields.</param>
    /// <param name="dateSystem">The workbook's date system, for §11.2's date and time.</param>
    /// <param name="images">The document's images, for §11.5's pictures.</param>
    /// <param name="records">The font records of the workbook.</param>
    /// <param name="report">The run accumulator, shared with the shaper and the resolver.</param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    internal HeaderFooterComposer(
        LayoutInputs inputs,
        RenderOptions options,
        DateSystem dateSystem,
        ImageTable images,
        FontIndex records,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(report);

        _shaper = inputs.Shaper;
        _fonts = inputs.Fonts;
        _decorator = new TextDecorator(report);
        _fields = new HeaderFooterFields(options, dateSystem, inputs.Styles.Palette.LegacyValues);
        _resolution = new HeaderFooterResolution(
            new PictureSources(images, new SvgPictureTranslations(inputs.Theme, inputs.Governor, SvgLimits.Defaults), inputs.Governor),
            inputs.Theme,
            report);
        _widths = new ExcelTextWidths(new CellFonts(inputs.Styles, inputs.Fonts, inputs.NormalFace, inputs.NormalSizePt), inputs.Shaper);
        _grid = PrintedGrid.For(inputs.NormalFace, inputs.NormalSizePt);
        _checkpoint = () => inputs.Governor?.Checkpoint(PipelineStage.Layout);
        _report = report;
        _defaultFont = inputs.Styles.ResolveFont(StyleTable.DefaultFontId);
        _defaultFamily = inputs.NormalFace.Requested.Family;
        _defaultSizePt = inputs.NormalSizePt;
        _records = records;
    }

    /// <summary>Starts one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="setup">Its resolved page setup.</param>
    /// <returns>The state <see cref="Compose"/> and <see cref="End"/> take.</returns>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    internal static HeaderFooterSheetState Begin(Sheet sheet, ResolvedPageSetup setup)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(setup);
        return new HeaderFooterSheetState(sheet, setup);
    }

    /// <summary>One page's header and its footer, apart: the sheet is painted between the two (§12).</summary>
    /// <param name="sheet">The sheet's state.</param>
    /// <param name="page">The page's place in the print, the numbers §11.3 gave it, and the sheet name.</param>
    /// <param name="lastCellIsIn">
    /// Whether the last cell of the page is written in a font record (<see cref="LastCellFont.IsRecord"/>);
    /// <see langword="null"/> for a page without cells. Asked only where the answer changes something.
    /// </param>
    /// <returns>The ops of each, in paint order; empty for the one the page does not have.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> or <paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The page's place is below 1.</exception>
    internal (IReadOnlyList<IrOp> Header, IReadOnlyList<IrOp> Footer) Compose(
        HeaderFooterSheetState sheet,
        HeaderFooterPage page,
        Func<int, bool?>? lastCellIsIn = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(page);

        HeaderFooterSpec spec = sheet.Setup.Hf;
        HeaderFooterVariant variant = HeaderFooterVariants.Select(spec, page.Place);
        List<IrOp> header = [];
        List<IrOp> footer = [];
        if (HeaderFooterVariants.Header(spec, variant).Length > 0)
        {
            sheet.Used = true;
            Block(sheet, sheet.Tokens(variant, footer: false, _resolution, _report), page, variant, header: true, lastCellIsIn: null, header);
        }

        if (HeaderFooterVariants.Footer(spec, variant).Length > 0)
        {
            sheet.Used = true;
            Block(sheet, sheet.Tokens(variant, footer: true, _resolution, _report), page, variant, header: false, lastCellIsIn, footer);
        }

        return (header, footer);
    }

    /// <summary>Closes one sheet: the §11 entries it earned.</summary>
    /// <param name="sheet">The sheet's state.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is <see langword="null"/>.</exception>
    internal void End(HeaderFooterSheetState sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (!sheet.Used)
        {
            return;
        }

        HeaderFooterSpec spec = sheet.Setup.Hf;
        _report.Add(Features.F_LAY_Hf, FeatureStatus.Rendered, sheet.Location);
        if (sheet.FooterColorOpen)
        {
            _report.Add(Features.F_LAY_Hf, FeatureStatus.Approximated, sheet.Location, FooterColorOpenDetail);
        }

        if (spec.DifferentFirst || spec.DifferentOddEven)
        {
            _report.Add(Features.F_LAY_HfVariants, FeatureStatus.Rendered, sheet.Location);
        }
    }

    /// <summary>One header or footer block: its three sections, each laid out per §11.4 and appended in L, C, R order.</summary>
    private void Block(
        HeaderFooterSheetState sheet,
        TokenizedHeaderFooter tokens,
        HeaderFooterPage page,
        HeaderFooterVariant variant,
        bool header,
        Func<int, bool?>? lastCellIsIn,
        List<IrOp> ops)
    {
        ResolvedPageSetup setup = sheet.Setup;
        double factor = setup.Hf.ScaleWithDoc ? setup.ScalePercent / 100.0 : 1.0;
        double pixelPt = PrintedGrid.PrinterPixelPt * factor;
        double spanStart = setup.Hf.AlignWithMargins ? setup.Margins.Left : UnalignedMarginPt;
        double spanEnd = setup.PaperWPt - (setup.Hf.AlignWithMargins ? setup.Margins.Right : UnalignedMarginPt);

        // Black, or in another size than the cells: nothing to ask the last cell for. Else it is about the first text of
        // the string, which need not be the one farthest to the left.
        HeaderFooterSection? first = lastCellIsIn is not null
            && (_defaultFont.Color ?? DefaultColor) != DefaultColor
            && (setup.Hf.ScaleWithDoc || setup.ScalePercent == 100)
                ? tokens.Order.Cast<HeaderFooterSection?>().FirstOrDefault(section => tokens.Of(section!.Value).Any(static token => token.Writes))
                : null;

        foreach (HeaderFooterSection section in Sections)
        {
            IReadOnlyList<HeaderFooterToken> stream = tokens.Of(section);
            if (stream.Count == 0)
            {
                continue;
            }

            CellOccasion occasion = sheet.Occasion(variant, header, section);
            List<HeaderFooterLine> lines =
            [
                .. Lines(stream, page, out bool changes).SelectMany(line => HeaderFooterLines.Divide(
                    line,
                    (spanEnd - spanStart) / PrintedGrid.PrinterPixelPt,
                    factor,
                    (text, style) => _widths.PrintedPx(new StyledRun(text, style.Key, Drawn(style) * factor, style.Rgba), sheet.Location),
                    _checkpoint)),
            ];
            List<(double Above, double Below)> heights = [.. lines.Select(line => Height(line, sheet.Location))];

            // One text in one style to the section's end: `&Bbold&B` is two styles, the second without a text, and
            // `&Bbold&I&I` is three.
            bool plain = !changes && lines is [{ Pieces: [{ Picture: null }] }];
            double inset = plain ? PlainInsetPt : 0.0;

            // §5.5: only such a text is black on a sheet in black and white; every other section keeps its colours.
            if (plain && setup.BlackAndWhite)
            {
                HeaderFooterPiece text = lines[0].Pieces[0];
                lines[0].Pieces[0] = text with { Style = text.Style with { Rgba = DefaultColor.Value } };
            }
            else if (section == first
                && plain
                && !stream.Any(static token => token is HeaderFooterColorToken)
                && RecordOf(lines[0].Pieces[0].Style, stream.OfType<HeaderFooterFontToken>().LastOrDefault()) is int record)
            {
                bool? same = lastCellIsIn!(record);
                sheet.FooterColorOpen |= same is null;
                if (same is true)
                {
                    HeaderFooterPiece text = lines[0].Pieces[0];
                    lines[0].Pieces[0] = text with { Style = text.Style with { Rgba = DefaultColor.Value } };
                }
            }

            // §5.4: the header's top edge at y = header, stacking down; the footer's bottom edge at
            // pageH − footer, stacking up — which is the block's height taken off once.
            double y = header
                ? setup.Margins.Header + inset
                : setup.PaperHPt - setup.Margins.Footer - inset - (heights.Sum(static line => line.Above + line.Below) * pixelPt);

            for (int index = 0; index < lines.Count; index++)
            {
                (double above, double below) = heights[index];
                double bottom = y + ((above + below) * pixelPt);
                if (bottom > 0.0 && y < setup.PaperHPt)
                {
                    PlacedLine line = Shape(lines[index], factor, plain, sheet.Location, occasion);
                    double x = section switch
                    {
                        HeaderFooterSection.Left => spanStart + inset,
                        HeaderFooterSection.Right => spanEnd - inset - line.AlignedPt,
                        _ => ((spanStart + spanEnd) / 2.0) - (line.AlignedPt / 2.0) - (plain ? PlainMiddlePt : 0.0),
                    };
                    Place(line, x, y + (above * pixelPt), below * pixelPt, pixelPt, ops);
                }

                y = bottom;
            }
        }
    }

    /// <summary>§11.4: how far a line reaches above its baseline and below it, in printer pixels at 100 %.</summary>
    /// <remarks>
    /// A line of nothing is as high as the style in force where it ends. A picture alone in a line has the style
    /// of the line break under it; in the last line of a section there is none, and the picture is the whole
    /// height of its line.
    /// </remarks>
    private (double Above, double Below) Height(HeaderFooterLine line, ReportLocation location)
    {
        double above = 0.0;
        double below = 0.0;
        foreach (HeaderFooterPiece piece in line.Pieces)
        {
            if (piece.Picture is { } picture)
            {
                above = Math.Max(above, picture.HeightPx);
            }
            else
            {
                Text(piece.Style);
            }
        }

        if (line.Pieces.Count == 0 || (line.Break is not null && below == 0.0))
        {
            Text(line.Break ?? line.StyleAtStart);
        }

        return (above, below);

        void Text(HeaderFooterRunStyle style)
        {
            ExcelFont font = ExcelFonts.Of(_fonts.Resolve(style.Key, location));
            int ascent = font.PrintedAscentPx(style.SizePt);
            above = Math.Max(above, ascent);
            below = Math.Max(below, font.PrintedLinePx(style.SizePt) - ascent);
        }
    }

    /// <summary>§11.4: the font record Excel finds for a text of a header or footer, or <see langword="null"/> where it finds none.</summary>
    /// <param name="style">The text's style; its colour is the first font's.</param>
    /// <param name="code">The last <c>&amp;"…"</c> before it.</param>
    /// <remarks>
    /// Measured: it is the first record of that typeface, size, colour and marks. Which slot of the theme a record names
    /// does not count, and no <c>charset</c> is the same as 0. A record that states no <c>family</c> is another font than
    /// the first one, if that does. A typeface of the theme finds no record.
    /// </remarks>
    private int? RecordOf(HeaderFooterRunStyle style, HeaderFooterFontToken? code)
    {
        if (code is { OfTheme: true } or { Family: null })
        {
            return null;
        }

        bool named = code is not null;
        if (!_recordOf.TryGetValue((style, named), out int at))
        {
            FontRecord asked = _defaultFont with
            {
                Name = named ? style.Key.Family : _defaultFont.Name,
                Charset = named ? null : _defaultFont.Charset,
                SizePt = style.SizePt == _defaultSizePt ? _defaultFont.SizePt : style.SizePt,
                Bold = style.Key.Bold,
                Italic = style.Key.Italic,
                Strike = style.Strike,
                VertAlign = style.VertAlign,
                Underline = style.Underline,
            };

            // Under a first font that states no family, a record with one is found as well, but the first font itself not
            // by its name: no cell is in the record Excel takes then.
            at = _defaultFont.Family is not null ? _records.FirstLike(asked)
                : named && FontIndex.Look.Comparer.Equals(_defaultFont, asked) ? _records.Count
                : Math.Min(_records.FirstLike(asked), _records.FirstLike(asked with { Family = 0 }));
            _recordOf.Add((style, named), at);
        }

        return at < _records.Count ? at : null;
    }

    /// <summary>The line under a text: §11.4, an accounting one of the first font is not drawn.</summary>
    private static UnderlineKind Drawn(UnderlineKind underline) =>
        underline is UnderlineKind.SingleAccounting or UnderlineKind.DoubleAccounting ? UnderlineKind.None : underline;

    /// <summary>The size a text is drawn at: FS-06 §7 makes a raised or lowered one smaller.</summary>
    private static double Drawn(HeaderFooterRunStyle style) =>
        style.VertAlign == VertAlignKind.Baseline ? style.SizePt : style.SizePt * 2.0 / 3.0;

    /// <summary>
    /// §11.1's run state applied over one section's stream: the lines it breaks into, each a list of
    /// pieces, with adjacent texts of one style merged so a field and the literal beside it shape
    /// as one run.
    /// </summary>
    private List<HeaderFooterLine> Lines(IReadOnlyList<HeaderFooterToken> stream, HeaderFooterPage page, out bool changes)
    {
        var state = new RunState(_defaultFont, _defaultFamily, _defaultSizePt);
        List<HeaderFooterLine> lines = [];
        var line = new HeaderFooterLine(state.Style());
        HeaderFooterRunStyle look = state.Style();
        bool begun = false;
        changes = false;

        foreach (HeaderFooterToken token in stream)
        {
            switch (token)
            {
                case HeaderFooterTextToken text:
                    line.Append(text.Text, state.Style());
                    break;

                case HeaderFooterFieldToken field:
                    string expanded = _fields.Expand(field, page);
                    if (expanded.Length > 0)
                    {
                        line.Append(expanded, state.Style());
                    }

                    break;

                case HeaderFooterPictureToken { Picture: { } picture } placed:
                    line.Pieces.Add(new HeaderFooterPiece(
                        string.Empty,
                        state.Style(),
                        new HeaderFooterInlinePicture(
                            _grid.PictureWidthPx(picture.WidthPt),
                            _grid.PictureHeightPx(picture.HeightPt),
                            OpensSection: lines.Count == 0 && line.Pieces.Count == 0,
                            placed.Plan)));
                    break;

                case HeaderFooterLineBreakToken:
                    line.Break = state.Style();
                    lines.Add(line);
                    line = new HeaderFooterLine(state.Style());
                    break;

                case HeaderFooterFontToken font:
                    state.Font(font);
                    break;

                case HeaderFooterSizeToken size:
                    state.SizePt = size.SizePt;
                    break;

                case HeaderFooterToggleToken toggle:
                    state.Flip(toggle.Toggle);
                    break;

                case HeaderFooterColorToken color:
                    state.Color = color.Color;
                    break;

                default:
                    throw new InvalidOperationException($"Unknown header/footer token {token.GetType().Name}.");
            }

            // A code before the first text, and one that states the look there is, changes nothing.
            changes |= begun && state.Style() != look;
            look = state.Style();
            begun |= line.Pieces.Count > 0;
        }

        lines.Add(line);
        return lines;
    }

    /// <summary>FS-06 §6, §7 and §8 over each text of a line, and where each piece starts in it.</summary>
    private PlacedLine Shape(HeaderFooterLine line, double factor, bool plain, ReportLocation location, CellOccasion occasion)
    {
        List<PlacedPiece> placed = [];
        double x = 0.0;
        for (int index = 0; index < line.Pieces.Count;)
        {
            if (line.Pieces[index].Picture is { } picture)
            {
                double width = (picture.WidthPx + line.GapsPx(index)) * PrintedGrid.PrinterPixelPt * factor;

                // Excel's own: the gaps stretch the picture, but for one that opens its section.
                placed.Add(new PlacedPiece(
                    x,
                    [],
                    picture,
                    picture.OpensSection ? picture.WidthPx * PrintedGrid.PrinterPixelPt * factor : width));
                x += width;
                index++;
                continue;
            }

            int first = index;
            while (index < line.Pieces.Count && line.Pieces[index].Picture is null)
            {
                index++;
            }

            var runs = new StyledRun[index - first];
            var decorations = new RunDecoration[runs.Length];
            for (int run = 0; run < runs.Length; run++)
            {
                (string text, HeaderFooterRunStyle style, _) = line.Pieces[first + run];
                runs[run] = new StyledRun(text, style.Key, style.SizePt * factor, style.Rgba, style.VertAlign);
                decorations[run] = new RunDecoration(Drawn(style.Underline), style.Strike);
            }

            ShapedLine segment = _shaper.ShapeCell([runs], location, occasion).Lines[0];
            placed.Add(new PlacedPiece(
                x,
                _decorator.DecorateCell([new DecoratedSegment(segment, decorations, CellContentSpan.Unavailable)], location, occasion)[0]));
            x += segment.AdvancePt;
        }

        return new PlacedLine(placed, plain ? x : x - Trailing());

        // The blanks a line of several ends with stand past the edge it is aligned to.
        double Trailing()
        {
            if (line.Pieces is not [.., { Picture: null } last])
            {
                return 0.0;
            }

            int blanks = last.Text.Length - last.Text.AsSpan().TrimEnd(' ').Length;
            return blanks == 0
                ? 0.0
                : _shaper.Measure(
                    [new StyledRun(new string(' ', blanks), last.Style.Key, last.Style.SizePt * factor, last.Style.Rgba, last.Style.VertAlign)],
                    location).AdvancePt;
        }
    }

    /// <summary>One line's ops on the page.</summary>
    private static void Place(PlacedLine line, double x, double baseline, double belowPt, double pixelPt, List<IrOp> ops)
    {
        foreach (PlacedPiece piece in line.Pieces)
        {
            foreach (IrOp op in piece.Ops)
            {
                // §11.4's placement of a segment FS-06 handed back in its own coordinates — the
                // same addition §8's cell path spends, and deliberately the same expression:
                // a rule and the glyphs it crosses moved by two arithmetics is how they part.
                ops.Add(ContentGeometry.Translate(op, x + piece.XPt, baseline));
            }

            if (piece.Picture is { Plan: { } plan } picture)
            {
                // §11.5: a picture stands in the middle of its line, its foot half of what the text takes below
                // the baseline under it.
                double height = picture.HeightPx * pixelPt;
                double top = baseline + (belowPt / 2.0) - height;
                IrRect part = plan.SheetRect;
                ops.AddRange(plan.PaintIn(new IrRect(
                    x + piece.XPt + (part.X * piece.WidthPt),
                    top + (part.Y * height),
                    part.W * piece.WidthPt,
                    part.H * height)));
            }
        }
    }

    /// <summary>One piece of a shaped line: where it starts in it, and its ops or its picture.</summary>
    private sealed record PlacedPiece(
        double XPt,
        IReadOnlyList<IrOp> Ops,
        HeaderFooterInlinePicture? Picture = null,
        double WidthPt = 0.0);

    /// <summary>One shaped line, and the width it is aligned by.</summary>
    private sealed record PlacedLine(IReadOnlyList<PlacedPiece> Pieces, double AlignedPt);

    /// <summary>
    /// §11.1's run state for one section: the bits its tokens set and flip, from those of the workbook's first
    /// font (§11.4).
    /// </summary>
    private sealed class RunState(FontRecord defaultFont, string defaultFamily, double defaultSizePt)
    {
        private string? _family;
        private bool _bold = defaultFont.Bold;
        private bool _italic = defaultFont.Italic;
        private bool _strike = defaultFont.Strike;
        private VertAlignKind _vertAlign = defaultFont.VertAlign;

        private UnderlineKind _underline = defaultFont.Underline;

        internal int? SizePt { get; set; }

        internal Rgba Color { get; set; } = defaultFont.Color ?? DefaultColor;

        internal void Font(HeaderFooterFontToken font)
        {
            _family = font.Family;
            _bold = font.Bold;
            _italic = font.Italic;
        }

        internal void Flip(HeaderFooterToggle toggle)
        {
            switch (toggle)
            {
                case HeaderFooterToggle.Bold:
                    _bold = !_bold;
                    break;
                case HeaderFooterToggle.Italic:
                    _italic = !_italic;
                    break;
                case HeaderFooterToggle.Underline:
                    // Measured: `&U` takes any line away, a double one too, and an accounting one, which is not drawn.
                    _underline = _underline == UnderlineKind.None ? UnderlineKind.Single : UnderlineKind.None;
                    break;
                case HeaderFooterToggle.DoubleUnderline:
                    // Measured: any other line becomes the double one.
                    _underline = _underline == UnderlineKind.Double ? UnderlineKind.None : UnderlineKind.Double;
                    break;
                case HeaderFooterToggle.Strikethrough:
                    _strike = !_strike;
                    break;
                case HeaderFooterToggle.Superscript:
                    // Rule 5: X and Y are mutually exclusive — enabling one disables the other.
                    _vertAlign = _vertAlign == VertAlignKind.Superscript ? VertAlignKind.Baseline : VertAlignKind.Superscript;
                    break;
                case HeaderFooterToggle.Subscript:
                    _vertAlign = _vertAlign == VertAlignKind.Subscript ? VertAlignKind.Baseline : VertAlignKind.Subscript;
                    break;
                default:
                    throw new InvalidOperationException($"Unknown header/footer toggle {toggle}.");
            }
        }

        /// <summary>The state as a run style, at 100 %.</summary>
        internal HeaderFooterRunStyle Style() => new(
            new FontKey(_family ?? defaultFamily, _bold, _italic),
            SizePt ?? defaultSizePt,
            Color.Value,
            _vertAlign,
            _underline,
            _strike);
    }
}
