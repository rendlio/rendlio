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
        real-workbooks plan    --store <dir> --out <dir> [--only <id>,...]
        real-workbooks measure --store <dir> --out <dir> [--only <id>,...] [--parallel <n>]
                                [--against <dir of an earlier run>] [--publish [--fewer]] [--no-worse | --floor]
        """;

    /// <summary>A workbook that takes longer is not measured, and said to be so.</summary>
    private static readonly TimeSpan PerWorkbook = TimeSpan.FromMinutes(40);

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int at = 1; at < args.Length; at++)
        {
            bool isSwitch = args[at] is "--publish" or "--fewer" or "--no-worse" or "--floor";
            if (!isSwitch && (at + 1 >= args.Length || args[at] is not ("--store" or "--out" or "--only" or "--parallel" or "--id" or "--against")))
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
        try
        {
            switch (args[0])
            {
                case "plan":
                    return Plan(store, options);
                case "one":
                    return await One(store, options["--id"]).ConfigureAwait(false);
                case "measure":
                    return await Measure(store, options).ConfigureAwait(false);
                default:
                    Console.Error.WriteLine(Usage);
                    return 2;
            }
        }
        catch (StoreException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 2;
        }
    }

    private static int Plan(Store store, Dictionary<string, string> options)
    {
        IReadOnlyList<Workbook> workbooks = Workbooks.Collect(store);
        string[]? only = Only(workbooks, options);
        ExcelPlan plan = Workbooks.Plan(
            store, workbooks.Where(workbook => only is null || only.Contains(workbook.Id, StringComparer.Ordinal)));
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
        Workbook workbook = Store.Read<Workbook>(WorkbookFile(store, id))
            ?? throw new StoreException("This is a part of a run and not called by hand: use measure.");
        WorkbookResult result = await Comparison.Run(store, workbook).ConfigureAwait(false);
        Store.Write(ResultFile(store, id), result);
        return 0;
    }

    private static async Task<int> Measure(Store store, Dictionary<string, string> options)
    {
        // Asked before anything is measured, which takes minutes, and not at the end: main may move while this runs.
        var main = MainState.Of(HarnessRepoPaths.Root);
        if (options.ContainsKey("--publish"))
        {
            string? refusal = main.Refusal
                ?? (RendlioSheetsCli.HasFormulaLibrary() ? RendlioSheetsCli.TablesAreWithoutTheLibrary : null);
            if (refusal is not null)
            {
                throw new StoreException("Not published: " + refusal);
            }

            if (main.Note is not null)
            {
                Console.Error.WriteLine(main.Note);
            }
        }

        // Read now as well: this run may write over the earlier one.
        PublishedTable? before = Before(options.GetValueOrDefault("--against"));
        IReadOnlyList<Workbook> workbooks = Workbooks.Collect(store);
        string[]? only = Only(workbooks, options);
        string[] waiting =
        [
            .. workbooks.Where(workbook => (only is null || only.Contains(workbook.Id, StringComparer.Ordinal))
                    && Workbooks.Record(store, workbook) is null)
                .Select(static workbook => workbook.Id),
        ];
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
                string? problem = await Child(store, workbook, ct).ConfigureAwait(false);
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
        }

        // One that has no PDF or fails takes the total away if the first number is made of it, and nothing else. A hard
        // one leaves that number whole; the run is no success all the same, and nothing is published.
        string[] missing = [.. waiting, .. failed];
        bool complete = HasWhatIsAskedFor(workbooks, only, missing);
        bool whole = only is null && HasTheFirstNumber(workbooks, missing);
        bool said = Report(
            store,
            [.. chosen.Where(workbook => !missing.Contains(workbook.Id, StringComparer.Ordinal))],
            [.. workbooks.Where(workbook => Workbook.IsPublic(workbook.Group) && missing.Contains(workbook.Id, StringComparer.Ordinal))],
            whole,
            main.Number,
            before,
            options);
        return said && complete ? 0 : 1;
    }

    /// <summary>Whether every workbook that was asked for is measured.</summary>
    /// <param name="workbooks">All of them.</param>
    /// <param name="only">The ones that were named, or null for the two numbers: then those everybody may have.</param>
    /// <param name="missing">What was not measured.</param>
    /// <returns>False when one of them is missing. One that is merely counted keeps the numbers from nobody.</returns>
    internal static bool HasWhatIsAskedFor(
        IReadOnlyList<Workbook> workbooks,
        IReadOnlyList<string>? only,
        IReadOnlyList<string> missing)
    {
        ArgumentNullException.ThrowIfNull(workbooks);

        return !workbooks
            .Where(workbook => only is null ? Workbook.IsPublic(workbook.Group) : only.Contains(workbook.Id, StringComparer.Ordinal))
            .Any(workbook => missing.Contains(workbook.Id, StringComparer.Ordinal));
    }

    /// <summary>Whether every workbook the first number is made of is measured.</summary>
    /// <param name="workbooks">All of them.</param>
    /// <param name="missing">What was not measured.</param>
    /// <returns>False when one of them is missing. A hard one is in the other number.</returns>
    internal static bool HasTheFirstNumber(IReadOnlyList<Workbook> workbooks, IReadOnlyList<string> missing)
    {
        ArgumentNullException.ThrowIfNull(workbooks);

        return !workbooks.Any(workbook => Workbook.MakesTheNumber(workbook.Group) && missing.Contains(workbook.Id, StringComparer.Ordinal));
    }

    /// <summary>What is said as "before": an earlier run when one is named, else the published table.</summary>
    private static PublishedTable? Before(string? earlier) =>
        earlier is null
            ? Store.Read<PublishedTable>(Path.Combine(Store.Benchmarks, Table.JsonFile))
            : Store.Read<PublishedTable>(Path.Combine(earlier, Table.JsonFile))
                ?? throw new StoreException("There is no " + Table.JsonFile + " in " + earlier + ". Every run leaves one in its --out.");

    private static string[]? Only(IReadOnlyList<Workbook> workbooks, Dictionary<string, string> options)
    {
        string[]? only = options.GetValueOrDefault("--only")?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        string[] unknown = only is null ? [] : [.. only.Except(workbooks.Select(static workbook => workbook.Id), StringComparer.Ordinal)];
        return unknown.Length == 0 ? only : throw new StoreException("No such workbook: " + string.Join(", ", unknown));
    }

    private static async Task<string?> Child(Store store, Workbook workbook, CancellationToken ct)
    {
        string id = workbook.Id;
        Store.Write(WorkbookFile(store, id), workbook);
        File.Delete(ResultFile(store, id));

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
        return child.ExitCode == 0 ? null : Workbook.IsPublic(workbook.Group) ? text.Trim() : "it failed";
    }

    /// <summary>Writes the page to look at and says what moved.</summary>
    /// <returns>
    /// Whether everything that was asked for was done: the publishing, too, and that nothing is worse than before.
    /// </returns>
    private static bool Report(
        Store store,
        IReadOnlyList<Workbook> measured,
        IReadOnlyList<Workbook> missing,
        bool whole,
        string? state,
        PublishedTable? before,
        Dictionary<string, string> options)
    {
        List<WorkbookResult> results =
            [.. measured.Select(workbook => Store.Read<WorkbookResult>(ResultFile(store, workbook.Id))!)];
        Dictionary<string, Seen> seen = new(
            (Store.Read<Dictionary<string, Seen>>(Store.PublicReasons) ?? [])
                .Concat(Store.Read<Dictionary<string, Seen>>(store.PrivateReasons) ?? []),
            StringComparer.Ordinal);
        string day = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        PublishedTable table = Table.Of(results, seen, day, state);
        string than = options.ContainsKey("--against") ? Movement.Earlier : Movement.Published;
        Store.Write(Path.Combine(store.Output, Table.JsonFile), table);
        Store.WriteText(store.LookPage, LookPage.Html(store, results, seen, day, whole));
        PublishedTable? all = before;
        (before, IReadOnlyList<string> elsewhere) = options.ContainsKey("--only") ? (before, []) : PartOfTable.Of(store.Root, before, table);

        IReadOnlyList<string> moved = Movement.Of(before, table, whole, than);
        bool noWorse = options.ContainsKey("--no-worse");
        bool floor = !noWorse && options.ContainsKey("--floor");
        bool everything = !options.ContainsKey("--only");
        moved = elsewhere.Count == 0 ? moved : [.. moved, LeftOut.Said(elsewhere)];
        string[] unanswered =
        [
            .. missing.Select(static workbook => workbook.Id + ": not measured"),
            .. (string[])((noWorse || floor) && before is null ? ["there is no published table to be measured by"] : []),
        ];
        IReadOnlyList<string> worse = [.. Movement.Worse(before, table, everything), .. unanswered];
        IReadOnlyList<string> lost = floor ? [.. Movement.Lost(before, table, results, everything), .. unanswered] : [];
        Store.WriteText(store.Summary, Movement.Markdown(moved, worse, than, floor ? lost : null));
        Console.WriteLine();
        foreach (string line in moved.Concat(floor ? Movement.SaidOnMain(worse, lost, than) : Movement.Said(worse, than)))
        {
            Console.WriteLine(line);
        }

        string[] again =
        [
            .. results.Where(result => result.First is not null
                    && seen.TryGetValue(result.Id, out Seen? noted) && noted.IsOutOfDate(result))
                .Select(static result => result.Id),
        ];
        if (again.Length > 0)
        {
            Console.WriteLine("Moved since somebody looked at them, so look again: " + string.Join(", ", again));
        }

        Console.WriteLine("The page to look at: " + store.LookPage);
        if (!options.ContainsKey("--publish"))
        {
            return noWorse ? worse.Count == 0 : lost.Count == 0;
        }

        IReadOnlyList<string> gone = Movement.Gone(all, table);
        bool isAll = whole && missing.Count == 0;
        if (!isAll || (gone.Count > 0 && !options.ContainsKey("--fewer")))
        {
            Console.Error.WriteLine("Not published: " + (isAll
                ? "the table that is there has more than was measured now (" + string.Join(", ", gone) + "). If they are meant to be gone: --fewer."
                : "not every workbook was measured."));
            return false;
        }

        Store.Write(Path.Combine(Store.Benchmarks, Table.JsonFile), table);
        Store.WriteText(Path.Combine(Store.Benchmarks, "real-files.md"), Table.Markdown(table, results));
        Console.WriteLine("Written: data/benchmarks/real-files.md and real-files.json");
        return true;
    }

    private static string ResultFile(Store store, string id) => Path.Combine(store.OurFolder(id), "result.json");

    private static string WorkbookFile(Store store, string id) => Path.Combine(store.OurFolder(id), "workbook.json");
}
