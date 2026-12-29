using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-01 §4.9's detect-only <b>content</b> rules, plus §4.8's hyperlinks — the worksheet children
/// that are read for what they say about the sheet rather than for anything they put on the page.
/// </summary>
/// <remarks>
/// <para>One instance per worksheet pass. It accumulates the four facts §4.1's
/// <see cref="SheetDetections"/> has members for and the streamed pass discovers
/// (<c>dataValidations</c>, <c>tableParts</c>, phonetic markup, <c>picture</c>), builds the §4.8
/// hyperlink list,
/// and emits the per-sheet report entries in <see cref="Complete"/> — the two warnings whose
/// templates need a whole-sheet answer (W1015's count, W1025's displayed-or-not) cannot be
/// emitted while the sheet is still being read.</para>
/// <para><b>Not one of <see cref="WorksheetChildren"/>'s.</b> That router holds the elements
/// FS-01 §3 hands to a <em>sibling module</em> — §4.7's merges and §4.10's print carrier; these
/// are FS-01's own, so the streamed pass owns them the way it owns <c>cols</c> and
/// <c>sheetFormatPr</c>.</para>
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
        + "formats it; the clickable annotation is M4. Two shapes are dropped from the model as "
        + "well and are still counted here: a @ref naming no rectangle this grid can address "
        + "(FS-01 §4.2), which says so with its own W1016, and a hyperlink element carrying no "
        + "@ref at all, which the schema requires and which names nothing for a warning to quote.";

    private const string ValidationsDetail =
        "Data-validation rules are present and skipped (FS-01 §4.9). Dropdown arrows, input "
        + "messages and error alerts are screen-only — Excel prints none of them — so the printed "
        + "output is unaffected.";

    private const string PhoneticPresentDetail =
        "Phonetic (furigana) guide text is present and not rendered (FS-01 §4.9). No cell in this "
        + "sheet asks for it to be displayed, so nothing that would have printed is missing.";

    private const string PhoneticDisplayedDetail =
        "Phonetic (furigana) guide text is present and a rendered cell asks for it to be "
        + "displayed (FS-01 §4.9, c/@ph). Rendlio Sheets does not lay out guide text until M5, so the "
        + "cell renders its base text alone and the row is shorter than Excel would print it.";

    private readonly List<Hyperlink> _hyperlinks = [];
    private readonly List<string> _tableRelationshipIds = [];
    private int _validations;
    private bool _tables;
    private bool _phonetic;
    private bool _phoneticDisplayed;
    private bool _background;

    /// <summary>The sheet's hyperlinks, in document order (§4.8).</summary>
    internal IReadOnlyList<Hyperlink> Hyperlinks => _hyperlinks;

    /// <summary>The <c>tablePart/@r:id</c> values, in document order; <see cref="TableReader"/> follows them.</summary>
    internal IReadOnlyList<string> TableRelationshipIds => _tableRelationshipIds;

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
    /// whole of "we saw it". FS-01 OPEN-25.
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
    /// Reads <c>tableParts</c>: that the sheet has tables, and the ids of their parts.
    /// </summary>
    /// <param name="reader">The reader, on the <c>tableParts</c> start tag.</param>
    /// <remarks>
    /// No warning here. W1026 and the <c>F-PARSE-tables</c> occurrence belong to
    /// <see cref="DetectOnlyParts"/>, because §2.2 attributes them to the table <em>part</em> and
    /// one code emitted from two places is a duplicate the report cannot dedupe — a sheet whose
    /// <c>tableParts</c> lists three tables would otherwise be warned about twice over.
    /// </remarks>
    internal void ReadTableParts(XmlReader reader)
    {
        _tables = true;
        ForEachChild(reader, "tablePart", child =>
        {
            if (child.GetAttribute("id", OoxmlNamespaces.OfficeDocumentRelationships) is { } id)
            {
                _tableRelationshipIds.Add(id);
            }
        });
    }

    /// <summary>
    /// Reads <c>picture</c>: the sheet declares a background image (§3, §4.9).
    /// </summary>
    /// <param name="reader">The reader, on the <c>picture</c> start tag.</param>
    /// <remarks>
    /// <para>The flag only. <c>W3015</c> and the
    /// <c>F-LAY-background</c> occurrence are FS-03 §10's — a sheet background is a print
    /// question, and §10 is where the reading that Excel never prints one is stated. Raising
    /// them here would put a W3xxx in the parse module and leave §10 asserting a silence it does
    /// not own.</para>
    /// <para><b>The <c>@r:id</c> is not read.</b> It resolves to an §2.1 <c>image</c> part the
    /// graph already records, and nothing consumes it: §10 never prints the background, so a
    /// target carried here would be a fact with no reader — the shape FS-01 <b>OPEN-22</b>
    /// exists to keep out of the model. The presence of the element is the whole fact, which is
    /// why an <c>r:id</c> naming no relationship, or none at all, changes nothing about what is
    /// reported.</para>
    /// </remarks>
    internal void ReadBackground(XmlReader reader)
    {
        _background = true;
        XmlSubtree.Skip(reader);
    }

    /// <summary>
    /// Reads <c>hyperlinks</c> into the model (§4.8).
    /// </summary>
    /// <param name="reader">The reader, on the <c>hyperlinks</c> start tag.</param>
    /// <param name="graph">The part graph, for resolving <c>r:id</c> to an external target.</param>
    /// <param name="partName">The worksheet part, which is what the <c>r:id</c> is relative to.</param>
    internal void ReadHyperlinks(XmlReader reader, OpcPartGraph graph, string partName)
    {
        // Built once for the element rather than asking the graph per hyperlink. `graph.Related`
        // is a linear scan of every relationship in the package, and a sheet may declare tens of
        // thousands of hyperlinks against FS-12's 10 000-entry package cap — which would make
        // this the one unbounded scan in the pass. Built here rather than in the pass so a sheet
        // with no `hyperlinks` element pays nothing for it.
        Dictionary<string, GraphPart>? relationships = null;

        ForEachChild(
            reader,
            "hyperlink",
            child =>
            {
                string? raw = child.GetAttribute("ref");

                // Every hyperlink is an occurrence whether or not it lands in the model: it is
                // present in the file and this milestone renders nothing for it either way. The
                // location is what the file said, so a dropped one still names where it claimed
                // to be.
                report.Add(
                    Features.F_PARSE_Hyperlinks,
                    FeatureStatus.Skipped,
                    raw is { Length: > 0 }
                        ? ReportLocation.ForCell(sheetName, raw)
                        : ReportLocation.ForSheet(sheetName),
                    HyperlinksDetail);

                if (raw is not { Length: > 0 } declared)
                {
                    // @ref is required by the schema, so this element declares no range at all —
                    // a different fact from a range that cannot be placed, and one W1016 cannot
                    // state: its template quotes a reference and there is none to quote. FS-01
                    // offers no code for schema-invalid markup, so the occurrence above is the
                    // whole report entry — the same reading OPEN-20 takes for a `sheet` element
                    // with no @name. FS-01 OPEN-27 (a).
                    return;
                }

                if (!A1Reference.TryParseRectangle(declared, out CellRange range))
                {
                    // §4.8 states no rule for a @ref that names no addressable rectangle. W1016 is
                    // the module's only code for a reference it cannot place, and the same reading
                    // FS-01 OPEN-23 (a) already applies to a malformed c/@r; the hyperlink is
                    // dropped rather than clamped, because a clamped one would cover cells the
                    // file never linked. Quoted and located exactly as WorksheetReader.ReadCell
                    // raises the same code — FS-09 §2's `ref` is free-form and already carries
                    // non-cell values. FS-01 OPEN-27 (a).
                    report.Warn(
                        ParseWarnings.CellOutsideSheetLimits,
                        WarningSeverity.Warn,
                        [declared],
                        ReportLocation.ForCell(sheetName, declared));
                    return;
                }

                relationships ??= SheetRelationships(graph, partName);
                _hyperlinks.Add(new Hyperlink(
                    range,
                    ExternalTarget(
                        relationships,
                        child.GetAttribute("id", OoxmlNamespaces.OfficeDocumentRelationships)),
                    NullIfEmpty(child.GetAttribute("location")),
                    NullIfEmpty(child.GetAttribute("tooltip"))));
            });
    }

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

        // No W1015. §4.9 makes a data-validation rule an occurrence and nothing else: validation
        // constrains what a user may *type*, and Excel prints a validated cell exactly as it
        // prints an unvalidated one — so "36 data-validation rules skipped" named a count of
        // rules whose skipping changed not one mark on the page, and charged an exit 1 for it.
        // The per-rule `F-PARSE-data-validation` `skipped` occurrences, each carrying its own
        // @sqref, went in as the rules were read and are unchanged; a consumer that wants the
        // count reads their `count`, which is the same number the warning used to state.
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

        return new SheetDetections(
            comments,
            _validations,
            _tables,
            embeddedObjects,
            _phonetic,
            _background);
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
    /// wrote. The hyperlink still stands, still covers its range, and is still reported — it just
    /// carries no destination, which is what an internal link with no <c>@location</c> also looks
    /// like. FS-01 <b>OPEN-27 (c)</b> records that reading and its discovery task.
    /// </remarks>
    private static string? ExternalTarget(
        Dictionary<string, GraphPart> relationships,
        string? relationshipId)
    {
        if (relationshipId is not { Length: > 0 })
        {
            return null;
        }

        return relationships.TryGetValue(relationshipId, out GraphPart? target) && target.External
            ? NullIfEmpty(target.Target)
            : null;
    }

    /// <summary>
    /// The relationships the worksheet part declares, keyed by <c>r:id</c>.
    /// </summary>
    /// <remarks>
    /// Ids are unique per source part rather than per package (two sheets may each declare an
    /// <c>rId1</c>), so filtering by <see cref="GraphPart.Source"/> first is what makes the id a
    /// key at all. Part names fold case-insensitively per FS-12 §3.2, which is
    /// <see cref="OpcPartName.Comparer"/>'s rule; the ids themselves are XML attribute values and
    /// are compared ordinally, exactly as <see cref="OpcPartGraph.Related"/> compares them.
    /// </remarks>
    private static Dictionary<string, GraphPart> SheetRelationships(OpcPartGraph graph, string partName)
    {
        var declared = new Dictionary<string, GraphPart>(StringComparer.Ordinal);
        foreach (GraphPart part in graph.Parts)
        {
            if (OpcPartName.Comparer.Equals(part.Source, partName))
            {
                // First wins, matching Related's scan order: a .rels part that declares one id
                // twice is markup no producer writes, and picking a different one here than the
                // rest of the pass picks would be worse than either choice.
                _ = declared.TryAdd(part.RelationshipId, part);
            }
        }

        return declared;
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
