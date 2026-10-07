using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Rendlio.Ooxml;

namespace Rendlio.Tools.ZooSweep;

/// <summary>
/// Renders the committed half of the triage report: everything the detailed map holds, minus
/// every way a third-party dataset could put a filename, a path or a crawled URL into the repo.
/// </summary>
/// <remarks>
/// <para>Three rules govern what may appear here, and each is enforced by construction rather
/// than by review. A file is named only by the first 16 hex of its SHA-256. A path never appears
/// at all — not the dataset root, not the output directory. The host is described by OS, runtime
/// and core count, never by machine or user name.</para>
/// <para>The one section that is not reproducible is the timing table, and it says so: it is a
/// measurement of a host, which is why the host is printed beside it. Every other number is a
/// function of the population's bytes.</para>
/// </remarks>
internal static class AggregateReport
{
    /// <summary>How many rows the timing and signature tables print before they truncate.</summary>
    private const int TopRows = 15;

    /// <summary>
    /// Which configuration produced the timings. A Debug engine is several times slower than a
    /// Release one, so two aggregates whose timing tables are to be compared have to agree here
    /// — and a reader who does not know which was used cannot judge either.
    /// </summary>
    private const string Configuration =
#if DEBUG
        "Debug";
#else
        "Release";
#endif

    /// <summary>Builds the Markdown.</summary>
    /// <param name="options">The run's parameters.</param>
    /// <param name="result">What the sweep produced.</param>
    /// <returns>The whole document, LF-terminated.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    internal static string Render(SweepOptions options, SweepResult result)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(result);

        var text = new StringBuilder();
        Provenance(text, options, result);
        Intake(text, result);
        Outcomes(text, result);
        Codes(text, result);
        Defects(text, result);
        Flappers(text, result);
        Timings(text, result);
        Open9(text, result);
        return text.ToString();
    }

    private static void Provenance(StringBuilder text, SweepOptions options, SweepResult result)
    {
        ResourceLimits limits = options.Limits;
        IReadOnlyList<SweptFile> parsed = result.Files;

        text.Append("# zoo-sweep aggregate — ").Append(options.Dataset).Append("\n\n");
        text.Append(
            "Produced by `tools/zoo-sweep`. This file is the committed half of the report; the\n"
            + "per-file outcome map stays on the machine that ran the sweep, because dataset\n"
            + "filenames can embed URLs and personal names. A file is identified here by the first\n"
            + "16 hex of its SHA-256 and by nothing else.\n\n");

        text.Append("## 1. Provenance\n\n");
        text.Append("| | |\n| --- | --- |\n");
        Row(text, "Dataset", "`" + options.Dataset + "`");
        Row(text, "Files enumerated", Count(result.Enumerated));
        Row(text, "Files considered (`--limit`)", Count(result.Considered));
        Row(text, "Files parsed", Count(parsed.Count));
        Row(text, "Skipped as already recorded (`--resume`)", Count(result.Skipped));
        Row(text, "Population hash", "`" + DatasetCensus.PopulationHash(parsed) + "`");
        Row(text, "Per-file deadline (W8109)", Seconds(options.PerFileTimeout));
        Row(text, "Outer watchdog", Seconds(options.Watchdog));
        Row(text, "Other FS-12 §5 limits", "defaults — file size " + Count(limits.MaxFileSizeBytes)
            + " B, zip entries " + Count(limits.MaxZipEntries)
            + ", uncompressed total " + Count(limits.MaxUncompressedTotal) + " B"
            + ", used-range cells " + Count(limits.MaxUsedRangeCells));
        Row(text, "Host", Host());
        Row(text, "Build", Configuration);
        text.Append('\n');

        text.Append(
            "The deadline is the one value moved off its FS-12 §5 default (300 s): at population\n"
            + "scale a 300 s budget per file is not a sweep anyone runs. Every other limit is the\n"
            + "shipped default, so a `limit-trip` row below is a real default being reached and not\n"
            + "a tuning artefact.\n\n");

        if (result.Aborted is string aborted)
        {
            text.Append("> **This run did not complete.** ").Append(aborted).Append(".\n>\n")
                .Append("> The numbers below describe the files it did reach, and nothing else.\n\n");
        }
    }

    private static void Intake(StringBuilder text, SweepResult result)
    {
        text.Append("## 2. Intake census\n\n");
        text.Append(
            "Every enumerated file, and what the census decided it was. Only the two in-scope rows\n"
            + "reach the parse battery; the rest are listed so the population is never narrowed\n"
            + "quietly.\n\n");

        text.Append("| Class | Files | Meaning |\n| --- | ---: | --- |\n");
        foreach (FileClass value in DatasetCensus.AllClasses())
        {
            int count = result.Census.TryGetValue(value, out int found) ? found : 0;
            text.Append("| `").Append(value).Append("` | ").Append(Count(count)).Append(" | ")
                .Append(DatasetCensus.Describe(value)).Append(" |\n");
        }

        text.Append('\n');
        text.Append("Extensions seen across the whole enumeration:\n\n");
        text.Append("| Extension | Files |\n| --- | ---: |\n");
        foreach (KeyValuePair<string, int> pair in result.Extensions)
        {
            text.Append("| `").Append(pair.Key).Append("` | ").Append(Count(pair.Value)).Append(" |\n");
        }

        text.Append('\n');
    }

    private static void Outcomes(StringBuilder text, SweepResult result)
    {
        IReadOnlyList<SweptFile> confirmed = Confirmed(result);

        text.Append("## 3. Outcome histogram\n\n");
        text.Append(
            "Deterministic outcomes only: every non-`ParseOk` file was run a second time, and the\n"
            + "files whose two runs disagreed are in §6 rather than here.\n\n");

        text.Append("| Outcome | Files | Share | Contract |\n| --- | ---: | ---: | --- |\n");
        foreach (OutcomeKind kind in Enum.GetValues<OutcomeKind>())
        {
            int count = confirmed.Count(file => file.Confirmed.Kind == kind);
            text.Append("| `").Append(kind).Append("` | ").Append(Count(count)).Append(" | ")
                .Append(Share(count, confirmed.Count)).Append(" | ").Append(Contract(kind)).Append(" |\n");
        }

        text.Append("| **total** | ").Append(Count(confirmed.Count)).Append(" | | |\n\n");
    }

    private static void Codes(StringBuilder text, SweepResult result)
    {
        IReadOnlyList<SweptFile> confirmed = Confirmed(result);

        text.Append("## 4. Warning codes\n\n");
        text.Append("### 4.1 Terminal codes — the code that ended the run\n\n");

        var terminal = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (SweptFile file in confirmed)
        {
            if (file.Confirmed.Code is string code)
            {
                terminal[code] = terminal.TryGetValue(code, out int count) ? count + 1 : 1;
            }
        }

        CodeTable(text, terminal, "No file ended on a terminal code.");

        text.Append("### 4.2 Non-terminal codes — reported, and the conversion continued\n\n");
        text.Append(
            "Counted once per file that raised the code at least once, not once per occurrence: a\n"
            + "single workbook can raise one code thousands of times and would otherwise be the\n"
            + "whole distribution.\n\n");

        var nonTerminal = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (SweptFile file in confirmed)
        {
            foreach (string code in file.Confirmed.WarningCodes.Keys)
            {
                nonTerminal[code] = nonTerminal.TryGetValue(code, out int count) ? count + 1 : 1;
            }
        }

        CodeTable(text, nonTerminal, "No file raised a non-terminal warning.");
    }

    private static void Defects(StringBuilder text, SweepResult result)
    {
        IReadOnlyList<SweptFile> defects = [.. Confirmed(result).Where(static file => file.Confirmed.IsDefect)];

        text.Append("## 5. Crash and hang signatures\n\n");
        text.Append(
            "FS-12 §1.4's contract is refuse-gracefully-never-crash, so every row here is a defect\n"
            + "and needs a filed work item with a synthetic repro fixture clean-roomed from the\n"
            + "bytes. Signatures are the exception type plus up to three `Rendlio.*` frames by\n"
            + "declaring type and method — no line numbers, no paths, no filenames.\n\n");

        if (defects.Count == 0)
        {
            text.Append("**None.** No file crashed the guarded parse and none hung it.\n\n");
            return;
        }

        var bySignature = defects
            .GroupBy(static file => file.Confirmed.Signature ?? "(hang — no exception)", StringComparer.Ordinal)
            .OrderByDescending(static group => group.Count())
            .ThenBy(static group => group.Key, StringComparer.Ordinal)
            .ToList();

        text.Append("| Files | Kind | Signature | Example (SHA-256 prefix) |\n| ---: | --- | --- | --- |\n");
        foreach (IGrouping<string, SweptFile> group in bySignature.Take(TopRows))
        {
            SweptFile example = group.OrderBy(static file => file.Sha256, StringComparer.Ordinal).First();
            text.Append("| ").Append(Count(group.Count()))
                .Append(" | `").Append(example.Confirmed.Kind)
                .Append("` | `").Append(group.Key)
                .Append("` | `").Append(example.ShortId).Append("` |\n");
        }

        if (bySignature.Count > TopRows)
        {
            text.Append("\n_").Append(Count(bySignature.Count - TopRows))
                .Append(" further signature(s) not shown; the detailed map holds all of them._\n");
        }

        text.Append('\n');
    }

    private static void Flappers(StringBuilder text, SweepResult result)
    {
        IReadOnlyList<SweptFile> flappers = [.. result.Files.Where(static file => file.IsFlapper)];

        text.Append("## 6. Flappers\n\n");
        text.Append(
            "Files whose two runs disagreed. They are excluded from §3–§5 entirely: a\n"
            + "classification that does not repeat is not a classification.\n\n");

        if (flappers.Count == 0)
        {
            text.Append("**None.** Every non-`ParseOk` file gave the same answer twice.\n\n");
            return;
        }

        text.Append("| File | Run 1 | Run 2 |\n| --- | --- | --- |\n");
        foreach (SweptFile file in flappers.OrderBy(static f => f.Sha256, StringComparer.Ordinal).Take(TopRows))
        {
            text.Append("| `").Append(file.ShortId)
                .Append("` | `").Append(file.First.Key)
                .Append("` | `").Append(file.Second?.Key ?? "-").Append("` |\n");
        }

        if (flappers.Count > TopRows)
        {
            text.Append("\n_").Append(Count(flappers.Count - TopRows)).Append(" further flapper(s) not shown._\n");
        }

        text.Append('\n');
    }

    private static void Timings(StringBuilder text, SweepResult result)
    {
        IReadOnlyList<SweptFile> confirmed = Confirmed(result);

        text.Append("## 7. Slowest files\n\n");
        text.Append(
            "**This is the one section that does not reproduce.** Elapsed time is a property of the\n"
            + "host and build configuration in §1, not of the bytes. It is here because a file that\n"
            + "takes seconds where its neighbours take milliseconds is where the next `Hang` will come\n"
            + "from.\n\n");
        text.Append(
            "**Parse and census are timed apart.** The OPEN-9 census of §8 is a second pass costing\n"
            + "another inflate per worksheet, and it runs only for a file that parsed — so folding it\n"
            + "into the parse would make a census-heavy file read as a slow parse, which is the\n"
            + "opposite of what this table is for. A `Hang` charges the whole watchdog to the parse\n"
            + "column, because a hang gives no way to tell which stage stopped checkpointing.\n\n");

        if (confirmed.Count == 0)
        {
            text.Append("No file was parsed.\n\n");
            return;
        }

        double[] ordered = [.. confirmed.Select(static file => file.Confirmed.ParseMs).Order()];
        text.Append("| Parse time | |\n| --- | ---: |\n");
        Row(text, "Median", Milliseconds(Percentile(ordered, 0.50)));
        Row(text, "p95", Milliseconds(Percentile(ordered, 0.95)));
        Row(text, "p99", Milliseconds(Percentile(ordered, 0.99)));
        Row(text, "Max", Milliseconds(ordered[^1]));
        Row(text, "Total, all files", Milliseconds(ordered.Sum()));
        Row(
            text,
            "Total OPEN-9 census, all files",
            Milliseconds(confirmed.Sum(static file => file.Confirmed.CensusMs)));
        text.Append('\n');

        text.Append("| File | Outcome | Bytes | Parse | Census |\n| --- | --- | ---: | ---: | ---: |\n");
        foreach (SweptFile file in confirmed
            .OrderByDescending(static f => f.Confirmed.ParseMs)
            .ThenBy(static f => f.Sha256, StringComparer.Ordinal)
            .Take(TopRows))
        {
            text.Append("| `").Append(file.ShortId)
                .Append("` | `").Append(file.Confirmed.Kind)
                .Append("` | ").Append(Count(file.SizeBytes))
                .Append(" | ").Append(Milliseconds(file.Confirmed.ParseMs))
                .Append(" | ").Append(Milliseconds(file.Confirmed.CensusMs)).Append(" |\n");
        }

        text.Append('\n');
    }

    private static void Open9(StringBuilder text, SweepResult result)
    {
        IReadOnlyList<SweptFile> scanned =
            [.. Confirmed(result).Where(static file => !file.Confirmed.Order.IsEmpty)];
        OrderCensus total = scanned.Aggregate(OrderCensus.Empty, static (sum, file) => sum + file.Confirmed.Order);

        text.Append("## 8. FS-01 OPEN-9 — row and cell order in the population\n\n");
        text.Append(
            "OPEN-9 decided that out-of-order `row/@r` and `c/@r` are tolerated, normalised by a\n"
            + "stable sort, and warned about with **W1030** — on the strength of an Excel probe plus\n"
            + "FS-13's intake rules, with its own frequency scan recorded as *not run, there is no\n"
            + "corpus*. These are that scan's counters over this population. They are delivered\n"
            + "toward **RE-43** item 3 and do not close it.\n\n");
        text.Append(
            "The census is a second forward pass over exactly the worksheet parts the conversion\n"
            + "read, through the same guarded reader but on its own governor, so it cannot spend\n"
            + "the conversion's limits. It runs only for files that parsed, so a refused file\n"
            + "contributes nothing.\n\n");

        if (result.Skipped > 0)
        {
            // A restored row carries its element counters exactly and its per-sheet flags only
            // as a floor: the map holds one row per file, and the four SheetsWith* quantities are
            // per-sheet sums. Saying so beats quietly publishing a number that is a floor.
            text.Append(
                "> **" + Count(result.Skipped) + " file(s) below were restored from the detailed\n"
                + "> map by `--resume` rather than re-parsed.** Their element counters are exact;\n"
                + "> their contribution to the *Sheets* column is a floor, because one map row is\n"
                + "> one file and that column is a per-sheet sum.\n\n");
        }

        text.Append("| | Files | Sheets |\n| --- | ---: | ---: |\n");
        text.Append("| Scanned | ").Append(Count(scanned.Count)).Append(" | ")
            .Append(Count(total.SheetsScanned)).Append(" |\n");
        text.Append("| With an out-of-order `row/@r` | ")
            .Append(Count(scanned.Count(static f => f.Confirmed.Order.HasOutOfOrderRows))).Append(" | ")
            .Append(Count(total.SheetsWithOutOfOrderRows)).Append(" |\n");
        text.Append("| With an out-of-order `c/@r` in a row | ")
            .Append(Count(scanned.Count(static f => f.Confirmed.Order.HasOutOfOrderCells))).Append(" | ")
            .Append(Count(total.SheetsWithOutOfOrderCells)).Append(" |\n");
        text.Append("| Using an implicit `row/@r` | ")
            .Append(Count(scanned.Count(static f => f.Confirmed.Order.RowsWithoutR > 0))).Append(" | ")
            .Append(Count(total.SheetsWithImplicitRows)).Append(" |\n");
        text.Append("| Using an implicit `c/@r` | ")
            .Append(Count(scanned.Count(static f => f.Confirmed.Order.CellsWithoutR > 0))).Append(" | ")
            .Append(Count(total.SheetsWithImplicitCells)).Append(" |\n\n");

        text.Append(
            "| Element counters | Total | Implicit (`@r` omitted) "
            + "| Out of order (strictly lower) | Duplicate index |\n");
        text.Append("| --- | ---: | ---: | ---: | ---: |\n");
        text.Append("| `row` | ").Append(Count(total.Rows)).Append(" | ").Append(Count(total.RowsWithoutR))
            .Append(" | ").Append(Count(total.RowsOutOfOrder))
            .Append(" | ").Append(Count(total.RowsDuplicate)).Append(" |\n");
        text.Append("| `c` | ").Append(Count(total.Cells)).Append(" | ").Append(Count(total.CellsWithoutR))
            .Append(" | ").Append(Count(total.CellsOutOfOrder))
            .Append(" | ").Append(Count(total.CellsDuplicate)).Append(" |\n\n");

        text.Append(
            "Duplicate is its own column because FS-01 §3 makes out of order \"a `row/@r`\n"
            + "**lower** than a preceding row's\" — equal is not lower (OPEN-23 (d)) — and\n"
            + "folding the two together is the easy way to overstate OPEN-9.\n\n");

        text.Append("References the census declined to place — not an integer, not an A1\n")
            .Append("reference, or outside the `CellRef` grid: **").Append(Count(total.UnusableRefs))
            .Append("**. They are counted and then left out of the ordering comparison, because\n")
            .Append("an index that addresses nothing is not evidence either way — treating one as\n")
            .Append("ordinary is how a fuzzer's `r=\"231999999999940\"` makes the following\n")
            .Append("`r=\"23\"` look out of order.\n\n");

        // The engine's own W1030 answers the same question one code coarser. Printing both is
        // free and the disagreement, if there ever is one, is a defect in whichever is wrong.
        int w1030 = Confirmed(result).Count(static file => file.Confirmed.WarningCodes.ContainsKey("W1030"));
        int censusSaysUnordered = scanned.Count(static file =>
            file.Confirmed.Order.HasOutOfOrderRows || file.Confirmed.Order.HasOutOfOrderCells);
        text.Append("Cross-check: the engine raised **W1030** on ").Append(Count(w1030))
            .Append(" file(s); this census found an out-of-order row or cell in ")
            .Append(Count(censusSaysUnordered))
            .Append(" file(s). The two are measured independently — W1030 comes from\n")
            .Append("`WorksheetReader`, the counters from a separate pass with its own reference\n")
            .Append("parser — so a disagreement is a defect in one of them.\n");
    }

    private static void CodeTable(StringBuilder text, Dictionary<string, int> codes, string empty)
    {
        if (codes.Count == 0)
        {
            text.Append(empty).Append("\n\n");
            return;
        }

        text.Append("| Code | Files |\n| --- | ---: |\n");
        foreach (KeyValuePair<string, int> pair in codes
            .OrderByDescending(static pair => pair.Value)
            .ThenBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            text.Append("| `").Append(pair.Key).Append("` | ").Append(Count(pair.Value)).Append(" |\n");
        }

        text.Append('\n');
    }

    /// <summary>
    /// The files whose classification repeated. A flapper is reported as a flapper and nowhere
    /// else, so every other table in this document is a table of deterministic outcomes.
    /// </summary>
    private static IReadOnlyList<SweptFile> Confirmed(SweepResult result) =>
        [.. result.Files.Where(static file => !file.IsFlapper)];

    private static string Contract(OutcomeKind kind) => kind switch
    {
        OutcomeKind.ParseOk => "conformant — the parse completed",
        OutcomeKind.Refused => "conformant — FS-12 §5 `invalid-input`, exit 3",
        OutcomeKind.LimitTrip => "conformant — FS-12 §5 `resource-limit`, exit 4",
        OutcomeKind.Timeout => "conformant — the governor observed its own deadline (W8109)",
        OutcomeKind.Hang => "**defect** — FS-12 §6 requires a checkpoint the parse did not keep",
        OutcomeKind.Crash => "**defect** — FS-12 §1.4 declares this cannot happen",
        OutcomeKind.Unreadable => "environment — the file could not be opened",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Undeclared outcome kind."),
    };

    /// <summary>
    /// The host, described by what changes a measurement and by nothing that identifies a person
    /// or a machine.
    /// </summary>
    private static string Host() => string.Create(
        CultureInfo.InvariantCulture,
        $"{RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, " +
        $"{Environment.ProcessorCount} logical core(s), {RuntimeInformation.FrameworkDescription}");

    private static double Percentile(double[] ordered, double fraction)
    {
        int index = (int)Math.Ceiling(fraction * ordered.Length) - 1;
        return ordered[Math.Clamp(index, 0, ordered.Length - 1)];
    }

    private static void Row(StringBuilder text, string label, string value) =>
        text.Append("| ").Append(label).Append(" | ").Append(value).Append(" |\n");

    private static string Count(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static string Share(int part, int whole) => whole == 0
        ? "—"
        : ((double)part / whole).ToString("P2", CultureInfo.InvariantCulture);

    private static string Seconds(TimeSpan value) =>
        value.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";

    private static string Milliseconds(double value) =>
        value.ToString("N1", CultureInfo.InvariantCulture) + " ms";
}
