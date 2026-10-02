namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// One diagnostic line. <see cref="Text"/> is the complete stderr line (already carrying its
/// DEP code); <see cref="File"/> exists only to sort findings deterministically, and is always
/// a repo-relative forward-slashed path so output never leaks a machine or user name.
/// </summary>
internal sealed record Finding(string Code, string File, string Text)
{
    /// <summary>
    /// A finding for <paramref name="file"/> whose code is the leading token of
    /// <paramref name="text"/>. Every message in <see cref="Message"/> starts <c>DEP0nn: </c>,
    /// so the code never has to be repeated at the call site.
    /// </summary>
    internal static Finding At(string file, string text) =>
        new(text[..text.IndexOf(':', StringComparison.Ordinal)], file, text);
}

/// <summary>Orders findings by (file, code, text) — deterministic across runs and platforms.</summary>
internal sealed class FindingComparer : IComparer<Finding>
{
    internal static readonly FindingComparer Instance = new();

    private FindingComparer()
    {
    }

    public int Compare(Finding? x, Finding? y)
    {
        if (ReferenceEquals(x, y))
        {
            return 0;
        }

        if (x is null)
        {
            return -1;
        }

        if (y is null)
        {
            return 1;
        }

        int byFile = string.CompareOrdinal(x.File, y.File);
        if (byFile != 0)
        {
            return byFile;
        }

        int byCode = string.CompareOrdinal(x.Code, y.Code);
        return byCode != 0 ? byCode : string.CompareOrdinal(x.Text, y.Text);
    }
}
