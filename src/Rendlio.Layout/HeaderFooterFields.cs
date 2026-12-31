using System.Globalization;
using Rendlio.Model;
using Rendlio.NumberFormats;

namespace Rendlio.Layout;

/// <summary>
/// What FS-03 §11.2's field codes are expanded against for one page: the numbers §11.3 assigned it
/// and the sheet it belongs to.
/// </summary>
/// <param name="Place">
/// The page's 1-based place among all the pages of the print, which is what §11.3 chooses the header by.
/// </param>
/// <param name="LogicalNumber">
/// The page's logical number (§11.3): the document-wide counter, restarted at a sheet's
/// <c>firstPageNumber</c> where <c>useFirstPageNumber</c> asks for it. What <c>&amp;P</c> prints,
/// before its offset.
/// </param>
/// <param name="PhysicalTotal">
/// The <b>physical</b> page count of the whole output document — every printed sheet's pages summed
/// — which §11.3 makes the meaning of <c>&amp;N</c> whatever the logical numbering did.
/// </param>
/// <param name="SheetName">The sheet's tab name, for <c>&amp;A</c>.</param>
internal sealed record HeaderFooterPage(int Place, int LogicalNumber, int PhysicalTotal, string SheetName);

/// <summary>
/// FS-03 §11.2's field-code expansion for one conversion: the page fields from
/// <see cref="HeaderFooterPage"/>, the date and time from <see cref="RenderOptions"/> through FS-02,
/// and the file name from FS-09's <c>input.fileName</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Nothing here reads a clock.</b> §11.2 gives <c>&amp;D</c> and <c>&amp;T</c> two sources and
/// no third: under <c>--deterministic</c> the pinned <c>2000-01-01</c> and <c>00:00:00</c>, otherwise
/// <see cref="RenderOptions.ReferenceDateTime"/>, which the host injected (FS-10's
/// <c>--reference-date</c>, resolved before the engine is called). RENDLIO002 is the build-time
/// half of that rule; this type is the run-time half, and it has one <see cref="DateTime"/> input,
/// which is an option.
/// </para>
/// <para>
/// <b>The date is formatted by FS-02, not here.</b> §11.2: "formatted per FS-02 short-date for the
/// render culture". FS-02 §16's short date is built-in id 14, one pinned code for every culture
/// (§16.3), and the render culture is <see cref="RenderOptions.Culture"/>; the value goes through
/// <see cref="INumberFormatEngine"/> as a serial, so there is exactly one date formatter in the
/// engine and a header's date cannot disagree with a cell's. The serial is FS-01 §4.4's inverse
/// (<see cref="Rendlio.Model.DateSerial.SerialFrom"/>) under the workbook's own date system, which is also the
/// system the code is compiled under — the same calendar date either way, and one compile memo
/// shared with the cells.
/// </para>
/// <para>
/// <b>The time pattern is FS-03 OPEN-35's fallback.</b> §11.2 pins the deterministic value as
/// <c>00:00:00</c> and states no pattern for the injected time; <c>00:00:00</c> is what FS-02's
/// <c>hh:mm:ss</c> renders at midnight, so that code is used for both modes and the row records the
/// silence. The same row covers a reference date the date system has no serial for (before its
/// epoch, which <see cref="Rendlio.Model.DateSerial.SerialFrom"/> reports as <see langword="null"/>): both fields
/// expand to nothing, since FS-02 has no serial to render and §11.2 states no other spelling.
/// </para>
/// <para>
/// <b><c>&amp;Z</c> expands to nothing</b>; the report entry for it was written when the string was
/// tokenised (<see cref="HeaderFooterTokenizer"/>), which is where the decision was made.
/// <c>&amp;G</c> is a picture and no text, so it is none of this type's (§11.5).
/// </para>
/// </remarks>
internal sealed class HeaderFooterFields
{
    /// <summary>FS-02 §16's built-in id for the short date — the code §11.2's <c>&amp;D</c> is formatted with.</summary>
    internal const int ShortDateFormatId = 14;

    /// <summary>
    /// The code §11.2's <c>&amp;T</c> is formatted with: FS-02's <c>hh:mm:ss</c>, which spells the
    /// deterministic pin <c>00:00:00</c> exactly (FS-03 OPEN-35).
    /// </summary>
    internal const string TimeFormatCode = "hh:mm:ss";

    /// <summary>§11.2's pinned date and time under <c>--deterministic</c>: 2000-01-01 00:00:00.</summary>
    internal static DateTime DeterministicDateTime { get; } = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

    private readonly NumberFormatEngine _engine = new();
    private readonly RenderOptions _options;
    private readonly DateSystem _dateSystem;
    private readonly IReadOnlyList<uint> _palette;
    private CompiledFormat? _date;
    private CompiledFormat? _time;

    /// <summary>Creates the expander for one conversion.</summary>
    /// <param name="options">The run's options: the deterministic flag, the injected date and time, the culture, the file name.</param>
    /// <param name="dateSystem">The workbook's date system, for the serial and the compile.</param>
    /// <param name="palette">The workbook's resolved legacy palette, which FS-02's compile takes (FS-02 §1).</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="palette"/> is <see langword="null"/>.</exception>
    internal HeaderFooterFields(RenderOptions options, DateSystem dateSystem, IReadOnlyList<uint> palette)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(palette);
        _options = options;
        _dateSystem = dateSystem;
        _palette = palette;
    }

    /// <summary>The date and time the two fields read: the pin under <c>--deterministic</c>, the injected value otherwise.</summary>
    internal DateTime Source => _options.Deterministic ? DeterministicDateTime : _options.ReferenceDateTime;

    /// <summary>Expands one field for one page (§11.2).</summary>
    /// <param name="token">The field.</param>
    /// <param name="page">The page it is on.</param>
    /// <returns>The text; empty for the path and for a date or time with no serial.</returns>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The token's field is none of §11.2's texts.</exception>
    internal string Expand(HeaderFooterFieldToken token, HeaderFooterPage page)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(page);

        return token.Field switch
        {
            HeaderFooterField.PageNumber => Number(page.LogicalNumber, token.Offset),
            HeaderFooterField.PageCount => page.PhysicalTotal.ToString(CultureInfo.InvariantCulture),
            HeaderFooterField.Date => Date(),
            HeaderFooterField.Time => Time(),
            HeaderFooterField.FileName => _options.InputFileName,
            HeaderFooterField.SheetName => page.SheetName,
            HeaderFooterField.Path => string.Empty,
            _ => throw new ArgumentOutOfRangeException(nameof(token), token.Field, "Not one of FS-03 §11.2's texts."),
        };
    }

    /// <summary>
    /// <c>&amp;P±n</c>: the logical number plus the offset, in <see langword="long"/> so an offset the
    /// tokenizer capped cannot wrap the sum, then clamped back to the range a page number can have.
    /// </summary>
    private static string Number(int logical, int offset)
    {
        long sum = (long)logical + offset;
        return Math.Clamp(sum, int.MinValue, int.MaxValue).ToString(CultureInfo.InvariantCulture);
    }

    private string Date()
    {
        _date ??= _engine.Compile(
            BuiltInFormatCodes.Pinned[ShortDateFormatId],
            _options.Culture,
            _dateSystem.Is1904(),
            _palette,
            _dateSystem.IsStrict());

        // The calendar date alone: FS-02 §10.2 rounds to a whole second first, so the last half second
        // of a day would otherwise print tomorrow's date.
        return Render(_date, Source.Date);
    }

    private string Time()
    {
        _time ??= _engine.Compile(TimeFormatCode, _options.Culture, _dateSystem.Is1904(), _palette, _dateSystem.IsStrict());
        return Render(_time, Source);
    }

    /// <summary>A date-time through FS-02, or nothing when the date system has no serial for it (OPEN-35).</summary>
    private string Render(CompiledFormat format, DateTime value)
    {
        if (Rendlio.Model.DateSerial.SerialFrom(value, _dateSystem) is not double serial)
        {
            return string.Empty;
        }

        // The fixed segments are the whole display: neither code carries a fill or a skip, so
        // FS-02 §17 has nothing to expand against a width — and a header has no cell width anyway.
        return CfCellText.FixedText(_engine.Format(Rendlio.NumberFormats.CellValue.ForNumber(serial), format));
    }
}
