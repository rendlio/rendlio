namespace Rendlio.Model;

/// <summary>
/// The workbook metadata Rendlio carries, from <c>docProps/core.xml</c> (FS-01 §2.1).
/// </summary>
/// <remarks>
/// Two fields, deliberately. FS-01 §2.1 reads <c>dc:title</c> and <c>dc:creator</c> "only", and
/// they exist because the PDF emitter offers them as document metadata — everything else the
/// core-properties part carries (revision, timestamps, keywords, the last-modifying user) would
/// be either unused or a determinism and privacy hazard in the output, so it is not read at all.
/// </remarks>
/// <param name="Title">
/// <c>dc:title</c>, or <see langword="null"/> when the part is absent or declares no title.
/// </param>
/// <param name="Creator">
/// <c>dc:creator</c>, or <see langword="null"/> when the part is absent or declares no creator.
/// </param>
public sealed record DocProperties(string? Title, string? Creator)
{
    /// <summary>No metadata at all — the value for a package with no core-properties part.</summary>
    public static DocProperties Empty { get; } = new(null, null);

    /// <summary>Whether anything was found. False for <see cref="Empty"/>.</summary>
    public bool IsEmpty => Title is null && Creator is null;
}
