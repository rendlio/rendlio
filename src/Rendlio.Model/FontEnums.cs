using System.Diagnostics.CodeAnalysis;

namespace Rendlio.Model;

/// <summary>
/// How text is underlined (FS-01 §5, §6.4). The five values are <c>ST_UnderlineValues</c>,
/// which both a font record and a rich-text run's <c>u</c> element carry.
/// </summary>
/// <remarks>
/// <see cref="None"/> is a value the markup can state — <c>u val="none"</c> — and is not the
/// same as the element being absent. Absent means "inherit from the cell font", which the model
/// spells as a null <see cref="RunProperties.Underline"/>; <see cref="None"/> means "definitely
/// not underlined", which overrides an inherited underline.
/// </remarks>
public enum UnderlineKind
{
    /// <summary><c>none</c> — not underlined.</summary>
    None,

    /// <summary><c>single</c>. Also the reading of a <c>u</c> element with no <c>@val</c> (§5, §6.4).</summary>
    [SuppressMessage(
        "Naming",
        "CA1720:Identifiers should not contain type names",
        Justification = "FS-01 §5 and §6.4 spell the ST_UnderlineValues tokens; the FS text is the requirement.")]
    Single,

    /// <summary><c>double</c>.</summary>
    [SuppressMessage(
        "Naming",
        "CA1720:Identifiers should not contain type names",
        Justification = "FS-01 §5 and §6.4 spell the ST_UnderlineValues tokens; the FS text is the requirement.")]
    Double,

    /// <summary><c>singleAccounting</c> — one rule spanning the cell width.</summary>
    SingleAccounting,

    /// <summary><c>doubleAccounting</c> — two rules spanning the cell width.</summary>
    DoubleAccounting,
}

/// <summary>
/// Vertical alignment of a run or a font relative to the baseline (FS-01 §5, §6.4) —
/// <c>ST_VerticalAlignRun</c>.
/// </summary>
public enum VertAlignKind
{
    /// <summary><c>baseline</c> — on the baseline, at the font's own size.</summary>
    Baseline,

    /// <summary><c>superscript</c>.</summary>
    Superscript,

    /// <summary><c>subscript</c>.</summary>
    Subscript,
}

/// <summary>
/// Which theme typeface a <c>scheme</c> element selects (FS-01 §5, §6.4) — the two values of
/// <c>ST_FontScheme</c> that name a face.
/// </summary>
/// <remarks>
/// <c>ST_FontScheme</c> also admits <c>none</c>. It is not a member here: the model spells "no
/// scheme" as a null <see cref="RunProperties.Scheme"/>, so a third enum value would give the
/// same fact two encodings and let two readers disagree about which one means what.
/// </remarks>
public enum FontScheme
{
    /// <summary><c>major</c> — the theme's <c>a:majorFont</c> latin typeface.</summary>
    Major,

    /// <summary><c>minor</c> — the theme's <c>a:minorFont</c> latin typeface.</summary>
    Minor,
}
