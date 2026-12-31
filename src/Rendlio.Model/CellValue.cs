using System.Diagnostics.CodeAnalysis;

namespace Rendlio.Model;

/// <summary>
/// The error literals a cell can carry (FS-01 §4.3). Fourteen are spelled in the format;
/// <see cref="Unknown"/> is the fifteenth, for a literal outside the set — it is rendered as its
/// own text, and reported (W1018) when the cell is saved with it, rather than discarded.
/// </summary>
/// <remarks>
/// The text <see cref="Unknown"/> renders is the file's own, and it travels on
/// <see cref="CellValue.Error.Literal"/> — §4.3's carrier for it, so the reading "rendered as the
/// literal text" is one a consumer can compose rather than a claim only the warning can see.
/// </remarks>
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

    /// <summary>
    /// A literal FS-01 §4.3's table does not name. Rendered as its own text — carried on
    /// <see cref="CellValue.Error.Literal"/> — and reported W1018, unless it is one Excel shows for a
    /// rich value: <c>#BUSY!</c>, <c>#TIMEOUT!</c>, <c>#UNKNOWN!</c>.
    /// </summary>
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
    /// <param name="Literal">
    /// The <c>v</c> text the file carried, for <see cref="CellError.Unknown"/> alone — non-null
    /// for that kind and <see langword="null"/> for the fourteen §4.3 names.
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="Literal"/> breaks §4.3's invariant: absent on
    /// <see cref="CellError.Unknown"/>, or present on one of the fourteen named kinds.
    /// </exception>
    [SuppressMessage(
        "Naming",
        "CA1716:Identifiers should not match keywords",
        Justification = "FS-01 §4.1 spells the CellValue kinds; the FS text is the requirement.")]
    public sealed record Error(CellError Value, string? Literal = null) : CellValue
    {
        /// <summary>
        /// The source text of a literal §4.3's table does not name — the <c>Unknown</c> kind's own
        /// characters, which FS-02 §13 renders. <see langword="null"/> for the other fourteen.
        /// </summary>
        /// <remarks>
        /// <para>Non-null <b>iff</b> <see cref="Value"/> is <see cref="CellError.Unknown"/>, and
        /// §4.3 states the invariant in both directions. The fourteen named kinds render the
        /// literal FS-02 §13 spells for the kind, so text on one of them would be a second and
        /// unreadable source of truth for the same characters; <c>Unknown</c> without it would
        /// leave §13 nothing to print for the one kind whose text is data rather than a
        /// constant.</para>
        /// <para>Checked on construction. A <c>with</c> expression assigns this member directly
        /// and so can still step outside the invariant, which is one reason
        /// <c>Rendlio.NumberFormats</c> keeps its own check at the format boundary rather than
        /// trusting its caller — the other being that the two modules share no type (FS-00
        /// §4).</para>
        /// </remarks>
        public string? Literal { get; init; } = (Value == CellError.Unknown) == (Literal is not null)
            ? Literal
            : throw new ArgumentException(
                Value == CellError.Unknown ? MissingLiteral : StrayLiteral,
                nameof(Literal));

        /// <summary>Why an <c>Unknown</c> without its text is refused.</summary>
        private const string MissingLiteral =
            "FS-01 §4.3's Unknown kind carries the source text the file wrote, because FS-02 §13 "
            + "renders that text rather than a literal of its own. A null here drops the one datum "
            + "W1018 was reported for.";

        /// <summary>Why one of the fourteen named kinds is refused a text.</summary>
        private const string StrayLiteral =
            "The fourteen literals FS-01 §4.3 names carry no Literal: their text is what FS-02 §13 "
            + "renders for the kind, not data read from the file. Only Unknown takes one.";
    }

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
