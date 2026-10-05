using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-01 §4.9's detect-only <b>content</b> rules, plus §4.8's hyperlinks — the worksheet children
/// that are read for what they say about the sheet rather than for anything they put on the page.
/// </summary>
/// <remarks>
/// <para>One instance per worksheet pass. It accumulates the three facts §4.1's
/// <see cref="SheetDetections"/> has members for and the streamed pass discovers
/// (<c>dataValidations</c>, <c>tableParts</c>, phonetic markup), builds the §4.8 hyperlink list,
/// and emits the per-sheet report entries in <see cref="Complete"/> — the two warnings whose
/// templates need a whole-sheet answer (W1015's count, W1025's displayed-or-not) cannot be
/// emitted while the sheet is still being read.</para>
/// <para><b>Not on the <see cref="IWorksheetElementHandler"/> seam.</b> That seam exists for the
/// elements FS-01 §3 hands to a <em>sibling module</em>; these are FS-01's own, so the streamed
/// pass owns them the way it owns <c>cols</c> and <c>sheetFormatPr</c>, and
/// <see cref="DeferredWorksheetElements"/> keeps only the cases still waiting for their
/// module.</para>
/// <para><b>No cell content is read.</b> A <c>dataValidation</c>'s <c>formula1</c>/<c>formula2</c>
/// children and a <c>hyperlink</c>'s display text are consumed unread: FS-09 §5 forbids cell
/// contents in the report, and nothing downstream of this milestone consumes them.</para>
/// </remarks>
internal sealed class DetectOnlyContent(ReportBuilder report, string sheetName)
{
    /// <summary>The one wording for every <c>F-PARSE-hyperlinks</c> occurrence (FS-09 §6).</summary>
    private const string HyperlinksDetail =
        "A hyperlink is present and produces nothing on the page (FS-01 §4.8). Link styling comes "
        + "from the cell's own format like any other cell, so the text still renders as the file "
        + "formats it; the clickable annotation is M4. A hyperlink whose @ref names no rectangle "
        + "this grid can address (FS-01 §4.2) is dropped from the model as well, and says so with "
        + "its own W1016.";

    private const string ValidationsDetail =
        "Data-validation rules are present and skipped (FS-01 §4.9). Dropdown arrows, input "
        + "messages and error alerts are screen-only — Excel prints none of them — so the printed "
        + "output is unaffected.";

    private const string PhoneticPresentDetail =
        "Phonetic (furigana) guide text is present and not rendered (FS-01 §4.9). No cell in this "
        + "sheet asks for it to be displayed, so nothing that would have printed is missing.";

    private const string PhoneticDisplayedDetail =
        "Phonetic (furigana) guide text is present and a rendered cell asks for it to be "
        + "displayed (FS-01 §4.9, c/@ph). Rendlio does not lay out guide text until M5, so the "
        + "cell renders its base text alone and the row is shorter than Excel would print it.";

    private readonly List<Hyperlink> _hyperlinks = [];
    private int _validations;
    private bool _tables;
    private bool _phonetic;
    private bool _phoneticDisplayed;

    /// <summary>The sheet's hyperlinks, in document order (§4.8).</summary>
    internal IReadOnlyList<Hyperlink> Hyperlinks => _hyperlinks;

    /// <summary>
    /// Reads <c>dataValidations</c>: §4.9 counts the rules and reports each, and nothing about
    /// them reaches the page.
    /// </summary>
    /// <param name="reader">The reader, on the <c>dataValidations</c> start tag.</param>
    internal void ReadDataValidations(XmlReader reader) => ForEachChild(
        reader,
        "dataValidation",
        child =>
        {
            _validations++;

            // @sqref is the range list the rule guards — a reference, never a value, so it is
            // safe for the report and is the only thing that tells two rules apart. It may name
            // several ranges separated by spaces, which FS-09 §2's free-form `ref` carries
            // verbatim; a rule without one names nothing, and the sheet is all that can be said.
            string? sqref = child.GetAttribute("sqref");
            report.Add(
                Features.F_PARSE_DataValidation,
                FeatureStatus.Skipped,
                sqref is { Length: > 0 }
                    ? ReportLocation.ForCell(sheetName, sqref)
                    : ReportLocation.ForSheet(sheetName),
                ValidationsDetail);
        });

    /// <summary>
    /// Reads <c>sheetProtection</c>: §4.9 — W1027 (info), "no rendering effect".
    /// </summary>
    /// <param name="reader">The reader, on the <c>sheetProtection</c> start tag.</param>
    /// <remarks>
    /// A warning and no feature occurrence. FS-01 registers no protection feature id, and §7's
    /// list of detections that take <c>skipped</c> is a status <em>policy</em> rather than a list
    /// of things that owe an occurrence — <c>calcChain</c> is in that same list and §2.2 makes it
    /// silent outright. Protection changes nothing about what prints, so the info warning is the
    /// whole of "we saw it". FS-01 OPEN-24.
    /// </remarks>
    internal void ReadSheetProtection(XmlReader reader)
    {
        report.Warn(
            ParseWarnings.ProtectionPresent,
            WarningSeverity.Info,
            [],
            ReportLocation.ForSheet(sheetName));
        XmlSubtree.Skip(reader);
    }

    /// <summary>
    /// Reads <c>tableParts</c>: the sheet declares table (listObject) formatting.
    /// </summary>
    /// <param name="reader">The reader, on the <c>tableParts</c> start tag.</param>
    /// <remarks>
    /// The flag only. W1026 and the <c>F-PARSE-tables</c> occurrence belong to
    /// <see cref="DetectOnlyParts"/>, because §2.2 attributes them to the table <em>part</em> and
    /// one code emitted from two places is a duplicate the report cannot dedupe — a sheet whose
    /// <c>tableParts</c> lists three tables would otherwise be warned about twice over.
    /// </remarks>
    internal void ReadTableParts(XmlReader reader)
    {
        _tables = true;
        XmlSubtree.Skip(reader);
    }

    /// <summary>
    /// Reads <c>hyperlinks</c> into the model (§4.8).
    /// </summary>
    /// <param name="reader">The reader, on the <c>hyperlinks</c> start tag.</param>
    /// <param name="graph">The part graph, for resolving <c>r:id</c> to an external target.</param>
    /// <param name="partName">The worksheet part, which is what the <c>r:id</c> is relative to.</param>
    internal void ReadHyperlinks(XmlReader reader, OpcPartGraph graph, string partName) => ForEachChild(
        reader,
        "hyperlink",
        child =>
        {
            string? declared = child.GetAttribute("ref");
            string? relationshipId = child.GetAttribute("id", OoxmlNamespaces.OfficeDocumentRelationships);

            // Every hyperlink is an occurrence whether or not it lands in the model: it is
            // present in the file and this milestone renders nothing for it either way. The
            // location is what the file said, so a dropped one still names where it claimed to be.
            report.Add(
                Features.F_PARSE_Hyperlinks,
                FeatureStatus.Skipped,
                declared is { Length: > 0 }
                    ? ReportLocation.ForCell(sheetName, declared)
                    : ReportLocation.ForSheet(sheetName),
                HyperlinksDetail);

            if (declared is not { Length: > 0 }
                || !A1Reference.TryParseRectangle(declared, out CellRange range))
            {
                // §4.8 states no rule for a @ref that names no addressable rectangle. W1016 is
                // the module's only code for a reference it cannot place, and the same reading
                // FS-01 OPEN-23 (a) already applies to a malformed c/@r; the hyperlink is dropped
                // rather than clamped, because a clamped one would cover cells the file never
                // linked. FS-01 OPEN-26.
                report.Warn(
                    ParseWarnings.CellOutsideSheetLimits,
                    WarningSeverity.Warn,
                    [declared ?? string.Empty],
                    ReportLocation.ForSheet(sheetName));
                return;
            }

            _hyperlinks.Add(new Hyperlink(
                range,
                ExternalTarget(graph, partName, relationshipId),
                NullIfEmpty(child.GetAttribute("location")),
                NullIfEmpty(child.GetAttribute("tooltip"))));
        });

    /// <summary>
    /// Records phonetic (furigana) markup found while streaming the sheet (§4.9).
    /// </summary>
    /// <param name="displayed">
    /// Whether the construct is one that <em>displays</em> guide text — §4.9's "flag set on a
    /// rendered cell", which is <c>c/@ph</c> and nothing else. <c>col/@phonetic</c> and the
    /// <c>rPh</c>/<c>phoneticPr</c> markup inside a string are presence, not display.
    /// </param>
    internal void RecordPhonetic(bool displayed)
    {
        _phonetic = true;
        _phoneticDisplayed |= displayed;
    }

    /// <summary>
    /// Emits the per-sheet entries and assembles what the sheet was found to contain.
    /// </summary>
    /// <param name="comments">Whether a comment, threaded-comment or VML note part hangs off this sheet.</param>
    /// <param name="embeddedObjects">Whether an OLE object or ActiveX control hangs off this sheet.</param>
    /// <returns>The sheet's detections (§4.1).</returns>
    internal SheetDetections Complete(bool comments, bool embeddedObjects)
    {
        var location = ReportLocation.ForSheet(sheetName);

        if (_validations > 0)
        {
            // One warning for the sheet carrying the count, because that is what W1015's template
            // asks for; the per-rule occurrences went in as the rules were read.
            report.Warn(
                ParseWarnings.DataValidationSkipped,
                WarningSeverity.Warn,
                [_validations],
                location);
        }

        if (_phonetic)
        {
            // §4.9's escalation: info + skipped while the markup is merely present, warn +
            // unsupported (exit 2) once a rendered cell asks for it to be displayed. One code,
            // one template, and the optional clause is the template's argument.
            report.Warn(
                ParseWarnings.PhoneticGuidePresent,
                _phoneticDisplayed ? WarningSeverity.Warn : WarningSeverity.Info,
                [_phoneticDisplayed ? ParseWarnings.PhoneticDisplayedDetail : string.Empty],
                location);

            report.Add(
                Features.F_PARSE_Phonetic,
                _phoneticDisplayed ? FeatureStatus.Unsupported : FeatureStatus.Skipped,
                location,
                _phoneticDisplayed ? PhoneticDisplayedDetail : PhoneticPresentDetail);
        }

        return new SheetDetections(comments, _validations, _tables, embeddedObjects, _phonetic);
    }

    /// <summary>
    /// The external target of a hyperlink relationship, or <see langword="null"/> for an internal
    /// link (§4.8: <c>@r:id</c> resolves through the sheet's rels with <c>TargetMode="External"</c>).
    /// </summary>
    /// <remarks>
    /// Recorded verbatim and never dereferenced — the graph never opened it either, and FS-01 §7
    /// forbids network access outright. A relationship the sheet does not declare, or one that is
    /// not external, yields null: an <c>@r:id</c> pointing inside the package is not a target this
    /// model can carry, and inventing a URI for it would put a link in the model the file never
    /// wrote.
    /// </remarks>
    private static string? ExternalTarget(OpcPartGraph graph, string partName, string? relationshipId)
    {
        if (relationshipId is not { Length: > 0 })
        {
            return null;
        }

        GraphPart? target = graph.Related(partName, relationshipId);
        return target is { External: true } ? NullIfEmpty(target.Target) : null;
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    /// <summary>
    /// Walks the direct children of the element the reader is on, handing each one that matches
    /// <paramref name="localName"/> in the SpreadsheetML namespace to <paramref name="read"/>, and
    /// consuming every child whole afterwards.
    /// </summary>
    /// <remarks>
    /// The depth guard and the namespace test are the same ones <see cref="WorksheetReader"/>'s
    /// own loops keep, and for the same reason: a name matched at any depth lets markup nested
    /// inside a producer's extension be read as the sheet's own, and an element merely stepped
    /// over leaves its children exposed to the next iteration (FS-01 OPEN-23 (f)).
    /// <paramref name="read"/> is therefore an attribute reader — it must not move the cursor.
    /// </remarks>
    private static void ForEachChild(XmlReader reader, string localName, Action<XmlReader> read)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return;
            }

            if (reader.NodeType != XmlNodeType.Element || reader.Depth != depth + 1)
            {
                continue;
            }

            if (string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal)
                && string.Equals(reader.LocalName, localName, StringComparison.Ordinal))
            {
                read(reader);
            }

            XmlSubtree.Skip(reader);
        }
    }
}
