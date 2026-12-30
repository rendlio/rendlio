using System.Text;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf;

/// <summary>
/// The entries of one link area (FS-07 §4.1), spelled as they stand in the file. Like
/// <see cref="PdfImageXObject"/> it names no type of the PDF library; <see cref="PdfSharpEmitter"/> puts
/// the entries into an object.
/// </summary>
/// <remarks>
/// An address becomes a URI action and nothing else does: there is no code here for a launch, script or
/// file action, and an address outside FS-12 T16's list is refused, whoever hands it over.
/// </remarks>
internal static class PdfLinkAnnotation
{
    /// <summary>
    /// ISO 32000-1 table 165's Print flag, alone. ISO 19005-2 §6.3.2 wants it set and the flags that hide
    /// an annotation clear.
    /// </summary>
    internal const int Flags = 4;

    /// <summary>No frame round the area; without the entry a viewer draws one.</summary>
    internal const string NoBorder = "[0 0 0]";

    /// <summary>The <c>/Rect</c> of an area: its lower left and upper right corner, from the page's lower left.</summary>
    /// <param name="rect">The area, from the page's upper left.</param>
    /// <param name="pageHeightPt">The page's height.</param>
    /// <returns>The array.</returns>
    internal static string Rect(IrRect rect, double pageHeightPt) =>
        "[" + PdfOperands.Coordinate(rect.X)
        + " " + PdfOperands.Coordinate(pageHeightPt - rect.Y - rect.H)
        + " " + PdfOperands.Coordinate(rect.X + rect.W)
        + " " + PdfOperands.Coordinate(pageHeightPt - rect.Y)
        + "]";

    /// <summary>The <c>/A</c> of an area that leads to a web or mail address.</summary>
    /// <param name="uri">The address.</param>
    /// <returns>The action dictionary.</returns>
    /// <exception cref="InvalidOperationException"><see cref="IrLinkUri.IsValid"/> refuses the address.</exception>
    internal static string UriAction(string uri)
    {
        if (!IrLinkUri.IsValid(uri))
        {
            throw new InvalidOperationException(
                "A link names an address no document may carry: FS-12 T16 allows http, https and mailto "
                + "alone, in visible ASCII characters. The layout makes no such link, and FS-08 §7's "
                + "validator refuses one, so this document came from neither.");
        }

        var action = new StringBuilder("<</Type/Action/S/URI/URI(", uri.Length + 32);
        foreach (char character in uri)
        {
            // ISO 32000-1 §7.3.4.2: these three inside a literal string, and nothing else.
            if (character is '\\' or '(' or ')')
            {
                action.Append('\\');
            }

            action.Append(character);
        }

        return action.Append(")>>").ToString();
    }
}
