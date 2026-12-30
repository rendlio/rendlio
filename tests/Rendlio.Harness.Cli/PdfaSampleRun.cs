using System.Globalization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>
/// FS-13 §7's <c>pdfa-sample</c>: the corpus sample rendered under FS-07 §1's
/// <c>PdfProfile.PdfA2b</c>, into a directory <c>tools/verapdf-gate</c> can be pointed at.
/// </summary>
/// <remarks>
/// <para><strong>Whose requirement this is.</strong> Not FS-13's. FS-07 §7 closes its PDF/A-2b
/// checklist with "CI gate: veraPDF (approved, CI only) runs on every PdfA2b fixture and on the
/// corpus sample; <strong>zero</strong> failed rules is the acceptance bar", and RE-690 wired the
/// fixture half only, because at that time "the corpus sample" had no definition anywhere — the gap
/// FS-13's own Open-decisions table held. That decision is ruled (RE-1155) and §1 states it: the
/// sample is <c>spec/corpus-sample.json</c>. This verb is the emission the ruling's closing sentence
/// said
/// was all that remained, and it is here rather than in the PDF front because the corpus is
/// git-ignored (§1.1) and this binary is the one thing in the tree that reads a corpus tree.</para>
/// <para><strong>It emits; it does not validate.</strong> veraPDF is GPL and Java —
/// <c>spec/dependency-policy.json</c> records it as never-a-dependency, FS-00 §5 admits Java in CI
/// only, and this project holds itself to no <c>Process.Start</c> besides the adapter's. So the
/// verdict is <c>tools/verapdf-gate/verapdf-gate.ps1</c>'s, over the directory this writes, and the
/// split is the same one <c>oracle-export</c> makes for the same reason: the half that is a pure
/// function of the corpus and the pins lives here, and the outside instrument is invoked by a
/// workflow step or a developer's shell.</para>
/// <para><strong>No rubric-signature gate and no oracle pin, unlike <c>score</c> and
/// <c>pagecount</c>.</strong> Those two produce RUBRIC findings about corpus files — fidelity
/// results — and §3.1 forbids producing one before RUBRIC §12 is signed. This verb produces none: it
/// computes no band, writes no <c>score.json</c>, and compares nothing against an oracle. What it
/// asserts about a document is ISO 19005-2's, and veraPDF says it. Making it wait on the rubric
/// signature or on a pinned Excel build would gate a conformance bar on an Excel rig it never
/// reads.</para>
/// <para><strong>The whole sample or nothing.</strong> <see cref="ScoreRun.Select"/> refuses a run
/// whose id set is not all present, and this verb hands it the committed list rather than a command
/// line — so a corpus missing one of the thirty-one is exit 2 and not a zero-failed-rules pass over
/// thirty. "Zero failed rules" over a subset nobody declared is the shape of a green row with no
/// evidence behind it, which is the same rule <c>verapdf-gate.ps1</c> applies to an empty input
/// directory — and, because this verb's own declaration is what that script counts against, to a
/// sample it was handed only part of: fewer validated ids than declared is a <c>PARTIAL</c> note
/// and exit 1 there, not a pass. Two refusals of one shape, so neither leans on the other.</para>
/// </remarks>
internal static class PdfaSampleRun
{
    /// <summary>Where the documents go when <c>--out</c> is not given, repo-relative.</summary>
    /// <remarks>
    /// A sibling of <c>artifacts/pdf-a2b</c> and deliberately not a subdirectory of it:
    /// <c>Fs07PdfA2bChecklistTests</c> clears that tree and asserts its exact contents, and
    /// <c>verapdf-gate.ps1</c> searches it recursively — so a corpus document dropped inside it
    /// would either be deleted by that clear or counted as a fixture by that gate, and the fixture
    /// half's document count would stop meaning what FS-07 §7 says it means.
    /// </remarks>
    internal const string DefaultOutputDirectory = "artifacts/pdf-a2b-corpus";

    /// <summary>The engine's own compat report, beside each document.</summary>
    internal static string ReportFileName => ICandidateAdapter.ReportFileName;

    /// <summary>What a <c>pdfa-sample</c> run was asked for.</summary>
    /// <param name="Profile">The FS-13 §2.5 font profile the documents are rendered under.</param>
    /// <param name="OutputDirectory">
    /// Where they are written — repo-relative or rooted, as <c>--out</c> gave it.
    /// </param>
    internal sealed record Options(string Profile, string OutputDirectory);

    /// <summary>One document this run produced.</summary>
    /// <param name="CorpusId">The entry it was rendered from.</param>
    /// <param name="RelativePath">The document, named the way the log names it.</param>
    /// <param name="Bytes">Its length, which is what says a file exists rather than a path.</param>
    internal sealed record Emitted(string CorpusId, string RelativePath, long Bytes);

    /// <summary>What the verb did.</summary>
    /// <param name="ExitCode">FS-13 §4.2's ladder: 0 pass, 1 gate failure, 2 infrastructure error.</param>
    /// <param name="Emitted">One entry per document written, in tree order.</param>
    internal sealed record Outcome(int ExitCode, IReadOnlyList<Emitted> Emitted);

    /// <summary>
    /// Renders every entry of the committed corpus sample under <c>--format pdfa</c>.
    /// </summary>
    /// <param name="repoRoot">The repo root.</param>
    /// <param name="config">The harness config.</param>
    /// <param name="roots">Where each tier's corpus tree lives.</param>
    /// <param name="isolation">What FS-13 §1.6 permits this run.</param>
    /// <param name="options">The profile and the destination.</param>
    /// <param name="stdout">Where the table goes.</param>
    /// <param name="stderr">Where refusals and HRN lines go.</param>
    /// <param name="adapters">The candidate engine factory, or null for the real CLI.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The exit code and every document written.</returns>
    /// <exception cref="ArgumentNullException">Any required argument is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    internal static async Task<Outcome> ExecuteAsync(
        string repoRoot,
        HarnessConfig config,
        TierRoots roots,
        IsolationPolicy isolation,
        Options options,
        TextWriter stdout,
        TextWriter stderr,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(isolation);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        // The declaration first, before the corpus is even scanned: this verb's population is the
        // committed sample and nothing else, so a tree that cannot say what the sample is has
        // nothing to render regardless of what it holds.
        CorpusSample.Result sample = CorpusSample.Read(repoRoot, Verbs.PdfaSampleVerb);
        if (sample.Findings.Count > 0)
        {
            foreach (string finding in sample.Findings)
            {
                stderr.WriteLine(finding);
            }

            return Refused();
        }

        CorpusScanner.Result scanned = roots.Scan();
        if (scanned.Entries.Count == 0)
        {
            // The rule `validate`, `intake`, `oracle-export`, `score` and `pagecount` all apply: a
            // run that looked at nothing must never report that nothing is wrong.
            stderr.WriteLine(
                "harness " + Verbs.PdfaSampleVerb + ": '" + roots.CorpusName + "' holds no "
                    + CorpusScanner.PublicTierDirectory + "/<id>/ or "
                    + CorpusScanner.ConfidentialTierDirectory + "/<id>/ entry, so not one of the "
                    + sample.Ids.Count.ToString(CultureInfo.InvariantCulture) + " ids "
                    + CorpusSample.RelativePath + " names is here. FS-13 §1.1 keeps the corpus out"
                    + " of git; tools/real-workbooks/fetch.ps1 fetches it, as"
                    + " .github/workflows/corpus-nightly.yml does.");
            return Refused();
        }

        if (ScoreRun.Select(scanned.Entries, sample.Ids, Verbs.PdfaSampleVerb, stderr) is not { } entries)
        {
            return Refused();
        }

        // Belt and braces over the id prefix CorpusSample already checked, because the two can
        // disagree: that one reads the NAME, this reads which tier root the entry was found under.
        // `harness validate` rule 1 couples them and this verb does not run it, so a PUB- directory
        // sitting under confidential/ would otherwise put a confidential render in front of a
        // validator whose report names every document it read (FS-13 §1.6).
        string[] misplaced =
        [
            .. entries
                .Where(static entry => entry.Tier != CorpusTier.Public)
                .Select(static entry => entry.DirectoryName)
                .Order(StringComparer.Ordinal),
        ];

        if (misplaced.Length > 0)
        {
            foreach (string id in misplaced)
            {
                stderr.WriteLine(Hrn.ConfidentialBreach(id).Line);
                stderr.WriteLine(
                    "  " + CorpusSample.RelativePath + " names it and it was found outside "
                        + CorpusScanner.PublicTierDirectory + "/. Run `harness "
                        + Verbs.ValidateVerb + "`: rule 1 couples an id's prefix to its tier"
                        + " directory, and this verb publishes a validator report naming every"
                        + " document it read.");
            }

            return Refused();
        }

        FontProfileSelector.Result selected =
            FontProfileSelector.Select(repoRoot, config, options.Profile, directoryOverride: null);
        if (selected.Profile is not { } profile)
        {
            foreach (string finding in selected.Findings)
            {
                stderr.WriteLine(finding);
            }

            return Refused();
        }

        return await EmitAllAsync(
                repoRoot,
                config,
                isolation,
                entries,
                profile,
                options,
                stdout,
                stderr,
                adapters,
                ct)
            .ConfigureAwait(false);
    }

    /// <summary>A run that emitted nothing: FS-13 §4.2 exit 2.</summary>
    private static Outcome Refused() => new(Program.ExitInfrastructure, []);

    /// <summary>
    /// Where <c>--out</c> puts the documents: taken as it stands when it is rooted, and otherwise
    /// read against the repo root.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="outputDirectory"><c>--out</c>, exactly as the command line gave it.</param>
    /// <returns>An absolute, fully qualified destination.</returns>
    /// <remarks>
    /// <para><strong>Rootedness is decided by the characters, not by the host</strong> — see
    /// <see cref="RepoLocator.LooksRooted"/> for why, and <c>docs/DEVELOPMENT.md</c> §6 checklist
    /// row 2 for the class of defect it exists to stop.</para>
    /// <para><strong>The rooted arm is not redundant, though it reads that way on Windows.</strong>
    /// <see cref="RepoLocator.Absolute"/> is <c>Path.Combine</c>, which returns a rooted second
    /// operand unchanged — so for most spellings the two arms name the same directory here, and a
    /// reader is invited to delete the branch. Both platforms have an input where they do not, and
    /// neither difference is cosmetic. On Windows <c>--out /out</c> combines to <c>\out</c>, which is
    /// <em>drive-relative</em>: it resolves against whichever drive the process happens to be on,
    /// rather than the one the operator meant. On Linux <c>--out C:/out</c> is not rooted to
    /// <see cref="Path.IsPathRooted(string)"/> at all, so it combines to <c>&lt;repoRoot&gt;/C:/out</c>
    /// — inside the checkout, which is the one place <c>--out</c> was given to escape.
    /// <c>PdfaSampleVerbTests.A_rooted_out_resolves_as_it_stands_and_a_relative_one_under_the_repo</c>
    /// holds both, one row per platform.</para>
    /// </remarks>
    internal static string Destination(string repoRoot, string outputDirectory) =>
        RepoLocator.LooksRooted(outputDirectory)
            ? Path.GetFullPath(outputDirectory)
            : RepoLocator.Absolute(repoRoot, outputDirectory);

    private static async Task<Outcome> EmitAllAsync(
        string repoRoot,
        HarnessConfig config,
        IsolationPolicy isolation,
        IReadOnlyList<CorpusEntry> entries,
        ActiveFontProfile profile,
        Options options,
        TextWriter stdout,
        TextWriter stderr,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters,
        CancellationToken ct)
    {
        string destination = Destination(repoRoot, options.OutputDirectory);

        try
        {
            Clear(destination);
        }
        catch (IOException error)
        {
            stderr.WriteLine(
                "harness " + Verbs.PdfaSampleVerb + ": could not clear '" + options.OutputDirectory
                    + "' — " + error.GetType().Name + ": " + error.Message);
            return Refused();
        }
        catch (UnauthorizedAccessException error)
        {
            stderr.WriteLine(
                "harness " + Verbs.PdfaSampleVerb + ": could not clear '" + options.OutputDirectory
                    + "' — " + error.GetType().Name + ": " + error.Message);
            return Refused();
        }

        List<Emitted> emitted = [];
        bool failed = false;

        foreach (CorpusEntry entry in entries)
        {
            ct.ThrowIfCancellationRequested();

            (Emitted? document, bool errored) = await EmitOneAsync(
                    config,
                    entry,
                    profile,
                    destination,
                    options.OutputDirectory,
                    stderr,
                    adapters,
                    ct)
                .ConfigureAwait(false);

            failed |= errored;
            if (document is not null)
            {
                emitted.Add(document);
            }
        }

        if (emitted.Count == 0)
        {
            stderr.WriteLine(
                "harness " + Verbs.PdfaSampleVerb + ": none of the "
                    + entries.Count.ToString(CultureInfo.InvariantCulture) + " entries the sample"
                    + " names produced a document, so there is nothing for tools/verapdf-gate to"
                    + " validate. FS-07 §7's bar over an empty directory is a green row with no"
                    + " evidence behind it.");
            return Refused();
        }

        ConfidentialIsolation.WriteLines(isolation, stdout, [.. Lines(emitted, profile.Name, options)]);

        // Exit 1 and not 2 when a render failed and others did not: the run reached those entries
        // and has an answer about them, which is FS-13 §4.2's gate-failure rung. Exit 2 is kept for
        // the refusals above, where nothing was rendered at all.
        return new Outcome(failed ? Program.ExitGateFailure : Program.ExitPass, emitted);
    }

    /// <summary>
    /// Removes the documents a previous run of this verb left, and nothing else.
    /// </summary>
    /// <param name="destination">The absolute destination.</param>
    /// <remarks>
    /// <para><strong>Cleared, because nothing else clears it.</strong> The gate that reads this
    /// directory searches it recursively and reports every document it finds, so a render left
    /// behind by a sample that has since lost an id would be validated and counted as evidence for a
    /// set it is no longer in — and a zero-failed-rules pass would then be over the wrong
    /// population.</para>
    /// <para><strong>Per entry directory, never the destination itself.</strong> <c>--out</c> is a
    /// path an operator typed; deleting it wholesale would make a mistyped one destructive. So this
    /// removes the <c>&lt;id&gt;/</c> directories this verb creates and leaves anything else in
    /// place — which also means a leftover document under some other name stays, and the gate will
    /// see it. That is the honest trade: this verb is responsible for what it wrote.</para>
    /// </remarks>
    private static void Clear(string destination)
    {
        Directory.CreateDirectory(destination);

        foreach (string directory in Directory.EnumerateDirectories(destination))
        {
            string name = Path.GetFileName(directory);
            if (name.StartsWith(CorpusScanner.PublicIdPrefix + "-", StringComparison.Ordinal))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private static async Task<(Emitted? Document, bool Errored)> EmitOneAsync(
        HarnessConfig config,
        CorpusEntry entry,
        ActiveFontProfile profile,
        string destination,
        string destinationName,
        TextWriter stderr,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters,
        CancellationToken ct)
    {
        string id = entry.DirectoryName;

        WorkbookLocation workbook = entry.LocateWorkbook();
        if (workbook.Path is null)
        {
            stderr.WriteLine(Hrn.Sidecar(entry.RelativePath, workbook.Name).Line);
            return (null, true);
        }

        if (ScoreRun.Meta(entry, stderr) is not { } meta)
        {
            return (null, true);
        }

        // The format is the whole of what makes this verb different from a scoring render, and it
        // travels as a pin on the options record rather than as a flag spelled here — so there is
        // still exactly one argument vector in this tree (RendlioSheetsCli.Arguments) and the
        // profile, the culture and the reference date reach this document exactly as they reach a
        // scored one.
        CandidateRenderOptions scored = profile.RenderOptions(meta.Locale, config.ReferenceDate);
        CandidateRenderOptions render = scored with { Format = CandidateFormat.Pdfa };

        ICandidateAdapter adapter = adapters is null
            ? new RendlioSheetsCliAdapter(render)
            : adapters(render);

        // One directory per entry, and the document named for the id inside it. Both halves are
        // needed: the adapter writes the compat report beside the document under a FIXED name
        // (ICandidateAdapter.ReportFileName), so thirty-one documents in one directory would leave
        // one report describing whichever render finished last — and a validator report whose rows
        // all read `candidate.pdf` names no file an operator can act on.
        string directory = Path.Combine(destination, id);
        Directory.CreateDirectory(directory);

        string document = Path.Combine(directory, id + ".pdf");
        AdapterResult rendered = await adapter
            .ConvertAsync(workbook.Path, document, ct)
            .ConfigureAwait(false);

        if (rendered.Report is null)
        {
            // HRN020's own row is written for a verb in exactly this position: a render that failed
            // in a verb that emits no score.json, and so has nowhere to record a C-RENDER-FAIL.
            stderr.WriteLine(Hrn.CandidateReportUnavailable(id, rendered.ExitCode).Line);
            stderr.WriteLine("  " + Diagnostics(rendered));
            return (null, true);
        }

        // FS-10 §4's contract is `exit <= 2` ⇒ the document exists and is complete, and this checks
        // the file rather than trusting the ladder. A gate that validates nothing passes, so an
        // empty or absent document has to fail HERE — after this point the only reader is veraPDF,
        // and a document that is not there is not a document with zero failed rules.
        var written = new FileInfo(document);
        if (!rendered.DocumentExpected || !written.Exists || written.Length == 0)
        {
            stderr.WriteLine(
                "harness " + Verbs.PdfaSampleVerb + ": " + id + " produced no PDF/A-2b document"
                    + " (exit " + rendered.ExitCode.ToString(CultureInfo.InvariantCulture) + ", "
                    + (written.Exists
                        ? written.Length.ToString(CultureInfo.InvariantCulture) + " bytes"
                        : "no file")
                    + " at " + destinationName + "/" + id + "/" + id + ".pdf). FS-07 §7's bar is"
                    + " zero failed rules over every entry of the sample, so a missing document is a"
                    + " failure here rather than one fewer document for the validator.");
            stderr.WriteLine("  " + Diagnostics(rendered));
            return (null, true);
        }

        return (new Emitted(id, destinationName + "/" + id + "/" + id + ".pdf", written.Length), false);
    }

    /// <summary>What the engine said about a render, on one line.</summary>
    /// <param name="rendered">The adapter's result.</param>
    /// <returns>The engine's own words, or a statement that it wrote none.</returns>
    /// <remarks>
    /// FS-10 §1 reserves stdout for document bytes, so stderr is the whole of what a human would
    /// have seen; a refusal that could not say what the engine said would not be reproducible.
    /// </remarks>
    private static string Diagnostics(AdapterResult rendered) =>
        rendered.Diagnostics.Length == 0
            ? "the engine wrote nothing to stderr"
            : rendered.Diagnostics.Replace("\r\n", " ", StringComparison.Ordinal)
                .Replace('\n', ' ')
                .Trim();

    /// <summary>The table, as the verb prints it.</summary>
    /// <param name="emitted">Every document written.</param>
    /// <param name="profile">The font profile they were rendered under.</param>
    /// <param name="options">What the run was asked for.</param>
    /// <returns>The lines, in order.</returns>
    /// <remarks>
    /// It ends with the command that takes the verdict, because this verb does not take it: the run
    /// that produced the documents is the run that knows where they are, and a reader of a CI log
    /// should not have to reconstruct the gate's arguments from two files.
    /// </remarks>
    private static List<string> Lines(List<Emitted> emitted, string profile, Options options)
    {
        List<string> lines =
        [
            "harness " + Verbs.PdfaSampleVerb + " — FS-07 §7's corpus sample under PdfProfile.PdfA2b"
                + " (profile " + profile + ")",
            string.Empty,
        ];

        foreach (Emitted document in emitted)
        {
            lines.Add(
                "  " + document.CorpusId + "  "
                    + document.Bytes.ToString(CultureInfo.InvariantCulture) + " bytes  "
                    + document.RelativePath);
        }

        lines.Add(string.Empty);
        lines.Add(
            Count(emitted.Count) + " written to " + options.OutputDirectory
                + ". The zero-failed-rules bar is veraPDF's, and this verb does not take it:");
        lines.Add(
            "  pwsh -File tools/verapdf-gate/verapdf-gate.ps1 -Documents " + options.OutputDirectory);
        return lines;
    }

    private static string Count(int count) =>
        count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " document" : " documents");
}
