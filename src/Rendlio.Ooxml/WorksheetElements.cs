using System.Xml;

namespace Rendlio.Ooxml;

/// <summary>
/// The worksheet elements FS-01 §3 lists in document order that a <em>sibling</em> parser owns
/// rather than <see cref="WorksheetReader"/> itself.
/// </summary>
/// <remarks>
/// <para>The streamed pass has to recognise every one of them — a forward reader that walked past
/// an unknown element would read its children as if they were the sheet's own — but it must not
/// decide what they mean. So they are named here, dispatched through
/// <see cref="IWorksheetElementHandler"/>, and each is claimed by the module FS-01 assigns it
/// to.</para>
/// <para>Internal on purpose. Every one of these elements is parsed by FS-01, so every
/// implementation of the seam lives in this assembly; publishing it would freeze a shape that
/// still has to absorb the merge, conditional-formatting, hyperlink and print readers.</para>
/// </remarks>
internal enum WorksheetElement
{
    /// <summary><c>sheetProtection</c> — §2.2/§4.9, W1027 (info), no rendering effect.</summary>
    SheetProtection,

    /// <summary><c>autoFilter</c> — §4.9: ignored silently, because filter buttons are screen-only.</summary>
    AutoFilter,

    /// <summary><c>mergeCells</c> — §4.7, including the W1020 overlap rule.</summary>
    MergeCells,

    /// <summary><c>conditionalFormatting</c> — §3: parsed into <c>CfRule</c> records for the CF module.</summary>
    ConditionalFormatting,

    /// <summary><c>dataValidations</c> — §4.9: counted, W1015 (warn), status <c>skipped</c>.</summary>
    DataValidations,

    /// <summary><c>hyperlinks</c> — §4.8, resolved against the sheet's own relationships.</summary>
    Hyperlinks,

    /// <summary><c>printOptions</c> — §3, into <c>PrintSettings</c> for the layout/print module.</summary>
    PrintOptions,

    /// <summary><c>pageMargins</c> — §3, into <c>PrintSettings</c>.</summary>
    PageMargins,

    /// <summary><c>pageSetup</c> — §3, into <c>PrintSettings</c>; <c>@cellComments</c> is FS-03 §5.5.</summary>
    PageSetup,

    /// <summary><c>headerFooter</c> — §3, into <c>PrintSettings</c>.</summary>
    HeaderFooter,

    /// <summary><c>rowBreaks</c> — §3, into <c>PrintSettings</c>.</summary>
    RowBreaks,

    /// <summary><c>colBreaks</c> — §3, into <c>PrintSettings</c>.</summary>
    ColBreaks,

    /// <summary><c>tableParts</c> — §2.2/§4.9, W1026 (warn), <c>unsupported</c> pending OPEN-8.</summary>
    TableParts,

    /// <summary>
    /// <c>extLst</c> — §3: "x14 conditional formatting detected and handed to CF module". The
    /// whole extension list is one element here because its contents are in namespaces this
    /// module does not read; the CF module recognises its own <c>ext</c> children.
    /// </summary>
    ExtensionList,
}

/// <summary>
/// The one seam through which <see cref="WorksheetReader"/> hands a <see cref="WorksheetElement"/>
/// to the module that owns it.
/// </summary>
/// <remarks>
/// A single seam rather than a growing switch inside the streamed pass, so that FS-01's worksheet
/// children compose instead of editing each other, and so the elements still routed to
/// <see cref="DeferredWorksheetElements"/> are countable from one place.
/// </remarks>
internal interface IWorksheetElementHandler
{
    /// <summary>
    /// Handles one recognised element.
    /// </summary>
    /// <param name="element">Which element it is.</param>
    /// <param name="reader">
    /// The reader, positioned on the element's start tag. The implementation owns the element and
    /// must leave the reader on its <em>end</em> tag — the contract
    /// <see cref="XmlText.Read"/> and <see cref="XmlSubtree.Skip"/> already satisfy — so the
    /// streamed pass continues with the next sibling.
    /// </param>
    /// <param name="sheet">The sheet's name, for the report locations the handler raises.</param>
    public void Handle(WorksheetElement element, XmlReader reader, string sheet);
}

/// <summary>
/// The handler installed while FS-01's worksheet children are still landing: it recognises every
/// element and parses none of them.
/// </summary>
/// <remarks>
/// <para>Deliberately silent. Each element below carries a warning, a count or a
/// <c>PrintSettings</c> member that belongs to the module named in its comment, and emitting a
/// half-version of it here would put the same W-code in two places — which
/// <see cref="Rendlio.Report.WarningMessageTable.Combine"/> exists to make a hard failure. What
/// this type must not do is let the streamed pass walk into a subtree it does not understand, so
/// every case consumes its element whole.</para>
/// <para>Every <c>case</c> naming an FS section is a placeholder to be deleted, not a decision.
/// The front's audit step greps for this type to confirm none remain.</para>
/// </remarks>
internal sealed class DeferredWorksheetElements : IWorksheetElementHandler
{
    /// <summary>The shared instance; the type holds no state.</summary>
    internal static DeferredWorksheetElements Instance { get; } = new();

    /// <inheritdoc/>
    public void Handle(WorksheetElement element, XmlReader reader, string sheet)
    {
        switch (element)
        {
            // FS-01 §2.2/§4.9 — W1027 (info), "no rendering effect". Owner: the detect-only child.
            case WorksheetElement.SheetProtection:

            // FS-01 §4.9 — "ignored silently: filter buttons are screen-only". Owner: none needed;
            // routed here so the pass does not read `filterColumn` children as sheet content.
            case WorksheetElement.AutoFilter:

            // FS-01 §4.7 — CellRange list plus the W1020 overlap rule. Owner: the merges child.
            case WorksheetElement.MergeCells:

            // FS-01 §3 — CfRule records; semantics in FS-04. Owner: the conditional-formatting child.
            case WorksheetElement.ConditionalFormatting:

            // FS-01 §4.9 — counted, W1015 (warn), status skipped. Owner: the detect-only child.
            case WorksheetElement.DataValidations:

            // FS-01 §4.8 — Hyperlink records against the sheet's rels. Owner: the hyperlinks child.
            case WorksheetElement.Hyperlinks:

            // FS-01 §3 — PrintSettings; semantics in FS-03. Owner: the print-carrier child, which
            // also receives this reader's captured pageSetUpPr/@fitToPage (WorksheetContent).
            case WorksheetElement.PrintOptions:
            case WorksheetElement.PageMargins:
            case WorksheetElement.PageSetup:
            case WorksheetElement.HeaderFooter:
            case WorksheetElement.RowBreaks:
            case WorksheetElement.ColBreaks:

            // FS-01 §2.2/§4.9 — W1026 (warn), unsupported pending OPEN-8. Owner: the detect-only child.
            case WorksheetElement.TableParts:

            // FS-01 §3 — "x14 conditional formatting detected and handed to CF module". Owner: the
            // conditional-formatting child.
            case WorksheetElement.ExtensionList:
                XmlSubtree.Skip(reader);
                break;

            default:
                // Unreachable while the enum and this switch agree. A member added without a case
                // here would otherwise be walked into as sheet content, which is the one failure
                // this seam exists to prevent.
                throw new ArgumentOutOfRangeException(
                    nameof(element),
                    element,
                    "No FS-01 §3 owner is recorded for this worksheet element.");
        }
    }
}
