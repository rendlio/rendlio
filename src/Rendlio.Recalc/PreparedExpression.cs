namespace Rendlio.Recalc;

/// <summary>
/// What the engine's parser found in one cell's formula (FS-11 §4, §3.2 step 2). Strict-v1's; the
/// formatting scope reads <see cref="PreparedExpression"/> instead.
/// </summary>
/// <param name="Functions">Every function identifier the formula uses.</param>
/// <param name="HasExternalRef">The formula reaches another workbook.</param>
/// <param name="IsArrayFormula">The formula is an array formula, dynamic or legacy CSE.</param>
/// <param name="HasStructuredRef">The formula carries a structured table reference.</param>
/// <param name="EngineAst">
/// The engine's own parse, opaque to Rendlio. Whether it is a real tree or a token the shim can
/// look a cached parse up by is the shim's business and no document fixes it.
/// </param>
public sealed record ParsedFormula(
    IReadOnlyList<string> Functions,
    bool HasExternalRef,
    bool IsArrayFormula,
    bool HasStructuredRef,
    object EngineAst);

/// <summary>
/// One range a parsed formula reads (FS-11 §4, §3.2 step 4). Strict-v1's.
/// </summary>
/// <param name="SheetIndex">The sheet, indexing <c>WorkbookModel.Sheets</c>.</param>
/// <param name="Row1">Top row, 1-based.</param>
/// <param name="Col1">Left column, 1-based.</param>
/// <param name="Row2">Bottom row, 1-based, inclusive.</param>
/// <param name="Col2">Right column, 1-based, inclusive.</param>
/// <param name="IsExternal">The reference names another workbook.</param>
/// <param name="DefinedName">The name the reference came from, or <see langword="null"/>.</param>
/// <remarks>
/// 1-based to match <see cref="Rendlio.Model.CellRef"/> and FS-01 §4.1, where FS-11 §4's sketch
/// spells its own zero-based addresses — see the remarks on <see cref="IRecalcEngine"/>.
/// </remarks>
public sealed record DependencyRef(
    int SheetIndex,
    int Row1,
    int Col1,
    int Row2,
    int Col2,
    bool IsExternal,
    string? DefinedName);

/// <summary>
/// The smallest and largest offsets an expression's <b>relative</b> references take from the
/// prepared origin (FS-11 §4). Absolute parts are excluded because they do not shift.
/// </summary>
/// <param name="MinRowOffset">Lowest row offset, negative for a reference above the origin.</param>
/// <param name="MaxRowOffset">Highest row offset.</param>
/// <param name="MinColOffset">Lowest column offset, negative for a reference left of the origin.</param>
/// <param name="MaxColOffset">Highest column offset.</param>
/// <remarks>
/// <para>This is what lets FS-11 §2.7 (c) row 9 be <b>Rendlio's</b> decision rather than the
/// engine's: whether a rule's own <c>sqref</c> can push the extent outside the sheet follows from
/// these four numbers and the range, with no formula text parsed on this side — which §1
/// constraint 1 would forbid.</para>
/// <para>All zero when the expression has no relative reference at all, which is
/// <see cref="None"/>, and also what §4 rule 1 fixes for a refused preparation.</para>
/// </remarks>
public sealed record RelativeExtent(int MinRowOffset, int MaxRowOffset, int MinColOffset, int MaxColOffset)
{
    /// <summary>No relative reference reaches anywhere — <c>(0, 0, 0, 0)</c>.</summary>
    public static RelativeExtent None { get; } = new(0, 0, 0, 0);
}

/// <summary>One call of an expression, with what it is given (FS-11 §5.2).</summary>
/// <param name="Function">The function, as the engine's registry spells it.</param>
/// <param name="Arguments">
/// One word for each argument: <c>-</c> left out, <c>=…</c> a constant as the formula writes it,
/// <c>1</c> one computed value, <c>cell</c> a reference to one cell, <c>cells</c> to several,
/// <c>line</c> to a whole row or column or to a range that grows with the rule, <c>values</c>
/// several computed values, <c>loose</c> several whose number is known only when they are computed.
/// </param>
public sealed record FunctionCall(string Function, IReadOnlyList<string> Arguments);

/// <summary>
/// The engine's analysis of one formatting expression — FS-11 §2.7 (b)'s "one
/// <c>PrepareExpression</c> call per rule", and what §2.7 (c)'s preflight reads.
/// </summary>
/// <param name="Functions">Every function identifier the expression uses, in the engine's order.</param>
/// <param name="NamesReferenced">Every defined name the expression reads.</param>
/// <param name="RelativeExtent">Where the expression's relative references reach.</param>
/// <param name="HasExternalRef">The expression reaches another workbook.</param>
/// <param name="IsArrayFormula">The expression is an array formula.</param>
/// <param name="HasStructuredRef">The expression carries a structured table reference.</param>
/// <param name="Refusal">
/// Populated when the engine refused the expression — §2.7 (c) rows 3–8 — and
/// <see langword="null"/> otherwise.
/// </param>
/// <param name="EngineAst">
/// The engine's own parse, carried into <see cref="IRecalcEngine.EvaluateExpressions"/> so that
/// neither the expression text nor its parse is re-marshalled per cell (FS-11 §5.2).
/// </param>
/// <remarks>
/// <b>A non-null <paramref name="Refusal"/> means the other members are unspecified</b> (§4
/// rule 1), except <paramref name="RelativeExtent"/>, which is
/// <see cref="Rendlio.Recalc.RelativeExtent.None"/>. <see cref="Refused"/> builds exactly that
/// shape, so a shim never has to invent placeholder members for a refusal — and
/// <see cref="FormattingEvaluation"/> reads the three boolean flags only where
/// <paramref name="Refusal"/> is null, treating a set flag beside a null refusal as an engine
/// fault rather than as a tenth cause.
/// </remarks>
public sealed record PreparedExpression(
    IReadOnlyList<string> Functions,
    IReadOnlyList<string> NamesReferenced,
    RelativeExtent RelativeExtent,
    bool HasExternalRef,
    bool IsArrayFormula,
    bool HasStructuredRef,
    ExpressionRefusal? Refusal,
    object EngineAst)
{
    /// <summary>
    /// Every call the expression makes, the ones in its defined names included. FS-11 §2.7 (c)
    /// row 1 compares them with the forms the profile certifies.
    /// </summary>
    public IReadOnlyList<FunctionCall> Calls { get; init; } = [];

    /// <summary>
    /// The shape §4 rule 1 fixes for a refused preparation: the refusal, nothing used, nothing
    /// referenced, no extent.
    /// </summary>
    /// <param name="refusal">Why the engine refused it — one of §2.7 (c) rows 3–8.</param>
    /// <returns>The record, with every unspecified member at its empty value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="refusal"/> is null.</exception>
    public static PreparedExpression Refused(ExpressionRefusal refusal)
    {
        ArgumentNullException.ThrowIfNull(refusal);

        return new PreparedExpression(
            [],
            [],
            RelativeExtent.None,
            HasExternalRef: false,
            IsArrayFormula: false,
            HasStructuredRef: false,
            refusal,
            RefusedAst);
    }

    /// <summary>
    /// The placeholder <see cref="EngineAst"/> of a refused preparation. Nothing evaluates against
    /// it — <see cref="FormattingEvaluation.Evaluate"/> is never reached for a refused rule — and
    /// it exists so that a refusal needs no nullable AST member on a record every successful
    /// preparation fills.
    /// </summary>
    private static object RefusedAst { get; } = new();
}
