using System.Diagnostics.CodeAnalysis;

namespace Rendlio.Report;

/// <summary>
/// Where in the workbook something happened (FS-09 §2). At least one component is non-null:
/// a report entry without a location tells the user nothing actionable, so the type refuses
/// to exist in that state.
/// </summary>
[SuppressMessage(
    "Naming",
    "CA1720:Identifier contains type name",
    Justification = "objectId is a field name in the published compat-report schema.")]
public sealed record ReportLocation
{
    /// <summary>Creates a location from any non-empty combination of its three components.</summary>
    /// <param name="sheet">Sheet name, or <see langword="null"/> when the finding is workbook-wide.</param>
    /// <param name="reference">A1 cell or range (<c>B7</c>, <c>A1:C30</c>), or <see langword="null"/>.</param>
    /// <param name="objectId">Drawing/chart part-relative id, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">All three components are <see langword="null"/>.</exception>
    public ReportLocation(string? sheet, string? reference, string? objectId)
    {
        if (sheet is null && reference is null && objectId is null)
        {
            throw new ArgumentException(
                "A report location needs at least one of sheet, ref or objectId.",
                nameof(sheet));
        }

        Sheet = sheet;
        Ref = reference;
        ObjectId = objectId;
    }

    /// <summary>Sheet name, or <see langword="null"/> when the finding is workbook-wide.</summary>
    public string? Sheet { get; }

    /// <summary>A1 cell or range, or <see langword="null"/>.</summary>
    public string? Ref { get; }

    /// <summary>Drawing/chart part-relative id, or <see langword="null"/>.</summary>
    public string? ObjectId { get; }

    /// <summary>A whole-sheet location.</summary>
    /// <param name="sheet">Sheet name.</param>
    /// <returns>The location.</returns>
    /// <exception cref="ArgumentException"><paramref name="sheet"/> is null or empty.</exception>
    public static ReportLocation ForSheet(string sheet)
    {
        ArgumentException.ThrowIfNullOrEmpty(sheet);
        return new ReportLocation(sheet, null, null);
    }

    /// <summary>A cell or range location.</summary>
    /// <param name="sheet">Sheet name, or <see langword="null"/> for a workbook-level range.</param>
    /// <param name="reference">A1 cell or range.</param>
    /// <returns>The location.</returns>
    /// <exception cref="ArgumentException"><paramref name="reference"/> is null or empty.</exception>
    public static ReportLocation ForCell(string? sheet, string reference)
    {
        ArgumentException.ThrowIfNullOrEmpty(reference);
        return new ReportLocation(sheet, reference, null);
    }

    /// <summary>A drawing/chart location.</summary>
    /// <param name="sheet">Sheet name, or <see langword="null"/> when unknown.</param>
    /// <param name="objectId">Part-relative drawing id.</param>
    /// <returns>The location.</returns>
    /// <exception cref="ArgumentException"><paramref name="objectId"/> is null or empty.</exception>
    public static ReportLocation ForObject(string? sheet, string objectId)
    {
        ArgumentException.ThrowIfNullOrEmpty(objectId);
        return new ReportLocation(sheet, null, objectId);
    }
}

/// <summary>
/// Ordinal ordering of locations by (sheet, ref, objectId) with nulls first. Exists only to
/// keep report output deterministic (FS-09 §6) — a location is not intrinsically ordered, so
/// this lives beside the type rather than on it.
/// </summary>
public sealed class ReportLocationComparer : IComparer<ReportLocation?>
{
    /// <summary>The shared instance.</summary>
    public static ReportLocationComparer Instance { get; } = new();

    private ReportLocationComparer()
    {
    }

    /// <summary>Compares two locations.</summary>
    /// <param name="x">First location.</param>
    /// <param name="y">Second location.</param>
    /// <returns>A negative value, zero, or a positive value.</returns>
    public int Compare(ReportLocation? x, ReportLocation? y)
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

        int bySheet = CompareComponent(x.Sheet, y.Sheet);
        if (bySheet != 0)
        {
            return bySheet;
        }

        int byRef = CompareComponent(x.Ref, y.Ref);
        return byRef != 0 ? byRef : CompareComponent(x.ObjectId, y.ObjectId);
    }

    private static int CompareComponent(string? left, string? right) => (left, right) switch
    {
        (null, null) => 0,
        (null, _) => -1,
        (_, null) => 1,
        _ => string.CompareOrdinal(left, right),
    };
}
