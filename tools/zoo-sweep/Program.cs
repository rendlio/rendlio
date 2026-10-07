using System.Globalization;
using System.Text;

namespace Rendlio.Tools.ZooSweep;

/// <summary>
/// Entry point of the robustness zoo sweep: point it at a directory of third-party workbooks and
/// it writes a triage report on how the guarded parse coped.
/// </summary>
internal static class Program
{
    private const string Usage = """
        usage: zoo-sweep sweep --root <dir> [--root <dir>]... --dataset <name> --out <dir> [options]

          --root <dir>            dataset root, walked recursively. Repeatable. Required.
          --dataset <name>        short name for the run; names the output files. Required.
          --out <dir>             where the outputs go. Required. NOTE: the detailed map written
                                  here carries file paths and must never be committed — write it
                                  beside the dataset, not into the repo.
          --limit <n>             consider only the first n enumerated files (ordinal order).
          --timeout-seconds <n>   per-file FS-12 deadline. Default 30.
          --grace-seconds <n>     watchdog slack past two deadlines. Default 15.
          --max-hangs <n>         stop after this many hangs. Default 8.
          --resume                skip files the detailed map already records, and record the
                                  file a previous run died on as a process-fatal crash.

        Outputs, both under --out:
          <dataset>-outcomes.tsv  per-file map, LOCAL ONLY (carries dataset paths).
          <dataset>-aggregate.md  the aggregate, safe to commit (hashes only, no paths).

        Exit codes: 0 the sweep completed and found no defect; 1 it completed and found a crash,
        a hang or a flapper; 2 a usage error.
        """;

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    internal static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Length == 0 || args[0] is "-h" or "--help")
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        if (!string.Equals(args[0], "sweep", StringComparison.Ordinal))
        {
            Console.Error.WriteLine($"unknown verb '{args[0]}'");
            Console.Error.WriteLine(Usage);
            return 2;
        }

        var options = SweepOptions.TryParse(args[1..], out string? error);
        if (options is null)
        {
            Console.Error.WriteLine("zoo-sweep: " + error);
            Console.Error.WriteLine(Usage);
            return 2;
        }

        return Run(options, Console.Out);
    }

    /// <summary>
    /// Runs one sweep and writes both outputs. Separated from <see cref="Main"/> so the
    /// acceptance suite can drive it in process against a temp dataset directory.
    /// </summary>
    /// <param name="options">The parsed command line.</param>
    /// <param name="log">Where progress lines go.</param>
    /// <returns>The process exit code.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    internal static int Run(SweepOptions options, TextWriter log)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(log);

        if (options.Resume && !OutcomeMap.HasCurrentSchema(options.DetailedMapPath))
        {
            // Appending this run's rows under an earlier build's header would leave one file
            // holding two schemas — and it is the file that carries the dataset paths, so the
            // operator would have to reconstruct it by hand. Refusing costs one full re-sweep.
            log.WriteLine(
                "zoo-sweep: cannot resume — the existing map was written to a different schema. "
                + "Move it aside and sweep without --resume.");
            return 2;
        }

        log.WriteLine($"zoo-sweep: {options.Dataset}");
        SweepResult result = new SweepRunner(options, log).Run();

        // LF and no BOM: .editorconfig makes both a build gate for every tracked file, and the
        // aggregate is written to be committed.
        File.WriteAllText(options.AggregatePath, AggregateReport.Render(options, result), Utf8NoBom);

        int crashes = result.Files.Count(static file => !file.IsFlapper && file.Confirmed.Kind == OutcomeKind.Crash);
        int hangs = result.Files.Count(static file => !file.IsFlapper && file.Confirmed.Kind == OutcomeKind.Hang);
        int flappers = result.Files.Count(static file => file.IsFlapper);

        log.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"  {result.Files.Count} parsed of {result.Enumerated} enumerated; " +
            $"{crashes} crash(es), {hangs} hang(s), {flappers} flapper(s)"));
        log.WriteLine("  map:       " + options.DetailedMapPath + "   (LOCAL ONLY)");
        log.WriteLine("  aggregate: " + options.AggregatePath);

        return crashes + hangs + flappers > 0 ? 1 : 0;
    }
}
