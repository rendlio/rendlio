using System.Xml;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-12 §4 item 3's cap on one string, as the reader in hand states it: how long a string put together
/// from several nodes may be, and the part to name when one is longer.
/// </summary>
/// <param name="Max">The most UTF-16 units one string may have.</param>
/// <param name="PartName">The part being read.</param>
internal readonly record struct TextCap(int Max, string PartName)
{
    /// <summary>The cap of the run a reader belongs to.</summary>
    /// <param name="reader">A reader made by <see cref="GuardedXml"/>, with or without the filter around it.</param>
    /// <returns>The cap; the default one for a reader that no governor stands behind.</returns>
    internal static TextCap Of(XmlReader reader) =>
        (reader as ITextCapped)?.Cap ?? new(ResourceLimits.Defaults.MaxStringLength, string.Empty);

    /// <summary>
    /// The most UTF-16 units a string of <see cref="Max"/> characters takes in the file: every one of them
    /// written as an escape.
    /// </summary>
    internal long MaxInFile => (long)Max * XStringEscapes.EscapeLength;

    /// <summary>Refuses a string that is longer than the cap.</summary>
    /// <param name="length">The length the string has, or is about to have.</param>
    /// <exception cref="ResourceLimitException">It is over the cap: W8102, exit 4.</exception>
    internal void Check(long length)
    {
        if (length > Max)
        {
            throw Refusal();
        }
    }

    /// <summary>
    /// Refuses a string that is longer than the cap once its <c>_xHHHH_</c> escapes are read. Excel writes a
    /// carriage return as one, so a cell of 32,000 characters may stand in the file as 34,000.
    /// </summary>
    /// <param name="written">The string as it stands in the file.</param>
    /// <exception cref="ResourceLimitException">It is over the cap: W8102, exit 4.</exception>
    internal void CheckDecoded(string written)
    {
        if (written.Length > Max)
        {
            Check(XStringEscapes.DecodedLength(written));
        }
    }

    /// <summary>What a string over the cap is refused with.</summary>
    /// <returns>W8102, exit 4.</returns>
    internal ResourceLimitException Refusal() => new(LimitKind.StringLength, Max, PartName);
}

/// <summary>A reader that knows the <see cref="TextCap"/> of the run it belongs to.</summary>
internal interface ITextCapped
{
    /// <summary>The cap.</summary>
    internal TextCap Cap { get; }
}
