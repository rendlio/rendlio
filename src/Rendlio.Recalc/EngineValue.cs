using Rendlio.Model;

namespace Rendlio.Recalc;

/// <summary>Which member of an <see cref="EngineValue"/> carries its value (FS-11 §4).</summary>
public enum EngineValueKind
{
    /// <summary>No value. Becomes <see cref="CellValue.Blank"/>.</summary>
    Empty,

    /// <summary>A number, in <see cref="EngineValue.Number"/>.</summary>
    Number,

    /// <summary>Text, in <see cref="EngineValue.Text"/>.</summary>
    Text,

    /// <summary>A boolean, in <see cref="EngineValue.Boolean"/>.</summary>
    Boolean,

    /// <summary>An error literal, in <see cref="EngineValue.Error"/>.</summary>
    Error,
}

/// <summary>
/// One value the engine produced (FS-11 §4): a tagged union whose tag is
/// <see cref="EngineValueKind"/> and whose other members are meaningless.
/// </summary>
/// <param name="Kind">Which member carries the value.</param>
/// <param name="Number">The number, when <paramref name="Kind"/> is <see cref="EngineValueKind.Number"/>.</param>
/// <param name="Text">The text, when <paramref name="Kind"/> is <see cref="EngineValueKind.Text"/>.</param>
/// <param name="Boolean">The boolean, when <paramref name="Kind"/> is <see cref="EngineValueKind.Boolean"/>.</param>
/// <param name="Error">The error, when <paramref name="Kind"/> is <see cref="EngineValueKind.Error"/>.</param>
/// <exception cref="ArgumentException">
/// <paramref name="Kind"/> is <see cref="EngineValueKind.Text"/> with a null
/// <paramref name="Text"/>, or <see cref="EngineValueKind.Error"/> with
/// <see cref="CellError.Unknown"/> — see the remarks.
/// </exception>
/// <remarks>
/// <para><b>Flat rather than a closed hierarchy</b>, unlike <see cref="CellValue"/>, because this
/// record is what the columnar wire format of FS-11 §5.2 decodes into: a kind byte, an <c>f64</c>
/// word and a slice of the string pool, read in place. A five-way hierarchy would allocate one
/// object per cell across a batch the ABI is crossed once for.</para>
/// <para><b><see cref="CellError.Unknown"/> is refused.</b> FS-01 §4.3's <c>Unknown</c> kind is for
/// a literal a <em>file</em> carried that §4.3's table does not name, and it exists only to carry
/// that source text — <see cref="CellValue.Error.Literal"/> is non-null exactly there. An
/// evaluated result has no such text: it comes from the engine's own error set, which the shim
/// maps onto the fourteen §4.3 names, so an <c>Unknown</c> here would be a value with nothing to
/// render. Refusing it at construction puts the failure where the shim builds the value rather
/// than where <see cref="ToCellValue"/> reads it.</para>
/// </remarks>
public sealed record EngineValue(
    EngineValueKind Kind,
    double Number,
    string? Text,
    bool Boolean,
    CellError Error)
{
    /// <summary>No value — FS-11 §2.7 (a)'s contribution for a cell with no cached result.</summary>
    public static EngineValue Empty { get; } = new(EngineValueKind.Empty, 0, null, false, CellError.Null);

    /// <summary>
    /// Which member carries the value. Declared here, rather than left as the positional
    /// parameter's own property, so that it carries no <c>init</c> accessor.
    /// </summary>
    /// <remarks>
    /// A record's copy constructor copies backing fields and re-runs neither check below, so an
    /// <c>init</c> accessor on the tag would let a <c>with</c> expression retag a value past both
    /// of them: <c>Empty with { Kind = EngineValueKind.Text }</c> is a text result whose
    /// characters are null, which <see cref="ToCellValue"/> then hands to
    /// <see cref="RichText.Plain"/>. With the tag read-only the only way to build one is the
    /// constructor that checks it, which is what the remarks above promise.
    /// </remarks>
    public EngineValueKind Kind { get; } = Kind;

    /// <summary>The text, checked against the kind.</summary>
    public string? Text { get; } = Kind == EngineValueKind.Text && Text is null
        ? throw new ArgumentException(MissingText, nameof(Text))
        : Text;

    /// <summary>The error, checked against FS-01 §4.3's <c>Unknown</c> invariant.</summary>
    public CellError Error { get; } = Kind == EngineValueKind.Error && Error == CellError.Unknown
        ? throw new ArgumentException(UnknownError, nameof(Error))
        : Error;

    /// <summary>A number result.</summary>
    /// <param name="value">The value, kept bit for bit.</param>
    /// <returns>The value.</returns>
    public static EngineValue OfNumber(double value) =>
        new(EngineValueKind.Number, value, null, false, CellError.Null);

    /// <summary>A text result.</summary>
    /// <param name="value">The characters.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public static EngineValue OfText(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EngineValue(EngineValueKind.Text, 0, value, false, CellError.Null);
    }

    /// <summary>A boolean result.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The value.</returns>
    public static EngineValue OfBoolean(bool value) =>
        new(EngineValueKind.Boolean, 0, null, value, CellError.Null);

    /// <summary>An error result.</summary>
    /// <param name="value">Which of FS-01 §4.3's fourteen named literals.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException"><paramref name="value"/> is <see cref="CellError.Unknown"/>.</exception>
    public static EngineValue OfError(CellError value) =>
        new(EngineValueKind.Error, 0, null, false, value);

    /// <summary>
    /// The same value as a <see cref="CellValue"/>, which is what FS-04 consumes.
    /// </summary>
    /// <returns>The model's own representation of this result.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="Kind"/> is outside the five.</exception>
    /// <remarks>
    /// <para><b>Nothing is rounded, reinterpreted or normalised.</b> A number crosses as the same
    /// 64 bits the engine produced, because what consumes it is a comparison — FS-04 §5.1's
    /// <c>cmp</c>, a cfvo threshold — and a last-bit change there is a cell that takes a different
    /// colour. FS-11 <b>OPEN-9</b> holds the tolerance question open and its documented fallback is
    /// bit-identical, which is what this does.</para>
    /// <para><b><see cref="EngineValueKind.Empty"/> becomes <see cref="CellValue.Blank"/></b>, the
    /// shared singleton, and not a zero or an empty string: what a Blank coerces to is FS-04
    /// §5.1's question on the <c>cellIs</c> side and the engine's semantics on the
    /// <c>expression</c> side (FS-11 §2.7 (a)), and neither is settled by flattening it here.</para>
    /// </remarks>
    public CellValue ToCellValue() => Kind switch
    {
        EngineValueKind.Empty => CellValue.Blank.Instance,
        EngineValueKind.Number => new CellValue.Number(Number),
        EngineValueKind.Text => new CellValue.Text(RichText.Plain(Text!)),
        EngineValueKind.Boolean => new CellValue.Boolean(Boolean),
        EngineValueKind.Error => new CellValue.Error(Error),
        _ => throw new ArgumentOutOfRangeException(
            nameof(Kind),
            Kind,
            "FS-11 §4's EngineValueKind has five members and FS-01 §4.3 has five value kinds. A "
                + "value outside that set has nothing to render."),
    };

    /// <summary>Why a <see cref="EngineValueKind.Text"/> value with no text is refused.</summary>
    private const string MissingText =
        "An EngineValueKind.Text value carries its characters in Text (FS-11 §4). A null there is a "
        + "text result with nothing to render, which FS-01 §4.3 has no shape for — Empty is how the "
        + "engine says it produced no value.";

    /// <summary>Why <see cref="CellError.Unknown"/> is refused.</summary>
    private const string UnknownError =
        "FS-01 §4.3's Unknown kind carries the source text a FILE wrote and exists only for that "
        + "text; an evaluated result has none. The shim maps the engine's error set onto §4.3's "
        + "fourteen named literals, so an Unknown here is a value CellValue.Error would refuse to "
        + "hold and FS-02 §13 would have nothing to print for.";
}

/// <summary>
/// The values a print closure evaluated to (FS-11 §4, §3.6). Strict-v1's; the formatting scope's
/// results are positional against a cell list instead (§4 rule 2).
/// </summary>
/// <param name="Values">One value per closure cell.</param>
/// <remarks>
/// <see cref="Rendlio.Model.CellRef"/> carries no sheet index — see the remarks on
/// <see cref="IRecalcEngine"/> — so the key is unambiguous only within one sheet. M4's closure
/// front introduces the sheet-qualified address this needs; nothing in the formatting scope reads
/// this type.
/// </remarks>
public sealed record EvaluationResult(IReadOnlyDictionary<CellRef, EngineValue> Values);
