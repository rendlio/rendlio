using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// One read of <c>xl/workbook.xml</c>: the model, and the part each sheet's <c>r:id</c> addressed.
/// </summary>
/// <param name="Workbook">The workbook model (FS-01 §4.1).</param>
/// <param name="SheetParts">
/// The part for each sheet, keyed by <see cref="Sheet.Index"/> — the sheet's own position in
/// <c>workbook.xml</c>, not its position in <see cref="WorkbookModel.Sheets"/>, which FS-01
/// OPEN-20's dropped entry makes a different number. Total over the model's sheets: a sheet whose
/// relationship the package cannot satisfy is W1003 and ends the read.
/// </param>
public sealed record WorkbookParts(WorkbookModel Workbook, IReadOnlyDictionary<int, OpcPart> SheetParts)
{
    /// <summary>
    /// <c>workbookPr/@defaultThemeVersion</c>, or <see langword="null"/> when the workbook states none: which of
    /// Excel's own themes it takes (FS-01 §6.7.3). For <see cref="ThemeReader.Read"/>.
    /// </summary>
    public int? DefaultThemeVersion { get; init; }
}

/// <summary>
/// Reads <c>xl/workbook.xml</c> into the workbook model: the sheet list in workbook order, the
/// date system, the calculation flags, and the defined names (FS-01 §4.1, §4.5 rule 4, §4.6).
/// </summary>
/// <remarks>
/// <para>This is the part §3 calls "fully parsed (bounded, small)". It is read through
/// <see cref="PartReader"/>, so it inherits §1.4's hardening and the §2.3 Markup Compatibility
/// filter, and it reaches its worksheets only through the part graph — never by part name.</para>
/// <para>What it deliberately does not do: emit the detect-only warnings of §2.2 (W1010–W1013,
/// W1021), which belong to <see cref="DetectOnlyParts"/> — the reader that consumes the
/// part graph — and decide whether a dialog or macro sheet is <em>selected</em> for
/// rendering, which is §4.9's W1024 and belongs to <see cref="UnrenderedSheets"/>, called by the
/// stage that has resolved what to print. Both facts are on the model for them. (A chartsheet is not
/// that rule's since RE-1941: FS-03 §4.3 lays one out, and <see cref="ChartsheetReader"/> reads its
/// part.) The one §4.9
/// rule this reader does own is <c>workbookProtection</c> (W1027): that element is a child of
/// <c>workbook</c>, so no other reader ever sees it.</para>
/// </remarks>
public static class WorkbookReader
{
    private const string WorkbookPropertiesElement = "workbookPr";
    private const string FileVersionElement = "fileVersion";
    private const string CalculationPropertiesElement = "calcPr";
    private const string WorkbookProtectionElement = "workbookProtection";
    private const string WorkbookViewElement = "workbookView";
    private const string SheetElement = "sheet";
    private const string DefinedNameElement = "definedName";

    /// <summary>
    /// Reads the workbook part.
    /// </summary>
    /// <param name="package">The container, already validated by the FS-12 §3 walk.</param>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="governor">The run's governor; its <see cref="ResourceLimits.MaxSheets"/> is enforced here.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>The workbook model, with the members later fronts own left at their empty values.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="graph"/> has no workbook part.</exception>
    /// <exception cref="InvalidContainerException">
    /// The part is malformed (W1004) or a <c>sheet</c> entry addresses a part the package does not
    /// hold (W1003): <c>invalid-input</c>, exit 3.
    /// </exception>
    /// <exception cref="ResourceLimitException">
    /// The workbook declares more sheets than <see cref="ResourceLimits.MaxSheets"/> allows
    /// (FS-12 §5, W8107): <c>resource-limit</c>, exit 4.
    /// </exception>
    public static WorkbookModel Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report)
    {
        WorkbookModel workbook = ReadWithParts(package, graph, governor, report).Workbook;

        // Here no sheet has its cells, and without them no formula gives an area.
        foreach (DefinedName name in workbook.DefinedNames.Where(IsPrintAreaByFormula))
        {
            ReportUnusedPrintName(report, LocationOf(workbook.Sheets, name), name.Name);
        }

        return workbook;
    }

    /// <summary>
    /// §4.6: works out the print areas that are formulas, once the cells have the values that are printed, and reports
    /// each of them.
    /// </summary>
    /// <param name="workbook">The model with its sheets read, and its formulas calculated if the run does so.</param>
    /// <param name="cells">Where the names of that model lead.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>The model, with the areas of every such name that gives any.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// <see cref="WorkbookIntakeReader.Read"/> does not do it: how far a print area goes can be a result, and a run that
    /// calculates the formulas has it only later.
    /// </remarks>
    public static WorkbookModel WithPrintAreas(WorkbookModel workbook, NamedCells cells, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(report);

        if (!workbook.DefinedNames.Any(IsPrintAreaByFormula))
        {
            return workbook;
        }

        List<DefinedName> names = [.. workbook.DefinedNames];
        for (int at = 0; at < names.Count; at++)
        {
            DefinedName name = names[at];
            if (!IsPrintAreaByFormula(name))
            {
                continue;
            }

            ReportLocation location = LocationOf(workbook.Sheets, name);
            IReadOnlyList<NameArea> areas = workbook.Sheets.FirstOrDefault(sheet => sheet.Index == name.LocalSheetId) is { } sheet
                && cells.Of(name, sheet) is { Kind: NameTargetKind.Cells } target
                    ? target.Areas
                    : [];
            if (areas.Count == 0)
            {
                ReportUnusedPrintName(report, location, name.Name);
                continue;
            }

            names[at] = name with { Areas = areas };
            report.Add(Features.F_PARSE_DefinedNames, FeatureStatus.Rendered, location);
        }

        return workbook with { DefinedNames = names };
    }

    /// <summary>
    /// The same read, also returning which part each sheet's <c>r:id</c> addressed — what a caller
    /// needs to hand <see cref="WorksheetReader.Read"/> the right part for a sheet.
    /// </summary>
    /// <param name="package">The container, already validated by the FS-12 §3 walk.</param>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>The model, and the sheet-position → part map.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="graph"/> has no workbook part.</exception>
    /// <exception cref="InvalidContainerException">See <see cref="Read"/>.</exception>
    /// <exception cref="ResourceLimitException">See <see cref="Read"/>.</exception>
    /// <remarks>
    /// The binding lives in <c>workbook.xml</c>'s <c>sheet/@r:id</c> and FS-01 §4.1 gives the model
    /// no member for it (FS-01 <b>OPEN-22</b> carries the same gap for the drawing relationships),
    /// so a caller that needed it had to guess — pairing sheets with worksheet parts by position
    /// among the relationships, which is right for every workbook whose two orders happen to agree
    /// and silently wrong for one whose do not. Returning the map the resolution already built
    /// costs nothing and removes the guess; <see cref="Read"/> stays the surface for a caller that
    /// only wants the model.
    /// </remarks>
    public static WorkbookParts ReadWithParts(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);

        if (graph.Workbook?.Part is not OpcPart part)
        {
            throw new ArgumentException(
                "The part graph has no workbook part; OpcPartGraph.Build does not return one without it.",
                nameof(graph));
        }

        int maxSheets = governor.Limits.MaxSheets;
        WorkbookContent content = PartReader.Read(
                package,
                governor,
                report,
                part,
                PartRequirement.Required,
                reader =>
                {
                    PartRoot.Require(reader, part.Name, PartRoot.Workbook);
                    return ParseWorkbook(reader, maxSheets, report);
                })

            // Unreachable: PartReader returns null only for an *optional* part it skipped (§1.4),
            // and the workbook part is required — a malformed one is W1004 and ends the run first.
            ?? throw new InvalidOperationException("The workbook part yielded no content.");

        // Excel refuses a workbook without a sheet. Without this check the run went on to "no sheet
        // has printable content", and a diagnosis called the workbook read.
        if (content.DeclaredSheetCount == 0)
        {
            throw PartRoot.Refused(part.Name, "it names no sheet");
        }

        if (content.DeclaredSheetCount > maxSheets)
        {
            throw new ResourceLimitException(LimitKind.Sheets, content.DeclaredSheetCount, maxSheets);
        }

        Dictionary<int, OpcPart> sheetParts = [];
        IReadOnlyList<Sheet> sheets = ResolveSheets(graph, part.Name, content.Sheets, sheetParts);
        IReadOnlyList<DefinedName> names = ResolveDefinedNames(report, sheets, content.DefinedNames);

        // §4.1's "workbook.xml: sheet list, date system, calcPr, properties" read faithfully.
        // Recorded even though nothing deviated: FS-09 §3 keeps `rendered` entries out of a
        // convert-mode report and shows them in diagnose, which is where "what did you find in
        // this file" is answered. objectId carries the part name for the reason OPEN-12 sets out.
        report.Add(
            Features.F_PARSE_Workbook,
            FeatureStatus.Rendered,
            ReportLocation.ForObject(null, part.Name));

        return new WorkbookParts(
            new WorkbookModel(
                (content.Strict, content.Date1904) switch
                {
                    (false, false) => DateSystem.Date1900,
                    (false, true) => DateSystem.Date1904,
                    (true, false) => DateSystem.Strict1900,
                    (true, true) => DateSystem.Strict1904,
                },
                sheets,
                names,
                graph.Properties.IsEmpty ? null : graph.Properties,
                new WorkbookDetections(
                    VbaProject: graph.OfRole(PartRole.VbaProject).Any(),
                    ExternalLinks: graph.OfRole(PartRole.ExternalLink).Any(),
                    Connections: graph.OfRole(PartRole.Connections).Any(),
                    PivotCaches: graph.OfRole(PartRole.PivotCacheDefinition).Any(),
                    CustomXml: graph.OfRole(PartRole.CustomXml).Any(),
                    StrictNamespace: graph.StrictNamespace,
                    ManualCalculation: content.ManualCalculation,
                    FullCalcOnLoad: content.FullCalcOnLoad)
                {
                    PrecisionAsDisplayed = content.PrecisionAsDisplayed,
                    ResultsOfNoExcel = content.ResultsOfNoExcel,
                })
            {
                ActiveTab = content.ActiveTab,
            },
            sheetParts)
        {
            DefaultThemeVersion = content.DefaultThemeVersion,
        };
    }

    /// <summary>
    /// One forward pass over the part. Elements are matched on local name and namespace at any
    /// depth, the way the other readers in this project do: the schema puts each of these in
    /// exactly one place, and matching the name rather than tracking a path keeps the loop flat.
    /// </summary>
    private static WorkbookContent ParseWorkbook(XmlReader reader, int maxSheets, ReportBuilder report)
    {
        // The reader stands on the root. §4.4: Excel takes the calendar of a strict workbook from this
        // attribute and from nothing else, not the namespace the part is in and not
        // workbookPr/@dateCompatibility.
        bool strict = string.Equals(reader.GetAttribute("conformance"), "strict", StringComparison.Ordinal);
        bool date1904 = false;
        int? defaultThemeVersion = null;
        bool manualCalculation = false;
        bool fullCalcOnLoad = false;
        bool precisionAsDisplayed = false;
        bool statesItsVersion = false;
        bool statesItsCalculation = false;
        int activeTab = 0;
        bool activeTabSeen = false;
        int declaredSheets = 0;
        int sheetsSeen = 0;
        var sheets = new List<SheetEntry>();
        var names = new List<DefinedNameEntry>();

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element
                || !string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal))
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case WorkbookPropertiesElement:
                    date1904 = XmlAttributes.ReadBoolean(
                        reader.GetAttribute("date1904"),
                        "workbookPr/@date1904",
                        report);
                    defaultThemeVersion = XmlAttributes.ReadIndex(
                        reader.GetAttribute("defaultThemeVersion"),
                        "workbookPr/@defaultThemeVersion",
                        report);
                    break;

                case WorkbookViewElement:
                    // FS-10 §2's --active-sheet, and nothing else, reads this. The schema's own
                    // default for an absent @activeTab is 0, which is the value the local already
                    // holds — so an absent attribute is not a second state and nothing is recorded
                    // for one. A malformed one is XmlAttributes.ReadIndex's W2012, reported at the
                    // schema path like every other unreadable index, and leaves the default
                    // standing; a well-formed value past the end of the sheet list is NOT repaired
                    // here (WorkbookModel.ActiveTab says why the one flag that reads it refuses
                    // instead).
                    //
                    // The first workbookView wins. ST_BookViews is a sequence and Excel writes one;
                    // a file carrying several states several views of one workbook, and the first
                    // is the one a reader opening the file would be put in. Taking the last would
                    // be the same arbitrary choice with a worse property — a hostile file could
                    // move it by appending.
                    if (!activeTabSeen)
                    {
                        activeTabSeen = true;
                        activeTab = XmlAttributes.ReadIndex(
                            reader.GetAttribute("activeTab"),
                            "workbookView/@activeTab",
                            report) ?? 0;
                    }

                    break;

                case WorkbookProtectionElement:
                    // §4.9's "Workbook/sheet protection: W1027 (info), no rendering effect." The
                    // sheet half is WorksheetReader's; this is the workbook half. No location —
                    // the fact is workbook-wide — and no feature occurrence, for the reason
                    // DetectOnlyContent.ReadSheetProtection sets out (FS-01 OPEN-25). Nothing is
                    // put on WorkbookDetections either: §4.1 lists its members and protection is
                    // not among them, because nothing downstream would consult it.
                    report.Warn(ParseWarnings.ProtectionPresent, WarningSeverity.Info, []);
                    break;

                case FileVersionElement:
                    statesItsVersion = true;
                    break;

                case CalculationPropertiesElement:
                    statesItsCalculation = reader.GetAttribute("calcId") is not (null or "" or "0");
                    // §4.5 rule 4: both flags change nothing at M1 — cached values still render —
                    // and both are report-visible. Only calcMode="manual" is named there, so that
                    // is the only value distinguished; "auto"/"autoNoTable" are the absence of it.
                    manualCalculation = string.Equals(
                        reader.GetAttribute("calcMode"),
                        "manual",
                        StringComparison.Ordinal);
                    fullCalcOnLoad = XmlAttributes.ReadBoolean(
                        reader.GetAttribute("fullCalcOnLoad"),
                        "calcPr/@fullCalcOnLoad",
                        report);
                    precisionAsDisplayed = reader.GetAttribute("fullPrecision") is { } precision
                        && !XmlAttributes.ReadBoolean(precision, "calcPr/@fullPrecision", report);
                    break;

                case SheetElement:
                    // The position in the `sheets` element, taken before the @name check and kept
                    // whatever happens next. §4.6's @localSheetId addresses this number, so an
                    // entry that is dropped has to leave a gap: renumbering from the surviving
                    // entries would move every later sheet up one and silently re-bind the
                    // sheet-scoped print names after it (FS-01 OPEN-20).
                    int position = sheetsSeen++;

                    if (reader.GetAttribute("name") is not { Length: > 0 } name)
                    {
                        // @name is required by the schema, so this element declares no sheet —
                        // there is nothing to call it and nothing can reference it. It is dropped,
                        // but not silently: its `r:id` may address a perfectly renderable
                        // worksheet part, and a sheet that would have printed and does not is
                        // `unsupported` by §7's status policy. FS-01 states no rule and offers no
                        // warning code for schema-invalid markup here, so the occurrence is the
                        // whole report entry and the reading is recorded as OPEN-20.
                        report.Add(
                            Features.F_PARSE_Workbook,
                            FeatureStatus.Unsupported,
                            ReportLocation.ForObject(null, SheetPath(position)),
                            "A sheets/sheet element carries no @name, which the schema requires; "
                                + "the sheet is not in the model and nothing it addresses is "
                                + "rendered. Later sheets keep their position, so a sheet-scoped "
                                + "defined name still binds to the sheet it named.");
                        break;
                    }

                    declaredSheets++;

                    // Counted past the cap but not retained: the W8107 message quotes how many
                    // sheets the workbook declares, and a hostile file may declare millions.
                    if (sheets.Count < maxSheets)
                    {
                        sheets.Add(new SheetEntry(
                            name,
                            ReadVisibility(reader.GetAttribute("state"), name, report),
                            reader.GetAttribute("id", OoxmlNamespaces.OfficeDocumentRelationships),
                            position,
                            XmlAttributes.ReadIndex(
                                reader.GetAttribute("sheetId"),
                                "sheet/@sheetId",
                                report,
                                ReportLocation.ForSheet(name))));
                    }

                    break;

                case DefinedNameElement:
                    // The same schema-invalid shape as a nameless sheet, and much lower stakes:
                    // nothing addresses a name that has none — §4.6's built-ins are matched by
                    // spelling — so dropping it changes no rendering and owes no occurrence. No
                    // index shifts either, because nothing indexes defined names. Recorded in
                    // OPEN-20 alongside the sheet case rather than reported per file.
                    if (reader.GetAttribute("name") is not { Length: > 0 } definedName)
                    {
                        break;
                    }

                    string? statedSheet = reader.GetAttribute("localSheetId");
                    int? localSheetId = XmlAttributes.ReadIndex(
                        statedSheet,
                        "definedName/@localSheetId",
                        report,
                        ReportLocation.ForObject(null, definedName));

                    // XmlText.Read leaves the reader on the element's end tag, so the outer
                    // Read() below continues with the next sibling.
                    names.Add(new DefinedNameEntry(
                        definedName,
                        localSheetId,
                        ForWholeWorkbook: statedSheet is null,
                        XmlText.Read(reader)));
                    break;

                default:
                    break;
            }
        }

        return new WorkbookContent(
            strict,
            date1904,
            defaultThemeVersion,
            manualCalculation,
            fullCalcOnLoad,
            precisionAsDisplayed,
            !statesItsVersion || !statesItsCalculation,
            activeTab,
            declaredSheets,
            sheets,
            names);
    }

    private static SheetVisibility ReadVisibility(string? state, string sheet, ReportBuilder report) =>
        state switch
        {
            null or "visible" => SheetVisibility.Visible,
            "hidden" => SheetVisibility.Hidden,
            "veryHidden" => SheetVisibility.VeryHidden,

            // Outside ST_SheetState. Reported rather than assumed, because reading a hidden sheet
            // as visible would print a sheet the workbook does not show (FS-01 OPEN-19).
            _ => Unknown(state, sheet, report),
        };

    private static SheetVisibility Unknown(string state, string sheet, ReportBuilder report)
    {
        // Located by sheet: W2010's message carries the schema path and not the sheet, so without
        // this a workbook with three bad @state values would emit three identical warnings and
        // name none of the sheets that were defaulted to visible.
        report.Warn(
            ParseWarnings.UnknownEnumValue,
            WarningSeverity.Warn,
            [state, "sheet/@state"],
            ReportLocation.ForSheet(sheet));
        return SheetVisibility.Visible;
    }

    // The `sheets` element is 1-based here, the way an XPath predicate reads, so the report names
    // "the first sheet element" rather than an off-by-one the operator has to decode.
    private static string SheetPath(int position) =>
        string.Format(CultureInfo.InvariantCulture, "sheets/sheet[{0}]", position + 1);

    /// <summary>
    /// Turns the <c>sheet</c> entries into model sheets, in workbook order. Everything a worksheet
    /// part carries — rows, columns, merges, hyperlinks, its own detections — is left empty here:
    /// this reader has read <c>workbook.xml</c> and nothing else.
    /// </summary>
    private static List<Sheet> ResolveSheets(
        OpcPartGraph graph,
        string workbookPart,
        IReadOnlyList<SheetEntry> entries,
        Dictionary<int, OpcPart> parts)
    {
        var sheets = new List<Sheet>(entries.Count);
        foreach (SheetEntry entry in entries)
        {
            GraphPart? target = entry.RelationshipId is null
                ? null
                : graph.Related(workbookPart, entry.RelationshipId);

            // Part is null for a relationship the package cannot satisfy and for an external
            // target alike — a sheet is neither. This is one of the three cases FS-01 §1.1's
            // W1003 row names: "missing sheet target".
            if (target?.Part is null)
            {
                throw InvalidContainerException.Identity(
                    ParseWarnings.RequiredPartMissing,
                    DescribeMissingSheet(entry, target));
            }

            sheets.Add(new Sheet(
                entry.Index,
                entry.SheetId,
                entry.Name,
                SheetPartContentTypes.KindOf(graph.ContentTypes.For(target.Part.Name)),
                entry.Visibility,
                RightToLeft: false,
                SheetFormat.Unspecified,
                Columns: [],
                Rows: [],
                Merges: [],
                Hyperlinks: [],
                ConditionalFormatting: [],
                ConditionalFormattingExtensions: [],
                SparklineGroups: [],
                Print: null,
                SheetDetections.None,
                Drawings: []));

            // Keyed on the sheet's own workbook position, which is what Sheet.Index carries and
            // what a caller matches on — never a position in this list, which FS-01 OPEN-20's
            // dropped entry makes a different number.
            parts[entry.Index] = target.Part;
        }

        return sheets;
    }

    /// <summary>
    /// Parses every defined name against §4.6's grammar. A name that fails is kept — with its
    /// text — and reported: §4.6 makes it W1023, "ignored for print", and still reported.
    /// </summary>
    private static List<DefinedName> ResolveDefinedNames(
        ReportBuilder report,
        IReadOnlyList<Sheet> sheets,
        IReadOnlyList<DefinedNameEntry> entries)
    {
        var names = new List<DefinedName>(entries.Count);
        foreach (DefinedNameEntry entry in entries)
        {
            bool matched = DefinedNameGrammar.TryParse(entry.Text, out IReadOnlyList<NameArea>? areas);
            names.Add(new DefinedName(entry.Name, entry.LocalSheetId, entry.Text, areas ?? []));

            var location = ReportLocation.ForObject(SheetNameOf(sheets, entry.LocalSheetId), entry.Name);

            if (matched)
            {
                report.Add(Features.F_PARSE_DefinedNames, FeatureStatus.Rendered, location);
                continue;
            }

            // A formula may still give a sheet its print area, but only from the cells, which are not read yet.
            if (IsPrintAreaByFormula(names[^1]))
            {
                continue;
            }

            // §7's status policy decides which of the two this is, and it turns on whether the
            // name would have changed printed output: a print name Rendlio cannot read means the
            // sheet paginates from something other than what the file asked for, which is
            // "unsupported" and exit 2. Any other name — a constant, a formula, a dynamic range —
            // gives no sheet its print area or titles, so it is "skipped" — a status FS-09 §4's
            // ladder does not list among its disjuncts. It read "and stays at exit 1" until
            // §4.6's scoping below took W1023 off those names (2026-11-27, RE-1148); with the
            // warning gone the occurrence is all that is left, and the run exits 0.
            //
            // A print name for the whole workbook is one of those others. Excel prints every sheet
            // as if the name were not there, whether or not it can be read (measured, §4.6), and
            // PrintNames.For does the same, so an unreadable one costs no page anything. An
            // @localSheetId that is there and cannot be read is not this case: that name was meant
            // for a sheet.
            bool print = !entry.ForWholeWorkbook
                && (string.Equals(entry.Name, DefinedName.PrintArea, StringComparison.Ordinal)
                    || string.Equals(entry.Name, DefinedName.PrintTitles, StringComparison.Ordinal));

            // §4.6 scopes W1023 to the two print built-ins (FS-01 OPEN-18(c), settled). The code
            // reads "ignored for print", and about `TaxRate = 0.19` that sentence is not merely
            // noisy but false: the name was never for print, nothing was ignored, and the
            // workbook renders exactly as the file asks. Every ordinary workbook carrying a
            // constant or a formula name took the warning, so the warning said nothing about the
            // workbooks that actually lost a print area. Scoped, W1023 means one thing again. A
            // non-print name still records its `F-PARSE-defined-names` `skipped` occurrence
            // below, so nothing became silent — only the sentence that was wrong went away.
            //
            // That occurrence is written before anything has asked for the name. A chart, a shape, a
            // conditional format, a calculated cell or the print area itself may come from it later,
            // so its sentence says what the name is and leaves open who uses it.
            if (print)
            {
                ReportUnusedPrintName(report, location, entry.Name);
                continue;
            }

            report.Add(
                Features.F_PARSE_DefinedNames,
                FeatureStatus.Skipped,
                location,
                "A defined name is not a literal reference union; it sets no print area and no print titles itself. "
                + "This entry does not say whether a chart, a formula or anything else in the workbook uses it.");
        }

        return names;
    }

    private static void ReportUnusedPrintName(ReportBuilder report, ReportLocation location, string name)
    {
        report.Warn(ParseWarnings.DefinedNameNotReferenceUnion, WarningSeverity.Warn, [name], location);
        report.Add(
            Features.F_PARSE_DefinedNames,
            FeatureStatus.Unsupported,
            location,
            "A print defined name is not a literal reference union, nor a formula whose areas can be worked out; "
            + "the print area or titles it declares are not applied.");
    }

    /// <summary>Whether a name is the print area of one sheet and not written as an area.</summary>
    private static bool IsPrintAreaByFormula(DefinedName name) =>
        name.LocalSheetId is not null
        && !name.IsReferenceUnion
        && string.Equals(name.Name, DefinedName.PrintArea, StringComparison.Ordinal);

    private static ReportLocation LocationOf(IReadOnlyList<Sheet> sheets, DefinedName name) =>
        ReportLocation.ForObject(SheetNameOf(sheets, name.LocalSheetId), name.Name);

    // Searched by Sheet.Index rather than by list position: the two agree for every workbook a
    // producer writes, and OPEN-20's dropped-entry path is exactly the case where they do not.
    private static string? SheetNameOf(IReadOnlyList<Sheet> sheets, int? localSheetId)
    {
        if (localSheetId is not int index)
        {
            return null;
        }

        foreach (Sheet sheet in sheets)
        {
            if (sheet.Index == index)
            {
                return sheet.Name;
            }
        }

        return null;
    }

    private static string DescribeMissingSheet(SheetEntry entry, GraphPart? target) => target is null
        ? string.Format(
            CultureInfo.InvariantCulture,
            "sheet '{0}' ({1})",
            entry.Name,
            entry.RelationshipId is null
                ? "the sheet declares no r:id"
                : string.Format(
                    CultureInfo.InvariantCulture,
                    "r:id '{0}' is not a relationship of the workbook part",
                    entry.RelationshipId))
        : string.Format(
            CultureInfo.InvariantCulture,
            "{0} (target of sheet '{1}' not in the package)",
            target.Target,
            entry.Name);

    /// <summary>One <c>sheets/sheet</c> element, before its <c>r:id</c> has been resolved.</summary>
    /// <param name="Name">The <c>@name</c>.</param>
    /// <param name="Visibility">The <c>@state</c>, defaulted and reported per §4.1.</param>
    /// <param name="RelationshipId">The <c>r:id</c>, or null when the element declares none.</param>
    /// <param name="Index">
    /// The element's 0-based position in the <c>sheets</c> element — what becomes
    /// <see cref="Sheet.Index"/> and what <c>@localSheetId</c> addresses. Not the position in this
    /// list: a dropped entry leaves a gap (OPEN-20).
    /// </param>
    /// <param name="SheetId">
    /// The <c>@sheetId</c>, or null when the element declares none or an unreadable one — a
    /// W2010 has already been raised for the latter. Required by the schema; carried because
    /// FS-11 §2.3's calc-chain check keys on it (FS-01 OPEN-31).
    /// </param>
    private sealed record SheetEntry(
        string Name,
        SheetVisibility Visibility,
        string? RelationshipId,
        int Index,
        int? SheetId);

    /// <summary>One <c>definedNames/definedName</c> element, before its text has been parsed.</summary>
    /// <param name="Name">The <c>@name</c>.</param>
    /// <param name="LocalSheetId">The <c>@localSheetId</c>, or null when it is absent or unreadable.</param>
    /// <param name="ForWholeWorkbook">Whether <c>@localSheetId</c> is absent.</param>
    /// <param name="Text">The element's text.</param>
    private sealed record DefinedNameEntry(string Name, int? LocalSheetId, bool ForWholeWorkbook, string Text);

    /// <summary>What one pass over the part found.</summary>
    private sealed record WorkbookContent(
        bool Strict,
        bool Date1904,
        int? DefaultThemeVersion,
        bool ManualCalculation,
        bool FullCalcOnLoad,
        bool PrecisionAsDisplayed,
        bool ResultsOfNoExcel,
        int ActiveTab,
        int DeclaredSheetCount,
        IReadOnlyList<SheetEntry> Sheets,
        IReadOnlyList<DefinedNameEntry> DefinedNames);
}
