using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reading the two schema-typed attribute values SpreadsheetML spends everywhere —
/// <c>xsd:boolean</c> flags and non-negative indices — with the same answer to the same question
/// each time: what does a value outside the type's lexical space mean?
/// </summary>
/// <remarks>
/// <para>It means "the attribute's default, and say so". FS-01 gives no W1xxx code for an
/// attribute value outside its declared set, so <b>W2010</b> is used — the module's own
/// "Unknown enum value '{v}' on {attr}; default used." Its table row names style enums in the
/// "when" column, which is why the choice is recorded as FS-01 <b>OPEN-19</b> rather than
/// assumed. Silence was the alternative and is not available: <c>date1904="True"</c> is not a
/// boolean, and reading it as <see langword="false"/> without a word would shift every date in
/// the workbook by 1 462 days — exactly the silent approximation FS-00 §10 forbids.</para>
/// <para>W2010's message names the <em>schema path</em> (<c>sheet/@state</c>) and not the thing
/// that carried the bad value, so a caller reading a per-sheet or per-name attribute must supply
/// a <see cref="ReportLocation"/>: three defaulted sheets would otherwise produce three
/// byte-identical warnings, and FS-09's location model exists precisely so a report entry says
/// something actionable. Only a genuinely workbook-level attribute passes none.</para>
/// <para><c>xsd:boolean</c>'s lexical space is <c>true</c>, <c>false</c>, <c>1</c>, <c>0</c>, and
/// it is <b>case-sensitive</b> (XML Schema Part 2 §3.2.2). So <c>True</c> is not a truth value
/// here; it is reported and defaults. That is a normative fact about the format rather than a
/// guess about a producer, and the reported fallback is what keeps the strictness honest.</para>
/// </remarks>
internal static class XmlAttributes
{
    /// <summary>Reads an <c>xsd:boolean</c> attribute.</summary>
    /// <param name="value">The raw attribute value, or <see langword="null"/> when absent.</param>
    /// <param name="attribute">The attribute's name for the W2010 message, as <c>element/@name</c>.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="location">
    /// What carried the attribute, for the W2010 entry. <see langword="null"/> only for an
    /// attribute that is genuinely workbook-level.
    /// </param>
    /// <param name="fallback">
    /// The value the schema gives the attribute when it is absent. <see langword="false"/> for
    /// almost every flag SpreadsheetML declares, which is why it is the default here. The
    /// exceptions default to <c>1</c>: FS-01 §6.2's <c>protection/@locked</c>, and FS-04 §1's
    /// <c>cfRule/@aboveAverage</c>, <c>dataBar/@showValue</c>, <c>iconSet/@showValue</c>,
    /// <c>cfvo/@gte</c> and <c>x14:dataBar/@gradient</c>. It is the answer to <em>both</em> the
    /// absent and the malformed case — W2010's own wording is "default used", and OPEN-19's
    /// reading gives a malformed value the same schema default an absent one takes, not
    /// <see langword="false"/>.
    /// </param>
    /// <returns>
    /// The value, or <paramref name="fallback"/> when the attribute is absent or malformed.
    /// </returns>
    internal static bool ReadBoolean(
        string? value,
        string attribute,
        ReportBuilder report,
        ReportLocation? location = null,
        bool fallback = false) => value switch
        {
            null => fallback,
            "1" or "true" => true,
            "0" or "false" => false,
            _ => OutOfSet(value, attribute, report, location, fallback),
        };

    /// <summary>
    /// Reads an <c>xsd:boolean</c> attribute whose absence is a fact of its own.
    /// </summary>
    /// <param name="value">The raw attribute value, or <see langword="null"/> when absent.</param>
    /// <param name="attribute">The attribute's name for the W2010 message, as <c>element/@name</c>.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="location">
    /// What carried the attribute, for the W2010 entry. <see langword="null"/> only for an
    /// attribute that is genuinely workbook-level.
    /// </param>
    /// <returns>
    /// The value, or <see langword="null"/> when the attribute is absent or malformed.
    /// </returns>
    /// <remarks>
    /// The difference from <see cref="ReadBoolean"/> is the fallback, and it matters wherever the
    /// schema's own default is not <see langword="false"/>: <c>headerFooter/@scaleWithDoc</c> and
    /// <c>@alignWithMargins</c> both default to <b>true</b> (FS-03 §11.4), so a reader that
    /// answered <see langword="false"/> for an absent attribute would hand the consumer a value
    /// the file never stated and the format does not mean. Returning null for a <em>malformed</em>
    /// value is the same answer <see cref="ReadIndex"/> and <see cref="ReadDouble"/> give: the file
    /// stated nothing usable, W2010 says so, and the module that owns the default applies it.
    /// </remarks>
    internal static bool? ReadOptionalBoolean(
        string? value,
        string attribute,
        ReportBuilder report,
        ReportLocation? location = null) => value switch
        {
            null => null,
            "1" or "true" => true,
            "0" or "false" => false,
            _ => OutOfSet<bool?>(value, attribute, report, location, fallback: null),
        };

    /// <summary>Reads a non-negative index attribute (<c>xsd:unsignedInt</c> in the schema).</summary>
    /// <param name="value">The raw attribute value, or <see langword="null"/> when absent.</param>
    /// <param name="attribute">The attribute's name for the W2010 message, as <c>element/@name</c>.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="location">
    /// What carried the attribute, for the W2010 entry. <see langword="null"/> only for an
    /// attribute that is genuinely workbook-level.
    /// </param>
    /// <returns>The index, or <see langword="null"/> when the attribute is absent or malformed.</returns>
    internal static int? ReadIndex(
        string? value,
        string attribute,
        ReportBuilder report,
        ReportLocation? location = null)
    {
        if (value is null)
        {
            return null;
        }

        // NumberStyles.None: no sign, no separators, no whitespace — the lexical space of an
        // unsigned integer, read in the invariant culture because FS-01 §7 forbids locale reads.
        // A value above int.MaxValue indexes nothing Rendlio can hold and is refused with the
        // rest.
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            ? index
            : OutOfSet<int?>(value, attribute, report, location, fallback: null);
    }

    /// <summary>Reads an <c>xsd:double</c> attribute (row heights, column widths).</summary>
    /// <param name="value">The raw attribute value, or <see langword="null"/> when absent.</param>
    /// <param name="attribute">The attribute's name for the W2010 message, as <c>element/@name</c>.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="location">
    /// What carried the attribute, for the W2010 entry. <see langword="null"/> only for an
    /// attribute that is genuinely workbook-level.
    /// </param>
    /// <returns>The value, or <see langword="null"/> when the attribute is absent or malformed.</returns>
    /// <remarks>
    /// <para><see cref="NumberStyles.Float"/> is <c>xsd:double</c>'s lexical space as Rendlio
    /// accepts it — sign, decimal point, exponent, and the surrounding whitespace the type's
    /// <c>collapse</c> facet already strips — read in the invariant culture, because a <c>@ht</c>
    /// of <c>15.75</c> must not become 1 575 points on a host whose culture spells the decimal
    /// separator with a comma.</para>
    /// <para><b>Non-finite values are refused, and the flags alone do not refuse them.</b>
    /// <see cref="double.TryParse(string?, NumberStyles, IFormatProvider?, out double)"/> matches
    /// <see cref="NumberFormatInfo.NaNSymbol"/> (<c>NaN</c>) and
    /// <see cref="NumberFormatInfo.PositiveInfinitySymbol"/> / <see cref="NumberFormatInfo.NegativeInfinitySymbol"/>
    /// (<c>Infinity</c>, <c>-Infinity</c>) whatever <see cref="NumberStyles"/> says, and since
    /// .NET Core 3.0 a literal that overflows the type — <c>1e309</c> — returns
    /// <see langword="true"/> with <c>±∞</c> rather than failing. The schema's own spellings
    /// <c>INF</c> and <c>-INF</c> happen not to parse, but that is an accident of the symbol table
    /// and not a rule. So finiteness is checked explicitly: none of these names a measurable
    /// height or width, and letting one through would reach <c>Rendlio.Ir</c>, where
    /// <c>CanonicalJsonBuilder.FormatPt</c> throws — turning a value this method can report into
    /// an unhandled exception (exit 5) on input FS-12 requires be refused gracefully.</para>
    /// </remarks>
    internal static double? ReadDouble(
        string? value,
        string attribute,
        ReportBuilder report,
        ReportLocation? location = null)
    {
        if (value is null)
        {
            return null;
        }

        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
            && double.IsFinite(number)
            ? number
            : OutOfSet<double?>(value, attribute, report, location, fallback: null);
    }

    private static T OutOfSet<T>(
        string value,
        string attribute,
        ReportBuilder report,
        ReportLocation? location,
        T fallback)
    {
        report.Warn(ParseWarnings.UnknownEnumValue, WarningSeverity.Warn, [value, attribute], location);
        return fallback;
    }
}
