namespace Rendlio.NumberFormats;

/// <summary>
/// The format engine (FS-02 §1). <c>Rendlio.Layout</c> calls it once per rendered cell occurrence.
/// </summary>
/// <remarks>
/// <para>Implementations are pure and thread-safe: no globals, no clock, no randomness
/// (FS-00 §3 R4's determinism contract). The only state an implementation holds is the §5 compile
/// memo, which is a pure function of its key.</para>
/// <para>Diagnostics travel out in the return values —
/// <see cref="CompiledFormat.Diagnostics"/> and <see cref="FormatResult.Diagnostics"/> — never
/// through a report accumulator this module holds. See <see cref="FormatDiagnostic"/> for the
/// caller's side of that contract.</para>
/// </remarks>
public interface INumberFormatEngine
{
    /// <summary>
    /// Compiles a format code into a program (§5). Memoised per engine instance on
    /// <c>(formatCode, culture.Bcp47, date1904)</c>; the palette is workbook-constant and does not
    /// enter the key.
    /// </summary>
    /// <param name="formatCode">
    /// The resolved format code — FS-01 §6.3's built-in table or <c>numFmt/@formatCode</c>. Any
    /// UTF-16 string is accepted: a code the §4 grammar rejects compiles to the General substitute
    /// with a diagnostic, never an exception.
    /// </param>
    /// <param name="culture">The engine culture (CLI <c>--culture</c>, default <c>en-US</c>).</param>
    /// <param name="date1904">
    /// The workbook's date system, from <c>workbookPr/@date1904</c>. Part of the memo key because it
    /// changes what an elapsed section may render (§10.5 rule 4).
    /// </param>
    /// <param name="palette">
    /// The resolved 56-entry legacy indexed palette (indices 0–55, including any workbook
    /// <c>indexedColors</c> override), which FS-01 §6.7.1 supplies at hand-off so <c>[ColorN]</c>
    /// resolves (§14) while this module stays model-free.
    /// </param>
    /// <returns>The compiled program. Immutable and safe to share across threads.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="formatCode"/>, <paramref name="culture"/> or <paramref name="palette"/> is
    /// null.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="palette"/> does not hold
    /// <see cref="NumberFormatLimits.LegacyPaletteSize"/> entries.
    /// </exception>
    public CompiledFormat Compile(
        string formatCode,
        CultureSpec culture,
        bool date1904,
        IReadOnlyList<uint> palette);

    /// <summary>Formats one cell value with a compiled program (§6–§13).</summary>
    /// <param name="value">
    /// The cell's cached value. A <see cref="CellValueKind.Number"/> must be finite: FS-01 §4.3
    /// rejects a <c>&lt;v&gt;</c> that parses to NaN or ±∞ before it reaches this module, and §7's
    /// <c>decimal15</c> — which every numeric rendering in §7–§11 runs on — is defined for finite
    /// values only.
    /// </param>
    /// <param name="format">A program from <see cref="Compile"/>.</param>
    /// <returns>The display, its alignment class, and this occurrence's diagnostics.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="format"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="value"/> is a <see cref="CellValueKind.Number"/> that is not finite.
    /// </exception>
    public FormatResult Format(in CellValue value, CompiledFormat format);
}
