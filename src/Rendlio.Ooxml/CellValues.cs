using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>What one <c>c</c> element carried: its value and, when it has one, its formula.</summary>
/// <param name="Value">The value per FS-01 §4.3 — <see cref="CellValue.Blank"/> when there is none.</param>
/// <param name="Formula">The formula per FS-01 §4.5, or <see langword="null"/> for a literal.</param>
/// <remarks>
/// <c>c/@ph</c> is deliberately absent. §4.3 routes it to §4.9's detect-only channel, whose rule
/// is that the flag on a rendered cell <em>is</em> "displayed" — W1025 at warn and
/// <c>F-PARSE-phonetic</c> <c>unsupported</c>, read by <see cref="WorksheetReader"/> straight into
/// <c>DetectOnlyContent</c>. One channel, one read: a second one here would parse the same
/// attribute twice and emit two identical W2010 for a malformed value.
/// </remarks>
/// <param name="LinkText">The formula's text if it calls <c>HYPERLINK</c> (FS-01 §4.8), else <see langword="null"/>.</param>
/// <param name="SharedIndex">The <c>f/@si</c> of a shared formula: the cells it was filled into have it and no text.</param>
internal readonly record struct CellContent(
    CellValue Value,
    CellFormula? Formula,
    string? LinkText = null,
    string? SharedIndex = null);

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
/// <para>Internal for the reason every collaborator of <see cref="WorksheetReader"/> is: both
/// halves are FS-01, so both live in this assembly, and the public surface stays the model
/// contract §4.1 states.</para>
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
/// FS-01 §4.3's <c>c/@t</c> table and §4.5's formula rules, in full: every value kind §4.1
/// admits, the fourteen error literals, the shared-string table, inline rich text, and the §4.4
/// inverse for <c>t="d"</c>.
/// </summary>
/// <remarks>
/// <para>Every row of §4.3's table that can fail has one documented outcome and one warning code,
/// and both are here rather than downstream: W1017 for a shared-string index that addresses
/// nothing, W1018 for an error literal outside the fourteen, W1019 for a <c>v</c> that does not
/// round-trip as a finite number, and W1022 for a <c>t="d"</c> value the §4.4 inverse refuses.
/// Nothing is guessed and nothing is silent — FS-00 §3's R2 wants the entry recorded where the
/// decision is made, which for a cell value is here.</para>
/// <para>The formula side is §4.5 rules 1 and 2 in full: the kind is recorded, the text is not
/// (M1 always stores <see langword="null"/>) unless it calls <c>HYPERLINK</c> (§4.8), the master
/// <c>@ref</c> of a shared or array formula is discarded, and the cell's <b>own</b> <c>v</c> — or its own
/// <c>is</c> — is the only value source. §4.5 rule 3's report side is FS-11 §2.2's and is raised
/// over the finished model by <c>Rendlio.Recalc</c>; what this reader owes it is an accurate
/// <see cref="CellFormula.HasCachedValue"/>.</para>
/// <para>The readings §4.3 does not state are recorded as FS-01 <b>OPEN-30</b>: a <c>t="b"</c>
/// value that is no <c>xsd:boolean</c>, a <c>t="d"</c> value that is not ISO 8601 at all, a
/// <c>t="s"</c> index that is not a number, a <c>@t</c> outside the seven rows, and an <c>is</c> on
/// a cell that is not an inline string. Its sixth reading — where an unknown error literal's text lives — is
/// <b>settled</b>: <see cref="CellValue.Error.Literal"/> carries it (§4.1, §4.3).</para>
/// </remarks>
internal sealed class TypedCellValueReader : ICellValueReader
{
    /// <summary>
    /// The wording for every §4.3 occurrence that renders something other than what the cell
    /// declares. One string per (feature, status) aggregate because
    /// <see cref="ReportBuilder.Add"/> keeps the first non-null detail — a per-cell wording would
    /// be a lottery over which one the report shows. The per-cell specifics are in the warnings.
    /// </summary>
    internal const string ApproximatedDetail =
        "A cell value could not be read as the type its @t declares and was rendered as the "
        + "literal text the file carries instead: an unparseable number (W1019), an error literal "
        + "outside FS-01 §4.3's fourteen (W1018), an ISO date the §4.4 inverse refuses (W1022), a "
        + "boolean that is none of 0, 1, true and false, or a @t outside §4.3's table (both W2010).";

    /// <summary>
    /// The wording for a §4.3 occurrence whose content is not rendered at all. Separate from
    /// <see cref="ApproximatedDetail"/> because the statuses are separate aggregates.
    /// </summary>
    internal const string SkippedDetail =
        "A cell's t=\"s\" index does not address the shared-string table, so FS-01 §4.3 renders "
        + "the cell blank (W1017). Classified skipped rather than unsupported: the string the "
        + "file names is not there to render, which is an input-data deficiency and not an engine "
        + "capability gap — the distinction FS-11 §2.2 draws for the same species of loss.";

    /// <summary>The wording for a <c>t="d"</c> value the §4.4 inverse refuses.</summary>
    internal const string DateApproximatedDetail =
        "A t=\"d\" cell carries an ISO 8601 value FS-01 §4.4's inverse does not map to a serial — "
        + "a date before the workbook's epoch, a value carrying a UTC offset, or one that is not "
        + "an ISO 8601 date-time at all. FS-01 §4.3 keeps it as text (W1022), so the cell prints "
        + "the stored characters rather than a formatted date.";

    private const string ValueElement = "v";
    private const string FormulaElement = "f";
    private const string InlineStringElement = "is";

    /// <summary>
    /// <c>xsd:dateTime</c> and <c>xsd:date</c> as <c>t="d"</c> spells them, with no offset — the
    /// offset forms are deliberately absent, because §4.3 makes a value "carrying a UTC offset"
    /// its own W1022 branch rather than something to normalise away. Ordered widest-first only
    /// for readability; <see cref="DateTime.TryParseExact(string, string[], IFormatProvider, DateTimeStyles, out DateTime)"/>
    /// tries them all. Every separator is quoted so no format character can be re-read from a
    /// culture, and the culture passed is invariant regardless (FS-01 §7).
    /// </summary>
    private static readonly string[] IsoDateTimeFormats =
    [
        "yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'FFFFFFF",
        "yyyy'-'MM'-'dd'T'HH':'mm':'ss",
        "yyyy'-'MM'-'dd'T'HH':'mm",
        "yyyy'-'MM'-'dd",
    ];

    private readonly ReportBuilder _report;
    private readonly IReadOnlyList<RichText> _sharedStrings;
    private readonly RichTextReader _strings;
    private readonly DateSystem _dateSystem;

    /// <summary>Creates the reader for one workbook.</summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="sharedStrings">
    /// The table <see cref="SharedStringReader"/> built, indexed by <c>t="s"</c>. Empty for a
    /// workbook that points at no shared-string part — in which case every <c>t="s"</c> index is
    /// out of range, which is exactly what §4.3 says to report.
    /// </param>
    /// <param name="strings">
    /// The workbook's rich-text reader, for <c>t="inlineStr"</c>. The same instance the
    /// shared-string pass used, because W2009 is once per workbook (§5).
    /// </param>
    /// <param name="dateSystem">The workbook's date system, for the <c>t="d"</c> inverse (§4.4).</param>
    /// <exception cref="ArgumentNullException">Any reference argument is null.</exception>
    internal TypedCellValueReader(
        ReportBuilder report,
        IReadOnlyList<RichText> sharedStrings,
        RichTextReader strings,
        DateSystem dateSystem)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(sharedStrings);
        ArgumentNullException.ThrowIfNull(strings);

        _report = report;
        _sharedStrings = sharedStrings;
        _strings = strings;
        _dateSystem = dateSystem;
    }

    /// <inheritdoc/>
    public CellContent Read(XmlReader reader, ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(location);

        // Read before the children are walked: XmlText.Read, XmlSubtree.Skip and
        // RichTextReader.Read all move the reader off this element, and an XmlReader's attributes
        // go with its position.
        string? type = reader.GetAttribute("t");

        // §4.3: "@cm/@vm (rich-value metadata) are ignored; the cached v renders." Not read at
        // all — resolving @cm through xl/metadata.xml is FS-11 §2.5's dynamic-versus-CSE
        // classification, which is that module's and needs the metadata part this one never opens.
        string? raw = null;
        RichText? inline = null;
        FormulaKind? formula = null;
        string? linkText = null;
        string? sharedIndex = null;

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
                        // §4.3: the text a formula gave keeps the blanks around it, also where the
                        // file does not ask for that. `f` stands before `v`, so it is known by now.
                        raw = formula is not null && string.Equals(type, "str", StringComparison.Ordinal)
                            ? XmlText.Read(reader)
                            : XmlText.ReadTrimmed(reader);
                        break;

                    case FormulaElement:
                        // §4.5 rule 1: the kind is the whole record. The text is let go unless it
                        // makes a link of the cell (§4.8), and the @si is what a cell has in place
                        // of the text when the formula was filled into it from another one.
                        formula = KindOf(reader.GetAttribute("t"));
                        sharedIndex = formula is FormulaKind.Shared ? reader.GetAttribute("si") : null;
                        linkText = LinkTextOf(XmlText.Read(reader));
                        break;

                    // §4.3: "`is` element, same structure as `si` (§5)". Read only for the type
                    // that spends it, so an `is` on a cell that declares another type cannot add
                    // an F-PARSE-inline-strings occurrence for a string nothing renders
                    // (OPEN-30 (f)).
                    case InlineStringElement when string.Equals(type, "inlineStr", StringComparison.Ordinal):
                        inline = _strings.Read(reader, () => location);
                        break;

                    default:
                        // Anything a producer adds — `extLst`, or `is` on a cell that is not an
                        // inline string: consumed whole, so the streamed pass never reads a cell's
                        // children as cells.
                        XmlSubtree.Skip(reader);
                        break;
                }
            }
        }

        // §4.3: an empty `v` is no `v`, and one of blanks is empty by now. openpyxl writes one on every
        // formula it saves, because it evaluates none (§4.5 rule 3). `str` is the one type an empty
        // value belongs to: <f>""</f><v></v> is a formula whose saved value is the empty string.
        if (raw is { Length: 0 } && !string.Equals(type, "str", StringComparison.Ordinal))
        {
            raw = null;
        }

        return new CellContent(
            ValueOf(type, raw, inline, location),
            FormulaOf(formula, raw, inline),
            linkText,
            sharedIndex);
    }

    // Excel's own limit for a formula. A longer one is no formula Excel would have saved.
    private const int MaxFormulaLength = 8_192;

    private static string? LinkTextOf(string text) =>
        text.Length <= MaxFormulaLength && FormulaText.CallsHyperlink(text)
            ? text
            : null;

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

    // A formula cell keeps its record whether or not a cached value was saved (§4.5 rule 3); a
    // cell with no `f` has no record at all. FS-11 §2.2 defines "no cached result" as "no `v`
    // child AND no `is` child", so an inline string is a cached value like any other.
    private static CellFormula? FormulaOf(FormulaKind? kind, string? raw, RichText? inline) =>
        kind is FormulaKind value
            ? new CellFormula(value, raw is not null || inline is not null, null)
            : null;

    private CellValue ValueOf(string? type, string? raw, RichText? inline, ReportLocation location) => type switch
    {
        null or "n" => Numeric(raw, location),
        "s" => SharedString(raw, location),
        "str" => raw is null
            ? CellValue.Blank.Instance
            : new CellValue.Text(RichText.Plain(XStringEscapes.Decode(raw))),
        "inlineStr" => inline is null ? CellValue.Blank.Instance : new CellValue.Text(inline),
        "b" => Boolean(raw, location),
        "e" => ErrorLiteral(raw, location),
        "d" => IsoDate(raw, location),
        _ => UnknownType(type, raw, location),
    };

    private CellValue Numeric(string? raw, ReportLocation location)
    {
        if (raw is null)
        {
            // No `v`: an empty cell, or a formula whose cached value the producer did not save.
            // Both are Blank, and neither is a deviation — §4.1 makes Blank a value.
            return CellValue.Blank.Instance;
        }

        // NumberStyles.Float is xsd:double's lexical space as this reader can accept it: a sign, a
        // decimal point and an exponent. No thousands separators, and InvariantCulture because
        // FS-01 §7 forbids reading the ambient one.
        //
        // IsFinite is not belt-and-braces. §4.3 asks for a *round-trip* parse, and TryParse is
        // wider than that in two ways the flags do not control: it matches the invariant culture's
        // NaN / Infinity / -Infinity symbols whatever NumberStyles says, and since .NET Core 3.0 it
        // returns true with ±∞ for a literal that overflows the type (1e309). Neither is a round
        // trip of anything, so both take §4.3's failure branch — Text(raw) + W1019 — and not a
        // value. Accepting one would also be the last chance to catch it: Rendlio.Ir's
        // CanonicalJsonBuilder.FormatPt throws on a non-finite double, so a ~1 KB file would exit 5
        // instead of being reported.
        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
            && double.IsFinite(number))
        {
            return new CellValue.Number(number);
        }

        // No argument: W1019's template names the loss and nothing else. `raw` is the cell's own
        // content, and FS-09 §5 keeps it out of the report — see FS-01 §Warning codes. The
        // characters still reach the *model* one line down, where they render.
        Warn(ParseWarnings.UnparseableNumericValue, [], location);
        return Approximated(raw, location);
    }

    private CellValue SharedString(string? raw, ReportLocation location)
    {
        if (raw is null)
        {
            return CellValue.Blank.Instance;
        }

        // §4.3: "`v` = 0-based index; out of range → Blank + W1017". NumberStyles.None is the
        // lexical space of the unsigned integer an index is — no sign, no separators; the blanks
        // around it are gone already — so a negative or non-numeric `v` addresses nothing and takes
        // the same branch as an index past the end of the table (OPEN-30 (c)).
        if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            && index < _sharedStrings.Count)
        {
            // §5: the table holds the RichText objects themselves, so every cell sharing an index
            // shares one instance rather than a copy.
            return new CellValue.Text(_sharedStrings[index]);
        }

        // No argument, and the two branches above are why: an index that parses is a pointer into
        // the string table, but one that does not is the cell's own characters, and W1017 arrives
        // here without knowing which it holds. Publishing it would leak the second to protect the
        // first (FS-09 §5, FS-01 §Warning codes and OPEN-30 (c)).
        Warn(ParseWarnings.SharedStringIndexOutOfRange, [], location);
        _report.Add(Features.F_PARSE_CellValues, FeatureStatus.Skipped, location, SkippedDetail);
        return CellValue.Blank.Instance;
    }

    private CellValue Boolean(string? raw, ReportLocation location)
    {
        switch (raw)
        {
            case null:
                return CellValue.Blank.Instance;

            // §4.3: xsd:boolean's four words, in lower case only.
            case "0" or "false":
                return new CellValue.Boolean(false);
            case "1" or "true":
                return new CellValue.Boolean(true);
        }

        // Outside the set §4.3 declares, and FS-01 offers no W1xxx code for that. W2010 is the
        // module's own "Unknown enum value '{v}' on {attr}; default used." and is what
        // XmlAttributes already uses for the same question about an attribute (FS-01 OPEN-19); the
        // extension to this element's text is recorded as OPEN-30 (a). FALSE is the default,
        // because it is the value `0` names and the one a missing flag means everywhere else in
        // the format.
        //
        // The extension stops at the value. `raw` here is a cell's content, not an attribute's
        // token, so the marker goes in the hole instead: every other W2010 site quotes markup and
        // keeps doing so, and this one leaves the subject and the location to say what happened
        // (FS-09 §5, FS-01 §Warning codes and OPEN-30 (a)).
        Warn(ParseWarnings.UnknownEnumValue, [ParseWarnings.WithheldValue, "c/v (@t=\"b\")"], location);
        _report.Add(Features.F_PARSE_CellValues, FeatureStatus.Approximated, location, ApproximatedDetail);
        return new CellValue.Boolean(false);
    }

    private CellValue ErrorLiteral(string? raw, ReportLocation location)
    {
        if (raw is null)
        {
            return CellValue.Blank.Instance;
        }

        if (Errors.Of(raw) is CellError known)
        {
            return new CellValue.Error(known);
        }

        // §4.3: "anything else → Unknown, rendered as the literal text, W1018" — and §4.1 gives
        // the kind somewhere to hold that text, so the characters reach FS-02 §13 as data rather
        // than surviving only in the warning (OPEN-30 (e), settled). Still `approximated`: the
        // literal prints, but the file names an error kind this engine has no semantics for, and
        // NUM/bool-error's probe records that Excel refuses to load such a cell at all — so
        // nothing measures what it would display and `rendered` would be a claim, not a reading.
        // No argument. The literal is a cell's content — that is the whole point of the `Literal`
        // member below — so it travels on the value, where a formatter can reach it, and not in
        // the report (FS-09 §5, FS-01 §Warning codes).
        Warn(ParseWarnings.UnknownErrorLiteral, [], location);
        _report.Add(Features.F_PARSE_CellValues, FeatureStatus.Approximated, location, ApproximatedDetail);
        return new CellValue.Error(CellError.Unknown, raw);
    }

    private CellValue IsoDate(string? raw, ReportLocation location)
    {
        if (raw is null)
        {
            return CellValue.Blank.Instance;
        }

        if (DateTime.TryParseExact(
                raw,
                IsoDateTimeFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime parsed)
            && DateSerial.SerialFrom(parsed, _dateSystem) is double serial)
        {
            // §4.3: "converted to a serial per §4.4 inverse mapping". The model holds the serial,
            // not the DateTime: every other numeric cell that displays as a date holds one too, so
            // FS-02 has a single input.
            //
            // Recorded per *cell* — the unit the location states — because a t="d" cell is rare
            // and where it is is the actionable half, the same reason F-PARSE-inline-strings is
            // per-cell. Its neighbours F-PARSE-cell-values and F-PARSE-formula-cached count sheets
            // instead; see the note in WorksheetReader.Complete for why the units differ.
            _report.Add(Features.F_PARSE_DateSystems, FeatureStatus.Rendered, location);
            return new CellValue.Number(serial);
        }

        // §4.3's two named branches — "date before the system epoch or carrying a UTC offset" —
        // plus a third the FS does not name: a `v` that is not an ISO 8601 date-time at all. All
        // three are the same loss and §4.3 gives the first two the same treatment, so the third
        // joins them rather than being read as something else (OPEN-30 (b)).
        // No argument: `raw` is the cell's own date string, and §4.3 hands it to the model as
        // Text one statement later, which is where it belongs (FS-09 §5, FS-01 §Warning codes).
        Warn(ParseWarnings.IsoDateOutOfRange, [], location);
        _report.Add(
            Features.F_PARSE_DateSystems,
            FeatureStatus.Approximated,
            location,
            DateApproximatedDetail);
        return new CellValue.Text(RichText.Plain(raw));
    }

    private CellValue UnknownType(string? type, string? raw, ReportLocation location)
    {
        // A @t outside ST_CellType. §4.3's table has seven rows and no otherwise-clause, so the
        // reading is the one the table itself uses for a `v` that does not match its declared type
        // — render the characters the file carries — plus W2010 for the attribute that is outside
        // its declared set, the same code XmlAttributes raises for every other such attribute
        // (OPEN-30 (d)).
        Warn(ParseWarnings.UnknownEnumValue, [type, "c/@t"], location);

        if (raw is null)
        {
            // Nothing was declared and nothing is lost, so there is no occurrence to record: the
            // cell is as blank as it would have been with no @t at all.
            return CellValue.Blank.Instance;
        }

        return Approximated(raw, location);
    }

    private CellValue.Text Approximated(string raw, ReportLocation location)
    {
        _report.Add(Features.F_PARSE_CellValues, FeatureStatus.Approximated, location, ApproximatedDetail);
        return new CellValue.Text(RichText.Plain(raw));
    }

    private void Warn(string code, IReadOnlyList<object?> messageArgs, ReportLocation location) =>
        _report.Warn(code, WarningSeverity.Warn, messageArgs, location);
}

/// <summary>
/// FS-01 §4.3's error-literal table: the fourteen literals the format spells, and nothing else.
/// </summary>
/// <remarks>
/// <para>A lookup rather than a <c>switch</c> chain so the fourteen sit in one list that can be
/// read against the FS at a glance, and ordinal comparison because an error literal is not a word
/// in any culture — <c>#N/A</c> lower-cased or Turkish-I-folded is a different string and must
/// not match.</para>
/// <para>The pairs are the single source: <see cref="Literals"/> and the lookup are both derived
/// from <c>Rows</c>, so the order is the array's rather than <see cref="Dictionary{TKey,TValue}"/>
/// enumeration order — an implementation detail this type should not publish — and a literal
/// cannot be added to one and forgotten in the other.</para>
/// </remarks>
internal static class Errors
{
    /// <summary>§4.3's error row, in the order the FS table spells it.</summary>
    private static readonly (string Literal, CellError Error)[] Rows =
    [
        ("#NULL!", CellError.Null),
        ("#DIV/0!", CellError.Div0),
        ("#VALUE!", CellError.Value),
        ("#REF!", CellError.Ref),
        ("#NAME?", CellError.Name),
        ("#NUM!", CellError.Num),
        ("#N/A", CellError.NA),
        ("#GETTING_DATA", CellError.GettingData),
        ("#SPILL!", CellError.Spill),
        ("#CALC!", CellError.Calc),
        ("#FIELD!", CellError.Field),
        ("#CONNECT!", CellError.Connect),
        ("#BLOCKED!", CellError.Blocked),
        ("#PYTHON!", CellError.Python),
    ];

    private static readonly Dictionary<string, CellError> Table =
        Rows.ToDictionary(static row => row.Literal, static row => row.Error, StringComparer.Ordinal);

    /// <summary>
    /// The literals §4.3 names, in its order. Read by the fixture that writes one cell per
    /// literal, so the two lists cannot drift: a literal added here and nowhere else fails
    /// <c>CellTypesFixtureTests.The_fixture_walks_the_same_literals_the_reader_knows</c> rather
    /// than going silently untested.
    /// </summary>
    internal static IReadOnlyList<string> Literals { get; } = [.. Rows.Select(static row => row.Literal)];

    /// <summary>
    /// The error a literal names.
    /// </summary>
    /// <param name="literal">The <c>v</c> text of a <c>t="e"</c> cell.</param>
    /// <returns>
    /// The error, or <see langword="null"/> for a literal outside the fourteen — §4.3's
    /// <see cref="CellError.Unknown"/> case, which the caller reports.
    /// </returns>
    internal static CellError? Of(string literal) =>
        Table.TryGetValue(literal, out CellError error) ? error : null;
}
