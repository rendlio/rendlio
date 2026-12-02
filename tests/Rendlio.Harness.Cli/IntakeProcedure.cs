using System.Globalization;
using System.Security.Cryptography;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>
/// <c>harness intake</c> — FS-13 §1.5's five steps, in order, over a corpus tree or over the
/// operator's staging tree.
/// </summary>
/// <remarks>
/// <para><strong>What the tool does and what it never does.</strong> §1.5 is a procedure with a
/// human in it. The tool <em>checks</em> that permission evidence exists (step 1), runs the guarded
/// parse (step 2), proves the bytes did not move (step 3), runs the §1.3 rules (step 4) and lists
/// what the oracle owes (step 5). It never authors evidence, never writes into
/// <c>legal/permissions/</c>, never edits a workbook, never copies one anywhere and never authors a
/// <c>spec/fixtures/SEC/</c> fixture. Every one of those is somebody's decision, and a tool that
/// made them would be manufacturing the record that the decision was made.</para>
/// <para><strong>No evidence, no intake — absolute.</strong> Step 1 is not a warning and has no
/// override. §1.5 states it flatly and §1.3 rules 4 and 5 give it its shape: a contributed file
/// needs its permission document committed, a public-licence file needs a URL and a licence from the
/// approved redistribution list, and a synthetic file has nothing to prove because we authored it.
/// </para>
/// <para><strong>Step 3 is asserted, not asserted-to.</strong> "Strip nothing. Corpus files are kept
/// byte-for-byte as received" reads like a rule for people, and it is — but the half of it this
/// process can be held to is that <em>this</em> run changed nothing, so the file is hashed on the way
/// in and again on the way out and a difference is a rejection. It costs one pass over bytes already
/// being read, and it is the difference between a documented intention and a checked one.</para>
/// <para><strong>Step 4 gates every admission, not each file separately.</strong> §1.5 step 4 says
/// "run <c>harness validate</c>", which is a verdict about the tree: ids are unique across both
/// tiers, so no single entry can be validated alone. A tree that does not validate admits nothing —
/// the per-file verdicts of steps 1–3 stand and are reported, and every one of them is held at step
/// 4 until the tree is sound.</para>
/// <para><strong>Nothing confidential passes through here, off the registered machine.</strong> A
/// per-file row naming a <c>CNF-</c> id is exactly what §1.6 forbids a public run, so an intake run
/// over a tree with a confidential entry aborts under HRN008 rather than describing it. That is the
/// isolation working, not a limitation. On the machine <c>confidentialRunner</c> registers, FS-13
/// <c>OPEN-5</c> is signed off and the store's own tier is screened like any other — with its
/// evidence resolved in the confidential legal store rather than in the repo, and with a row that
/// may leave this process only into the store or onto stdout.</para>
/// </remarks>
internal static class IntakeProcedure
{
    /// <summary>Verdict token for a candidate that came through every step.</summary>
    internal const string Admit = "admit";

    /// <summary>Verdict token for a candidate refused for want of evidence, triage, or a sound tree.</summary>
    internal const string Refuse = "refuse";

    /// <summary>Verdict token for a candidate the guarded parse refused.</summary>
    internal const string Reject = "reject";

    /// <summary>Report mode over a corpus tree in the FS-13 §1.2 layout.</summary>
    internal const string CorpusMode = "corpus";

    /// <summary>Report mode over the operator's staging tree.</summary>
    internal const string StagingMode = "staging";

    /// <summary>Staging tier token for a file the operator may publish.</summary>
    internal const string PublicCandidate = "public-candidate";

    /// <summary>Staging tier token for a file the operator may not publish (FS-13 §1.6).</summary>
    internal const string ConfidentialHold = "confidential-hold";

    /// <summary>Step token for a candidate that reached the end.</summary>
    private const string StepAdmitted = "admitted";

    /// <summary>Workbook extensions a staging sweep treats as candidates (FS-13 §Scope: no .xls/.xlsb).</summary>
    private static readonly string[] WorkbookExtensions = [".xlsx", ".xlsm"];

    /// <summary>What one <c>intake</c> run concluded.</summary>
    /// <param name="Report">The machine-readable summary.</param>
    /// <param name="Lines">The human summary, one line per candidate, in examination order.</param>
    /// <param name="Diagnostics">Every HRN occurrence the run produced.</param>
    internal sealed record Result(
        IntakeReport Report,
        IReadOnlyList<string> Lines,
        IReadOnlyList<HarnessDiagnostic> Diagnostics);

    /// <summary>Runs §1.5 over both roots' trees.</summary>
    /// <param name="roots">Where each tier lives.</param>
    /// <param name="repoRoot">Absolute repo root; a public <c>permissionRef</c> resolves against it.</param>
    /// <param name="policy">
    /// What FS-13 §1.6 permits this run. It decides two things here: whether a store entry's
    /// evidence is resolved in the confidential legal store, and whether the per-file rows this verb
    /// produces may name a <c>CNF-</c> id at all.
    /// </param>
    /// <param name="registeredFeatureIds">Every id in <c>spec/features.yaml</c>, for step 4.</param>
    /// <param name="oracle">The §2.3 pin, for step 5.</param>
    /// <returns>The summary, the lines and the diagnostics.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result OverCorpus(
        TierRoots roots,
        string repoRoot,
        IsolationPolicy policy,
        IReadOnlySet<string> registeredFeatureIds,
        OraclePin oracle)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(registeredFeatureIds);
        ArgumentNullException.ThrowIfNull(oracle);

        var rows = new List<IntakeRow>();
        var diagnostics = new List<HarnessDiagnostic>();

        // Scanned once and held: two walks of one tree can disagree, and a step-5 queue built over a
        // second reading would be a queue about a corpus the rows above never described.
        CorpusScanner.Result scanned = roots.Scan();

        foreach (CorpusEntry entry in scanned.Entries)
        {
            rows.Add(ScreenCorpusEntry(entry, repoRoot, policy, diagnostics));
        }

        // Step 4, over the tree rather than over an entry: rule 1's uniqueness half spans both tiers.
        CorpusValidator.Result validation =
            CorpusValidator.Validate(scanned, repoRoot, policy, registeredFeatureIds);
        bool validates = !validation.Diagnostics.Any(diagnostic => diagnostic.IsError);
        if (!validates)
        {
            // Step 4's findings, minus the ones this run has already reported. A sidecar that is
            // missing or does not parse is found twice — once by the screen, which has to read it for
            // the entry's own row, and again by the validator over the tree — in the same words.
            // stderr is where a consumer counts HRN codes, so the same line twice is a second
            // occurrence that never happened.
            var reported = new HashSet<string>(
                diagnostics.Select(diagnostic => diagnostic.Line),
                StringComparer.Ordinal);
            diagnostics.AddRange(
                validation.Diagnostics.Where(diagnostic => reported.Add(diagnostic.Line)));
            rows = [.. rows.Select(HoldAtStepFour)];
        }

        // Step 5: what the oracle owes for everything admitted. The tree an id's export is looked
        // for in is the tree its own tier exports into — the store's for a store entry, and
        // `paths.oracle` for everything else.
        //
        // The set and the lookup are keyed on the same thing the rest of this front keys a two-root
        // scan on: the entry's RELATIVE path, which a row carries as its `Candidate`. Keyed on ids
        // instead they would be two different things — `stored` would hold DIRECTORY names and
        // `row.Id` is what the SIDECAR claims — so a sidecar whose id disagrees with its directory
        // (a rule-1 breach, which step 4 above reports) would send the oracle probe to the other
        // tier's tree. And an id is unique only within one root: in confidential mode the checkout
        // and the store can each hold a `CNF-0001`, which is one name and two entries.
        var queue = new List<string>();
        var stored = new HashSet<string>(
            scanned.Entries.Where(entry => entry.InStore).Select(entry => entry.RelativePath),
            StringComparer.Ordinal);

        foreach (IntakeRow row in rows.Where(candidate =>
            string.Equals(candidate.Verdict, Admit, StringComparison.Ordinal) && candidate.Id is not null))
        {
            QueueOracleExport(
                row.Id!,
                oracle,
                stored.Contains(row.Candidate) && roots.Store is { } store ? store.Oracle : roots.Oracle,
                queue,
                diagnostics);
        }

        return Assemble(CorpusMode, roots.CorpusName, rows, validates, queue, [], diagnostics);
    }

    /// <summary>Runs §1.5 over the operator's staging tree — the sweep of the 2026-10-07 amendment.</summary>
    /// <param name="stagingRoot">Absolute path of the staging directory.</param>
    /// <param name="stagingName">How the root is named in output.</param>
    /// <param name="repoRoot">Absolute repo root; <c>permissionRef</c> resolves against it.</param>
    /// <param name="policy">
    /// What FS-13 §1.6 permits this run. On the registered machine a <c>publishable: no</c> block's
    /// <c>permissionRef</c> resolves in the confidential legal store rather than in the repo, which
    /// is the one place §1.3 rule 4 puts a confidential file's evidence; everywhere else the
    /// refuse-but-screen treatment of that block is unchanged.
    /// </param>
    /// <param name="notes">The triage read from the tree's <c>NOTES.md</c>.</param>
    /// <returns>The summary, the lines and the diagnostics.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result OverStaging(
        string stagingRoot,
        string stagingName,
        string repoRoot,
        IsolationPolicy policy,
        IReadOnlyList<StagingNote> notes)
    {
        ArgumentNullException.ThrowIfNull(stagingRoot);
        ArgumentNullException.ThrowIfNull(stagingName);
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(notes);

        var byFile = new Dictionary<string, StagingNote>(StringComparer.Ordinal);
        foreach (StagingNote note in notes)
        {
            byFile[note.File] = note;
        }

        var rows = new List<IntakeRow>();
        var setAside = new List<string>();
        var diagnostics = new List<HarnessDiagnostic>();
        var staged = new HashSet<string>(StringComparer.Ordinal);

        foreach (string absolute in Directory
            .EnumerateFiles(stagingRoot, "*", SearchOption.AllDirectories)
            .OrderBy(path => Relative(stagingRoot, path), StringComparer.Ordinal))
        {
            string relative = Relative(stagingRoot, absolute);
            staged.Add(relative);
            if (string.Equals(relative, StagingNotes.FileName, StringComparison.Ordinal))
            {
                continue;
            }

            if (!IsWorkbook(relative))
            {
                // Every non-workbook is set aside unscreened, the hand-exported *.reference.pdf
                // companions included. FS-13 §2.2 and §2.3 pin an oracle baseline to a rig build and
                // an oracle.json sidecar; a PDF somebody exported by hand has neither, so it is human
                // context and can never be stored or scored as one (HRN003).
                setAside.Add(relative);
                continue;
            }

            rows.Add(ScreenStagedFile(stagingRoot, relative, repoRoot, policy, byFile));
        }

        // A note for a file that is not there: reported rather than ignored, because the usual cause
        // is a rename, and a renamed file silently loses its triage and is then refused at step 1 for
        // a reason that names the wrong thing.
        //
        // Answered from the names the enumeration above collected, ordinally — the comparison byFile
        // and the NOTES.md skip already use. File.Exists would answer it with the host filesystem's
        // own casing rule instead, so a note heading that differs only in case is un-noted on Linux
        // and matched on Windows, and one staging tree gets two different reports
        // (docs/DEVELOPMENT.md §6 checklist row 2). The set holds every file the sweep saw, the
        // skipped NOTES.md and the set-aside companions included, so a note naming one of those is
        // still not a note about a missing file.
        foreach (StagingNote note in notes.Where(candidate => !staged.Contains(candidate.File)))
        {
            rows.Add(new IntakeRow(
                note.File,
                null,
                Refuse,
                "1",
                StagingNotes.FileName + " triages '" + note.File + "', which is not in the staging tree",
                null,
                null,
                null,
                null,
                note.Locale,
                note.Publishable ? PublicCandidate : ConfidentialHold));
        }

        return Assemble(StagingMode, stagingName, rows, null, [], setAside, diagnostics);
    }

    private static Result Assemble(
        string mode,
        string root,
        List<IntakeRow> rows,
        bool? validates,
        IReadOnlyList<string> queue,
        IReadOnlyList<string> setAside,
        IReadOnlyList<HarnessDiagnostic> diagnostics)
    {
        var report = new IntakeReport(
            HarnessReports.SchemaVersion,
            mode,
            root,
            rows.Count,
            rows.Count(row => string.Equals(row.Verdict, Admit, StringComparison.Ordinal)),
            rows.Count(row => string.Equals(row.Verdict, Refuse, StringComparison.Ordinal)),
            rows.Count(row => string.Equals(row.Verdict, Reject, StringComparison.Ordinal)),
            validates,
            rows,
            queue,
            setAside);

        return new Result(report, [.. rows.Select(Describe)], diagnostics);
    }

    /// <summary>The one line a candidate contributes to the intake summary on stdout.</summary>
    private static string Describe(IntakeRow row) =>
        row.Verdict + " " + row.Candidate + " — " + (row.Code is null ? string.Empty : row.Code + ": ")
            + row.Detail;

    private static IntakeRow HoldAtStepFour(IntakeRow row) =>
        string.Equals(row.Verdict, Admit, StringComparison.Ordinal)
            ? row with
            {
                Verdict = Refuse,
                Step = "4",
                Detail = "held: the corpus does not satisfy FS-13 §1.3, so nothing is admitted from it"
                    + " — run harness validate",
                Code = null,
            }
            : row;

    private static IntakeRow ScreenCorpusEntry(
        CorpusEntry entry,
        string repoRoot,
        IsolationPolicy policy,
        List<HarnessDiagnostic> diagnostics)
    {
        // An entry of the confidential TIER that is not in the registered store stops the run here,
        // before its bytes are read at all — FS-13 §1.6: confidential, and not in the store. In
        // public mode there is no store, so this is every confidential entry, and what it produces
        // is exactly what the write-time guard produced before: HRN008 naming the id, the same
        // "stopped before writing the verdict" line, no stdout and no report. What changes is that
        // it now fires in CONFIDENTIAL mode too, where the write guard cannot: there, a `CNF-` id in
        // a verdict is admitted, so an entry somebody planted in a git checkout would otherwise be
        // screened and named as though the checkout were the store. A checkout is not the store — it
        // is removed, and §1.6's KILL clause needs one known location — so this refusal is the rule
        // rather than a mode.
        //
        // It is a refusal about the TIER and it stands in for no other check. In particular it does
        // NOT bound what reaches rule 4's confidential arm below, which reads the sidecar's KIND:
        // nothing in §1.3 ties the two — rule 1 reads the id's prefix, rule 4 reads the kind — so a
        // public-tier entry declaring `source.kind: confidential` walks past this and must be
        // answered on its own terms. `IsolationPolicy.LegalStoreFor` is where it is.
        //
        // Raised rather than returned, for ConfidentialIsolationException's own reason: a caller
        // that can carry on past a returned row is a caller that will one day carry on past it.
        if (entry.Tier == CorpusTier.Confidential && !entry.InStore)
        {
            throw ConfidentialIsolation.Refused(
                policy,
                entry.DirectoryName,
                ConfidentialIsolation.Verdict);
        }

        CorpusMeta? meta = ReadSidecar(entry, diagnostics);
        if (meta is null)
        {
            return new IntakeRow(
                entry.RelativePath,
                null,
                Refuse,
                "1",
                CorpusScanner.SidecarFileName + " does not read, so there is no evidence claim to check",
                null,
                null,
                null,
                null,
                null,
                null);
        }

        WorkbookLocation location = entry.LocateWorkbook();
        string? sizeClass = location.Path is null
            ? null
            : SizeClasses.Classify(new FileInfo(location.Path).Length).ToString();

        (bool ok, string detail) = Evidence(entry, meta, repoRoot, policy);
        if (!ok)
        {
            return new IntakeRow(
                entry.RelativePath, meta.Id, Refuse, "1", detail, null, null, null, sizeClass, meta.Locale, null);
        }

        if (location.Path is null)
        {
            // Neither spelling, or both of them. Either way there is no one file to screen, and step
            // 4 reports the same entry against §1.2 — this row says why step 2 never ran.
            return new IntakeRow(
                entry.RelativePath,
                meta.Id,
                Refuse,
                "1",
                location.Ambiguous
                    ? "the entry holds both " + CorpusScanner.WorkbookFileNameList
                        + ", so there is no one file to take in"
                    : "neither " + CorpusScanner.WorkbookFileNameList
                        + " is there, so there is nothing to take in",
                null,
                null,
                null,
                sizeClass,
                meta.Locale,
                null);
        }

        return Screen(entry.RelativePath, meta.Id, location.Path, sizeClass, meta.Locale, null, detail);
    }

    private static IntakeRow ScreenStagedFile(
        string stagingRoot,
        string relative,
        string repoRoot,
        IsolationPolicy policy,
        Dictionary<string, StagingNote> byFile)
    {
        string absolute = Path.Combine(stagingRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        var file = new FileInfo(absolute);
        string sizeClass = SizeClasses.Classify(file.Length).ToString();

        if (!byFile.TryGetValue(relative, out StagingNote? note))
        {
            return new IntakeRow(
                relative,
                null,
                Refuse,
                "1",
                StagingNotes.FileName + " says nothing about it, so its origin, its ownership and"
                    + " whether it may be published are all unknown",
                null,
                null,
                null,
                sizeClass,
                null,
                null);
        }

        string tier = note.Publishable ? PublicCandidate : ConfidentialHold;

        // A `publishable: no` block is headed for the confidential tier, so on the registered
        // machine its evidence belongs where a confidential file's evidence belongs — the store's
        // legal tree, which is THE confidential legal store of §1.3 rule 4. A publishable block, and
        // every block anywhere else, still resolves inside the repo: `legal/permissions/` is where
        // §1.5 step 1 scans a public contributor's written permission.
        bool held = !note.Publishable && policy.Store is not null;

        if (!RepoLocator.TryResolveInside(
                held ? policy.Store!.Legal : repoRoot,
                note.PermissionRef,
                out string? evidence))
        {
            return new IntakeRow(
                relative,
                null,
                Refuse,
                "1",
                held
                    ? "permissionRef '" + note.PermissionRef + "' does not resolve inside the"
                        + " confidential legal store, which is where a publishable: no file's"
                        + " evidence lives (FS-13 §1.3 rule 4)"
                    : "permissionRef '" + note.PermissionRef + "' is not a repo-relative path inside"
                        + " the repo, so the evidence it names is not committed (FS-13 OPEN-11)",
                null,
                null,
                null,
                sizeClass,
                note.Locale,
                tier);
        }

        if (!File.Exists(evidence))
        {
            return new IntakeRow(
                relative,
                null,
                Refuse,
                "1",
                "permissionRef '" + note.PermissionRef + "' names no file "
                    + (held ? "in the confidential legal store" : "under the repo root")
                    + " — the operator writes that record before the file can be taken in",
                null,
                null,
                null,
                sizeClass,
                note.Locale,
                tier);
        }

        IntakeRow row = Screen(
            relative,
            null,
            absolute,
            sizeClass,
            note.Locale,
            tier,
            "evidence on record at " + note.PermissionRef + "; origin: " + note.Origin);

        // A hold is parked after the screen rather than instead of it: a hostile file is worth
        // knowing about whichever tier it was headed for, and "never admit a limit-tripper
        // unannotated" is not a rule about the public tier only.
        return note.Publishable || !string.Equals(row.Verdict, Admit, StringComparison.Ordinal)
            ? row
            : row with
            {
                Verdict = Refuse,
                Step = "1.6",
                // The hold stands on EVERY machine, the registered store included, and the reason is
                // not §1.6's isolation: a sweep allocates no id and moves no bytes, so there is
                // nothing it could do with a confidential-tier candidate except say where the
                // operator has to put it. What the registered store changed is where such a file's
                // evidence is looked for (ScreenStagedFile), not whether a sweep can take it in.
                Detail = "held: NOTES.md says publishable: no, so this is a confidential-tier"
                    + " candidate — a sweep allocates no id and moves no bytes, so the operator"
                    + " files it into FS-13 §1.6's confidential store by hand"
                    + " (" + ConfidentialRunnerMode.RecordPath + ")",
            };
    }

    /// <summary>Steps 2 and 3 over one candidate's bytes.</summary>
    private static IntakeRow Screen(
        string candidate,
        string? id,
        string workbookPath,
        string? sizeClass,
        string? locale,
        string? tier,
        string evidence)
    {
        string? before = Hash(workbookPath);
        if (before is null)
        {
            return new IntakeRow(
                candidate,
                id,
                Refuse,
                "1",
                Path.GetFileName(workbookPath) + " is not there, so there is nothing to take in",
                null,
                null,
                null,
                sizeClass,
                locale,
                tier);
        }

        ScreenResult screen = HostileFileScreen.Run(workbookPath);
        string? after = Hash(workbookPath);

        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            // Step 3, checked rather than promised. Nothing in the screen writes, so this can only
            // fire if something else did — which is exactly the case worth catching, because from
            // here on the recorded sha256 describes bytes nobody reviewed.
            return new IntakeRow(
                candidate,
                id,
                Reject,
                "3",
                "the bytes changed while they were being screened, so this is no longer the file that"
                    + " was received",
                null,
                null,
                before,
                sizeClass,
                locale,
                tier);
        }

        if (screen.Admissible)
        {
            return new IntakeRow(
                candidate, id, Admit, StepAdmitted, evidence + "; " + screen.Detail,
                null, null, before, sizeClass, locale, tier);
        }

        string? recommendation = screen.Outcome == ScreenOutcome.LimitTrip && screen.Code is not null
            ? HostileFileScreen.SecFixtureRecommendation(screen.Code)
            : null;

        return new IntakeRow(
            candidate,
            id,
            screen.Outcome == ScreenOutcome.Unavailable ? Refuse : Reject,
            "2",
            screen.Detail,
            screen.Code,
            recommendation,
            before,
            sizeClass,
            locale,
            tier);
    }

    /// <summary>Step 1 in corpus mode: the evidence the sidecar's <c>source.kind</c> requires.</summary>
    /// <remarks>
    /// Takes the <paramref name="entry"/> and not only its <paramref name="meta"/> because rule 4's
    /// confidential arm is answered per entry — see <see cref="IsolationPolicy.LegalStoreFor"/>,
    /// which is the same method <c>validate</c> asks.
    /// </remarks>
    private static (bool Ok, string Detail) Evidence(
        CorpusEntry entry,
        CorpusMeta meta,
        string repoRoot,
        IsolationPolicy policy)
    {
        switch (meta.Source.Kind)
        {
            case SourceKind.Synthetic:
                return (true, "source.kind synthetic: authored here, so step 1 has nothing to prove");

            case SourceKind.PublicLicence:
                if (meta.Source.Url is not { } url)
                {
                    return (false, "source.kind public-licence with no source.url, so the licence claim"
                        + " points at nothing (FS-13 §1.3 rule 5)");
                }

                if (meta.Source.Licence is not { } licence)
                {
                    return (false, "source.kind public-licence with no source.licence (FS-13 §1.3 rule 5)");
                }

                return CorpusValidator.ApprovedRedistributionLicences.Contains(licence, StringComparer.Ordinal)
                    ? (true, "under " + licence + " at " + url)
                    : (false, "source.licence '" + licence + "' is not on the approved redistribution"
                        + " list (" + string.Join(", ", CorpusValidator.ApprovedRedistributionLicences) + ")");

            case SourceKind.Contributed:
                if (meta.Source.PermissionRef is not { } permissionRef)
                {
                    return (false, "source.kind contributed with no source.permissionRef: no evidence,"
                        + " no intake (FS-13 §1.5 step 1)");
                }

                if (!RepoLocator.TryResolveInside(repoRoot, permissionRef, out string? evidence))
                {
                    return (false, "source.permissionRef '" + permissionRef + "' is not a repo-relative"
                        + " path inside the repo, so the evidence it names is not committed"
                        + " (FS-13 OPEN-11)");
                }

                return File.Exists(evidence)
                    ? (true, "evidence on record at " + permissionRef)
                    : (false, "source.permissionRef '" + permissionRef + "' names no file under the repo"
                        + " root: no evidence, no intake (FS-13 §1.5 step 1)");

            case SourceKind.Confidential:
            default:
                // §1.3 rule 4 asks for presence "in the confidential legal store". Where there is no
                // such store for this entry — off the registered machine, or on it for an entry that
                // is not the store's — presence of the REFERENCE is all step 1 can check, which is
                // what the rule asked before RE-1274. Where there is one it is <store>/legal/ and the
                // reference is resolved in it, which is the rule as written. `validate` asks
                // `LegalStoreFor` the same question about the same entry; asking it here for a second
                // time in a second spelling is what made one rule two.
                if (meta.Source.PermissionRef is not { } confidentialRef)
                {
                    return (false, "source.kind confidential with no source.permissionRef naming the"
                        + " document in the confidential legal store (FS-13 §1.3 rule 4)");
                }

                if (policy.LegalStoreFor(entry) is not { } legalStore)
                {
                    return (true, "evidence recorded in the confidential legal store");
                }

                if (!RepoLocator.TryResolveInside(legalStore, confidentialRef, out string? held))
                {
                    return (false, "source.permissionRef '" + confidentialRef + "' does not resolve"
                        + " inside the confidential legal store (FS-13 §1.3 rule 4)");
                }

                return File.Exists(held)
                    ? (true, "evidence on record in the confidential legal store at " + confidentialRef)
                    : (false, "source.permissionRef '" + confidentialRef + "' names no document in the"
                        + " confidential legal store: no evidence, no intake (FS-13 §1.5 step 1)");
        }
    }

    /// <summary>Step 5: queue an oracle export for an admitted id that has no baseline.</summary>
    private static void QueueOracleExport(
        string id,
        OraclePin oracle,
        string oracleRoot,
        List<string> queue,
        List<HarnessDiagnostic> diagnostics)
    {
        if (oracle.BaselineDirectory is not { } baseline)
        {
            // No pin, so no build to be missing a baseline *under*. HRN002's message names one, and
            // rendering it with an invented token would put a build number in a log that no rig ever
            // produced. The queue is still the queue: everything admitted needs an export the moment
            // the rig is registered (FS-13 §2.1, §2.3).
            queue.Add(id);
            return;
        }

        if (File.Exists(Path.Combine(oracleRoot, baseline, id + ".pdf")))
        {
            return;
        }

        queue.Add(id);
        diagnostics.Add(new HarnessDiagnostic(
            Hrn.OracleBaselineMissing,
            Hrn.OracleBaselineMissing.Format(id, baseline)));
    }

    private static CorpusMeta? ReadSidecar(CorpusEntry entry, List<HarnessDiagnostic> diagnostics)
    {
        if (!File.Exists(entry.SidecarPath))
        {
            diagnostics.Add(Hrn.Sidecar(entry.RelativePath, CorpusScanner.SidecarFileName + " is missing"));
            return null;
        }

        string text;
        try
        {
            text = File.ReadAllText(entry.SidecarPath);
        }
        catch (IOException ex)
        {
            diagnostics.Add(Hrn.Sidecar(entry.RelativePath, "cannot be read — " + ex.Message));
            return null;
        }
        catch (UnauthorizedAccessException ex)
        {
            diagnostics.Add(Hrn.Sidecar(entry.RelativePath, "cannot be read — " + ex.Message));
            return null;
        }

        CorpusMetaReader.Result read = CorpusMetaReader.Read(text);
        if (read.Meta is not null)
        {
            return read.Meta;
        }

        diagnostics.Add(Hrn.Sidecar(entry.RelativePath, read.Reasons[0]));
        return null;
    }

    private static string? Hash(string path)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            return Convert.ToHexStringLower(SHA256.HashData(stream));
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsWorkbook(string relativePath) =>
        WorkbookExtensions.Any(extension =>
            relativePath.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

    private static string Relative(string root, string absolutePath) =>
        Path.GetRelativePath(root, absolutePath).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>How many candidates, for the verdict line.</summary>
    /// <param name="count">The count.</param>
    /// <returns>An English count with its noun.</returns>
    internal static string Candidates(int count) =>
        count == 1 ? "1 candidate" : count.ToString(CultureInfo.InvariantCulture) + " candidates";
}
