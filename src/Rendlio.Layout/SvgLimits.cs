namespace Rendlio.Layout;

/// <summary>
/// The four translator-scoped caps of FS-01 §2.1.1's "Limits" paragraph, resolved for one
/// translation.
/// </summary>
/// <remarks>
/// <para>These are <em>not</em> a second copy of FS-12 §5's registry and they are not read from
/// the environment. The registry's caps stand in front of this code and still apply — a
/// <c>DOCTYPE</c> refuses the part (W8009), the depth counter refuses it (W8010) and the
/// 32 767-unit string cap refuses a <c>path/@d</c> past it (W8102), all inside
/// <c>GuardedXml</c> before a single element reaches the translator. What is left over is the
/// work a <em>well-formed, in-cap</em> document can still ask for: a million-element document is
/// legal XML at depth 3, a <c>use</c> can name a subtree that names it back, and an arc split by
/// FS-01 §2.1.1's own rule multiplies one command into two dozen segments. Those four quantities
/// are known here and nowhere else, which is why they are a parameter of this front rather than a
/// row of the family-shared registry.</para>
/// <para>Every cap answers the same way: the picture takes §2.1.1's <b>not-carried</b> path —
/// no ops, one <see cref="SvgFinding"/>, and the caller draws the package's PNG blip. A limit is
/// therefore never a crash and never a silently truncated picture.</para>
/// </remarks>
/// <param name="MaxElements">
/// How many elements one SVG part may contain, counted as they are read. FS-01 §2.1.1's
/// <see cref="Defaults"/> value is two orders of magnitude above the largest icon in the
/// 35-workbook census.
/// </param>
/// <param name="MaxPathSegments">
/// How many <see cref="Rendlio.Ir.IrPathSeg"/>s one picture may emit in total, across every
/// element that draws. Counted after arc splitting, which is the one construct whose segment
/// count is a function of the geometry rather than of the markup.
/// </param>
/// <param name="MaxNesting">
/// How deep the element tree may be walked. The walk itself is iterative (an explicit stack), so
/// this bounds the <em>document</em> rather than the runtime stack; a <c>use</c> expansion counts
/// against it like an ordinary child, because that is where unbounded depth actually comes from.
/// </param>
/// <param name="MaxUseInstantiations">
/// How many <c>use</c> references one picture may expand in total. A reference cycle is refused on
/// its own by the walk (§2.1.1: "Reference cycles are refused"); this cap is for the acyclic case
/// that still explodes — <c>use</c> of a group of <c>use</c>s, repeated, which is a DAG and not a
/// cycle.
/// </param>
internal readonly record struct SvgLimits(
    int MaxElements,
    int MaxPathSegments,
    int MaxNesting,
    int MaxUseInstantiations)
{
    /// <summary>
    /// FS-01 §2.1.1's stated defaults, sized against the census that subsection is fitted to
    /// rather than against the format's ambitions.
    /// </summary>
    /// <remarks>
    /// The census's largest part spends 19 % of the 32 767-unit string cap on its longest
    /// <c>path/@d</c>, carries no <c>use</c> at all and nests a handful of <c>g</c> deep. Each
    /// number below is far enough above that population to be unreachable by a real icon and low
    /// enough that hitting it costs a bounded amount of work.
    /// </remarks>
    internal static SvgLimits Defaults { get; } = new(
        MaxElements: 100_000,
        MaxPathSegments: 500_000,
        MaxNesting: 256,
        MaxUseInstantiations: 1_000);
}
