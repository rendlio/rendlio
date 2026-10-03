using System.Globalization;
using System.Text.Json;

namespace Rendlio.Tools.SecStatus;

/// <summary>
/// One filed fuzz crash, as <c>spec/fuzz-crashes.json</c> records it.
/// </summary>
/// <param name="Id">Stable slug; the name the crash is referred to by everywhere else.</param>
/// <param name="Target">The FS-12 §14.1 harness target that produced it.</param>
/// <param name="State">
/// <c>open</c> — still reproduces, and per FS-12 §14.5 blocks the release; <c>fixed</c> — the fix
/// shipped and the minimised bytes are committed under <c>spec/fuzz-corpus/</c>.
/// </param>
/// <param name="DiscoveredUtc">When the fuzz run that produced it finished. Both SLA clocks start here.</param>
/// <param name="FiledUtc">When it was filed with its repro input. Null until it has been.</param>
/// <param name="AssessedUtc">When the security-impact assessment was recorded. Null until it has been.</param>
/// <param name="FixedUtc">When the fix landed. Null while open.</param>
/// <param name="Repro">Repo-relative path of the minimised input, once committed.</param>
/// <param name="Summary">One line: what it broke.</param>
internal sealed record CrashRecord(
    string Id,
    string Target,
    string State,
    DateTimeOffset DiscoveredUtc,
    DateTimeOffset? FiledUtc,
    DateTimeOffset? AssessedUtc,
    DateTimeOffset? FixedUtc,
    string? Repro,
    string Summary)
{
    /// <summary>Still reproduces — a release blocker.</summary>
    internal const string OpenState = "open";

    /// <summary>Fixed, with the minimised input committed as a regression seed.</summary>
    internal const string FixedState = "fixed";

    /// <summary>Whether this crash is still open.</summary>
    internal bool IsOpen => string.Equals(State, OpenState, StringComparison.Ordinal);
}

/// <summary>
/// Reads and validates <c>spec/fuzz-crashes.json</c>, the ledger of filed fuzz crashes.
/// </summary>
/// <remarks>
/// <para><strong>Why a ledger exists at all.</strong> FS-12 §14.2 commits crashes to
/// <c>spec/fuzz-corpus/</c> as regression seeds, and <c>tests/Rendlio.Fuzz.Tests</c> replays every
/// file there on every PR. That makes the corpus a record of *closed* crashes by construction: an
/// input that still reproduces cannot live there without turning the build red. An **open** crash
/// — the thing FS-12 §14.5 calls a release blocker and the thing the Friday scoreboard needs to
/// count — therefore has nowhere else to be recorded.</para>
/// <para>The file is committed, so the count is a property of the repository rather than of
/// whoever happens to be reading a dashboard.</para>
/// </remarks>
internal static class CrashLedger
{
    /// <summary>Where the ledger lives.</summary>
    internal const string RelativePath = "spec/fuzz-crashes.json";

    /// <summary>The only schema version this tool understands.</summary>
    internal const int SupportedSchemaVersion = 1;

    /// <summary>
    /// Outcome of a load. <paramref name="Unreadable"/> separates "the file is not there or is not
    /// JSON" (exit 2) from "it parsed but says something impossible" (exit 1) — the same split
    /// <c>tools/gen-features</c> makes.
    /// </summary>
    /// <param name="Crashes">The rows, in file order, when the ledger is usable.</param>
    /// <param name="Findings">One line per problem, ready for stderr.</param>
    /// <param name="Unreadable">Whether the failure was I/O or syntax rather than content.</param>
    internal sealed record Result(
        IReadOnlyList<CrashRecord>? Crashes,
        IReadOnlyList<string> Findings,
        bool Unreadable);

    /// <summary>Loads and validates the ledger.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="knownTargets">
    /// The harness target names a row may name. Empty disables the check — used only by tests that
    /// are not asserting against the real FS table.
    /// </param>
    /// <returns>The rows, or the findings that stopped them being trusted.</returns>
    internal static Result Load(string repoRoot, IReadOnlyCollection<string> knownTargets)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(knownTargets);

        string path = Path.Combine(repoRoot, RelativePath.Replace('/', Path.DirectorySeparatorChar));
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (IOException ex)
        {
            return Unreadable($"SEC001: cannot read {RelativePath} — {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unreadable($"SEC001: cannot read {RelativePath} — {ex.Message}");
        }

        LedgerFile? file;
        try
        {
            file = JsonSerializer.Deserialize(text, SecStatusJson.Context.LedgerFile);
        }
        catch (JsonException ex)
        {
            return Unreadable($"SEC002: {RelativePath} is not valid JSON — {ex.Message}");
        }

        if (file is null)
        {
            return Unreadable($"SEC002: {RelativePath} is not valid JSON — the document is null");
        }

        var findings = new List<string>();
        if (file.SchemaVersion != SupportedSchemaVersion)
        {
            findings.Add(
                $"SEC003: {RelativePath} declares schemaVersion {file.SchemaVersion.ToString(CultureInfo.InvariantCulture)}; "
                    + $"this tool understands {SupportedSchemaVersion.ToString(CultureInfo.InvariantCulture)}");
            return new Result(null, findings, Unreadable: false);
        }

        var crashes = new List<CrashRecord>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (LedgerEntry entry in file.Crashes ?? [])
        {
            CrashRecord? record = Validate(entry, knownTargets, seen, repoRoot, findings);
            if (record is not null)
            {
                crashes.Add(record);
            }
        }

        return findings.Count > 0
            ? new Result(null, findings, Unreadable: false)
            : new Result(crashes, findings, Unreadable: false);
    }

    private static CrashRecord? Validate(
        LedgerEntry entry,
        IReadOnlyCollection<string> knownTargets,
        HashSet<string> seen,
        string repoRoot,
        List<string> findings)
    {
        string id = entry.Id ?? "(no id)";

        if (string.IsNullOrWhiteSpace(entry.Id))
        {
            findings.Add($"SEC004: {RelativePath} has a crash with no id");
            return null;
        }

        if (!seen.Add(entry.Id))
        {
            findings.Add($"SEC005: {RelativePath} lists crash id '{id}' twice");
            return null;
        }

        if (string.IsNullOrWhiteSpace(entry.Target)
            || (knownTargets.Count > 0 && !knownTargets.Contains(entry.Target)))
        {
            findings.Add(
                $"SEC006: crash '{id}' names target '{entry.Target}', which is not an FS-12 §14.1 "
                    + "harness target. A crash filed against a target nobody can replay is not filed.");
            return null;
        }

        if (!string.Equals(entry.State, CrashRecord.OpenState, StringComparison.Ordinal)
            && !string.Equals(entry.State, CrashRecord.FixedState, StringComparison.Ordinal))
        {
            findings.Add(
                $"SEC007: crash '{id}' has state '{entry.State}'; expected "
                    + $"'{CrashRecord.OpenState}' or '{CrashRecord.FixedState}'");
            return null;
        }

        if (!TryTimestamp(entry.DiscoveredUtc, id, "discoveredUtc", required: true, findings, out DateTimeOffset? discovered)
            || !TryTimestamp(entry.FiledUtc, id, "filedUtc", required: false, findings, out DateTimeOffset? filed)
            || !TryTimestamp(entry.AssessedUtc, id, "assessedUtc", required: false, findings, out DateTimeOffset? assessed)
            || !TryTimestamp(entry.FixedUtc, id, "fixedUtc", required: false, findings, out DateTimeOffset? fixedAt))
        {
            return null;
        }

        // A clock that stopped before it started is a typo in a date, and it would quietly
        // subtract from every SLA measurement built on it.
        foreach ((string field, DateTimeOffset? instant) in new[]
        {
            ("filedUtc", filed),
            ("assessedUtc", assessed),
            ("fixedUtc", fixedAt),
        })
        {
            if (instant is not null && instant < discovered)
            {
                findings.Add($"SEC013: crash '{id}' has {field} before discoveredUtc");
                return null;
            }
        }

        bool isFixed = string.Equals(entry.State, CrashRecord.FixedState, StringComparison.Ordinal);
        if (isFixed && (fixedAt is null || string.IsNullOrWhiteSpace(entry.Repro)))
        {
            findings.Add(
                $"SEC008: crash '{id}' is state 'fixed' but has no fixedUtc and/or no repro path. "
                    + "A closed crash carries the date it closed and the minimised bytes that keep "
                    + "it closed (FS-12 §14.2).");
            return null;
        }

        if (!isFixed && fixedAt is not null)
        {
            // The mirror of SEC008, and the one that would be averaged into the artifact rather
            // than rejected: a row carrying a fix date while still counting as a release blocker
            // is a `state` somebody forgot to move, not a crash that is both.
            findings.Add(
                $"SEC014: crash '{id}' is state 'open' but carries a fixedUtc. Move the state to "
                    + $"'{CrashRecord.FixedState}' with its repro, or drop the date.");
            return null;
        }

        if (assessed is not null && filed is null)
        {
            // FS-12 §14.5's clocks are ordered: a crash is filed with its repro, then its security
            // impact is assessed. An assessment with no filing means one of the two timestamps is
            // wrong, and the artifact would report the filing clock as still running on a crash
            // that has already been through triage.
            findings.Add($"SEC015: crash '{id}' has an assessedUtc but no filedUtc");
            return null;
        }

        if (entry.Repro is not null)
        {
            // Repo-relative and inside the tree, checked before it is joined. Path.Combine
            // silently DISCARDS repoRoot when the second argument is rooted ('/etc/hosts',
            // 'C:\…'), and a '..' segment walks out of the checkout — either way a repro pointing
            // outside the repository would satisfy a check whose entire purpose is "the minimised
            // bytes are committed HERE".
            string[] segments = entry.Repro.Split('/', '\\');
            if (Path.IsPathRooted(entry.Repro) || segments.Contains("..", StringComparer.Ordinal))
            {
                findings.Add(
                    $"SEC009: crash '{id}' names repro '{entry.Repro}', which is not a repo-relative "
                        + "path inside the tree");
                return null;
            }

            if (!File.Exists(Path.Combine(repoRoot, entry.Repro.Replace('/', Path.DirectorySeparatorChar))))
            {
                findings.Add($"SEC009: crash '{id}' names repro '{entry.Repro}', which is not committed");
                return null;
            }
        }

        if (string.IsNullOrWhiteSpace(entry.Summary))
        {
            findings.Add($"SEC010: crash '{id}' has no summary");
            return null;
        }

        return new CrashRecord(
            entry.Id,
            entry.Target!,
            entry.State!,
            discovered!.Value,
            filed,
            assessed,
            fixedAt,
            entry.Repro,
            entry.Summary);
    }

    private static bool TryTimestamp(
        string? value,
        string id,
        string field,
        bool required,
        List<string> findings,
        out DateTimeOffset? parsed)
    {
        parsed = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            if (!required)
            {
                return true;
            }

            findings.Add($"SEC011: crash '{id}' has no {field}");
            return false;
        }

        // Every FS-12 §14.5 clock is hand-typed into a field whose name ends in `Utc`, under a
        // 24-hour deadline. A spelling with no designator would be resolved against whichever
        // machine ran the tool — loudly west of UTC (a `filedUtc` landing before its own
        // `discoveredUtc`, so SEC013 fires on a correct ledger) and silently east of it (every
        // clock aged by the host's offset). See Iso8601Instant.
        Iso8601Instant.Failure failure = Iso8601Instant.TryParse(value, out DateTimeOffset instant);
        if (failure is not Iso8601Instant.Failure.None)
        {
            findings.Add(
                $"SEC012: crash '{id}' has {field} '{value}', which {Iso8601Instant.Explain(failure)}");
            return false;
        }

        parsed = instant;
        return true;
    }

    private static Result Unreadable(string finding) => new(null, [finding], Unreadable: true);

    /// <summary>The file as it is written, before any of it is trusted.</summary>
    internal sealed class LedgerFile
    {
        /// <summary>Bumped only when a reader would misread an older file.</summary>
        public int SchemaVersion { get; init; }

        /// <summary>The rows. Absent and empty mean the same thing: nothing filed.</summary>
        public IReadOnlyList<LedgerEntry>? Crashes { get; init; }
    }

    /// <summary>One row, unvalidated. Everything is nullable because the file is an input.</summary>
    internal sealed class LedgerEntry
    {
        /// <summary>Stable slug.</summary>
        public string? Id { get; init; }

        /// <summary>Harness target name.</summary>
        public string? Target { get; init; }

        /// <summary><c>open</c> or <c>fixed</c>.</summary>
        public string? State { get; init; }

        /// <summary>When the run that found it finished; both SLA clocks start here.</summary>
        public string? DiscoveredUtc { get; init; }

        /// <summary>When it was filed with its repro input.</summary>
        public string? FiledUtc { get; init; }

        /// <summary>When its security impact was assessed.</summary>
        public string? AssessedUtc { get; init; }

        /// <summary>When the fix landed.</summary>
        public string? FixedUtc { get; init; }

        /// <summary>Repo-relative path of the minimised input.</summary>
        public string? Repro { get; init; }

        /// <summary>One line: what it broke.</summary>
        public string? Summary { get; init; }
    }
}
