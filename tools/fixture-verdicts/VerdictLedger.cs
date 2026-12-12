using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rendlio.Tools.FixtureVerdicts;

/// <summary>
/// The three things desktop Excel can be recorded as doing with a committed workbook. Strings
/// rather than an enum on the wire: the ledger is reviewed as a diff by humans, and
/// <c>refuses-by-design</c> reads better in a pull request than <c>2</c>.
/// </summary>
internal static class Verdict
{
    /// <summary>Excel loads the workbook with no repair prompt.</summary>
    internal const string Opens = "opens";

    /// <summary>
    /// Excel refuses the workbook, and that IS the fixture's point — a hostile container (FS-12) or
    /// a tolerance fixture pinning input Excel itself will not accept (FS-01 OPEN-9).
    /// </summary>
    internal const string RefusesByDesign = "refuses-by-design";

    /// <summary>
    /// Excel refuses the workbook and nothing says it should. This is a defect in the fixture, not
    /// a property of it, so a row carrying this verdict must name the work item that owns the fix.
    /// </summary>
    internal const string RefusesUndeclared = "refuses-undeclared";

    /// <summary>The three values, for messages that list them.</summary>
    internal static readonly string[] All = [Opens, RefusesByDesign, RefusesUndeclared];

    /// <summary>Whether a value is one of the three.</summary>
    /// <param name="value">The candidate.</param>
    /// <returns>True when it is a known verdict.</returns>
    internal static bool IsKnown(string? value) => All.Contains(value, StringComparer.Ordinal);

    /// <summary>
    /// Whether a verdict may only be written by a probe run that names the Excel it observed.
    /// <see cref="Opens"/> and <see cref="RefusesUndeclared"/> are pure observations — no README can
    /// make a file loadable, and "nothing declares this refusal" is only knowable by trying.
    /// <see cref="RefusesByDesign"/> is the one verdict a README can carry on its own, because a
    /// documented refusal fixture is a claim about the bytes rather than about Excel.
    /// </summary>
    /// <param name="value">The verdict.</param>
    /// <returns>True when the row needs an excelBuild.</returns>
    internal static bool NeedsExcelBuild(string value) =>
        string.Equals(value, Opens, StringComparison.Ordinal)
        || string.Equals(value, RefusesUndeclared, StringComparison.Ordinal);
}

/// <summary>
/// One committed workbook and what desktop Excel does with it, as
/// <c>spec/excel-verdicts.json</c> records it.
/// </summary>
/// <param name="Path">Repo-relative, forward-slashed path of the workbook. The row's identity.</param>
/// <param name="Sha256">
/// SHA-256 of the committed bytes, lower-case hex. This is what pins the verdict to a file rather
/// than to a filename: change the bytes and the gate fails until the row is refreshed.
/// </param>
/// <param name="Verdict">One of <see cref="FixtureVerdicts.Verdict"/>'s three values.</param>
/// <param name="UnsafeToProbe">
/// Whether handing these bytes to Office automation is a hazard to the probing machine, so the
/// probe skips the row unless it is explicitly flagged in. This is a probe-safety flag and NOT a
/// threat-model one: FS-12 hostility is orthogonal to Excel-openability, and the tree proves it —
/// <c>SEC/deep-xml</c> (threat T6) and <c>SEC/ratio-bomb</c> (threat T2) are hostile AND desktop
/// Excel loads both cleanly, because their attack targets a reader's resource limits rather than
/// its parser. Which fixture implements which threat is FS-12 §2's table, not this field.
/// </param>
/// <param name="Evidence">
/// Where a reviewer can read WHY this verdict is the expected one — a README section, or an anchor
/// in the unpublished oracle-probe records. Free text on purpose: it is a pointer for a human.
/// </param>
/// <param name="ExcelBuild">
/// The Excel that produced the verdict, as <c>Application.Version</c> and <c>Application.Build</c>
/// read it (e.g. <c>16.0.20326</c>). Null on a row declared from its README rather than probed.
/// </param>
/// <param name="Remediation">
/// The open work item that owns fixing an undeclared refusal. Null on every other verdict.
/// </param>
internal sealed record VerdictRow(
    string Path,
    string Sha256,
    string Verdict,
    bool UnsafeToProbe,
    string Evidence,
    string? ExcelBuild,
    string? Remediation);

/// <summary>
/// Reads, validates and renders <c>spec/excel-verdicts.json</c> — the per-workbook record of what
/// desktop Excel does with every workbook committed under <c>spec/</c>.
/// </summary>
/// <remarks>
/// <para><strong>Why a ledger exists at all.</strong> Excel-open validity is not a blanket
/// requirement for a fixture input: hostile SEC fixtures (FS-12) and tolerance fixtures
/// (FS-01 OPEN-9) exist precisely to be refused, and <c>docs/FEATURE-REGISTRY-TOOLING.md</c> §6.5
/// makes the <c>input.xlsx</c> filename an input contract rather than a validity claim. What IS
/// required is that the expected verdict is declared, pinned to the bytes, and checked — otherwise
/// an accidentally-invalid workbook hides among the deliberately-invalid ones and weeks of work go
/// onto data nobody meant to author.</para>
/// <para>The file is committed, so which repair prompts are intentional is a property of the
/// repository rather than of whoever last opened a fixture in Excel.</para>
/// </remarks>
internal static class VerdictLedger
{
    /// <summary>The only schema version this tool understands.</summary>
    internal const int SupportedSchemaVersion = 1;

    /// <summary>The fields a row may carry, for the XLV022 message.</summary>
    internal const string AllowedFields =
        "path, sha256, verdict, unsafeToProbe, evidence, excelBuild, remediation";

    /// <summary>Shortest evidence pointer that could carry a path plus a section.</summary>
    private const int MinimumEvidenceLength = 20;

    /// <summary>How evidence names a probe record that is kept outside the repository.</summary>
    internal const string UnpublishedRecord = "unpublished oracle-probe record ";

    /// <summary>
    /// Outcome of a load. <paramref name="Unreadable"/> separates "the file is not there or is not
    /// JSON" (exit 2) from "it parsed but says something impossible" (exit 1) — the same split
    /// <c>tools/gen-features</c> and <c>tools/sec-status</c> make.
    /// </summary>
    /// <param name="Rows">The rows, in file order, when the ledger is usable.</param>
    /// <param name="Findings">One line per problem, ready for stderr.</param>
    /// <param name="Unreadable">Whether the failure was I/O or syntax rather than content.</param>
    internal sealed record Result(
        IReadOnlyList<VerdictRow>? Rows,
        IReadOnlyList<string> Findings,
        bool Unreadable);

    /// <summary>Loads and validates the ledger.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <returns>The rows, or the findings that stopped them being trusted.</returns>
    internal static Result Load(string repoRoot)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);

        string path = RepoLocator.Absolute(repoRoot, Message.LedgerRelativePath);
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (IOException ex)
        {
            return Unreadable(Message.Xlv001CannotRead(Message.LedgerRelativePath, ex.Message));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unreadable(Message.Xlv001CannotRead(Message.LedgerRelativePath, ex.Message));
        }

        LedgerFile? file;
        try
        {
            file = JsonSerializer.Deserialize(text, FixtureVerdictsJson.Context.LedgerFile);
        }
        catch (JsonException ex)
        {
            return Unreadable(Message.Xlv002Json(ex.Message));
        }

        if (file is null)
        {
            return Unreadable(Message.Xlv002Json("the document is null"));
        }

        if (file.SchemaVersion != SupportedSchemaVersion)
        {
            return new Result(
                null,
                [Message.Xlv003SchemaVersion(file.SchemaVersion, SupportedSchemaVersion)],
                Unreadable: false);
        }

        var findings = new List<string>();
        var rows = new List<VerdictRow>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? previous = null;
        int index = 0;

        foreach (LedgerEntry entry in file.Workbooks ?? [])
        {
            VerdictRow? row = Validate(entry, index++, seen, ref previous, findings);
            if (row is not null)
            {
                rows.Add(row);
            }
        }

        return findings.Count > 0
            ? new Result(null, findings, Unreadable: false)
            : new Result(rows, findings, Unreadable: false);
    }

    /// <summary>
    /// Serializes a ledger exactly as the committed file holds it.
    /// </summary>
    /// <param name="rows">The rows; written in ordinal path order regardless of the order given.</param>
    /// <returns>Indented JSON, LF endings, one trailing newline.</returns>
    internal static string Render(IEnumerable<VerdictRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var file = new LedgerFile
        {
            SchemaVersion = SupportedSchemaVersion,
            Workbooks =
            [
                .. rows
                    .OrderBy(row => row.Path, StringComparer.Ordinal)
                    .Select(row => new LedgerEntry
                    {
                        Path = row.Path,
                        Sha256 = row.Sha256,
                        Verdict = row.Verdict,
                        UnsafeToProbe = row.UnsafeToProbe,
                        Evidence = row.Evidence,
                        ExcelBuild = row.ExcelBuild,
                        Remediation = row.Remediation,
                    }),
            ],
        };

        // Newlines are normalised rather than trusted: System.Text.Json's indented writer takes its
        // line ending from the platform, and a committed file whose bytes differ between a Windows
        // developer's run and a Linux one is a file nobody can diff. .editorconfig wants LF and a
        // final newline anyway, and `dotnet format --verify-no-changes` gates on it.
        string json = JsonSerializer.Serialize(file, FixtureVerdictsJson.Context.LedgerFile);
        return json.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    private static VerdictRow? Validate(
        LedgerEntry entry,
        int index,
        HashSet<string> seen,
        ref string? previous,
        List<string> findings)
    {
        if (string.IsNullOrWhiteSpace(entry.Path))
        {
            findings.Add(Message.Xlv010NoPath(index));
            return null;
        }

        string path = entry.Path;

        // Repo-relative and inside the spec tree, checked before it is ever joined to a root.
        // Path.Combine silently DISCARDS the root when the second argument is rooted ('/etc/passwd',
        // 'C:\…'), and a '..' segment walks out of the checkout — either way a row could name bytes
        // outside the repository while claiming to pin a committed fixture.
        string[] segments = path.Split('/', '\\');
        if (Path.IsPathRooted(path)
            || path.Contains('\\', StringComparison.Ordinal)
            || segments.Contains("..", StringComparer.Ordinal)
            || segments.Length < 2
            || !string.Equals(segments[0], Message.SpecRoot, StringComparison.Ordinal)
            || !WorkbookCensus.IsWorkbookName(path))
        {
            findings.Add(Message.Xlv011BadPath(path));
            return null;
        }

        if (!seen.Add(path))
        {
            findings.Add(Message.Xlv012Duplicate(path));
            return null;
        }

        // Ordinal order is not cosmetic: it is what makes a refreshed row a one-line diff, which is
        // what makes the ledger reviewable at tens of rows and still reviewable at hundreds.
        if (previous is not null && string.CompareOrdinal(path, previous) < 0)
        {
            findings.Add(Message.Xlv013OutOfOrder(path, previous));
            return null;
        }

        previous = path;

        if (entry.UnknownFields is { Count: > 0 })
        {
            foreach (string field in entry.UnknownFields.Keys.Order(StringComparer.Ordinal))
            {
                findings.Add(Message.Xlv022UnknownField(path, field, AllowedFields));
            }

            return null;
        }

        if (!Verdict.IsKnown(entry.Verdict))
        {
            findings.Add(Message.Xlv014Verdict(path, entry.Verdict ?? "(absent)"));
            return null;
        }

        string verdict = entry.Verdict!;

        if (!IsSha256(entry.Sha256))
        {
            findings.Add(Message.Xlv015Sha(path, entry.Sha256 ?? "(absent)"));
            return null;
        }

        // A length floor alone would let "see README" through, which is the exact shape of a
        // pointer nobody can follow: there are 28 READMEs under spec/fixtures/. Requiring a path
        // separator makes the field name a file, which is the whole ask. The one other pointer
        // accepted is a probe record named as unpublished: the maintainers keep those records
        // outside this repository, so the name is the whole of what the row can carry.
        string evidence = entry.Evidence?.Trim() ?? "";
        if (evidence.Length < MinimumEvidenceLength
            || (!evidence.Contains('/', StringComparison.Ordinal)
                && !evidence.Contains(UnpublishedRecord, StringComparison.Ordinal)))
        {
            findings.Add(Message.Xlv016Evidence(path));
            return null;
        }

        // Note what is NOT rejected here: the two shapes the probe verb itself authors when it
        // discovers a workbook — the TODO evidence placeholder (XLV023) and an undeclared refusal
        // with nobody yet owning the fix (XLV017). Both rows are structurally sound and neither may
        // SHIP, which is a different question and is Gate.Check's. Rejecting either at load time
        // stopped the probe verb too, because Program.Dispatch never reaches the verb switch when
        // Load returns no rows: the run that FOUND the bad fixture could then not be repeated until
        // somebody hand-edited the file it had just written.
        bool undeclared = string.Equals(verdict, Verdict.RefusesUndeclared, StringComparison.Ordinal);
        bool hasRemediation = !string.IsNullOrWhiteSpace(entry.Remediation);

        // The converse IS a load-time rejection, and stays one: the probe drops `remediation` the
        // moment a verdict moves off `refuses-undeclared`, so no probe run can write this row.
        if (!undeclared && hasRemediation)
        {
            findings.Add(Message.Xlv018UnexpectedRemediation(path, verdict));
            return null;
        }

        if (entry.ExcelBuild is not null && !IsDottedVersion(entry.ExcelBuild))
        {
            findings.Add(Message.Xlv019ExcelBuild(path, entry.ExcelBuild));
            return null;
        }

        if (Verdict.NeedsExcelBuild(verdict) && entry.ExcelBuild is null)
        {
            findings.Add(Message.Xlv021NoBuild(path, verdict));
            return null;
        }

        return new VerdictRow(
            path,
            entry.Sha256!,
            verdict,
            entry.UnsafeToProbe,
            evidence,
            entry.ExcelBuild,
            hasRemediation ? entry.Remediation!.Trim() : null);
    }

    private static bool IsSha256(string? value)
    {
        if (value is null || value.Length != 64)
        {
            return false;
        }

        foreach (char c in value)
        {
            if (c is not (>= '0' and <= '9') and not (>= 'a' and <= 'f'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDottedVersion(string value)
    {
        if (value.Length == 0 || value[0] == '.' || value[^1] == '.')
        {
            return false;
        }

        bool previousWasDot = false;
        foreach (char c in value)
        {
            if (c == '.')
            {
                if (previousWasDot)
                {
                    return false;
                }

                previousWasDot = true;
                continue;
            }

            if (c is < '0' or > '9')
            {
                return false;
            }

            previousWasDot = false;
        }

        return true;
    }

    private static Result Unreadable(string finding) => new(null, [finding], Unreadable: true);

    /// <summary>The file as it is written, before any of it is trusted.</summary>
    internal sealed class LedgerFile
    {
        /// <summary>Bumped only when a reader would misread an older file.</summary>
        public int SchemaVersion { get; init; }

        /// <summary>The rows. Absent and empty mean the same thing: nothing recorded.</summary>
        public IReadOnlyList<LedgerEntry>? Workbooks { get; init; }
    }

    /// <summary>One row, unvalidated. Everything is nullable because the file is an input.</summary>
    internal sealed class LedgerEntry
    {
        /// <summary>Repo-relative, forward-slashed path of the workbook.</summary>
        public string? Path { get; init; }

        /// <summary>SHA-256 of the committed bytes, lower-case hex.</summary>
        public string? Sha256 { get; init; }

        /// <summary>One of the three verdict values.</summary>
        public string? Verdict { get; init; }

        /// <summary>Whether handing the bytes to Office automation is a hazard.</summary>
        public bool UnsafeToProbe { get; init; }

        /// <summary>Where a reviewer can read why this verdict is expected.</summary>
        public string? Evidence { get; init; }

        /// <summary>The Excel that produced the verdict.</summary>
        public string? ExcelBuild { get; init; }

        /// <summary>The open work item that owns fixing an undeclared refusal.</summary>
        public string? Remediation { get; init; }

        /// <summary>
        /// Anything the file carried that this tool does not know. Collected rather than ignored:
        /// a mistyped field name would otherwise read as an absent one, and a row could claim
        /// evidence or a remediation that no reader ever sees.
        /// </summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? UnknownFields { get; set; }
    }
}

/// <summary>
/// Source-generated serialization for the ledger. Source generation rather than reflection so the
/// emitted property set is fixed at compile time: a field silently disappearing from a committed
/// file is exactly the drift this ledger exists to prevent.
/// </summary>
[JsonSerializable(typeof(VerdictLedger.LedgerFile))]
internal sealed partial class FixtureVerdictsJson : JsonSerializerContext
{
    // Explicit options rather than [JsonSourceGenerationOptions], because the attribute cannot set
    // an Encoder and passing options to the context would silently override the attribute anyway —
    // two places to change is how the emitted shape drifts from the committed one.
    private static readonly FixtureVerdictsJson Configured = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,

        // The evidence pointers are prose citing FS sections, so they carry section signs, em
        // dashes and apostrophes. The default encoder escapes all three to \uXXXX, which turns a
        // file whose whole purpose is to be reviewed as a diff into something nobody can read.
        // "Unsafe" here means "does not pre-escape HTML/JS delimiters": this JSON is a committed
        // spec file read by one tool and never interpolated into markup, so that cost is zero.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    /// <summary>The single configured instance.</summary>
    internal static FixtureVerdictsJson Context => Configured;
}
