using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// One <c>a:path</c>'s worth of outline: its segments in the shape's local box in points, with the
/// fill mode and stroke flag that path stated (FS-19 §2.4).
/// </summary>
/// <param name="Segments">
/// The path in FS-08 §3.1's vocabulary — <c>M</c>, <c>L</c>, <c>C</c>, <c>Z</c> and nothing else,
/// starting with <c>M</c>.
/// </param>
/// <param name="Fill">The path's <c>@fill</c>. A path other than <c>none</c> contributes to §4's fill.</param>
/// <param name="Stroke">The path's <c>@stroke</c>. A path with it set contributes to §5's stroke.</param>
/// <param name="Extruded">
/// The path's <c>@extrusionOk</c>. The line of a picture that is cut to the outline stands outside of a path with it
/// set, and on the edge of one without (FS-03 §14.5).
/// </param>
/// <remarks>
/// <para>
/// <b>One of these per <c>a:path</c>, not per <c>M</c>.</b> <c>@fill</c> and <c>@stroke</c> are
/// attributes of the path element, so the path element is the unit that can carry them — and it
/// has to stay the unit, because a single <c>a:path</c> may hold several <c>M</c>-delimited runs
/// whose *relative winding* is the geometry. <c>donut</c> is the case: one path, an outer ring and
/// an inner ring wound the other way, and the hole exists only if both runs reach the fill rule in
/// one operation. Split into two ops the second would paint over the first instead of punching
/// through it. <b>Forty-one</b> presets hold a path with more than one <c>M</c>-delimited run;
/// <c>PresetGeometryAssetTests</c> counts them over the asset.
/// </para>
/// <para>
/// <b>Which fill rule those runs are read under is <see cref="ShapeOutline.FillRule"/>'s</b>, not
/// this record's: it is one decision for the module rather than a field that could differ per path.
/// </para>
/// </remarks>
internal sealed record ShapeSubpath(
    ImmutableArray<IrPathSeg> Segments,
    GeometryPathFill Fill,
    bool Stroke,
    bool Extruded = true);

/// <summary>
/// FS-19 §2's geometry front: a preset name or a custom geometry, an adjust set and a box, turned
/// into the subpaths FS-19 §2.4 describes — "one or more closed or open subpaths in the frame's own
/// box, in <c>M</c>/<c>L</c>/<c>C</c>/<c>Z</c>".
/// </summary>
/// <remarks>
/// <para>
/// <b>Nothing here emits.</b> The result is geometry in the shape's local box; placing it on the
/// page is <see cref="ShapeTransform"/>'s and RE-1162 phase 4a's, and no <c>ReportBuilder</c> is
/// touched — a refusal is returned as a <see cref="GeometryRefusal"/> for the painter to record at
/// the moment of decision (FS-00 §3 R2).
/// </para>
/// <para>
/// <b>Two coordinate systems, which is the standard's own distinction.</b> §20.1.9.9's note says it
/// outright: "the transform coordinate system is different from a path coordinate system as it is
/// per shape instead of per path within the shape". The guides live in the shape system, whose
/// <c>w</c>/<c>h</c> are the box, for a preset in points and for a <c>custGeom</c> in the EMU its
/// numbers are written in (<see cref="PresetGeometryDefinition.UnitsPerPoint"/>); a path's own <c>@w</c>/<c>@h</c> declare
/// a second system that maps linearly onto the same box (FS-19 §2.3 rule 3).
/// </para>
/// <para>
/// <b>A path that states neither <c>@w</c> nor <c>@h</c> is read in the shape system</b>
/// (FS-19 §2.3 rule 3, measured). §20.1.9.15's prose states no
/// default for the two attributes, and <c>CT_Path2D</c> declares <c>default="0"</c>, which taken
/// literally would divide by zero. The presets are written so too: on the attachment's 50 paths that
/// state <c>@w</c>/<c>@h</c>, 808 of the 838 command
/// arguments are numeric literals in that grid; on the 457 that state neither, 5156 of 5322 are
/// guide names, and every one of the remaining 166 is an angle rather than a coordinate.
/// </para>
/// <para>
/// <b><c>close</c> ends a subpath, not the path.</b> §20.1.9.6 says "any further lines or curves
/// that follow this element should be ignored", and read as ending the whole <c>a:path</c> it would
/// drop <c>donut</c>'s hole, <c>frame</c>'s inner rectangle and <c>mathEqual</c>'s second bar —
/// thirty-five presets state commands after a <c>close</c>. In twenty-nine of them the next command is a
/// <c>moveTo</c>, which starts the next subpath; in the six accent callouts it is a line, and Excel draws it, from where
/// the closed run began (measured).
/// </para>
/// </remarks>
internal static class ShapeOutline
{
    /// <summary>
    /// The winding rule a shape's subpaths are filled under.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>FS-19 states no rule, so this is a documented fallback — FS-19 OPEN-32.</b> §2.4 says a
    /// path with <c>fill</c> other than <c>none</c> "contributes to the fill" and stops there, and
    /// FS-08 §3.1 offers both of the IR's two.
    /// </para>
    /// <para>
    /// <b>Nonzero, argued from the attachment rather than guessed.</b> Of the two rules the IR has,
    /// only nonzero draws every definition the way its own geometry implies. The presets
    /// that punch a hole do it by winding the inner run the other way — <c>donut</c>'s two rings
    /// sweep <c>cd4</c> from opposite starts — and both rules honour an opposite-wound hole. What
    /// separates them is <c>cloudCallout</c>, whose fifth path holds eleven same-wound
    /// <c>moveTo</c> runs with no <c>close</c> at all: under nonzero the overlapping puffs union
    /// into one cloud, and under even-odd every overlap cancels into a hole. One rule draws a
    /// cloud and the other draws a lattice, and nothing in the file marks which was meant, so the
    /// rule that leaves the definitions' own overlaps alone is the one taken.
    /// </para>
    /// </remarks>
    internal const IrFillRule FillRule = IrFillRule.Nonzero;

    /// <summary>
    /// Builds the outline of a preset geometry in a local box.
    /// </summary>
    /// <param name="prst">The <c>a:prstGeom/@prst</c> value.</param>
    /// <param name="width">The box's width, in points.</param>
    /// <param name="height">The box's height, in points.</param>
    /// <param name="adjustOverrides">
    /// The shape's own <c>a:avLst</c> by name, or <see langword="null"/> for none (FS-19 §2.3 rule 2).
    /// </param>
    /// <param name="subpaths">The outline, or empty on a refusal or a miss.</param>
    /// <param name="refusal">The refusal, or <see langword="null"/> when nothing refused.</param>
    /// <returns>
    /// <see langword="false"/> when no preset has this name — with <paramref name="refusal"/>
    /// <see langword="null"/>, because FS-19 §2.1's honest flag is the specified behaviour there
    /// rather than an evaluation failure — or when a guide refused the shape.
    /// </returns>
    internal static bool TryBuildPreset(
        string prst,
        double width,
        double height,
        IReadOnlyDictionary<string, double>? adjustOverrides,
        out ImmutableArray<ShapeSubpath> subpaths,
        out GeometryRefusal? refusal)
    {
        ArgumentNullException.ThrowIfNull(prst);

        subpaths = [];
        refusal = null;

        if (!PresetGeometryTable.TryGet(prst, out PresetGeometryDefinition? definition))
        {
            // The painter records F-LAY-shape-geometry-other, unsupported, W4201 with the
            // preset named, and the frame's text body still draws (FS-19 §2.1).
            return false;
        }

        return TryBuild(definition, width, height, adjustOverrides, out subpaths, out refusal);
    }

    /// <summary>
    /// Builds the outline of any geometry definition — a preset's or a custom one's — in a local box.
    /// </summary>
    /// <param name="definition">The definition. <see cref="CustomGeometry"/> supplies the custom case.</param>
    /// <param name="width">The box's width, in points.</param>
    /// <param name="height">The box's height, in points.</param>
    /// <param name="adjustOverrides">The shape's own <c>a:avLst</c> by name, or <see langword="null"/>.</param>
    /// <param name="subpaths">The outline, or empty on a refusal.</param>
    /// <param name="refusal">The refusal, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when the whole definition evaluated.</returns>
    /// <remarks>
    /// <para>
    /// FS-19 §2.3 rule 6: <c>custGeom</c> is evaluated by this same machinery, so there is one
    /// evaluator and one flattening in the engine rather than a preset path and a custom one that
    /// could drift.
    /// </para>
    /// <para>
    /// <b>A box that has lost a side holds the outline of a square on the other one, pressed flat</b> (FS-19
    /// §10.1, measured on every preset of the table, without a height and without a width).
    /// </para>
    /// </remarks>
    internal static bool TryBuild(
        PresetGeometryDefinition definition,
        double width,
        double height,
        IReadOnlyDictionary<string, double>? adjustOverrides,
        out ImmutableArray<ShapeSubpath> subpaths,
        [NotNullWhen(false)] out GeometryRefusal? refusal)
    {
        ArgumentNullException.ThrowIfNull(definition);

        subpaths = [];

        (double w, double h) = Square(width, height);
        if (!GeometryGuideEvaluator.TryEvaluate(
            definition,
            w * definition.UnitsPerPoint,
            h * definition.UnitsPerPoint,
            adjustOverrides,
            out GeometryGuideEvaluator? guides,
            out refusal,
            flat: IsFlat(width, height)))
        {
            return false;
        }

        ImmutableArray<ShapeSubpath>.Builder built = ImmutableArray.CreateBuilder<ShapeSubpath>();
        foreach (GeometryPath path in definition.Paths)
        {
            if (!TryPath(definition, path, guides, w, h, out ShapeSubpath? one, out refusal))
            {
                subpaths = [];
                return false;
            }

            // FS-19 §2.4 and the WI's own rule: a path that draws nothing yields no subpath. A lone
            // moveTo is the case — it establishes a current point and draws no ink — and an IR op
            // over one M would be a fill of nothing and a stroke of nothing.
            if (one is not null)
            {
                built.Add(one);
            }
        }

        subpaths = built.ToImmutable();
        if (IsFlat(width, height))
        {
            subpaths = PathTransform.Apply(subpaths, new ShapeTransform(width / w, 0.0, 0.0, height / h, 0.0, 0.0));
        }

        refusal = null;
        return true;
    }

    /// <summary>Whether a box has lost one of its two sides (FS-19 §10.1).</summary>
    private static bool IsFlat(double width, double height) => (width == 0.0 && height > 0.0) || (height == 0.0 && width > 0.0);

    /// <summary>The box the guides of a definition are read in: the box itself, or for a flat one the square on its side.</summary>
    private static (double Width, double Height) Square(double width, double height) =>
        IsFlat(width, height) ? (width + height, width + height) : (width, height);

    /// <summary>
    /// Evaluates one <c>a:path</c>'s text-rectangle-free geometry into IR segments.
    /// </summary>
    /// <returns>
    /// <see langword="false"/> on a refusal. On success <paramref name="subpath"/> is the path, or
    /// <see langword="null"/> when it draws nothing.
    /// </returns>
    private static bool TryPath(
        PresetGeometryDefinition definition,
        GeometryPath path,
        GeometryGuideEvaluator guides,
        double boxWidth,
        double boxHeight,
        out ShapeSubpath? subpath,
        [NotNullWhen(false)] out GeometryRefusal? refusal)
    {
        subpath = null;
        refusal = null;

        // A path with no commands draws nothing and yields no subpath — the same rule a lone moveTo
        // takes. The markup admits one: §20.1.9.15's fragment gives CT_Path2D an xsd:choice with
        // minOccurs="0". IsDefaultOrEmpty rather than IsEmpty, because the DTO a custGeom arrives in
        // can carry an uninitialised array.
        if (path.Commands.IsDefaultOrEmpty)
        {
            return true;
        }

        // A declared grid scales onto the box; no declared grid is the shape system, which the guides
        // are already in.
        double sx = path.Width > 0 ? boxWidth / path.Width : 1.0 / definition.UnitsPerPoint;
        double sy = path.Height > 0 ? boxHeight / path.Height : 1.0 / definition.UnitsPerPoint;

        ImmutableArray<IrPathSeg>.Builder segments = ImmutableArray.CreateBuilder<IrPathSeg>();
        double x = 0.0;
        double y = 0.0;
        double startX = 0.0;
        double startY = 0.0;
        bool drew = false;

        for (int i = 0; i < path.Commands.Length; i++)
        {
            GeometryPathCommand command = path.Commands[i];
            string where = FormattableString.Invariant($"{definition.Name} path command {i} ({command.Command})");

            // FS-19 §2.3 rule 7's malformed-path cases, screened here rather than at the seam that
            // built the definition: a custGeom's pathLst is the file's own content, so they are
            // refusals rather than exceptions (FS-12 §4). Both run before the walk below, which
            // indexes the arguments the command declares. TryArity rather than Arity, because a
            // command outside the six leaves by the same door as everything else here.
            if (!GeometryPathCommand.TryArity(command.Command, out int declared))
            {
                refusal = GeometryRefusal.MalformedPath(
                    where,
                    FormattableString.Invariant($"'{command.Command}' is not one of the six path commands"));
                return false;
            }

            if (command.Args.Length != declared)
            {
                refusal = GeometryRefusal.MalformedPath(
                    where,
                    FormattableString.Invariant(
                        $"it carries {command.Args.Length} argument(s) and its element admits {declared}"));
                return false;
            }

            if (i == 0 && command.Command != GeometryCommand.MoveTo)
            {
                refusal = GeometryRefusal.MalformedPath(
                    where,
                    "a path has no current point until a moveTo gives it one");
                return false;
            }

            // A close leaves the pen where its run began, and a line that follows it is a run of its own from there: the
            // bar beside the text of the six accent callouts.
            if (command.Command is not (GeometryCommand.MoveTo or GeometryCommand.Close) && segments[^1].Cmd == 'Z')
            {
                segments.Add(new IrPathSeg('M', [x, y]));
            }

            switch (command.Command)
            {
                case GeometryCommand.MoveTo:
                    {
                        if (!TryPoint(command.Args, 0, guides, where, sx, sy, out x, out y, out refusal))
                        {
                            return false;
                        }

                        startX = x;
                        startY = y;

                        segments.Add(new IrPathSeg('M', [x, y]));
                        break;
                    }

                case GeometryCommand.LnTo:
                    {
                        if (!TryPoint(command.Args, 0, guides, where, sx, sy, out x, out y, out refusal))
                        {
                            return false;
                        }

                        segments.Add(new IrPathSeg('L', [x, y]));
                        drew = true;
                        break;
                    }

                case GeometryCommand.CubicBezTo:
                    {
                        if (!TryPoint(command.Args, 0, guides, where, sx, sy, out double c1x, out double c1y, out refusal)
                            || !TryPoint(command.Args, 2, guides, where, sx, sy, out double c2x, out double c2y, out refusal)
                            || !TryPoint(command.Args, 4, guides, where, sx, sy, out x, out y, out refusal))
                        {
                            return false;
                        }

                        segments.Add(new IrPathSeg('C', [c1x, c1y, c2x, c2y, x, y]));
                        drew = true;
                        break;
                    }

                case GeometryCommand.QuadBezTo:
                    {
                        if (!TryPoint(command.Args, 0, guides, where, sx, sy, out double px, out double py, out refusal)
                            || !TryPoint(command.Args, 2, guides, where, sx, sy, out double ex, out double ey, out refusal))
                        {
                            return false;
                        }

                        // FS-19 §2.3 rule 5 / FS-06 §13 rule 3's exact identity:
                        // C1 = P0 + ⅔(P1 − P0), C2 = P2 + ⅔(P1 − P2). An identity, not an
                        // approximation, so it owes no report entry.
                        const double twoThirds = 2.0 / 3.0;
                        double c1x = x + (twoThirds * (px - x));
                        double c1y = y + (twoThirds * (py - y));
                        double c2x = ex + (twoThirds * (px - ex));
                        double c2y = ey + (twoThirds * (py - ey));

                        segments.Add(new IrPathSeg('C', [c1x, c1y, c2x, c2y, ex, ey]));
                        x = ex;
                        y = ey;
                        drew = true;
                        break;
                    }

                case GeometryCommand.ArcTo:
                    {
                        int before = segments.Count;
                        (double X, double Y)? middle = definition.ArcsAboutTheMiddle ? (boxWidth / 2.0, boxHeight / 2.0) : null;
                        if (!TryArc(command.Args, guides, where, sx, sy, middle, ref x, ref y, segments, out refusal))
                        {
                            return false;
                        }

                        // A degenerate arc — zero sweep, or both radii zero — appends nothing and
                        // leaves the pen where it was, so it is not ink and must not turn a lone M
                        // into a subpath. No preset reaches it at any swept adjust value (the
                        // arc family rewrites a zero sweep to a full turn through `?: sw11 sw11
                        // sw12`), but a custGeom can state one outright.
                        drew |= segments.Count > before;
                        break;
                    }

                case GeometryCommand.Close:
                    {
                        // FS-06 §13 rule 4 and §20.1.9.6's own note: Z draws the closing edge, so no
                        // line back to the start is emitted. An explicit L would double the edge for a
                        // stroke and change nothing for a fill.
                        //
                        // It is not ink of its own, so it does not set `drew`: a moveTo and a close
                        // enclose nothing, and a path whose only commands are those two draws as
                        // little as a lone moveTo does.
                        segments.Add(new IrPathSeg('Z', []));
                        x = startX;
                        y = startY;
                        break;
                    }

                default:
                    // Unreachable: TryArity above admits exactly the six cases enumerated here.
                    // Kept so a seventh command added to the enum refuses rather than falling
                    // through the walk.
                    refusal = GeometryRefusal.MalformedPath(
                        where,
                        FormattableString.Invariant($"'{command.Command}' is not one of the six path commands"));
                    return false;
            }
        }

        if (!drew)
        {
            return true;
        }

        subpath = new ShapeSubpath(segments.ToImmutable(), path.Fill, path.Stroke, path.ExtrusionOk);
        return true;
    }

    /// <summary>Resolves an <c>x,y</c> pair at <paramref name="offset"/> and maps it onto the box.</summary>
    private static bool TryPoint(
        ImmutableArray<string> args,
        int offset,
        GeometryGuideEvaluator guides,
        string where,
        double sx,
        double sy,
        out double x,
        out double y,
        [NotNullWhen(false)] out GeometryRefusal? refusal)
    {
        x = 0.0;
        y = 0.0;

        if (!guides.TryResolve(args[offset], where, out double rawX, out refusal)
            || !guides.TryResolve(args[offset + 1], where, out double rawY, out refusal))
        {
            return false;
        }

        x = rawX * sx;
        y = rawY * sy;

        if (!PageReach.Holds(x) || !PageReach.Holds(y))
        {
            refusal = GeometryRefusal.NotFinite($"the point at {where}");
            return false;
        }

        return true;
    }

    /// <summary>The parameter of an ellipse's point on the ray at an angle, in the same quadrant and turn.</summary>
    private static double Parameter(double angle, double wr, double hr)
    {
        double sin = DegreeTrig.Sin(angle);
        double cos = DegreeTrig.Cos(angle);
        if (Math.Abs(wr) == Math.Abs(hr) || wr == 0.0 || hr == 0.0 || sin == 0.0 || cos == 0.0)
        {
            return angle;
        }

        double parameter = DegreeTrig.Atan2(Math.Abs(wr) * sin, Math.Abs(hr) * cos);
        return parameter + (DegreeTrig.FullTurn * Math.Round((angle - parameter) / DegreeTrig.FullTurn));
    }

    /// <summary>
    /// Flattens one <c>arcTo</c> into cubics of at most a quarter turn each, from the current point.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The centre is derived, not stated.</b> §20.1.9.4: "This start angle is locked to the last
    /// known pen position in the shape path. Thus guaranteeing a continuos shape path." So the
    /// current point is the ellipse's point at parameter <c>stAng</c> and the centre follows from
    /// it — <c>centre = P − (wR·cos stAng, hR·sin stAng)</c>. Nothing in the markup names a centre.
    /// </para>
    /// <para>
    /// <b>The angles are those of rays from the centre</b> (measured, FS-19 §2.3 rule 4): the arc begins where the
    /// ray at <c>stAng</c> meets the ellipse and ends where the one at <c>stAng + swAng</c> does, both in the grid
    /// the path is written in, before it is stretched over the shape. The arithmetic below wants the ellipse's
    /// parameter, so each is turned into it by <see cref="Parameter"/>. The two are one number wherever
    /// <c>wR = hR</c>, and at every quarter turn.
    /// </para>
    /// <para>
    /// <b>Flattened per FS-05 §3.3, which FS-19 §2.3 rule 4 cites rather than restates:</b> pieces
    /// of at most 90°, each a cubic with control legs of <c>k = 4/3·tan(θ/4)</c> along the
    /// tangents. One arc flattening exists in this engine and this is a caller of it, not a second
    /// copy.
    /// </para>
    /// <para>
    /// <b>A <c>middle</c> is the centre of the ellipse,</b> for the round text warps alone
    /// (<see cref="PresetGeometryDefinition.ArcsAboutTheMiddle"/>): the pen is moved to where the arc begins about it, and the
    /// angles are the ellipse's parameter as they are.
    /// </para>
    /// </remarks>
    private static bool TryArc(
        ImmutableArray<string> args,
        GeometryGuideEvaluator guides,
        string where,
        double sx,
        double sy,
        (double X, double Y)? middle,
        ref double x,
        ref double y,
        ImmutableArray<IrPathSeg>.Builder segments,
        [NotNullWhen(false)] out GeometryRefusal? refusal)
    {
        // CT_Path2DArcTo's declared order: wR, hR, stAng, swAng.
        if (!guides.TryResolve(args[0], where, out double wr, out refusal)
            || !guides.TryResolve(args[1], where, out double hr, out refusal)
            || !guides.TryResolve(args[2], where, out double startAngle, out refusal)
            || !guides.TryResolve(args[3], where, out double sweepAngle, out refusal))
        {
            return false;
        }

        // The radii are coordinates and scale with their own axis; the angles are those of the path's own grid.
        double rx = wr * sx;
        double ry = hr * sy;

        double endAngle = middle is null ? Parameter(startAngle + sweepAngle, wr, hr) : startAngle + sweepAngle;
        startAngle = middle is null ? Parameter(startAngle, wr, hr) : startAngle;

        double cosStart = DegreeTrig.Cos(startAngle);
        double sinStart = DegreeTrig.Sin(startAngle);
        if (middle is (double acrossBox, double downBox))
        {
            x = acrossBox + (rx * cosStart);
            y = downBox + (ry * sinStart);
            segments[^1] = new IrPathSeg('M', [x, y]);
        }

        double centreX = x - (rx * cosStart);
        double centreY = y - (ry * sinStart);

        if (!PageReach.Holds(centreX) || !PageReach.Holds(centreY))
        {
            refusal = GeometryRefusal.NotFinite($"the arc centre at {where}");
            return false;
        }

        // A degenerate radius draws no arc and leaves the pen where it was: there is no ellipse to
        // sweep, and inventing a line to somewhere would be geometry no file asked for.
        if (rx == 0.0 && ry == 0.0)
        {
            return true;
        }

        // ST_AdjAngle is a union of ST_Angle and a guide name, and ST_Angle restricts to
        // xsd:int (§20.1.10.1, §20.1.10.3) — so a sweep outside that range is outside what the
        // attribute's own type admits, and a guide that computed one has computed something the
        // markup could not have stated. Refused rather than clamped, and refused here rather than
        // in PieceCount so that the bound is checked before a double is narrowed to an int.
        if (Math.Abs(sweepAngle) > int.MaxValue)
        {
            refusal = GeometryRefusal.NotFinite(
                $"the arc sweep at {where} is outside ST_Angle's xsd:int range");
            return false;
        }

        sweepAngle = endAngle - startAngle;
        int pieces = PieceCount(sweepAngle);
        if (pieces == 0)
        {
            return true;
        }

        double piece = sweepAngle / pieces;
        double angle = startAngle;

        for (int p = 0; p < pieces; p++)
        {
            double next = p == pieces - 1 ? endAngle : angle + piece;

            // k = 4/3 · tan(θ/4), θ the piece's own sweep, in the 60000ths of a degree DegreeTrig
            // takes. k carries θ's sign, which is what makes one formula serve both directions: a
            // negative sweep gives a negative k, and the control legs then run backwards along the
            // increasing-parameter tangent — counter-clockwise, as the file asked.
            double quarterSweep = (next - angle) / 4.0;
            double k = 4.0 / 3.0 * DegreeTrig.Tan(quarterSweep);

            double cosA = DegreeTrig.Cos(angle);
            double sinA = DegreeTrig.Sin(angle);
            double cosB = DegreeTrig.Cos(next);
            double sinB = DegreeTrig.Sin(next);

            // The tangent to (rx·cos t, ry·sin t) is (−rx·sin t, ry·cos t), so the two control
            // points sit k of that away from each endpoint, forward at the start and backward at
            // the end.
            double x0 = centreX + (rx * cosA);
            double y0 = centreY + (ry * sinA);
            double x3 = centreX + (rx * cosB);
            double y3 = centreY + (ry * sinB);

            double c1x = x0 - (k * rx * sinA);
            double c1y = y0 + (k * ry * cosA);
            double c2x = x3 + (k * rx * sinB);
            double c2y = y3 - (k * ry * cosB);

            if (!PageReach.Holds(c1x) || !PageReach.Holds(c1y)
                || !PageReach.Holds(c2x) || !PageReach.Holds(c2y)
                || !PageReach.Holds(x3) || !PageReach.Holds(y3))
            {
                refusal = GeometryRefusal.NotFinite($"an arc piece at {where}");
                return false;
            }

            segments.Add(new IrPathSeg('C', [c1x, c1y, c2x, c2y, x3, y3]));
            angle = next;
            x = x3;
            y = y3;
        }

        return true;
    }

    /// <summary>
    /// How many cubics a sweep is flattened into — <c>ceil(|swAng| / 90°)</c>, so no piece exceeds
    /// a quarter turn (FS-05 §3.3, FS-19 §2.3 rule 4).
    /// </summary>
    /// <param name="sweepAngle">
    /// The sweep, in 60000ths of a degree, signed, and within <c>ST_Angle</c>'s <c>xsd:int</c>
    /// range — the caller refuses anything wider before narrowing it.
    /// </param>
    /// <returns>The piece count; <c>0</c> for a zero sweep, which draws nothing.</returns>
    /// <remarks>
    /// Integer arithmetic on the ceiling rather than <c>Math.Ceiling</c> of a quotient: the count
    /// decides how many segments the IR carries, so it must be the same number on every platform
    /// and not a value one rounding away from being one more (FS-00 §3 R4).
    /// </remarks>
    internal static int PieceCount(double sweepAngle)
    {
        double magnitude = Math.Abs(sweepAngle);
        if (magnitude == 0.0 || !double.IsFinite(magnitude))
        {
            return 0;
        }

        // A full turn is 21600000 and a quarter 5400000, so the largest legal sweep gives four.
        // A sweep past a full turn is not clamped — it draws the extra winding the file asked for,
        // which for a nonzero fill is not the same picture as one turn.
        double quarters = magnitude / DegreeTrig.QuarterTurn;
        int whole = (int)quarters;

        // A non-zero magnitude makes `quarters` positive, so this yields at least one piece
        // without a floor: a sweep of a single 60000th of a degree is one very short cubic.
        return quarters > whole ? whole + 1 : whole;
    }

    /// <summary>
    /// The text rectangle of a definition in a local box — FS-19 §7.1's second arm.
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="width">The box's width, in points.</param>
    /// <param name="height">The box's height, in points.</param>
    /// <param name="adjustOverrides">The shape's own <c>a:avLst</c> by name, or <see langword="null"/>.</param>
    /// <param name="rect">The rectangle, or <see cref="IrRect"/>'s default on a miss or a refusal.</param>
    /// <param name="refusal">The refusal, or <see langword="null"/>.</param>
    /// <returns><see langword="false"/> when a side could not be evaluated or lies out of reach of any page.</returns>
    /// <remarks>
    /// <para>
    /// The guide expressions are in the shape coordinate system like any other, so no path grid
    /// applies — <c>a:rect</c> is a sibling of <c>pathLst</c>, not a child of a path.
    /// </para>
    /// <para>
    /// <b>A definition that states no <c>a:rect</c> has the empty one at its top left corner</b>, and its text stands
    /// about that corner (FS-19 §7.1, measured on presets and on a geometry of the file's own). §20.1.9.22 says "The
    /// default for this rectangle is the bounding box for the shape", which is not what Excel prints.
    /// </para>
    /// <para>
    /// <b>This evaluates the guides again.</b> A frame that needs both an outline and a text
    /// rectangle — a text box with a preset geometry — pays for two passes over the same
    /// <c>gdLst</c>, which for most presets is under forty formulas. Left that way
    /// because the alternative is a signature that hands a <see cref="GeometryGuideEvaluator"/>
    /// back out of <see cref="TryBuild"/>, and no caller exists yet to say which shape it wants;
    /// a caller that minds can evaluate once itself and read the rect off the evaluator, since
    /// both are <see langword="internal"/> to this assembly.
    /// </para>
    /// </remarks>
    internal static bool TryTextRect(
        PresetGeometryDefinition definition,
        double width,
        double height,
        IReadOnlyDictionary<string, double>? adjustOverrides,
        out IrRect rect,
        out GeometryRefusal? refusal)
    {
        ArgumentNullException.ThrowIfNull(definition);

        rect = new IrRect(0.0, 0.0, 0.0, 0.0);
        refusal = null;

        if (definition.TextRect is not GeometryTextRect stated)
        {
            return true;
        }

        if (!GeometryGuideEvaluator.TryEvaluate(
            definition,
            width * definition.UnitsPerPoint,
            height * definition.UnitsPerPoint,
            adjustOverrides,
            out GeometryGuideEvaluator? guides,
            out refusal,
            flat: IsFlat(width, height)))
        {
            return false;
        }

        string where = $"{definition.Name} a:rect";
        if (!guides.TryResolve(stated.Left, where, out double l, out refusal)
            || !guides.TryResolve(stated.Top, where, out double t, out refusal)
            || !guides.TryResolve(stated.Right, where, out double r, out refusal)
            || !guides.TryResolve(stated.Bottom, where, out double b, out refusal))
        {
            return false;
        }

        l /= definition.UnitsPerPoint;
        t /= definition.UnitsPerPoint;
        r /= definition.UnitsPerPoint;
        b /= definition.UnitsPerPoint;

        // The four sides are coordinates like the points of the outline, and held to the same reach.
        if (!PageReach.Holds(l) || !PageReach.Holds(t) || !PageReach.Holds(r) || !PageReach.Holds(b))
        {
            refusal = GeometryRefusal.NotFinite(where);
            return false;
        }

        rect = new IrRect(l, t, r - l, b - t);
        return true;
    }
}
