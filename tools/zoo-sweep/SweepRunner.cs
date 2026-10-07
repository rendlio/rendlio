using System.Globalization;
using Rendlio.Ooxml;

namespace Rendlio.Tools.ZooSweep;

/// <summary>What a whole sweep produced.</summary>
/// <param name="Files">One record per in-scope file the battery ran, in run order.</param>
/// <param name="Census">Every enumerated file's class, tallied — including the ones never parsed.</param>
/// <param name="Extensions">The extension tally over every enumerated file.</param>
/// <param name="Enumerated">How many files the roots held.</param>
/// <param name="Considered">How many the <c>--limit</c> slice reached.</param>
/// <param name="Skipped">How many were already recorded and skipped by <c>--resume</c>.</param>
/// <param name="Aborted">Why the sweep stopped early, or <see langword="null"/> when it ran to the end.</param>
internal sealed record SweepResult(
    IReadOnlyList<SweptFile> Files,
    IReadOnlyDictionary<FileClass, int> Census,
    IReadOnlyList<KeyValuePair<string, int>> Extensions,
    int Enumerated,
    int Considered,
    int Skipped,
    string? Aborted);

/// <summary>
/// Walks a dataset, runs every in-scope file through the guarded parse under a watchdog, and
/// confirms every non-ok outcome with a second run.
/// </summary>
/// <remarks>
/// <para><b>The watchdog.</b> A parse that stops observing its checkpoints cannot be stopped: the
/// runtime offers no safe way to abort a thread, and FS-12 §8's own answer — terminate the
/// process — would end the sweep. So each file is parsed on a fresh background thread, the sweep
/// waits <see cref="SweepOptions.Watchdog"/> for it, and a thread that has not returned by then is
/// abandoned where it stands and the file recorded as <see cref="OutcomeKind.Hang"/>. Abandoned
/// threads keep running, which is why <see cref="SweepOptions.MaxHangs"/> stops the sweep rather
/// than letting later timings measure the earlier hangs.</para>
/// <para><b>The in-flight marker.</b> One class of defect cannot be caught in process at all — a
/// stack overflow, or an OOM the runtime declines to recover from, takes the sweep down with the
/// file. The marker names the file currently being parsed and is deleted on a clean finish, so a
/// <c>--resume</c> that finds one knows exactly which file was fatal and records it as such.</para>
/// </remarks>
internal sealed class SweepRunner
{
    private readonly SweepOptions _options;
    private readonly TextWriter _log;

    /// <summary>Creates a runner.</summary>
    /// <param name="options">The parsed command line.</param>
    /// <param name="log">Where progress lines go.</param>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    internal SweepRunner(SweepOptions options, TextWriter log)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(log);
        _options = options;
        _log = log;
    }

    /// <summary>Runs the sweep, writing the detailed map as it goes.</summary>
    /// <returns>Everything the aggregate is built from.</returns>
    internal SweepResult Run()
    {
        Directory.CreateDirectory(_options.OutputDirectory);

        IReadOnlyList<string> paths = DatasetCensus.Enumerate(_options.Roots);
        IReadOnlyList<KeyValuePair<string, int>> extensions = DatasetCensus.ExtensionTally(paths);
        int considered = _options.Limit is int limit ? Math.Min(limit, paths.Count) : paths.Count;

        // A resume restores the earlier rows rather than merely skipping their files: the
        // aggregate has to describe the whole dataset, not the tail the last crash left behind.
        IReadOnlyList<SweptFile> restored = _options.Resume
            ? OutcomeMap.ReadAll(_options.DetailedMapPath)
            : [];
        var alreadyDone = restored.Select(static file => file.Path).ToHashSet(StringComparer.Ordinal);
        string? fatal = _options.Resume ? ReadInFlightMarker() : null;

        var files = new List<SweptFile>(restored);
        var census = new Dictionary<FileClass, int>();
        ResourceLimits limits = _options.Limits;
        int hangs = 0;
        int skipped = 0;
        string? aborted = null;

        using var map = OutcomeMap.Open(_options.DetailedMapPath, append: _options.Resume);

        for (int at = 0; at < considered; at++)
        {
            string path = paths[at];
            long size;
            try
            {
                size = new FileInfo(path).Length;
            }
            catch (IOException exception)
            {
                Tally(census, FileClass.Unreadable);
                Record(files, map, Unreadable(path, exception));
                continue;
            }
            catch (UnauthorizedAccessException exception)
            {
                Tally(census, FileClass.Unreadable);
                Record(files, map, Unreadable(path, exception));
                continue;
            }

            // FS-12 §3.1 step 1 refuses an oversize input before opening it. The census does the
            // same, so a 40 GB file costs one stat call here too.
            if (size > limits.MaxFileSizeBytes)
            {
                Tally(census, FileClass.Oversize);
                continue;
            }

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (IOException exception)
            {
                Tally(census, FileClass.Unreadable);
                Record(files, map, Unreadable(path, exception));
                continue;
            }
            catch (UnauthorizedAccessException exception)
            {
                Tally(census, FileClass.Unreadable);
                Record(files, map, Unreadable(path, exception));
                continue;
            }

            FileClass fileClass = DatasetCensus.Classify(path, bytes);
            Tally(census, fileClass);
            if (!DatasetCensus.IsInScope(fileClass))
            {
                continue;
            }

            if (alreadyDone.Contains(path))
            {
                // Already in `files`, restored from the map above.
                skipped++;
                continue;
            }

            string sha = Hashing.Hex(bytes);
            if (string.Equals(fatal, path, StringComparison.Ordinal))
            {
                // The previous run did not survive this file. Recording it and moving on is the
                // whole point of the marker; re-running it here would only kill this run too.
                fatal = null;
                SweptFile victim = new(sha, path, size, fileClass, ProcessFatal(), Second: null);
                Record(files, map, victim);
                _log.WriteLine($"process-fatal on resume: {victim.ShortId}");
                continue;
            }

            WriteInFlightMarker(path);
            (FileOutcome first, bool hung) = Guarded(bytes, limits);
            hangs += hung ? 1 : 0;

            // "Re-run each non-ok file once and report only deterministic outcomes." A second
            // hang costs another abandoned thread, so it counts against the cap as well.
            FileOutcome? second = null;
            if (first.Kind != OutcomeKind.ParseOk && hangs <= _options.MaxHangs)
            {
                (second, bool hungAgain) = Guarded(bytes, limits);
                hangs += hungAgain ? 1 : 0;
            }

            Record(files, map, new SweptFile(sha, path, size, fileClass, first, second));
            ClearInFlightMarker();

            if (hangs > _options.MaxHangs)
            {
                aborted = string.Create(
                    CultureInfo.InvariantCulture,
                    $"stopped after {hangs} hang(s), past --max-hangs {_options.MaxHangs}; " +
                    $"{considered - at - 1} enumerated file(s) were not reached");
                _log.WriteLine(aborted);
                break;
            }

            if (files.Count % 500 == 0)
            {
                _log.WriteLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"  {files.Count} parsed ({at + 1}/{considered} enumerated)"));
            }
        }

        ClearInFlightMarker();
        return new SweepResult(files, census, extensions, paths.Count, considered, skipped, aborted);
    }

    /// <summary>
    /// Runs the battery on a thread the sweep can walk away from.
    /// </summary>
    private (FileOutcome Outcome, bool Hung) Guarded(byte[] bytes, ResourceLimits limits)
    {
        FileOutcome outcome = FileOutcome.None;
        var worker = new Thread(() => outcome = Battery(bytes, limits))
        {
            IsBackground = true,
            Name = "zoo-sweep-parse",
        };

        worker.Start();
        if (worker.Join(_options.Watchdog))
        {
            // Join's return establishes the happens-before that makes the assignment visible.
            return (outcome, false);
        }

        return (
            new FileOutcome(
                OutcomeKind.Hang,
                Code: null,
                Signature: null,
                Detail: string.Create(
                    CultureInfo.InvariantCulture,
                    $"no return within {_options.Watchdog.TotalSeconds:F0}s; the governor's own " +
                    $"{limits.Timeout.TotalSeconds:F0}s deadline (W8109) was not observed either"),
                new Dictionary<string, int>(StringComparer.Ordinal),
                OrderCensus.Empty,

                // The whole watchdog, charged to the parse: a hang gives no way to tell which of
                // the two stages stopped checkpointing, and inventing a split would be a guess.
                _options.Watchdog.TotalMilliseconds,
                CensusMs: 0),
            true);
    }

    /// <summary>
    /// The battery, with a last-resort catch. An exception escaping a thread's delegate ends the
    /// whole process on .NET, which would lose every row the sweep had not yet written — so the
    /// one place that cannot be allowed to throw catches, records, and lets the sweep continue.
    /// </summary>
    private static FileOutcome Battery(byte[] bytes, ResourceLimits limits)
    {
        try
        {
            return GuardedParseBattery.Run(bytes, limits);
        }
#pragma warning disable CA1031 // See the summary: the alternative is process death.
        catch (Exception crash)
#pragma warning restore CA1031
        {
            return new FileOutcome(
                OutcomeKind.Crash,
                Code: null,
                Signature: ExceptionSignature.Of(crash),
                Detail: ExceptionSignature.Unwrap(crash).Message,
                new Dictionary<string, int>(StringComparer.Ordinal),
                OrderCensus.Empty,
                ParseMs: 0,
                CensusMs: 0);
        }
    }

    private static FileOutcome ProcessFatal() => new(
        OutcomeKind.Crash,
        Code: null,
        Signature: "(process-fatal) @ (no managed frames)",
        Detail: "a previous run's in-flight marker named this file: the process did not survive it",
        new Dictionary<string, int>(StringComparer.Ordinal),
        OrderCensus.Empty,
        ParseMs: 0,
        CensusMs: 0);

    private static SweptFile Unreadable(string path, Exception exception)
    {
        long size = 0;
        FileOutcome outcome = new(
            OutcomeKind.Unreadable,
            Code: null,
            Signature: exception.GetType().FullName,
            Detail: exception.Message,
            new Dictionary<string, int>(StringComparer.Ordinal),
            OrderCensus.Empty,
            ParseMs: 0,
            CensusMs: 0);

        // No bytes, so no SHA-256. The zero hash is the map's spelling of "this file was never
        // read", and it never reaches the aggregate: Unreadable rows are counted, not identified.
        return new SweptFile(new string('0', 64), path, size, FileClass.Unreadable, outcome, Second: null);
    }

    private static void Record(List<SweptFile> files, OutcomeMap map, SweptFile file)
    {
        files.Add(file);
        map.Write(file);
    }

    private static void Tally(Dictionary<FileClass, int> census, FileClass value) =>
        census[value] = census.TryGetValue(value, out int count) ? count + 1 : 1;

    private void WriteInFlightMarker(string path) =>
        File.WriteAllText(_options.InFlightMarkerPath, path);

    private void ClearInFlightMarker()
    {
        if (File.Exists(_options.InFlightMarkerPath))
        {
            File.Delete(_options.InFlightMarkerPath);
        }
    }

    private string? ReadInFlightMarker() =>
        File.Exists(_options.InFlightMarkerPath)
            ? File.ReadAllText(_options.InFlightMarkerPath).Trim()
            : null;
}
