using System.Globalization;
using System.Security.Cryptography;
using System.Text;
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
internal sealed record ExportRunResult(
    IReadOnlyList<string> Exported,
    IReadOnlyList<string> Failed,
    IReadOnlyList<HarnessDiagnostic> Diagnostics);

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
internal static class ExportRun
{
    /// <summary>
    /// Exports a queue.
    /// </summary>
    /// <param name="queue">The items, in the order they are exported.</param>
    /// <param name="rig">The Excel edge.</param>
    /// <param name="baseline">The §2.3 build and channel these exports are attributed to.</param>
    /// <param name="clock">Where <c>exportedAtUtc</c> comes from.</param>
    /// <param name="timeout">The per-file budget; <see cref="PinnedExportSettings.Timeout"/> is the FS's.</param>
    /// <returns>What was exported, what failed, and every diagnostic.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is not positive.</exception>
    internal static ExportRunResult Execute(
        IReadOnlyList<ExportItem> queue,
        IOracleRig rig,
        OracleBaseline baseline,
        TimeProvider clock,
        TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(queue);
        ArgumentNullException.ThrowIfNull(rig);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        var exported = new List<string>();
        var failed = new List<string>();
        var diagnostics = new List<HarnessDiagnostic>();

        foreach (ExportItem item in queue)
        {
            string? failure = ExportOne(item, rig, baseline, clock, timeout);
            if (failure is null)
            {
                exported.Add(item.Id);
                continue;
            }

            failed.Add(item.Id);
            diagnostics.Add(Hrn.ExportFailed(item.Id, failure));
        }

        return new ExportRunResult(exported, failed, diagnostics);
    }

    /// <summary>
    /// Exports one workbook under rule 1's retry policy.
    /// </summary>
    /// <returns>Null on success, otherwise the <c>{comError}</c> HRN001 records.</returns>
    private static string? ExportOne(
        ExportItem item,
        IOracleRig rig,
        OracleBaseline baseline,
        TimeProvider clock,
        TimeSpan timeout)
    {
        ExportAttempt first = Attempt(item, rig, timeout);
        if (first.Outcome == ExportOutcome.Exported)
        {
            return Record(item, rig, baseline, clock);
        }

        if (first.Outcome == ExportOutcome.Failed)
        {
            return first.Detail;
        }

        // Timed out. Kill the host and try once — a hung Excel is not a verdict about the workbook,
        // and the FS says so by giving this case a retry the refusal case does not get.
        string? restart = rig.Restart();
        if (restart is not null)
        {
            return "timed out after " + Seconds(timeout) + " and Excel could not be restarted — "
                + restart;
        }

        ExportAttempt second = Attempt(item, rig, timeout);
        if (second.Outcome == ExportOutcome.Exported)
        {
            return Record(item, rig, baseline, clock);
        }

        if (second.Outcome == ExportOutcome.TimedOut)
        {
            // Killed again before moving on, whatever the second attempt was: an Excel that hung
            // twice still holds this workbook's handle, and the next file's attempt would inherit it.
            // A failure to restart here is not worth a second diagnostic — the run continues, and
            // the next file's own attempt is where a dead rig becomes visible.
            _ = rig.Restart();

            return "timed out twice, " + Seconds(timeout)
                + " each (FS-13 §2.2 rule 1: timeout, kill EXCEL.EXE, retry once)";
        }

        return second.Detail;
    }

    private static ExportAttempt Attempt(ExportItem item, IOracleRig rig, TimeSpan timeout)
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
            return new ExportAttempt(ExportOutcome.Failed, OneLine(ex.Message));
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ExportAttempt(ExportOutcome.Failed, OneLine(ex.Message));
        }

        ExportAttempt attempt = rig.Export(item.WorkbookPath, item.PdfPath, timeout);

        // Excel can return without throwing and without having written anything — a workbook with
        // nothing printable in it does exactly that. Treated as a failure rather than an export,
        // because the alternative is a sidecar recording the hash of a file that is not there.
        if (attempt.Outcome == ExportOutcome.Exported && !File.Exists(item.PdfPath))
        {
            return new ExportAttempt(
                ExportOutcome.Failed,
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
        TimeProvider clock)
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
                state.MachineName,
                Sha256(item.PdfPath),
                state.FontListHash,
                state.ResolvedPaletteHash,
                rig.LastSheetPages,
                state.Regional);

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
