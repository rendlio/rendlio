using System.Globalization;
using System.Text;
using System.Text.Json;
using Rendlio.Tools.GenFeatures;

namespace Rendlio.Tools.SecStatus;

/// <summary>
/// Entry point for the FS-12 §14.6 security-status emitter.
/// Contract: <c>tools/sec-status/README.md</c>.
/// </summary>
/// <remarks>
/// <para>The Friday scoreboard <em>copies</em> this document; it never recomputes it. That is the
/// whole point of the tool: "how many open fuzz crashes are there" and "which SEC features have a
/// fixture" are properties of the repository at a commit, and a number typed into a slide is a
/// number nobody can check.</para>
/// <para><strong>No clock.</strong> The one quantity that needs "now" — the age of the oldest open
/// crash — comes from the required <c>--now</c> argument. Given a repo state and an instant, this
/// tool always writes the same bytes, which is what lets a test assert the output and a reader
/// re-derive a past artifact.</para>
/// <para><strong>An open crash is not a tool failure.</strong> Exit 0 with
/// <c>releaseBlocked: true</c> is the correct outcome for a repository with a filed, tracked
/// crash. Non-zero is reserved for "this document cannot be trusted": a ledger that will not parse
/// or that says something impossible.</para>
/// </remarks>
internal static class Program
{
    /// <summary>Everything asked for was produced.</summary>
    internal const int ExitSuccess = 0;

    /// <summary>The ledger parsed but is internally inconsistent — see stderr.</summary>
    internal const int ExitFindings = 1;

    /// <summary>The ledger could not be read or is not JSON.</summary>
    internal const int ExitUnreadable = 2;

    /// <summary>The command line is wrong.</summary>
    internal const int ExitUsage = 3;

    /// <summary>Anything unforeseen; the stack trace goes to stderr.</summary>
    internal const int ExitInternalError = 4;

    /// <summary>Schema version of the emitted document.</summary>
    internal const int SchemaVersion = 1;

    /// <summary>FS-12 §14.5: filed within 24 hours of discovery.</summary>
    internal const int FilingDeadlineHours = 24;

    /// <summary>FS-12 §14.5: security impact assessed within 48 hours of discovery.</summary>
    internal const int AssessmentDeadlineHours = 48;

    private const string SecArea = "SEC";
    private const string FixturesDirectory = "spec/fixtures";
    private const string SeedsDirectory = "spec/fuzz-seeds";
    private const string CorpusDirectory = "spec/fuzz-corpus";

    private static int Main(string[] args)
    {
        try
        {
            // Findings and summaries carry em dashes and §; without this a Windows console
            // transliterates them and the log stops matching the FS text.
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        catch (IOException)
        {
            // Redirected or closed stream — the bytes we write are still UTF-8.
        }

        return Run(args, Console.Out, Console.Error, Directory.GetCurrentDirectory());
    }

    /// <summary>
    /// Runs one invocation. Exposed so the tests can drive it in-process and see the exact bytes,
    /// the same arrangement <c>tools/gen-features</c> uses.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="stdout">Where the document or the summary goes.</param>
    /// <param name="stderr">Where findings and usage errors go.</param>
    /// <param name="currentDirectory">Starting point for the repo-root walk.</param>
    /// <returns>The process exit code.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static int Run(string[] args, TextWriter stdout, TextWriter stderr, string currentDirectory)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        ArgumentNullException.ThrowIfNull(currentDirectory);

        try
        {
            return Dispatch(args, stdout, stderr, currentDirectory);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            stderr.WriteLine(ex.ToString());
            return ExitInternalError;
        }
    }

    private static int Dispatch(string[] args, TextWriter stdout, TextWriter stderr, string currentDirectory)
    {
        if (args is ["--help" or "-h"])
        {
            WriteUsage(stdout);
            return ExitSuccess;
        }

        if (!TryParse(args, out DateTimeOffset now, out string? outPath, out string? repoRootArgument, out string? usageError))
        {
            stderr.WriteLine(usageError);
            WriteUsage(stderr);
            return ExitUsage;
        }

        string? repoRoot = repoRootArgument is null
            ? RepoLocator.Locate(currentDirectory)
            : Path.GetFullPath(repoRootArgument);
        if (repoRoot is null || !File.Exists(Path.Combine(repoRoot, "spec", "features.yaml")))
        {
            stderr.WriteLine(
                "usage: could not locate repo root (no spec/features.yaml above "
                    + (repoRootArgument ?? currentDirectory) + ") — pass --repo-root");
            return ExitUsage;
        }

        RegistryLoader.Result registry = RegistryLoader.Load(repoRoot);
        if (registry.Registry is null)
        {
            foreach (Finding finding in registry.Findings)
            {
                // Text is the complete line, already carrying its GEN/REG code; the record's own
                // ToString would print the struct shape instead.
                stderr.WriteLine(finding.Text);
            }

            return registry.Unreadable ? ExitUnreadable : ExitFindings;
        }

        CrashLedger.Result ledger = CrashLedger.Load(repoRoot, KnownTargets(repoRoot));
        if (ledger.Crashes is null)
        {
            foreach (string finding in ledger.Findings)
            {
                stderr.WriteLine(finding);
            }

            return ledger.Unreadable ? ExitUnreadable : ExitFindings;
        }

        SecurityStatusDocument document = Build(repoRoot, registry.Registry, ledger.Crashes, now);
        string json = Render(document);

        if (outPath is null)
        {
            stdout.Write(json);
            return ExitSuccess;
        }

        string full = Path.GetFullPath(outPath);
        string? directory = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(full, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        stdout.WriteLine(Summary(document, outPath));
        return ExitSuccess;
    }

    /// <summary>Assembles the document from the committed trees.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="registry">The parsed feature registry.</param>
    /// <param name="crashes">The validated crash ledger.</param>
    /// <param name="now">The instant the ages are measured against.</param>
    /// <returns>The document, ready to serialize.</returns>
    internal static SecurityStatusDocument Build(
        string repoRoot,
        Registry registry,
        IReadOnlyList<CrashRecord> crashes,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(crashes);

        SecFixtureStatus fixtures = SecFixtures(repoRoot, registry);
        FuzzCrashStatus fuzz = Crashes(repoRoot, crashes, now);

        return new SecurityStatusDocument(
            SchemaVersion,
            now.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            fixtures,
            fuzz,
            ReleaseBlocked: fuzz.Open > 0);
    }

    /// <summary>Serializes a document exactly as the artifact holds it.</summary>
    /// <param name="document">The document.</param>
    /// <returns>Indented JSON, LF endings, one trailing newline.</returns>
    internal static string Render(SecurityStatusDocument document)
    {
        // Newlines are normalised rather than trusted: System.Text.Json's indented writer takes
        // its line ending from the platform, and an artifact whose bytes differ between a Windows
        // developer's run and CI's is one nobody can diff.
        string json = JsonSerializer.Serialize(document, SecStatusJson.Context.SecurityStatusDocument);
        return json.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    private static SecFixtureStatus SecFixtures(string repoRoot, Registry registry)
    {
        var rows = new List<SecFixtureRow>();
        int covered = 0;
        int missing = 0;
        int uncovered = 0;

        foreach (RegistryEntry entry in registry.Entries.Where(
            candidate => string.Equals(candidate.Area, SecArea, StringComparison.Ordinal)))
        {
            string state;
            if (entry.Fixtures.Count == 0)
            {
                state = "uncovered";
                uncovered++;
            }
            else if (entry.Fixtures.Any(fixture => !Directory.Exists(
                Path.Combine(repoRoot, FixturesDirectory.Replace('/', Path.DirectorySeparatorChar), fixture))))
            {
                // Worse than declaring nothing: the registry claims coverage that is not there.
                state = "missing";
                missing++;
            }
            else
            {
                state = "covered";
                covered++;
            }

            rows.Add(new SecFixtureRow(entry.Id, entry.Milestone, state, entry.Fixtures));
        }

        return new SecFixtureStatus(rows.Count, covered, uncovered, missing, rows);
    }

    private static FuzzCrashStatus Crashes(
        string repoRoot,
        IReadOnlyList<CrashRecord> crashes,
        DateTimeOffset now)
    {
        CrashRecord[] open = [.. crashes.Where(crash => crash.IsOpen).OrderBy(crash => crash.DiscoveredUtc)];
        CrashRecord? oldest = open.FirstOrDefault();

        return new FuzzCrashStatus(
            open.Length,
            crashes.Count - open.Length,

            // Floor, not round: an SLA is not met early by a rounding rule. Clamped at zero
            // because --now may legitimately predate a row when an old artifact is re-derived,
            // and "aged -600 hours" is not a thing a scoreboard can render.
            oldest is null ? null : Math.Max(0L, (long)(now.ToUniversalTime() - oldest.DiscoveredUtc).TotalHours),
            oldest?.Id,
            [.. Overdue(open, now, FilingDeadlineHours, crash => crash.FiledUtc)],
            [.. Overdue(open, now, AssessmentDeadlineHours, crash => crash.AssessedUtc)],
            RegressionInputCount(repoRoot));
    }

    /// <summary>Open crashes whose clock has run out with nothing recorded against it.</summary>
    /// <param name="open">The open crashes.</param>
    /// <param name="now">The instant to measure against.</param>
    /// <param name="deadlineHours">The FS-12 §14.5 deadline for this clock.</param>
    /// <param name="recorded">The timestamp that stops the clock.</param>
    /// <returns>The ids, oldest first.</returns>
    private static IEnumerable<string> Overdue(
        IReadOnlyList<CrashRecord> open,
        DateTimeOffset now,
        int deadlineHours,
        Func<CrashRecord, DateTimeOffset?> recorded) =>
        open.Where(crash => recorded(crash) is null
                && (now.ToUniversalTime() - crash.DiscoveredUtc).TotalHours > deadlineHours)
            .Select(crash => crash.Id);

    /// <summary>Minimised crash inputs committed under <c>spec/fuzz-corpus/&lt;Target&gt;/</c>.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <returns>The file count, ignoring the root README.</returns>
    private static int RegressionInputCount(string repoRoot)
    {
        string root = Path.Combine(repoRoot, CorpusDirectory.Replace('/', Path.DirectorySeparatorChar));
        return Directory.Exists(root)
            ? Directory.EnumerateDirectories(root).Sum(target => Directory.EnumerateFiles(target).Count())
            : 0;
    }

    /// <summary>
    /// The harness target names a ledger row may name: the seed directories. Every live target has
    /// one (asserted by <c>tests/Rendlio.Fuzz.Tests</c>), and only a live target can crash — a
    /// target with no entry point is never fuzzed. Read from the tree rather than from a list here,
    /// so this tool needs no dependency on the harness.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <returns>The target names, or empty when the tree is absent.</returns>
    private static string[] KnownTargets(string repoRoot)
    {
        string root = Path.Combine(repoRoot, SeedsDirectory.Replace('/', Path.DirectorySeparatorChar));
        return Directory.Exists(root)
            ? [.. Directory.EnumerateDirectories(root).Select(Path.GetFileName).OfType<string>()]
            : [];
    }

    /// <summary>One line for the CI log, so a reader does not have to open the artifact.</summary>
    /// <param name="document">The emitted document.</param>
    /// <param name="outPath">Where it was written.</param>
    /// <returns>The summary line.</returns>
    internal static string Summary(SecurityStatusDocument document, string outPath)
    {
        ArgumentNullException.ThrowIfNull(document);

        return string.Format(
            CultureInfo.InvariantCulture,
            "{0}: SEC fixtures {1}/{2} covered ({3} missing) · open fuzz crashes {4}{5} · release {6}",
            outPath,
            document.SecFixtures.Covered,
            document.SecFixtures.Features,
            document.SecFixtures.Missing,
            document.FuzzCrashes.Open,
            document.FuzzCrashes.OldestOpenAgeHours is { } hours
                ? " (oldest " + hours.ToString(CultureInfo.InvariantCulture) + " h)"
                : string.Empty,
            document.ReleaseBlocked ? "BLOCKED" : "clear");
    }

    private static bool TryParse(
        string[] args,
        out DateTimeOffset now,
        out string? outPath,
        out string? repoRoot,
        out string? usageError)
    {
        now = default;
        outPath = null;
        repoRoot = null;
        usageError = null;
        string? nowArgument = null;

        for (int index = 0; index < args.Length; index++)
        {
            string option = args[index];
            if (option is not ("--now" or "--out" or "--repo-root"))
            {
                usageError = "usage: unknown option '" + option + "'";
                return false;
            }

            if (index + 1 >= args.Length)
            {
                usageError = "usage: " + option + " requires a value";
                return false;
            }

            string value = args[++index];
            if (string.IsNullOrWhiteSpace(value))
            {
                // An empty value is a usage error, not an internal one. Without this `--out ""`
                // reaches Path.GetFullPath and comes back as an ArgumentException and a stack
                // trace under exit 4, contradicting the exit table in README.md — and exit 4 in
                // CI reads as "the tool broke", not "the invocation is wrong".
                usageError = "usage: " + option + " was given an empty value";
                return false;
            }

            switch (option)
            {
                case "--now":
                    nowArgument = value;
                    break;
                case "--out":
                    outPath = value;
                    break;
                default:
                    repoRoot = value;
                    break;
            }
        }

        if (nowArgument is null)
        {
            // Required rather than defaulted to UtcNow. This tool reads no clock (see the class
            // remarks); the caller owns the instant, and CI passes the run's own timestamp.
            usageError = "usage: --now <ISO-8601 instant> is required";
            return false;
        }

        // An instant, not a wall-clock reading: an offset-less spelling would be resolved against
        // TimeZoneInfo.Local, making the host a third input to a tool that documents two and
        // giving the same commit two different artifacts. See Iso8601Instant.
        Iso8601Instant.Failure failure = Iso8601Instant.TryParse(nowArgument, out now);
        if (failure is not Iso8601Instant.Failure.None)
        {
            usageError = "usage: --now '" + nowArgument + "' " + Iso8601Instant.Explain(failure);
            return false;
        }

        return true;
    }

    private static void WriteUsage(TextWriter writer)
    {
        writer.WriteLine("usage: sec-status --now <ISO-8601 instant> [--out <file>] [--repo-root <dir>]");
        writer.WriteLine();
        writer.WriteLine("Emits the FS-12 §14.6 security status: SEC fixture coverage and the open");
        writer.WriteLine("fuzz-crash count from spec/fuzz-crashes.json, aged against --now.");
        writer.WriteLine("Without --out the document goes to stdout. Contract: tools/sec-status/README.md.");
    }
}
