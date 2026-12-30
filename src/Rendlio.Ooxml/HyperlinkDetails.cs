namespace Rendlio.Ooxml;

/// <summary>
/// What the report says about a link that a document does not have (FS-01 §4.8). One wording per feature
/// and status, because FS-09 §6 keeps the first; here, because the reader and the layout both say them.
/// </summary>
public static class HyperlinkDetails
{
    /// <summary>For <c>F-PARSE-hyperlinks</c> <c>skipped</c>.</summary>
    public const string LeadsNowhere =
        "The link leads nowhere in this document, so there is nothing to click: it names no cells or no "
        + "target, a place this workbook does not have, or a page that is not printed. The cell prints as "
        + "it does without a link.";

    /// <summary>For <c>F-SEC-hyperlink-scheme</c> <c>skipped</c>.</summary>
    public const string AddressNotAllowed =
        "The link is left out of the PDF, because its address is not a web or mail address: only http, "
        + "https and mailto are written (FS-12 T16), and a link to a file, a program or a script is not. "
        + "The cell prints as it does without a link.";

    /// <summary>For <c>F-PARSE-hyperlinks</c> <c>approximated</c>.</summary>
    public const string AddressNotWorkedOut =
        "The cell prints, but it cannot be clicked: its HYPERLINK formula calculates the address in a way "
        + "Rendlio Sheets does not follow (FS-01 §4.8), or the document already has as many links as it "
        + "can carry.";

    /// <summary>For <c>F-LAY-drawing-links</c> <c>approximated</c>.</summary>
    public const string OnADrawing =
        "The picture or shape is a link in the workbook and cannot be clicked in the PDF: only the links of "
        + "cells are written so far (FS-03 §15.3). How it prints does not depend on the link.";
}
