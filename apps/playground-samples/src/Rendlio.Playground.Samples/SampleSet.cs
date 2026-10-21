namespace Rendlio.Playground.Samples;

/// <summary>
/// The public sample set: the workbooks the FS-16 §3.3 gallery is built from, and the editorial
/// text each one carries.
/// </summary>
/// <remarks>
/// <para>Three entries, and every one of them is ours: authored by the recipe in
/// <see cref="SampleWorkbooks"/>, small, and carrying no third-party content. <b>No corpus file is
/// ever a sample</b> — the corpus lives outside this repository (FS-13), is not redistributable,
/// and the gallery is served from a public-read container.</para>
/// <para>The ids are the ones the committed gallery document already carries
/// (<c>apps/playground-api/src/Rendlio.Playground.Api/Samples/samples.v1.json</c>), so swap day
/// replaces that document's <em>content</em> rather than the identifiers the island keys on and
/// the <c>/playground/r/{jobId}</c> route links to.</para>
/// <para>Declaration order is gallery order, and it is fixed. The generator never sorts and never
/// enumerates a directory to decide what to convert: a set that came off the filesystem would put
/// the gallery's running order at the mercy of a locale-dependent sort.</para>
/// </remarks>
internal static class SampleSet
{
    /// <summary>The samples, in gallery order.</summary>
    internal static readonly IReadOnlyList<Sample> All =
    [
        new Sample(
            "invoice-3p",
            "invoice-3p.xlsx",
            "Invoice (3 pages)",
            "A three-page invoice: a header block, a line-item table that runs past one page, and a "
            + "totals block. Manual page breaks fix the page count, so the title stays true of the "
            + "workbook rather than of any one renderer and its row-height arithmetic."),
        new Sample(
            "budget-charts",
            "budget-charts.xlsx",
            "Budget with charts",
            "A departmental budget with a clustered column chart plotting planned against actual "
            + "spend. The chart is a real DrawingML chart part, anchored on the sheet."),
        new Sample(
            "timesheet-wide",
            "timesheet-wide.xlsx",
            "Wide timesheet",
            "A landscape timesheet fourteen columns across, with a repeated header row and a "
            + "print setup that fits the width to one page."),
    ];

    /// <summary>One entry of the set.</summary>
    /// <param name="Id">
    /// The gallery id: a lowercase slug, because it reaches a URL and keys the island's list.
    /// </param>
    /// <param name="FixtureFileName">The workbook's file name under the lane's fixtures directory.</param>
    /// <param name="Title">The gallery title.</param>
    /// <param name="Description">
    /// The gallery description, as it reads for a REAL conversion. Against a stub binary the
    /// generator prefixes <see cref="GalleryDocument.PlaceholderMarker"/> to it — see
    /// <see cref="CliKind"/>.
    /// </param>
    internal sealed record Sample(string Id, string FixtureFileName, string Title, string Description);
}
