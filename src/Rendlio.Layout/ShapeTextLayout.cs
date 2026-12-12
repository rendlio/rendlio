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
    ReportLocation Location);

/// <summary>§7.4's clip, in sheet points, and which of the body's two axes it binds.</summary>
/// <param name="Rect">The body rect as it lands on the sheet.</param>
/// <param name="Horizontal"><c>@horzOverflow="clip"</c>: the rect's left and right edges bind.</param>
/// <param name="Vertical"><c>@vertOverflow</c> <c>clip</c> or <c>ellipsis</c>: its top and bottom bind.</param>
internal readonly record struct ShapeTextClip(IrRect Rect, bool Horizontal, bool Vertical);

/// <summary>What laying one body out produced.</summary>
/// <param name="Ops">
/// The body's ops in sheet points, in paint order: <c>text</c> ops and FS-06 §8's rule
/// <c>fillRect</c>s for a level body, and §7.5's <c>fillPath</c> outlines for a turned one.
/// </param>
/// <param name="Clip">§7.4's clip, or <see langword="null"/> where the body is not clipped.</param>
/// <param name="OutlinedRuns">How many text runs became a <c>fillPath</c> — W4208's <c>{count}</c>.</param>
/// <param name="FaceWithoutOutlines">
/// The family of a face the turned body could not be flattened from (§7.5, FS-06 OPEN-17), or
/// <see langword="null"/>; when set, the body was drawn upright instead.
/// </param>
internal sealed record ShapeTextResult(
    IReadOnlyList<IrOp> Ops,
    ShapeTextClip? Clip,
    int OutlinedRuns,
    string? FaceWithoutOutlines);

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
/// are <see cref="RotatedRuns"/>' walk over FS-06 §13's service, and the page scale is
/// <see cref="PageContent.Place(IrOp, double, double, double)"/>'s, applied at emission. Nothing in
/// this type derives a break class, a glyph position, an outline or a scale. <c>Rendlio.Text</c> is a
/// family-shared contract (FS-00 §14): only its public surface is used.
/// </para>
/// <para>
/// <b>Laid out once, in sheet points, whatever pages hold it.</b> The body is part of its frame's
/// plan, which <see cref="ShapeFramePainter"/> makes once per (sheet, frame); so every entry the
/// shaping writes — FS-06 §6.7's per-body W5004, §6.3's W5005, §8's two decoration ids — is written
/// once for the body, which is the unit FS-06 §6 calls a cell, and FS-06's
/// <see cref="CellOccasion.First"/> is the only occasion a body is ever shaped on.
/// </para>
/// <para>
/// <b>Not thread-safe, and not shared</b>: one instance per conversion, over that conversion's
/// shaper, built beside FS-03 §12's layer 6 by <see cref="LayoutEngine"/>. Pure otherwise — no clock,
/// no culture, no randomness (FS-00 §3 R4).
/// </para>
/// </remarks>
internal sealed class ShapeTextLayout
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
    /// The colour a run that draws no ink is shaped in: alpha zero, so <see cref="Inked"/> can tell
    /// its ops — and its bullet's, which takes its colour — from every other run's.
    /// </summary>
    private const uint NoInk = 0x00000000u;

    private readonly TextShaper _shaper;
    private readonly CellFonts _fonts;
    private readonly TextDecorator _decorator;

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
    /// <para>
    /// <b>An OTTO face is found before anything is shaped.</b> §7.5's disposition — drawn upright,
    /// <c>unsupported</c> naming the face — is per body, so the faces a turned body would be drawn in
    /// are resolved first and the body is laid out level when one of them has no outline. Resolving a
    /// face here writes nothing the shaping would not write a moment later: FS-06 §1 memoises a
    /// resolution and records it once. Only a run's own face can be CFF-flavoured — every face
    /// FS-06 §6.4's chain falls back to is a bundled TrueType one — so the check is complete, and the
    /// flattening's own <see langword="null"/> is still honoured below for the case it cannot see.
    /// </para>
    /// </remarks>
    internal ShapeTextResult Lay(ShapeTextSite site)
    {
        ArgumentNullException.ThrowIfNull(site);

        TextBody body = site.Body;
        BodyProperties properties = body.Properties;
        TextVertical vertical = ShapeTextRules.VerticalOf(properties);
        var style = new RunStyle(_fonts.Normal.Key.Family, site.FontColour, ShapeTextRules.FontScale(properties.Autofit));

        IrRect bodyRect = BodyRect(site.TextRect, properties);
        double centreX = bodyRect.X + (bodyRect.W / 2.0);
        double centreY = bodyRect.Y + (bodyRect.H / 2.0);

        long net = ShapeTextRules.NetAngle(properties, site.Chain);
        bool exactClip = ShapeTextRules.ClipsExactly(net, site.Chain);

        string? withoutOutlines = null;
        if (net != 0 && FaceWithoutOutlines(body, style, site.Location) is string face)
        {
            // §7.5: "Such a body is drawn upright" — laid out as a level body, which is what
            // upright means for every @vert as much as for a turned shape.
            withoutOutlines = face;
            net = 0;
        }

        // OPEN-48: the body is laid out in its rect as the text's own frame sees it — the sides
        // exchanged where the two are a quarter turn apart — and the turn below stands the block up
        // in the rect.
        IrRect box = ShapeTextRules.TurnsLayoutBox(net, site.Chain)
            ? new IrRect(centreX - (bodyRect.H / 2.0), centreY - (bodyRect.W / 2.0), bodyRect.H, bodyRect.W)
            : bodyRect;

        List<IrOp> laid = vertical == TextVertical.WordArtVertical
            ? Stack(body, box, style, site.Location)
            : Lines(body, box, style, LineSpaceReduction(properties.Autofit), site.Location);

        (double dx, double dy) = Offset(site.Place, centreX, centreY);

        IReadOnlyList<IrOp> ops;
        int outlined = 0;
        if (net == 0)
        {
            ops = Translated(laid, dx, dy);
        }
        else
        {
            var turn = ShapeTransform.Compose(
                new ShapeTransform(1.0, 0.0, 0.0, 1.0, dx, dy),
                ShapeTransform.Rotate(net, new IrRect(centreX, centreY, 0.0, 0.0)));

            if (RotatedRuns.Flatten(laid, new ShapeTextFrame(turn), _fonts) is RotatedContent turned)
            {
                ops = turned.Ops;
                outlined = turned.Runs;
            }
            else
            {
                // The check above saw every face the runs asked for; a face reached any other way has
                // no outline either, and takes the same disposition — the whole body upright.
                withoutOutlines = FirstFaceWithoutOutlines(laid);
                ops = Translated(laid, dx, dy);
            }
        }

        ShapeTextClip? clip = exactClip && ShapeTextRules.AsksForClip(properties)
            ? new ShapeTextClip(
                Landed(bodyRect, site.Place),
                properties.HorizontalOverflow == TextOverflow.Clip,
                properties.VerticalOverflow is TextOverflow.Clip or TextOverflow.Ellipsis)
            : null;

        return new ShapeTextResult(ops, clip, outlined, withoutOutlines);
    }

    /// <summary>
    /// §7.1's body rect: the text rectangle inset by <c>a:bodyPr</c>'s four insets, each taking the
    /// standard's own default where the body states none.
    /// </summary>
    /// <remarks>
    /// The arithmetic is kept as stated even where the insets meet or cross: a body whose insets
    /// outrun its box has a negative width, every break-unit then takes a line of its own (FS-03 §8.5
    /// step 2's single-unit rule), and the clip below is given no area at all rather than an inverted
    /// one.
    /// </remarks>
    private static IrRect BodyRect(IrRect textRect, BodyProperties properties)
    {
        double left = (properties.LeftInset ?? DefaultSideInsetEmu) / EmuPerPoint;
        double top = (properties.TopInset ?? DefaultEndInsetEmu) / EmuPerPoint;
        double right = (properties.RightInset ?? DefaultSideInsetEmu) / EmuPerPoint;
        double bottom = (properties.BottomInset ?? DefaultEndInsetEmu) / EmuPerPoint;

        return new IrRect(
            textRect.X + left,
            textRect.Y + top,
            textRect.W - left - right,
            textRect.H - top - bottom);
    }

    /// <summary>§7.4's <c>a:normAutofit/@lnSpcReduction</c>, in thousandths of a percent.</summary>
    private static double LineSpaceReduction(TextAutofit? autofit) =>
        autofit is { Kind: TextAutofitKind.Normal, LineSpaceReduction: > 0 and int reduction } ? reduction : 0.0;

    /// <summary>
    /// The family of the first face a turned body asks for that has no TrueType outline, or
    /// <see langword="null"/> when every one of them has.
    /// </summary>
    private string? FaceWithoutOutlines(TextBody body, RunStyle style, ReportLocation location)
    {
        foreach (TextRun run in body.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            if (!ShapeTextRules.HasCharacters(run))
            {
                continue;
            }

            ResolvedFont face = _fonts.Resolve(style.Key(run.RunProperties), location);
            if (_fonts.OutlinesOf(face.IrFontId) is null)
            {
                return face.UsedFamily;
            }
        }

        return null;
    }

    /// <summary>The family of the first shaped run whose face has no TrueType outline.</summary>
    private string? FirstFaceWithoutOutlines(IReadOnlyList<IrOp> ops)
    {
        foreach (IrTextOp text in ops.OfType<IrTextOp>())
        {
            if (_fonts.OutlinesOf(text.FontId) is null)
            {
                return _fonts.FaceOf(text.FontId).UsedFamily;
            }
        }

        return null;
    }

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
    /// The body rect as the shape's transform lands it on the sheet — exact, because §7.4's clip is
    /// only asked for where that transform turns the rect by a multiple of 180°.
    /// </summary>
    private static IrRect Landed(IrRect bodyRect, ShapeTransform place)
    {
        double width = Math.Max(0.0, bodyRect.W);
        double height = Math.Max(0.0, bodyRect.H);

        (double x1, double y1) = place.Apply(bodyRect.X, bodyRect.Y);
        (double x2, double y2) = place.Apply(bodyRect.X + width, bodyRect.Y + height);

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
    private List<IrOp> Lines(TextBody body, IrRect box, RunStyle style, double reduction, ReportLocation location)
    {
        BodyProperties properties = body.Properties;
        bool wraps = properties.Wrap != TextWrap.None;
        IReadOnlyList<ParagraphBullet?> bullets = ShapeTextRules.Bullets(body);
        Func<IReadOnlyList<StyledRun>, double> measure = runs => _shaper.Measure(runs, location).AdvancePt;

        List<IReadOnlyList<StyledRun>> segments = [];
        List<IReadOnlyList<RunDecoration>> decorations = [];
        List<LaidLine> lines = [];
        List<LaidBullet> laidBullets = [];
        double y = 0.0;

        // ECMA-376 §21.1.2.1.1: @spcFirstLastPara "should only effect the before paragraph spacing of
        // the first paragraph and the after paragraph spacing of the last paragraph", and "if this
        // attribute is omitted, then a value of 0, or false is implied" — so a body's edges carry
        // neither unless it asks.
        bool spacesEdges = properties.SpaceFirstLastParagraph == true;

        for (int at = 0; at < body.Paragraphs.Count; at++)
        {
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
            LineFill? fill = wraps ? new LineFill(box.W - marginPt - marginRightPt, measure) : null;
            var share = new LineShare(firstStartPt - marginPt, 0.0);

            List<PendingLine> pending = [];
            List<HardSegment> hard = Hard(paragraph, style);
            for (int segment = 0; segment < hard.Count; segment++)
            {
                List<List<StyledRun>> divided = CellLines.Lines(
                    hard[segment].Runs,
                    fill,
                    segment == 0 ? share : LineShare.None,
                    out _,
                    out List<List<int>> sources);

                for (int line = 0; line < divided.Count; line++)
                {
                    LineFont font = Font(
                        divided[line],
                        Empty(paragraph, hard[segment], line == divided.Count - 1, segment == hard.Count - 1, style));

                    pending.Add(new PendingLine(
                        divided[line],
                        [.. sources[line].Select(source => hard[segment].Decorations[source])],
                        font,
                        segment == 0 && line == 0));
                }
            }

            // §7.2: "a:spcBef and a:spcAft add before and after the paragraph" — in points as
            // stated, or (OPEN-44) as a percentage of the line height of the line they sit beside —
            // except at the body's edges, which @spcFirstLastPara governs.
            if (at > 0 || spacesEdges)
            {
                y += Spacing(paragraphProperties?.SpaceBefore, LineHeight(pending[0].Font, location));
            }

            foreach (PendingLine line in pending)
            {
                (double pitch, double ascent) = Band(line.Font, paragraphProperties?.LineSpacing, reduction, location);

                if (line.First && bullet is not null)
                {
                    laidBullets.Add(new LaidBullet(bullet, box.X + marginPt + indentPt, lines.Count));
                }

                segments.Add(line.Runs);
                decorations.Add(line.Decorations);
                lines.Add(new LaidLine(
                    box.X + (line.First ? firstStartPt : marginPt),
                    box.X + box.W - marginRightPt,
                    y + ascent,
                    alignment));

                y += pitch;
            }

            if (at < body.Paragraphs.Count - 1 || spacesEdges)
            {
                y += Spacing(paragraphProperties?.SpaceAfter, LineHeight(pending[^1].Font, location));
            }
        }

        // §7.2's @anchor places the block — the paragraphs, their spacing and every line — in the
        // box's height. A block taller than the box overflows by default (§7.4), and the anchor's
        // arithmetic says where: under `b` its top is above the box, under `ctr` it overruns both.
        double blockTop = ContentGeometry.BlockTop(Vertical(properties.Anchor), box.Y, box.H, y);

        List<IReadOnlyList<StyledRun>> shapedSegments = [.. segments];
        foreach (LaidBullet laidBullet in laidBullets)
        {
            shapedSegments.Add([laidBullet.Run]);
        }

        // FS-06 §6 once for the body: §6.7's missing-glyph count, §6.3's W5005 and §10's CJK entry are
        // the body's and are written once, over exactly what is drawn — the bullets included.
        ShapedCell shaped = _shaper.ShapeCell(shapedSegments, location);

        double[] starts = new double[lines.Count];
        for (int at = 0; at < lines.Count; at++)
        {
            starts[at] = ContentGeometry.HorizontalStart(
                Edge(lines[at].Alignment),
                lines[at].LeftPt,
                lines[at].RightPt - lines[at].LeftPt,
                shaped.Lines[at].AdvancePt,
                indentPt: 0.0);
        }

        // §7.2: "@anchorCtr centres it horizontally on the block's own extent rather than on the
        // rect's" — the lines keep their alignment against one another, and the block they make is
        // what is centred.
        double shift = properties.AnchorCenter == true ? CentringShift(box, starts, shaped) : 0.0;

        IReadOnlyList<IReadOnlyList<IrOp>>? painted = null;
        if (decorations.Any(static list => list.Any(static decoration => decoration.Draws)))
        {
            // FS-06 §8 once for the body, for the reason the shaping above is once: its two ids are
            // recorded per call. The bullets are not decorated — a run's @u and @strike are about
            // the run.
            List<DecoratedSegment> decorated = new(lines.Count);
            for (int at = 0; at < lines.Count; at++)
            {
                decorated.Add(new DecoratedSegment(shaped.Lines[at], decorations[at], CellContentSpan.Unavailable));
            }

            painted = _decorator.DecorateCell(decorated, location);
        }

        List<IrOp> ops = [];
        int nextBullet = 0;
        for (int at = 0; at < lines.Count; at++)
        {
            double baseline = blockTop + lines[at].BaselinePt;

            while (nextBullet < laidBullets.Count && laidBullets[nextBullet].Line == at)
            {
                foreach (IrTextOp op in shaped.Lines[lines.Count + nextBullet].Ops.Where(Inked))
                {
                    ops.Add(ContentGeometry.Translate(op, laidBullets[nextBullet].XPt + shift, baseline));
                }

                nextBullet++;
            }

            IReadOnlyList<IrOp> lineOps = painted?[at] ?? shaped.Lines[at].Ops;
            foreach (IrOp op in lineOps.Where(Inked))
            {
                ops.Add(ContentGeometry.Translate(op, starts[at] + shift, baseline));
            }
        }

        return ops;
    }

    /// <summary>
    /// How far <c>@anchorCtr</c> moves every line: the block's own horizontal extent, centred in the
    /// box.
    /// </summary>
    private static double CentringShift(IrRect box, double[] starts, ShapedCell shaped)
    {
        double left = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        for (int at = 0; at < starts.Length; at++)
        {
            left = Math.Min(left, starts[at]);
            right = Math.Max(right, starts[at] + shaped.Lines[at].AdvancePt);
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
    /// cell, which this mirrors and reports (<see cref="ShapeTextRule.StackedRichText"/>). A paragraph
    /// boundary and an <c>a:br</c> add no cluster, as FS-06 §6.1's dropped LF adds none to a stacked
    /// cell. The stack is a block like a line's and is anchored as one: <c>@anchor</c> for its top,
    /// the first paragraph's <c>@algn</c> for its left, <c>@anchorCtr</c> centring it.
    /// </remarks>
    private List<IrOp> Stack(TextBody body, IrRect box, RunStyle style, ReportLocation location)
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
            location);

        RunDecoration decoration = RunStyle.Decoration(first);
        IReadOnlyList<IrOp> ops = decoration.Draws
            ? _decorator.DecorateStack(stack, decoration, CellContentSpan.Unavailable, location)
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

        return placed;
    }

    /// <summary>
    /// A paragraph's runs divided at its <c>a:br</c>s — FS-19 §7.3's hard break — each piece keeping
    /// the break that ended it, whose properties state the height of the line it ends.
    /// </summary>
    /// <remarks>
    /// Divided here rather than handed to <see cref="CellLines"/> as a line feed, because a line feed
    /// is a character and a break carries an <c>a:rPr</c>: <see cref="CellLines"/> drops the one and
    /// would lose the other. A literal LF inside an <c>a:t</c> still ends a line — FS-03 §8.5 step 1,
    /// which §7.2 runs over the body — because the division below is <see cref="CellLines"/>' own.
    /// </remarks>
    private static List<HardSegment> Hard(TextParagraph paragraph, RunStyle style)
    {
        List<HardSegment> segments = [];
        var current = new HardSegment();

        foreach (TextRun run in paragraph.Runs)
        {
            if (run is TextRun.Break broken)
            {
                current.EndsWithBreak = true;
                current.BreakProperties = broken.Properties;
                segments.Add(current);
                current = new HardSegment();
                continue;
            }

            if (ShapeTextRules.Characters(run) is { Length: > 0 } text)
            {
                current.Runs.Add(style.Run(text, run.RunProperties, shifts: true));
                current.Decorations.Add(RunStyle.Decoration(run.RunProperties));
            }
        }

        segments.Add(current);
        return segments;
    }

    /// <summary>The properties of a paragraph's first run that draws text, or <see langword="null"/>.</summary>
    private static TextRunProperties? FirstTextProperties(TextParagraph paragraph) =>
        paragraph.Runs.FirstOrDefault(ShapeTextRules.HasCharacters)?.RunProperties;

    /// <summary>
    /// The font a line's pitch is read from: its largest run — ECMA-376 §21.1.2.2.5's "the point size
    /// of the largest piece of text within a line" — or, for a line that holds no text,
    /// <paramref name="emptyFont"/>.
    /// </summary>
    /// <remarks>
    /// An <c>a:br</c> is not a piece of text, so the break that ends a line does not raise it: its
    /// <c>a:rPr</c> is "the formatting of text for the line break so that if text is later inserted
    /// there" (§21.1.2.2.1), which is a size only a line with nothing else on it has to borrow
    /// (FS-19 OPEN-50).
    /// </remarks>
    private static LineFont Font(List<StyledRun> runs, LineFont emptyFont)
    {
        LineFont? largest = null;
        foreach (StyledRun run in runs)
        {
            if (largest is null || run.SizePt > largest.Value.SizePt)
            {
                largest = new LineFont(run.Font, run.SizePt);
            }
        }

        return largest ?? emptyFont;
    }

    /// <summary>
    /// The font of a line that holds no text — FS-19 <b>OPEN-50</b>'s reading: the size the markup
    /// states for text inserted where the line is.
    /// </summary>
    /// <remarks>
    /// The paragraph's last line takes its <c>a:endParaRPr</c>, "the text run properties that are to be
    /// used if another run is inserted after the last run" (§21.1.2.2.3) — an empty paragraph's one
    /// line, and the empty line a trailing <c>a:br</c> opens. Any other line a break ends takes that
    /// break's <c>a:rPr</c> (§21.1.2.2.1). What is left is a line two adjacent line feeds inside one
    /// <c>a:t</c> leave empty, which takes the run it was cut from.
    /// </remarks>
    private static LineFont Empty(
        TextParagraph paragraph,
        HardSegment segment,
        bool lastOfSegment,
        bool lastSegment,
        RunStyle style)
    {
        if (lastOfSegment && lastSegment)
        {
            return style.FontOf(paragraph.EndProperties);
        }

        if ((lastOfSegment && segment.EndsWithBreak) || segment.Runs.Count == 0)
        {
            return style.FontOf(segment.BreakProperties);
        }

        return new LineFont(segment.Runs[0].Font, segment.Runs[0].SizePt);
    }

    /// <summary>FS-06 §5's <c>lineHeightPt</c> of one line's font.</summary>
    private double LineHeight(LineFont font, ReportLocation location) =>
        Metrics(font, location).LineHeightPt(font.SizePt);

    /// <summary>
    /// One line's pitch and where its baseline sits below the line's top — FS-19 §7.2's "Line pitch is
    /// FS-06 §5's <c>lineHeightPt(sizePt)</c> multiplied by <c>a:lnSpc</c>", per line (OPEN-15).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The line box is scaled whole.</b> A line takes <c>f × (Ascent + Descent + LineGap) × size</c>
    /// and its baseline sits <c>f × Ascent × size</c> below its top, <c>f</c> the line's own factor: the
    /// percentage over 100 %, or the absolute <c>a:spcPts</c> over the line's height. At 100 % this is
    /// FS-03 §8.3's "first line's baseline = block top + ascent" and a pitch of one line height, and
    /// at any factor a paragraph of one size gets exactly the pitch §7.2 measured. Where sizes mix, the
    /// gap into a line is the line above's scaled descent and line gap plus this line's scaled ascent
    /// — the per-line arithmetic OPEN-15 leaves open, written down as the reading implemented.
    /// </para>
    /// <para>
    /// <b><c>@lnSpcReduction</c> comes off the percentage and off nothing else</b> — §7.4's "applied as
    /// stated", and ECMA-376 §21.1.2.1.3 states both halves: the reduction "is applied by subtracting
    /// it from the original line spacing value", and it "applies only to paragraphs with percentage
    /// line spacing". So 150 % under a 20 % reduction is 130 %, the absent 100 % is 80 %, and an
    /// <c>a:spcPts</c> pitch is the points it states. A factor below zero is a pitch no line box has
    /// and is held at zero.
    /// </para>
    /// </remarks>
    private (double Pitch, double Ascent) Band(LineFont font, TextSpacing? spacing, double reduction, ReportLocation location)
    {
        FontMetrics metrics = Metrics(font, location);
        double lineHeight = metrics.LineHeightPt(font.SizePt);
        double ascent = metrics.Ascent * font.SizePt;

        if (spacing is { Unit: TextSpacingUnit.Points } points)
        {
            double pitch = Math.Max(0.0, points.Value / ShapeTextRules.HundredthsPerPoint);
            return (pitch, lineHeight > 0.0 ? pitch * ascent / lineHeight : 0.0);
        }

        double factor = Math.Max(0.0, ((spacing?.Value ?? ShapeTextRules.PercentScale) - reduction) / ShapeTextRules.PercentScale);
        return (factor * lineHeight, factor * ascent);
    }

    /// <summary>
    /// <c>a:spcBef</c> or <c>a:spcAft</c> in points: <c>a:spcPts</c> as stated, or <c>a:spcPct</c> of
    /// the adjacent line's height — FS-19 <b>OPEN-44</b>'s reading of a percentage §7.2 gives no base.
    /// </summary>
    private static double Spacing(TextSpacing? spacing, double lineHeightPt) => spacing switch
    {
        { Unit: TextSpacingUnit.Points } points => Math.Max(0.0, points.Value / ShapeTextRules.HundredthsPerPoint),
        { Unit: TextSpacingUnit.Percent } percent => Math.Max(0.0, percent.Value / ShapeTextRules.PercentScale) * lineHeightPt,
        _ => 0.0,
    };

    /// <summary>FS-06 §5's metrics of a line's face, read once per <c>IrFontId</c>.</summary>
    private FontMetrics Metrics(LineFont font, ReportLocation location) =>
        _fonts.MetricsOf(_fonts.Resolve(font.Key, location));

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

    /// <summary>A line's font: the request and the size its pitch is read at.</summary>
    private readonly record struct LineFont(FontKey Key, double SizePt);

    /// <summary>One line before the block is placed: its runs, their rules, its font, and whether it opens its paragraph.</summary>
    private sealed record PendingLine(
        List<StyledRun> Runs,
        IReadOnlyList<RunDecoration> Decorations,
        LineFont Font,
        bool First);

    /// <summary>One line placed in the block: its own left and right edges, its baseline below the block top, its alignment.</summary>
    private sealed record LaidLine(double LeftPt, double RightPt, double BaselinePt, TextAlignment Alignment);

    /// <summary>One paragraph's bullet: the run, its pen, and the line whose baseline it shares.</summary>
    private sealed record LaidBullet(StyledRun Run, double XPt, int Line);

    /// <summary>The runs between two <c>a:br</c>s, and the break that ended them.</summary>
    private sealed class HardSegment
    {
        internal List<StyledRun> Runs { get; } = [];

        internal List<RunDecoration> Decorations { get; } = [];

        internal bool EndsWithBreak { get; set; }

        internal TextRunProperties? BreakProperties { get; set; }
    }

    /// <summary>
    /// §7.3's run properties as FS-06 shapes them: the face, the size, the colour and the shift.
    /// </summary>
    /// <param name="NormalFamily">The workbook's <c>Normal</c> font family — OPEN-41's face for a run that names none.</param>
    /// <param name="FontColour">The frame's <c>a:fontRef</c> colour, §7.3's second rung.</param>
    /// <param name="FontScale">§7.4's <c>@fontScale</c>, as a factor.</param>
    private readonly record struct RunStyle(string NormalFamily, ShapeColor? FontColour, double FontScale)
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
            properties?.Typeface is { } face && !string.IsNullOrWhiteSpace(face) && !IsSchemeSlot(face)
                ? face
                : NormalFamily,
            properties?.Bold ?? false,
            properties?.Italic ?? false);

        /// <summary>
        /// §7.3's size: <c>@sz</c> in hundredths, absent 1100 (OPEN-14) — <see cref="ShapeTextRules.SizePt"/> —
        /// times <c>@fontScale</c>.
        /// </summary>
        internal double SizePt(TextRunProperties? properties) => ShapeTextRules.SizePt(properties) * FontScale;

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
            ShapeTextRules.DrawsNoInk(properties)
                ? NoInk
                : (ShapeTextRules.Colour(properties, FontColour)?.Color ?? Rgba.Black).Value,
            shifts ? Shift(properties?.Baseline) : VertAlignKind.Baseline);

        /// <summary>The font a line's pitch reads from a run property element that draws nothing.</summary>
        internal LineFont FontOf(TextRunProperties? properties) => new(Key(properties), SizePt(properties));

        /// <summary>
        /// FS-06 §8's two members for one run (§7.3; OPEN-45's arm for the other styles) — none for a
        /// run that draws no ink, whose rules would be no ink either.
        /// </summary>
        internal static RunDecoration Decoration(TextRunProperties? properties) =>
            ShapeTextRules.DrawsNoInk(properties)
                ? RunDecoration.None
                : new RunDecoration(
                    ShapeTextRules.Underline(properties?.Underline, out _),
                    ShapeTextRules.Strike(properties?.Strike, out _));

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
