namespace Rendlio.Tools.FontProfiles;

/// <summary>
/// One diagnostic line. <see cref="Text"/> is the complete stderr line, already carrying its
/// <c>FNT0nn</c> code; <see cref="Code"/> exists so a caller can sort and count without parsing
/// prose.
/// </summary>
/// <param name="Code">The <c>FNT0nn</c> code, taken from the head of <paramref name="Text"/>.</param>
/// <param name="Text">The complete line.</param>
internal sealed record Finding(string Code, string Text)
{
    /// <summary>
    /// A finding whose code is the leading token of <paramref name="text"/> — every message in
    /// <see cref="Message"/> starts <c>FNT0nn: </c>, so the code is never repeated at a call site.
    /// </summary>
    /// <param name="text">The complete line.</param>
    /// <returns>The finding.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> carries no code prefix.</exception>
    internal static Finding Of(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        int colon = text.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0)
        {
            throw new ArgumentException("A finding must start with its FNT code.", nameof(text));
        }

        return new Finding(text[..colon], text);
    }
}
