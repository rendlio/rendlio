using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// How far from a page anything may lie that is drawn (FS-19 §9.1).
/// </summary>
/// <remarks>
/// The farthest a file can state a place is 7.3 × 10^14 pt, but a group multiplies what its members state, a
/// group in a group multiplies that, and a guide formula multiplies as often as it likes. What passes the bound
/// is refused where it is computed, so that whatever is still added to it on the way to a page stays inside
/// FS-08 §7's (<see cref="IrValidator.MaxMagnitudePt"/>).
/// </remarks>
internal static class PageReach
{
    /// <summary>The bound: 10^30 points.</summary>
    internal const double FarthestPt = 1e30;

    /// <summary>Whether a coordinate can be drawn: a number, and no farther away than <see cref="FarthestPt"/>.</summary>
    /// <param name="pt">The coordinate or length, in points.</param>
    /// <returns>Whether it can.</returns>
    internal static bool Holds(double pt) => Math.Abs(pt) <= FarthestPt;
}
