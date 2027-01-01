using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// FS-19 §3's shape transform: a 2×3 affine in binary64 that takes a shape's local box to where it
/// sits on the page, carrying <c>@flipH</c>, <c>@flipV</c>, <c>@rot</c> and a group's child space.
/// </summary>
/// <param name="A">The <c>x → x</c> coefficient.</param>
/// <param name="B">The <c>x → y</c> coefficient.</param>
/// <param name="C">The <c>y → x</c> coefficient.</param>
/// <param name="D">The <c>y → y</c> coefficient.</param>
/// <param name="E">The <c>x</c> translation.</param>
/// <param name="F">The <c>y</c> translation.</param>
/// <remarks>
/// <para>
/// <b>A transform, because the IR has none.</b> FS-08 §3.2 gives the IR no transform op, so
/// everything a file states as a rotation or a flip has to be baked into coordinates before it
/// reaches <c>fillPath</c>/<c>strokePath</c> (FS-19 §2.4). This type is where that baking is
/// expressed once; <see cref="PathTransform"/> applies it.
/// </para>
/// <para>
/// <b>Row-vector convention:</b> <c>(x, y) → (A·x + C·y + E, B·x + D·y + F)</c>, the same six
/// numbers and the same order as PDF's <c>cm</c> and SVG's <c>matrix()</c>. Stated because the
/// other convention transposes <see cref="B"/> and <see cref="C"/> and the two agree on every
/// example that happens to be symmetric.
/// </para>
/// <para>
/// <b>Clockwise-positive rotation about a top-left origin</b> (FS-00 §6; ECMA-376 Part 1
/// §20.1.10.3: "Positive angles are clockwise (i.e., towards the positive y axis)"). With <c>+y</c>
/// downward that makes the rotation matrix <c>[cos, sin; −sin, cos]</c> — the transpose of the
/// textbook counter-clockwise one — and it is why every angle here goes through
/// <see cref="DegreeTrig"/> rather than through <c>Math.Sin</c> (FS-19 §2.3 rule 8).
/// </para>
/// </remarks>
internal readonly record struct ShapeTransform(double A, double B, double C, double D, double E, double F)
{
    /// <summary>The largest coordinate <c>ST_Coordinate</c> admits, and an offset and an extent add up.</summary>
    private const double FarthestEmu = 2.0 * long.MaxValue;

    /// <summary>The transform that changes nothing.</summary>
    internal static ShapeTransform Identity { get; } = new(1.0, 0.0, 0.0, 1.0, 0.0, 0.0);

    /// <summary>
    /// Places a shape's local box — <c>(0, 0, w, h)</c> — at <paramref name="frame"/>, with no
    /// rotation and no flip.
    /// </summary>
    /// <param name="frame">Where the frame is, in points (FS-03 §14's <c>frameRect</c>).</param>
    /// <returns>The translation.</returns>
    /// <remarks>
    /// A translation and not a scale: the geometry is already evaluated at the frame's own width and
    /// height (see <see cref="GeometryGuideEvaluator"/>), so scaling here would apply the box twice.
    /// </remarks>
    internal static ShapeTransform Box(IrRect frame) =>
        new(1.0, 0.0, 0.0, 1.0, frame.X, frame.Y);

    /// <summary>
    /// Mirrors about a box's centre on the stated axes — FS-19 §3's <c>@flipH</c>/<c>@flipV</c>.
    /// </summary>
    /// <param name="flipH"><c>@flipH</c>: mirror horizontally.</param>
    /// <param name="flipV"><c>@flipV</c>: mirror vertically.</param>
    /// <param name="box">The box whose centre the mirror runs through, in the space being mirrored.</param>
    /// <returns>The mirror, or <see cref="Identity"/> when neither axis is flipped.</returns>
    /// <remarks>
    /// §20.1.7.6, quoted: "When true, this attribute defines that the shape is flipped horizontally
    /// about the center of its bounding box." The centre, not the origin — a mirror about the origin
    /// would move the shape off its own frame.
    /// </remarks>
    internal static ShapeTransform Flip(bool flipH, bool flipV, IrRect box)
    {
        if (!flipH && !flipV)
        {
            return Identity;
        }

        double cx = box.X + (box.W / 2.0);
        double cy = box.Y + (box.H / 2.0);

        double a = flipH ? -1.0 : 1.0;
        double d = flipV ? -1.0 : 1.0;

        // x' = cx − (x − cx) = −x + 2cx when mirrored, x otherwise.
        return new ShapeTransform(a, 0.0, 0.0, d, flipH ? 2.0 * cx : 0.0, flipV ? 2.0 * cy : 0.0);
    }

    /// <summary>
    /// Rotates about a box's centre — FS-19 §3's <c>@rot</c>.
    /// </summary>
    /// <param name="sixtyThousandthsOfADegree"><c>@rot</c>, clockwise-positive (§20.1.10.3).</param>
    /// <param name="box">The box whose centre the rotation is about, in the space being rotated.</param>
    /// <returns>The rotation, or <see cref="Identity"/> for a zero angle.</returns>
    internal static ShapeTransform Rotate(double sixtyThousandthsOfADegree, IrRect box)
    {
        if (sixtyThousandthsOfADegree == 0.0)
        {
            return Identity;
        }

        double cos = DegreeTrig.Cos(sixtyThousandthsOfADegree);
        double sin = DegreeTrig.Sin(sixtyThousandthsOfADegree);

        double cx = box.X + (box.W / 2.0);
        double cy = box.Y + (box.H / 2.0);

        // Translate the centre to the origin, rotate, translate back — folded into the six
        // coefficients so a coordinate takes one multiply-add pair rather than three.
        return new ShapeTransform(
            cos,
            sin,
            -sin,
            cos,
            cx - (cx * cos) + (cy * sin),
            cy - (cx * sin) - (cy * cos));
    }

    /// <summary>
    /// A group's child space — FS-19 §9.1's <c>chOff</c>/<c>chExt</c> → the group's own box.
    /// </summary>
    /// <param name="childOffset">
    /// <c>a:chOff</c> and <c>a:chExt</c> as a rectangle: where the members' coordinates start and
    /// how wide that space is, in the group's own authoring units.
    /// </param>
    /// <param name="groupBox"><c>a:off</c>/<c>a:ext</c> — the group's box in its parent's space.</param>
    /// <param name="transform">The mapping, or <see cref="Identity"/> on a degenerate child space.</param>
    /// <returns>
    /// <see langword="false"/> when the scale of either side is not a finite number, and when the
    /// mapping takes a member farther than <see cref="PageReach.FarthestPt"/>: FS-19 §9.1 makes the
    /// group and its members <c>skipped</c> with W4211.
    /// </returns>
    /// <remarks>
    /// FS-19 §9.1's two lines, verbatim:
    /// <c>x_group = off.x + (x_child − chOff.x) × (ext.cx / chExt.cx)</c> and the same in y. Along a
    /// <c>chExt</c> side of nought the members keep their own size, one EMU for one: that is how Excel
    /// prints a group of level lines.
    /// </remarks>
    internal static bool TryChildSpace(
        IrRect childOffset,
        IrRect groupBox,
        out ShapeTransform transform)
    {
        transform = Identity;

        double sx = childOffset.W == 0.0 ? 1.0 / AnchorGeometry.EmuPerPoint : groupBox.W / childOffset.W;
        double sy = childOffset.H == 0.0 ? 1.0 / AnchorGeometry.EmuPerPoint : groupBox.H / childOffset.H;

        ShapeTransform mapped = new(
            sx,
            0.0,
            0.0,
            sy,
            groupBox.X - (childOffset.X * sx),
            groupBox.Y - (childOffset.Y * sy));

        // Asked of the farthest place a member can state, so that a group whose child space is one unit wide,
        // in a group whose child space is, takes nothing off to where no page can say it is. An infinity and a
        // NaN, which a degenerate box makes, are no place either.
        if (!PageReach.Holds(sx * FarthestEmu)
            || !PageReach.Holds(sy * FarthestEmu)
            || !PageReach.Holds(mapped.E)
            || !PageReach.Holds(mapped.F))
        {
            return false;
        }

        transform = mapped;
        return true;
    }

    /// <summary>
    /// FS-19 §3's own composition for one frame: <b>flip, then rotate</b>, then place at the box.
    /// </summary>
    /// <param name="frame">The frame box, in points.</param>
    /// <param name="flipH"><c>@flipH</c>.</param>
    /// <param name="flipV"><c>@flipV</c>.</param>
    /// <param name="rotation"><c>@rot</c>, in 60000ths of a degree.</param>
    /// <returns>The transform from the shape's local box to the page.</returns>
    /// <remarks>
    /// <para>
    /// <b>The order is measured, at right angles and at others</b> (FS-19 §3). §20.1.7.6 states both operations — a
    /// flip "about the center of its bounding box", a rotation in <c>ST_Angle</c>'s units — and no order for
    /// their composition.
    /// </para>
    /// <para>
    /// The flip and the rotation are both about the local box's centre, so they are composed in
    /// local space and the placement translation is applied last. Doing it the other way would need
    /// the frame's page centre in two places.
    /// </para>
    /// </remarks>
    internal static ShapeTransform ForFrame(IrRect frame, bool flipH, bool flipV, double rotation)
    {
        IrRect local = new(0.0, 0.0, frame.W, frame.H);
        ShapeTransform flip = Flip(flipH, flipV, local);
        ShapeTransform rotate = Rotate(rotation, local);

        // Compose(outer, inner) applies inner first, so this reads "flip, then rotate, then place".
        return Compose(Box(frame), Compose(rotate, flip));
    }

    /// <summary>
    /// Composes two transforms: <paramref name="inner"/> is applied first.
    /// </summary>
    /// <param name="outer">The transform applied second.</param>
    /// <param name="inner">The transform applied first.</param>
    /// <returns><c>outer ∘ inner</c>.</returns>
    /// <remarks>
    /// The argument order reads the way the mathematics is written rather than the way the steps
    /// happen, which is the convention every graphics stack under this one uses. FS-19 §3's "child
    /// space → group box, then the group's own flip and rotation" is therefore
    /// <c>Compose(groupOwn, childSpace)</c>, and §9.1's recursion through nested groups is this
    /// method applied once per level.
    /// </remarks>
    internal static ShapeTransform Compose(ShapeTransform outer, ShapeTransform inner) => new(
        (inner.A * outer.A) + (inner.B * outer.C),
        (inner.A * outer.B) + (inner.B * outer.D),
        (inner.C * outer.A) + (inner.D * outer.C),
        (inner.C * outer.B) + (inner.D * outer.D),
        (inner.E * outer.A) + (inner.F * outer.C) + outer.E,
        (inner.E * outer.B) + (inner.F * outer.D) + outer.F);

    /// <summary>The transform that takes everything back.</summary>
    /// <returns>The inverse, or <see langword="null"/> where this one leaves no area or no finite number.</returns>
    internal ShapeTransform? Inverse()
    {
        double determinant = (A * D) - (B * C);
        var back = new ShapeTransform(
            D / determinant,
            -B / determinant,
            -C / determinant,
            A / determinant,
            ((C * F) - (D * E)) / determinant,
            ((B * E) - (A * F)) / determinant);

        // A sum of numbers is finite only when each of them is.
        return determinant != 0.0
            && double.IsFinite(Math.Abs(back.A) + Math.Abs(back.B) + Math.Abs(back.C) + Math.Abs(back.D) + Math.Abs(back.E) + Math.Abs(back.F))
                ? back
                : null;
    }

    /// <summary>Maps one point.</summary>
    /// <param name="x">The abscissa.</param>
    /// <param name="y">The ordinate.</param>
    /// <returns>The mapped point.</returns>
    internal (double X, double Y) Apply(double x, double y) =>
        ((A * x) + (C * y) + E, (B * x) + (D * y) + F);
}
