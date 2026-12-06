namespace Rendlio.Layout;

/// <summary>
/// The 2×3 affine map SVG's <c>transform</c> attribute and the viewport establish, in the one
/// place FS-01 §2.1.1 puts it: <b>flattened into the emitted coordinates</b>, because FS-08 §3.2's
/// IR has no transform op to carry it.
/// </summary>
/// <remarks>
/// <para>Spelled exactly as SVG 1.1 §7.4's <c>matrix(a b c d e f)</c>, so a literal in a file and
/// a field here are the same six numbers in the same order:</para>
/// <code>
/// x' = a·x + c·y + e
/// y' = b·x + d·y + f
/// </code>
/// <para><b>Flattening a cubic is exact.</b> A Bézier is an affine combination of its control
/// points, and an affine map commutes with affine combinations — so mapping the four control
/// points and mapping every point of the curve give the same curve, to the last bit the arithmetic
/// can carry. That is what makes FS-01 §2.1.1's "flattened into the emitted coordinates" a
/// <c>rendered</c> grade rather than an approximation, and it is why the only construct whose
/// accuracy depends on the CTM is the arc — which is a circle before it is a cubic, and which
/// <see cref="SvgArcs"/> therefore splits against a bound measured in <em>final</em> space.</para>
/// </remarks>
/// <param name="A">The x-scale term: <c>x'</c>'s coefficient on <c>x</c>.</param>
/// <param name="B">The y-shear term: <c>y'</c>'s coefficient on <c>x</c>.</param>
/// <param name="C">The x-shear term: <c>x'</c>'s coefficient on <c>y</c>.</param>
/// <param name="D">The y-scale term: <c>y'</c>'s coefficient on <c>y</c>.</param>
/// <param name="E">The x translation, pt once the viewport transform is in the chain.</param>
/// <param name="F">The y translation, pt once the viewport transform is in the chain.</param>
internal readonly record struct SvgAffine(double A, double B, double C, double D, double E, double F)
{
    /// <summary>The identity map.</summary>
    internal static SvgAffine Identity { get; } = new(1, 0, 0, 1, 0, 0);

    /// <summary>A pure translation.</summary>
    /// <param name="tx">The x offset.</param>
    /// <param name="ty">The y offset.</param>
    /// <returns>The map.</returns>
    internal static SvgAffine Translate(double tx, double ty) => new(1, 0, 0, 1, tx, ty);

    /// <summary>A scale about the origin.</summary>
    /// <param name="sx">The x factor.</param>
    /// <param name="sy">The y factor.</param>
    /// <returns>The map.</returns>
    internal static SvgAffine Scale(double sx, double sy) => new(sx, 0, 0, sy, 0, 0);

    /// <summary>
    /// Composes two maps so that applying the result is applying <paramref name="outer"/> to the
    /// result of <paramref name="inner"/> — which is what "composed left to right" means for a
    /// <c>transform</c> list, and what nesting a <c>g</c> inside another does.
    /// </summary>
    /// <param name="outer">The map applied second (the parent's CTM, or the earlier list entry).</param>
    /// <param name="inner">The map applied first (the child's own, or the later list entry).</param>
    /// <returns>The composed map.</returns>
    internal static SvgAffine Concat(SvgAffine outer, SvgAffine inner) => new(
        A: (outer.A * inner.A) + (outer.C * inner.B),
        B: (outer.B * inner.A) + (outer.D * inner.B),
        C: (outer.A * inner.C) + (outer.C * inner.D),
        D: (outer.B * inner.C) + (outer.D * inner.D),
        E: (outer.A * inner.E) + (outer.C * inner.F) + outer.E,
        F: (outer.B * inner.E) + (outer.D * inner.F) + outer.F);

    /// <summary>Maps one point.</summary>
    /// <param name="x">The x coordinate in this map's source space.</param>
    /// <param name="y">The y coordinate in this map's source space.</param>
    /// <returns>The mapped point.</returns>
    internal (double X, double Y) Apply(double x, double y) =>
        ((A * x) + (C * y) + E, (B * x) + (D * y) + F);

    /// <summary>The determinant of the 2×2 linear part — the signed area scale.</summary>
    /// <returns>The determinant.</returns>
    internal double Determinant() => (A * D) - (B * C);

    /// <summary>
    /// The two singular values of the 2×2 linear part, largest first: the most and least this map
    /// can stretch a unit vector.
    /// </summary>
    /// <remarks>
    /// <para>Both FS-01 §2.1.1 rules that need a "scale" out of a general affine are stated in
    /// terms of these rather than of <c>a</c> and <c>d</c>, because <c>a</c> and <c>d</c> stop
    /// being the scale the moment a <c>rotate</c> or a <c>skewX</c> is in the chain: the arc rule's
    /// <c>R</c> is "<c>max(rx, ry)</c> times the larger singular value of the CTM's 2×2 linear
    /// part", and the stroke-width rule turns on whether the map's scale is <b>uniform</b>, which
    /// is σ₁ = σ₂ and nothing else.</para>
    /// <para>From the eigenvalues of <c>MᵀM</c>, which is symmetric 2×2 and has the closed form
    /// below — no iteration, and therefore nothing for FS-00 §3 R4 to be unhappy about.</para>
    /// </remarks>
    /// <returns>(σ₁, σ₂) with σ₁ ≥ σ₂ ≥ 0.</returns>
    internal (double Max, double Min) SingularValues()
    {
        double sumOfSquares = (A * A) + (B * B) + (C * C) + (D * D);
        double difference = (A * A) + (B * B) - (C * C) - (D * D);
        double cross = (A * C) + (B * D);
        double spread = Math.Sqrt((difference * difference) + (4 * cross * cross));

        // Both radicands are non-negative in exact arithmetic; the clamp is against the rounding
        // that can take (sumOfSquares - spread) a few ulps below zero for a near-singular map.
        double max = Math.Sqrt(Math.Max(0.0, (sumOfSquares + spread) / 2));
        double min = Math.Sqrt(Math.Max(0.0, (sumOfSquares - spread) / 2));
        return (max, min);
    }

    /// <summary>
    /// Whether this map scales every direction alike — the condition FS-01 §2.1.1's
    /// <c>stroke-width</c> row turns on, where a uniform scale is <c>rendered</c> and a
    /// non-uniform one is <c>approximated</c>.
    /// </summary>
    /// <remarks>
    /// Compared with a <em>relative</em> tolerance, because the quantity is a ratio: an absolute
    /// one would call a 1 000× map non-uniform for a difference that a 0.001× map would not
    /// notice. A degenerate map (σ₁ = 0 — everything collapses to a point) is uniform by this
    /// test, which is the harmless answer: nothing it strokes has a width to get wrong.
    /// </remarks>
    /// <returns>Whether the two singular values agree to within <see cref="UniformScaleTolerance"/>.</returns>
    internal bool IsUniformScale()
    {
        (double max, double min) = SingularValues();
        return max <= 0.0 || (max - min) / max <= UniformScaleTolerance;
    }

    /// <summary>
    /// The geometric mean of the two axis scales — FS-01 §2.1.1's rule for the one IR width a
    /// non-uniform CTM cannot give two of.
    /// </summary>
    /// <remarks>
    /// √(σ₁·σ₂) is √|det|, so this is the linear scale that preserves the stroked area, and it
    /// collapses to the exact scale whenever the map is uniform — which is what makes the
    /// <c>rendered</c> and <c>approximated</c> arms of that row one formula rather than two.
    /// </remarks>
    /// <returns>The mean scale; never negative.</returns>
    internal double MeanScale() => Math.Sqrt(Math.Abs(Determinant()));

    /// <summary>
    /// How far apart the two singular values may be before <see cref="IsUniformScale"/> calls the
    /// map non-uniform, as a fraction of the larger.
    /// </summary>
    /// <remarks>
    /// Loose enough to absorb the rounding in a chain of composed <c>rotate</c>/<c>translate</c>
    /// steps — each of which is uniform, and whose product must not drift into reporting a
    /// deviation that is not there — and tight enough that no deliberate non-uniform scale hides
    /// behind it: the narrowest one a file can write and still be believed is far wider than
    /// 1 part in 10⁹.
    /// </remarks>
    private const double UniformScaleTolerance = 1e-9;
}
