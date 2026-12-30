using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml;
using Rendlio.Harness.Pipeline;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Harness.Cli;

/// <summary>
/// FS-13 §3 step 4's workbook half: chart frames from <c>xl/drawings/drawing*.xml</c> and
/// conditional-formatting ranges from <c>conditionalFormatting/@sqref</c> in each
/// <c>xl/worksheets/sheet*.xml</c>, read in-process through <c>Rendlio.Ooxml</c>.
/// </summary>
/// <remarks>
/// <para><strong>One XML entry point, and it is the engine's hardened one.</strong> Every part read
/// below is opened with <see cref="GuardedPackage"/> under <see cref="ResourceLimits.Defaults"/> and
/// driven through <see cref="GuardedXml.CreateReader"/> — the arrangement RENDLIO005 exists to make
/// structural and the one <see cref="HostileFileScreen"/> already uses for FS-13 §1.5 step 2. The
/// relationship graph is walked with <see cref="OpcRelationships"/> and
/// <see cref="RelationshipRegistry"/>, so which part is a worksheet and which is a drawing is the
/// engine's answer rather than a filename pattern.</para>
/// <para><strong>Markup Compatibility is resolved by the engine's own filter, through its
/// report-free overload — FS-13 <c>OPEN-26</c>.</strong> Each of the three SpreadsheetML parts this
/// reader opens is wrapped once, where it is opened, in
/// <c>AlternateContent.CreateReader(XmlReader, Action)</c>: the same understood set, the same
/// first-satisfiable-<c>mc:Choice</c>-then-<c>mc:Fallback</c> order, the same splice depth and the
/// same <c>mc:Ignorable</c> capture as the reporting overload every engine part reader takes through
/// <c>PartReader</c>. Only the record differs — no W1029 and no <c>F-PARSE-mc-compat</c>
/// occurrence — and no <c>Rendlio.Report</c> type appears in the signature, so
/// <c>HrnTableTests.The_tool_cannot_reach_a_compat_report</c> still holds. That overload's own
/// remarks name this consumer: "an out-of-band probe that produces no compat report at all".</para>
/// <para><strong>A wrap, not a check, and there are three of them for four walks.</strong> What this
/// replaced was a predicate each of the four walks called at the top of its loop, with
/// <see cref="Anchor"/> — which consumes a subtree — needing its own call inside: the arrangement
/// <c>AlternateContent</c>'s remarks warn about, since "a helper is something a reader can forget to
/// call". A decorator wrapped once where the part is opened covers every node of it at every depth,
/// so <see cref="Anchor"/> reads through the filter without holding a rule about it and a fifth walk
/// added later inherits it. What each walk still owns is its own drop count — see
/// <see cref="Dropped"/>. The <c>.rels</c> parts are deliberately <em>not</em> wrapped, which is the
/// engine's answer and not an omission: <c>PartReader</c>'s <c>applyMarkupCompatibility</c> is false
/// for <c>[Content_Types].xml</c> and every <c>.rels</c> part, "where Markup Compatibility has no
/// meaning", so <see cref="Relationships"/> keeps the bare guarded reader.</para>
/// <para><strong>Two <c>using</c>s over one ownership chain, at each of the three sites.</strong>
/// The decorator disposes the reader it wraps and the guarded reader's <c>CloseInput</c> disposes
/// the part stream, so the outer claim already closes all three and the inner one is a second
/// <c>Dispose</c> on a closed <see cref="System.Xml.XmlReader"/> — a no-op. <c>PartReader</c> holds
/// the same composition through a single owner and says why ("a <c>using</c> on each would claim
/// the same object twice — harmless, but it contradicts the documented ownership"); it can, because
/// its wrap is <em>conditional</em> and CA2000's dispose analysis therefore still sees a path on
/// which the guarded reader is the one disposed. Here the wrap is unconditional, that analysis
/// loses the first object across the reassignment, and the choice is between the second no-op call
/// and a suppression bought with nothing.</para>
/// <para><strong>Why not the model.</strong> <c>Sheet.ConditionalFormatting</c> carries these very
/// ranges, and the reader that fills it — <c>ConditionalFormattingReader</c> — is
/// <see langword="internal"/> to <c>Rendlio.Ooxml</c>; the public route to it,
/// <c>WorksheetReader.Read</c>, takes a <c>ReportBuilder</c>, and
/// <c>HrnTableTests.The_tool_cannot_reach_a_compat_report</c> asserts that nothing in this project
/// binds a <c>Rendlio.Report</c> type. That assertion is the HRN namespace's whole guarantee — an
/// HRN diagnostic can never reach a user's compat report — so the read is composed out of the
/// report-free half of that library's surface instead. What that costs is the <c>@sqref</c> token
/// grammar, reimplemented in <see cref="Sqref"/> against FS-01 §4.2 and §4.6 and against
/// <c>A1Reference</c>'s documented behaviour — the one duplication in this file, filed as a
/// follow-up of RE-637 with the three ways out costed.</para>
/// <para><strong>The engine now reads drawing anchors, and this is a second reading of them.</strong>
/// It was not when this file was written (measured 2026-11-21: nothing under <c>src/</c> mentioned
/// <c>twoCellAnchor</c> or <c>oneCellAnchor</c>); FS-03 §14 landed with <c>Rendlio.Ooxml.DrawingReader</c>
/// and <c>Rendlio.Layout.AnchorGeometry</c>, so the engine takes every anchor of a sheet's drawing
/// part into <c>Sheet.Drawings</c> and resolves it to a rectangle. <strong>The duplication is
/// deliberate and stays.</strong> This project binds no <c>Rendlio.Report</c> type — the constraint
/// <c>HrnTableTests.The_tool_cannot_reach_a_compat_report</c> asserts — and every route into
/// <c>DrawingReader</c> takes a <c>ReportBuilder</c>: <c>Read</c> takes one directly, and
/// <c>Parse</c> takes one because a coordinate outside its lexical space is a W2010. So this pass is
/// the <em>same</em> duplication, for the <em>same</em> reason and with the same costing, that
/// <see cref="Sqref"/> already is — and it is narrower than the engine's: FS-13 §3 step 4 asks for
/// chart frames alone, so only <c>a:graphicData</c> whose <c>@uri</c> is
/// <see cref="ChartGraphicUri"/> is admitted here, and <c>xdr:absoluteAnchor</c> is not read at all.
/// <c>Rendlio.Charts.ChartParts</c> still reads a chart part's own elements for FS-05 §12's report
/// entries and never its frame, so it is not a third reading.</para>
/// <para><strong>The one clock.</strong> <see cref="ResourceGovernor"/> measures FS-12 §8's
/// wall-clock deadline, so this read is not the pure function the rest of this project is — the
/// same deviation, for the same reason and with the same limits,
/// <see cref="HostileFileScreen"/> records. A deadline can only turn a read into a recorded
/// refusal; it cannot change the regions a successful read produces.</para>
/// </remarks>
internal sealed class WorkbookProbeReader : IWorkbookProbeReader
{
    /// <summary>
    /// The <c>xdr:</c> namespace of <c>xl/drawings/drawing*.xml</c> (ECMA-376 Part 1 §20.5).
    /// </summary>
    /// <remarks>
    /// <c>OoxmlNamespaces.SpreadsheetDrawing</c> — which <c>Rendlio.Ooxml.DrawingReader</c>
    /// dispatches its whole walk on — is this same string, and it <em>is</em> reachable: this
    /// project references <c>src/Rendlio.Ooxml</c> and the constant is <see langword="public"/>.
    /// It is spelled again rather than imported so that the test can pin it —
    /// <c>WorkbookProbeReaderTests</c> holds both this and <see cref="ChartGraphicUri"/> against the
    /// committed fixture bytes, and an assertion written against the engine's constant would read
    /// the value it is pinning instead of the fixture's. Where a namespace is an <em>input</em> to a
    /// synthetic drawing those tests import <c>OoxmlNamespaces</c> directly; only these two pinned
    /// values are local copies.
    /// </remarks>
    internal const string SpreadsheetDrawingNamespace =
        "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";

    /// <summary>
    /// The <c>a:graphicData/@uri</c> that makes an anchor a <em>chart</em> frame.
    /// </summary>
    /// <remarks>
    /// <para>FS-13 §3 step 4 asks for "chart frames" and names both anchor elements as their source,
    /// so the anchor element is not the discriminator — what an anchor holds is. A picture
    /// (<c>xdr:pic</c>) and an embedded object are anchored the same way and are not chart frames,
    /// so admitting them would put a probe box, and with it FS-13 §3.1's chart attribution, over a
    /// bitmap. The same URI is <c>Rendlio.Charts.ChartParts.ChartNamespace</c>; that project is not
    /// referenced here, and the value is pinned against a fixture's own bytes instead.</para>
    /// <para><strong>One value, not two: a <c>chartEx</c> frame is deliberately not admitted, and
    /// FS-13 §3 decided it rather than this file (RE-1338).</strong> Excel's own chartEx frames carry
    /// <c>…/office/drawing/2014/chartex</c> here, so a treemap or a sunburst is no probe box —
    /// measured on <c>spec/fixtures/CHT/chartex/input.xlsx</c>. Widening this constant alone would
    /// change nothing anyway: Excel wraps each of those frames in an <c>mc:Choice Requires="cx1"</c>
    /// that FS-01 §2.3 rejects, so what the <see cref="Anchor"/> walk is handed is the
    /// <c>mc:Fallback</c>'s <c>xdr:sp</c> and no <c>a:graphicData</c> reaches the comparison. The
    /// engine agrees on both halves — <c>DrawingReader.Graphic()</c> maps the ChartML and diagram
    /// URIs only, so a chartEx frame is <c>GraphicFrameContent.Other</c> in its model too (FS-05
    /// §1).</para>
    /// <para><strong>RE-1321 is what changes that, and it owes this constant an edit.</strong> It
    /// widens <c>OoxmlNamespaces.Understood</c> with <c>cx1</c> <em>and</em>
    /// <c>DrawingReader.Graphic()</c> with the chartEx URI. The first half arrives here for free —
    /// the probe resolves through the engine's own filter, so the <c>xdr:graphicFrame</c> would start
    /// reaching this walk — but the second does not: the mapping it widens is
    /// <c>DrawingReader.Graphic()</c>, a <see langword="private"/> method no probe calls, and the
    /// discriminator is spelled and pinned here instead. Landing RE-1321 without widening this
    /// value leaves the harness reading a frame the engine calls a chart and calling it something
    /// else.</para>
    /// </remarks>
    internal const string ChartGraphicUri = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    /// <summary>
    /// Column letters per A1 token. FS-01 §4.2: "at most 3" — <c>XFD</c> is the last column, so a
    /// fourth letter cannot name one.
    /// </summary>
    /// <remarks>
    /// The engine's own <c>A1Reference.MaxColumnLetters</c> is the same 3 and is
    /// <see langword="internal"/>, which is the same visibility wall the grammar itself is behind
    /// (see the type's remarks). Held as a constant rather than a literal because
    /// <see cref="TryCell"/> uses it to bound the accumulation, not merely to check a length.
    /// </remarks>
    private const int MaxColumnLetters = 3;

    private const string SheetsElement = "sheets";
    private const string SheetElement = "sheet";
    private const string NameAttribute = "name";
    private const string IdAttribute = "id";
    private const string ConditionalFormattingElement = "conditionalFormatting";
    private const string SqrefAttribute = "sqref";
    private const string TwoCellAnchorElement = "twoCellAnchor";
    private const string OneCellAnchorElement = "oneCellAnchor";
    private const string FromElement = "from";
    private const string ToElement = "to";
    private const string ExtElement = "ext";
    private const string ColElement = "col";
    private const string ColOffElement = "colOff";
    private const string RowElement = "row";
    private const string RowOffElement = "rowOff";
    private const string GraphicDataElement = "graphicData";
    private const string UriAttribute = "uri";
    private const string CxAttribute = "cx";
    private const string CyAttribute = "cy";

    private readonly string workbookPath;

    /// <summary>Reads one workbook's probe regions.</summary>
    /// <param name="workbookPath">The workbook's path; it need not exist.</param>
    /// <exception cref="ArgumentNullException"><paramref name="workbookPath"/> is null.</exception>
    internal WorkbookProbeReader(string workbookPath)
    {
        ArgumentNullException.ThrowIfNull(workbookPath);

        this.workbookPath = workbookPath;
    }

    /// <inheritdoc/>
    public string Describe => Relative(workbookPath);

    /// <inheritdoc/>
    public WorkbookProbeOutcome Read(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (!File.Exists(workbookPath))
        {
            return WorkbookProbeOutcome.Unavailable("there is no workbook at " + Describe);
        }

        // The part the reader is on, so a malformed part can be named: XmlException is raised
        // inside the walk and the catch that reports it is outside — HostileFileScreen's shape.
        string? reading = null;

        try
        {
            using var governor = new ResourceGovernor(ResourceLimits.Defaults, ct);
            using var package = GuardedPackage.Open(workbookPath, governor);

            if (!TryWorkbookPart(package, governor, ref reading, out string? workbookPart))
            {
                return WorkbookProbeOutcome.Unavailable(
                    Describe + " declares no officeDocument relationship, so it has no workbook part");
            }

            List<ChartFrame> frames = [];
            List<CfRange> ranges = [];
            List<(string Name, string RelationshipId)> sheets = [];

            if (!TrySheets(
                package,
                governor,
                ref reading,
                workbookPart,
                sheets,
                out string? workbookRefusal))
            {
                return WorkbookProbeOutcome.Unavailable(workbookRefusal!);
            }

            foreach ((string sheetName, string relationshipId) in sheets)
            {
                ct.ThrowIfCancellationRequested();

                if (!TryRelatedPart(
                    package,
                    governor,
                    ref reading,
                    workbookPart,
                    relationshipId,
                    PartRole.Worksheet,
                    out string? sheetPart))
                {
                    // A sheet whose part the package does not hold is FS-01 §2.1's
                    // RequiredWhenReferenced case, and the engine ends the conversion over it. The
                    // probe cannot report a W-code, so it reports that it measured nothing —
                    // silently skipping the sheet would make its regions indistinguishable from a
                    // sheet that has none.
                    return WorkbookProbeOutcome.Unavailable(
                        $"sheet '{sheetName}' of {Describe} names relationship "
                            + $"'{relationshipId}', which resolves to no worksheet part");
                }

                if (!TrySheetRanges(
                    package,
                    governor,
                    ref reading,
                    sheetPart,
                    sheetName,
                    ranges,
                    out string? sheetRefusal))
                {
                    return WorkbookProbeOutcome.Unavailable(sheetRefusal!);
                }

                if (TryRelatedPart(
                    package,
                    governor,
                    ref reading,
                    sheetPart,
                    relationshipId: null,
                    PartRole.Drawing,
                    out string? drawingPart)
                    && !TryChartFrames(
                        package,
                        governor,
                        ref reading,
                        drawingPart,
                        sheetName,
                        frames,
                        out string? drawingRefusal))
                {
                    return WorkbookProbeOutcome.Unavailable(drawingRefusal!);
                }
            }

            return WorkbookProbeOutcome.Found(new WorkbookProbeSet(frames, ranges));
        }
        catch (ResourceLimitException exception)
        {
            return WorkbookProbeOutcome.Unavailable(
                $"{Describe} trips {exception.Fault.Code} under default limits");
        }
        catch (InvalidContainerException exception)
        {
            return WorkbookProbeOutcome.Unavailable(
                $"{Describe} is not a readable package ({exception.Fault.Code})");
        }
        catch (XmlException exception)
        {
            return WorkbookProbeOutcome.Unavailable(
                $"{reading ?? "a part"} of {Describe} is not well-formed XML: {exception.Message}");
        }
        catch (IOException exception)
        {
            return WorkbookProbeOutcome.Unavailable($"{Describe} cannot be read — {exception.Message}");
        }
        catch (UnauthorizedAccessException exception)
        {
            return WorkbookProbeOutcome.Unavailable($"{Describe} cannot be read — {exception.Message}");
        }
    }

    /// <summary>
    /// FS-04 §1's <c>@sqref</c>: a whitespace-separated list of A1 ranges, in document order.
    /// </summary>
    /// <param name="value">The attribute value, or null when the element states none.</param>
    /// <param name="boxes">The rectangles, appended in document order.</param>
    /// <param name="refused">The first token that names no cells, or null when every token did.</param>
    /// <returns><see langword="true"/> when every token parsed.</returns>
    /// <remarks>
    /// <para>The four token shapes are FS-04 §1's "A1 ranges" as <c>ConditionalFormattingReader</c>
    /// reads them: a cell (<c>A1</c>), a rectangle (<c>A1:B10</c>), and FS-01 §4.6's two whole-band
    /// forms — a column range <c>A:C</c> spanning rows 1..<see cref="CellRef.MaxRow"/> and a row
    /// range <c>1:3</c> spanning columns 1..<see cref="CellRef.MaxColumn"/>. The two limits are
    /// that record's own public constants, so the expansion cannot drift from the engine's.</para>
    /// <para><c>$</c> markers are accepted and discarded, which is FS-01 §4.2's rule for a
    /// reference naming a fixed area: a CF range does not move, so <c>$A$1:$B$3</c> and
    /// <c>A1:B3</c> are the same cells. Column letters are matched uppercase only and at most
    /// three of them, exactly as §4.2 writes the grammar — whose remarks record that admitting
    /// lower case would widen it, and that the cost of not admitting it is a reported refusal
    /// rather than a silent misread. FS-01 carries an Open row for that widening; it is cited by
    /// id in <c>Rendlio.Ooxml</c> and not here, because this module's Open census resolves every
    /// <c>OPEN-n</c> it finds against FS-13's own table.</para>
    /// <para>A token that names no cells is <em>reported</em>, never repaired: the engine answers
    /// it with W1016 and drops the range, and the probe — which has no W-code to raise — makes the
    /// whole source unavailable so that the region it could not place cannot pass for a region
    /// that is not there.</para>
    /// </remarks>
    internal static bool Sqref(string? value, List<CellBox> boxes, out string? refused)
    {
        ArgumentNullException.ThrowIfNull(boxes);

        refused = null;

        if (value is null)
        {
            return true;
        }

        ReadOnlySpan<char> text = value;

        foreach (Range slice in text.SplitAny(" \t\r\n"))
        {
            ReadOnlySpan<char> token = text[slice];

            if (token.IsEmpty)
            {
                continue;
            }

            if (!TryRange(token, out CellBox box))
            {
                refused = token.ToString();
                return false;
            }

            boxes.Add(box);
        }

        return true;
    }

    /// <summary>One <c>ST_Sqref</c> token, in any of the four shapes <see cref="Sqref"/> lists.</summary>
    /// <param name="token">The token, with no surrounding whitespace.</param>
    /// <param name="box">The rectangle, with its corners ordered.</param>
    /// <returns><see langword="true"/> when the token names cells.</returns>
    private static bool TryRange(ReadOnlySpan<char> token, out CellBox box)
    {
        box = default;

        int separator = token.IndexOf(':');

        if (separator < 0)
        {
            if (!TryCell(token, out int only, out int cell) || only == 0 || cell == 0)
            {
                return false;
            }

            box = new CellBox(cell, only, cell, only);
            return true;
        }

        if (!TryCell(token[..separator], out int fromColumn, out int fromRow)
            || !TryCell(token[(separator + 1)..], out int toColumn, out int toRow))
        {
            return false;
        }

        // A band names one axis and leaves the other whole (FS-01 §4.6). Both corners have to
        // agree on which axis that is: "A:3" names neither a rectangle nor a band.
        if (fromColumn == 0 != (toColumn == 0) || fromRow == 0 != (toRow == 0))
        {
            return false;
        }

        if (fromColumn == 0)
        {
            fromColumn = 1;
            toColumn = CellRef.MaxColumn;
        }

        if (fromRow == 0)
        {
            fromRow = 1;
            toRow = CellRef.MaxRow;
        }

        box = new CellBox(
            Math.Min(fromRow, toRow),
            Math.Min(fromColumn, toColumn),
            Math.Max(fromRow, toRow),
            Math.Max(fromColumn, toColumn));

        return true;
    }

    /// <summary>
    /// One A1 token — optional <c>$</c>, optional column letters, optional <c>$</c>, optional row
    /// digits — with the markers discarded.
    /// </summary>
    /// <param name="token">The token, with no surrounding whitespace.</param>
    /// <param name="column">The 1-based column, or 0 when the token names none.</param>
    /// <param name="row">The 1-based row, or 0 when the token names none.</param>
    /// <returns>
    /// <see langword="false"/> when the token is malformed, names neither axis, or addresses
    /// outside FS-01 §4.2's range.
    /// </returns>
    private static bool TryCell(ReadOnlySpan<char> token, out int column, out int row)
    {
        column = 0;
        row = 0;

        int index = 0;

        bool dollarBeforeLetters = index < token.Length && token[index] == '$';

        if (dollarBeforeLetters)
        {
            index++;
        }

        // Both accumulations are bounded INSIDE their loop, which is the shape
        // `A1Reference.TryColumn`/`TryRow` take and the reason they state: a token wider than the
        // axis is "a refusal rather than an overflow to guard against". For the ROW that is
        // load-bearing — bounded afterwards instead, a hostile row number wraps through `int` and
        // lands back inside the grid (`A4294967396` is row 100 modulo 2^32), and a probe box at a
        // row the file never named is worse than no box because it is measured and reported like a
        // real one.
        int letters = index;
        while (index < token.Length && token[index] is >= 'A' and <= 'Z')
        {
            if (index - letters == MaxColumnLetters)
            {
                // For the COLUMN it is not load-bearing, and saying so is the point: XFD is the
                // last column, so a length check after the loop refuses every token this bail
                // refuses, and removing this arm changes no answer — measured, by removing it.
                // It is here because the wrap it avoids is real even where the answer is not: 26^n
                // for a token of twenty-four letters overflows the accumulator, silently under this
                // build's unchecked arithmetic and loudly if that ever changes. Bounding one axis
                // inside its loop and the other outside would also invite the next reader to
                // "simplify" the row's bound to match the column's.
                return None(out column, out row);
            }

            column = (column * 26) + (token[index] - 'A' + 1);
            index++;
        }

        letters = index - letters;

        bool dollarBeforeDigits = index < token.Length && token[index] == '$';

        if (dollarBeforeDigits)
        {
            index++;
        }

        int digits = index;
        while (index < token.Length && token[index] is >= '0' and <= '9')
        {
            row = (row * 10) + (token[index] - '0');

            if (row > CellRef.MaxRow)
            {
                // Every remaining digit only makes it larger, so this is settled here too — and
                // returning now is what keeps the accumulation inside an int for a token carrying
                // a hundred digits.
                return None(out column, out row);
            }

            index++;
        }

        digits = index - digits;

        // A partial match must fail rather than address whatever prefix happened to parse: "1A"
        // and "A1:B2:C3" both stop short of the end.
        if (index != token.Length || letters + digits == 0)
        {
            return None(out column, out row);
        }

        if (column > CellRef.MaxColumn || (digits > 0 && row == 0))
        {
            return None(out column, out row);
        }

        // "A `$` introduces the part that follows it, so one with nothing after it — `$A$` or
        // `$$1` — is markup no producer writes and no rule interprets." That is `A1Reference.Scan`'s
        // own comment, and these are its two conditions: a token naming only a column may not carry
        // the marker that would have introduced digits (`A$`, `$A$`), and one naming only a row may
        // not carry both (`$$1`) — a single marker on a bare row is legitimate, because `$1` leaves
        // its only `$` in the letters slot with no letters to precede and is still an absolute row.
        // A cell token may carry either or both. `1$`, `$1$` and `A1$` never reach here: the
        // trailing-length check above refuses them, since the digit loop stops at the `$`.
        if ((digits == 0 && dollarBeforeDigits)
            || (letters == 0 && dollarBeforeLetters && dollarBeforeDigits))
        {
            return None(out column, out row);
        }

        return true;
    }

    /// <summary>The refusal every arm of <see cref="TryCell"/> takes: no column, no row, false.</summary>
    /// <param name="column">Set to zero.</param>
    /// <param name="row">Set to zero.</param>
    /// <returns>Always <see langword="false"/>.</returns>
    /// <remarks>
    /// One helper rather than four copies of the three lines, because a refusal that forgot to zero
    /// one of the two outs would hand a caller half a parsed reference beside a
    /// <see langword="false"/> — and <see cref="TryRange"/> reads both outs to tell a band from a
    /// rectangle.
    /// </remarks>
    private static bool None(out int column, out int row)
    {
        column = 0;
        row = 0;

        return false;
    }

    /// <summary>A path as the repo names it, where it is under the repo.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The name to print in a diagnostic.</returns>
    /// <remarks>
    /// <see cref="HarnessRepoPaths"/> rather than a second walk up to <c>rendlio.sln</c>:
    /// <c>FixtureRegionFile</c> names the file it refused the same way, and an <c>HRN013</c> from
    /// the two sources has to be readable side by side in one CI log.
    /// </remarks>
    private static string Relative(string path)
    {
        string full = Path.GetFullPath(path);

        return full.StartsWith(HarnessRepoPaths.Root, StringComparison.Ordinal)
            ? HarnessRepoPaths.Relative(full)
            : full;
    }

    /// <summary>The workbook part, from the package relationships.</summary>
    /// <param name="package">The open package.</param>
    /// <param name="governor">The governor every part read is charged to.</param>
    /// <param name="reading">The part the reader is on, for an <see cref="XmlException"/>.</param>
    /// <param name="part">The workbook part's name.</param>
    /// <returns><see langword="true"/> when the package declares one and holds it.</returns>
    private static bool TryWorkbookPart(
        GuardedPackage package,
        ResourceGovernor governor,
        ref string? reading,
        [NotNullWhen(true)] out string? part) => TryRelatedPart(
            package,
            governor,
            ref reading,
            source: string.Empty,
            relationshipId: null,
            PartRole.Workbook,
            out part);

    /// <summary>
    /// One part reached from another through a relationship — by id when one is given, otherwise
    /// the first of the wanted role in relationship order.
    /// </summary>
    /// <param name="package">The open package.</param>
    /// <param name="governor">The governor every part read is charged to.</param>
    /// <param name="reading">The part the reader is on, for an <see cref="XmlException"/>.</param>
    /// <param name="source">The declaring part's name; empty for the package itself.</param>
    /// <param name="relationshipId">The <c>r:id</c> to follow, or null to take the role's first.</param>
    /// <param name="role">The role the relationship type has to confer.</param>
    /// <param name="part">The resolved part's name.</param>
    /// <returns><see langword="true"/> when such a relationship exists and the package holds it.</returns>
    /// <remarks>
    /// "The role's first" is deliberate for a drawing: ECMA-376 lets a worksheet hold one
    /// <c>drawing</c> relationship, and a package with two states something FS-13 §3 step 4 does
    /// not describe. Taking the first in relationship order keeps the read deterministic
    /// (FS-00 §3 R4) rather than depending on which one a dictionary happened to yield.
    /// </remarks>
    private static bool TryRelatedPart(
        GuardedPackage package,
        ResourceGovernor governor,
        ref string? reading,
        string source,
        string? relationshipId,
        PartRole role,
        [NotNullWhen(true)] out string? part)
    {
        part = null;

        foreach (OpcRelationship relationship in Relationships(package, governor, ref reading, source))
        {
            if (relationship.External
                || (relationshipId is not null
                    && !string.Equals(relationship.Id, relationshipId, StringComparison.Ordinal))
                || RelationshipRegistry.Find(relationship.Type)?.Role != role
                || !OpcRelationships.TryResolveTarget(source, relationship.Target, out string? name)
                || !package.TryGetPart(name, out _))
            {
                continue;
            }

            part = name;
            return true;
        }

        return false;
    }

    /// <summary>One part's relationships, or none when it declares no relationship part.</summary>
    /// <param name="package">The open package.</param>
    /// <param name="governor">The governor every part read is charged to.</param>
    /// <param name="reading">The part the reader is on, for an <see cref="XmlException"/>.</param>
    /// <param name="source">The declaring part's name; empty for the package itself.</param>
    /// <returns>The relationships, in document order.</returns>
    private static IReadOnlyList<OpcRelationship> Relationships(
        GuardedPackage package,
        ResourceGovernor governor,
        ref string? reading,
        string source)
    {
        string relationshipPart = OpcRelationships.RelationshipPartFor(source);

        if (!package.TryGetPart(relationshipPart, out OpcPart? found))
        {
            return [];
        }

        reading = relationshipPart;
        using MemoryStream content = package.OpenPart(found);
        using XmlReader reader = GuardedXml.CreateReader(content, governor, relationshipPart);

        return OpcRelationships.Read(reader);
    }

    /// <summary>The workbook's sheets, in <c>xl/workbook.xml</c> order.</summary>
    /// <param name="package">The open package.</param>
    /// <param name="governor">The governor every part read is charged to.</param>
    /// <param name="reading">The part the reader is on, for an <see cref="XmlException"/>.</param>
    /// <param name="workbookPart">The workbook part's name.</param>
    /// <param name="sheets">
    /// Each sheet's name and the <c>r:id</c> of its part, appended in document order.
    /// </param>
    /// <param name="refusal">Why the read stopped, or null when it did not.</param>
    /// <returns><see langword="true"/> when the part was read.</returns>
    /// <remarks>
    /// Every sheet, including a hidden one. FS-03 §4.3 decides which sheets print and the
    /// pagination this maps through is what carries that decision: a hidden sheet has no pages, so
    /// its ranges place onto nothing and contribute no region — measured, rather than filtered here
    /// against a rule this project does not own.
    /// </remarks>
    private bool TrySheets(
        GuardedPackage package,
        ResourceGovernor governor,
        ref string? reading,
        string workbookPart,
        List<(string Name, string RelationshipId)> sheets,
        out string? refusal)
    {
        refusal = null;

        if (!package.TryGetPart(workbookPart, out OpcPart? found))
        {
            return true;
        }

        reading = workbookPart;
        int dropped = 0;
        using MemoryStream content = package.OpenPart(found);
        // Two `using`s over one ownership chain, deliberately — see the type's remarks.
        using XmlReader guarded = GuardedXml.CreateReader(content, governor, workbookPart);
        using XmlReader reader = AlternateContent.CreateReader(guarded, () => dropped++);

        bool inSheets = false;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement
                && Named(reader, OoxmlNamespaces.SpreadsheetMl, SheetsElement))
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (Named(reader, OoxmlNamespaces.SpreadsheetMl, SheetsElement))
            {
                // Depth 1 under `workbook`, so a `sheets` element nested anywhere else is not
                // the sheet list. Which depth a `sheets` inside Markup Compatibility has is the
                // filter's answer now, not this walk's: one in a branch §2.3 takes is spliced to
                // depth 1 and read, one in a branch it rejects never arrives at all.
                inSheets = reader.Depth == 1;
                continue;
            }

            if (!inSheets || !Named(reader, OoxmlNamespaces.SpreadsheetMl, SheetElement))
            {
                continue;
            }

            string? name = reader.GetAttribute(NameAttribute);
            string? id = reader.GetAttribute(
                IdAttribute,
                OoxmlNamespaces.OfficeDocumentRelationships);

            if (name is not null && id is not null)
            {
                sheets.Add((name, id));
            }
        }

        // After the walk, not inside it. The break above stops at `</sheets>`, and a wrapper past
        // that tag is markup this walk never reads — so a drop the reader never reached cannot have
        // shortened the sheet list and must not refuse over it.
        refusal = Dropped(workbookPart, dropped);

        return refusal is null;
    }

    /// <summary>
    /// The refusal for a part whose Markup Compatibility resolved to nothing, or null when none did.
    /// </summary>
    /// <param name="part">The part that was read.</param>
    /// <param name="count">How many <c>mc:AlternateContent</c> elements the filter dropped.</param>
    /// <returns>A clause for a diagnostic, or null when the part resolved whole.</returns>
    /// <remarks>
    /// <para><strong>The narrow refusal, and it is what is left of the wide one.</strong> A wrapper
    /// with an understood <c>mc:Choice</c> or an <c>mc:Fallback</c> is now <em>read</em> — the
    /// branch FS-01 §2.3 chooses, spliced in at the depth it would have had written inline — so a
    /// chart in the taken branch becomes a frame and a chart in a rejected Choice becomes none,
    /// which is the engine's answer in both directions. What no branch can supply is the §2.3 drop:
    /// neither an understood Choice nor a Fallback, the W1029 case, whose content the filter reads
    /// past. The probe cannot tell what that content was, and a region set short by a chart frame
    /// reads exactly like a workbook that has none — so the source is refused with the count and the
    /// part named, and the <c>HRN013</c> carries it. A set nobody could measure must not read like a
    /// set that was measured and came back empty; here it is a set measured over a document read
    /// short, which the same sentence covers.</para>
    /// <para><strong>Measured 2026-11-22, re-counted 2026-12-30, and the measurement is why this
    /// row is not closed.</strong>
    /// Of 268 workbooks under <c>spec/fixtures/</c>, 260 open as packages and
    /// <strong>forty-two</strong> are desktop-Excel saves (<c>fileVersion/@appName="xl"</c>). The
    /// first two totals move whenever a fixture is added — they last did on 2026-12-30, when
    /// RE-1857 landed <c>IMG/grouped-pictures</c> and RE-1298 <c>IMG/picture-crop</c>, two
    /// desktop-Excel saves that moved all three, and RE-1254
    /// <c>IMG/svg-icons</c> and <c>IMG/svg-fallback</c>, two generator-authored workbooks that moved
    /// the first two and not the third, the same day with RE-1921's
    /// <c>PARSE/tables</c> and RE-1922's <c>LAY/default-paper</c>, the day before
    /// with RE-1342's <c>LAY/show-zeros</c>, and before that on 2026-12-10, when
    /// RE-1163 landed FS-05 §3.2's two generator-authored line render fixtures under
    /// <c>spec/fixtures/CHT/</c>, and before that the same day, when
    /// RE-1248 landed <c>IMG/anchored-pictures</c>, one generator-authored workbook that moved the
    /// first two and not the third, and before that on 2026-12-04, when
    /// RE-1185 landed seven Excel-authored formatting-profile certification fixtures under
    /// <c>spec/fixtures/REC/</c> and RE-1246 landed seven Excel-authored M6 chart-family probes
    /// under <c>spec/fixtures/CHT/</c>, which moved the third with them, and RE-1244 landed
    /// FS-05 §3.1's four render fixtures under <c>spec/fixtures/CHT/</c> — generator-authored
    /// like RE-1233's two, so they moved the first two totals and not the third — a day after
    /// RE-1233 landed <c>IMG/dangling-blip</c> and <c>SEC/image-100mp</c>, RE-1240 landed
    /// <c>CHT/chartex</c> and RE-1368 landed <c>LAY/hash-hinting-budget</c>, which moved the third
    /// with them too, two days after
    /// RE-1228 landed FS-19's five shape fixtures and RE-1163 landed both
    /// <c>LAY/drawing-frame-pages</c> and six Excel-authored chart probes under
    /// <c>spec/fixtures/CHT/</c>, a day after RE-1157 landed four generator-authored
    /// drawing-flagging packages, RE-1180's <c>CF/expression-refused</c> added two more out of one
    /// directory and RE-1179 added three CF workbooks authored from readings taken in desktop Excel
    /// but written by this tree's own generators, which is why that last one moved these two totals
    /// and not the third — and the third moves only when desktop Excel itself wrote the file, which
    /// it has done seven times: on 2026-11-28, when the FS-03 §2.1 digit-width sweep promoted eight
    /// more Excel saves into <c>spec/fixtures/LAY/mdw-probes/</c> and FS-04 §5.11's two
    /// Excel-authored CF fixtures landed beside them, on 2026-11-29, when RE-1163's six
    /// chart probes did, on 2026-12-03, when RE-1240's <c>CHT/chartex</c> did, twice on
    /// 2026-12-04, when RE-1246's seven M6 family probes and then RE-1185's seven
    /// formatting-profile certification fixtures did — six family workbooks and one 1904 variant
    /// under <c>spec/fixtures/REC/format-eval-certify-*</c>, and those two sevens are the largest
    /// single moves the third total has taken after the eight of 2026-11-28 — and on 2026-12-29,
    /// when RE-1298's <c>IMG/picture-crop</c> did, from a second Excel build, and RE-1857's
    /// <c>IMG/grouped-pictures</c>, from a third. Those
    /// thirty-three moved all three totals by thirty-three, which is what an Excel save looks like
    /// from here and
    /// what RE-1157's four and RE-1228's five generator-authored packages did not do. The third
    /// total is the one the paragraph below rests on, and the paragraph survived the first two
    /// moves unchanged; the third rewrote part of it, the fourth and fifth left that part
    /// standing, and the sixth and seventh moved its build count from one to three. It moved once more on
    /// 2026-12-03 without being an authoring run at all: RE-1368
    /// committed <c>CHT/date-axis</c>'s bytes a second time as <c>LAY/hash-hinting-budget</c> —
    /// same SHA-256, two paths, one save — because FS-03 §8.1 needs the <c>@bestFit</c> column
    /// width Excel chose and re-packing the package would replace it. So one of the forty-two is a
    /// copy rather than a reading, and it is the one increment here that gave OPEN-26 no new
    /// chance at a counter-example. All
    /// forty-two carry an <c>mc:AlternateContent</c> in
    /// <c>xl/workbook.xml</c> — the <c>x15ac:absPath</c> wrapper, a single
    /// <c>mc:Choice Requires="x15"</c> with no <c>mc:Fallback</c> — and <c>x15</c> is not in
    /// <c>OoxmlNamespaces.Understood</c>, so §2.3 drops it and the engine records the
    /// <c>F-PARSE-mc-compat</c> occurrence (W1029 until RE-1148 retired it; the drop itself is
    /// unchanged, and it is the drop this row is about). Every workbook desktop Excel saves
    /// therefore lands on this branch, and it lands on it at the first walk — measured over
    /// forty-two of them now, across nine authoring runs on <em>three</em> Excel builds: forty
    /// carry <c>rupBuild="30326"</c>, seven runs on 16.0.20326, RE-1298's
    /// <c>IMG/picture-crop</c> carries <c>rupBuild="30430"</c>, one run on 16.0.20430, and RE-1857's
    /// <c>IMG/grouped-pictures</c> <c>rupBuild="30625"</c>, one on 16.0.20625. Nine builds
    /// would have been nine independent chances at a counter-example; three builds are a stronger
    /// claim than one and still the weaker reading, and it is the one the bytes carry.
    /// <strong>Two of the forty-six</strong> packages in the tree
    /// that hold a drawing part carry the wrapper, and only one of them bears on the sentence this
    /// row rests on. The first is <c>LAY/shapes-basic</c>, which RE-1228 wrote it into on
    /// purpose — FS-03 §14's form-control recognition row records Excel writing a control's shape
    /// inside an <c>mc:AlternateContent</c>, and FS-19's fixture carries the shape so the resolver
    /// has one to be asserted against; it is generator-authored, so it says nothing about a
    /// <em>producer's</em> save. The second is RE-1240's <c>CHT/chartex</c>, and it does: Excel
    /// wraps a chartEx graphic frame in an <c>mc:Choice Requires="cx1"</c> with an
    /// <c>mc:Fallback</c> holding a placeholder <c>xdr:sp</c>, one per chart
    /// (the unpublished oracle-probe record FS-05-open-1-13 §13). So "no real producer wraps a
    /// drawing" no longer holds: of the seventeen <em>packages</em> here whose drawing parts desktop
    /// Excel itself wrote — RE-1163's six chart probes, this one, RE-1368's second copy of one of
    /// the six, RE-1246's seven M6 family probes, RE-1298's <c>IMG/picture-crop</c> and RE-1857's
    /// <c>IMG/grouped-pictures</c> — sixteen
    /// carry no wrapper and the one carries it with a Fallback, which §2.3 <em>resolves</em> rather
    /// than drops. What separates the one is measured rather than assumed: it is the only package of
    /// the seventeen holding a <em>chartEx</em> frame, and RE-1246's seven contribute forty-four
    /// further drawing parts that Excel wrote for ordinary chart frames and left bare. The
    /// drop census is unmoved, and that is the half this row is about.
    /// The eighth package arrived with <c>LAY/drawing-extent</c> (RE-1147), the ninth through
    /// twelfth with RE-1157's four drawing-flagging packages, the thirteenth with RE-1163's
    /// <c>LAY/drawing-frame-pages</c>, the fourteenth through eighteenth with RE-1228's five,
    /// the nineteenth through twenty-fourth with RE-1163's six chart probes, the twenty-fifth and
    /// twenty-sixth with RE-1233's <c>IMG/dangling-blip</c> and <c>SEC/image-100mp</c> — both
    /// generator-authored, neither wrapped — the twenty-seventh with RE-1240's
    /// <c>CHT/chartex</c>, the twenty-eighth with RE-1368's second copy of one of RE-1163's six,
    /// the twenty-ninth through thirty-fifth with RE-1246's seven M6 family probes, none of them
    /// wrapped, the thirty-sixth through thirty-ninth with RE-1244's four <c>CHT/</c> render
    /// fixtures, generator-authored too and so moving this total and not the Excel-save one, and
    /// the fortieth with RE-1248's <c>IMG/anchored-pictures</c>, generator-authored as well and
    /// carrying two unwrapped drawing parts, the forty-first and forty-second with RE-1163's two
    /// line render fixtures <c>CHT/line-markers-gaps</c> and <c>CHT/series-color-cycle</c>,
    /// generator-authored too and carrying four unwrapped drawing parts between them, and the
    /// forty-third and forty-fourth with RE-1254's <c>IMG/svg-icons</c> and
    /// <c>IMG/svg-fallback</c>, generator-authored with one unwrapped drawing part each,
    /// and the forty-fifth and forty-sixth with RE-1298's <c>IMG/picture-crop</c> and RE-1857's
    /// <c>IMG/grouped-pictures</c>, desktop-Excel saves whose one drawing part each is unwrapped.
    /// The cardinal counts packages holding a drawing part rather than drawing parts, and since
    /// RE-1163 the two differ: <c>LAY/drawing-frame-pages</c> holds two, each chart probe holds
    /// between three and eighteen, RE-1244's <c>CHT/axis-autoscale-matrix</c> holds eight and its
    /// <c>CHT/no-cache-detect</c> two, <c>IMG/anchored-pictures</c> two, and every part of each is
    /// read for the wrapper even so. Every
    /// cardinal in this paragraph is asserted by <c>WorkbookProbeReaderTests</c> over the whole of
    /// <c>spec/fixtures/</c> rather than left as prose, so a forty-third Excel save reddens here —
    /// which is how the ten that arrived on 2026-11-28 were found and checked one by one. FS-13
    /// <c>OPEN-26</c> holds the question that measurement opens: whether a §2.3 drop — content the
    /// <em>engine</em> does not read either — is a short measurement or an agreement with the
    /// engine. Answering it needs a <c>@Requires</c> or an <c>mc:Ignorable</c> the callback does not
    /// carry, which is an <c>Rendlio.Ooxml</c> change and not this project's to make.</para>
    /// </remarks>
    private string? Dropped(string part, int count) => count == 0
        ? null
        : count.ToString(CultureInfo.InvariantCulture)
            + " mc:AlternateContent element"
            + (count == 1 ? " of " : "s of ")
            + $"{part} of {Describe} " + (count == 1 ? "has" : "have")
            + " neither an understood mc:Choice nor an mc:Fallback, so FS-01 §2.3 reads no branch "
            + "and the content inside is not read; the probe refuses the source rather than measure "
            + "a region set short by whatever that content held (FS-13 OPEN-26)";

    /// <summary>Whether an element is the named one in the named namespace.</summary>
    /// <param name="reader">The reader, on an element or end element.</param>
    /// <param name="ns">The namespace.</param>
    /// <param name="local">The local name.</param>
    /// <returns><see langword="true"/> when both match, ordinally.</returns>
    private static bool Named(XmlReader reader, string ns, string local) =>
        string.Equals(reader.LocalName, local, StringComparison.Ordinal)
        && string.Equals(reader.NamespaceURI, ns, StringComparison.Ordinal);

    /// <summary>One worksheet's <c>conditionalFormatting/@sqref</c> ranges.</summary>
    /// <param name="package">The open package.</param>
    /// <param name="governor">The governor every part read is charged to.</param>
    /// <param name="reading">The part the reader is on, for an <see cref="XmlException"/>.</param>
    /// <param name="sheetPart">The worksheet part's name.</param>
    /// <param name="sheetName">The sheet's name, for the records and for a refusal.</param>
    /// <param name="ranges">The ranges, appended in document order.</param>
    /// <param name="refusal">Why the read stopped, or null when it did not.</param>
    /// <returns><see langword="true"/> when every token of every <c>@sqref</c> parsed.</returns>
    private bool TrySheetRanges(
        GuardedPackage package,
        ResourceGovernor governor,
        ref string? reading,
        string sheetPart,
        string sheetName,
        List<CfRange> ranges,
        out string? refusal)
    {
        refusal = null;

        if (!package.TryGetPart(sheetPart, out OpcPart? found))
        {
            return true;
        }

        reading = sheetPart;
        int dropped = 0;
        using MemoryStream content = package.OpenPart(found);
        // Two `using`s over one ownership chain, deliberately — see the type's remarks.
        using XmlReader guarded = GuardedXml.CreateReader(content, governor, sheetPart);
        using XmlReader reader = AlternateContent.CreateReader(guarded, () => dropped++);

        string? malformed = null;

        List<CellBox> boxes = [];

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element
                || !Named(reader, OoxmlNamespaces.SpreadsheetMl, ConditionalFormattingElement))
            {
                continue;
            }

            boxes.Clear();

            if (!Sqref(reader.GetAttribute(SqrefAttribute), boxes, out string? token))
            {
                // Held rather than returned, so the drop count below is compared against it
                // rather than skipped: one exit, and the precedence between the two written out.
                malformed = $"the conditionalFormatting @sqref token '{token}' on sheet "
                    + $"'{sheetName}' names no cells (FS-01 §4.2), so the range it was meant to "
                    + "place could not be measured";
                break;
            }

            foreach (CellBox box in boxes)
            {
                ranges.Add(new CfRange(sheetName, box));
            }
        }

        // The malformed token wins over a drop counted beside it: it names the range the probe
        // could not place, where a drop can only say that something was dropped.
        refusal = malformed ?? Dropped(sheetPart, dropped);

        return refusal is null;
    }

    /// <summary>One drawing part's chart frames, in document order.</summary>
    /// <param name="package">The open package.</param>
    /// <param name="governor">The governor every part read is charged to.</param>
    /// <param name="reading">The part the reader is on, for an <see cref="XmlException"/>.</param>
    /// <param name="drawingPart">The drawing part's name.</param>
    /// <param name="sheetName">The sheet the drawing belongs to.</param>
    /// <param name="frames">The chart frames, appended in document order.</param>
    /// <param name="refusal">Why the read stopped, or null when it did not.</param>
    /// <returns><see langword="true"/> when the part was read; anchors holding anything else are not frames.</returns>
    private bool TryChartFrames(
        GuardedPackage package,
        ResourceGovernor governor,
        ref string? reading,
        string drawingPart,
        string sheetName,
        List<ChartFrame> frames,
        out string? refusal)
    {
        refusal = null;

        if (!package.TryGetPart(drawingPart, out OpcPart? found))
        {
            return true;
        }

        reading = drawingPart;
        int dropped = 0;
        using MemoryStream content = package.OpenPart(found);
        // Two `using`s over one ownership chain, deliberately — see the type's remarks.
        using XmlReader guarded = GuardedXml.CreateReader(content, governor, drawingPart);
        using XmlReader reader = AlternateContent.CreateReader(guarded, () => dropped++);

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element
                || !Named(reader, SpreadsheetDrawingNamespace, TwoCellAnchorElement)
                    && !Named(reader, SpreadsheetDrawingNamespace, OneCellAnchorElement))
            {
                continue;
            }

            if (Anchor(reader, sheetName) is { } frame)
            {
                frames.Add(frame);
            }
        }

        // The drop that matters most is the one INSIDE an anchor, and it is counted here without
        // Anchor knowing: the callback fires from the filter, which sits under both loops. That is
        // the whole of what the decorator bought over the predicate this replaced.
        refusal = Dropped(drawingPart, dropped);

        return refusal is null;
    }

    /// <summary>
    /// One anchor element, from its start tag to its matching end tag.
    /// </summary>
    /// <param name="reader">The reader, positioned on the anchor's start element.</param>
    /// <param name="sheetName">The sheet the drawing belongs to.</param>
    /// <returns>The chart frame, or null when the anchor holds something that is not a chart.</returns>
    /// <remarks>
    /// <para>The whole subtree is walked whatever it holds, so the reader is left on the anchor's end
    /// element either way and the next anchor is found by the caller's own loop. An anchor whose
    /// <c>xdr:from</c> is missing is not a frame: <c>xdr:from</c> is where every anchor starts, and
    /// inventing (0, 0) would put a probe box over cell A1.</para>
    /// <para><strong>This is the walk that used to need a Markup Compatibility check of its own, and
    /// the one that shows why the §2.3 filter is a wrap rather than a check.</strong> The
    /// other three advance the reader one node per iteration, so a predicate at the top of the loop
    /// saw every node of the part; this one consumes a whole subtree, so a wrapper <em>inside</em>
    /// an anchor was a node its caller's loop never saw — and that is the position where the wrapper
    /// does the most damage: an <c>mc:Choice</c> the engine rejects can hold the
    /// <c>xdr:graphicFrame</c> while the <c>mc:Fallback</c> holds an <c>xdr:sp</c>, so FS-01 §2.3's
    /// answer is <em>no</em> chart frame and an unfiltered read reports one. The reader handed in
    /// here has already resolved that, at every depth, without this walk holding a rule about it —
    /// so what is asserted of this position now is the frame count, not a refusal.</para>
    /// <para>Its <c>@Requires</c>-satisfied twin follows from the same wrap: a <c>graphicFrame</c>
    /// inside a Choice §2.3 <em>takes</em> arrives spliced at the depth it would have had written
    /// inline, so the <c>reader.Depth &lt;= depth</c> bound below still ends this walk on the
    /// anchor's own end element.</para>
    /// </remarks>
    private static ChartFrame? Anchor(XmlReader reader, string sheetName)
    {
        bool oneCell = Named(reader, SpreadsheetDrawingNamespace, OneCellAnchorElement);

        if (reader.IsEmptyElement)
        {
            return null;
        }

        int depth = reader.Depth;
        bool chart = false;
        Corner from = default;
        Corner to = default;
        bool haveFrom = false;
        bool haveTo = false;
        bool haveExt = false;
        long extCx = 0;
        long extCy = 0;

        // Which corner the walk is inside, and which of its four leaves. Both are needed because
        // an `xdr:pic`'s own `a:xfrm/a:off` and an `xdr:graphicFrame`'s `a:ext` sit under neither
        // corner, and the four leaf names are read only where they mean an anchor coordinate.
        bool inFrom = false;
        bool inTo = false;
        string? leaf = null;

        while (reader.Read())
        {
            if (reader.Depth <= depth)
            {
                break;
            }

            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    leaf = null;

                    if (Named(reader, OoxmlNamespaces.DrawingMl, GraphicDataElement))
                    {
                        chart |= string.Equals(
                            reader.GetAttribute(UriAttribute),
                            ChartGraphicUri,
                            StringComparison.Ordinal);
                    }
                    else if (Named(reader, SpreadsheetDrawingNamespace, FromElement))
                    {
                        inFrom = true;
                        haveFrom = true;
                    }
                    else if (Named(reader, SpreadsheetDrawingNamespace, ToElement))
                    {
                        inTo = true;
                        haveTo = true;
                    }
                    else if (oneCell && Named(reader, SpreadsheetDrawingNamespace, ExtElement))
                    {
                        haveExt = TryNumber(reader.GetAttribute(CxAttribute), out extCx)
                            && TryNumber(reader.GetAttribute(CyAttribute), out extCy);
                    }
                    else if ((inFrom || inTo) && IsCornerLeaf(reader))
                    {
                        leaf = reader.LocalName;
                    }

                    break;

                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                    // The value is taken off the Text node rather than with
                    // ReadElementContentAsString, which leaves the reader on the node *after* the
                    // leaf's end tag — so the enclosing `</xdr:from>` would be consumed by it and
                    // the walk would still think it was inside the first corner while reading the
                    // second.
                    if (leaf is not null && TryNumber(reader.Value, out long number))
                    {
                        if (inFrom)
                        {
                            Assign(ref from, leaf, number);
                        }
                        else
                        {
                            Assign(ref to, leaf, number);
                        }
                    }

                    break;

                case XmlNodeType.EndElement:
                    leaf = null;
                    inFrom &= !Named(reader, SpreadsheetDrawingNamespace, FromElement);
                    inTo &= !Named(reader, SpreadsheetDrawingNamespace, ToElement);
                    break;

                default:
                    break;
            }
        }

        if (!chart || !haveFrom)
        {
            return null;
        }

        AnchorCell anchor = Cell(from);

        if (oneCell)
        {
            return haveExt
                ? new ChartFrame(
                    sheetName,
                    anchor,
                    To: null,
                    DrawingUnits.ToPoints(extCx),
                    DrawingUnits.ToPoints(extCy))
                : null;
        }

        return haveTo
            ? new ChartFrame(sheetName, anchor, Cell(to), ExtWidthPt: null, ExtHeightPt: null)
            : null;
    }

    /// <summary>One anchor corner as the drawing part states it: cell indices and EMU offsets.</summary>
    /// <param name="Col">The 0-based column, as <c>xdr:col</c> writes it.</param>
    /// <param name="ColOff">The offset from that column's left edge, in EMU.</param>
    /// <param name="Row">The 0-based row, as <c>xdr:row</c> writes it.</param>
    /// <param name="RowOff">The offset from that row's top edge, in EMU.</param>
    private record struct Corner(long Col, long ColOff, long Row, long RowOff);

    /// <summary>Whether an element is one of a corner's four coordinate leaves.</summary>
    /// <param name="reader">The reader, on an element.</param>
    /// <returns><see langword="true"/> for <c>col</c>, <c>colOff</c>, <c>row</c> or <c>rowOff</c>.</returns>
    private static bool IsCornerLeaf(XmlReader reader) =>
        Named(reader, SpreadsheetDrawingNamespace, ColElement)
        || Named(reader, SpreadsheetDrawingNamespace, ColOffElement)
        || Named(reader, SpreadsheetDrawingNamespace, RowElement)
        || Named(reader, SpreadsheetDrawingNamespace, RowOffElement);

    /// <summary>Records one coordinate leaf's value on the corner being read.</summary>
    /// <param name="corner">The corner.</param>
    /// <param name="leaf">The leaf's local name, one of <see cref="IsCornerLeaf"/>'s four.</param>
    /// <param name="value">Its value.</param>
    private static void Assign(ref Corner corner, string leaf, long value)
    {
        switch (leaf)
        {
            case ColElement:
                corner.Col = value;
                break;
            case ColOffElement:
                corner.ColOff = value;
                break;
            case RowElement:
                corner.Row = value;
                break;
            case RowOffElement:
                corner.RowOff = value;
                break;
            default:
                break;
        }
    }

    /// <summary>One corner as the seam carries it: 1-based indices and points.</summary>
    /// <param name="corner">The corner as the drawing part states it.</param>
    /// <returns>The seam's spelling of it.</returns>
    /// <remarks>
    /// <para><c>xdr:col</c> and <c>xdr:row</c> count from zero (ECMA-376 Part 1 §20.5.2.2) and
    /// every index the seam carries is 1-based; the EMU offsets become points here, which is
    /// FS-00 §6's parse boundary.</para>
    /// <para>An index outside FS-01 §4.2's addressable range becomes <c>0</c>, which no grid can
    /// place — so <c>WorkbookProbeMapping</c> refuses the frame and the source records an
    /// <c>HRN013</c> naming it. Clamping it to the last column instead would put a probe box, and
    /// FS-13 §3.1's chart attribution with it, somewhere the file never anchored anything; a
    /// negative index would additionally wrap under the cast.</para>
    /// </remarks>
    private static AnchorCell Cell(Corner corner) => new(
        Index(corner.Col, CellRef.MaxColumn),
        DrawingUnits.ToPoints(corner.ColOff),
        Index(corner.Row, CellRef.MaxRow),
        DrawingUnits.ToPoints(corner.RowOff));

    /// <summary>One 0-based index as a 1-based one, or zero when it names no addressable line.</summary>
    /// <param name="zeroBased">The index as the drawing part states it.</param>
    /// <param name="max">The axis's last addressable 1-based line (FS-01 §4.2).</param>
    /// <returns>The 1-based index, or zero.</returns>
    private static int Index(long zeroBased, int max) =>
        zeroBased >= 0 && zeroBased < max ? (int)zeroBased + 1 : 0;

    /// <summary>One integer out of a drawing part.</summary>
    /// <param name="text">The element's text or the attribute's value.</param>
    /// <param name="value">The value, or zero.</param>
    /// <returns><see langword="true"/> when the text is an invariant integer.</returns>
    /// <remarks>
    /// <para>Invariant, and it has to be said: <c>CA1305</c> is an error in this repo and
    /// <c>InvariantGlobalization</c> is off for this executable (see the csproj), so a
    /// culture-sensitive parse would read a digit group separator on some hosts and not on others.
    /// <see cref="NumberStyles.Integer"/> and nothing wider: surrounding whitespace and a leading
    /// sign are all <c>xsd:long</c>'s lexical space admits, and a thousands separator or an
    /// exponent in a drawing part is markup no producer writes.</para>
    /// <para>A leading sign is accepted rather than refused because ECMA-376's
    /// <c>ST_Coordinate</c> is signed and an anchor offset may legitimately be negative. What a
    /// negative <em>index</em> means is settled downstream by <see cref="Index"/>, in one place.</para>
    /// </remarks>
    private static bool TryNumber(string? text, out long value) =>
        long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
}
