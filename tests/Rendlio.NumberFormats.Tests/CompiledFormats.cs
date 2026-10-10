using System.Globalization;
using System.Text;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// A canonical rendering of a <see cref="CompiledFormat"/>, for the tests that compare one compile
/// against another.
/// </summary>
/// <remarks>
/// <para><b>Why not record equality.</b> FS-02 §5 declares <c>Sections</c> and <c>Tokens</c> as
/// arrays and <c>MessageArgs</c> as an <see cref="IReadOnlyList{T}"/>, and a positional record
/// compares those by reference — so two structurally identical programs from two compiles are not
/// <c>Equal</c>. Asserting on this rendering says what the tests actually mean ("the same program,
/// with the same diagnostics") and says it in a failure message a reader can diff.</para>
/// <para>Every part is written with the invariant culture, so the rendering is a property of the
/// program and not of the host.</para>
/// </remarks>
internal static class CompiledFormats
{
    /// <summary>Renders a program.</summary>
    /// <param name="compiled">The program.</param>
    /// <returns>The canonical rendering.</returns>
    internal static string Describe(CompiledFormat compiled)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"conditions={compiled.HasConditions} ");
        text.Append(CultureInfo.InvariantCulture, $"text={compiled.TextSectionIndex} ");
        text.Append(CultureInfo.InvariantCulture, $"date1904={compiled.Date1904}");
        foreach (FormatSection section in compiled.Sections)
        {
            text.Append("\n  section ").Append(section.Kind.ToString());
            text.Append(" culture=").Append(section.Culture.Bcp47);
            text.Append(CultureInfo.InvariantCulture, $" twelveHour={section.TwelveHour}");
            text.Append(CultureInfo.InvariantCulture, $" negatable={section.Elapsed1904Negatable}");
            text.Append(" color=").Append(
                section.Color is uint color
                    ? color.ToString("X8", CultureInfo.InvariantCulture)
                    : "none");
            text.Append(" condition=").Append(
                section.Condition is SectionCondition condition
                    ? condition.Op.ToString()
                        + condition.Operand.ToString("R", CultureInfo.InvariantCulture)
                    : "none");
            text.Append(" number=").Append(Describe(section.Number));
            foreach (FormatToken token in section.Tokens)
            {
                text.Append("\n    ").Append(Describe(token));
            }
        }

        foreach (FormatDiagnostic diagnostic in compiled.Diagnostics)
        {
            text.Append("\n  diagnostic ").Append(diagnostic.Code)
                .Append(' ').Append(diagnostic.Kind.ToString())
                .Append(' ').Append(diagnostic.Status?.ToString() ?? "no-status")
                .Append(" args=[")
                .Append(string.Join(
                    ", ",
                    diagnostic.MessageArgs.Select(static argument => Convert.ToString(
                        argument,
                        CultureInfo.InvariantCulture) ?? "null")))
                .Append(']');
        }

        return text.ToString();
    }

    private static string Describe(NumberSpec? spec) => spec is null
        ? "none"
        : FormattableString.Invariant($"int={spec.IntPlaceholders} frac={spec.FracPlaceholders} group={spec.Grouping} scale={spec.ScaleCommas} percent={spec.PercentCount} exp={spec.ExpDigits} fraction={Describe(spec.Fraction)}");

    private static string Describe(FractionSpec? spec) => spec is null
        ? "none"
        : FormattableString.Invariant($"num={spec.NumDigits}/den={spec.DenDigits}/fixed={spec.FixedDenominator?.ToString(CultureInfo.InvariantCulture) ?? "none"}/integer={spec.HasIntegerPart}/zeroForced={spec.ZeroForced}");

    private static string Describe(FormatToken token) => token switch
    {
        DigitToken digit => FormattableString.Invariant($"digit '{digit.Placeholder}' {digit.Zone}"),
        LiteralToken literal => "literal '" + literal.Text + "'",
        FillToken fill => FormattableString.Invariant($"fill '{fill.Ch}'"),
        SkipToken skip => FormattableString.Invariant($"skip '{skip.Ch}'"),
        DecimalPointToken => "decimal-point",
        PercentToken => "percent",
        ExponentToken exponent => FormattableString.Invariant(
            $"exponent '{exponent.Marker}' alwaysSign={exponent.AlwaysSign} minDigits={exponent.MinDigits}"),
        FractionSlashToken => "fraction-slash",
        TextAtToken => "text-at",
        GeneralToken => "general",
        DateToken date => FormattableString.Invariant($"date {date.Field} {date.Length}"),
        _ => token.GetType().Name,
    };
}
