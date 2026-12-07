namespace Rendlio.Layout;

/// <summary>
/// Why a shape's geometry could not be evaluated — FS-19 §2.3 rule 7's cases, named so the
/// painter's W4210 detail says which one fired.
/// </summary>
internal enum GeometryRefusalKind
{
    /// <summary>
    /// A formula or a path point references a name that is neither a built-in guide, an adjust
    /// value nor an already-evaluated guide.
    /// </summary>
    UndefinedGuide,

    /// <summary><c>*/</c> or <c>+/</c> with a divisor of zero.</summary>
    DivisionByZero,

    /// <summary><c>sqrt</c> of a negative value.</summary>
    NegativeSquareRoot,

    /// <summary>
    /// A result that is not finite — an infinity or a NaN, from <c>tan</c> at a quarter turn, from
    /// <c>at2</c> with both arguments zero, or from an overflow.
    /// </summary>
    NonFiniteResult,

    /// <summary>
    /// A formula whose operator this evaluator does not know, or which carries the wrong number of
    /// arguments for the operator it names.
    /// </summary>
    MalformedFormula,

    /// <summary>
    /// A path whose commands cannot be walked: its first command is not a <c>moveTo</c>, so it has
    /// no current point to start from (FS-19 OPEN-30), or a command carries a different number of
    /// arguments than its element admits. Only an <c>a:custGeom</c> reaches this — the preset table
    /// is screened at load, where a malformed asset throws instead.
    /// </summary>
    MalformedPath,

    /// <summary>
    /// The box the geometry was asked for is unusable — a negative side, or a corner that is not a
    /// number. A side of exactly zero is not refused: every length guide collapses to zero and the
    /// definition evaluates, so only a guide that divides by one of them refuses (FS-19 OPEN-31).
    /// </summary>
    DegenerateBox,
}

/// <summary>
/// A typed refusal: FS-19 §2.3 rule 7's "nothing is drawn in the outline, W4210 names the frame and
/// the rule, and the occurrence is <c>unsupported</c>".
/// </summary>
/// <param name="Kind">Which of rule 7's cases fired.</param>
/// <param name="Detail">
/// The rule and the offending text, for W4210's <c>{detail}</c> placeholder. FS-19 §11 wants a
/// <c>detail</c> that "names the rule that fired, not the occurrence", so this is written from the
/// evaluator's own vocabulary and carries no frame name — the painter has that.
/// </param>
/// <remarks>
/// <para>
/// <b>A value, not an exception.</b> A guide this engine cannot evaluate is a property of the file,
/// not a defect in the engine, and FS-19 §2.3 rule 7 gives it a specified outcome: the outline is
/// dropped, the frame's text body still draws, and the report carries a warning. An exception would
/// make that outcome the caller's problem to reconstruct and would put a stack unwind on a path a
/// hostile file can reach at will (FS-12 §4).
/// </para>
/// <para>
/// <b>Nothing is invented for it.</b> There is no clamp, no substituted default and no partial
/// outline: a refusal returns no subpaths at all. A half-evaluated shape would be a deviation whose
/// size nothing in the report could state (FS-00 §3 R2).
/// </para>
/// <para>
/// <b>This type raises no warning itself.</b> FS-19's codes belong to the painter, which holds the
/// frame's id and its <c>ReportBuilder</c>; RE-1162 phase 4a is what turns a
/// <see cref="GeometryRefusal"/> into W4210 at the moment of decision. Nothing in this phase emits.
/// </para>
/// </remarks>
internal sealed record GeometryRefusal(GeometryRefusalKind Kind, string Detail)
{
    /// <summary>A formula referenced a name nothing defines.</summary>
    /// <param name="name">The offending name.</param>
    /// <param name="where">The guide or path point that referenced it.</param>
    /// <returns>The refusal.</returns>
    internal static GeometryRefusal Undefined(string name, string where) => new(
        GeometryRefusalKind.UndefinedGuide,
        $"§2.3 rule 7: '{where}' references the undefined guide '{name}'");

    /// <summary>A division by zero.</summary>
    /// <param name="formula">The formula that divided.</param>
    /// <returns>The refusal.</returns>
    internal static GeometryRefusal DividedByZero(string formula) => new(
        GeometryRefusalKind.DivisionByZero,
        $"§2.3 rule 7: '{formula}' divides by zero");

    /// <summary>A square root of a negative value.</summary>
    /// <param name="formula">The formula.</param>
    /// <returns>The refusal.</returns>
    internal static GeometryRefusal NegativeRoot(string formula) => new(
        GeometryRefusalKind.NegativeSquareRoot,
        $"§2.3 rule 7: '{formula}' takes the square root of a negative value");

    /// <summary>A result that is not a finite number.</summary>
    /// <param name="formula">The formula.</param>
    /// <returns>The refusal.</returns>
    internal static GeometryRefusal NotFinite(string formula) => new(
        GeometryRefusalKind.NonFiniteResult,
        $"§2.3 rule 7: '{formula}' does not evaluate to a finite number");

    /// <summary>A formula this evaluator cannot read.</summary>
    /// <param name="formula">The formula.</param>
    /// <param name="why">What is wrong with it.</param>
    /// <returns>The refusal.</returns>
    internal static GeometryRefusal Malformed(string formula, string why) => new(
        GeometryRefusalKind.MalformedFormula,
        $"§2.3: '{formula}' is not a guide formula — {why}");

    /// <summary>A path this module cannot walk.</summary>
    /// <param name="where">The path command the walk stopped at.</param>
    /// <param name="why">What is wrong with it.</param>
    /// <returns>The refusal.</returns>
    internal static GeometryRefusal MalformedPath(string where, string why) => new(
        GeometryRefusalKind.MalformedPath,
        $"§2.3 rule 7: '{where}' cannot be walked — {why}");

    /// <summary>The box is degenerate or not finite.</summary>
    /// <param name="why">What is wrong with it.</param>
    /// <returns>The refusal.</returns>
    internal static GeometryRefusal BadBox(string why) => new(
        GeometryRefusalKind.DegenerateBox,
        $"§2.3 rule 3: the shape box is unusable — {why}");
}
