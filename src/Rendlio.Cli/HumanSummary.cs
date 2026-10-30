using System.Globalization;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Cli;

/// <summary>
/// FS-10 §6's one-screen stderr summary, printed at the end of every <c>convert</c> and every
/// <c>diagnose</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>It derives only from the report.</b> FS-09 §7 says so outright — "both derive purely from
/// this JSON — no side channels" — so this type takes a
/// <see cref="CompatibilityReport"/> and nothing else about the run. That is also what makes
/// FS-09 §5's privacy rule hold here for free: every string it prints came out of a report that
/// may not contain cell contents, so this summary cannot contain them either.
/// </para>
/// <para>
/// <b>Plain ASCII throughout</b>, which §6 admits as the fallback "when the console lacks Unicode".
/// It is the only form this build prints: a published apphost writes redirected stderr in the
/// console's OEM code page on Windows and UTF-8 on Linux (<c>docs/DEVELOPMENT.md</c> §6 row 5),
/// so §6's <c>~ ✘ ⚠ →  ·</c> would read correctly on one platform and as mojibake on the other. The
/// markers are the ASCII ones §6's own glyphs suggest: <c>~</c> for an approximation, <c>x</c> for
/// something unsupported, <c>!</c> for something to look at. FS-10 OPEN-2 owns the Windows console
/// question.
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
    /// is why the tail says how many were dropped and where to read them.
    /// </remarks>
    public const int MaxRows = 10;

    /// <summary>The documentation link §6's last line carries.</summary>
    public const string DocsLink = "rendlio.com/docs/report";

    /// <summary>
    /// Writes the summary.
    /// </summary>
    /// <param name="diagnostics">Where human text goes — stderr, per FS-10 §1.</param>
    /// <param name="report">The sealed report the summary describes.</param>
    /// <param name="reportPath">
    /// Where the report was written, for the last line's "full report" clause, or
    /// <see langword="null"/> when <c>--report</c> was not passed and there is no file to name.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="diagnostics"/> or <paramref name="report"/> is null.
    /// </exception>
    public static void Write(TextWriter diagnostics, CompatibilityReport report, string? reportPath)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(report);

        diagnostics.WriteLine(Headline(report));

        WriteFeatures(diagnostics, report, FeatureStatus.Approximated, "~", "approximated");
        WriteFeatures(diagnostics, report, FeatureStatus.Unsupported, "x", "unsupported");

        int moreFonts = Dropped(report.Fonts.Substitutions);
        foreach (FontSubstitution substitution in report.Fonts.Substitutions.Take(MaxRows))
        {
            diagnostics.WriteLine(
                $"  ! fonts: '{substitution.Requested}' -> '{substitution.Used}' "
                + $"({substitution.Reason.ToToken()})");
        }

        WriteTail(diagnostics, moreFonts, "font substitution(s)");

        int moreWarnings = Dropped(report.Warnings);
        foreach (ReportWarning warning in report.Warnings.Take(MaxRows))
        {
            diagnostics.WriteLine($"  ! {warning.Code} {Where(warning.Location)}{warning.Message}");
        }

        WriteTail(diagnostics, moreWarnings, "warning(s)");

        string exit = report.Result.ExitCode.ToString(CultureInfo.InvariantCulture);
        string full = reportPath is null ? string.Empty : $" | full report: {reportPath}";
        diagnostics.WriteLine($"  exit {exit}{full} | docs: {DocsLink}");
    }

    /// <summary>
    /// §6's first line, in the shape the report's own mode admits.
    /// </summary>
    private static string Headline(CompatibilityReport report)
    {
        string engine = $"{EngineInfo.Name} {report.Engine.Version}";
        string what = report.Input.FileName ?? "<stdin>";
        string milliseconds = report.Timings.TotalMs.ToString("F0", CultureInfo.InvariantCulture);

        if (report.Mode == ReportMode.Diagnose)
        {
            string sheets = report.Sheets.Count.ToString(CultureInfo.InvariantCulture);
            return $"{engine} diagnose {what} ({sheets} sheet(s), {milliseconds} ms)";
        }

        string pages = report.PageCount.ToString(CultureInfo.InvariantCulture);
        return $"{engine} -> {what} ({pages} page(s), {milliseconds} ms)";
    }

    private static void WriteFeatures(
        TextWriter diagnostics,
        CompatibilityReport report,
        FeatureStatus status,
        string marker,
        string word)
    {
        // `skipped` is deliberately absent: FS-09 §3 defines it as "intentionally outside
        // conversion semantics (not a fidelity gap)", and §6's summary lists the gaps. It is in the
        // report, which is where a reader who wants everything looks.
        FeatureEntry[] entries = [.. report.Features.Where(entry => entry.Status == status)];

        foreach (FeatureEntry entry in entries.Take(MaxRows))
        {
            string count = entry.Count.ToString(CultureInfo.InvariantCulture);
            diagnostics.WriteLine(
                $"  {marker} {count} {word}: {Describe(entry)}{At(entry)}");
        }

        WriteTail(diagnostics, Dropped(entries), word + " finding(s)");
    }

    private static void WriteTail(TextWriter diagnostics, int more, string what)
    {
        if (more > 0)
        {
            diagnostics.WriteLine(
                $"    + {more.ToString(CultureInfo.InvariantCulture)} more {what} (see report)");
        }
    }

    /// <summary>
    /// The first sentence of an entry's detail — the rule that fired — or its feature id when the
    /// entry carries none, which FS-09 §2 allows for a <c>rendered</c> or <c>skipped</c> entry.
    /// </summary>
    private static string Describe(FeatureEntry entry)
    {
        if (entry.Detail is not { Length: > 0 } detail)
        {
            return entry.Id;
        }

        int stop = detail.IndexOf(". ", StringComparison.Ordinal);
        return stop < 0 ? detail : detail[..(stop + 1)];
    }

    /// <summary>An entry's first location, as §6 writes one after the detail.</summary>
    private static string At(FeatureEntry entry) =>
        entry.Locations.Count == 0
            ? string.Empty
            : $" [{TextWarnings.DescribeLocation(entry.Locations[0])}]";

    /// <summary>A warning's location, as a prefix, or nothing for a workbook-wide one.</summary>
    private static string Where(ReportLocation? location) =>
        location is null ? string.Empty : $"[{TextWarnings.DescribeLocation(location)}] ";

    /// <summary>How many rows the <see cref="MaxRows"/> cap left out of a list.</summary>
    private static int Dropped<T>(IReadOnlyList<T> rows) => Math.Max(0, rows.Count - MaxRows);
}
