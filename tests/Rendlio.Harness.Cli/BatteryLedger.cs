using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Harness.Cli;

/// <summary>One row of FS-13 §1.8's ledger: the only place a battery file's identity is recorded.</summary>
/// <param name="Handle">The <c>BAT-nnnn</c> position this run minted for it.</param>
/// <param name="RelativePath">Forward-slashed, relative to the <c>--dir</c> root.</param>
/// <param name="Sha256">SHA-256 of the file's bytes, lower-case hex.</param>
/// <param name="Class">What the §1.8 census concluded — <c>InScope</c> for every sampled row.</param>
/// <param name="Screen">
/// FS-12 §5's guarded screen over this file: <see cref="BatteryLedger.ParseOk"/>, or the
/// <see cref="ScreenOutcome"/> that refused it.
/// </param>
/// <param name="Code">The engine warning code the guard raised, or null when there was none.</param>
internal sealed record BatteryLedgerRow(
    string Handle,
    string RelativePath,
    string Sha256,
    BatteryFileClass Class,
    string Screen,
    string? Code)
{
    /// <summary>Whether the rig may be handed this file — §1.8 exports only a <c>ParseOk</c> row.</summary>
    internal bool ParsedCleanly => string.Equals(Screen, BatteryLedger.ParseOk, StringComparison.Ordinal);
}

/// <summary>
/// FS-13 §1.8's <c>ledger.tsv</c>: the sampled files, their handles and their screen verdicts, and
/// the run id computed from them.
/// </summary>
/// <remarks>
/// <para><strong>This file is the whole of the battery's memory of which files it measured</strong>,
/// and it never leaves the registered store. §1.8 gives a battery file no id, no <c>meta.yaml</c>, no
/// index row and no sidecar anywhere in the repository; what stands in for all of that is a handle
/// whose meaning is one row of one ledger. So a run that lost its ledger has lost the ability to say
/// what it measured — which is the intended trade, because the alternative is a record of
/// third-party files this project has no licence to keep.</para>
/// <para><strong>TSV and not JSON.</strong> The rows are flat, one per handle, and the file is read
/// by two tools and by an operator. A tab-separated table is what
/// <c>oracle-runner rig-state</c> already prints for the same reason: a value is never quoted,
/// escaped or re-indented, so two writers of the same rows cannot produce different bytes.</para>
/// <para><strong>The run id is a hash of the population, not a name for it.</strong> Twelve hex
/// characters of SHA-256 over the <c>(relativePath, sha256)</c> rows — zoo-sweep's population-hash
/// idea, and for its reason: two plans over one unchanged directory name the same run, a directory
/// that has moved names a different one, and no clock is read to get either. Twelve and not sixteen
/// is deliberate: §1.8's leak guard refuses any run of sixteen or more hexadecimal characters as a
/// possible digest of a file, and the run id has to be able to appear in the aggregate.</para>
/// </remarks>
internal static class BatteryLedger
{
    /// <summary>The ledger's file name inside a run directory.</summary>
    internal const string FileName = "ledger.tsv";

    /// <summary>The screen verdict FS-13 §1.8 requires before a file may reach the rig.</summary>
    internal const string ParseOk = "ParseOk";

    /// <summary>What a row writes where there is no engine warning code.</summary>
    /// <remarks>
    /// A dash rather than an empty cell: a trailing tab is invisible in a diff and in a terminal, so
    /// a row whose last column was empty would read as a row with five columns — and the reader
    /// below would have to decide whether that was a short row or an absent code.
    /// </remarks>
    internal const string NoCode = "-";

    /// <summary>The header line's columns, in the order the rows write them.</summary>
    internal static readonly string[] Columns =
        ["handle", "relativePath", "sha256", "class", "screen", "code"];

    /// <summary>How many hexadecimal characters of the population digest a run id is.</summary>
    internal const int RunIdLength = 12;

    /// <summary>Renders the ledger.</summary>
    /// <param name="rows">The sampled rows, in handle order.</param>
    /// <returns>The header line and one line per row, LF-separated, with a trailing newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rows"/> is null.</exception>
    internal static string Render(IReadOnlyList<BatteryLedgerRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var text = new StringBuilder();
        text.Append(string.Join('\t', Columns)).Append('\n');

        foreach (BatteryLedgerRow row in rows)
        {
            text.Append(row.Handle).Append('\t')
                .Append(row.RelativePath).Append('\t')
                .Append(row.Sha256).Append('\t')
                .Append(row.Class.ToString()).Append('\t')
                .Append(row.Screen).Append('\t')
                .Append(row.Code ?? NoCode).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>Reads a ledger back.</summary>
    /// <param name="text">The file's text.</param>
    /// <param name="rows">The rows, in the file's order, or null.</param>
    /// <param name="reason">Why it was rejected, in one clause, or null.</param>
    /// <returns><see langword="true"/> when the text is a ledger.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <remarks>
    /// Strict about the header and about the column count, and deliberately: every consumer of a
    /// ledger — the export runner, the scorer, the aggregate's leak guard — keys on a column
    /// position, so a file with a column missing must be refused rather than read short. A relative
    /// path containing a tab is refused for the same reason; the writer cannot produce one, and a
    /// reader that accepted it would split one file into two identities.
    /// </remarks>
    internal static bool TryRead(
        string text,
        out IReadOnlyList<BatteryLedgerRow>? rows,
        out string? reason)
    {
        ArgumentNullException.ThrowIfNull(text);

        rows = null;
        reason = null;

        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        if (lines.Length == 0 || !string.Equals(lines[0], string.Join('\t', Columns), StringComparison.Ordinal))
        {
            reason = "does not open with the header '" + string.Join(" ", Columns) + "'";
            return false;
        }

        var read = new List<BatteryLedgerRow>();
        for (int index = 1; index < lines.Length; index++)
        {
            if (lines[index].Length == 0)
            {
                continue;
            }

            string[] cells = lines[index].Split('\t');
            if (cells.Length != Columns.Length)
            {
                reason = "line " + (index + 1).ToString(CultureInfo.InvariantCulture) + " has "
                    + cells.Length.ToString(CultureInfo.InvariantCulture) + " columns, not "
                    + Columns.Length.ToString(CultureInfo.InvariantCulture);
                return false;
            }

            if (!BatteryPopulation.IsHandle(cells[0]))
            {
                reason = "line " + (index + 1).ToString(CultureInfo.InvariantCulture) + " has a '"
                    + cells[0] + "' where a " + BatteryPopulation.HandlePrefix + "nnnn handle belongs";
                return false;
            }

            if (!Enum.TryParse(cells[3], out BatteryFileClass parsed))
            {
                reason = "line " + (index + 1).ToString(CultureInfo.InvariantCulture)
                    + " has a class '" + cells[3] + "' FS-13 §1.8's census does not declare";
                return false;
            }

            read.Add(new BatteryLedgerRow(
                cells[0],
                cells[1],
                cells[2],
                parsed,
                cells[4],
                string.Equals(cells[5], NoCode, StringComparison.Ordinal) ? null : cells[5]));
        }

        rows = read;
        return true;
    }

    /// <summary>FS-13 §1.8's run id: twelve hex characters of SHA-256 over the ledger's rows.</summary>
    /// <param name="rows">The sampled rows, in handle order.</param>
    /// <returns>The run id, lower-case hex.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rows"/> is null.</exception>
    /// <remarks>
    /// Over <c>(relativePath, sha256)</c> and not over the rendered file: the handle a row carries is
    /// a position in this run's sample and the screen verdict is a property of the screen, so hashing
    /// either would make the id of a run depend on something other than which files it is about. A
    /// re-plan of one unchanged directory under one seed therefore lands in the same run directory,
    /// which is what makes a second plan reproducible rather than a second run.
    /// </remarks>
    internal static string RunId(IReadOnlyList<BatteryLedgerRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var canonical = new StringBuilder();
        foreach (BatteryLedgerRow row in rows)
        {
            canonical.Append(row.RelativePath).Append('\t').Append(row.Sha256).Append('\n');
        }

        return Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString())))[..RunIdLength];
    }

    /// <summary>SHA-256 of a file's bytes, lower-case hex, streamed.</summary>
    /// <param name="path">Absolute path of the file.</param>
    /// <returns>The digest.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    internal static string Sha256Of(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    /// <summary>The screen verdict a ledger row records for one FS-12 §5 result.</summary>
    /// <param name="result">What the guarded screen concluded.</param>
    /// <returns><see cref="ParseOk"/>, or the outcome's own name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> is null.</exception>
    /// <remarks>
    /// <c>ParseOk</c> is FS-13 §1.8's word and <see cref="ScreenOutcome.Clean"/> is the screen's, and
    /// the FS's is what the ledger writes: the ledger is read against §1.8 by an operator and by the
    /// export runner, and neither of them is reading <c>HostileFileScreen</c>.
    /// </remarks>
    internal static string Verdict(ScreenResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return result.Admissible ? ParseOk : result.Outcome.ToString();
    }
}
