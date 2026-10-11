namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §13's canonical error literals — FS-01 §4.3's fourteen spelled literals, which §13 renders
/// ignoring the format code.
/// </summary>
/// <remarks>
/// <para>Constants rather than a culture lookup, because these are not words in any language: §13
/// renders them invariant, and a Turkish-I fold or a localised <c>#NAME?</c> would be a different
/// string. Same reason <see cref="NamedColors"/> matches ordinally.</para>
/// <para><see cref="ExcelError.Unknown"/> has no row here on purpose. It is the fifteenth kind, for
/// a literal outside the fourteen, and §13 renders it as the source text FS-01 preserved (§4.3,
/// W1018) — which lives on <see cref="CellValue.Text"/>, not in a table.</para>
/// </remarks>
internal static class ErrorLiterals
{
    /// <summary>
    /// The literal a kind renders as, in FS-01 §4.3's own order.
    /// </summary>
    /// <param name="error">One of the fourteen spelled kinds.</param>
    /// <returns>The literal.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="error"/> is <see cref="ExcelError.Unknown"/>, which has no canonical literal,
    /// or is outside the enum altogether. This throw is a module-internal invariant, not a contract
    /// with a caller of <see cref="INumberFormatEngine"/>: <see cref="NumberFormatEngine.Format"/>
    /// resolves <em>both</em> shapes before it asks — an out-of-enum value becomes an
    /// <see cref="ArgumentOutOfRangeException"/> at that boundary and <c>Unknown</c> takes its own
    /// branch — so reaching either arm here means this module asked a question it had already
    /// answered.
    /// </exception>
    internal static string Of(ExcelError error) => error switch
    {
        ExcelError.Null => "#NULL!",
        ExcelError.Div0 => "#DIV/0!",
        ExcelError.Value => "#VALUE!",
        ExcelError.Ref => "#REF!",
        ExcelError.Name => "#NAME?",
        ExcelError.Num => "#NUM!",
        ExcelError.NA => "#N/A",
        ExcelError.GettingData => "#GETTING_DATA",
        ExcelError.Spill => "#SPILL!",
        ExcelError.Calc => "#CALC!",
        ExcelError.Field => "#FIELD!",
        ExcelError.Connect => "#CONNECT!",
        ExcelError.Blocked => "#BLOCKED!",
        ExcelError.Python => "#PYTHON!",
        _ => throw new InvalidOperationException(
            $"FS-01 §4.3 spells no literal for {error}; FS-02 §13 renders that kind's source text."),
    };
}
