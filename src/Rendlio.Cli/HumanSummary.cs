using System.Globalization;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Cli;

/// <summary>
/// What one run has to tell the FS-10 §6 summary that its report does not carry: where the run put
/// its two artefacts, how loudly it was asked to narrate itself, and which of §6's two glyph forms
/// the console can read.
/// </summary>
/// <remarks>
/// <para>
/// <b>These four are the whole of the side channel, and §6 itself asks for two of them.</b> FS-09
/// §7 says the summary "derives purely from this JSON — no side channels", and every <em>finding</em>
/// this renderer prints does: the counts, the statuses, the details, the messages and their order
/// are the report's. But §6's own block names a produced document after its arrow and a report file
/// on its last line, and the FS-09 §2 report carries neither — it records the input's identity, not
/// where the run wrote its outputs. So §7's rule is read as governing what the summary
/// <em>says about the run</em>, which is the reading the last line already forced: a report path was
/// a parameter here before an output path was.
/// </para>
/// <para>
/// The other two are presentation, and FS-10 §7.1 exclusion class 3 is the reason they are here
/// rather than on <see cref="Rendlio.Engine.ConvertOptions"/>: how a run narrates itself may not
/// reach the canonical options form, because it may not move a <c>--deterministic</c> document ID.
/// </para>
/// </remarks>
internal sealed record SummaryContext
{
    /// <summary>
    /// What the conversion wrote — FS-10 §6's operand for its arrow — or <see langword="null"/> for
    /// a diagnose, which writes no document.
    /// </summary>
    internal string? OutputPath { get; init; }

    /// <summary>
    /// Where the report was written, for the last line's "full report" clause, or
    /// <see langword="null"/> when <c>--report</c> named no file.
    /// </summary>
    internal string? ReportPath { get; init; }

    /// <summary>FS-10 §2's three presentation flags, as the command line carried them.</summary>
    internal CliVerbosity Verbosity { get; init; } = CliVerbosity.Default;

    /// <summary>
    /// Which of §6's two forms to render. Defaults to the ASCII fallback: a caller that has not
    /// measured the console has not earned the other one.
    /// </summary>
    internal SummaryGlyphs Glyphs { get; init; } = SummaryGlyphs.Ascii;
}

/// <summary>
/// FS-10 §6's one-screen stderr summary, printed at the end of every <c>convert</c> and every
/// <c>diagnose</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every finding it prints comes out of the report.</b> FS-09 §7 says so outright, so the counts,
/// the statuses, the wording and the order are the report's and nothing here re-derives one. That is
/// also what makes FS-09 §5's privacy rule hold for free: every string printed came out of a report
/// that may not contain cell contents, so this summary cannot contain them either. What a report
/// cannot carry — where the run wrote its document and its report, and how loudly it was asked to
/// speak — arrives on <see cref="SummaryContext"/>, which states why.
/// </para>
/// <para>
/// <b>Line order is the report's order</b> (FS-09 §6), not a second sort: features come out sorted
/// by id and status, warnings by severity descending then code then location, and this walks them in
/// the order it is handed. Two renderings of one run therefore differ only where the glyph set does.
/// </para>
/// <para>
/// <b>The renderer is internal and the two constants are not</b>, which is the visibility the
/// parameter object forces: <see cref="SummaryContext"/> carries <see cref="CliVerbosity"/>, and
/// both are this binary's own. Nothing outside it renders a summary — the conformance suite reads
/// the bytes off a spawned process — while <see cref="DocsLink"/> and <see cref="MaxRows"/> are read
/// by tests that assert what those bytes say.
/// </para>
/// <para>
/// <b>The first line differs for a diagnose</b>, because two of §6's components do not exist for
/// one: a diagnose writes no document and paginates nothing, so there is no destination and no page
/// count. It carries what a diagnose does have — the build, the input, the sheet count and the
/// elapsed time — in §6's own order and shape.
/// </para>
/// </remarks>
public static class HumanSummary
{
    /// <summary>How many entries of one kind are listed before the rest become a count.</summary>
    /// <remarks>
    /// FS-09 §7 calls this "one screen". A workbook can carry hundreds of distinct findings, and a
    /// summary that scrolled them off the top would hide the exit line the reader came for — which
    /// is why the tail says how many were dropped and where to read them. FS-10 §2's
    /// <c>--verbose</c> is the way past it: the cap is what makes the default one screen, so the
    /// flag that asks for "more detail" is the one that lifts it.
    /// </remarks>
    public const int MaxRows = 10;

    /// <summary>The documentation link §6's last line carries.</summary>
    public const string DocsLink = "rendlio.com/docs/report";

    /// <summary>How the headline names an input that arrived on stdin (FS-09 §2: no file name).</summary>
    public const string StandardInput = "<stdin>";

    /// <summary>How the headline names FS-10 §2's <c>-o -</c>, which is a stream and not a path.</summary>
    public const string StandardOutput = "<stdout>";

    /// <summary>
    /// Writes the summary.
    /// </summary>
    /// <param name="diagnostics">Where human text goes — stderr, per FS-10 §1.</param>
    /// <param name="report">The sealed report the summary describes.</param>
    /// <param name="context">What the report cannot carry — see <see cref="SummaryContext"/>.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static void Write(
        TextWriter diagnostics,
        CompatibilityReport report,
        SummaryContext context)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);

        // FS-10 §6: "--quiet suppresses all but errors", and §2's row keeps that promise narrow —
        // "--quiet still prints errors". So the block collapses to the warnings whose severity is
        // error and the line carrying the verdict: a run reduced to silence would leave a script
        // reading a bare exit code with nothing to log, which is the one thing every row of FS-10
        // §4 is written to prevent.
        if (!context.Verbosity.Quiet)
        {
            diagnostics.WriteLine(Headline(report, context));
            WriteFeatures(diagnostics, report, context, FeatureStatus.Approximated, "approximated");
            WriteFeatures(diagnostics, report, context, FeatureStatus.Unsupported, "unsupported");

            // The gaps first, then what was handled — and only for a diagnose, because FS-09 §3
            // records `rendered` "only in diagnose mode" and a convert-mode report therefore
            // carries none to print. The mode test is not merely an optimisation: it is what keeps
            // the promise that a conversion prints no features-rendered line even if some later
            // stage recorded one by mistake. FS-10 OPEN-14 (d) carries the rule §6 does not state.
            if (report.Mode == ReportMode.Diagnose)
            {
                WriteFeatures(diagnostics, report, context, FeatureStatus.Rendered, "rendered");
            }

            WriteFonts(diagnostics, report, context);
        }

        WriteWarnings(diagnostics, report, context);
        WriteExit(diagnostics, report, context);
    }

    /// <summary>
    /// §6's first line, in the shape the report's own mode admits.
    /// </summary>
    private static string Headline(CompatibilityReport report, SummaryContext context)
    {
        string engine = $"{EngineInfo.Name} {report.Engine.Version}";
        string milliseconds = report.Timings.TotalMs.ToString("F0", CultureInfo.InvariantCulture);

        if (report.Mode == ReportMode.Diagnose)
        {
            string input = report.Input.FileName ?? StandardInput;
            return $"{engine} diagnose {input} ({Count(report.Sheets.Count, "sheet")}, {milliseconds} ms)";
        }

        // The arrow's operand is what the run produced — §6's own example names `invoice.pdf` where
        // the report's `input.fileName` is `invoice.xlsx`. The input's name is the fallback and not
        // the value: FS-10 §2 makes `-o` required, so a conversion always has a destination, and
        // this branch is what an unrouted report gets rather than a case a command line can reach.
        string output = Destination(context.OutputPath) ?? report.Input.FileName ?? StandardInput;
        return $"{engine} {context.Glyphs.Arrow} {output} "
            + $"({Count(report.PageCount, "page")}, {milliseconds} ms)";
    }

    /// <summary>
    /// How the headline names a destination: the path, or the token FS-10 §2 gives the stream.
    /// </summary>
    private static string? Destination(string? path) => path switch
    {
        null => null,
        CliGrammar.StreamToken => StandardOutput,
        _ => path,
    };

    private static void WriteFeatures(
        TextWriter diagnostics,
        CompatibilityReport report,
        SummaryContext context,
        FeatureStatus status,
        string word)
    {
        // `skipped` is the one status no caller passes, and deliberately: FS-09 §3 defines it as
        // "intentionally outside conversion semantics (not a fidelity gap)", so it is neither a gap
        // §6 lists nor something the file was found to contain and handle. It is in the report,
        // which is where a reader who wants everything looks.
        FeatureEntry[] entries = [.. report.Features.Where(entry => entry.Status == status)];

        // Throws rather than falling through, because the marker for a status is the whole of what
        // distinguishes these lines and a silent default would give `skipped` one of the others'.
        string marker = status switch
        {
            FeatureStatus.Approximated => context.Glyphs.Approximated,
            FeatureStatus.Unsupported => context.Glyphs.Unsupported,
            FeatureStatus.Rendered => context.Glyphs.Rendered,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

        foreach (FeatureEntry entry in Shown(entries, context))
        {
            string count = entry.Count.ToString(CultureInfo.InvariantCulture);
            diagnostics.WriteLine(
                $"  {marker} {count} {word}: {Describe(entry, context)}{At(entry, context)}");
        }

        WriteTail(diagnostics, Dropped(entries, context), word + " finding(s)");
    }

    private static void WriteFonts(
        TextWriter diagnostics,
        CompatibilityReport report,
        SummaryContext context)
    {
        IReadOnlyList<FontSubstitution> substitutions = report.Fonts.Substitutions;

        foreach (FontSubstitution substitution in Shown(substitutions, context))
        {
            diagnostics.WriteLine(
                $"  {context.Glyphs.Attention} fonts: '{substitution.Requested}' "
                + $"{context.Glyphs.Arrow} '{substitution.Used}' ({substitution.Reason.ToToken()})");
        }

        WriteTail(diagnostics, Dropped(substitutions, context), "font substitution(s)");
    }

    /// <summary>
    /// The warnings, in the report's FS-09 §6 order — every one of them, or only the errors when
    /// FS-10 §6's <c>--quiet</c> is in force.
    /// </summary>
    /// <remarks>
    /// Severity is a <em>filter</em> here and nowhere else. FS-09 §4 reads it too, but as a floor
    /// rather than a filter — an <c>info</c> warning stays in the array, stays sorted by §6 and is
    /// printed by this line, and what it does not do is move the verdict. The two readings are
    /// independent, which is what lets <c>--quiet</c> be a display flag rather than a semantic one:
    /// the verdict below is computed from the report and is unaffected by what this prints, and
    /// this line's set is unaffected by which entries the floor admitted.
    /// </remarks>
    private static void WriteWarnings(
        TextWriter diagnostics,
        CompatibilityReport report,
        SummaryContext context)
    {
        if (context.Verbosity.Quiet)
        {
            // Uncapped, and that is what keeps "errors only plus the verdict" literally true: the
            // cap's tail line ("+ N more …") is not itself an error, so a capped quiet run would
            // print one line past the promise — and it would do it by silently dropping errors,
            // which are the one thing --quiet was asked to keep. There is no cap to relieve here
            // either: a run with more than MaxRows error-severity warnings has already failed, and
            // its errors are the whole of what a script wants logged.
            foreach (ReportWarning fatal in report.Warnings.Where(
                static warning => warning.Severity == WarningSeverity.Error))
            {
                WriteWarning(diagnostics, context, fatal);
            }

            return;
        }

        foreach (ReportWarning warning in Shown(report.Warnings, context))
        {
            WriteWarning(diagnostics, context, warning);
        }

        WriteTail(diagnostics, Dropped(report.Warnings, context), "warning(s)");
    }

    private static void WriteWarning(
        TextWriter diagnostics,
        SummaryContext context,
        ReportWarning warning) =>
        diagnostics.WriteLine(
            $"  {context.Glyphs.Attention} {warning.Code} {Where(warning.Location)}{warning.Message}");

    /// <summary>§6's last line: the verdict, the report file, and where the codes are documented.</summary>
    private static void WriteExit(
        TextWriter diagnostics,
        CompatibilityReport report,
        SummaryContext context)
    {
        string exit = report.Result.ExitCode.ToString(CultureInfo.InvariantCulture);
        string separator = context.Glyphs.Separator;
        string full = context.ReportPath is null
            ? string.Empty
            : $" {separator} full report: {context.ReportPath}";

        diagnostics.WriteLine($"  exit {exit}{full} {separator} docs: {DocsLink}");
    }

    /// <summary>
    /// The rows that reach stderr: every one under <c>--verbose</c>, the first
    /// <see cref="MaxRows"/> otherwise.
    /// </summary>
    private static IEnumerable<T> Shown<T>(IReadOnlyList<T> rows, SummaryContext context) =>
        context.Verbosity.Verbose ? rows : rows.Take(MaxRows);

    /// <summary>How many rows the <see cref="MaxRows"/> cap left out of a list.</summary>
    private static int Dropped<T>(IReadOnlyList<T> rows, SummaryContext context) =>
        context.Verbosity.Verbose ? 0 : Math.Max(0, rows.Count - MaxRows);

    private static void WriteTail(TextWriter diagnostics, int more, string what)
    {
        if (more > 0)
        {
            diagnostics.WriteLine(
                $"    + {more.ToString(CultureInfo.InvariantCulture)} more {what} (see report)");
        }
    }

    /// <summary>
    /// A count and its noun, pluralised — §6's <c>(7 pages, 262 ms)</c>.
    /// </summary>
    /// <remarks>
    /// §6 prints one example and states no rule for a count of one, so the rule is English's: the
    /// example's own bytes for every count above one, and the singular where "1 pages" would
    /// otherwise be. Both nouns this is used with are regular.
    /// </remarks>
    private static string Count(int count, string noun) =>
        $"{count.ToString(CultureInfo.InvariantCulture)} {noun}{(count == 1 ? string.Empty : "s")}";

    /// <summary>
    /// What an entry says: the first sentence of its detail — the rule that fired — or all of it
    /// under <c>--verbose</c>; or its feature id when the entry carries no detail, which FS-09 §2
    /// allows.
    /// </summary>
    private static string Describe(FeatureEntry entry, SummaryContext context)
    {
        if (entry.Detail is not { Length: > 0 } detail)
        {
            return entry.Id;
        }

        if (context.Verbosity.Verbose)
        {
            return detail;
        }

        int stop = detail.IndexOf(". ", StringComparison.Ordinal);
        return stop < 0 ? detail : detail[..(stop + 1)];
    }

    /// <summary>
    /// An entry's locations, as §6 writes them after the detail: the first one, or all of them
    /// under <c>--verbose</c> — the "per-location lines the one-screen form truncates".
    /// </summary>
    private static string At(FeatureEntry entry, SummaryContext context)
    {
        if (entry.Locations.Count == 0)
        {
            return string.Empty;
        }

        if (!context.Verbosity.Verbose)
        {
            return $" [{TextWarnings.DescribeLocation(entry.Locations[0])}]";
        }

        string all = string.Join(", ", entry.Locations.Select(TextWarnings.DescribeLocation));

        // The report's own flag, not a count comparison: FS-09 §6 caps an entry at 20 locations and
        // records that it did, so "and more" is something the report says rather than something
        // this infers from a length.
        return $" [{all}{(entry.LocationsTruncated ? ", ..." : string.Empty)}]";
    }

    /// <summary>A warning's location, as a prefix, or nothing for a workbook-wide one.</summary>
    private static string Where(ReportLocation? location) =>
        location is null ? string.Empty : $"[{TextWarnings.DescribeLocation(location)}] ";
}
