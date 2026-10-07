using System.Globalization;
using Rendlio.Ooxml;

namespace Rendlio.Tools.ZooSweep;

/// <summary>One parsed <c>sweep</c> command line.</summary>
/// <param name="Roots">Dataset roots, walked recursively. No default: a committed tool never knows an operator's paths.</param>
/// <param name="Dataset">Short name for the run, used in both output filenames and in the report's title.</param>
/// <param name="OutputDirectory">Where the detailed map and the aggregate are written.</param>
/// <param name="Limit">How many enumerated files to consider, or <see langword="null"/> for all of them.</param>
/// <param name="PerFileTimeout">The FS-12 §5 deadline this run substitutes for the 300 s default.</param>
/// <param name="WatchdogGrace">
/// How long past <em>two</em> per-file budgets the sweep waits before calling a file hung — two,
/// because the parse and the OPEN-9 census each get their own governor and therefore their own
/// deadline.
/// </param>
/// <param name="MaxHangs">How many hangs the sweep tolerates before it stops.</param>
/// <param name="Resume">Whether to skip files the detailed map already records.</param>
internal sealed record SweepOptions(
    IReadOnlyList<string> Roots,
    string Dataset,
    string OutputDirectory,
    int? Limit,
    TimeSpan PerFileTimeout,
    TimeSpan WatchdogGrace,
    int MaxHangs,
    bool Resume)
{
    /// <summary>FS-12 §5's 300 s default is unusable at 250 000 files; 30 s is this sweep's budget.</summary>
    internal static TimeSpan DefaultPerFileTimeout { get; } = TimeSpan.FromSeconds(30);

    /// <summary>How far past the governor's own deadlines a cooperative parse may still finish.</summary>
    internal static TimeSpan DefaultWatchdogGrace { get; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Hangs past this stop the run. A hung parse is left on a background thread the runtime
    /// gives no safe way to stop, so every one of them keeps a core and its working set for the
    /// rest of the sweep — past a handful the timings of every later file are measuring the
    /// hangs rather than the files.
    /// </summary>
    internal const int DefaultMaxHangs = 8;

    /// <summary>
    /// The FS-12 §5 registry this sweep runs under: every default, with only the deadline
    /// tightened. The aggregate prints both facts, so a limit trip is never mistaken for a
    /// tuning artefact.
    /// </summary>
    internal ResourceLimits Limits => ResourceLimits.Defaults with { Timeout = PerFileTimeout };

    /// <summary>
    /// How long the outer watchdog waits. The parse and the census each arm their own governor,
    /// so a file that cooperates fully can legitimately spend two budgets before returning.
    /// </summary>
    internal TimeSpan Watchdog => PerFileTimeout + PerFileTimeout + WatchdogGrace;

    /// <summary>Path of the detailed per-file map. Local only — it carries file paths.</summary>
    internal string DetailedMapPath => Path.Combine(OutputDirectory, Dataset + "-outcomes.tsv");

    /// <summary>Path of the aggregate. Safe to commit — no paths, no filenames, no bytes.</summary>
    internal string AggregatePath => Path.Combine(OutputDirectory, Dataset + "-aggregate.md");

    /// <summary>
    /// Path of the in-flight marker: the one file the sweep was parsing when it last wrote. It
    /// exists only while a parse is running, so finding one on <c>--resume</c> means the previous
    /// run did not survive that file — the only way a process-fatal crash (a stack overflow, an
    /// OOM the runtime cannot recover from) can reach the report at all.
    /// </summary>
    internal string InFlightMarkerPath => Path.Combine(OutputDirectory, Dataset + "-inflight.txt");

    /// <summary>
    /// Parses the argument list.
    /// </summary>
    /// <param name="args">Arguments after the verb.</param>
    /// <param name="error">Why the parse failed, when it did.</param>
    /// <returns>The options, or <see langword="null"/> on a usage error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is null.</exception>
    internal static SweepOptions? TryParse(IReadOnlyList<string> args, out string? error)
    {
        ArgumentNullException.ThrowIfNull(args);

        var roots = new List<string>();
        string? dataset = null;
        string? output = null;
        int? limit = null;
        TimeSpan timeout = DefaultPerFileTimeout;
        TimeSpan grace = DefaultWatchdogGrace;
        int maxHangs = DefaultMaxHangs;
        bool resume = false;
        error = null;

        for (int at = 0; at < args.Count; at++)
        {
            switch (args[at])
            {
                case "--root":
                    if (!Next(args, ref at, out string? root))
                    {
                        error = "--root needs a directory.";
                        return null;
                    }

                    if (!Directory.Exists(root))
                    {
                        error = $"--root '{root}' is not a directory.";
                        return null;
                    }

                    roots.Add(Path.GetFullPath(root));
                    break;

                case "--dataset":
                    if (!Next(args, ref at, out dataset))
                    {
                        error = "--dataset needs a name.";
                        return null;
                    }

                    break;

                case "--out":
                    if (!Next(args, ref at, out output))
                    {
                        error = "--out needs a directory.";
                        return null;
                    }

                    break;

                case "--limit":
                    if (!NextPositive(args, ref at, out int limitValue))
                    {
                        error = "--limit needs a positive integer.";
                        return null;
                    }

                    limit = limitValue;
                    break;

                case "--timeout-seconds":
                    if (!NextPositive(args, ref at, out int seconds))
                    {
                        error = "--timeout-seconds needs a positive integer.";
                        return null;
                    }

                    timeout = TimeSpan.FromSeconds(seconds);
                    break;

                case "--grace-seconds":
                    if (!NextPositive(args, ref at, out int graceSeconds))
                    {
                        error = "--grace-seconds needs a positive integer.";
                        return null;
                    }

                    grace = TimeSpan.FromSeconds(graceSeconds);
                    break;

                case "--max-hangs":
                    if (!NextPositive(args, ref at, out maxHangs))
                    {
                        error = "--max-hangs needs a positive integer.";
                        return null;
                    }

                    break;

                case "--resume":
                    resume = true;
                    break;

                default:
                    error = $"unknown option '{args[at]}'.";
                    return null;
            }
        }

        if (roots.Count == 0)
        {
            error = "at least one --root is required.";
            return null;
        }

        if (string.IsNullOrWhiteSpace(dataset))
        {
            error = "--dataset is required.";
            return null;
        }

        if (dataset.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            error = "--dataset must be usable as a filename.";
            return null;
        }

        if (string.IsNullOrWhiteSpace(output))
        {
            error = "--out is required.";
            return null;
        }

        return new SweepOptions(
            roots,
            dataset,
            Path.GetFullPath(output),
            limit,
            timeout,
            grace,
            maxHangs,
            resume);
    }

    private static bool Next(IReadOnlyList<string> args, ref int at, out string? value)
    {
        if (at + 1 >= args.Count)
        {
            value = null;
            return false;
        }

        value = args[++at];
        return value.Length > 0;
    }

    private static bool NextPositive(IReadOnlyList<string> args, ref int at, out int value)
    {
        value = 0;
        return Next(args, ref at, out string? text)
            && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value)
            && value > 0;
    }
}
