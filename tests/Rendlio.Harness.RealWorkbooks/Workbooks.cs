namespace Rendlio.Harness.RealWorkbooks;

/// <summary>Where a workbook comes from, and with that what may be said about it.</summary>
internal enum Group
{
    /// <summary>Our own, in the repository.</summary>
    Ours,

    /// <summary>The public test workbooks that have something on them.</summary>
    Corpus,

    /// <summary>The templates that come with Excel. Microsoft's, so only counted.</summary>
    Templates,

    /// <summary>Templates from Excel's gallery. The same.</summary>
    Gallery,

    /// <summary>Somebody's own files. Only counted.</summary>
    Private,
}

/// <summary>One workbook of the comparison.</summary>
/// <param name="Id">Its name in the table, the store and every line of output.</param>
/// <param name="Group">Its group.</param>
/// <param name="Title">What it is called for a reader who may see it.</param>
/// <param name="Path">The file.</param>
/// <param name="Sha256">Of the file.</param>
/// <param name="Census">What is in it.</param>
internal sealed record Workbook(string Id, Group Group, string Title, string Path, string Sha256, Census Census)
{
    /// <summary>
    /// Whether the workbooks of a group are everybody's: only those are named outside the store, and only
    /// those make the number, so that anybody can repeat it.
    /// </summary>
    internal static bool IsPublic(Group group) => group is Group.Ours or Group.Corpus;
}

/// <summary>What Excel made of a workbook: the <c>excel.json</c> that <c>excel-pdf.ps1</c> writes.</summary>
/// <param name="Sha256">Of the workbook it opened.</param>
/// <param name="Excel">Version and build.</param>
/// <param name="Day">The day of the PDF, which is what <c>TODAY()</c> and a date in a header say in it.</param>
/// <param name="Region">The regional profile of the computer.</param>
/// <param name="Seconds">How long it took.</param>
/// <param name="Failure">Why there is no PDF, or null.</param>
/// <param name="Sheets">The sheets in workbook order, with the pages each prints.</param>
internal sealed record ExcelRecord(
    string Sha256,
    string Excel,
    string Day,
    string Region,
    double Seconds,
    string? Failure,
    IReadOnlyList<SheetPages> Sheets);

/// <summary>How many pages one sheet prints.</summary>
internal sealed record SheetPages(string Name, bool Visible, int Pages);

/// <summary>One line of the plan <c>excel-pdf.ps1</c> works through.</summary>
internal sealed record PlannedWorkbook(
    string Id,
    string Workbook,
    string Sha256,
    string Pdf,
    string Record,
    bool StoredValues,
    IReadOnlyList<int> LetterSheets,
    double Minutes,
    bool Quiet);

internal sealed record ExcelPlan(IReadOnlyList<PlannedWorkbook> Workbooks);

/// <summary>Collects the four groups.</summary>
internal static class Workbooks
{
    internal static IReadOnlyList<Workbook> Collect(Store store)
    {
        ArgumentNullException.ThrowIfNull(store);
        GroupFolders folders = store.Folders();

        return
        [
            .. Fixtures(),
            .. Corpus(folders.Corpus),
            .. Counted(store, "T", Group.Templates, store.Templates),
            .. Counted(store, "G", Group.Gallery, folders.Gallery),
            .. Counted(store, "P", Group.Private, folders.Private),
        ];
    }

    /// <summary>Where Excel's PDF of a workbook lies: beside our own ones, in the store for the rest.</summary>
    internal static (string Pdf, string Record) ExcelFiles(Store store, Workbook workbook)
    {
        string folder = workbook.Group == Group.Ours
            ? Path.GetDirectoryName(workbook.Path)!
            : store.ExcelFolder(workbook.Id);
        return (Path.Combine(folder, "excel.pdf"), Path.Combine(folder, "excel.json"));
    }

    /// <summary>Excel's record of these very bytes, or null when it has not seen them yet.</summary>
    internal static ExcelRecord? Record(Store store, Workbook workbook)
    {
        (string pdf, string path) = ExcelFiles(store, workbook);
        ExcelRecord? record = Store.Read<ExcelRecord>(path);
        return record is not null
            && string.Equals(record.Sha256, workbook.Sha256, StringComparison.Ordinal)
            && (record.Failure is not null || File.Exists(pdf))
                ? record
                : null;
    }

    internal static ExcelPlan Plan(Store store, IEnumerable<Workbook> workbooks) =>
        new(
        [
            .. workbooks
                .Where(workbook => Record(store, workbook) is null)
                .Select(workbook =>
                {
                    (string pdf, string record) = ExcelFiles(store, workbook);
                    return new PlannedWorkbook(
                        workbook.Id,
                        workbook.Path,
                        workbook.Sha256,
                        pdf,
                        record,
                        workbook.Census.StoredValues,
                        workbook.Census.LetterSheets,
                        // A guess of how long Excel needs, so that a turn does not end in the middle of it.
                        Math.Round(0.5 + (workbook.Census.Cells / 30_000.0), 1),
                        !Workbook.IsPublic(workbook.Group));
                })
                .OrderBy(static planned => planned.Minutes),
        ]);

    // Numbered and not named: whatever this program writes may end up in a log.
    private static IEnumerable<Workbook> Counted(Store store, string letter, Group group, string? folder)
    {
        // The same file twice is one workbook.
        List<(string File, string Sha256)> files =
            [.. Files(folder).Select(static file => (file, Store.Sha256(file))).DistinctBy(static file => file.Item2, StringComparer.Ordinal)];
        IReadOnlyList<string> numbers = store.Number(letter, [.. files.Select(static file => file.Sha256)]);
        return files.Select((file, at) => new Workbook(
            numbers[at], group, Path.GetFileNameWithoutExtension(file.File), Path.GetFullPath(file.File), file.Sha256, Census.Of(file.File)));
    }

    private static IEnumerable<Workbook> Corpus(string? folder)
    {
        if (folder is null)
        {
            yield break;
        }

        foreach (string entry in Directory.EnumerateDirectories(folder).Order(StringComparer.Ordinal))
        {
            string file = Directory.EnumerateFiles(entry, "workbook.*").Single();
            var census = Census.Of(file);
            if (census.IsReal)
            {
                yield return new Workbook(
                    Path.GetFileName(entry), Group.Corpus, Title(entry), file, Store.Sha256(file), census);
            }
        }
    }

    private static string Title(string entry)
    {
        string? line = File.ReadLines(Path.Combine(entry, "meta.yaml"))
            .FirstOrDefault(static line => line.StartsWith("title:", StringComparison.Ordinal));
        return line?["title:".Length..].Trim().Trim('"') ?? Path.GetFileName(entry);
    }

    private static IEnumerable<Workbook> Fixtures() =>
        Directory.Exists(Store.Fixtures)
            ? Directory.EnumerateDirectories(Store.Fixtures)
                .Order(StringComparer.Ordinal)
                .Select(static folder => Read(
                    Path.GetFileName(folder), Group.Ours, Path.GetFileName(folder), Path.Combine(folder, "input.xlsx")))
            : [];

    private static IEnumerable<string> Files(string? folder) =>
        folder is not null && Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder)
                .Where(static file => Path.GetExtension(file).ToUpperInvariant() is ".XLSX" or ".XLSM"
                    && !Path.GetFileName(file).StartsWith("~$", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
            : [];

    private static Workbook Read(string id, Group group, string title, string file) =>
        new(id, group, title, Path.GetFullPath(file), Store.Sha256(file), Census.Of(file));
}
