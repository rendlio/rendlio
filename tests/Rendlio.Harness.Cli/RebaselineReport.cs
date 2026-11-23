using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rendlio.Harness.Cli;

/// <summary>
/// One changed file of a re-baseline diff, as it reaches the reviewers of FS-13 §2.4 step 4.
/// </summary>
/// <param name="Id">The corpus id, which FS-13 §1.1 makes the entry directory's name.</param>
/// <param name="Band">
/// The RUBRIC §6 band the oracle-vs-oracle diff gave the file — old build as "oracle", new build as
/// "candidate". <strong>One band, not two.</strong> §2.4 step 3 runs the §3 pipeline once over the
/// pair, so the file has exactly one verdict; the old build's band against itself is <c>A</c> by
/// construction, and no other measurement of it exists to put beside this one. What the two builds
/// are is in the document header.
/// </param>
/// <param name="Criticals">How many CRITICAL findings, so the shape is legible without the list.</param>
/// <param name="Majors">How many MAJOR findings.</param>
/// <param name="Minors">How many MINOR findings.</param>
/// <param name="WorstFindings">
/// Up to ten findings, CRITICAL &gt; MAJOR &gt; MINOR then by page — FS-13 §3 step 6's own ordering,
/// computed by the same code that orders a <c>score.json</c>'s.
/// </param>
/// <param name="Classification">
/// FS-13 §2.4 step 4's verdict for this file: <c>excel-change</c> or <c>rig-fault</c>. Always null
/// when written.
/// </param>
/// <param name="Reviewer">Who classified it. Always null when written.</param>
/// <param name="ClassifiedOn">The date they did. Always null when written.</param>
/// <param name="Note">What they concluded, in one clause. Always null when written.</param>
/// <remarks>
/// The four trailing fields are FS-13 §2.4 step 4 and they are written empty on purpose, the same
/// rule <see cref="Rendlio.Harness.Pipeline.AdjudicationCandidate"/> follows: the harness measures,
/// and a human decides whether a changed file is Excel's own rendering change — accept the new
/// baseline — or a rig fault to be fixed and re-exported. A field the harness filled in would be an
/// automated classification wearing a reviewer's name, and §2.4 step 4 gives the harness no rule to
/// make one with.
/// </remarks>
internal sealed record RebaselineReviewRow(
    string Id,
    char Band,
    int Criticals,
    int Majors,
    int Minors,
    IReadOnlyList<RebaselineFinding> WorstFindings,
    string? Classification,
    string? Reviewer,
    string? ClassifiedOn,
    string? Note);

/// <summary>One finding of a re-baseline diff, in the shape a review row carries it.</summary>
/// <param name="Severity">RUBRIC §3's band for <paramref name="Code"/>.</param>
/// <param name="Code">A member of FS-13 §3.1's closed set.</param>
/// <param name="Page">The 1-based page, or null for a finding about the whole file.</param>
/// <param name="Detail">What was measured.</param>
internal sealed record RebaselineFinding(string Severity, string Code, int? Page, string Detail);

/// <summary>
/// One corpus file the two trees do not both hold — a re-export that has not finished, seen from
/// the diff's side.
/// </summary>
/// <param name="Id">The corpus id.</param>
/// <param name="PresentIn">The baseline directory that holds it.</param>
/// <param name="MissingFrom">The one that does not.</param>
internal sealed record RebaselineUnpairedFile(string Id, string PresentIn, string MissingFrom);

/// <summary>
/// FS-13 §2.4 step 2's retention rule applied to the trees on disk: which are kept, which may go.
/// </summary>
/// <param name="Keep">How many builds §2.4 step 2 retains.</param>
/// <param name="Retained">The trees inside the window, newest first.</param>
/// <param name="Droppable">
/// The trees outside it that this run is willing to name — never the pinned build, and never either
/// side of the diff being reviewed.
/// </param>
/// <param name="Withheld">
/// Trees outside the window that were <em>not</em> proposed, each with the reason. A pinned build
/// listed as droppable is a rig fault rather than an instruction (FS-13 §2.3 pins exactly one
/// current build), and proposing the deletion of a tree this very review is reading would be worse.
/// </param>
internal sealed record RebaselineRetention(
    int Keep,
    IReadOnlyList<string> Retained,
    IReadOnlyList<string> Droppable,
    IReadOnlyList<string> Withheld);

/// <summary>
/// The human-review report FS-13 §2.4 step 3 produces: every file the oracle-vs-oracle diff found
/// worse than band A, and the two classification outcomes step 4 asks a reviewer to choose between.
/// </summary>
/// <param name="SchemaVersion">Schema version of this document. <c>1</c>.</param>
/// <param name="OldBuild">The retiring baseline, <c>&lt;build&gt;-&lt;channelCode&gt;</c>.</param>
/// <param name="NewBuild">The proposed baseline, in the same form.</param>
/// <param name="FilesCompared">How many ids both trees hold and the pipeline measured.</param>
/// <param name="ReviewRequired">
/// How many of those came out worse than band A — HRN011's <c>{n}</c>, and the length of
/// <paramref name="Review"/>.
/// </param>
/// <param name="Unchanged">How many came out band A and are therefore not a reviewer's problem.</param>
/// <param name="Protocol">The step-4 protocol the empty classification fields are waiting on.</param>
/// <param name="Classifications">The two outcomes §2.4 step 4 defines, in the FS's order.</param>
/// <param name="Review">One row per changed file, ordinal by id.</param>
/// <param name="Unpaired">Ids only one of the two trees holds, ordinal by id.</param>
/// <param name="Retention">§2.4 step 2's retention state over the oracle root.</param>
/// <param name="PinMove">What the operator must do to the config once the review is complete.</param>
internal sealed record RebaselineReport(
    int SchemaVersion,
    string OldBuild,
    string NewBuild,
    int FilesCompared,
    int ReviewRequired,
    int Unchanged,
    string Protocol,
    IReadOnlyList<string> Classifications,
    IReadOnlyList<RebaselineReviewRow> Review,
    IReadOnlyList<RebaselineUnpairedFile> Unpaired,
    RebaselineRetention Retention,
    string PinMove);

/// <summary>
/// Source-generated serialization for the re-baseline review report.
/// </summary>
/// <remarks>
/// Source generation rather than reflection, for <see cref="HarnessReports"/>' reason: the emitted
/// property set is fixed at compile time, so a field disappearing from a document its readers rely
/// on is a compile-time change rather than a silent one.
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(RebaselineReport))]
internal sealed partial class RebaselineReportJson : JsonSerializerContext
{
    /// <summary>The single configured instance.</summary>
    internal static RebaselineReportJson Context => Default;
}

/// <summary>
/// Renders the FS-13 §2.4 step 3 review report in its two forms.
/// </summary>
/// <remarks>
/// <para><strong>Two forms, because it has two readers.</strong> The JSON is what a later gate and
/// the scoreboard's re-baseline row read; the Markdown is what the reviewers of step 4 actually open,
/// and it is the document their classification is written into before the log entry is drawn from it.
/// Both are rendered from one record, so the two cannot disagree about what the diff found.</para>
/// <para><strong>No timestamp, LF, no BOM</strong> — <see cref="HarnessReports"/>' rule, for its
/// reason: this project contains no clock, and two runs over two trees have to produce identical
/// bytes so that a reviewer can diff a re-run against the run they were reading.</para>
/// </remarks>
internal static class RebaselineReports
{
    /// <summary>Schema version of the machine-readable report.</summary>
    internal const int SchemaVersion = 1;

    /// <summary>The machine-readable form's file name.</summary>
    internal const string JsonFileName = "review.json";

    /// <summary>The human-readable form's file name.</summary>
    internal const string MarkdownFileName = "review.md";

    /// <summary>The directory under <c>paths.runs</c> a re-baseline writes into.</summary>
    /// <remarks>
    /// Beside <c>runs/text-extractions/</c>, and for the same reason it is not under an engine
    /// version: FS-13 §1.2 keys <c>runs/&lt;engineVersion&gt;/</c> on the engine that produced the
    /// candidate, and a re-baseline has no engine — both sides are Excel.
    /// </remarks>
    internal const string DirectoryName = "rebaseline";

    /// <summary>FS-13 §2.4 step 4 (a): Excel's own rendering changed; accept the new baseline.</summary>
    internal const string ExcelChange = "excel-change";

    /// <summary>FS-13 §2.4 step 4 (b): the rig was at fault; fix it and re-export.</summary>
    internal const string RigFault = "rig-fault";

    /// <summary>The protocol the empty classification fields are waiting on.</summary>
    internal const string Protocol =
        "reviewers classify each changed file as " + ExcelChange + " (accept the new baseline, note "
            + "it in " + RebaselineLog.RelativePath + ") or " + RigFault + " (fix and re-export); the "
            + "harness measures and classifies nothing (FS-13 §2.4 step 4)";

    /// <summary>The two outcomes FS-13 §2.4 step 4 defines, in the FS's order.</summary>
    internal static readonly string[] Classifications = [ExcelChange, RigFault];

    /// <summary>The run directory for one comparison, under the configured <c>paths.runs</c>.</summary>
    /// <param name="runsRoot">Absolute path of <c>paths.runs</c>.</param>
    /// <param name="oldBuild">The retiring baseline's directory name.</param>
    /// <param name="newBuild">The proposed baseline's directory name.</param>
    /// <returns>The absolute directory.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// <c>&lt;old&gt;__&lt;new&gt;</c>. Two underscores rather than a dash or a dot, because a
    /// baseline directory name carries both of those and neither could be read back out; an
    /// underscore appears in neither half (FS-13 §2.3 makes a build digits and dots and a channel
    /// code letters and digits), so the join is reversible.
    /// </remarks>
    internal static string Directory(string runsRoot, string oldBuild, string newBuild)
    {
        ArgumentNullException.ThrowIfNull(runsRoot);
        ArgumentNullException.ThrowIfNull(oldBuild);
        ArgumentNullException.ThrowIfNull(newBuild);

        return Path.Combine(runsRoot, DirectoryName, oldBuild + "__" + newBuild);
    }

    /// <summary>Renders the machine-readable form.</summary>
    /// <param name="report">The report.</param>
    /// <returns>Indented JSON, LF endings, one trailing newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    internal static string RenderJson(RebaselineReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return JsonSerializer
                .Serialize(report, RebaselineReportJson.Context.RebaselineReport)
                .Replace("\r\n", "\n", StringComparison.Ordinal)
            + "\n";
    }

    /// <summary>Renders the human-readable form.</summary>
    /// <param name="report">The report.</param>
    /// <returns>Markdown, LF endings, one trailing newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    /// <remarks>
    /// The reviewers' own copy. It states the two outcomes and leaves a column for each of them
    /// rather than describing the protocol and hoping — a report whose classification column is not
    /// there is one whose verdicts end up in a chat window.
    /// </remarks>
    internal static string RenderMarkdown(RebaselineReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var text = new StringBuilder();
        text.Append("# Re-baseline review — ").Append(report.OldBuild).Append(" → ")
            .Append(report.NewBuild).Append('\n');
        text.Append('\n');
        text.Append("FS-13 §2.4 step 3's oracle-vs-oracle diff. The old build is the \"oracle\" and the ")
            .Append("new build is the \"candidate\"; step 1 does not run, because neither side is a ")
            .Append("render.\n");
        text.Append('\n');
        text.Append("| Files compared | Review required | Unchanged (band A) |\n");
        text.Append("|---|---|---|\n");
        text.Append("| ").Append(Number(report.FilesCompared)).Append(" | ")
            .Append(Number(report.ReviewRequired)).Append(" | ").Append(Number(report.Unchanged))
            .Append(" |\n");
        text.Append('\n');
        text.Append("## Files to review\n");
        text.Append('\n');

        if (report.Review.Count == 0)
        {
            text.Append("None: every file compared came out band A. FS-13 §2.4 step 3 sends only the ")
                .Append("files worse than band A to review.\n");
        }
        else
        {
            text.Append("`Classification` is ").Append(ExcelChange).Append(" or ").Append(RigFault)
                .Append(" — FS-13 §2.4 step 4. The harness leaves the last four columns empty: it ")
                .Append("measures, and a person decides which of the two a change is.\n");
            text.Append('\n');
            text.Append("| Id | Band | CRITICAL | MAJOR | MINOR | Worst findings | Classification | ")
                .Append("Reviewer | Classified on | Note |\n");
            text.Append("|---|---|---|---|---|---|---|---|---|---|\n");

            foreach (RebaselineReviewRow row in report.Review)
            {
                text.Append("| ").Append(row.Id)
                    .Append(" | ").Append(row.Band)
                    .Append(" | ").Append(Number(row.Criticals))
                    .Append(" | ").Append(Number(row.Majors))
                    .Append(" | ").Append(Number(row.Minors))
                    .Append(" | ").Append(Worst(row.WorstFindings))
                    .Append(" | ").Append(Cell(row.Classification))
                    .Append(" | ").Append(Cell(row.Reviewer))
                    .Append(" | ").Append(Cell(row.ClassifiedOn))
                    .Append(" | ").Append(Cell(row.Note))
                    .Append(" |\n");
            }
        }

        if (report.Unpaired.Count > 0)
        {
            text.Append('\n');
            text.Append("## Files only one tree holds\n");
            text.Append('\n');
            text.Append("FS-13 §2.4 step 2 re-exports the **full** corpus under the new build, so a ")
                .Append("file only one tree holds is a re-export that has not finished. Nothing ")
                .Append("below was measured.\n");
            text.Append('\n');
            text.Append("| Id | Present in | Missing from |\n");
            text.Append("|---|---|---|\n");

            foreach (RebaselineUnpairedFile file in report.Unpaired)
            {
                text.Append("| ").Append(file.Id).Append(" | ").Append(file.PresentIn).Append(" | ")
                    .Append(file.MissingFrom).Append(" |\n");
            }
        }

        text.Append('\n');
        text.Append("## Retention (FS-13 §2.4 step 2)\n");
        text.Append('\n');
        text.Append("The last ").Append(Number(report.Retention.Keep))
            .Append(" builds are kept. Retained: ").Append(List(report.Retention.Retained))
            .Append(".\n");
        text.Append('\n');
        text.Append("May be pruned: ").Append(List(report.Retention.Droppable)).Append(".\n");

        foreach (string withheld in report.Retention.Withheld)
        {
            text.Append('\n');
            text.Append("Not proposed: ").Append(withheld).Append('\n');
        }

        text.Append('\n');
        text.Append("## After the review\n");
        text.Append('\n');
        text.Append(report.PinMove).Append('\n');

        return text.ToString();
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string List(IReadOnlyList<string> values) =>
        values.Count == 0 ? "none" : string.Join(", ", values);

    /// <summary>An unfilled reviewer cell. Never blank: a blank cell reads as a table that ran out.</summary>
    private static string Cell(string? value) => value ?? "&mdash;";

    /// <summary>
    /// The worst findings in one table cell, code and page only.
    /// </summary>
    /// <remarks>
    /// The details are in the JSON beside it. A cell carrying them would wrap a Markdown table into
    /// unreadability, and the reviewer opening this document is deciding which files to look at
    /// rather than reading measurements off a page.
    /// </remarks>
    private static string Worst(IReadOnlyList<RebaselineFinding> findings) =>
        findings.Count == 0
            ? "&mdash;"
            : string.Join(
                ", ",
                findings.Select(finding =>
                    finding.Page is { } page
                        ? finding.Code + " p" + page.ToString(CultureInfo.InvariantCulture)
                        : finding.Code));
}
