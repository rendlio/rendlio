using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Harness.Cli;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.OracleRunner;

/// <summary>One workbook to export, with everywhere it is read from and written to.</summary>
/// <param name="Id">The corpus id, which FS-13 §1.1 makes the entry directory's name.</param>
/// <param name="RelativePath"><c>&lt;tier&gt;/&lt;id&gt;</c> — how a diagnostic names the entry.</param>
/// <param name="WorkbookPath">Absolute path of <c>workbook.xlsx</c>.</param>
/// <param name="PdfPath">Absolute path of <c>&lt;id&gt;.pdf</c> in the §2.3 tree.</param>
/// <param name="SidecarPath">Absolute path of <c>&lt;id&gt;.oracle.json</c> beside it.</param>
internal sealed record ExportItem(
    string Id,
    string RelativePath,
    string WorkbookPath,
    string PdfPath,
    string SidecarPath);

/// <summary>What a whole export run did.</summary>
/// <param name="Exported">Ids whose PDF and sidecar were written, in queue order.</param>
/// <param name="Failed">Ids that took HRN001, in queue order.</param>
/// <param name="Diagnostics">Every HRN occurrence, in the order it happened.</param>
/// <param name="Abandoned">
/// Null when the whole queue was attempted; otherwise why the run stopped before the end of it.
/// <para>An id in neither <paramref name="Exported"/> nor <paramref name="Failed"/> is one the run
/// never reached, and the caller knows which those are because it holds the queue. They are
/// deliberately not counted as anything: FS-13 §1.8 defines a refusal as Excel declining a file,
/// and a rig that stopped answering declined nothing. Recording them as refusals is the defect this
/// member exists to make unrepresentable — one Excel death published 607 of them (RE-1278).</para>
/// </param>
internal sealed record ExportRunResult(
    IReadOnlyList<string> Exported,
    IReadOnlyList<string> Failed,
    IReadOnlyList<HarnessDiagnostic> Diagnostics,
    string? Abandoned)
{
    /// <summary>
    /// Exported ids Excel gave no page count per sheet for. Their PDF stands; only the sheet-by-sheet
    /// comparison has nothing to go by, and that looks like any other sidecar unless it is said.
    /// </summary>
    internal IReadOnlyList<string> WithoutSheetPages { get; init; } = [];

    /// <summary>What else a person has to know about single files, one line each, with the id in front.</summary>
    internal IReadOnlyList<string> Remarks { get; init; } = [];
}

/// <summary>
/// FS-13 §2.2 rule 1's operating loop: one workbook at a time, 300 s per file, on timeout kill
/// <c>EXCEL.EXE</c>, retry once, then record HRN001 and continue.
/// </summary>
/// <remarks>
/// <para><strong>Nothing here knows what Excel is.</strong> The rig arrives as
/// <see cref="IOracleRig"/>, so the whole of rule 1 — which failures retry, which do not, when the
/// host is killed, what a second failure records, and that the run <em>continues</em> — is exercised
/// on either operating system against a fake. That last clause is the one worth having a test for:
/// a runner that stopped at the first bad workbook would turn one corrupt corpus file into a corpus
/// with no oracles at all, and a rig session costs a day to repeat.</para>
/// <para><strong>Retry means a hang, not a refusal.</strong> §2.2 rule 1 attaches the retry to a
/// timeout, and HRN001's own "When" column reads "Excel COM export throws <em>or times out
/// twice</em>". A workbook Excel refuses to open refuses identically the second time; retrying it
/// would spend another 300 s to learn nothing, twice per file, across a corpus.</para>
/// <para><strong>A rig that died is retried, and that is not an exception to the clause above.</strong>
/// §2.2's amendment of 2026-12-09 (RE-1487) separates the two things that used to arrive as one:
/// Excel declining a workbook, and the COM server no longer being there. A refusal is an answer
/// about the file and is recorded; a death is an answer about nothing, so the rig is rebuilt and
/// the file gets exactly one more attempt against the fresh instance — the same shape the timeout
/// arm has, for the same reason. What made this worth a change rather than a comment is what the
/// old behaviour published: the first death made every later attempt throw
/// <c>RPC_S_SERVER_UNAVAILABLE</c>, each was read as a refusal, and one run recorded 607 files of a
/// web crawl as declined by an Excel that had not been running since the 1,392nd of them.</para>
/// <para><strong>The run stops rather than inventing outcomes it does not have.</strong> Two
/// conditions end it: a rig that will not restart, and a fresh instance that dies on the same file
/// the old one died on. Both mean no later attempt can produce an answer, and both leave
/// <see cref="ExportRunResult.Abandoned"/> set with the rest of the queue counted as nothing at
/// all. Everything exported up to that point stands — the PDFs and sidecars are already on disk,
/// and they are what a rig session is for.</para>
/// <para><strong>The sidecar is written last and only on success.</strong> A sidecar beside a PDF is
/// what makes the pair a baseline (§2.2 rule 3), so writing one for an export that did not happen
/// would make the backlog report the file as done forever.</para>
/// <para><strong>A v2 sidecar's two new members come from two different places, and only one of
/// them is per-file.</strong> <c>sheetPages</c> is read from the workbook the rig has just exported
/// (<see cref="IOracleRig.LastSheetPages"/>); <c>regional</c> is a property of the machine, read
/// once per run with the font list and the palette, for the reason <see cref="RigState"/> gives. A
/// rig that could not answer the per-sheet question writes a v1 sidecar rather than a v2 with an
/// empty list — the export still produced a baseline, and FS-13 §3 step 3 says what a baseline with
/// no per-sheet reading costs.</para>
/// </remarks>
internal static partial class ExportRun
{
    /// <summary>
    /// Exports a queue.
    /// </summary>
    /// <param name="queue">The items, in the order they are exported.</param>
    /// <param name="rig">The Excel edge.</param>
    /// <param name="baseline">The §2.3 build and channel these exports are attributed to.</param>
    /// <param name="clock">Where <c>exportedAtUtc</c> comes from.</param>
    /// <param name="timeout">The per-file budget; <see cref="PinnedExportSettings.Timeout"/> is the FS's.</param>
    /// <param name="machine">
    /// The name the sidecars carry for the machine, or null for the computer's own (<c>oracle.machine</c>).
    /// </param>
    /// <param name="turn">
    /// How long this run may go on taking files, or null for the whole queue. No file is started after
    /// it, and the ones left are simply not exported yet: the next run queues them.
    /// </param>
    /// <returns>What was exported, what failed, and every diagnostic.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is not positive.</exception>
    internal static ExportRunResult Execute(
        IReadOnlyList<ExportItem> queue,
        IOracleRig rig,
        OracleBaseline baseline,
        TimeProvider clock,
        TimeSpan timeout,
        string? machine = null,
        TimeSpan? turn = null)
    {
        ArgumentNullException.ThrowIfNull(queue);
        ArgumentNullException.ThrowIfNull(rig);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        var exported = new List<string>();
        var failed = new List<string>();
        var diagnostics = new List<HarnessDiagnostic>();
        var uncounted = new List<string>();
        var remarks = new List<string>();
        string? abandoned = null;
        long started = clock.GetTimestamp();

        foreach (ExportItem item in queue)
        {
            if (turn is { } limit && clock.GetElapsedTime(started) >= limit)
            {
                break;
            }

            Failure? failure = ExportOne(item, rig, baseline, clock, timeout, machine, remarks, out abandoned);

            // Before the failure is read, because the two are exclusive and this one is not about
            // the item: the rig is gone, so this item is as unmeasured as the ones behind it in the
            // queue and belongs in neither list.
            if (abandoned is not null)
            {
                break;
            }

            if (failure is null)
            {
                exported.Add(item.Id);
                if (rig.LastSheetPages is null)
                {
                    uncounted.Add(item.Id);
                }

                continue;
            }

            failed.Add(item.Id);
            diagnostics.Add(Hrn.ExportFailed(item.Id, failure.Reason));
            if (failure.Answer is { } answer)
            {
                Remember(item, answer, remarks);
            }
        }

        return new ExportRunResult(exported, failed, diagnostics, abandoned)
        {
            WithoutSheetPages = uncounted,
            Remarks = remarks,
        };
    }

    /// <summary>Why a workbook has no PDF.</summary>
    /// <param name="Reason">The whole of it, for HRN001.</param>
    /// <param name="Answer">
    /// What Excel said about the workbook, or null when it said nothing: a time-out, a folder that cannot
    /// be written, a rig that failed. Only an answer is remembered, because only an answer is the same the
    /// next time.
    /// </param>
    private sealed record Failure(string Reason, string? Answer = null);

    /// <summary>Leaves Excel's answer where the PDF would have stood (FS-13 §2.2 rule 6).</summary>
    /// <remarks>
    /// The answer goes into a table that is published, and Excel likes to quote the whole path of the file.
    /// So the folders are taken out of it here, where it is written, and not where it is read.
    /// </remarks>
    private static void Remember(ExportItem item, string answer, List<string> remarks)
    {
        try
        {
            File.WriteAllText(Refusal(item), Folder().Replace(answer, string.Empty) + "\n");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            remarks.Add(item.Id + ": Excel's answer could not be written beside the exports, so the next run"
                + " asks for the file again. " + OneLine(ex.Message));
        }
    }

    // A drive or a share, and everything up to the last separator before a quote or the end.
    [GeneratedRegex("(?:(?<![A-Za-z])[A-Za-z]:|(?<!:)[\\\\/]{2}[^\\\\/'\"]+)[\\\\/](?:[^\\\\/'\":*?<>|]+[\\\\/])*", RegexOptions.CultureInvariant)]
    private static partial Regex Folder();

    /// <summary>Where the note about a workbook Excel would not export goes.</summary>
    private static string Refusal(ExportItem item) =>
        Path.Combine(
            Path.GetDirectoryName(item.SidecarPath) ?? ".",
            item.Id + OracleRecord.RefusedSuffix);

    /// <summary>
    /// Exports one workbook under rule 1's retry policy.
    /// </summary>
    /// <param name="item">The workbook, and everywhere it goes.</param>
    /// <param name="rig">The Excel edge.</param>
    /// <param name="baseline">What the sidecar attributes the export to.</param>
    /// <param name="clock">Where <c>exportedAtUtc</c> comes from.</param>
    /// <param name="timeout">The per-attempt budget.</param>
    /// <param name="machine">The name the sidecar carries for the machine, or null for its own.</param>
    /// <param name="remarks">Where a line about an export that stands goes.</param>
    /// <param name="abandoned">
    /// Set when the rig can no longer answer for any file and the run is to stop — never set for
    /// anything this workbook did.
    /// </param>
    /// <returns>Null on success, otherwise why there is no PDF.</returns>
    private static Failure? ExportOne(
        ExportItem item,
        IOracleRig rig,
        OracleBaseline baseline,
        TimeProvider clock,
        TimeSpan timeout,
        string? machine,
        List<string> remarks,
        out string? abandoned)
    {
        abandoned = null;
        var conditions = ExportConditions.Of(item.WorkbookPath);

        ExportAttempt first = Attempt(item, rig, conditions, timeout);
        if (first.Outcome == ExportOutcome.Exported)
        {
            return Stand(first);
        }

        if (first.Outcome is ExportOutcome.Failed or ExportOutcome.NoAnswer)
        {
            return new Failure(first.Detail, first.Outcome == ExportOutcome.Failed ? first.Detail : null);
        }

        // Timed out, or the instance died. Kill what is there and try once — neither is a verdict
        // about the workbook, and the FS says so by giving both a retry the refusal case does not
        // get. Which one it was is carried because it changes what a second failure means and how
        // this file's HRN001 has to read.
        bool lost = first.Outcome == ExportOutcome.RigLost;

        string? restart = rig.Restart();
        if (restart is not null)
        {
            // The end of the run either way, and it is the arm RE-1278's run never reached: an Excel
            // cannot be started is an Excel that will fail every remaining file identically, so
            // continuing would write one invented refusal per file left in the queue.
            abandoned = "the rig stopped at " + item.Id + " (" + Why(first, timeout)
                + ") and Excel could not be restarted — " + restart;
            return null;
        }

        ExportAttempt second = Attempt(item, rig, conditions, timeout);
        if (second.Outcome == ExportOutcome.Exported)
        {
            return Stand(second);
        }

        if (second.Outcome == ExportOutcome.RigLost)
        {
            // A fresh Excel died where the last one did. Whether this workbook kills Excel or the
            // machine is unwell, no later attempt is worth anything and neither answer is about any
            // file — so the run stops with what it has rather than charging the population for it.
            abandoned = "the rig stopped at " + item.Id + " (" + Why(first, timeout)
                + ") and a fresh Excel stopped the same way — " + second.Detail;
            return null;
        }

        if (second.Outcome == ExportOutcome.TimedOut)
        {
            // Killed again before moving on, whatever the second attempt was: an Excel that hung
            // twice still holds this workbook's handle, and the next file's attempt would inherit it.
            // A failure to restart here is not worth a second diagnostic — the next file's own
            // attempt finds a rig that will not restart and ends the run there.
            _ = rig.Restart();

            return new Failure(lost
                ? Why(first, timeout) + ", then timed out after " + Seconds(timeout)
                    + " on a fresh instance"
                : "timed out twice, " + Seconds(timeout)
                    + " each (FS-13 §2.2 rule 1: timeout, kill EXCEL.EXE, retry once)");
        }

        // Excel answered on the fresh instance, and what it said was no. That is a refusal of this
        // workbook however the first attempt ended, and it is the one path on which a lost rig
        // still produces an HRN001.
        return new Failure(
            lost ? Why(first, timeout) + ", then on a fresh instance: " + second.Detail : second.Detail,
            second.Outcome == ExportOutcome.Failed ? second.Detail : null);

        Failure? Stand(ExportAttempt attempt)
        {
            if (Record(item, rig, baseline, clock, machine, conditions.StoredValues) is { } unwritten)
            {
                return new Failure(unwritten);
            }

            if (attempt.Detail.Length > 0)
            {
                remarks.Add(item.Id + ": " + attempt.Detail + ".");
            }

            return null;
        }
    }

    /// <summary>How an attempt that was neither an export nor a refusal ended, in one clause.</summary>
    private static string Why(ExportAttempt attempt, TimeSpan timeout) =>
        attempt.Outcome == ExportOutcome.TimedOut
            ? "timed out after " + Seconds(timeout)
            : "Excel stopped answering — " + attempt.Detail;

    private static ExportAttempt Attempt(ExportItem item, IOracleRig rig, ExportConditions conditions, TimeSpan timeout)
    {
        // Cleared first, and this is the reason the sidecar can be trusted: ExportAsFixedFormat
        // leaves a partial file behind when it dies mid-write, and hashing whatever is on disk
        // afterwards would attribute a truncated PDF to a build. A destination that cannot be
        // cleared is a failure of this attempt rather than an exception out of the run.
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(item.PdfPath) ?? ".");
            File.Delete(item.PdfPath);
        }
        catch (IOException ex)
        {
            return new ExportAttempt(ExportOutcome.NoAnswer, OneLine(ex.Message));
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ExportAttempt(ExportOutcome.NoAnswer, OneLine(ex.Message));
        }

        ExportAttempt attempt = rig.Export(item.WorkbookPath, item.PdfPath, conditions, timeout);

        // Excel can return without throwing and without having written anything — a workbook with
        // nothing printable in it does exactly that. Treated as a failure rather than an export,
        // because the alternative is a sidecar recording the hash of a file that is not there.
        if (attempt.Outcome == ExportOutcome.Exported && !File.Exists(item.PdfPath))
        {
            return new ExportAttempt(
                ExportOutcome.NoAnswer,
                "ExportAsFixedFormat returned without writing " + Path.GetFileName(item.PdfPath));
        }

        return attempt;
    }

    /// <summary>Writes the sidecar for a completed export.</summary>
    /// <returns>Null on success, otherwise what HRN001 records.</returns>
    private static string? Record(
        ExportItem item,
        IOracleRig rig,
        OracleBaseline baseline,
        TimeProvider clock,
        string? machine,
        bool stored)
    {
        RigState state = rig.State;

        try
        {
            var record = new OracleRecord(
                item.Id,
                Sha256(item.WorkbookPath),
                baseline.Build,
                baseline.Channel,
                clock.GetUtcNow(),
                machine ?? state.MachineName,
                Sha256(item.PdfPath),
                state.FontListHash,
                state.ResolvedPaletteHash,
                rig.LastSheetPages,
                state.Regional,
                DateOnly.FromDateTime(clock.GetLocalNow().DateTime),
                stored);

            // No BOM and LF, like every other file this repo writes; File.WriteAllText would emit
            // the platform's newline for a string that already carries its own.
            File.WriteAllBytes(
                item.SidecarPath,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(record.ToJson()));
            return null;
        }
        catch (IOException ex)
        {
            return "the export succeeded but " + Path.GetFileName(item.SidecarPath)
                + " could not be written — " + OneLine(ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return "the export succeeded but " + Path.GetFileName(item.SidecarPath)
                + " could not be written — " + OneLine(ex.Message);
        }
    }

    private static string Sha256(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static string Seconds(TimeSpan timeout) =>
        timeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";

    private static string OneLine(string text) =>
        string.Join(
            ' ',
            text.Split(
                ['\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
