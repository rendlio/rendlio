using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// One sheet's header/footer state while its pages are composed: the tokenised variants, cached so
/// each string is tokenised — and its lenient readings reported — once per sheet rather than once per
/// page, and whether any page of the sheet selected a non-empty string.
/// </summary>
internal sealed class HeaderFooterSheetState
{
    private readonly TokenizedHeaderFooter?[] _tokens = new TokenizedHeaderFooter?[6];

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

    /// <summary>The tokens of one variant's header or footer, tokenised on first use.</summary>
    /// <param name="variant">The variant §11.3 selected.</param>
    /// <param name="footer">Whether the footer string is wanted rather than the header's.</param>
    /// <param name="report">The run accumulator, for the tokenizer's entries.</param>
    /// <returns>The three section streams.</returns>
    internal TokenizedHeaderFooter Tokens(HeaderFooterVariant variant, bool footer, ReportBuilder report)
    {
        int slot = ((int)variant * 2) + (footer ? 1 : 0);
        return _tokens[slot] ??= HeaderFooterTokenizer.Tokenize(
            footer ? HeaderFooterVariants.Footer(Setup.Hf, variant) : HeaderFooterVariants.Header(Setup.Hf, variant),
            report,
            Location);
    }
}

/// <summary>
/// FS-03 §11 for one conversion: selects a page's header and footer (§11.3), tokenises them (§11.1),
/// expands their fields (§11.2), shapes the text through FS-06 and places it in §5.4's bands (§11.4)
/// — producing the ops §12's layer 8 appends after the body's <c>restore</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Geometry, as §11.4 states it.</b> The horizontal span is <c>[leftMargin, pageW − rightMargin]</c>;
/// the left section starts at its start, the center section is centered on its midpoint, the right
/// section ends at its end, and "sections that collide simply overlap (no reflow — faithful)". Each
/// line of a section is aligned on its own — a two-line center section centers each line — since the
/// rule names a section's alignment and a line is the thing that has a width. Vertically, §5.4: the
/// header block's top edge is at <c>y = header</c> and its lines stack downward; the footer block's
/// bottom edge is at <c>pageH − footer</c> and its lines stack upward — implemented as the block's
/// height subtracted once, then the same downward stacking. Each section is its own block: a
/// two-line left footer and a one-line right footer both end on the same bottom edge. Nothing here
/// clips against the body and nothing reads §6.5's centering (§11.4's last bullet).
/// </para>
/// <para>
/// <b>Line pitch and baseline.</b> "Line pitch = lineHeight of each line's largest font" — FS-06 §5's
/// <c>(Ascent + Descent + LineGap) × sizePt</c> for the run with the largest size on the line, the
/// first such run when two tie. Where the baseline sits inside that line box §11.4 does not say;
/// the line's top plus that same font's <c>Ascent × sizePt</c> is used — FS-06 §9's own placement for
/// a stacked line — and FS-03 <b>OPEN-33</b> records the choice and its two tie-breaks. A line with
/// no run (two consecutive line breaks) takes its pitch from the run state in force at its start,
/// so it still occupies a line.
/// </para>
/// <para>
/// <b>Fonts.</b> The default font, where a string sets none, is the Normal style's family at its size
/// — §11.4's provisional rule, FS-03 <b>OPEN-13</b> — read from where the seam put it,
/// <c>LayoutInputs.NormalFace</c> and <c>NormalSizePt</c>, family and size only: the toggles start
/// clear and the default colour is FS-01 §6.7's text default, black. <c>scaleWithDoc</c> multiplies
/// every size by <c>s/100</c> before shaping, so glyph advances scale with the text (§5.3's closing
/// paragraph applied to §11.4's rule); clear, the sizes are the string's own. The shaping is FS-06
/// §6's through the run's <see cref="TextShaper"/>, decorations FS-06 §8's through
/// <see cref="TextDecorator"/>, and super/subscript FS-06 §7's through the run's
/// <see cref="VertAlignKind"/> — nothing about a glyph is decided here.
/// </para>
/// <para>
/// <b>Report.</b> Per sheet that selected a non-empty string: <c>F-LAY-hf</c> <c>rendered</c>, and
/// <c>F-LAY-hf-variants</c> <c>rendered</c> when either selection attribute is set. §11.4's
/// <c>alignWithMargins=0</c> is "provisionally treated the same, W3009 info" (OPEN-6): the span is
/// the same, and the sheet earns the warning and an <c>approximated</c> occurrence once. The
/// tokenizer's three entries are raised when a variant is first tokenised, which is the first page
/// that selects it. Nothing is recorded for a sheet none of whose pages had a header or footer: it
/// made no §11 decision.
/// </para>
/// </remarks>
internal sealed class HeaderFooterComposer
{
    /// <summary>The detail beside an <c>F-LAY-hf</c> <c>approximated</c> occurrence for W3009.</summary>
    internal const string AlignWithMarginsDetail =
        "headerFooter/@alignWithMargins is false, whose exact meaning FS-03 OPEN-6 has not measured; "
        + "the header and footer span the printable body [left, pageW - right] as when it is true "
        + "(FS-03 section 11.4).";

    /// <summary>§11.4's default text colour where no <c>&amp;K</c> appears: FS-01 §6.7's text default.</summary>
    internal static Rgba DefaultColor => Rgba.Black;

    private static readonly HeaderFooterSection[] Sections =
        [HeaderFooterSection.Left, HeaderFooterSection.Center, HeaderFooterSection.Right];

    private readonly TextShaper _shaper;
    private readonly FontResolver _fonts;
    private readonly TextDecorator _decorator;
    private readonly HeaderFooterFields _fields;
    private readonly ReportBuilder _report;
    private readonly string _defaultFamily;
    private readonly double _defaultSizePt;
    private readonly Dictionary<int, FontMetrics> _metrics = [];

    /// <summary>Creates the composer for one conversion.</summary>
    /// <param name="inputs">The engine's inputs: the shaper, the resolver, the Normal face and size, the style table's palette.</param>
    /// <param name="options">The run's options, for §11.2's fields.</param>
    /// <param name="dateSystem">The workbook's date system, for §11.2's date and time.</param>
    /// <param name="report">The run accumulator, shared with the shaper and the resolver.</param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    internal HeaderFooterComposer(LayoutInputs inputs, RenderOptions options, DateSystem dateSystem, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(report);

        _shaper = inputs.Shaper;
        _fonts = inputs.Fonts;
        _decorator = new TextDecorator(report);
        _fields = new HeaderFooterFields(options, dateSystem, inputs.Styles.Palette.LegacyValues);
        _report = report;
        _defaultFamily = inputs.NormalFace.Requested.Family;
        _defaultSizePt = inputs.NormalSizePt;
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

    /// <summary>§12's layer 8 for one page: the header's runs, then the footer's.</summary>
    /// <param name="sheet">The sheet's state.</param>
    /// <param name="pageInSheet">The page's 1-based position among the sheet's own pages (§11.3's "page 1 of the sheet").</param>
    /// <param name="page">The numbers §11.3 gave the page, and the sheet name.</param>
    /// <returns>The ops, in paint order; empty when the page has neither.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> or <paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageInSheet"/> is below 1.</exception>
    internal IReadOnlyList<IrOp> Compose(HeaderFooterSheetState sheet, int pageInSheet, HeaderFooterPage page)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(page);

        HeaderFooterSpec spec = sheet.Setup.Hf;
        HeaderFooterVariant variant = HeaderFooterVariants.Select(spec, pageInSheet, page.LogicalNumber);
        bool header = HeaderFooterVariants.Header(spec, variant).Length > 0;
        bool footer = HeaderFooterVariants.Footer(spec, variant).Length > 0;
        if (!header && !footer)
        {
            return [];
        }

        sheet.Used = true;
        List<IrOp> ops = [];
        if (header)
        {
            Block(sheet, sheet.Tokens(variant, footer: false, _report), page, header: true, ops);
        }

        if (footer)
        {
            Block(sheet, sheet.Tokens(variant, footer: true, _report), page, header: false, ops);
        }

        return ops;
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
        if (spec.DifferentFirst || spec.DifferentOddEven)
        {
            _report.Add(Features.F_LAY_HfVariants, FeatureStatus.Rendered, sheet.Location);
        }

        if (!spec.AlignWithMargins)
        {
            _report.Warn(
                LayoutWarnings.AlignWithMarginsTreatedAsTrue,
                LayoutWarnings.Severity(LayoutWarnings.AlignWithMarginsTreatedAsTrue),
                [],
                sheet.Location);
            _report.Add(Features.F_LAY_Hf, FeatureStatus.Approximated, sheet.Location, AlignWithMarginsDetail);
        }
    }

    /// <summary>One header or footer block: its three sections, each laid out per §11.4 and appended in L, C, R order.</summary>
    private void Block(HeaderFooterSheetState sheet, TokenizedHeaderFooter tokens, HeaderFooterPage page, bool header, List<IrOp> ops)
    {
        ResolvedPageSetup setup = sheet.Setup;
        double factor = setup.Hf.ScaleWithDoc ? setup.ScalePercent / 100.0 : 1.0;
        double spanStart = setup.Margins.Left;
        double spanEnd = setup.PaperWPt - setup.Margins.Right;

        foreach (HeaderFooterSection section in Sections)
        {
            IReadOnlyList<HeaderFooterToken> stream = tokens.Of(section);
            if (stream.Count == 0)
            {
                continue;
            }

            List<ShapedHeaderFooterLine> lines = Shape(Lines(stream, page, factor), sheet.Location);

            // §5.4: the header's top edge at y = header, stacking down; the footer's bottom edge at
            // pageH − footer, stacking up — which is the block's height taken off once.
            double y = header
                ? setup.Margins.Header
                : setup.PaperHPt - setup.Margins.Footer - lines.Sum(static line => line.PitchPt);

            foreach (ShapedHeaderFooterLine line in lines)
            {
                double x = section switch
                {
                    HeaderFooterSection.Left => spanStart,
                    HeaderFooterSection.Right => spanEnd - line.AdvancePt,
                    _ => ((spanStart + spanEnd) / 2.0) - (line.AdvancePt / 2.0),
                };

                double baseline = y + line.AscentPt;
                foreach (IrOp op in line.Ops)
                {
                    ops.Add(Translate(op, x, baseline));
                }

                y += line.PitchPt;
            }
        }
    }

    /// <summary>
    /// §11.1's run state applied over one section's stream: the lines it breaks into, each a list of
    /// styled runs, with adjacent runs of one style merged so a field and the literal beside it shape
    /// as one run.
    /// </summary>
    private List<HeaderFooterLine> Lines(IReadOnlyList<HeaderFooterToken> stream, HeaderFooterPage page, double factor)
    {
        var state = new RunState(_defaultFamily, _defaultSizePt, factor);
        List<HeaderFooterLine> lines = [];
        var line = new HeaderFooterLine(state.Style());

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

                case HeaderFooterLineBreakToken:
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
        }

        lines.Add(line);
        return lines;
    }

    /// <summary>FS-06 §6, §7 and §8 over each line, and §11.4's pitch and baseline for it.</summary>
    private List<ShapedHeaderFooterLine> Shape(List<HeaderFooterLine> lines, ReportLocation location)
    {
        List<ShapedHeaderFooterLine> shaped = new(lines.Count);
        foreach (HeaderFooterLine line in lines)
        {
            if (line.Runs.Count == 0)
            {
                // An empty line still has a pitch: the state font in force where it began (OPEN-33).
                FontMetrics metrics = Metrics(line.StateAtStart, location);
                shaped.Add(new ShapedHeaderFooterLine(
                    [],
                    AdvancePt: 0.0,
                    metrics.LineHeightPt(line.StateAtStart.SizePt),
                    metrics.Ascent * line.StateAtStart.SizePt));
                continue;
            }

            var runs = new StyledRun[line.Runs.Count];
            var decorations = new RunDecoration[line.Runs.Count];
            RunStyle largest = line.Runs[0].Style;
            for (int index = 0; index < line.Runs.Count; index++)
            {
                (string text, RunStyle style) = line.Runs[index];
                runs[index] = new StyledRun(text, style.Key, style.SizePt, style.Rgba, style.VertAlign);
                decorations[index] = new RunDecoration(style.Underline, style.Strike);
                if (style.SizePt > largest.SizePt)
                {
                    largest = style;
                }
            }

            ShapedLine segment = _shaper.Shape(runs, location);
            IReadOnlyList<IrOp> ops = _decorator.Decorate(
                new DecoratedSegment(segment, decorations, CellContentSpan.Unavailable),
                location);

            FontMetrics largestMetrics = Metrics(largest, location);
            shaped.Add(new ShapedHeaderFooterLine(
                ops,
                segment.AdvancePt,
                largestMetrics.LineHeightPt(largest.SizePt),
                largestMetrics.Ascent * largest.SizePt));
        }

        return shaped;
    }

    /// <summary>FS-06 §5's metrics of the face a style resolves to, read once per face per conversion.</summary>
    private FontMetrics Metrics(RunStyle style, ReportLocation location)
    {
        ResolvedFont face = _fonts.Resolve(style.Key, location);
        if (_metrics.TryGetValue(face.IrFontId, out FontMetrics? metrics))
        {
            return metrics;
        }

        metrics = FontMeasurement.ReadMetrics(face);
        _metrics[face.IrFontId] = metrics;
        return metrics;
    }

    /// <summary>
    /// A segment-relative op moved to the page: FS-06 hands back coordinates relative to the segment's
    /// start and baseline (<see cref="ShapedLine"/>'s convention), and this is the addition it names.
    /// </summary>
    private static IrOp Translate(IrOp op, double dx, double dy) => op switch
    {
        IrTextOp text => text with { XPt = text.XPt + dx, YBaselinePt = text.YBaselinePt + dy },
        IrFillRectOp rect => rect with { Rect = new IrRect(rect.Rect.X + dx, rect.Rect.Y + dy, rect.Rect.W, rect.Rect.H) },
        _ => throw new InvalidOperationException(
            $"FS-06 handed back a {op.Op} op for a header/footer segment; only text and fillRect are expected."),
    };

    /// <summary>One run's whole style: what FS-06 §6 shapes with and what §8 decorates with.</summary>
    private sealed record RunStyle(
        FontKey Key,
        double SizePt,
        uint Rgba,
        VertAlignKind VertAlign,
        UnderlineKind Underline,
        bool Strike);

    /// <summary>One line of one section before shaping: its runs, and the style in force where it began.</summary>
    private sealed class HeaderFooterLine
    {
        internal HeaderFooterLine(RunStyle stateAtStart)
        {
            StateAtStart = stateAtStart;
        }

        internal RunStyle StateAtStart { get; }

        internal List<(string Text, RunStyle Style)> Runs { get; } = [];

        internal void Append(string text, RunStyle style)
        {
            if (Runs.Count > 0 && Runs[^1].Style == style)
            {
                Runs[^1] = (Runs[^1].Text + text, style);
                return;
            }

            Runs.Add((text, style));
        }
    }

    /// <summary>One line after shaping: its page-relative-to-be ops and §11.4's three measures.</summary>
    private sealed record ShapedHeaderFooterLine(IReadOnlyList<IrOp> Ops, double AdvancePt, double PitchPt, double AscentPt);

    /// <summary>§11.1's run state for one section: the bits its tokens set and flip.</summary>
    private sealed class RunState
    {
        private readonly string _defaultFamily;
        private readonly double _defaultSizePt;
        private readonly double _factor;
        private string? _family;
        private bool _bold;
        private bool _italic;
        private bool _underline;
        private bool _doubleUnderline;
        private bool _strike;
        private VertAlignKind _vertAlign;

        internal RunState(string defaultFamily, double defaultSizePt, double factor)
        {
            _defaultFamily = defaultFamily;
            _defaultSizePt = defaultSizePt;
            _factor = factor;
            Color = DefaultColor;
        }

        internal int? SizePt { get; set; }

        internal Rgba Color { get; set; }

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
                    _underline = !_underline;
                    break;
                case HeaderFooterToggle.DoubleUnderline:
                    _doubleUnderline = !_doubleUnderline;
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

        /// <summary>The state as a run style, scaled: §11.4's <c>scaleWithDoc</c> factor is applied here and only here.</summary>
        internal RunStyle Style() => new(
            new FontKey(_family ?? _defaultFamily, _bold, _italic),
            (SizePt ?? _defaultSizePt) * _factor,
            Color.Value,
            _vertAlign,

            // Both underline toggles on at once is a state §11.1 does not word; the double rule is
            // drawn, since it is the one that includes the other (OPEN-34).
            _doubleUnderline ? UnderlineKind.Double : _underline ? UnderlineKind.Single : UnderlineKind.None,
            _strike);
    }
}
