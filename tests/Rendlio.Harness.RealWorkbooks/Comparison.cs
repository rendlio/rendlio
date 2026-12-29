using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Rendlio.Harness.Pipeline;
using SkiaSharp;

namespace Rendlio.Harness.RealWorkbooks;

/// <summary>One workbook: our PDF made, and every page of it held beside Excel's.</summary>
internal static class Comparison
{
    /// <summary>A page larger than this is looked at in a lower resolution, both sides alike.</summary>
    private const double MostPixels = 20_000_000;

    /// <summary>
    /// How many pages of one workbook are compared at the same time. Drawing them is one at a time in any
    /// case, because pdfium is; the comparing is what takes long.
    /// </summary>
    private const int PagesAtOnce = 8;

    /// <summary>Of a longer document only the first pages and the worst ones get a picture.</summary>
    private const int MostPictures = 12;

    private const int FirstPictures = 3;

    internal static async Task<WorkbookResult> Run(Store store, Workbook workbook, CancellationToken ct = default)
    {
        ExcelRecord record = Workbooks.Record(store, workbook)
            ?? throw new InvalidOperationException(workbook.Id + " has no PDF of Excel's yet: see tools/real-workbooks.");
        string folder = store.OurFolder(workbook.Id);
        Directory.CreateDirectory(folder);

        if (record.Failure is not null)
        {
            return Result(workbook, record, record.Failure, new Conversion(0, false, string.Empty, []), [], ([], [], null));
        }

        Conversion conversion = await Engine.Convert(workbook, record, folder, ct).ConfigureAwait(false);
        byte[] excel = await File.ReadAllBytesAsync(Workbooks.ExcelFiles(store, workbook).Pdf, ct).ConfigureAwait(false);
        byte[] ours = conversion.HasDocument
            ? await File.ReadAllBytesAsync(Engine.Pdf(folder), ct).ConfigureAwait(false)
            : [];

        IReadOnlyList<(double WidthPt, double HeightPt)> excelSizes = PdfRaster.PageSizes(excel);
        IReadOnlyList<(double WidthPt, double HeightPt)> ourSizes = ours.Length == 0 ? [] : PdfRaster.PageSizes(ours);
        IReadOnlyList<PagePair> pairs = PagePairs.Of(record.Sheets, excelSizes.Count, conversion.Sheets, ourSizes.Count);

        IReadOnlyList<PageText> excelText = Text(excel, ct);
        IReadOnlyList<PageText> ourText = ours.Length == 0 ? [] : Text(ours, ct);

        double[] likeness = Compare(pairs, excel, excelSizes, ours, ourSizes, ct);
        PageTexts[] pages =
        [
            .. pairs.Select((pair, at) =>
            {
                PageText? left = pair.Excel is { } l ? excelText[l] : null;
                PageText? right = pair.Ours is { } r ? ourText[r] : null;
                (int missing, int extra) = Words(left is null ? [] : [left], right is null ? [] : [right]);
                return new PageTexts(
                    new PageResult(pair.Sheet, pair.InSheet, pair.Excel + 1, pair.Ours + 1, likeness[at], missing, extra),
                    left,
                    right);
            }),
        ];

        Pictures(folder, pages, excel, excelSizes, ours, ourSizes);
        Difference? first = conversion.HasDocument
            ? FirstDifference.Of(pages, ct)
            : new Difference(FirstDifference.NoDocument, conversion.Ending);
        return Result(workbook, record, null, conversion, pages, (excelText, ourText, first));
    }

    private static double[] Compare(
        IReadOnlyList<PagePair> pairs,
        byte[] excel,
        IReadOnlyList<(double WidthPt, double HeightPt)> excelSizes,
        byte[] ours,
        IReadOnlyList<(double WidthPt, double HeightPt)> ourSizes,
        CancellationToken ct)
    {
        double[] likeness = new double[pairs.Count];
        IEnumerable<IGrouping<int, (int At, int Excel, int Ours)>> both = Enumerable.Range(0, pairs.Count)
            .Where(at => pairs[at] is { Excel: not null, Ours: not null })
            .Select(at => (At: at, Excel: pairs[at].Excel!.Value, Ours: pairs[at].Ours!.Value))
            .GroupBy(pair => Math.Min(Resolution(excelSizes[pair.Excel]), Resolution(ourSizes[pair.Ours])));

        foreach (IGrouping<int, (int At, int Excel, int Ours)> group in both)
        {
            IEnumerable<((int At, int Excel, int Ours) Pair, SKBitmap Excel, SKBitmap Ours)> drawn = group.Zip(
                PdfRaster.Bitmaps(excel, group.Select(static pair => pair.Excel), group.Key),
                PdfRaster.Bitmaps(ours, group.Select(static pair => pair.Ours), group.Key));
            Parallel.ForEach(
                Partitioner.Create(drawn, EnumerablePartitionerOptions.NoBuffering),
                new ParallelOptions { MaxDegreeOfParallelism = PagesAtOnce, CancellationToken = ct },
                one => likeness[one.Pair.At] = PageLikeness.Compare(
                    PdfRaster.Page(one.Excel, excelSizes[one.Pair.Excel]),
                    PdfRaster.Page(one.Ours, ourSizes[one.Pair.Ours]),
                    ct));
        }

        return likeness;
    }

    /// <summary>Words and numbers of one side the other does not have, wherever on the pages they stand.</summary>
    internal static (int Missing, int Extra) Words(IEnumerable<PageText> excel, IEnumerable<PageText> ours)
    {
        var missing = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (NormalisedToken word in excel.SelectMany(static page => page.Tokens))
        {
            missing[word.Text] = missing.GetValueOrDefault(word.Text) + 1;
        }

        var extra = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (NormalisedToken word in ours.SelectMany(static page => page.Tokens))
        {
            if (missing.GetValueOrDefault(word.Text) is > 0 and int count)
            {
                missing[word.Text] = count - 1;
            }
            else
            {
                extra[word.Text] = extra.GetValueOrDefault(word.Text) + 1;
            }
        }

        // The two documents set the gaps between letters differently: "Not Found" here is "NotFound" there.
        WordMatching.Reconcile(missing, extra);
        return (missing.Values.Sum(), extra.Values.Sum());
    }

    private static WorkbookResult Result(
        Workbook workbook,
        ExcelRecord record,
        string? refused,
        Conversion conversion,
        IReadOnlyList<PageTexts> pages,
        (IReadOnlyList<PageText> Excel, IReadOnlyList<PageText> Ours, Difference? First) found)
    {
        (int missing, int extra) = Words(found.Excel, found.Ours);
        return new WorkbookResult(
            workbook.Id,
            workbook.Group,
            workbook.Title,
            workbook.Census.Cells,
            workbook.Census.Formulas,
            refused,
            conversion.ExitCode,
            conversion.Version,
            record.Excel,
            missing,
            extra,
            [.. pages.Select(static page => page.Result)],
            found.First);
    }

    private static IReadOnlyList<PageText> Text(byte[] pdf, CancellationToken ct)
    {
        DocumentText text = TextLayer.Extract(pdf, ct);
        return text.Unreadable is null
            ? [.. text.Pages.Select(Upright)]
            : throw new InvalidOperationException("The words of a PDF could not be read: " + text.Unreadable);
    }

    /// <summary>A page without its turned text, which is in no count of words, on both sides alike.</summary>
    /// <remarks>
    /// A heading turned by 90 degrees is a heading for whoever looks at the page and nothing for whoever counts
    /// words: the reader gives Excel's one letter at a time, and our program draws it as outlines, so that our
    /// PDF holds no text there at all. Counted, each of its letters would be a missing word on a page where
    /// every word stands in its place. Whether it is drawn right is seen by the likeness.
    /// </remarks>
    internal static PageText Upright(PageText page)
    {
        ArgumentNullException.ThrowIfNull(page);

        return page with { Tokens = [.. page.Tokens.Where(static word => !word.Turned)] };
    }

    private static int Resolution((double WidthPt, double HeightPt) size)
    {
        double pixels = RasterConstants.PagePixels(size.WidthPt, size.HeightPt);
        return pixels <= MostPixels
            ? RasterConstants.Dpi
            : Math.Max((int)(RasterConstants.Dpi * Math.Sqrt(MostPixels / pixels)), 1);
    }

    private static void Pictures(
        string folder,
        PageTexts[] pages,
        byte[] excel,
        IReadOnlyList<(double WidthPt, double HeightPt)> excelSizes,
        byte[] ours,
        IReadOnlyList<(double WidthPt, double HeightPt)> ourSizes)
    {
        foreach (string old in Directory.EnumerateFiles(folder, "*.webp"))
        {
            File.Delete(old);
        }

        IReadOnlyList<int> shown = Shown([.. pages.Select(static page => page.Result)]);
        Save(folder, "excel", excel, excelSizes, [.. shown.Select(at => (at, pages[at].Result.Excel))]);
        Save(folder, "ours", ours, ourSizes, [.. shown.Select(at => (at, pages[at].Result.Ours))]);
    }

    /// <summary>The pages that get a picture, in their order: all of a short document.</summary>
    internal static IReadOnlyList<int> Shown(IReadOnlyList<PageResult> pages) =>
        pages.Count <= MostPictures
            ? [.. Enumerable.Range(0, pages.Count)]
            :
            [
                .. Enumerable.Range(0, FirstPictures)
                    .Concat(Enumerable.Range(FirstPictures, pages.Count - FirstPictures)
                        .OrderBy(at => pages[at].Likeness)
                        .ThenBy(static at => at)
                        .Take(MostPictures - FirstPictures))
                    .Order(),
            ];

    internal static string Picture(string folder, int page, string side) =>
        Path.Combine(folder, (page + 1).ToString("0000", CultureInfo.InvariantCulture) + "-" + side + ".webp");

    private static void Save(
        string folder,
        string side,
        byte[] pdf,
        IReadOnlyList<(double WidthPt, double HeightPt)> sizes,
        IReadOnlyList<(int At, int? Page)> pages)
    {
        foreach (IGrouping<int, (int At, int? Page)> group in pages
            .Where(static page => page.Page is not null)
            .OrderBy(static page => page.Page) // a sheet that only we print stands last in the list, not in the document
            .GroupBy(page => Resolution(sizes[page.Page!.Value - 1])))
        {
            foreach (((int at, _), SKBitmap bitmap) in group.Zip(
                PdfRaster.Bitmaps(pdf, group.Select(static page => page.Page!.Value - 1), group.Key)))
            {
                using (bitmap)
                using (SKData data = bitmap.Encode(SKEncodedImageFormat.Webp, 80))
                using (FileStream file = File.Create(Picture(folder, at, side)))
                {
                    data.SaveTo(file);
                }
            }
        }
    }
}

/// <summary>What our program made of a workbook.</summary>
/// <param name="ExitCode">Its exit code.</param>
/// <param name="HasDocument">Whether it wrote a document: up to exit code 2, if there was something to print.</param>
/// <param name="Version">Its version.</param>
/// <param name="Sheets">The sheets it printed.</param>
internal sealed record Conversion(int ExitCode, bool HasDocument, string Version, IReadOnlyList<SheetPages> Sheets)
{
    /// <summary>The exit code of a program that had to be ended.</summary>
    internal const int NotFinished = -1;

    internal string Ending => ExitCode == NotFinished
        ? "did not finish within seven minutes"
        : "ended with exit code " + ExitCode.ToString(CultureInfo.InvariantCulture) + " and wrote no document";
}

/// <summary>The program under test, run as a person runs it, under what Excel printed under.</summary>
internal static class Engine
{
    /// <summary>Beyond the program's own limit of five minutes.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(7);

    internal static string Pdf(string folder) => Path.Combine(folder, "ours.pdf");

    internal static async Task<Conversion> Convert(
        Workbook workbook,
        ExcelRecord excel,
        string folder,
        CancellationToken ct)
    {
        string report = Path.Combine(folder, "report.json");
        File.Delete(Pdf(folder));
        File.Delete(report);

        string binary = RendlioSheetsCli.Binary();
        var start = new ProcessStartInfo
        {
            FileName = binary.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? "dotnet" : binary,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        if (start.FileName != binary)
        {
            start.ArgumentList.Add(binary);
        }

        string[] arguments =
        [
            // Not --deterministic: with it a header prints 1 January 2000 for the day, whatever day is given.
            .. RendlioSheetsCli.Verb, workbook.Path, "--output", Pdf(folder), "--report", report, "--quiet",
            "--reference-date", excel.Day, "--regional-profile", excel.Region,
        ];
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        // Whatever this terminal sets for the program must not reach the measurement.
        foreach (string name in start.Environment.Keys
            .Where(static key => key.StartsWith("RENDLIO_", StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            start.Environment.Remove(name);
        }

        using Process process = Process.Start(start)
            ?? throw new InvalidOperationException("Could not start " + start.FileName);
        process.StandardInput.Close();
        Task<string> output = process.StandardOutput.ReadToEndAsync(ct);
        Task<string> errors = process.StandardError.ReadToEndAsync(ct);

        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(Patience);
        try
        {
            await process.WaitForExitAsync(patience.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            RendlioSheetsCliAdapter.Terminate(process);
            ct.ThrowIfCancellationRequested();
            return new Conversion(Conversion.NotFinished, false, string.Empty, []);
        }

        await Task.WhenAll(output, errors).ConfigureAwait(false);
        (string version, IReadOnlyList<SheetPages> sheets) = Read(report);
        return new Conversion(process.ExitCode, process.ExitCode is >= 0 and <= 2 && File.Exists(Pdf(folder)), version, sheets);
    }

    private static (string Version, IReadOnlyList<SheetPages> Sheets) Read(string report)
    {
        if (!File.Exists(report))
        {
            return (string.Empty, []);
        }

        string text = File.ReadAllText(report);
        using var document = JsonDocument.Parse(text);
        string version = document.RootElement.GetProperty("engine").GetProperty("version").GetString() ?? string.Empty;
        IReadOnlyList<ReportedSheet> sheets = CompatReportFacts.Read(text)?.Sheets ?? [];
        return (version, [.. sheets.Select(static sheet => new SheetPages(sheet.Name, sheet.Printed, sheet.Pages ?? 0))]);
    }
}
