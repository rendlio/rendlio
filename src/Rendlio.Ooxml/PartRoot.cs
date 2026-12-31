using System.Globalization;
using System.Xml;

namespace Rendlio.Ooxml;

/// <summary>
/// The first element of a part the workbook cannot do without, checked before anything in the part
/// is read (FS-01 §1.4).
/// </summary>
/// <remarks>
/// Every reader takes the elements it knows and lets the others go. In a part whose first element is
/// another one it knows none of them, so the part gave nothing and no word was said: a sheet came
/// out empty, a workbook lost its number formats, and the run was a success.
/// </remarks>
internal static class PartRoot
{
    /// <summary>The root of the workbook part.</summary>
    internal const string Workbook = "workbook";

    /// <summary>The root of a worksheet part.</summary>
    internal const string Worksheet = "worksheet";

    /// <summary>The root of the style part.</summary>
    internal const string Styles = "styleSheet";

    /// <summary>The root of the shared-string part.</summary>
    internal const string SharedStrings = "sst";

    /// <summary>Moves a reader to the root of a part and refuses the workbook when it is another one.</summary>
    /// <param name="reader">A reader at the start of the part.</param>
    /// <param name="partName">The part, which the message names.</param>
    /// <param name="localName">The name its root has in SpreadsheetML.</param>
    /// <exception cref="InvalidContainerException">Another root: W1003, <c>invalid-input</c>, exit 3.</exception>
    internal static void Require(XmlReader reader, string partName, string localName)
    {
        if (!XmlChildren.MoveToRoot(reader, localName))
        {
            throw Refused(
                partName,
                string.Format(CultureInfo.InvariantCulture, "its first element is not the {0} of a workbook", localName));
        }
    }

    /// <summary>
    /// The same for a worksheet, of which another root is not the end of the run: Excel opens such a
    /// workbook, shows the sheet empty and prints the others (measured 30 December 2026).
    /// </summary>
    /// <param name="reader">A reader at the start of the part.</param>
    /// <returns><see langword="false"/> when the part is no worksheet and there is nothing to read in it.</returns>
    internal static bool MoveToWorksheet(XmlReader reader) => XmlChildren.MoveToRoot(reader, Worksheet);

    /// <summary>The refusal of a required part that is there and cannot be used.</summary>
    /// <param name="partName">The part.</param>
    /// <param name="detail">Why not.</param>
    /// <returns>The exception to throw.</returns>
    internal static InvalidContainerException Refused(string partName, string detail) =>
        InvalidContainerException.Identity(
            ParseWarnings.RequiredPartMissing,
            string.Format(CultureInfo.InvariantCulture, "{0} ({1})", partName, detail));
}
