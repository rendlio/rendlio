using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>What one shape asks FS-19 §7 to lay its text body out against.</summary>
/// <param name="Body">The body — one <see cref="ShapeTextRules.Draws"/> answers true for.</param>
/// <param name="TextRect">
/// §7.1's text rectangle in the shape's own box, in points with the box's top-left corner at the
/// origin: the preset's or the custom geometry's <c>a:rect</c> evaluated in that box, or the box
/// itself where the definition states none (§20.1.9.22's default, FS-19 ~~OPEN-22~~).
/// </param>
/// <param name="Place">
/// The shape's composed transform — its own flip and rotation and every enclosing group's — from that
/// box to sheet points (FS-19 §3, §9.1).
/// </param>
/// <param name="Chain">What the same chain turns a text body by, mirror dropped (§7.5).</param>
/// <param name="FontColour">
/// The frame's <c>xdr:style/a:fontRef</c> colour — the second rung of §7.3's ladder — or
/// <see langword="null"/> where the frame states none.
/// </param>
/// <param name="Location">
/// FS-09 §2's location of the shape that holds the body — the member's, inside a group — where FS-06's
/// own entries for the shaping are recorded.
/// </param>
internal sealed record ShapeTextSite(
    TextBody Body,
    IrRect TextRect,
    ShapeTransform Place,
    TextOrientation Chain,
    ShapeColor? FontColour,
    ReportLocation Location)
{
    /// <summary>
    /// What is wanted of letters that a text cannot show (§7.7), or <see langword="null"/> where nobody draws them: the
    /// text then stands as it would without its warp and its looks.
    /// </summary>
    internal LettersAsked? Letters { get; init; }

    /// <summary>Whether the body has been laid out before, and what it owes the report is written there.</summary>
    internal bool Again { get; init; }
}

/// <summary>§7.4's clip, in sheet points, and which of the sheet's two axes it binds.</summary>
/// <param name="Rect">The text rectangle as it lands on the sheet, the insets not taken off.</param>
/// <param name="Horizontal">
/// Its left and right edges bind: <c>@horzOverflow="clip"</c>, or for lines that run up or down the page <c>@vertOverflow</c>.
/// </param>
/// <param name="Vertical">Its top and bottom bind: the other attribute of the two.</param>
internal readonly record struct ShapeTextClip(IrRect Rect, bool Horizontal, bool Vertical);

/// <summary>What laying one body out produced.</summary>
/// <param name="Ops">
/// The ops of a level body in sheet points, in paint order: <c>text</c> ops and FS-06 §8's rule
/// <c>fillRect</c>s. None for a turned one.
/// </param>
/// <param name="Clip">§7.4's clip, or <see langword="null"/> where the body is not clipped.</param>
/// <param name="OutlinedRuns">How many text runs became a <c>fillPath</c> — W4208's <c>{count}</c>.</param>
/// <param name="Uncounted">
/// Lines that do not fit are drawn and cut, where Excel may have room for them or leave them out: the face they are
/// counted in stands in for one that may be narrower, or whose height nobody knows (§7.4).
/// </param>
/// <param name="InsideKorean">
/// A line ends between two syllables of Korean, where Excel may end it at a blank: it goes by the language the text
/// states, which is not read (§7.2, OPEN-53).
/// </param>
internal sealed record ShapeTextResult(
    IReadOnlyList<IrOp> Ops,
    ShapeTextClip? Clip,
    int OutlinedRuns,
    bool Uncounted,
    bool InsideKorean)
{
    /// <summary>The body where it is turned, in the place of the ops (§7.5), or <see langword="null"/>.</summary>
    internal TurnedText? Turned { get; init; }

    /// <summary>The letters that are drawn as outlines, beside or in place of the ops (§7.7), or <see langword="null"/>.</summary>
    internal LaidLetters? Letters { get; init; }

    /// <summary>Whether the body's warp could not be followed, and the text stands level.</summary>
    internal bool Unwarped { get; init; }

    /// <summary>
    /// The body as it is drawn, level or turned, or <see langword="null"/> where nothing of it is. A shape and a form control
    /// take it from here: who reads <see cref="Ops"/> alone finds none of a turned one.
    /// </summary>
    internal ShapeTextOp? Drawn => Ops.Count > 0 || Turned is not null ? new ShapeTextOp(Ops, Clip) { Turned = Turned } : null;
}

/// <summary>
/// FS-19 §7 for one shape's text body: the body rect, the lines, their pitch and placement, and the
/// route — upright <c>text</c> ops or §7.5's outlines — onto the sheet.
/// </summary>
/// <remarks>
/// <para>
/// <b>Everything is FS-03 §8.5's and FS-06's, asked over a different box.</b> §7.2 states the wrap as
/// "FS-03 §8.5 steps 1–3 over the inset width, through <c>Rendlio.Text</c>'s <c>LineBreaker</c> and
/// <c>TextShaper</c>", so the division is <see cref="CellLines"/> — the one greedy fill in this
/// assembly — over the body rect's width, the shaping is the conversion's own
/// <see cref="TextShaper"/>, the rules are its <see cref="TextDecorator"/>, a turned body's outlines
/// are <see cref="TurnedText"/>'s, over FS-06 §13's service, and the page scale is
/// <see cref="PageContent.Place(IrOp, double, double, double)"/>'s, applied at emission. Nothing in
/// this type derives a break class, a glyph position, an outline or a scale. <c>Rendlio.Text</c> is a
/// family-shared contract (FS-00 §14): only its public surface is used.
/// </para>
/// <para>
/// <b>Laid out once, in sheet points, whatever pages hold it.</b> The body is part of its frame's
/// plan, which <see cref="ShapeFramePainter"/> makes once per (sheet, frame); so every entry the
/// shaping writes — FS-06 §6.7's per-body W5004, §6.3's W5005, §8's two decoration ids — is written
/// once for the body, which is the unit FS-06 §6 calls a cell, and FS-06's
/// <see cref="CellOccasion.First"/> is the occasion it is shaped on. A body that is laid out a second time, because its
/// letters are drawn in one colour after all (§7.7), writes nothing again (<see cref="ShapeTextSite.Again"/>).
/// </para>
/// <para>
/// <b>Not thread-safe, and not shared</b>: one instance per conversion, over that conversion's
/// shaper, built beside FS-03 §12's layer 6 by <see cref="LayoutEngine"/>. Pure otherwise — no clock,
/// no culture, no randomness (FS-00 §3 R4).
/// </para>
/// </remarks>
internal sealed partial class ShapeTextLayout
{
    /// <summary>FS-00 §6's EMU per point.</summary>
    private const double EmuPerPoint = 12700.0;

    /// <summary>
    /// §7.1's <c>@lIns</c> and <c>@rIns</c> default: 91440 EMU, 7.2 pt — ECMA-376 Part 1 §21.1.2.1.1:
    /// "If this attribute is omitted, then a value of 91440 or 0.1 inches is implied."
    /// </summary>
    private const long DefaultSideInsetEmu = 91440;

    /// <summary>§7.1's <c>@tIns</c> and <c>@bIns</c> default: 45720 EMU, 3.6 pt (§21.1.2.1.1).</summary>
    private const long DefaultEndInsetEmu = 45720;

    /// <summary>
    /// How much a line may be higher than what is left of its box and still count as fitting: two lines that need
    /// 20.698 pt fit into 20.695 and not into 20.68 (§7.4, measured).
    /// </summary>
    private const double FitTolerancePt = 0.01;

    /// <summary>
    /// How much wider than the file's face one of FS-06 §3's table is taken to be at most. The widest measured is Segoe
    /// UI Semibold's italic, 5.9 % over English text (§7.4).
    /// </summary>
    private const double WidestStandIn = 1.1;

    /// <summary>The same for a face that FS-06 §1 falls back to. The widest measured stands for Perpetua's italic, 24 %.</summary>
    private const double WidestFallback = 1.25;

    private static readonly string Fallback = FontSubstitutionReason.Fallback.ToToken();

    private static readonly string MetricCompatible = FontSubstitutionReason.MetricSubstitute.ToToken();

    /// <summary>
    /// The colour a run that draws no ink is shaped in: alpha zero, so <see cref="Inked"/> can tell
    /// its ops — and its bullet's, which takes its colour — from every other run's.
    /// </summary>
    private const uint NoInk = 0x00000000u;

    private readonly TextShaper _shaper;
    private readonly CellFonts _fonts;
    private readonly TextDecorator _decorator;

    // How high a line of one point is in the fonts met so far.
    private readonly Dictionary<FontKey, LineHeight> _drawn = [];
    private readonly Dictionary<FontKey, LineHeight> _undrawn = [];

    // Of the body that is laid out now.
    private CellOccasion _occasion;

    /// <summary>Binds the layout to one conversion's text services.</summary>
    /// <param name="shaper">FS-06 §6's shaper — the conversion's own, so the body's glyphs reach §11.1's union.</param>
    /// <param name="fonts">The font seam: FS-06 §1's resolution, §5's metrics and §13's outlines, memoised.</param>
    /// <param name="decorator">FS-06 §8's decorator, over the run's report.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal ShapeTextLayout(TextShaper shaper, CellFonts fonts, TextDecorator decorator)
    {
        ArgumentNullException.ThrowIfNull(shaper);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(decorator);

        _shaper = shaper;
        _fonts = fonts;
        _decorator = decorator;
    }

    /// <summary>
    /// <see cref="TextShaper.Count"/>, for what the shaper does not see: a paragraph, a line and a run without a letter take
    /// their time as well (FS-12 §6).
    /// </summary>
    internal void Count(int letters) => _shaper.Count(letters);

    /// <summary>Lays one body out and puts it on the sheet.</summary>
    /// <param name="site">The body, its shape's box and transform, and where its entries go.</param>
    /// <returns>The body's ops, its clip, and what the report needs to know of the route it took.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="site"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// <b>One frame for the whole body.</b> The lines are laid out in the shape's local box, level, and
    /// then mapped as one block by <c>T(p) = Place(c) + R(net)·(p − c)</c> — <c>c</c> the body rect's
    /// centre and <c>net</c> §7.5's sum of the chain's turn, <c>a:bodyPr/@rot</c> and <c>@vert</c>.
    /// The body's centre therefore lands wherever the shape's own transform puts that point, flips
    /// included, while the glyphs take the turn alone and never the mirror — §7.5's "text is never
    /// mirrored by a flip". At <c>net = 0</c> the map is a translation, and a translation of a
    /// <c>text</c> op is a translation of its pen, so the body is drawn as <c>text</c> ops: "exactly
    /// as <c>PageContent</c> scales cell text", since the scale is applied at emission by the same
    /// method. At any other angle it is the outline route.
    /// </para>
    /// </remarks>
    internal ShapeTextResult Lay(ShapeTextSite site)
    {
        ArgumentNullException.ThrowIfNull(site);

        TextBody body = site.Body;
        BodyProperties properties = body.Properties;
        _occasion = site.Again ? CellOccasion.Repeat : CellOccasion.First;
        TextWarpKind warp = site.Letters is null ? TextWarpKind.None : TextWarps.KindOf(properties);
        if (warp != TextWarpKind.None && Warped(site, site.Letters!, warp) is { } warped)
        {
            return warped;
        }

        LetterLooks? looks = site.Letters is { } asked && (asked.Thrown != ThrownLetters.None || HasLooks(body)) ? new LetterLooks() : null;
        TextVertical vertical = ShapeTextRules.VerticalOf(properties);
        var style = new RunStyle(
            body.Typeface ?? _fonts.Normal.Key.Family,
            _fonts.Normal.Key.Family,
            site.FontColour,
            ShapeTextRules.FontScale(properties.Autofit),
            looks);

        (IrRect stated, ShapeTransform place) = WithoutNegativeSides(site.TextRect, site.Place);

        // An upright body is laid out in the box as it stands on the page, with its insets where they stand
        // there: a shape lying across has its sides exchanged (OPEN-42, measured).
        bool upright = properties.Upright == true;
        IrRect textRect = upright && TurnedBox.LiesAcross(site.Chain.Angle) ? TurnedBox.Exchanged(stated) : stated;
        IrRect bodyRect = BodyRect(textRect, properties);
        double centreX = bodyRect.X + (bodyRect.W / 2.0);
        double centreY = bodyRect.Y + (bodyRect.H / 2.0);

        long net = ShapeTextRules.NetAngle(properties, site.Chain);

        // OPEN-48: lines that @vert turns by a quarter run along the rect's height, so it is laid out with
        // its sides exchanged and the turn below stands the block up in it. The body's own @rot turns the
        // rect with the text, and out of the shape.
        bool across = ShapeTextRules.VerticalTurn(vertical) % TextOrientation.HalfTurn == TextOrientation.QuarterTurn;
        IrRect box = across ? TurnedBox.Exchanged(bodyRect) : bodyRect;

        // A text rectangle that has no length along its lines divides none, whatever @wrap says (§7.1, measured).
        bool wraps = properties.Wrap != TextWrap.None && (across ? textRect.H : textRect.W) > 0.0;
        bool uncounted = false;
        bool insideKorean = false;
        List<LetterLine>? band = looks is null ? null : [];
        List<IrOp> laid = vertical == TextVertical.WordArtVertical
            ? Stack(body, box, style, site.Location, band)
            : Lines(body, box, style, LineSpaceReduction(properties.Autofit), wraps, site.Location, out uncounted, out insideKorean, band);

        // Where the shape's transform takes the rect: about its own centre, or about the text rectangle's for
        // an upright body, whose insets the turn leaves where they are.
        (double dx, double dy) = upright
            ? Offset(place, textRect.X + (textRect.W / 2.0), textRect.Y + (textRect.H / 2.0))
            : Offset(place, centreX, centreY);

        var turn = new ShapeTransform(1.0, 0.0, 0.0, 1.0, dx, dy);
        if (net != 0)
        {
            turn = ShapeTransform.Compose(turn, ShapeTransform.Rotate(net, new IrRect(centreX, centreY, 0.0, 0.0)));
        }

        // Without a width and a height there is nothing to cut at, and Excel prints the whole text (§7.1, measured).
        bool cuts = ShapeTextRules.AsksForClip(properties)
            && ShapeTextRules.ClipsExactly(properties, site.Chain)
            && (textRect.W > 0.0 || textRect.H > 0.0);
        bool ends = cuts && properties.HorizontalOverflow == TextOverflow.Clip;
        bool lines = cuts && ShapeTextRules.LeavesLinesOut(properties);

        LaidLetters? letters = null;
        if (looks is not null)
        {
            letters = Flat(laid, band!, looks, textRect, (ends, lines), turn, site.Letters!, written: net == 0);
            laid = Coloured(laid, looks, unseen: net == 0, allUnseen: false);
        }

        TurnedText? turned = net == 0 ? null : new TurnedText(laid, turn, _fonts, _shaper.Checkpoint);

        ShapeTextClip? clip = null;
        if (cuts)
        {
            // The rect turns with the shape and with the body's own @rot, which turns it about the body's centre.
            IrRect cut = upright
                ? textRect with { X = textRect.X + dx, Y = textRect.Y + dy }
                : Landed(
                    textRect,
                    properties.Rotation is { } own and not 0
                        ? ShapeTransform.Compose(ShapeTransform.Rotate(own, new IrRect(centreX + dx, centreY + dy, 0.0, 0.0)), place)
                        : place);

            bool level = net % TextOrientation.HalfTurn == 0;
            clip = new ShapeTextClip(cut, level ? ends : lines, level ? lines : ends);
        }

        // A turned text is outlines in any case, and those of letters with a look count with the others.
        int outlined = turned is null ? 0 : turned.Runs + (letters?.Groups.Count(static group => !group.Written) ?? 0);
        return new ShapeTextResult(turned is null ? Translated(laid, dx, dy) : [], clip, outlined, uncounted, insideKorean)
        {
            Letters = letters,
            Turned = turned is { IsEmpty: false } ? turned : null,
            Unwarped = warp != TextWarpKind.None,
        };
    }

    /// <summary>
    /// A text rectangle whose sides are the wrong way round, as Excel takes it: without that side, at the corner it
    /// states first, and turned about its own middle, which the rectangle's stated middle carries along (§7.1, measured).
    /// </summary>
    private static (IrRect TextRect, ShapeTransform Place) WithoutNegativeSides(IrRect textRect, ShapeTransform place)
    {
        double dx = Math.Max(0.0, -textRect.W) / 2.0;
        double dy = Math.Max(0.0, -textRect.H) / 2.0;
        return dx == 0.0 && dy == 0.0
            ? (textRect, place)
            : (textRect with { W = Math.Max(0.0, textRect.W), H = Math.Max(0.0, textRect.H) },
                ShapeTransform.Compose(
                    new ShapeTransform(1.0, 0.0, 0.0, 1.0, dx, dy),
                    ShapeTransform.Compose(place, new ShapeTransform(1.0, 0.0, 0.0, 1.0, -dx, -dy))));
    }

    /// <summary>
    /// §7.1's body rect: the text rectangle inset by <c>a:bodyPr</c>'s four insets, each taking the
    /// standard's own default where the body states none.
    /// </summary>
    /// <remarks>
    /// Insets that outrun their box leave the body no width, or no height, halfway between the two edges they
    /// state (measured, §7.1), and so do those of a rectangle that has none itself. Every break-unit then takes a line
    /// of its own (FS-03 §8.5 step 2's single-unit rule), but in a rectangle without a width.
    /// </remarks>
    private static IrRect BodyRect(IrRect textRect, BodyProperties properties)
    {
        (double x, double width) = Inset(
            textRect.X, textRect.W, properties.LeftInset ?? DefaultSideInsetEmu, properties.RightInset ?? DefaultSideInsetEmu);
        (double y, double height) = Inset(
            textRect.Y, textRect.H, properties.TopInset ?? DefaultEndInsetEmu, properties.BottomInset ?? DefaultEndInsetEmu);
        return new IrRect(x, y, width, height);
    }

    /// <summary>One axis of the body rect.</summary>
    private static (double Start, double Length) Inset(double at, double length, long before, long after)
    {
        double start = at + (before / EmuPerPoint);
        double end = at + length - (after / EmuPerPoint);
        return end >= start ? (start, end - start) : ((start + end) / 2.0, 0.0);
    }

    /// <summary>§7.4's <c>a:normAutofit/@lnSpcReduction</c>, in thousandths of a percent.</summary>
    private static double LineSpaceReduction(TextAutofit? autofit) =>
        autofit is { Kind: TextAutofitKind.Normal, LineSpaceReduction: > 0 and int reduction } ? reduction : 0.0;

    /// <summary>
    /// Where the body rect's centre lands, less where it is — the translation a level body is drawn
    /// with, and the one a turned body is moved by after its turn.
    /// </summary>
    /// <remarks>
    /// A frame chain that turns and flips nothing is itself a translation, and its two offsets are
    /// taken as they are: <c>Place(c) − c</c> would put the rounding of two additions into every
    /// coordinate of an ordinary text box for no reason.
    /// </remarks>
    private static (double Dx, double Dy) Offset(ShapeTransform place, double centreX, double centreY)
    {
        if (place is { A: 1.0, B: 0.0, C: 0.0, D: 1.0 })
        {
            return (place.E, place.F);
        }

        (double x, double y) = place.Apply(centreX, centreY);
        return (x - centreX, y - centreY);
    }

    /// <summary>
    /// The text rectangle as a transform lands it on the sheet — exact, because §7.4's clip is only given
    /// where that transform turns it by a multiple of 90°.
    /// </summary>
    private static IrRect Landed(IrRect textRect, ShapeTransform place)
    {
        (double x1, double y1) = place.Apply(textRect.X, textRect.Y);
        (double x2, double y2) = place.Apply(textRect.X + textRect.W, textRect.Y + textRect.H);

        return new IrRect(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));
    }

    /// <summary>
    /// Whether an op puts ink on the page: everything but the <c>text</c> ops and rule rects of a run
    /// shaped at alpha zero — a run that states <c>a:noFill</c> (FS-19 OPEN-52), and a colour whose
    /// own alpha is zero, which puts down nothing either.
    /// </summary>
    /// <remarks>
    /// Dropped here rather than emitted transparent, so a turned body's outline route never flattens
    /// them and W4208 never counts them: a run that is not on the page was not "emitted as outlines".
    /// </remarks>
    private static bool Inked(IrOp op) => op switch
    {
        IrTextOp text => (text.Rgba & 0xFFu) != 0,
        IrFillRectOp rect => (rect.Rgba & 0xFFu) != 0,
        _ => true,
    };

    /// <summary>Every op moved by one offset — <see cref="ContentGeometry.Translate"/>, which moves a pen and a rect alike.</summary>
    private static List<IrOp> Translated(List<IrOp> ops, double dx, double dy)
    {
        List<IrOp> moved = new(ops.Count);
        foreach (IrOp op in ops)
        {
            moved.Add(ContentGeometry.Translate(op, dx, dy));
        }

        return moved;
    }

    /// <summary>
    /// §7.2 and §7.3 over every paragraph: the division into lines, the pitch, the alignment, the
    /// bullets and the anchoring, in the layout box's own frame.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="box">The layout box.</param>
    /// <param name="style">What a run that states nothing takes.</param>
    /// <param name="reduction">§7.4's <c>@lnSpcReduction</c>.</param>
    /// <param name="wraps">Whether a line is divided at the box's width.</param>
    /// <param name="location">Where the shaping's entries go.</param>
    /// <param name="uncounted"><see cref="ShapeTextResult.Uncounted"/>.</param>
    /// <param name="insideKorean"><see cref="ShapeTextResult.InsideKorean"/>.</param>
    /// <param name="letters">Where each line is added for those who draw its letters, or <see langword="null"/>.</param>
    private List<IrOp> Lines(
        TextBody body,
        IrRect box,
        RunStyle style,
        double reduction,
        bool wraps,
        ReportLocation location,
        out bool uncounted,
        out bool insideKorean,
        List<LetterLine>? letters)
    {
        BodyProperties properties = body.Properties;
        IReadOnlyList<ParagraphBullet?> bullets = ShapeTextRules.Bullets(body, Count);
        Func<IReadOnlyList<StyledRun>, double> measure = runs => _shaper.Measure(runs, location).AdvancePt;

        List<IReadOnlyList<StyledRun>> segments = [];
        List<IReadOnlyList<RunDecoration>> decorations = [];
        List<LaidLine> lines = [];
        List<LaidBullet> laidBullets = [];
        double y = 0.0;

        // How much the last line's own height reaches further below its baseline than its letters do.
        double slack = 0.0;

        // §7.4: what a clip leaves out is counted while the lines are placed, as long as the faces allow a count.
        // The spare is the room that lines take here and may not take in Excel, whose face may be narrower.
        bool leavesOut = ShapeTextRules.LeavesLinesOut(properties);
        bool countable = true;
        bool full = false;
        double spare = 0.0;
        uncounted = false;
        insideKorean = false;

        // Where the letters of the line that stays whatever happens end, and where the last band ends, its
        // paragraph's space after included.
        double reach = 0.0;
        double end = 0.0;

        // ECMA-376 §21.1.2.1.1: @spcFirstLastPara "should only effect the before paragraph spacing of
        // the first paragraph and the after paragraph spacing of the last paragraph", and "if this
        // attribute is omitted, then a value of 0, or false is implied" — so a body's edges carry
        // neither unless it asks.
        bool spacesEdges = properties.SpaceFirstLastParagraph == true;

        for (int at = 0; at < body.Paragraphs.Count; at++)
        {
            Count(letters: 0);
            TextParagraph paragraph = body.Paragraphs[at];
            ParagraphProperties? paragraphProperties = paragraph.Properties;
            double marginPt = (paragraphProperties?.MarginLeft ?? 0) / EmuPerPoint;
            double indentPt = (paragraphProperties?.Indent ?? 0) / EmuPerPoint;

            // §21.1.2.2.7's @marR: "the text body inset and the marR attributes are additive", and 0
            // where it is omitted — so a line ends that far inside the body's right edge.
            double marginRightPt = (paragraphProperties?.MarginRight ?? 0) / EmuPerPoint;
            TextAlignment alignment = paragraphProperties?.Alignment ?? TextAlignment.Left;

            // §7.2: "@marL / @indent" — every line starts at the margin, and the first one at the
            // margin plus the indent, which a hanging indent makes negative.
            double firstStartPt = marginPt + indentPt;
            StyledRun? bullet = null;
            if (bullets[at] is { Text: string glyph })
            {
                // §7.3: the bullet is drawn "with the paragraph's first run's font, at the
                // paragraph's @marL and @indent". Where the first line's text then starts is not
                // stated, and OPEN-46 is the row: it follows the bullet, and is never left of the
                // margin — the hanging indent's own purpose.
                bullet = style.Run(glyph, FirstTextProperties(paragraph), shifts: false);
                firstStartPt = Math.Max(marginPt, marginPt + indentPt + measure([bullet]));
            }

            // FS-03 §8.5 step 2 over the body: the line is filled from the margin to the right
            // margin, and the first line's own offset is what is already on it.
            // The line ends as a cell's does in Excel, which is measured for a shape too (§7.2): spaces at its
            // end weigh nothing, it is divided at a space or behind a hyphen, and a word longer than a whole
            // line is cut. Other than in a cell, it may also end between two Chinese or Japanese characters.
            LineFill? fill = wraps
                ? new LineFill(box.W - marginPt - marginRightPt, measure, Shape: true, Checkpoint: _shaper.Checkpoint)
                : null;
            var share = new LineShare(firstStartPt - marginPt);

            // A line is worked out when it is asked for, and a box that leaves lines out asks for none behind the
            // first that does not fit (§7.4): however long the text is, it costs what the box shows of it.
            List<HardSegment> hard = Hard(paragraph, style);
            AsAsked<PendingLine> Divided(LineFill? width) =>
                new(Pending(paragraph, hard, width, share, style, location));

            AsAsked<PendingLine> pending = Divided(fill);

            // The lines that Excel has at least, whose face may be narrower than the one drawn here.
            AsAsked<PendingLine>? least = null;
            AsAsked<PendingLine> Least() => least ??= fill is { } width && MayBeWider(hard, location) is > 1.0 and var wider
                ? Divided(width with { AvailablePt = width.AvailablePt * wider })
                : pending;

            // §7.2: "a:spcBef and a:spcAft add before and after the paragraph" — in points as
            // stated, or as a percentage of the line height of the line they sit beside —
            // except at the body's edges, which @spcFirstLastPara governs.
            if (at > 0 || spacesEdges)
            {
                y += Spacing(paragraphProperties?.SpaceBefore, pending.First.Height.NaturalPt);
            }

            double highest = 0.0;
            for (int number = 0; pending.Has(number); number++)
            {
                PendingLine line = pending[number];
                insideKorean |= line.InsideKorean;
                (double pitch, double ascent, double descent) = Band(line.Height, paragraphProperties?.LineSpacing, reduction);
                double below = Math.Max(0.0, pitch - ascent - descent);

                // §7.4: a line that does not fit whole into the body rect is left out, and every one after it. The
                // first one stays whatever the height, and the clip cuts it. In a face whose height nobody knows, or
                // where Excel may have fewer lines, nobody knows which line that is: they are drawn, and the clip cuts.
                countable = countable && line.Height.Known;

                // Under @spcFirstLastPara the whole band has to fit, and behind a paragraph its space after.
                double needed = !spacesEdges ? pitch - below
                    : pending.Has(number + 1) ? pitch
                    : pitch + Spacing(paragraphProperties?.SpaceAfter, line.Height.NaturalPt);
                if (leavesOut && lines.Count > 0 && y + needed > box.H + FitTolerancePt)
                {
                    full = countable && y - spare + needed > box.H + FitTolerancePt && Least().Has(number);
                    if (full)
                    {
                        break;
                    }

                    uncounted = true;
                }

                slack = below;
                reach = lines.Count == 0 ? y + pitch - below : reach;
                if (line.First && bullet is not null)
                {
                    laidBullets.Add(new LaidBullet(bullet, box.X + marginPt + indentPt, lines.Count));
                }

                (IReadOnlyList<StyledRun> runs, IReadOnlyList<RunDecoration> rules) = wraps
                    ? WithPlainLastSpaces(line.Runs, line.Decorations)
                    : (line.Runs, line.Decorations);
                segments.Add(runs);
                decorations.Add(rules);
                lines.Add(new LaidLine(
                    box.X + (line.First ? firstStartPt : marginPt),
                    box.X + box.W - marginRightPt,
                    y + ascent,
                    alignment,
                    y,
                    y + pitch,
                    line.Height,
                    line.OneLetter));

                y += pitch;
                end = y;
                highest = Math.Max(highest, pitch);
            }

            if (full)
            {
                break;
            }

            // Without a line that was divided there is as many in Excel, whatever its face.
            if (leavesOut && pending.Count > hard.Count)
            {
                spare += (pending.Count - Least().Count) * highest;
            }

            if (at < body.Paragraphs.Count - 1 || spacesEdges)
            {
                y += Spacing(paragraphProperties?.SpaceAfter, pending[pending.Count - 1].Height.NaturalPt);
                end = y;
            }
        }

        // §7.2's @anchor places the block — the paragraphs, their spacing and every line — in the
        // box's height. A block taller than the box overflows by default (§7.4), and the anchor's
        // arithmetic says where: under `b` its top is above the box, under `ctr` it overruns both. The
        // block ends with the letters of its last line: what a wide line spacing adds below them is not
        // counted (§7.6, measured).
        //
        // Where lines are left out, the band of the last one that stays counts whole, and its paragraph's space
        // after, as far as the box has room for them; under @spcFirstLastPara and an ellipsis they count in any case
        // (§7.4, measured). Lines that are cut because nobody can count them fill the box from its top: Excel, too,
        // keeps the first ones.
        double room = Math.Max(reach, Math.Min(box.H, end));
        double height = uncounted ? room
            : spacesEdges || (full && properties.VerticalOverflow == TextOverflow.Ellipsis) ? end
            : full ? room
            : y - slack;
        double blockTop = ContentGeometry.BlockTop(Vertical(properties.Anchor), box.Y, box.H, height);

        List<IReadOnlyList<StyledRun>> shapedSegments = [.. segments];
        foreach (LaidBullet laidBullet in laidBullets)
        {
            shapedSegments.Add([laidBullet.Run]);
        }

        // FS-06 §6 once for the body: §6.7's missing-glyph count, §6.3's W5005 and §10's CJK entry are
        // the body's and are written once, over exactly what is drawn — the bullets included.
        ShapedCell shaped = _shaper.ShapeCell(shapedSegments, location, _occasion);

        double[] starts = new double[lines.Count];
        double[] widths = new double[lines.Count];
        for (int at = 0; at < lines.Count; at++)
        {
            Count(letters: 0);

            // The spaces at the end of a line that was filled hang over: they move neither a centred line nor a
            // right one. A body that is not wrapped fills no line, and its spaces count (§7.2, measured).
            widths[at] = wraps && segments[at].Count > 0 && segments[at][^1].Text.EndsWith(' ')
                ? WithoutLastSpaces(segments[at]) is { Count: > 0 } words ? measure(words) : 0.0
                : shaped.Lines[at].AdvancePt;
            starts[at] = ContentGeometry.HorizontalStart(
                Edge(lines[at].Alignment),
                lines[at].LeftPt,
                lines[at].RightPt - lines[at].LeftPt,
                widths[at],
                indentPt: 0.0);
        }

        // §7.2: "@anchorCtr centres it horizontally on the block's own extent rather than on the
        // rect's" — the lines keep their alignment against one another, and the block they make is
        // what is centred.
        double shift = properties.AnchorCenter == true ? CentringShift(box, starts, widths) : 0.0;

        IReadOnlyList<IReadOnlyList<IrOp>>? painted = null;
        if (decorations.Any(static list => list.Any(static decoration => decoration.Draws)))
        {
            // FS-06 §8 once for the body, for the reason the shaping above is once: its two ids are
            // recorded per call. The bullets are not decorated — a run's @u and @strike are about
            // the run.
            List<DecoratedSegment> decorated = new(lines.Count);
            for (int at = 0; at < lines.Count; at++)
            {
                decorated.Add(new DecoratedSegment(shaped.Lines[at], decorations[at]));
            }

            painted = _decorator.DecorateCell(decorated, location, _occasion);
        }

        List<IrOp> ops = [];
        int nextBullet = 0;
        for (int at = 0; at < lines.Count; at++)
        {
            Count(letters: 0);
            double baseline = blockTop + lines[at].BaselinePt;
            int first = ops.Count;

            while (nextBullet < laidBullets.Count && laidBullets[nextBullet].Line == at)
            {
                foreach (IrTextOp op in shaped.Lines[lines.Count + nextBullet].Ops.Where(Inked))
                {
                    ops.Add(ContentGeometry.Translate(op, laidBullets[nextBullet].XPt + shift, baseline));
                }

                nextBullet++;
            }

            int firstLetter = ops.Count;
            IReadOnlyList<IrOp> lineOps = painted?[at] ?? shaped.Lines[at].Ops;
            foreach (IrOp op in lineOps.Where(Inked))
            {
                ops.Add(ContentGeometry.Translate(op, starts[at] + shift, baseline));
            }

            letters?.Add(new LetterLine(
                first,
                firstLetter,
                ops.Count,
                starts[at] + shift,
                widths[at],
                baseline,
                lines[at].Height.AbovePt,
                lines[at].Height.BelowPt,
                blockTop + lines[at].TopPt,
                blockTop + lines[at].BottomPt,
                lines[at].Alignment,
                lines[at].LeftPt - box.X,
                box.X + box.W - lines[at].RightPt,
                segments[at].Count == 0 || lines[at].OneLetter || IsBlank(segments[at][0].Text[0]) ? starts[at] + shift : null,
                segments[at].Count == 0 || lines[at].OneLetter || (!wraps && IsBlank(segments[at][^1].Text[^1])) ? starts[at] + shift + widths[at] : null,
                lines[at].OneLetter ? baseline - lines[at].Height.AbovePt : null,
                lines[at].OneLetter ? baseline + lines[at].Height.BelowPt : null));
        }

        return ops;
    }

    /// <summary>A paragraph's lines before the block is placed, each worked out when it is asked for.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="hard">Its pieces between two places where a line ends in any case.</param>
    /// <param name="fill">The width a line is filled to, or <see langword="null"/> where none is divided.</param>
    /// <param name="share">What is already on the first line.</param>
    /// <param name="style">What a run that states nothing takes.</param>
    /// <param name="location">Where the shaping's entries go.</param>
    private IEnumerable<PendingLine> Pending(
        TextParagraph paragraph,
        List<HardSegment> hard,
        LineFill? fill,
        LineShare share,
        RunStyle style,
        ReportLocation location)
    {
        for (int at = 0; at < hard.Count; at++)
        {
            HardSegment piece = hard[at];
            var divided = new AsAsked<(List<StyledRun> Runs, List<int> Sources)>(
                CellLines.OneByOne(piece.Runs, fill, at == 0 ? share : LineShare.None));
            for (int line = 0; divided.Has(line); line++)
            {
                Count(letters: 0);
                (List<StyledRun> runs, List<int> sources) = divided[line];
                yield return new PendingLine(
                    runs,
                    [.. sources.Select(source => piece.Decorations[source])],
                    runs.Count == 0
                        ? Undrawn(Empty(paragraph, piece, style), location)
                        : Height(runs, divided.Has(line + 1) ? null : End(paragraph, piece, runs[^1].SizePt, style), location),
                    First: at == 0 && line == 0,
                    InsideKorean: line > 0 && EndsInsideKorean(divided[line - 1].Runs, runs),
                    OneLetter: divided.Has(line + 1) && IsCutBehindOneLetter([runs, divided[line + 1].Runs], 0));
            }
        }
    }

    /// <summary>A line without the spaces it ends with; empty where it holds nothing else.</summary>
    private static List<StyledRun> WithoutLastSpaces(IReadOnlyList<StyledRun> line)
    {
        List<StyledRun> kept = [.. line];
        while (kept.Count > 0)
        {
            string text = kept[^1].Text.TrimEnd(' ');
            if (text.Length > 0)
            {
                kept[^1] = kept[^1] with { Text = text };
                break;
            }

            kept.RemoveAt(kept.Count - 1);
        }

        return kept;
    }

    /// <summary>
    /// A line whose last spaces carry neither an underline nor a strike, which Excel does not draw below spaces that
    /// hang over the end of a line (§7.2, measured). They stay in the text.
    /// </summary>
    private static (IReadOnlyList<StyledRun> Runs, IReadOnlyList<RunDecoration> Decorations) WithPlainLastSpaces(
        List<StyledRun> runs,
        IReadOnlyList<RunDecoration> decorations)
    {
        List<StyledRun> plainRuns = [.. runs];
        List<RunDecoration> plain = [.. decorations];
        for (int at = runs.Count - 1; at >= 0; at--)
        {
            string text = runs[at].Text;
            int letters = text.TrimEnd(' ').Length;
            if (letters < text.Length && decorations[at].Draws)
            {
                plain[at] = RunDecoration.None;
                if (letters > 0)
                {
                    plainRuns[at] = runs[at] with { Text = text[letters..] };
                    plainRuns.Insert(at, runs[at] with { Text = text[..letters] });
                    plain.Insert(at, decorations[at]);
                }
            }

            if (letters > 0)
            {
                break;
            }
        }

        return (plainRuns, plain);
    }

    /// <summary>
    /// How far <c>@anchorCtr</c> moves every line: the block's own horizontal extent, centred in the
    /// box.
    /// </summary>
    private static double CentringShift(IrRect box, double[] starts, double[] widths)
    {
        double left = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        for (int at = 0; at < starts.Length; at++)
        {
            left = Math.Min(left, starts[at]);
            right = Math.Max(right, starts[at] + widths[at]);
        }

        return double.IsInfinity(left) ? 0.0 : box.X + ((box.W - (right - left)) / 2.0) - left;
    }

    /// <summary>
    /// §7.5's <c>wordArtVert</c>: FS-06 §9's upright stack of the body's characters, placed in the
    /// body rect.
    /// </summary>
    /// <remarks>
    /// <b>One stack for the body — OPEN-47.</b> FS-06 §9 is written over text at one size in one font,
    /// so the stack is the body's characters in its first run's face, and a body whose runs state
    /// others is the rich-text case §9 states no baseline for — FS-03 §8.6's own reading for a stacked
    /// cell, which this mirrors and reports (<see cref="ShapeTextRule.Stacked"/>). A paragraph
    /// boundary and an <c>a:br</c> add no cluster, as FS-06 §6.1's dropped LF adds none to a stacked
    /// cell. The stack is a block like a line's and is anchored as one: <c>@anchor</c> for its top,
    /// the first paragraph's <c>@algn</c> for its left, <c>@anchorCtr</c> centring it.
    /// </remarks>
    private List<IrOp> Stack(TextBody body, IrRect box, RunStyle style, ReportLocation location, List<LetterLine>? letters)
    {
        BodyProperties properties = body.Properties;
        TextParagraph? opening = body.Paragraphs.FirstOrDefault(static paragraph => paragraph.Runs.Any(ShapeTextRules.HasCharacters));
        TextRunProperties? first = opening is null ? null : FirstTextProperties(opening);

        string text = string.Concat(
            body.Paragraphs
                .SelectMany(static paragraph => paragraph.Runs)
                .Select(static run => ShapeTextRules.Characters(run) ?? string.Empty));

        StyledRun run = style.Run(text, first, shifts: false);
        ShapedVerticalText stack = _shaper.ShapeVertical(
            run.Text,
            run.Font,
            run.SizePt,
            run.Rgba,
            new VerticalStackOrigin(0.0, 0.0),
            location,
            _occasion);

        RunDecoration decoration = style.Decoration(first);
        IReadOnlyList<IrOp> ops = decoration.Draws
            ? _decorator.DecorateStack(stack, decoration, location, _occasion)
            : stack.Ops;

        double height = stack.Clusters.Count * stack.PitchPt;
        double width = stack.Clusters.Count == 0 ? 0.0 : stack.Clusters.Max(static cluster => cluster.AdvancePt);

        double top = ContentGeometry.BlockTop(Vertical(properties.Anchor), box.Y, box.H, height);
        double left = properties.AnchorCenter == true
            ? box.X + ((box.W - width) / 2.0)
            : ContentGeometry.HorizontalStart(
                Edge(opening?.Properties?.Alignment ?? TextAlignment.Left),
                box.X,
                box.W,
                width,
                indentPt: 0.0);

        // The stack was shaped about the axis x = 0 with its top at y = 0 (FS-06 §9's two inputs),
        // so placing it is one translation to where the block landed.
        List<IrOp> placed = new(ops.Count);
        foreach (IrOp op in ops.Where(Inked))
        {
            placed.Add(ContentGeometry.Translate(op, left + (width / 2.0), top));
        }

        letters?.Add(new LetterLine(
            0, 0, placed.Count, left, width, top + height, height, 0.0, top, top + height, TextAlignment.Left, 0.0, 0.0, OpensPt: null, ClosesPt: null));
        return placed;
    }

    /// <summary>
    /// A paragraph's runs divided where a line ends however much room is left on it, at an <c>a:br</c> and at a line feed
    /// inside an <c>a:t</c>, each piece with the look of what ends it.
    /// </summary>
    /// <remarks>
    /// Divided here and not by <see cref="CellLines"/>, which drops what divides: the one has an <c>a:rPr</c> of its own and
    /// the other is a character of its run, and both say how high a line is (FS-19 §7.6).
    /// </remarks>
    private List<HardSegment> Hard(TextParagraph paragraph, RunStyle style)
    {
        List<HardSegment> segments = [];
        var current = new HardSegment();

        foreach (TextRun run in paragraph.Runs)
        {
            Count(letters: 0);
            LineFont look = style.FontOf(run.RunProperties);
            if (run is TextRun.Break)
            {
                current.Break = look;
                segments.Add(current);
                current = new HardSegment { BreakBefore = look };
                continue;
            }

            string text = ShapeTextRules.Characters(run) ?? string.Empty;
            if (text.Length == 0)
            {
                // A field without a text has a place in the line all the same. A run without one has none.
                current.Rest = run is TextRun.Field ? look : current.Rest;
                continue;
            }

            string[] pieces = text.Split('\n');
            for (int at = 0; at < pieces.Length; at++)
            {
                if (at > 0)
                {
                    Count(letters: 0);
                    current.LineFeed = look;
                    segments.Add(current);
                    current = new HardSegment { Rest = look };
                }

                if (pieces[at].Length > 0)
                {
                    current.Runs.Add(style.Run(pieces[at], run.RunProperties, shifts: true));
                    current.Decorations.Add(style.Decoration(run.RunProperties));
                }
            }
        }

        segments.Add(current);
        return segments;
    }

    /// <summary>The properties of a paragraph's first run that draws text, or <see langword="null"/>.</summary>
    private static TextRunProperties? FirstTextProperties(TextParagraph paragraph) =>
        paragraph.Runs.FirstOrDefault(ShapeTextRules.HasCharacters)?.RunProperties;

    /// <summary>
    /// How high a line of text is at 100 % (§7.6, measured): what its runs reach furthest above the baseline, each in its
    /// own font and at its own size, and what they reach furthest below it, which may be another run's.
    /// </summary>
    /// <param name="runs">The line's runs, blanks among them; at least one.</param>
    /// <param name="end">
    /// What ends the line (<see cref="End"/>), which counts as well, or <see langword="null"/>.
    /// </param>
    /// <param name="location">Where the shaping's entries go.</param>
    private LineHeight Height(List<StyledRun> runs, LineFont? end, ReportLocation location)
    {
        var height = new LineHeight(0.0, 0.0, Known: true);
        foreach (StyledRun run in runs)
        {
            if (!_drawn.TryGetValue(run.Font, out LineHeight ofOnePoint))
            {
                ofOnePoint = OfOnePoint(ShapeLines.Of(_fonts.Resolve(run.Font, location), out bool known), known);
                _drawn.Add(run.Font, ofOnePoint);
            }

            height = height.With(ofOnePoint.At(run.SizePt));
        }

        return end is null ? height : height.With(Undrawn(end.Value, location));
    }

    /// <summary>
    /// The height a font takes that draws nothing: the one of the text that is drawn in it, whose file and the tables may
    /// differ, and else the tables'. A font they have is not resolved, so no report names it.
    /// </summary>
    private LineHeight Undrawn(LineFont font, ReportLocation location)
    {
        if (!_drawn.TryGetValue(font.Key, out LineHeight ofOnePoint) && !_undrawn.TryGetValue(font.Key, out ofOnePoint))
        {
            ofOnePoint = ShapeLines.TryGet(font.Key, out ShapeLineMetrics? line)
                ? OfOnePoint(line!, known: true)
                : OfOnePoint(ShapeLines.Of(_fonts.Resolve(font.Key, location), out bool known), known);
            _undrawn.Add(font.Key, ofOnePoint);
        }

        return ofOnePoint.At(font.SizePt);
    }

    private static LineHeight OfOnePoint(ShapeLineMetrics line, bool known) => new(line.Above, line.Below, known);

    /// <summary>
    /// What ends the last line of a piece of a paragraph, or <see langword="null"/> where the file states no end. A line feed
    /// is a character of its run and has the run's size. A break and the end of the paragraph have the size of the text
    /// before them, whatever they state.
    /// </summary>
    private static LineFont? End(TextParagraph paragraph, HardSegment segment, double? before, RunStyle style)
    {
        if (segment.LineFeed is not null)
        {
            return segment.LineFeed;
        }

        LineFont? end = segment.Break ?? (paragraph.EndProperties is { } stated ? style.FontOf(stated) : null);
        return end is { } font && before is { } size ? font with { SizePt = size } : end;
    }

    /// <summary>The font and the size of a line that holds no text (FS-19 <b>OPEN-50</b>).</summary>
    /// <remarks>
    /// Those of what ends it. Behind a line feed the line is the rest of a run and as large as that run. Where the file
    /// states no end, the last line of a paragraph has the look of that rest or of the <c>a:br</c> before it.
    /// </remarks>
    private static LineFont Empty(TextParagraph paragraph, HardSegment segment, RunStyle style) =>
        End(paragraph, segment, segment.Rest?.SizePt, style) ?? segment.Rest ?? segment.BreakBefore ?? style.FontOf(null);

    /// <summary>
    /// One line's band (FS-19 §7.6): how far the next line is below it, where its baseline lies in it, and
    /// how far its letters reach below the baseline.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Measured</b> on seven faces at thirty spacings, at 60 % to 200 % and at 8 to 60 pt, and on Segoe UI.
    /// The font's line gap lies above its letters. A spacing at or below the font's own height takes all it saves
    /// from above the baseline, but no more than leaves the baseline three quarters down the band; one above it
    /// puts the baseline there.
    /// </para>
    /// <para>
    /// A face whose letters reach further below the baseline than a quarter of its height, Courier New and Segoe
    /// Script among them, has its baseline higher than three quarters by what they reach further. A spacing
    /// a little above such a face's own height widens the band above the baseline, until that is three quarters down.
    /// </para>
    /// </remarks>
    private static (double Pitch, double Ascent, double Descent) Band(LineHeight height, TextSpacing? spacing, double reduction)
    {
        double natural = height.NaturalPt;
        double descent = height.BelowPt;

        double pitch = Pitch(spacing, reduction, natural);

        double letters = pitch - descent;
        double quarters = 0.75 * pitch;
        double deep = Math.Max(0.0, descent - (0.25 * natural));
        double ascent = pitch > natural
            ? letters <= quarters ? letters : quarters - deep
            : Math.Max(letters, quarters - deep);
        return (pitch, ascent, descent);
    }

    /// <summary>What <c>a:lnSpc</c> makes of the height a line has by itself, less what an autofit takes from it.</summary>
    private static double Pitch(TextSpacing? spacing, double reduction, double natural) => spacing is { Unit: TextSpacingUnit.Points } points
        ? Math.Max(0.0, points.Value / ShapeTextRules.HundredthsPerPoint)
        : Math.Max(0.0, ((spacing?.Value ?? ShapeTextRules.PercentScale) - reduction) / ShapeTextRules.PercentScale) * natural;

    /// <summary>
    /// <c>a:spcBef</c> or <c>a:spcAft</c> in points: <c>a:spcPts</c> as stated, or <c>a:spcPct</c> of
    /// the height the adjacent line has at 100 %, whatever its own spacing (§7.6, measured).
    /// </summary>
    private static double Spacing(TextSpacing? spacing, double lineHeightPt) => spacing switch
    {
        { Unit: TextSpacingUnit.Points } points => Math.Max(0.0, points.Value / ShapeTextRules.HundredthsPerPoint),
        { Unit: TextSpacingUnit.Percent } percent => Math.Max(0.0, percent.Value / ShapeTextRules.PercentScale) * lineHeightPt,
        _ => 0.0,
    };

    /// <summary>Whether a line ends, and the next one begins, with a syllable of Korean (U+AC00 to U+D7A3).</summary>
    private static bool EndsInsideKorean(List<StyledRun> line, List<StyledRun> next)
    {
        static bool Syllable(char character) => character is >= (char)0xAC00 and <= (char)0xD7A3;

        return line is [.., { Text: [.., var last] }] && next is [{ Text: [var first, ..] }, ..]
            && Syllable(last) && Syllable(first);
    }

    /// <summary>The same for a paragraph: as many times as the widest of its faces.</summary>
    private double MayBeWider(List<HardSegment> hard, ReportLocation location) => hard
        .SelectMany(static piece => piece.Runs)
        .Select(run => MayBeWider(_fonts.Resolve(run.Font, location)))
        .DefaultIfEmpty(1.0)
        .Max();

    /// <summary>
    /// How many times as wide as in Excel a text may be here at most, and so divided into more lines: 1 in the file's own
    /// face and in one of the same widths, more in a stand-in of other widths, Aptos Narrow's and Segoe UI Semibold's
    /// among them, in one of another weight or slope than asked for, and most in a fallback.
    /// </summary>
    private static double MayBeWider(ResolvedFont face) => face.SubstitutionReason switch
    {
        null => 1.0,
        { } reason when reason == Fallback => WidestFallback,
        { } reason when reason != MetricCompatible || face.UsedBold != face.Requested.Bold || face.UsedItalic != face.Requested.Italic => WidestStandIn,
        _ => 1.0,
    };

    /// <summary>§7.2's <c>@anchor</c> on FS-03 §8.3's three placements, <c>t</c> where absent.</summary>
    private static VerticalAlignment Vertical(TextAnchor? anchor) => anchor switch
    {
        TextAnchor.Center => VerticalAlignment.Center,
        TextAnchor.Bottom => VerticalAlignment.Bottom,
        _ => VerticalAlignment.Top,
    };

    /// <summary>
    /// §7.2's <c>@algn</c> on FS-03 §8.2's three edges — <c>just</c> and <c>dist</c> drawn left, as
    /// §7.2 states and <see cref="ShapeTextRule.Justified"/> reports.
    /// </summary>
    private static ContentEdge Edge(TextAlignment alignment) => alignment switch
    {
        TextAlignment.Center => ContentEdge.Center,
        TextAlignment.Right => ContentEdge.Right,
        _ => ContentEdge.Left,
    };

    /// <summary>A font that draws nothing, and the size its height is taken at.</summary>
    private readonly record struct LineFont(FontKey Key, double SizePt);

    /// <summary>How high a line is at 100 %: above its baseline and below it, and whether every font on it is one whose height is known.</summary>
    private readonly record struct LineHeight(double AbovePt, double BelowPt, bool Known)
    {
        internal double NaturalPt => AbovePt + BelowPt;

        internal LineHeight At(double sizePt) => this with { AbovePt = AbovePt * sizePt, BelowPt = BelowPt * sizePt };

        internal LineHeight With(LineHeight other) =>
            new(Math.Max(AbovePt, other.AbovePt), Math.Max(BelowPt, other.BelowPt), Known && other.Known);
    }

    /// <summary>
    /// One line before the block is placed: its runs, their rules, its height, whether it opens its paragraph, whether the
    /// one before it ends between two syllables of Korean, and whether <see cref="IsCutBehindOneLetter"/> says so of it.
    /// </summary>
    private sealed record PendingLine(
        List<StyledRun> Runs,
        IReadOnlyList<RunDecoration> Decorations,
        LineHeight Height,
        bool First,
        bool InsideKorean,
        bool OneLetter);

    /// <summary>A sequence that is worked out as far as it is asked for, and no part of it twice.</summary>
    private sealed class AsAsked<T>(IEnumerable<T> source)
    {
        private readonly List<T> _known = [];
        private readonly IEnumerator<T> _rest = source.GetEnumerator();

        /// <summary>How many there are; all of them are worked out.</summary>
        internal int Count
        {
            get
            {
                while (Has(_known.Count))
                {
                }

                return _known.Count;
            }
        }

        /// <summary>The first one; there is one.</summary>
        internal T First => Has(0) ? _known[0] : throw new InvalidOperationException("The sequence is empty.");

        /// <summary>One that <see cref="Has"/> has said yes to.</summary>
        internal T this[int at] => _known[at];

        /// <summary>Whether there are more than so many.</summary>
        internal bool Has(int at)
        {
            while (_known.Count <= at && _rest.MoveNext())
            {
                _known.Add(_rest.Current);
            }

            return at < _known.Count;
        }
    }

    /// <summary>
    /// One line placed in the block: its own left and right edges, its baseline below the block top, its alignment, the band
    /// it has of the block, its height at 100 %, and whether <see cref="IsCutBehindOneLetter"/> says so of it.
    /// </summary>
    private sealed record LaidLine(
        double LeftPt,
        double RightPt,
        double BaselinePt,
        TextAlignment Alignment,
        double TopPt,
        double BottomPt,
        LineHeight Height,
        bool OneLetter);

    /// <summary>One paragraph's bullet: the run, its pen, and the line whose baseline it shares.</summary>
    private sealed record LaidBullet(StyledRun Run, double XPt, int Line);

    /// <summary>The runs between two places where a line ends however much room is left on it, and what stands there.</summary>
    private sealed class HardSegment
    {
        internal List<StyledRun> Runs { get; } = [];

        internal List<RunDecoration> Decorations { get; } = [];

        /// <summary>The <c>a:br</c> that ends the piece, or <see langword="null"/>.</summary>
        internal LineFont? Break { get; set; }

        /// <summary>The run whose line feed ends the piece, or <see langword="null"/>.</summary>
        internal LineFont? LineFeed { get; set; }

        /// <summary>The <c>a:br</c> before the piece, or <see langword="null"/>.</summary>
        internal LineFont? BreakBefore { get; init; }

        /// <summary>
        /// What the piece holds that is no letter: the rest of the run whose line feed stands before it, or a field without a
        /// text; or <see langword="null"/>.
        /// </summary>
        internal LineFont? Rest { get; set; }
    }

    /// <summary>
    /// §7.3's run properties as FS-06 shapes them: the face, the size, the colour and the shift.
    /// </summary>
    /// <param name="Family">The face of a run that names none: the theme's (FS-19 §7.3).</param>
    /// <param name="NormalFamily">The workbook's <c>Normal</c> font family — OPEN-41's face for a run that names a slot without a latin face.</param>
    /// <param name="FontColour">The frame's <c>a:fontRef</c> colour, §7.3's second rung.</param>
    /// <param name="FontScale">§7.4's <c>@fontScale</c>, as a factor.</param>
    /// <param name="Looks">Where the looks of the runs are kept, or null where every run is a text in one colour.</param>
    private readonly record struct RunStyle(
        string Family, string NormalFamily, ShapeColor? FontColour, double FontScale, LetterLooks? Looks)
    {
        /// <summary>
        /// §7.3's face: <c>a:latin/@typeface</c> — <c>+mn-lt</c>/<c>+mj-lt</c> already resolved by
        /// the reader — then <c>b</c>/<c>i</c>.
        /// </summary>
        /// <remarks>
        /// <b>A run that names no face takes the workbook's <c>Normal</c> family — FS-19 OPEN-41.</b>
        /// So does one naming a scheme slot the reader keeps raw (<c>+mn-ea</c>, <c>+mj-ea</c>,
        /// <c>+mn-cs</c>, <c>+mj-cs</c>, which name no family) and one asking for a theme face the
        /// theme does not declare. The <c>Normal</c> family is the default font FS-01 §6.1 names
        /// for the workbook and the one every other text layer of this assembly falls back to, and
        /// FS-06 §1's resolution of it reports itself.
        /// </remarks>
        internal FontKey Key(TextRunProperties? properties) => new(
            properties?.Typeface is not { } face || string.IsNullOrWhiteSpace(face)
                ? Family
                : IsSchemeSlot(face) ? NormalFamily : face,
            properties?.Bold ?? false,
            properties?.Italic ?? false);

        /// <summary>
        /// §7.3's size: <c>@sz</c> in hundredths, absent 1100 (OPEN-14) — <see cref="ShapeTextRules.SizePt"/> —
        /// times <c>@fontScale</c>.
        /// </summary>
        internal double SizePt(TextRunProperties? properties) => FontScale == 1.0
            ? ShapeTextRules.SizePt(properties)
            : Math.Max(1.0, Math.Round(ShapeTextRules.SizePt(properties) * FontScale, MidpointRounding.AwayFromZero));

        /// <summary>One run for FS-06 §6.</summary>
        /// <param name="text">Its characters.</param>
        /// <param name="properties">Its <c>a:rPr</c>.</param>
        /// <param name="shifts">
        /// Whether <c>@baseline</c> applies — FS-06 §7's super/subscript (§7.3). A bullet does not
        /// take its first run's shift.
        /// </param>
        /// <remarks>
        /// A run that draws no ink (<see cref="ShapeTextRules.DrawsNoInk"/>, OPEN-52) is shaped all the
        /// same — it takes its place in the line — at an alpha of zero, and <see cref="Inked"/> leaves
        /// its ops off the page.
        /// </remarks>
        internal StyledRun Run(string text, TextRunProperties? properties, bool shifts) => new(
            text,
            Key(properties),
            SizePt(properties),
            Draws(properties) ? Ink(properties) : NoInk,
            shifts ? Shift(properties?.Baseline) : VertAlignKind.Baseline)
        {
            Kerned = ShapeTextRules.Kerned(properties, SizePt(properties)),
            Raise = shifts && properties?.Baseline is { } baseline and not 0 ? baseline / 100_000.0 : null,
        };

        /// <summary>The font of a line that holds no text, from the run property element that ends it.</summary>
        internal LineFont FontOf(TextRunProperties? properties) => new(Key(properties), SizePt(properties));

        /// <summary>
        /// FS-06 §8's two members for one run (§7.3; OPEN-45's arm for the other styles) — none for a
        /// run that draws no ink, whose rules would be no ink either.
        /// </summary>
        internal RunDecoration Decoration(TextRunProperties? properties) =>
            Draws(properties)
                ? new RunDecoration(
                    ShapeTextRules.Underline(properties?.Underline, out _),
                    ShapeTextRules.Strike(properties?.Strike, out _))
                : RunDecoration.None;

        /// <summary>Whether a run is seen: it has a fill, or a line around its letters where those are drawn.</summary>
        private bool Draws(TextRunProperties? properties) =>
            !ShapeTextRules.DrawsNoInk(properties) || (Looks is not null && properties!.HasOutline);

        /// <summary>The colour a run is shaped in: its own, or the one that stands for its look.</summary>
        private uint Ink(TextRunProperties? properties)
        {
            var look = LetterLook.Of(properties, FontColour);
            return Looks is null ? look.Rgba : Looks.Tag(look);
        }

        /// <summary>§7.3's <c>@baseline</c> on FS-06 §7: raised, lowered, or neither.</summary>
        private static VertAlignKind Shift(int? baseline) => baseline switch
        {
            > 0 => VertAlignKind.Superscript,
            < 0 => VertAlignKind.Subscript,
            _ => VertAlignKind.Baseline,
        };

        /// <summary>One of the four scheme slots the reader keeps as written because they name no family.</summary>
        private static bool IsSchemeSlot(string face) =>
            face.StartsWith("+mn-", StringComparison.Ordinal) || face.StartsWith("+mj-", StringComparison.Ordinal);
    }
}
