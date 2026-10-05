using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>What one <c>c</c> element carried: its value and, when it has one, its formula.</summary>
/// <param name="Value">The value per FS-01 §4.3 — <see cref="CellValue.Blank"/> when there is none.</param>
/// <param name="Formula">The formula per FS-01 §4.5, or <see langword="null"/> for a literal.</param>
internal readonly record struct CellContent(CellValue Value, CellFormula? Formula);

/// <summary>
/// The seam between the streamed worksheet pass (FS-01 §3) and the typed cell values of
/// FS-01 §4.3–§4.5.
/// </summary>
/// <remarks>
/// <para>The split is where the FS itself splits. §3 owns where a cell <em>is</em> — the A1
/// reference, the implicit-index rules, the ordering, the used-range accounting — and §4.3–§4.5
/// own what it <em>holds</em>: the seven <c>@t</c> cases, the shared-string table, the error
/// literals, the ISO date inverse, and the formula kinds. Only the second half needs the string
/// table, so only the second half's implementation depends on it.</para>
/// <para>Internal for the reason <see cref="IWorksheetElementHandler"/> is: both halves are FS-01,
/// so both live in this assembly, and the public surface stays the model contract §4.1 states.</para>
/// </remarks>
internal interface ICellValueReader
{
    /// <summary>
    /// Reads one cell's content.
    /// </summary>
    /// <param name="reader">
    /// The reader, positioned on the <c>c</c> start tag. The implementation owns the element,
    /// including its <c>@t</c>, and must leave the reader on its <em>end</em> tag (or leave an
    /// empty element where it is) so the streamed pass continues with the next cell.
    /// </param>
    /// <param name="location">Where the cell is, for any report entry this raises.</param>
    /// <returns>The value and formula.</returns>
    public CellContent Read(XmlReader reader, ReportLocation location);
}

/// <summary>
/// The seam implementation installed until FS-01 §4.3–§4.5's typed-value reader lands: numbers,
/// blanks, and the formula kinds — nothing else.
/// </summary>
/// <remarks>
/// <para>Its scope is exactly §4.3's first table row, <c>@t</c> absent or <c>n</c>: "<c>v</c>
/// parsed as <c>double</c>, invariant culture, round-trip". That is the one case whose meaning
/// needs neither the shared-string table nor the date systems, so it is the one case that can be
/// implemented without pre-empting the child that owns the rest.</para>
/// <para>Everything outside that scope is <b>reported, not approximated</b> (FS-00 §3): a shared
/// string, an inline string, a boolean, an error literal, an ISO date or a <c>v</c> that does not
/// parse as a number all yield <see cref="CellValue.Blank"/> and one <c>unsupported</c> occurrence
/// of <see cref="Features.F_PARSE_CellValues"/>. Guessing instead would be silent data loss, and
/// emitting §4.3's own warnings — W1017, W1018, W1019, W1022 — would put those codes in this file
/// and again in the child that owns them.</para>
/// <para>The formula side is §4.5 rule 1 in full: the kind is recorded, the text is not (M1 always
/// stores <see langword="null"/>), and a formula with no <c>v</c> reports
/// <see cref="CellFormula.HasCachedValue"/> <see langword="false"/> so FS-11 §2.2 can raise its
/// own W6001 once per sheet.</para>
/// </remarks>
internal sealed class NumericCellValueReader : ICellValueReader
{
    /// <summary>
    /// The single wording for every out-of-scope cell. One string because FS-09 aggregates by
    /// (feature, status) and keeps the first non-null detail — so a per-cell wording would be a
    /// lottery over which one the report shows.
    /// </summary>
    internal const string OutOfScopeDetail =
        "This build's cell-value reader implements FS-01 §4.3's numeric row only (@t absent or "
        + "'n'); a shared string, inline string, boolean, error literal, ISO date or a value that "
        + "does not round-trip as a finite number is read as blank and its content is not rendered.";

    private const string ValueElement = "v";
    private const string FormulaElement = "f";

    private readonly ReportBuilder _report;

    /// <summary>Creates the reader.</summary>
    /// <param name="report">The run accumulator.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    internal NumericCellValueReader(ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);
        _report = report;
    }

    /// <inheritdoc/>
    public CellContent Read(XmlReader reader, ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(location);

        // Read before the children are walked: XmlText.Read and XmlSubtree.Skip both move the
        // reader off this element, and an XmlReader's attributes go with the position.
        string? type = reader.GetAttribute("t");
        string? raw = null;
        FormulaKind? formula = null;

        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    break;
                }

                if (reader.NodeType != XmlNodeType.Element
                    || reader.Depth != depth + 1
                    || !string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal))
                {
                    continue;
                }

                switch (reader.LocalName)
                {
                    case ValueElement:
                        raw = XmlText.Read(reader);
                        break;

                    case FormulaElement:
                        // §4.5 rule 1: the kind is the whole record. The element's text is the
                        // formula, which M1 never retains, and its @si / @ref are discarded — so
                        // the subtree is consumed rather than read.
                        formula = KindOf(reader.GetAttribute("t"));
                        XmlSubtree.Skip(reader);
                        break;

                    default:
                        // `is` (inline rich text, §4.3) and anything a producer adds: consumed
                        // whole, so the streamed pass never reads a cell's children as cells.
                        XmlSubtree.Skip(reader);
                        break;
                }
            }
        }

        return new CellContent(ValueOf(type, raw, location), FormulaOf(formula, raw));
    }

    private static FormulaKind KindOf(string? type) => type switch
    {
        "shared" => FormulaKind.Shared,
        "array" => FormulaKind.Array,
        "dataTable" => FormulaKind.DataTable,

        // §4.5 rule 1: "otherwise Normal" — which includes the attribute being absent and,
        // deliberately, a value outside ST_CellFormulaType. None of the four changes how a cached
        // value renders at M1, so an unknown kind cannot be the thing that loses fidelity.
        _ => FormulaKind.Normal,
    };

    // A formula cell with no `v` keeps its record and reports no cached value (§4.5 rule 3); a
    // cell with no `f` has no record at all.
    private static CellFormula? FormulaOf(FormulaKind? kind, string? raw) =>
        kind is FormulaKind value ? new CellFormula(value, raw is not null, null) : null;

    private CellValue ValueOf(string? type, string? raw, ReportLocation location)
    {
        if (type is not (null or "n"))
        {
            return OutOfScope(location);
        }

        if (raw is null)
        {
            // No `v`: an empty cell, or a formula whose cached value the producer did not save.
            // Both are Blank, and neither is a deviation — §4.1 makes Blank a value.
            return CellValue.Blank.Instance;
        }

        // NumberStyles.Float is xsd:double's lexical space as this reader can accept it: a sign, a
        // decimal point, an exponent, and the surrounding whitespace the type's `collapse` facet
        // already allows. No thousands separators, and InvariantCulture because FS-01 §7 forbids
        // reading the ambient one.
        //
        // IsFinite is not belt-and-braces. §4.3 asks for a *round-trip* parse, and TryParse is
        // wider than that in two ways the flags do not control: it matches the invariant culture's
        // NaN / Infinity / -Infinity symbols whatever NumberStyles says, and since .NET Core 3.0 it
        // returns true with ±∞ for a literal that overflows the type (1e309). Neither is a round
        // trip of anything, so both are §4.3's failure branch — the one the values child will spell
        // Text(raw) + W1019 — and not a value. Accepting one would also be the last chance to catch
        // it: Rendlio.Ir's CanonicalJsonBuilder.FormatPt throws on a non-finite double, so a ~1 KB
        // file would exit 5 instead of being reported.
        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
            && double.IsFinite(number)
            ? new CellValue.Number(number)
            : OutOfScope(location);
    }

    private CellValue.Blank OutOfScope(ReportLocation location)
    {
        _report.Add(Features.F_PARSE_CellValues, FeatureStatus.Unsupported, location, OutOfScopeDetail);
        return CellValue.Blank.Instance;
    }
}
