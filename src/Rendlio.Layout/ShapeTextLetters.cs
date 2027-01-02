using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Layout;

/// <summary>That the letters of a body are wanted as outlines where a text cannot show them (FS-19 §7.7).</summary>
/// <param name="Adjusts">The adjust values of the body's warp, or null.</param>
/// <param name="Thrown">Which letters the shadow or the reflection of the shape shows.</param>
/// <param name="Governor">The run's governor, whose clock runs on.</param>
internal sealed record LettersAsked(IReadOnlyDictionary<string, double>? Adjusts, ThrownLetters Thrown, ResourceGovernor? Governor);

/// <summary>Which letters of a body the shadow or the reflection of its shape shows.</summary>
internal enum ThrownLetters
{
    /// <summary>None: the shape has neither.</summary>
    None,

    /// <summary>All where one of them stands out of the text rectangle, else none: the face behind them hides the shadow.</summary>
    Beyond,

    /// <summary>All.</summary>
    All,
}

/// <summary>What the letters of a run are drawn with.</summary>
/// <param name="Rgba">Their colour; without an alpha they have no fill.</param>
/// <param name="Fill">The gradient or the pattern they have in place of it, or null.</param>
/// <param name="Line">The line around each, or null.</param>
/// <param name="Effects">The run's effects, or null.</param>
internal sealed record LetterLook(uint Rgba, ShapeFill? Fill, ShapeLine? Line, ShapeEffects? Effects)
{
    /// <summary>Whether a text in one colour shows it.</summary>
    internal bool IsPlain => Fill is null && Line is null && Effects is null;

    /// <summary>The look a run states.</summary>
    /// <param name="properties">Its properties.</param>
    /// <param name="fontColour">The frame's <c>a:fontRef</c> colour.</param>
    internal static LetterLook Of(TextRunProperties? properties, ShapeColor? fontColour) => new(
        ShapeTextRules.DrawsNoInk(properties) ? 0u : (ShapeTextRules.Colour(properties, fontColour)?.Color ?? Model.Rgba.Black).Value,
        properties?.Fill,
        properties is { HasOutline: true } ? properties.Outline : null,
        properties?.Effects is { HasEffect: true } effects ? effects : null);
}

/// <summary>The letters of one look on one line of a body.</summary>
/// <param name="Look">The look.</param>
/// <param name="Outline">Their outlines.</param>
/// <param name="Box">What a gradient of theirs runs across, and what their effects are measured by.</param>
/// <param name="Mirror">What of it a reflection is turned down from: the box down to the baseline of a level line.</param>
/// <param name="Written">Whether the body's ops draw them already, and they are here for the shape's shadow alone.</param>
internal sealed record LetterGroup(LetterLook Look, ImmutableArray<IrPathSeg> Outline, IrRect Box, IrRect Mirror, bool Written);

/// <summary>The letters of a body that are drawn as outlines.</summary>
/// <param name="Groups">The letters, in the order they are drawn.</param>
/// <param name="ToSheet">What takes their outlines to the sheet.</param>
/// <param name="Thrown">Whether the shadow and the reflection of the shape show them.</param>
/// <param name="Band">How far the body reaches for the fading of a reflection (FS-19 §6), before it is taken to the sheet.</param>
internal sealed record LaidLetters(IReadOnlyList<LetterGroup> Groups, ShapeTransform ToSheet, bool Thrown, IrRect Band);

/// <content>FS-19 §7.7: letters with a look of their own, and letters that a warp bends or stands on a path.</content>
internal sealed partial class ShapeTextLayout
{
    /// <summary>
    /// At which part of its height a line stands on its path, from the bottom (measured): the height is how far the line
    /// before it is above, and the same share of a first line's own.
    /// </summary>
    private const double PathLevel = 0.352;

    /// <summary>The longest piece of a rule under a text that stands straight on a bent path, in points.</summary>
    private const double RulePiecePt = 1.5;

    /// <summary>The most pieces one rule is bent in.</summary>
    private const int MostRulePieces = 1024;

    /// <summary>To which power of a line's height the effects of its runs grow.</summary>
    private const double EffectPower = 0.7;

    private const double PointsPerInch = 72.0;

    /// <summary>What an inner shadow of a run has of the square of that.</summary>
    private const double InnerShare = 0.68;

    /// <summary>The distance of a reflection that moves it by as much as its line reaches below the baseline, in points.</summary>
    private const double ReflectionStepPt = 4.0;

    /// <summary>
    /// By how much of its height a line reaches farther up where a reflection fades (measured, to a hundredth, in four faces).
    /// </summary>
    private const double FadesAbove = 0.25;

    /// <summary>By how much it reaches farther down.</summary>
    private const double FadesBelow = 0.48;

    /// <summary>How far a letter stands out of a rectangle before it counts as beyond it, in points.</summary>
    private const double BeyondPt = 0.01;

    /// <summary>After how many letters the clock is asked.</summary>
    private const int LettersBetweenLooks = 256;

    /// <summary>
    /// The most letters of a body that are drawn as outlines: two full pages of them. Each is a hundred corners, and as many
    /// again for its line and for every effect.
    /// </summary>
    internal const int MostLetters = 5_000;

    /// <summary>Whether a body has more letters than are drawn as outlines.</summary>
    /// <param name="body">The body.</param>
    internal static bool HasTooManyLetters(TextBody body) =>
        body.Paragraphs.Sum(static paragraph => paragraph.Runs.Sum(static run => run switch
        {
            TextRun.Text text => (long)text.Characters.Length,
            TextRun.Field field => field.Characters?.Length ?? 0,
            _ => 0,
        })) > MostLetters;

    /// <summary>Whether a run of a body has a look that a text in one colour does not show.</summary>
    /// <param name="body">The body.</param>
    internal static bool HasLooks(TextBody body) => body.Paragraphs.Any(static paragraph => paragraph.Runs.Any(static run =>
        run.RunProperties is { } look && (look.Fill is not null || look.HasOutline || look.Effects is { HasEffect: true })));

    /// <summary>What a level or a turned body has besides its ops: the letters with a look, or all of them for a shadow.</summary>
    /// <param name="laid">The ops in the layout box, each in the colour that stands for its look.</param>
    /// <param name="lines">The lines they make.</param>
    /// <param name="looks">The looks.</param>
    /// <param name="textRect">The text rectangle in the layout box.</param>
    /// <param name="toSheet">What takes the layout box to the sheet.</param>
    /// <param name="asked">What is wanted.</param>
    /// <returns>The letters, or null where the ops show them all.</returns>
    private LaidLetters? Flat(
        List<IrOp> laid, List<LetterLine> lines, LetterLooks looks, IrRect textRect, ShapeTransform toSheet, LettersAsked asked)
    {
        List<IrRect> boxes =
        [
            .. lines.Select(static line =>
                new IrRect(line.LeftPt, line.BaselinePt - line.AbovePt, line.WidthPt, line.AbovePt + line.BelowPt)),
        ];
        bool thrown = IsThrown(asked, textRect, boxes);
        List<LetterGroup> groups = [];
        foreach (LetterLine line in lines)
        {
            asked.Governor?.Checkpoint(PipelineStage.Layout);
            var mirror = new IrRect(line.LeftPt, line.BaselinePt - line.AbovePt, line.WidthPt, line.AbovePt);
            foreach ((LetterLook look, List<IrOp> ops) in ByLook(laid, line.First, line.End, looks))
            {
                if ((thrown || !look.IsPlain) && Outline(ops) is { IsEmpty: false } outline)
                {
                    groups.Add(new LetterGroup(
                        look with { Effects = Drawn(look.Effects, line) },
                        outline,
                        mirror with { H = line.AbovePt + line.BelowPt },
                        mirror,
                        look.IsPlain));
                }
            }
        }

        if (groups.Count == 0)
        {
            return null;
        }

        double left = boxes.Min(static box => box.X);
        double top = boxes.Min(static box => box.Y - (FadesAbove * box.H));
        var band = new IrRect(
            left,
            top,
            boxes.Max(static box => box.X + box.W) - left,
            boxes.Max(static box => box.Y + ((1.0 + FadesBelow) * box.H)) - top);
        return new LaidLetters(groups, toSheet, thrown, band);
    }

    private static bool IsThrown(LettersAsked asked, IrRect textRect, IEnumerable<IrRect> letters) => asked.Thrown switch
    {
        ThrownLetters.All => true,
        ThrownLetters.Beyond => letters.Any(box =>
            box.X < textRect.X - BeyondPt || box.Y < textRect.Y - BeyondPt
            || box.X + box.W > textRect.X + textRect.W + BeyondPt || box.Y + box.H > textRect.Y + textRect.H + BeyondPt),
        _ => false,
    };

    /// <summary>
    /// The effects of a run on a line that no warp bends: smaller than they are stated, the smaller the lower the line is
    /// (measured). Their lengths are multiplied by the height of the line above its baseline, in inches, to the power 0.7;
    /// those of an inner shadow by the square of that, and by 0.68. A reflection is moved by how far the line reaches below
    /// its baseline, as often as the stated distance has 4 pt.
    /// </summary>
    private static ShapeEffects? Drawn(ShapeEffects? effects, LetterLine line)
    {
        if (effects is not { } stated)
        {
            return null;
        }

        // A power by square roots, which every machine rounds alike.
        double share = 1.0;
        double root = Math.Max(0.0, line.AbovePt) / PointsPerInch;
        double left = EffectPower;
        for (int place = 0; place < 48; place++)
        {
            root = Math.Sqrt(root);
            left *= 2.0;
            if (left >= 1.0)
            {
                left -= 1.0;
                share *= root;
            }
        }

        return stated with
        {
            Shadow = Smaller(stated.Shadow, share),
            InnerShadow = Smaller(stated.InnerShadow, InnerShare * share * share),
            Glow = stated.Glow is { } glow ? glow with { Radius = Length(glow.Radius, share) } : null,
            SoftEdge = stated.SoftEdge is { } soft ? Length(soft, share) : null,
            Reflection = stated.Reflection is { } reflection
                ? reflection with
                {
                    BlurRadius = Length(reflection.BlurRadius, share),
                    Distance = Length(reflection.Distance, line.BelowPt / ReflectionStepPt),
                }
                : null,
        };

        static ShapeShadow? Smaller(ShapeShadow? shadow, double share) => shadow is null
            ? null
            : shadow with { BlurRadius = Length(shadow.BlurRadius, share), Distance = Length(shadow.Distance, share) };

        static long Length(long emu, double share) => (long)Math.Round(emu * share);
    }

    /// <summary>
    /// The ops as they go to the page: in their own colours, and those of letters with a look unseen, so that the text is
    /// there to be found and copied. Excel writes it the same way.
    /// </summary>
    /// <param name="laid">The ops, each in the colour that stands for its look.</param>
    /// <param name="looks">The looks.</param>
    /// <param name="unseen">Whether what is unseen is written: no search finds a turned text.</param>
    /// <param name="allUnseen">Whether every letter is drawn as an outline.</param>
    private static List<IrOp> Coloured(List<IrOp> laid, LetterLooks looks, bool unseen, bool allUnseen)
    {
        List<IrOp> coloured = new(laid.Count);
        foreach (IrOp op in laid)
        {
            LetterLook look = looks[op];
            if (look.IsPlain && !allUnseen)
            {
                coloured.Add(op is IrTextOp text ? text with { Rgba = look.Rgba } : ((IrFillRectOp)op) with { Rgba = look.Rgba });
            }
            else if (unseen && op is IrTextOp written)
            {
                coloured.Add(written with { Rgba = NoInk });
            }
        }

        return coloured;
    }

    /// <summary>A body whose letters a warp moves, as Excel lays it out (§7.7, measured).</summary>
    /// <param name="site">The body.</param>
    /// <param name="asked">What is wanted of its letters.</param>
    /// <param name="kind">What its warp does.</param>
    /// <returns>It, or null where the geometry of the warp cannot be evaluated or has no length.</returns>
    private ShapeTextResult? Warped(ShapeTextSite site, LettersAsked asked, TextWarpKind kind)
    {
        BodyProperties properties = site.Body.Properties;
        TextVertical vertical = ShapeTextRules.VerticalOf(properties);
        (IrRect stated, ShapeTransform place) = WithoutNegativeSides(site.TextRect, site.Place);
        bool upright = properties.Upright == true;
        IrRect textRect = upright && TurnedBox.LiesAcross(site.Chain.Angle) ? TurnedBox.Exchanged(stated) : stated;
        bool along = kind != TextWarpKind.Envelope;
        if (PathsOf(properties.Warp!.Name, textRect, asked.Adjusts, along) is not { } paths)
        {
            return null;
        }

        // Inside an envelope a vertical text is laid out level, and only a stacked one is not. Along a path a line is never
        // divided, nothing is left out, and no paragraph has a bullet.
        bool stacks = vertical is TextVertical.WordArtVertical or TextVertical.WordArtVerticalRightToLeft;
        bool wraps = !along && properties.Wrap != TextWrap.None && textRect.W > 0.0;
        TextBody body = site.Body with
        {
            Properties = properties with
            {
                Vertical = stacks ? TextVertical.WordArtVertical : null,
                VerticalOverflow = wraps ? properties.VerticalOverflow : null,
            },
            Paragraphs = along ? [.. site.Body.Paragraphs.Select(WithoutBullet)] : site.Body.Paragraphs,
        };
        var looks = new LetterLooks();
        var style = new RunStyle(
            body.Typeface ?? _fonts.Normal.Key.Family,
            _fonts.Normal.Key.Family,
            site.FontColour,
            ShapeTextRules.FontScale(properties.Autofit),
            looks);
        IrRect box = BodyRect(textRect, properties);
        List<LetterLine> lines = [];
        bool uncounted = false;
        bool insideKorean = false;
        List<IrOp> laid = stacks
            ? Stack(body, box, style, site.Location, lines)
            : Lines(body, box, style, LineSpaceReduction(properties.Autofit), wraps, site.Location, out uncounted, out insideKorean, lines);

        double centreX = textRect.X + (textRect.W / 2.0);
        double centreY = textRect.Y + (textRect.H / 2.0);
        var middle = new IrRect(centreX, centreY, 0.0, 0.0);
        var toSheet = ShapeTransform.Box(textRect);
        if (vertical == TextVertical.Vertical270)
        {
            toSheet = ShapeTransform.Compose(ShapeTransform.Rotate(TextOrientation.HalfTurn, middle), toSheet);
        }

        if (properties.Rotation is { } own and not 0)
        {
            toSheet = ShapeTransform.Compose(ShapeTransform.Rotate(own, middle), toSheet);
        }

        (double dx, double dy) = Offset(place, centreX, centreY);
        if (upright)
        {
            // An upright body is not turned, and mirrored all the same (measured).
            double across = site.Chain.Mirrored != site.Chain.UpsideDown ? -1.0 : 1.0;
            double down = site.Chain.UpsideDown ? -1.0 : 1.0;
            place = new ShapeTransform(
                across, 0.0, 0.0, down, dx + (centreX * (1.0 - across)), dy + (centreY * (1.0 - down)));
        }

        toSheet = ShapeTransform.Compose(place, toSheet);

        List<LetterGroup> groups = along
            ? Along(laid, lines, looks, kind, paths, asked.Governor)
            : Enveloped(laid, lines, looks, paths, stacks, asked.Governor);

        // Every group of a warp has the box of them all.
        bool thrown = groups.Count > 0
            && IsThrown(
                properties.Rotation is null or 0 ? asked : asked with { Thrown = asked.Thrown == ThrownLetters.None ? ThrownLetters.None : ThrownLetters.All },
                new IrRect(0.0, 0.0, textRect.W, textRect.H),
                [groups[0].Box]);

        // The text itself is written where it would stand without the warp, and unseen.
        bool written = ShapeTextRules.NetAngle(body.Properties, site.Chain) == 0 && !stacks && vertical == TextVertical.Horizontal;
        List<IrOp> ops = written ? Translated(Coloured(laid, looks, unseen: true, allUnseen: true), dx, dy) : [];
        return new ShapeTextResult(ops, Clip: null, written ? 0 : groups.Count, uncounted, insideKorean)
        {
            Letters = groups.Count > 0 ? new LaidLetters(groups, toSheet, thrown, groups[0].Box) : null,
        };
    }

    /// <summary>The paths of a warp in a rectangle, or null where they cannot be evaluated or one of them has no length.</summary>
    private static List<WarpPath>? PathsOf(string warp, IrRect textRect, IReadOnlyDictionary<string, double>? adjusts, bool along)
    {
        if (!TextWarps.TryGet(warp, out PresetGeometryDefinition? definition)
            || !ShapeOutline.TryBuild(definition, textRect.W, textRect.H, adjusts, out ImmutableArray<ShapeSubpath> outline, out _))
        {
            return null;
        }

        List<WarpPath> paths = [.. outline.Select(static path => WarpPath.Of(path.Segments)).OfType<WarpPath>()];
        return paths.Count == definition.Paths.Length && (along || paths.Count % 2 == 0) ? paths : null;
    }

    private static TextParagraph WithoutBullet(TextParagraph paragraph) => paragraph.Properties is { Bullet: not null } stated
        ? paragraph with { Properties = stated with { Bullet = null } }
        : paragraph;

    /// <summary>
    /// The letters between pairs of paths. What they cover altogether is laid from the one path to the other, and from the
    /// beginning of both to their end. With several pairs the lines are dealt to them in their order; each pair then has the
    /// height of the highest share, and all are as much wider or narrower as the one with the least room asks for.
    /// </summary>
    private List<LetterGroup> Enveloped(
        List<IrOp> laid,
        List<LetterLine> lines,
        LetterLooks looks,
        List<WarpPath> paths,
        bool stacks,
        ResourceGovernor? governor)
    {
        // A stacked text lies on its side in an envelope.
        ShapeTransform turned = stacks ? new ShapeTransform(0.0, -1.0, 1.0, 0.0, 0.0, 0.0) : ShapeTransform.Identity;
        List<Share> shares = [];
        for (int pair = 0, line = 0; pair < paths.Count / 2; pair++)
        {
            List<(LetterLook Look, ImmutableArray<IrPathSeg> Outline)> letters = [];
            int end = line + Dealt(lines.Count - line, (paths.Count / 2) - pair);
            TextAlignment alignment = line < lines.Count ? lines[line].Alignment : TextAlignment.Left;
            (double from, double to) = (double.PositiveInfinity, double.NegativeInfinity);
            (double top, double bottom) = (from, to);
            for (; line < end; line++)
            {
                governor?.Checkpoint(PipelineStage.Layout);
                from = Math.Min(from, lines[line].OpensPt ?? from);
                to = Math.Max(to, lines[line].ClosesPt ?? to);
                int before = letters.Count;
                foreach ((LetterLook look, List<IrOp> ops) in ByLook(laid, lines[line].Bullets, lines[line].End, looks))
                {
                    if (Outline(ops) is { IsEmpty: false } outline)
                    {
                        letters.Add((look, PathTransform.Apply(outline, turned)));
                    }
                }

                if (letters.Count == before)
                {
                    top = Math.Min(top, lines[line].BaselinePt - lines[line].AbovePt);
                    bottom = Math.Max(bottom, lines[line].BaselinePt + lines[line].BelowPt);
                }
            }

            if (Covered(letters.Select(static one => one.Outline)) is { W: > 0.0, H: > 0.0 } ink)
            {
                // Blanks at the ends of a line count with its letters, and a line without any counts as high as its font is
                // (measured).
                from = Math.Min(from, ink.X);
                top = Math.Min(top, ink.Y);
                ink = new IrRect(from, top, Math.Max(to, ink.X + ink.W) - from, Math.Max(bottom, ink.Y + ink.H) - top);
                shares.Add(new Share(new TextEnvelope(paths[pair * 2], paths[(pair * 2) + 1]), letters, ink, alignment));
            }
        }

        if (shares.Count == 0)
        {
            return [];
        }

        double left = shares.Min(static share => share.Ink.X);
        double width = shares.Max(static share => share.Ink.X + share.Ink.W) - left;
        double height = shares.Max(static share => share.Ink.H);
        double scale = shares.Min(static share => share.Envelope.Length / share.Ink.W);
        List<(LetterLook Look, ImmutableArray<IrPathSeg> Outline)> bent = [];
        foreach (Share share in shares)
        {
            double length = share.Envelope.Length;
            double begin = Placed(share.Alignment) * (length - (scale * width));
            double above = share.Ink.Y - ((height - share.Ink.H) / 2.0);
            var toShares = new ShapeTransform(
                scale / length, 0.0, 0.0, 1.0 / height, (begin - (scale * left)) / length, -above / height);
            foreach ((LetterLook look, ImmutableArray<IrPathSeg> outline) in share.Letters)
            {
                governor?.Checkpoint(PipelineStage.Layout);
                bent.Add((look, share.Envelope.Bend(outline, toShares, governor)));
            }
        }

        return Grouped(bent);
    }

    /// <summary>The letters that stand on a path, each straight, turned as the path is where its middle stands.</summary>
    private List<LetterGroup> Along(
        List<IrOp> laid,
        List<LetterLine> lines,
        LetterLooks looks,
        TextWarpKind kind,
        List<WarpPath> paths,
        ResourceGovernor? governor)
    {
        int[] pathOf = new int[lines.Count];
        for (int path = 0, line = 0; path < paths.Count; path++)
        {
            int end = line + Dealt(lines.Count - line, paths.Count - path);
            for (; line < end; line++)
            {
                pathOf[line] = path;
            }
        }

        // A line that is with its margins longer than its path makes every letter of the body smaller, and the margins.
        double scale = 1.0;
        for (int at = 0; at < lines.Count; at++)
        {
            scale = lines[at].RoomPt > 0.0 ? Math.Min(scale, paths[pathOf[at]].Length / lines[at].RoomPt) : scale;
        }

        List<(LetterLook Look, ImmutableArray<IrPathSeg> Outline)> standing = [];
        for (int at = 0; at < lines.Count; at++)
        {
            governor?.Checkpoint(PipelineStage.Layout);
            LetterLine line = lines[at];
            int path = pathOf[at];
            int first = Array.IndexOf(pathOf, path);
            int last = Array.LastIndexOf(pathOf, path);
            double level = Level(at);
            double onPath = (kind, path) switch
            {
                (TextWarpKind.ArchDown, _) or (TextWarpKind.Button, 2) => Level(first),
                (TextWarpKind.Button, 1) when last > first => (Above(first) + lines[last].BottomPt) / 2.0,
                _ => Level(last),
            };
            WarpPath way = onPath == level ? paths[path] : paths[path].Beside((onPath - level) * scale);
            double begin = (Placed(line.Alignment) * (way.Length - (line.RoomPt * scale))) + (line.BeforePt * scale);
            foreach ((LetterLook look, List<IrOp> ops) in ByLook(laid, line.First, line.End, looks))
            {
                ImmutableArray<IrPathSeg> outline = Standing(ops, way, begin, scale, line.LeftPt, level, governor);
                if (!outline.IsEmpty)
                {
                    standing.Add((look, outline));
                }
            }
        }

        return Grouped(standing);

        double Above(int line) => line == 0 ? lines[0].TopPt : lines[line - 1].BottomPt;

        double Level(int line) => lines[line].BottomPt - (PathLevel * (lines[line].BottomPt - Above(line)));
    }

    /// <summary>The ops of one look on one line, its letters one by one on the path and its rules along it.</summary>
    /// <param name="ops">The ops in the layout box.</param>
    /// <param name="way">The path of the line.</param>
    /// <param name="begin">Where on it the line begins.</param>
    /// <param name="scale">How large the letters are, of their own size.</param>
    /// <param name="left">Where the line begins in the layout box.</param>
    /// <param name="level">What height there stands on the path.</param>
    /// <param name="governor">The run's governor.</param>
    private ImmutableArray<IrPathSeg> Standing(
        List<IrOp> ops, WarpPath way, double begin, double scale, double left, double level, ResourceGovernor? governor)
    {
        ImmutableArray<IrPathSeg>.Builder outline = ImmutableArray.CreateBuilder<IrPathSeg>();
        int letters = 0;
        foreach (IrOp op in ops)
        {
            if (op is IrTextOp text)
            {
                double pen = text.XPt;
                for (int at = 0, end; at < text.Glyphs.Count; at = end)
                {
                    // A mark has no width and stands on the letter before it.
                    for (end = at + 1; end < text.Glyphs.Count && text.Glyphs[end].AdvPt == 0.0;)
                    {
                        end++;
                    }

                    List<IrGlyph> letter = [.. text.Glyphs.Skip(at).Take(end - at)];
                    double width = letter.Sum(static glyph => glyph.AdvPt);
                    double middle = pen + (width / 2.0);
                    (double x, double y, double cos, double sin) = way.At(begin + ((middle - left) * scale));
                    (cos, sin) = (cos * scale, sin * scale);
                    outline.AddRange(Outline(
                        [text with { XPt = pen, Glyphs = letter }],
                        new ShapeTransform(
                            cos, sin, -sin, cos, x - (cos * middle) + (sin * level), y - (sin * middle) - (cos * level))));
                    pen += width;
                    if (++letters % LettersBetweenLooks == 0)
                    {
                        governor?.Checkpoint(PipelineStage.Layout);
                    }
                }
            }
            else if (op is IrFillRectOp { Rect: var rule })
            {
                int pieces = Math.Clamp((int)Math.Ceiling(rule.W * scale / RulePiecePt), 1, MostRulePieces);
                char command = 'M';
                for (int at = 0; at <= (2 * pieces) + 1; at++)
                {
                    bool back = at > pieces;
                    double share = (double)(back ? (2 * pieces) + 1 - at : at) / pieces;
                    double down = ((back ? rule.Y + rule.H : rule.Y) - level) * scale;
                    (double x, double y, double cos, double sin) = way.At(begin + ((rule.X + (rule.W * share) - left) * scale));
                    outline.Add(new IrPathSeg(command, [x - (sin * down), y + (cos * down)]));
                    command = 'L';
                }

                outline.Add(new IrPathSeg('Z', []));
            }
        }

        return outline.ToImmutable();
    }

    /// <summary>Letters as they are drawn: a gradient of theirs runs across all that the body covers (measured).</summary>
    private static List<LetterGroup> Grouped(List<(LetterLook Look, ImmutableArray<IrPathSeg> Outline)> letters) =>
        Covered(letters.Select(static one => one.Outline)) is { } ink
            ? [.. letters.Select(one => new LetterGroup(one.Look, one.Outline, ink, ink, Written: false))]
            : [];

    /// <summary>Whether a letter takes room and has no ink.</summary>
    private static bool IsBlank(char letter) => char.IsWhiteSpace(letter);

    private static IrRect? Covered(IEnumerable<ImmutableArray<IrPathSeg>> outlines) =>
        PathBounds.TryMeasure([.. outlines.SelectMany(static outline => outline)], out IrRect ink) ? ink : null;

    /// <summary>How many of the lines that are left the next of some paths gets.</summary>
    private static int Dealt(int lines, int paths) => (lines + paths - 1) / paths;

    /// <summary>Which part of the room that a line leaves free lies before it.</summary>
    private static double Placed(TextAlignment alignment) => Edge(alignment) switch
    {
        ContentEdge.Center => 0.5,
        ContentEdge.Right => 1.0,
        _ => 0.0,
    };

    /// <summary>The ops of a line by their looks, each look at the place of its first op.</summary>
    private static IEnumerable<(LetterLook Look, List<IrOp> Ops)> ByLook(List<IrOp> ops, int first, int end, LetterLooks looks) =>
        ops.GetRange(first, end - first)
            .GroupBy(LetterLooks.TagOf)
            .Select(group => (looks[group.First()], group.ToList()));

    private ImmutableArray<IrPathSeg> Outline(IReadOnlyList<IrOp> ops) => Outline(ops, ShapeTransform.Identity);

    private ImmutableArray<IrPathSeg> Outline(IReadOnlyList<IrOp> ops, ShapeTransform to) =>
        [.. RotatedRuns.Flatten(ops, new ShapeTextFrame(to), _fonts).Ops.Cast<IrFillPathOp>().SelectMany(static op => op.Path)];

    /// <summary>One line of a body: its ops, and where it stands in the layout box.</summary>
    /// <param name="Bullets">Its first op; the bullet's stand before the letters'.</param>
    /// <param name="First">The first op of its letters.</param>
    /// <param name="End">The op behind its last one.</param>
    /// <param name="LeftPt">Where it begins.</param>
    /// <param name="WidthPt">How long it is.</param>
    /// <param name="BaselinePt">Its baseline.</param>
    /// <param name="AbovePt">How far its font reaches above that.</param>
    /// <param name="BelowPt">How far below.</param>
    /// <param name="TopPt">Where the room that the spacing gives it begins.</param>
    /// <param name="BottomPt">Where that ends.</param>
    /// <param name="Alignment">Its alignment.</param>
    /// <param name="BeforePt">Its margin and its indent.</param>
    /// <param name="BehindPt">The margin at its end.</param>
    /// <param name="OpensPt">Where the blanks before its first letter begin, or null without any.</param>
    /// <param name="ClosesPt">Where the blanks behind its last letter end, or null without any.</param>
    private readonly record struct LetterLine(
        int Bullets,
        int First,
        int End,
        double LeftPt,
        double WidthPt,
        double BaselinePt,
        double AbovePt,
        double BelowPt,
        double TopPt,
        double BottomPt,
        TextAlignment Alignment,
        double BeforePt,
        double BehindPt,
        double? OpensPt,
        double? ClosesPt)
    {
        /// <summary>How much room it takes with its margins.</summary>
        internal double RoomPt => BeforePt + WidthPt + BehindPt;
    }

    /// <summary>What one pair of paths holds.</summary>
    private sealed record Share(
        TextEnvelope Envelope,
        List<(LetterLook Look, ImmutableArray<IrPathSeg> Outline)> Letters,
        IrRect Ink,
        TextAlignment Alignment);

    /// <summary>
    /// The looks of a body's runs. While the body is laid out a colour stands for each, so that the shaper keeps their
    /// letters apart and every op says whose it is.
    /// </summary>
    private sealed class LetterLooks
    {
        private readonly List<LetterLook> _looks = [];
        private readonly Dictionary<LetterLook, uint> _tags = [];

        /// <summary>The look an op stands for.</summary>
        /// <param name="op">A text or a rule of a body laid out with these looks.</param>
        internal LetterLook this[IrOp op] => _looks[(int)(TagOf(op) >> 8)];

        /// <summary>The colour that stands for a look.</summary>
        /// <param name="look">The look.</param>
        internal uint Tag(LetterLook look)
        {
            if (!_tags.TryGetValue(look, out uint tag))
            {
                tag = ((uint)_looks.Count << 8) | 0xFFu;
                _looks.Add(look);
                _tags.Add(look, tag);
            }

            return tag;
        }

        /// <summary>The colour of an op, which stands for its look.</summary>
        internal static uint TagOf(IrOp op) => op is IrTextOp text ? text.Rgba : ((IrFillRectOp)op).Rgba;
    }
}
