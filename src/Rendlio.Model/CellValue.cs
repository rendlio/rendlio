using System.Diagnostics.CodeAnalysis;

namespace Rendlio.Model;

/// <summary>
/// The error literals a cell can carry (FS-01 §4.3). Fourteen are spelled in the format;
/// <see cref="Unknown"/> is the fifteenth, for a literal outside the set — it is rendered as its
/// own text and reported (W1018) rather than discarded.
/// </summary>
public enum CellError
{
    /// <summary><c>#NULL!</c></summary>
    Null,

    /// <summary><c>#DIV/0!</c></summary>
    Div0,

    /// <summary><c>#VALUE!</c></summary>
    Value,

    /// <summary><c>#REF!</c></summary>
    Ref,

    /// <summary><c>#NAME?</c></summary>
    Name,

    /// <summary><c>#NUM!</c></summary>
    Num,

    /// <summary><c>#N/A</c></summary>
    NA,

    /// <summary><c>#GETTING_DATA</c></summary>
    GettingData,

    /// <summary><c>#SPILL!</c></summary>
    Spill,

    /// <summary><c>#CALC!</c></summary>
    Calc,

    /// <summary><c>#FIELD!</c></summary>
    Field,

    /// <summary><c>#CONNECT!</c></summary>
    Connect,

    /// <summary><c>#BLOCKED!</c></summary>
    Blocked,

    /// <summary><c>#PYTHON!</c></summary>
    Python,

    /// <summary>A literal FS-01 §4.3's table does not name. Rendered as text, W1018.</summary>
    Unknown,
}

/// <summary>
/// A cell's value, as one of the five kinds FS-01 §4.3 admits. The hierarchy is closed — the
/// constructor is inaccessible outside this type — so the five nested records are the whole
/// vocabulary and no later module can widen it without editing §4.3 first.
/// </summary>
public abstract record CellValue
{
    private protected CellValue()
    {
    }

    /// <summary>A number — the raw <c>double</c>. Its calendar meaning, if any, is §4.4's.</summary>
    /// <param name="Value">The value, parsed in the invariant culture.</param>
    public sealed record Number(double Value) : CellValue;

    /// <summary>Text: a shared string, an inline string, or a formula's cached string.</summary>
    /// <param name="Value">The runs (§5). Plain text is one run.</param>
    public sealed record Text(RichText Value) : CellValue;

    /// <summary>A boolean, from <c>@t="b"</c>.</summary>
    /// <param name="Value">The value.</param>
    [SuppressMessage(
        "Naming",
        "CA1716:Identifiers should not match keywords",
        Justification = "FS-01 §4.1 spells the CellValue kinds; the FS text is the requirement.")]
    public sealed record Boolean(bool Value) : CellValue;

    /// <summary>An error literal, from <c>@t="e"</c>.</summary>
    /// <param name="Value">Which error.</param>
    [SuppressMessage(
        "Naming",
        "CA1716:Identifiers should not match keywords",
        Justification = "FS-01 §4.1 spells the CellValue kinds; the FS text is the requirement.")]
    public sealed record Error(CellError Value) : CellValue;

    /// <summary>
    /// No value: an empty cell, a shared-string index out of range (W1017), or a formula cell
    /// whose cached value is missing (§4.5 rule 3).
    /// </summary>
    /// <remarks>
    /// Use <see cref="Instance"/>. §4.1 calls this a shared singleton because a sparse sheet
    /// still reaches millions of blanks — a styled-but-empty row is blank in every cell — and one
    /// object each would cost more than the cells that carry data.
    /// </remarks>
    public sealed record Blank : CellValue
    {
        /// <summary>The shared instance (§4.1).</summary>
        public static Blank Instance { get; } = new();
    }
}
