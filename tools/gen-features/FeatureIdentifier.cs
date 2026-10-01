using System.Diagnostics.CodeAnalysis;

namespace Rendlio.Tools.GenFeatures;

/// <summary>
/// Mangles a registry id into its generated C# identifier
/// (FEATURE-REGISTRY-TOOLING.md §3.1). Culture-free by construction:
/// <see cref="char.ToUpperInvariant(char)"/> only, so a tr-TR host cannot corrupt
/// `F-PARSE-…` into `F_PARSE_İ…`.
/// </summary>
internal static class FeatureIdentifier
{
    /// <summary>
    /// `F-STY-xf-resolution` → `F_STY_XfResolution`; `F-PDF-17` → `F_PDF_17`.
    /// Assumes the id already satisfies invariant I3.
    /// </summary>
    internal static string Mangle(string featureId)
    {
        ArgumentException.ThrowIfNullOrEmpty(featureId);

        string[] parts = featureId.Split('-');
        if (parts.Length < 3)
        {
            throw new ArgumentException($"'{featureId}' is not F-<AREA>-<slug>.", nameof(featureId));
        }

        var identifier = new System.Text.StringBuilder("F_", featureId.Length + 2);
        identifier.Append(parts[1]).Append('_');
        for (int i = 2; i < parts.Length; i++)
        {
            identifier.Append(Pascal(parts[i]));
        }

        return identifier.ToString();
    }

    [SuppressMessage(
        "Globalization",
        "CA1308:Normalize strings to uppercase",
        Justification = "Not normalizing for comparison — this upper-cases a single leading char.")]
    private static string Pascal(string segment)
    {
        if (segment.Length == 0)
        {
            return segment;
        }

        char first = segment[0];
        return char.IsAsciiLetter(first)
            ? string.Concat(stackalloc[] { char.ToUpperInvariant(first) }, segment.AsSpan(1))
            : segment;
    }
}
