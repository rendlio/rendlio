using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-01 §3's worksheet children that a <em>sibling</em> parser owns rather than
/// <see cref="WorksheetReader"/> itself: <c>mergeCells</c> (§4.7) and the six print elements
/// (§4.10), each handed to the reader §3 assigns it to.
/// </summary>
/// <remarks>
/// <para>The streamed pass has to recognise every one of them — a forward reader that walked past
/// an element it did not know would read its children as if they were the sheet's own — but it must
/// not decide what they mean. Recognition therefore lives here, with the readers that own the
/// elements, and the pass asks one question: is this child one of yours? Everything it is not is
/// markup §3 does not list, and the pass consumes it whole (§2.3).</para>
/// <para>This type replaces the <c>IWorksheetElementHandler</c> seam and its
/// <c>DeferredWorksheetElements</c> no-op, which existed to route elements §3 named to modules that
/// had not landed. §3's list has no such element left — <c>conditionalFormatting</c> and
/// <c>extLst</c> went to <see cref="ConditionalFormattingReader"/>, <c>sheetProtection</c>,
/// <c>autoFilter</c>, <c>dataValidations</c>, <c>hyperlinks</c> and <c>tableParts</c> to
/// <see cref="DetectOnlyContent"/> and the hyperlink pass, and the seven below to the two readers
/// here — so the placeholder its own contract said to delete when its module arrived is gone. Git
/// history keeps it if a future front ever needs deferral again.</para>
/// <para>One instance per worksheet part, because the readers it owns hold per-sheet state (§4.7's
/// overlap rule is stated against "a previously accepted merge" on <em>this</em> sheet, and §4.10's
/// six elements are assembled into one carrier at the end). The results are read back off it once
/// the pass is done rather than pushed into the pass as they are parsed.</para>
/// </remarks>
internal sealed class WorksheetChildren
{
    private const string MergeCellsElement = "mergeCells";

    private readonly MergedCellsReader _merges;
    private readonly PrintSettingsReader _print;

    /// <summary>Creates the children of one sheet.</summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="sheetName">The sheet's name, for the report locations the children raise.</param>
    /// <param name="governor">The run's governor — FS-12 §5's caps and the checkpoint cadence.</param>
    internal WorksheetChildren(ReportBuilder report, string sheetName, ResourceGovernor governor)
    {
        _merges = new MergedCellsReader(report, sheetName, governor);
        _print = new PrintSettingsReader(report, sheetName);
    }

    /// <summary>The merges that survived §4.7's overlap rule, in document order.</summary>
    internal IReadOnlyList<CellRange> Merges => _merges.Merges;

    /// <summary>
    /// The sheet's print markup, or <see langword="null"/> when it declared none (§3, §4.10).
    /// </summary>
    /// <param name="fitToPage">
    /// <c>sheetPr/pageSetUpPr/@fitToPage</c> as the streamed pass read it — a grandchild of an
    /// element these children never see.
    /// </param>
    /// <returns>The carrier, or <see langword="null"/>.</returns>
    internal PrintSettings? Print(bool? fitToPage) => _print.Settings(fitToPage);

    /// <summary>
    /// Reads one child of the <c>worksheet</c> element if it is one of the seven these readers own.
    /// </summary>
    /// <param name="reader">
    /// The reader, positioned on a <c>worksheet</c> child's start tag. A reader that returns
    /// <see langword="true"/> has consumed the element and left the reader on its <em>end</em> tag
    /// — the contract <see cref="XmlText.Read"/> and <see cref="XmlSubtree.Skip"/> already satisfy
    /// — so the streamed pass continues with the next sibling. A <see langword="false"/> leaves
    /// the reader exactly where it was.
    /// </param>
    /// <returns>Whether one of these children claimed the element.</returns>
    internal bool Read(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        if (string.Equals(reader.LocalName, MergeCellsElement, StringComparison.Ordinal))
        {
            _merges.Read(reader);
            return true;
        }

        return _print.Read(reader);
    }
}
