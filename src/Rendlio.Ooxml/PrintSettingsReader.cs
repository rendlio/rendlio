using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-01 §3's six print elements — <c>printOptions</c>, <c>pageMargins</c>, <c>pageSetup</c>,
/// <c>headerFooter</c>, <c>rowBreaks</c>, <c>colBreaks</c> — into <see cref="PrintSettings"/>:
/// "parsed into <c>PrintSettings</c>, semantics owned by the layout/print module".
/// </summary>
/// <remarks>
/// <para><b>A carrier, not a resolver.</b> Every value is taken as the file writes it and every
/// member is null when its attribute is absent, because FS-03 §5 owns the defaults, the units, the
/// clamps and the value sets — see <see cref="PrintSettings"/> for the three properties that hold
/// of every member and why. What this reader adds over a memcpy is exactly two things: the
/// schema's <em>types</em> (an <c>xsd:boolean</c> flag read as a flag, an <c>xsd:double</c> margin
/// read in the invariant culture) and the W2010 entry FS-01 OPEN-19 assigns to a value outside
/// one of them.</para>
/// <para>Which is also why the four enumerated attributes — <c>@orientation</c>,
/// <c>@pageOrder</c>, <c>@errors</c>, <c>@cellComments</c> — are carried as <b>strings</b> rather
/// than mapped onto enums here. FS-03 §5.2, §5.5 and §6.4 state their value sets <em>and</em> what
/// each member of the set means; a mapping in this module would have to invent an answer for a
/// value outside the set, which is FS-03's decision (its W3001-style reports) and not FS-01's.</para>
/// <para>One instance per worksheet part: the six elements arrive as six separate dispatches from
/// the streamed pass and are assembled at the end.</para>
/// <para><b>A chartsheet part reads three of the six, and fewer attributes of one of them.</b>
/// <c>CT_Chartsheet</c> carries <c>pageMargins</c>, <c>pageSetup</c> and <c>headerFooter</c> and no
/// <c>printOptions</c>, <c>rowBreaks</c> or <c>colBreaks</c>, and its <c>pageSetup</c> is
/// <c>CT_CsPageSetup</c>, which states paper, orientation, the first page number, the two print-quality
/// flags and the device attributes this carrier already drops — and no <c>@scale</c>,
/// <c>@fitToWidth</c>, <c>@fitToHeight</c>, <c>@pageOrder</c>, <c>@errors</c> or
/// <c>@cellComments</c>. So a reader built for a chartsheet (<see cref="ChartsheetReader"/>) leaves
/// those six members null and claims none of the three elements: an attribute or an element the
/// schema does not give a chartsheet is markup FS-03 §5 has no rule for on one, and reading it would
/// hand §5.3 an input FS-03 §4.3 says it does not have.</para>
/// </remarks>
internal sealed class PrintSettingsReader
{
    private const string PrintOptionsElement = "printOptions";
    private const string PageMarginsElement = "pageMargins";
    private const string PageSetupElement = "pageSetup";
    private const string HeaderFooterElement = "headerFooter";
    private const string RowBreaksElement = "rowBreaks";
    private const string ColumnBreaksElement = "colBreaks";
    private const string BreakElement = "brk";

    private readonly ReportBuilder _report;
    private readonly string _sheetName;
    private readonly bool _chartsheet;

    private PageSetup? _pageSetup;
    private PrintOptions? _printOptions;
    private PageMargins? _pageMargins;
    private HeaderFooter? _headerFooter;
    private List<PageBreak>? _rowBreaks;
    private List<PageBreak>? _columnBreaks;

    /// <summary>Creates the reader for one sheet.</summary>
    /// <param name="report">The run accumulator, for the W2010 entries of FS-01 OPEN-19.</param>
    /// <param name="sheetName">The sheet's name, so a W2010 entry says which sheet carried it.</param>
    /// <param name="chartsheet">
    /// Whether the part is a chartsheet, which carries three of the six elements and a narrower
    /// <c>pageSetup</c> — see this type's remarks.
    /// </param>
    internal PrintSettingsReader(ReportBuilder report, string sheetName, bool chartsheet = false)
    {
        _report = report;
        _sheetName = sheetName;
        _chartsheet = chartsheet;
    }

    /// <summary>Whether any of the six elements has been seen.</summary>
    internal bool Any =>
        _pageSetup is not null
        || _printOptions is not null
        || _pageMargins is not null
        || _headerFooter is not null
        || _rowBreaks is not null
        || _columnBreaks is not null;

    /// <summary>
    /// Reads one of FS-01 §3's print elements if that is what the reader is on, leaving the reader
    /// on its end tag.
    /// </summary>
    /// <param name="reader">
    /// A reader positioned on a <c>worksheet</c> child's start tag. It is left on that element's
    /// end tag when this reader claims it, and exactly where it was when it does not.
    /// </param>
    /// <returns>Whether the element was one of the six this reader owns.</returns>
    /// <remarks>
    /// <para>Keyed on the element's own local name rather than on a vocabulary declared elsewhere,
    /// so recognising a print element and parsing it are one decision: the six names cannot drift
    /// apart from the six cases, and a name this reader does not own is reported as unclaimed
    /// rather than reaching an unreachable-by-construction throw.</para>
    /// <para>The schema admits at most one <c>pageSetup</c>, <c>printOptions</c>,
    /// <c>pageMargins</c> and <c>headerFooter</c> per sheet. A file that writes one twice is
    /// schema-invalid and FS-01 states no rule for it, so the later element wins — the reading
    /// §4.1's cell ordering already takes for two <c>c</c> elements in one column (FS-01
    /// OPEN-23 (d)). <c>rowBreaks</c> and <c>colBreaks</c> are the exception and
    /// <b>accumulate</b>: their content is a list, a second element contradicts nothing in the
    /// first, and replacing would drop breaks the file states.</para>
    /// </remarks>
    internal bool Read(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        switch (reader.LocalName)
        {
            // CT_Chartsheet has none of these three; on a chartsheet each is markup the pass consumes
            // unread, as it does any other element its schema does not place there.
            case PrintOptionsElement or RowBreaksElement or ColumnBreaksElement when _chartsheet:
                return false;

            case PrintOptionsElement:
                _printOptions = ReadPrintOptions(reader);
                XmlSubtree.Skip(reader);
                return true;

            case PageMarginsElement:
                _pageMargins = ReadPageMargins(reader);
                XmlSubtree.Skip(reader);
                return true;

            case PageSetupElement:
                _pageSetup = ReadPageSetup(reader);
                XmlSubtree.Skip(reader);
                return true;

            case HeaderFooterElement:
                _headerFooter = ReadHeaderFooter(reader);
                return true;

            case RowBreaksElement:
                _rowBreaks = ReadBreaks(reader, RowBreaksElement, _rowBreaks);
                return true;

            case ColumnBreaksElement:
                _columnBreaks = ReadBreaks(reader, ColumnBreaksElement, _columnBreaks);
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// What the sheet's print markup came to, or <see langword="null"/> when it declared none.
    /// </summary>
    /// <param name="fitToPage">
    /// <c>sheetPr/pageSetUpPr/@fitToPage</c>, which the streamed pass reads because it is a
    /// grandchild of a different element (§3) — the one member of
    /// <see cref="PrintSettings"/> that does not come through this reader.
    /// </param>
    /// <returns>The carrier, or <see langword="null"/>.</returns>
    /// <remarks>
    /// Null when <em>nothing</em> was stated, including the <c>pageSetUpPr</c> flag: §4.1 makes the
    /// member <c>PrintSettings?</c>, so a sheet that says nothing about printing must be
    /// distinguishable from one that says <c>fitToPage="0"</c> and nothing else.
    /// </remarks>
    internal PrintSettings? Settings(bool? fitToPage) =>
        fitToPage is null && !Any
            ? null
            : new PrintSettings(
                fitToPage,
                _pageSetup,
                _printOptions,
                _pageMargins,
                _headerFooter,
                _rowBreaks ?? [],
                _columnBreaks ?? []);

    private PageSetup ReadPageSetup(XmlReader reader)
    {
        var location = ReportLocation.ForSheet(_sheetName);
        return new PageSetup(
            XmlAttributes.ReadIndex(reader.GetAttribute("paperSize"), "pageSetup/@paperSize", _report, location),

            // ST_PositiveUniversalMeasure: a number with a unit suffix, which FS-03 §5.1 parses
            // ("units mm|cm|in|pt|pc|pi"). Verbatim, so the suffix survives to the module that
            // knows the table.
            reader.GetAttribute("paperWidth"),
            reader.GetAttribute("paperHeight"),
            reader.GetAttribute("orientation"),

            // CT_CsPageSetup states none of the five below, nor @cellComments: a chartsheet's are
            // left null and unread (this type's remarks).
            _chartsheet ? null : XmlAttributes.ReadIndex(reader.GetAttribute("scale"), "pageSetup/@scale", _report, location),
            _chartsheet ? null : XmlAttributes.ReadIndex(reader.GetAttribute("fitToWidth"), "pageSetup/@fitToWidth", _report, location),
            _chartsheet ? null : XmlAttributes.ReadIndex(reader.GetAttribute("fitToHeight"), "pageSetup/@fitToHeight", _report, location),
            XmlAttributes.ReadIndex(
                reader.GetAttribute("firstPageNumber"),
                "pageSetup/@firstPageNumber",
                _report,
                location),
            XmlAttributes.ReadOptionalBoolean(
                reader.GetAttribute("useFirstPageNumber"),
                "pageSetup/@useFirstPageNumber",
                _report,
                location),
            _chartsheet ? null : reader.GetAttribute("pageOrder"),
            _chartsheet ? null : reader.GetAttribute("errors"),
            XmlAttributes.ReadOptionalBoolean(
                reader.GetAttribute("blackAndWhite"),
                "pageSetup/@blackAndWhite",
                _report,
                location),
            XmlAttributes.ReadOptionalBoolean(reader.GetAttribute("draft"), "pageSetup/@draft", _report, location),
            _chartsheet ? null : reader.GetAttribute("cellComments"));
    }

    private PrintOptions ReadPrintOptions(XmlReader reader)
    {
        var location = ReportLocation.ForSheet(_sheetName);
        return new PrintOptions(
            XmlAttributes.ReadOptionalBoolean(
                reader.GetAttribute("horizontalCentered"),
                "printOptions/@horizontalCentered",
                _report,
                location),
            XmlAttributes.ReadOptionalBoolean(
                reader.GetAttribute("verticalCentered"),
                "printOptions/@verticalCentered",
                _report,
                location),
            XmlAttributes.ReadOptionalBoolean(
                reader.GetAttribute("gridLines"),
                "printOptions/@gridLines",
                _report,
                location),
            XmlAttributes.ReadOptionalBoolean(
                reader.GetAttribute("headings"),
                "printOptions/@headings",
                _report,
                location));
    }

    private PageMargins ReadPageMargins(XmlReader reader)
    {
        var location = ReportLocation.ForSheet(_sheetName);
        return new PageMargins(
            XmlAttributes.ReadDouble(reader.GetAttribute("left"), "pageMargins/@left", _report, location),
            XmlAttributes.ReadDouble(reader.GetAttribute("right"), "pageMargins/@right", _report, location),
            XmlAttributes.ReadDouble(reader.GetAttribute("top"), "pageMargins/@top", _report, location),
            XmlAttributes.ReadDouble(reader.GetAttribute("bottom"), "pageMargins/@bottom", _report, location),
            XmlAttributes.ReadDouble(reader.GetAttribute("header"), "pageMargins/@header", _report, location),
            XmlAttributes.ReadDouble(reader.GetAttribute("footer"), "pageMargins/@footer", _report, location));
    }

    private HeaderFooter ReadHeaderFooter(XmlReader reader)
    {
        var location = ReportLocation.ForSheet(_sheetName);
        bool? differentFirst = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("differentFirst"),
            "headerFooter/@differentFirst",
            _report,
            location);
        bool? differentOddEven = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("differentOddEven"),
            "headerFooter/@differentOddEven",
            _report,
            location);
        bool? scaleWithDoc = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("scaleWithDoc"),
            "headerFooter/@scaleWithDoc",
            _report,
            location);
        bool? alignWithMargins = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("alignWithMargins"),
            "headerFooter/@alignWithMargins",
            _report,
            location);

        string? odd = null;
        string? oddFooter = null;
        string? even = null;
        string? evenFooter = null;
        string? first = null;
        string? firstFooter = null;

        XmlChildren.Each(reader, name =>
        {
            switch (name)
            {
                // FS-03 §11.1's six strings, with their _xHHHH_ escapes read as in a cell: §11.1 owns
                // the tokenizer and §11.2 the field codes, whose expansions depend on the page being
                // emitted.
                case "oddHeader":
                    odd = XStringEscapes.Decode(XmlText.ReadTrimmed(reader));
                    break;
                case "oddFooter":
                    oddFooter = XStringEscapes.Decode(XmlText.ReadTrimmed(reader));
                    break;
                case "evenHeader":
                    even = XStringEscapes.Decode(XmlText.ReadTrimmed(reader));
                    break;
                case "evenFooter":
                    evenFooter = XStringEscapes.Decode(XmlText.ReadTrimmed(reader));
                    break;
                case "firstHeader":
                    first = XStringEscapes.Decode(XmlText.ReadTrimmed(reader));
                    break;
                case "firstFooter":
                    firstFooter = XStringEscapes.Decode(XmlText.ReadTrimmed(reader));
                    break;
                default:
                    // `headerFooter` has no other child in the transitional schema; anything here
                    // is markup this module does not read and XmlChildren consumes it (§2.3).
                    break;
            }
        });

        return new HeaderFooter(
            differentFirst,
            differentOddEven,
            scaleWithDoc,
            alignWithMargins,
            odd,
            oddFooter,
            even,
            evenFooter,
            first,
            firstFooter);
    }

    private List<PageBreak> ReadBreaks(XmlReader reader, string element, List<PageBreak>? into)
    {
        var location = ReportLocation.ForSheet(_sheetName);
        List<PageBreak> breaks = into ?? [];

        // `@count`/`@manualBreakCount` are ignored and the elements are tallied, the answer FS-01
        // §3 already gives for sharedStrings' own count attributes.
        XmlChildren.Each(reader, name =>
        {
            if (!string.Equals(name, BreakElement, StringComparison.Ordinal))
            {
                return;
            }

            breaks.Add(new PageBreak(
                XmlAttributes.ReadIndex(reader.GetAttribute("id"), element + "/brk/@id", _report, location),
                XmlAttributes.ReadIndex(reader.GetAttribute("min"), element + "/brk/@min", _report, location),
                XmlAttributes.ReadIndex(reader.GetAttribute("max"), element + "/brk/@max", _report, location),
                XmlAttributes.ReadOptionalBoolean(
                    reader.GetAttribute("man"),
                    element + "/brk/@man",
                    _report,
                    location)));
        });

        return breaks;
    }
}
