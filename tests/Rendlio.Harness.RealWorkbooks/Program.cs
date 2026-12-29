using System.Diagnostics;
using System.Globalization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.RealWorkbooks;

/// <summary>
/// <c>real-workbooks plan|measure</c>; <c>tools/real-workbooks/run.ps1</c> is how it is called, and its README
/// says what comes out.
/// </summary>
internal static class Program
{
    private const string Usage = """
        real-workbooks plan    --store <dir> --out <dir>
        real-workbooks measure --store <dir> --out <dir> [--only <id>,...] [--parallel <n>] [--publish]
        """;

    /// <summary>A workbook that takes longer is not measured, and said to be so.</summary>
    private static readonly TimeSpan PerWorkbook = TimeSpan.FromMinutes(40);

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int at = 1; at < args.Length; at++)
        {
            bool isSwitch = args[at] == "--publish";
            if (!isSwitch && (at + 1 >= args.Length || args[at] is not ("--store" or "--out" or "--only" or "--parallel" or "--id")))
            {
                Console.Error.WriteLine(Usage);
                return 2;
            }

            options[args[at]] = isSwitch ? string.Empty : args[++at];
        }

        if (args.Length == 0
            || !options.TryGetValue("--store", out string? root)
            || !options.TryGetValue("--out", out string? output))
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        var store = new Store(Path.GetFullPath(root), Path.GetFullPath(output));
        switch (args[0])
        {
            case "plan":
                return Plan(store);
            case "one":
                return await One(store, options["--id"]).ConfigureAwait(false);
            case "measure":
                return await Measure(store, options).ConfigureAwait(false);
            default:
                Console.Error.WriteLine(Usage);
                return 2;
        }
    }

    private static int Plan(Store store)
    {
        IReadOnlyList<Workbook> workbooks = Workbooks.Collect(store);
        ExcelPlan plan = Workbooks.Plan(store, workbooks);
        Store.Write(store.Plan, plan);
        foreach (IGrouping<Group, Workbook> group in workbooks.GroupBy(static workbook => workbook.Group))
        {
            Console.WriteLine(Table.Name(group.Key) + ": " + group.Count());
        }

        Console.WriteLine("Without a PDF of Excel's: " + plan.Workbooks.Count);
        return 0;
    }

    // A process for each workbook: pdfium and the text reader each take one document at a time, and one
    // workbook that does not end must not take the others with it.
    private static async Task<int> One(Store store, string id)
    {
        Workbook workbook = Workbooks.Collect(store).Single(workbook => workbook.Id == id);
        WorkbookResult result = await Comparison.Run(store, workbook).ConfigureAwait(false);
        Store.Write(ResultFile(store, id), result);
        return 0;
    }

    private static async Task<int> Measure(Store store, Dictionary<string, string> options)
    {
        IReadOnlyList<Workbook> workbooks = Workbooks.Collect(store);
        string[]? only = options.GetValueOrDefault("--only")?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (only is not null)
        {
            string[] unknown = [.. only.Except(workbooks.Select(static workbook => workbook.Id), StringComparer.Ordinal)];
            if (unknown.Length > 0)
            {
                Console.Error.WriteLine("No such workbook: " + string.Join(", ", unknown));
                return 2;
            }
        }

        string[] waiting = [.. workbooks.Where(workbook => Workbooks.Record(store, workbook) is null).Select(static workbook => workbook.Id)];
        if (waiting.Length > 0)
        {
            Console.Error.WriteLine("No PDF of Excel's yet, so not in the table: " + string.Join(", ", waiting));
        }

        List<Workbook> chosen =
        [
            .. workbooks.Where(workbook => !waiting.Contains(workbook.Id, StringComparer.Ordinal)
                && (only is null || only.Contains(workbook.Id, StringComparer.Ordinal))),
        ];
        int parallel = int.Parse(options.GetValueOrDefault("--parallel") ?? "3", CultureInfo.InvariantCulture);
        List<string> failed = [];
        await Parallel.ForEachAsync(
            // The long ones first, so that none of them starts when everything else is done.
            chosen.OrderByDescending(static workbook => workbook.Census.Cells),
            new ParallelOptions { MaxDegreeOfParallelism = parallel },
            async (workbook, ct) =>
            {
                var watch = Stopwatch.StartNew();
                string? problem = await Child(store, workbook.Id, Workbook.IsPublic(workbook.Group), ct).ConfigureAwait(false);
                WorkbookResult? result = problem is null ? Store.Read<WorkbookResult>(ResultFile(store, workbook.Id)) : null;
                lock (failed)
                {
                    if (result is null)
                    {
                        failed.Add(workbook.Id);
                    }

                    Console.WriteLine(string.Create(
                        CultureInfo.InvariantCulture,
                        $"{watch.Elapsed.TotalSeconds,6:0} s  {workbook.Id,-28} {(result is null ? "not measured: " + problem : result.Refused is null ? Table.Number(result.Likeness) : "not in Excel")}"));
                }
            }).ConfigureAwait(false);

        if (failed.Count > 0)
        {
            Console.Error.WriteLine("Not measured: " + string.Join(", ", failed.Order(StringComparer.Ordinal)));
            return 1;
        }

        Report(store, chosen, only is null, options.ContainsKey("--publish"));
        return waiting.Length > 0 ? 1 : 0;
    }

    private static async Task<string?> Child(Store store, string id, bool isPublic, CancellationToken ct)
    {
        string result = ResultFile(store, id);
        Directory.CreateDirectory(store.OurFolder(id));
        File.Delete(result);

        // `dotnet real-workbooks.dll` runs in dotnet's own process, and that has to be told what to run.
        bool byHost = Path.GetFileNameWithoutExtension(Environment.ProcessPath!).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
        string[] arguments = ["one", "--store", store.Root, "--out", store.Output, "--id", id];
        var start = new ProcessStartInfo(
            Environment.ProcessPath!,
            byHost ? [typeof(Program).Assembly.Location, .. arguments] : arguments)
        {
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using Process child = Process.Start(start) ?? throw new InvalidOperationException("Could not start a second process.");
        Task<string> errors = child.StandardError.ReadToEndAsync(ct);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(PerWorkbook);
        try
        {
            await child.WaitForExitAsync(patience.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            RendlioSheetsCliAdapter.Terminate(child);
            ct.ThrowIfCancellationRequested();
            return "it took longer than " + PerWorkbook.TotalMinutes.ToString("0", CultureInfo.InvariantCulture) + " minutes";
        }

        string text = await errors.ConfigureAwait(false);
        return child.ExitCode == 0 ? null : isPublic ? text.Trim() : "it failed";
    }

    private static void Report(Store store, IReadOnlyList<Workbook> measured, bool whole, bool publish)
    {
        List<WorkbookResult> results =
            [.. measured.Select(workbook => Store.Read<WorkbookResult>(ResultFile(store, workbook.Id))!)];
        Dictionary<string, Seen> seen = new(
            (Store.Read<Dictionary<string, Seen>>(Store.PublicReasons) ?? [])
                .Concat(Store.Read<Dictionary<string, Seen>>(store.PrivateReasons) ?? []),
            StringComparer.Ordinal);
        string day = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        PublishedTable table = Table.Of(results, seen, day);
        PublishedTable? before = Store.Read<PublishedTable>(Path.Combine(Store.Benchmarks, "real-files.json"));
        Store.WriteText(store.LookPage, LookPage.Html(store, results, seen, day));

        Console.WriteLine();
        foreach (string line in Changes(before, table, whole))
        {
            Console.WriteLine(line);
        }

        string[] again =
        [
            .. results.Where(result => seen.TryGetValue(result.Id, out Seen? noted) && Table.NeedsAnotherLook(result, noted))
                .Select(static result => result.Id),
        ];
        if (again.Length > 0)
        {
            Console.WriteLine("Moved since somebody looked at them: " + string.Join(", ", again));
        }

        Console.WriteLine("The page to look at: " + store.LookPage);
        if (publish && whole)
        {
            Store.Write(Path.Combine(Store.Benchmarks, "real-files.json"), table);
            Store.WriteText(Path.Combine(Store.Benchmarks, "real-files.md"), Table.Markdown(table, results));
            Console.WriteLine("Written: data/benchmarks/real-files.md and real-files.json");
        }
        else if (publish)
        {
            Console.WriteLine("Not published: only a part was measured.");
        }
    }

    /// <summary>The number before and after, and the workbooks that moved it.</summary>
    /// <param name="before">The published table, or null when there is none yet.</param>
    /// <param name="now">What was measured.</param>
    /// <param name="whole">Whether that is everything. A part has no total to compare.</param>
    internal static IEnumerable<string> Changes(PublishedTable? before, PublishedTable now, bool whole)
    {
        ArgumentNullException.ThrowIfNull(now);

        if (whole)
        {
            yield return "Likeness " + Before(before?.Together.Likeness) + Table.Number(now.Together.Likeness)
                + " over " + now.Together.Workbooks + " workbooks";
            yield return "Every page alike " + Before(before?.Together.Alike) + now.Together.Alike
                + ", as many pages as Excel " + Before(before?.Together.SamePages) + now.Together.SamePages
                + ", every number and word there " + Before(before?.Together.AllWords) + now.Together.AllWords;
            foreach ((Group group, GroupResult result) in now.Groups.Where(static group => group.Value.Workbooks > 0))
            {
                GroupResult? then = before?.Groups.GetValueOrDefault(group);
                yield return "  " + Table.Name(group) + ": " + Before(then?.Likeness) + Table.Number(result.Likeness)
                    + " over " + result.Workbooks;
            }
        }

        if (before is null)
        {
            yield break;
        }

        var old = before.Workbooks.ToDictionary(static workbook => workbook.Id, StringComparer.Ordinal);
        List<(string Id, double Was, double Is)> moved = [];
        foreach (PublishedWorkbook workbook in now.Workbooks)
        {
            if (old.GetValueOrDefault(workbook.Id)?.Likeness is { } was && workbook.Likeness is { } became && was != became)
            {
                moved.Add((workbook.Id, was, became));
            }
        }

        foreach ((string id, double was, double became) in moved
            .OrderBy(static one => one.Is - one.Was).ThenBy(static one => one.Id, StringComparer.Ordinal))
        {
            yield return "  " + (became > was ? "better" : "worse ") + "  " + id + "  " + Table.Number(was) + " -> " + Table.Number(became);
        }

        if (moved.Count == 0)
        {
            yield return "No workbook differs from the published table.";
        }
    }

    private static string Before(double? value) => value is null ? string.Empty : Table.Number(value) + " -> ";

    private static string Before(int? value) =>
        value is null ? string.Empty : value.Value.ToString(CultureInfo.InvariantCulture) + " -> ";

    private static string ResultFile(Store store, string id) => Path.Combine(store.OurFolder(id), "result.json");
}
