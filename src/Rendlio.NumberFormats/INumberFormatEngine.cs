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
    /// The resolved 56-entry legacy indexed palette (indices 8–63, including any workbook
    /// <c>indexedColors</c> override), which FS-01 §6.7.1 supplies at hand-off so <c>[ColorN]</c>
    /// resolves (§14) while this module stays model-free.
    /// </param>
    /// <param name="strictDates">
    /// Whether the workbook declares <c>conformance="strict"</c> and so has the plainer calendar of §10.1
    /// rule 8. Part of the memo key as <paramref name="date1904"/> is.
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
        IReadOnlyList<uint> palette,
        bool strictDates = false);

    /// <summary>Formats one cell value with a compiled program (§6–§13).</summary>
    /// <remarks>
    /// <para>An error and a blank bypass <paramref name="format"/> entirely (§13): the error's own
    /// literal, or nothing, without a colour. A boolean prints <c>TRUE</c> or <c>FALSE</c> through the
    /// code's text section, if it has one.</para>
    /// <para><b>Rich text is FS-01's and layout's, not this module's</b> (§12 rule 3). A rich-text
    /// string arrives here as its concatenated characters, and that is what an <c>@</c> substitutes;
    /// keeping the runs, re-applying them, and demoting them to the cell font when literals surround
    /// the <c>@</c> all happen outside this boundary. Nothing in a
    /// <see cref="FormatResult"/> describes a run.</para>
    /// </remarks>
    /// <param name="value">
    /// The cell's cached value. Three shapes are the caller's to get right, and each is an exception
    /// rather than a silently empty cell:
    /// <list type="bullet">
    /// <item><description>A <see cref="CellValueKind.Number"/> must be finite: FS-01 §4.3 rejects a
    /// <c>&lt;v&gt;</c> that parses to NaN or ±∞ before it reaches this module, and §7's
    /// <c>decimal15</c> — which every numeric rendering in §7–§11 runs on — is defined for finite
    /// values only.</description></item>
    /// <item><description>A <see cref="CellValueKind.Text"/> carries its characters on
    /// <see cref="CellValue.Text"/>.</description></item>
    /// <item><description>An <see cref="CellValueKind.Error"/> of kind
    /// <see cref="ExcelError.Unknown"/> carries the source literal FS-01 §4.3 preserved (W1018) on
    /// <see cref="CellValue.Text"/> — that is the convention §13's Unknown row rests on, since a
    /// literal outside the fourteen has no canonical spelling to look up. The other fourteen kinds
    /// ignore <see cref="CellValue.Text"/>.</description></item>
    /// </list>
    /// </param>
    /// <param name="format">A program from <see cref="Compile"/>.</param>
    /// <returns>The display, its alignment class, and this occurrence's diagnostics.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="format"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="value"/> is a <see cref="CellValueKind.Number"/> that is not finite, or its
    /// <see cref="CellValue.Kind"/> is not one of §2's five, or it is an
    /// <see cref="CellValueKind.Error"/> whose <see cref="CellValue.Error"/> is not one of FS-01
    /// §4.3's fifteen kinds.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="value"/> is a <see cref="CellValueKind.Text"/>, or an
    /// <see cref="ExcelError.Unknown"/> error, whose <see cref="CellValue.Text"/> is null.
    /// </exception>
    public FormatResult Format(in CellValue value, CompiledFormat format);
}
