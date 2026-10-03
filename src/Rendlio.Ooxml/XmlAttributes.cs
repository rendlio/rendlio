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
    /// <returns>The value, or <see langword="false"/> when the attribute is absent or malformed.</returns>
    internal static bool ReadBoolean(
        string? value,
        string attribute,
        ReportBuilder report,
        ReportLocation? location = null) => value switch
        {
            null => false,
            "1" or "true" => true,
            "0" or "false" => false,
            _ => OutOfSet(value, attribute, report, location, fallback: false),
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
