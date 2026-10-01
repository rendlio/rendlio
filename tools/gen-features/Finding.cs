namespace Rendlio.Tools.GenFeatures;

/// <summary>
/// One diagnostic line. <see cref="Text"/> is the complete stderr line (already
/// carrying its GEN/REG code); <see cref="File"/> and <see cref="Line"/> exist only to
/// sort findings by (file, line, code) per FEATURE-REGISTRY-TOOLING.md §6.7.
/// </summary>
internal sealed record Finding(string Code, string File, int Line, string Text)
{
    /// <summary>Finding with no meaningful line number (whole-file or cross-entry checks).</summary>
    internal static Finding AtFile(string code, string file, string text) => new(code, file, 0, text);
}

/// <summary>Orders findings by (file, line, code, text) — deterministic across runs and platforms.</summary>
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

        int byLine = x.Line.CompareTo(y.Line);
        if (byLine != 0)
        {
            return byLine;
        }

        int byCode = string.CompareOrdinal(x.Code, y.Code);
        return byCode != 0 ? byCode : string.CompareOrdinal(x.Text, y.Text);
    }
}
